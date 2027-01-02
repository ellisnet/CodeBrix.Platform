using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Foundation.Logging;

namespace CodeBrix.Platform.UI.Runtime.Sdl;

/// <summary>
/// The one GPU device of the process: the WebGPU instance, adapter, device and queue, and Skia's Graphite renderer on
/// them. Every window is drawn with its recorder, and add-ins share it through <see cref="HeadGraphiteDevice"/>.
/// </summary>
/// <remarks>
/// The WebGPU handles may be used from any thread; the Graphite context and recorder on the main thread only.
/// <see cref="WebGpuDevice"/> would be shorter, but it chooses the adapter before there is a window, and on a machine with
/// several GPUs not each of them can show each window.
/// </remarks>
internal sealed unsafe class SdlGpuDevice : IWebGpuDeviceSource, IDisposable
{
	// Enough to see what goes wrong; a broken frame would otherwise write the same line for ever.
	private const int MaxLoggedErrors = 20;

	private const int RequestAttempts = 5000;

	// What the device gets where the GPU has it. The numbers are Dawn's; the binding has no names for them.
	private static readonly FeatureName[] _optionalFeatures =
	[
		// The formats of 10- and 12-bit video. The video add-in plays those on the processor without them.
		(FeatureName)NativeFeature.TextureFormat16bitNorm,

		// Textures and fences of another renderer in the process, so that an element shows its pictures without a copy.
		// Never SharedFenceVkSemaphoreOpaqueFD (0x00050026) as well: Dawn refuses a device with two kinds of Vulkan fence.
		(FeatureName)0x00050020, // Linux: SharedTextureMemoryOpaqueFD
		(FeatureName)0x00050027, // Linux: SharedFenceSyncFD
		(FeatureName)0x00050022, // Windows: SharedTextureMemoryDXGISharedHandle
		(FeatureName)0x00050039, // Windows: SharedTextureMemoryD3D12Resource
		(FeatureName)0x00050029, // Windows: SharedFenceDXGISharedHandle
		(FeatureName)0x00050024, // macOS: SharedTextureMemoryIOSurface
		(FeatureName)0x0005002A, // macOS: SharedFenceMTLSharedEvent
	];

	private static readonly ConcurrentDictionary<long, SdlGpuDevice> _devices = new();
	private static long _nextId;

	private readonly long _id = Interlocked.Increment(ref _nextId);
	private readonly ConcurrentQueue<string> _errors = new();
	private readonly Action _onLost;
	private readonly Action<GfxGpuContext>? _onGoingAway;
	private volatile string? _lostReason;
	private volatile bool _wasDestroyed;
	private volatile bool _isDisposed;
	private int _errorCount;

	private SdlGpuDevice(Action onLost, Action<GfxGpuContext>? onGoingAway, Instance instance)
	{
		_onLost = onLost;
		_onGoingAway = onGoingAway;
		Instance = instance;
		_devices[_id] = this;
	}

	/// <inheritdoc />
	public Instance Instance { get; private set; }

	/// <inheritdoc />
	public Adapter Adapter { get; private set; }

	/// <inheritdoc />
	public Device Device { get; private set; }

	/// <inheritdoc />
	public Queue Queue { get; private set; }

	/// <inheritdoc />
	public BackendType Backend { get; private set; }

	/// <inheritdoc />
	public bool HasUncapturedErrorHandler => true;

	/// <summary>The adapter's name, backend and kind, for the log.</summary>
	internal string AdapterName { get; private set; } = "";

	/// <summary>The Graphite context.</summary>
	internal GfxGpuContext Graphite { get; private set; } = null!;

	/// <summary>The recorder every window is drawn with.</summary>
	internal GfxGpuRecorder Recorder { get; private set; } = null!;

	/// <summary>The raster images on the GPU.</summary>
	internal GpuImages Images { get; } = new();

	/// <summary>Whether the device can still be used. Can be read from any thread.</summary>
	internal bool IsUsable => !_isDisposed && _lostReason is null;

