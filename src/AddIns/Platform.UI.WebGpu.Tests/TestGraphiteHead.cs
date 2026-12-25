#nullable enable

using System;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Graphics;

namespace CodeBrix.Platform.UI.TestHeads;

/// <summary>
/// A stand-in for a head that draws its windows on a GPU: a WebGPU device, a Graphite context and one recorder with an
/// image provider, behind the framework's own seam (<see cref="IHeadGraphiteDevice"/>), and the head's part of a window
/// frame (<see cref="DrawFrame"/>).
/// </summary>
/// <remarks>
/// The device is the platform's software adapter (Mesa's lavapipe on Linux, WARP on Windows) unless a test asks for a
/// graphics card: it needs no screen and no card, and gives the same pixels on every machine with the same adapter. Compiled into
/// the WebGpu and VideoPlayer add-ins' test suites and UIReqs pairs, which each hold a friend grant for the seam. Use one
/// instance on one thread, as a head uses its recorder.
/// </remarks>
internal sealed class TestGraphiteHead : IHeadGraphiteDevice, IDisposable
{
	private Parts? _parts;

	private TestGraphiteHead(Parts parts)
	{
		_parts = parts;
	}

	/// <summary>False makes the head report that it has no device now (its first frame is still to come, or it was lost).</summary>
	internal bool Available { get; set; } = true;

	/// <summary>True hides the recorder although the device is there.</summary>
	internal bool HideRecorder { get; set; }

	public bool IsAvailable => Available && _parts is not null;

	public string? UnavailableReason => IsAvailable ? null : "the window's GPU device does not exist now (test)";

	public Instance Instance => IsAvailable ? _parts!.Device.Instance : Instance.Null;

	public Adapter Adapter => IsAvailable ? _parts!.Device.Adapter : Adapter.Null;

	public Device Device => IsAvailable ? _parts!.Device.Device : Device.Null;

	public Queue Queue => IsAvailable ? _parts!.Device.Queue : Queue.Null;

	public BackendType Backend => IsAvailable ? _parts!.Device.Backend : BackendType.Undefined;

	public bool HasUncapturedErrorHandler => false;

	public SKGraphiteContext? GraphiteContext => IsAvailable ? _parts!.Context : null;

	public SKGraphiteRecorder? Recorder => IsAvailable && !HideRecorder ? _parts!.Recorder : null;

	public event Action<SKGraphiteContext>? DeviceGoingAway;

	/// <summary>Creates the head, or says why this machine cannot.</summary>
	/// <param name="reason">Why there is none, or null.</param>
	/// <param name="sixteenBitTextures">Whether its device is asked for 16-bit unorm textures, as a head's should be:
	/// video of more than eight bits needs them.</param>
	/// <param name="hardware">True for a graphics card (none: no head), false for the software adapter.</param>
	/// <returns>The head, or null.</returns>
	internal static TestGraphiteHead? TryCreate(out string? reason, bool sixteenBitTextures = true, bool hardware = false) =>
		Parts.TryCreate(sixteenBitTextures, hardware, out reason) is { } parts ? new TestGraphiteHead(parts) : null;

	/// <summary>
	/// What a head does when its device is lost: everything on it goes and a new device (on the software adapter) takes its
	/// place.
	/// </summary>
	internal void ReplaceDevice()
	{
		AnnounceGoingAway();
		_parts?.Dispose();
		_parts = Parts.TryCreate(sixteenBitTextures: true, hardware: false, out var reason) ?? throw new InvalidOperationException("No second device: " + reason);
	}

	/// <summary>
	/// Destroys the device the way a head does, saying so first. The head has none from then on, and what is left of the
	/// old one stays: a recorded window frame may still hold a picture of it.
	/// </summary>
	internal void DestroyDevice()
	{
		AnnounceGoingAway();
		Available = false;
		global::CodeBrix.GraphicsCore.WebGpu.Native.WebGpu.DeviceDestroy(_parts!.Device.Device);
	}

	private void AnnounceGoingAway()
	{
		if (_parts is { } parts)
		{
			DeviceGoingAway?.Invoke(parts.Context);
		}
	}

