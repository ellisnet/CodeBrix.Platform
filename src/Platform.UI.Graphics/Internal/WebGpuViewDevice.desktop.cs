using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using CodeBrix.GraphicsCore.WebGpu.Native;
using Wgpu = CodeBrix.GraphicsCore.WebGpu.Native.WebGpu;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>
/// The WebGPU device a view's frames run on: either one the view creates and owns (<see cref="CreateOwned"/>, the
/// Readback render path), or the head's own device (<see cref="Share"/>, the direct render path).
/// </summary>
/// <remarks>
/// Either way this object holds a reference of its own on each of the four handles, so disposing it is safe whatever
/// the other owner has already let go of.
/// </remarks>
internal sealed unsafe class WebGpuViewDevice : IWebGpuDeviceSource, IDisposable
{
	private readonly ConcurrentQueue<string> _uncapturedErrors;
	private readonly WebGpuDevice? _owned;
	private readonly IWebGpuDeviceSource? _shared;
	private volatile bool _isLost;
	private bool _disposed;

	private WebGpuViewDevice(WebGpuDevice owned, ConcurrentQueue<string> uncapturedErrors)
	{
		_owned = owned;
		_uncapturedErrors = uncapturedErrors;
		Instance = owned.Instance;
		Adapter = owned.Adapter;
		Device = owned.Device;
		Queue = owned.Queue;
		Backend = owned.Backend;
		HasUncapturedErrorHandler = true;
		AdapterName = ReadAdapterName(Adapter);
	}

	private WebGpuViewDevice(IWebGpuDeviceSource shared)
	{
		_shared = shared;
		_uncapturedErrors = new ConcurrentQueue<string>();
		Instance = shared.Instance;
		Adapter = shared.Adapter;
		Device = shared.Device;
		Queue = shared.Queue;
		Backend = shared.Backend;
		HasUncapturedErrorHandler = shared.HasUncapturedErrorHandler;

		if (!Instance.IsNull)
		{
			Wgpu.InstanceAddRef(Instance);
		}

		if (!Adapter.IsNull)
		{
			Wgpu.AdapterAddRef(Adapter);
		}

		Wgpu.DeviceAddRef(Device);
		Wgpu.QueueAddRef(Queue);
		AdapterName = ReadAdapterName(Adapter);
	}

	/// <summary>True until the device is disposed.</summary>
	internal bool IsAvailable => !_disposed;

	/// <summary>
	/// True once a device of the view's own was lost, for whatever reason but this object's own release. Any thread. Always
	/// false for the head's device, whose loss the head reports.
	/// </summary>
	internal bool IsLost => _isLost;

	/// <summary>
	/// Called when <see cref="IsLost"/> becomes true, on the thread that found the loss, while the engine holds locks of its
	/// own: never call WebGPU in it.
	/// </summary>
	internal Action? Lost { get; set; }

	/// <summary>True for a device of the view's own, false for the head's.</summary>
	internal bool IsOwned => _owned is not null;

	/// <summary>The adapter's name and driver, for the log line; empty when unknown.</summary>
	internal string AdapterName { get; }

	/// <inheritdoc/>
	public Instance Instance { get; private set; }

	/// <inheritdoc/>
	public Adapter Adapter { get; private set; }

	/// <inheritdoc/>
	public Device Device { get; private set; }

	/// <inheritdoc/>
	public Queue Queue { get; private set; }

	/// <inheritdoc/>
	public BackendType Backend { get; private set; }

	/// <inheritdoc/>
	public bool HasUncapturedErrorHandler { get; private set; }