	/// <summary>Why the device was lost, or null.</summary>
	internal string? LostReason => _lostReason ?? (_isDisposed || !Graphite.IsDeviceLost ? null : "Graphite reports a lost device");

	/// <summary>Whether something in the process destroyed the device on purpose.</summary>
	internal bool WasDestroyed => _wasDestroyed;

	/// <summary>Makes the device for a window, and the window's surface.</summary>
	/// <param name="window">The first window that needs the device. The adapter must be able to show it.</param>
	/// <param name="onLost">Called when the device is lost, on any thread.</param>
	/// <param name="onGoingAway">Called before the device is given up or destroyed, on the thread that does it.</param>
	/// <param name="surface">The window's surface, ready to use.</param>
	/// <param name="step">What failed, or null.</param>
	/// <param name="reason">Why it failed, or null.</param>
	/// <returns>The device, or null.</returns>
	internal static SdlGpuDevice? TryCreate(SdlWindow window, Action onLost, Action<GfxGpuContext> onGoingAway, out SdlGpuSurface? surface, out string? step, out string? reason)
	{
		surface = null;
		if (TryStart(onLost, onGoingAway, out step, out reason) is not { } gpu)
		{
			return null;
		}

		SdlSurfaceChoice? choice = null;
		step = "surface";
		var windowSurface = SdlGpuSurface.Create(gpu.Instance, window, out reason);
		if (windowSurface is not null)
		{
			step = "adapter";
			gpu.Adapter = FindAdapter(gpu.Instance, windowSurface, out reason);
			choice = gpu.Adapter.IsNull ? null : windowSurface.Ask(gpu.Adapter, out reason);
		}

		if (choice is not null
			&& gpu.TryFinish(out step, out reason)
			&& windowSurface!.TryUse(gpu.Adapter, gpu.Device, out reason))
		{
			surface = windowSurface;
			return gpu;
		}

		windowSurface?.Dispose();
		gpu.Dispose();
		return null;
	}

	/// <summary>Makes a device no window is shown with, on the software adapter. For tests.</summary>
	/// <param name="onLost">Called when the device is lost.</param>
	/// <param name="reason">Why there is none, or null.</param>
	/// <param name="onGoingAway">Called before the device is given up or destroyed.</param>
	/// <returns>The device, or null.</returns>
	internal static SdlGpuDevice? TryCreateWithoutWindow(Action onLost, out string? reason, Action<GfxGpuContext>? onGoingAway = null)
	{
		if (TryStart(onLost, onGoingAway, out _, out reason) is not { } gpu)
		{
			return null;
		}

		if (WebGpuAdapters.TryRequestAdapter(gpu.Instance, WebGpuRenderPath.Cpu, default, out var adapter, out _, out reason))
		{
			gpu.Adapter = adapter;
			if (gpu.TryFinish(out _, out reason))
			{
				return gpu;
			}
		}

		gpu.Dispose();
		return null;
	}

	/// <summary>
	/// Takes everything drawn on the recorder since the last call, and queues it for the GPU behind the work add-ins
	/// submitted meanwhile.
	/// </summary>
	/// <param name="wait">Whether to wait until the GPU is done.</param>
	/// <exception cref="InvalidOperationException">Graphite refused the work.</exception>
	internal void Submit(bool wait = false) => Submit(null, wait);

	/// <summary>The same, with something to do between queueing and starting the work.</summary>
	/// <param name="beforeSubmit">Called when the drawing is queued, for a read-back.</param>
	/// <param name="wait">Whether to wait until the GPU is done.</param>
	/// <exception cref="InvalidOperationException">Graphite refused the work.</exception>
	internal void Submit(Action? beforeSubmit, bool wait)
	{
		using (var recording = Recorder.Snap())
		{
			var status = recording is null ? GfxGpuInsertStatus.InvalidRecording : Graphite.InsertRecording(recording);
			if (status != GfxGpuInsertStatus.Success)
			{
				// The images this recording was to upload have no content.
				Images.Flush();
				throw new InvalidOperationException($"Graphite refused the frame ({status}).");
			}
		}

		beforeSubmit?.Invoke();
		if (!(wait ? Graphite.Submit(new GfxGpuSubmitInfo { Sync = true }) : Graphite.Submit()))
		{
			throw new InvalidOperationException("Graphite could not submit the frame.");
		}
	}