	/// <summary>
	/// Does what a head does for one window frame: records what the window shows into a picture, draws that picture on a
	/// surface of the recorder, snaps, inserts and submits - and then reads the surface back.
	/// </summary>
	/// <param name="width">The window's width in pixels.</param>
	/// <param name="height">The window's height in pixels.</param>
	/// <param name="paint">Paints the window.</param>
	/// <returns>The window's pixels (the caller disposes them).</returns>
	internal SKBitmap DrawFrame(int width, int height, Action<SKCanvas> paint)
	{
		using var pictures = new SKPictureRecorder();
		paint(pictures.BeginRecording(SKRect.Create(0, 0, width, height)));
		using var picture = pictures.EndRecording();

		using var window = SKSurface.Create(_parts!.Recorder, new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
		window.Canvas.Clear(SKColors.Transparent);
		window.Canvas.DrawPicture(picture);
		return Read(window, width, height);
	}

	/// <summary>Submits everything recorded so far and reads a surface of the recorder back.</summary>
	/// <param name="surface">The surface.</param>
	/// <param name="width">Its width.</param>
	/// <param name="height">Its height.</param>
	/// <returns>The pixels (the caller disposes them).</returns>
	internal SKBitmap Read(SKSurface surface, int width, int height)
	{
		using (var recording = _parts!.Recorder.Snap())
		{
			_parts.Context.InsertRecording(recording);
		}

		var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
		var bitmap = new SKBitmap(info);
		var read = false;
		_parts.Context.RequestReadPixels(surface, info, new SKRectI(0, 0, width, height), result =>
		{
			if (result is null)
			{
				return;
			}

			var pixels = bitmap.GetPixelSpan();
			for (var row = 0; row < height; row++)
			{
				result.GetPlaneData(0).Slice(row * result.GetPlaneRowBytes(0), info.RowBytes).CopyTo(pixels[(row * bitmap.RowBytes)..]);
			}

			read = true;
		});
		_parts.Context.Submit(new SKGraphiteSubmitInfo { Sync = true });
		if (read)
		{
			return bitmap;
		}

		bitmap.Dispose();
		throw new InvalidOperationException("The surface could not be read back.");
	}

	public void Dispose()
	{
		AnnounceGoingAway();
		_parts?.Dispose();
		_parts = null;
	}

	// One device's worth of objects, disposed in the order the library asks for.
	private sealed class Parts : IDisposable
	{
		private readonly SKGraphiteImageCache _images = new();

		private Parts(WebGpuDevice device, SKGraphiteContext context)
		{
			Device = device;
			Context = context;
			Recorder = context.CreateRecorder(-1, _images.FindOrCreate);
		}

		internal WebGpuDevice Device { get; }

		internal SKGraphiteContext Context { get; }

		internal SKGraphiteRecorder Recorder { get; }

		internal static Parts? TryCreate(bool sixteenBitTextures, bool hardware, out string? reason)
		{
			var options = new WebGpuDeviceOptions
			{
				RenderPath = hardware ? WebGpuRenderPath.GpuNoFallback : WebGpuRenderPath.Cpu,
				Label = "test head",
			};
			if (sixteenBitTextures)
			{
				options.RequiredFeatures.Add((FeatureName)NativeFeature.TextureFormat16bitNorm);
			}

			if (!WebGpuDevice.TryCreate(options, out var device, out reason))
			{
				return null;
			}

			using var backend = new SKGraphiteDawnBackendContext
			{
				WgpuInstance = device.Instance.Handle,
				WgpuDevice = device.Device.Handle,
				WgpuQueue = device.Queue.Handle,
			};
			if (SKGraphiteContext.CreateDawn(backend) is { } context)
			{
				return new Parts(device, context);
			}

			device.Dispose();
			reason = "SKGraphiteContext.CreateDawn returned null";
			return null;
		}

		public void Dispose()
		{
			_images.Dispose();
			Recorder.Dispose();
			Context.Dispose();
			Device.Dispose();
		}
	}
}