	/// <summary>
	/// Creates a device of the view's own. The errors no scope catches and the loss of the device are collected for
	/// <see cref="TakeUncapturedErrors"/>; the callbacks in <paramref name="options"/> are called as well.
	/// </summary>
	/// <param name="options">The options (null = the engine's defaults, on any adapter the platform offers).</param>
	/// <param name="reason">Why there is no device, or null.</param>
	/// <returns>The device, or null.</returns>
	internal static WebGpuViewDevice? CreateOwned(WebGpuDeviceOptions? options, out string? reason)
	{
		var errors = new ConcurrentQueue<string>();
		var uncaptured = options?.UncapturedError;
		var lost = options?.DeviceLost;
		WebGpuViewDevice? view = null;
		var isLost = false;

		// A copy: the application's object is never changed, and neither callback of ours leaks into it. Without
		// options no power preference is named, so a machine with two GPUs keeps the one the platform prefers.
		var effective = new WebGpuDeviceOptions
		{
			RenderPath = options?.RenderPath ?? CodeBrix.GraphicsCore.WebGpu.Native.WebGpuRenderPath.GpuAuto,
			Backends = options?.Backends ?? InstanceBackend.Primary,
			PowerPreference = options?.PowerPreference ?? PowerPreference.Undefined,
			Label = options?.Label,
			RequiredFeatures = options?.RequiredFeatures ?? new List<FeatureName>(),
			RequiredLimits = options?.RequiredLimits,
			UncapturedError = (type, message) =>
			{
				errors.Enqueue(type + ": " + message);
				uncaptured?.Invoke(type, message);
			},
			DeviceLost = (lostReason, message) =>
			{
				// Releasing the device in this object's Dispose reports Destroyed: not a loss. While this object is in
				// use, Destroyed means that somebody else destroyed the device under the view.
				if (lostReason != DeviceLostReason.Destroyed || view is not { IsAvailable: false })
				{
					errors.Enqueue("the device was lost (" + lostReason + "): " + message);
					Volatile.Write(ref isLost, true);
					Volatile.Read(ref view)?.OnLost();
				}

				lost?.Invoke(lostReason, message);
			},
		};

		if (!WebGpuDevice.TryCreate(effective, out var device, out reason))
		{
			return null;
		}

		var created = new WebGpuViewDevice(device, errors);
		Volatile.Write(ref view, created);
		if (Volatile.Read(ref isLost))
		{
			created.OnLost(); // lost before the callback knew this object
		}

		return created;
	}

	private void OnLost()
	{
		_isLost = true;
		Lost?.Invoke();
	}

	/// <summary>Uses a device somebody else owns: the head's. Its errors are the owner's to hear.</summary>
	/// <param name="source">The owner's device, which must be available now.</param>
	/// <returns>The device.</returns>
	internal static WebGpuViewDevice Share(IWebGpuDeviceSource source) => new(source);

	/// <summary>Whether <paramref name="source"/> still hands out the device this object shares.</summary>
	/// <param name="source">The owner's device source.</param>
	/// <returns>True when it is the same device.</returns>
	internal bool IsSameDevice(IWebGpuDeviceSource source) => source.Device == Device;

	/// <summary>
	/// The errors the owned device reported since the last call (validation errors no scope caught, the loss of the
	/// device), oldest first. Always empty for a shared device.
	/// </summary>
	/// <returns>The messages.</returns>
	internal string[] TakeUncapturedErrors()
	{
		if (_uncapturedErrors.IsEmpty)
		{
			return Array.Empty<string>();
		}

		var messages = new List<string>();
		while (_uncapturedErrors.TryDequeue(out var message))
		{
			messages.Add(message);
		}

		return messages.ToArray();
	}

	/// <summary>Releases the owned device, or this object's references on the shared one.</summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		Lost = null;
		if (_shared is not null)
		{
			Wgpu.QueueRelease(Queue);
			Wgpu.DeviceRelease(Device);
			if (!Adapter.IsNull)
			{
				Wgpu.AdapterRelease(Adapter);
			}

			if (!Instance.IsNull)
			{
				Wgpu.InstanceRelease(Instance);
			}
		}

		_owned?.Dispose();
		Queue = Queue.Null;
		Device = Device.Null;
		Adapter = Adapter.Null;
		Instance = Instance.Null;
		Backend = BackendType.Undefined;
		HasUncapturedErrorHandler = false;
	}

	private static string ReadAdapterName(Adapter adapter)
	{
		AdapterInfo info = default;
		if (adapter.IsNull || Wgpu.AdapterGetInfo(adapter, &info) != Status.Success)
		{
			return string.Empty;
		}

		var name = WgpuString.ToManaged(info.Device) ?? string.Empty;
		var driver = WgpuString.ToManaged(info.Description);
		Wgpu.AdapterInfoFreeMembers(info);
		return string.IsNullOrEmpty(driver) ? name : name + " (" + driver + ")";
	}
}