	/// <summary>Forgets everything drawn on the recorder since the last <see cref="Submit(bool)"/>.</summary>
	internal void Abandon()
	{
		Recorder.Snap()?.Dispose();

		// The images it was to upload have no content.
		Images.Flush();
	}

	/// <summary>Writes the errors WebGPU reported since the last call to the log.</summary>
	internal void LogErrors()
	{
		while (_errors.TryDequeue(out var error))
		{
			_errorCount++;
			if (_errorCount <= MaxLoggedErrors)
			{
				this.LogWarn()?.Warn($"GPU error: {error}{(_errorCount == MaxLoggedErrors ? " (Further errors are not logged.)" : "")}");
			}
		}
	}

	/// <summary>
	/// Gives memory back that was not used lately, or all that can be made again. Called between two frames: the next one
	/// takes longer after the second.
	/// </summary>
	/// <param name="dropImages">Whether the uploaded images go too, and everything Skia keeps for the next drawing.</param>
	internal void CleanUp(bool dropImages)
	{
		if (dropImages)
		{
			Images.Flush();
		}

		// What the GPU is done with can go only when Skia knows that it is.
		Graphite.CheckAsyncWorkCompletion();

		// The recorder has a cache of its own, and the textures of layers and effects are in that one.
		if (dropImages)
		{
			Recorder.FreeGpuResources();
			Graphite.FreeGpuResources();
		}
		else
		{
			var unused = TimeSpan.FromMilliseconds(GpuUpkeep.UnusedNs / 1_000_000);
			Recorder.PerformDeferredCleanup(unused);
			Graphite.PerformDeferredCleanup(unused);
		}

		// The GPU library keeps what Skia let go of until it is polled. The next frame does that, but an idle application has
		// none.
		_ = WebGpu.DevicePoll(Device, 0, null);
	}

#if DEBUG
	/// <summary>Destroys the device, to see what the host does then. For the debug hooks only.</summary>
	/// <param name="asLoss">Whether it is reported as a device that broke, not as one destroyed on purpose.</param>
	internal void Break(bool asLoss)
	{
		// A real loss leaves the device's memory alone; this does not.
		_onGoingAway?.Invoke(Graphite);
		if (asLoss)
		{
			SetLost(DeviceLostReason.Unknown, "simulated by the debug hook");
		}

		WebGpu.DeviceDestroy(Device);
	}
#endif

	/// <inheritdoc />
	public void Dispose()
	{
		if (_isDisposed)
		{
			return;
		}

		// First of all: a thread of an add-in may be at work on the device.
		if (Graphite is { } graphite)
		{
			_onGoingAway?.Invoke(graphite);
		}

		_isDisposed = true;

		// Graphite before the device, and the images while their recorder exists.
		Images.Dispose();
		Recorder?.Dispose();
		Graphite?.Dispose();

		if (!Queue.IsNull)
		{
			WebGpu.QueueRelease(Queue);
		}

		if (!Device.IsNull)
		{
			WebGpu.DeviceRelease(Device);
		}

		if (!Adapter.IsNull)
		{
			WebGpu.AdapterRelease(Adapter);
		}

		WebGpu.InstanceRelease(Instance);
		Queue = Queue.Null;
		Device = Device.Null;
		Adapter = Adapter.Null;
		Instance = Instance.Null;
		Backend = BackendType.Undefined;
		_devices.TryRemove(_id, out _);
	}

	private static SdlGpuDevice? TryStart(Action onLost, Action<GfxGpuContext>? onGoingAway, out string? step, out string? reason)
	{
		step = "native library";
		try
		{
			CodeBrixWebGpuNative.EnsureLoaded();
		}
		catch (Exception e) when (e is WgpuException or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
		{
			reason = e.Message;
			return null;
		}

		step = "instance";
		var extras = new InstanceExtras { Backends = InstanceBackend.Primary };
		extras.Chain.SType = InstanceExtras.StructType;
		var descriptor = new InstanceDescriptor { NextInChain = &extras.Chain };
		var instance = WebGpu.CreateInstance(&descriptor);
		if (instance.IsNull)
		{
			reason = "wgpuCreateInstance returned null";
			return null;
		}

		step = null;
		reason = null;
		return new SdlGpuDevice(onLost, onGoingAway, instance);
	}

	/// <summary>
	/// The GPU that draws a window: the one the engine picks for its surface, or any other that can show it. Never the
	/// software adapter, for which the head has a renderer of its own.
	/// </summary>
	private static Adapter FindAdapter(Instance instance, SdlGpuSurface surface, out string? reason)
	{
		// LowPower is the GPU a desktop runs on. The engine's default would wake a laptop's second GPU for a user interface.
		var options = new RequestAdapterOptions { PowerPreference = PowerPreference.LowPower, CompatibleSurface = surface.Handle };
		if (!WebGpuAdapters.TryRequestAdapter(instance, WebGpuRenderPath.GpuNoFallback, options, out var adapter, out _, out reason))
		{
			return Adapter.Null;
		}

		if (surface.Ask(adapter, out var refusal) is not null)
		{
			reason = null;
			return adapter;
		}

		var refused = new List<string> { $"{WebGpuAdapterDescription.FromAdapter(adapter)}: {refusal}" };
		WebGpu.AdapterRelease(adapter);

		var chosen = Adapter.Null;
		var adapters = new Adapter[(int)WebGpu.InstanceEnumerateAdapters(instance, null, null)];
		fixed (Adapter* list = adapters)
		{
			if (adapters.Length > 0)
			{
				_ = WebGpu.InstanceEnumerateAdapters(instance, null, list);
			}
		}

		foreach (var candidate in adapters)
		{
			if (candidate.IsNull)
			{
				continue;
			}

			var description = WebGpuAdapterDescription.FromAdapter(candidate);
			if (chosen.IsNull && description is { IsSoftware: false, Backend: not (BackendType.Null or BackendType.Undefined) })
			{
				if (surface.Ask(candidate, out refusal) is not null)
				{
					chosen = candidate;
					continue;
				}

				refused.Add($"{description}: {refusal}");
			}

			WebGpu.AdapterRelease(candidate);
		}

		reason = chosen.IsNull ? $"no GPU can show the window ({string.Join("; ", refused)})" : null;
		if (!chosen.IsNull)
		{
			typeof(SdlGpuDevice).LogInfo()?.Info($"Passed over a GPU that cannot show the window ({string.Join("; ", refused)}).");
		}

		return chosen;
	}

	private bool TryFinish(out string? step, out string? reason)
	{
		step = "device";
		AdapterName = WebGpuAdapterDescription.FromAdapter(Adapter)?.ToString() ?? "unnamed adapter";
		Device = RequestDevice(out reason);
		if (Device.IsNull)
		{
			reason = $"{AdapterName} refused a device: {reason}";
			return false;
		}

		Queue = WebGpu.DeviceGetQueue(Device);
		Backend = WebGpu.CodebrixDeviceGetBackend(Device);

		step = "Graphite";
		using (var backend = new GfxWebGpuBackendContext { Instance = Instance.Handle, Device = Device.Handle, Queue = Queue.Handle })
		{
			if (GfxGpuContext.CreateWebGpu(backend) is not { } graphite)
			{
				reason = "Skia made no Graphite context on the device";
				return false;
			}

			Graphite = graphite;
		}

		if (Graphite.CreateRecorder(-1, Images.Provide) is not { } recorder)
		{
			reason = "Skia made no recorder";
			return false;
		}

		Recorder = recorder;
		step = null;
		reason = null;
		return true;
	}

	private Device RequestDevice(out string? message)
	{
		// A feature cannot be added to a device later.
		Span<FeatureName> features = stackalloc FeatureName[_optionalFeatures.Length];
		var featureCount = 0;
		foreach (var feature in _optionalFeatures)
		{
			if (WebGpu.AdapterHasFeature(Adapter, feature) != 0)
			{
				features[featureCount++] = feature;
			}
		}

		// All bits set means "the default" for a limit. The default size of a texture (8192) is less than most GPUs have,
		// and an image that is larger than a texture is not drawn.
		Limits limits = default;
		new Span<byte>(&limits, sizeof(Limits)).Fill(0xFF);
		limits.NextInChain = null;
		Limits offered = default;
		if (WebGpu.AdapterGetLimits(Adapter, &offered) == Status.Success)
		{
			limits.MaxTextureDimension2D = offered.MaxTextureDimension2D;
		}

		var state = new RequestState();
		var stateHandle = GCHandle.Alloc(state);
		var label = Encoding.UTF8.GetBytes("CodeBrix.Platform");
		fixed (byte* labelBytes = label)
		fixed (FeatureName* requiredFeatures = features)
		{
			DeviceDescriptor descriptor = default;
			descriptor.Label = WgpuString.FromPinned(labelBytes, label.Length);
			descriptor.RequiredFeatureCount = (nuint)featureCount;
			descriptor.RequiredFeatures = requiredFeatures;
			descriptor.RequiredLimits = &limits;
			descriptor.DeviceLostCallbackInfo.Mode = CallbackMode.AllowSpontaneous;
			descriptor.DeviceLostCallbackInfo.Callback = &OnDeviceLost;
			descriptor.DeviceLostCallbackInfo.Userdata1 = (void*)(IntPtr)_id;
			descriptor.UncapturedErrorCallbackInfo.Callback = &OnUncapturedError;
			descriptor.UncapturedErrorCallbackInfo.Userdata1 = (void*)(IntPtr)_id;

			var callback = new RequestDeviceCallbackInfo
			{
				Mode = CallbackMode.AllowProcessEvents,
				Callback = &OnDevice,
				Userdata1 = (void*)GCHandle.ToIntPtr(stateHandle),
			};

			WebGpu.AdapterRequestDevice(Adapter, &descriptor, callback);
			for (var attempt = 0; attempt < RequestAttempts && !state.IsDone; attempt++)
			{
				WebGpu.InstanceProcessEvents(Instance);
				if (!state.IsDone)
				{
					Thread.Sleep(1);
				}
			}
		}

		if (!state.IsDone)
		{
			// The handle is not freed: the answer may still come.
			message = "the request did not complete";
			return Device.Null;
		}

		stateHandle.Free();
		message = state.Message;
		return state.Device;
	}

	private void SetLost(DeviceLostReason reason, string message)
	{
		// The first reason counts, and disposing a device ends it too.
		if (_isDisposed || _lostReason is not null)
		{
			return;
		}

		_wasDestroyed = reason == DeviceLostReason.Destroyed;
		_lostReason = $"{reason}: {message}";
		_onLost();
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static void OnDevice(RequestDeviceStatus status, Device device, StringView message, void* userdata1, void* userdata2)
	{
		var state = (RequestState)GCHandle.FromIntPtr((IntPtr)userdata1).Target!;
		state.Device = status == RequestDeviceStatus.Success ? device : Device.Null;
		state.Message = WgpuString.ToManaged(message);
		state.IsDone = true;
	}

	// WebGPU calls the next two on any thread, holding locks of its own: they store, and call nothing of WebGPU.
	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static void OnUncapturedError(Device* device, ErrorType type, StringView message, void* userdata1, void* userdata2)
	{
		if (_devices.TryGetValue((IntPtr)userdata1, out var owner))
		{
			owner._errors.Enqueue($"{type}: {WgpuString.ToManaged(message)}");
		}
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static void OnDeviceLost(Device* device, DeviceLostReason reason, StringView message, void* userdata1, void* userdata2)
	{
		if (_devices.TryGetValue((IntPtr)userdata1, out var owner))
		{
			owner.SetLost(reason, WgpuString.ToManaged(message) ?? "");
		}
	}

	private sealed class RequestState
	{
		internal volatile bool IsDone;
		internal Device Device;
		internal string? Message;
	}
}
