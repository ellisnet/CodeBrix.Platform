using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Composition.Skia;
using CodeBrix.Platform.UI.Hosting;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Decides what draws the windows, and owns the GPU device: the GPU when the application did not ask for software, the
/// software renderer when there is no usable GPU, and what happens when the GPU is lost while the application runs.
/// </summary>
/// <remarks>
/// The decision is one for the process, except that a window the device cannot show is drawn in software on its own. A
/// window never goes from software back to the GPU.
/// </remarks>
/// <param name="host">The host.</param>
internal sealed class SdlRendering(SdlHost host) : IDisposable
{
	private readonly GpuLossPolicy _lossPolicy = new();
	private readonly GpuUpkeep _upkeep = new();
	private SdlGpuDevice? _gpu;
	private (HostRenderer Renderer, string Reason)? _selection;

	// Set when the GPU failed for good.
	private volatile bool _isGpuGivenUp;

	// Set when too many frames failed in a row on a device that does not call itself lost.
	private bool _isFailing;

	/// <summary>Whether windows are drawn with the GPU, as far as is known now. Can be read from any thread.</summary>
	internal bool IsGpuSelected => !_isGpuGivenUp && Selection.Renderer == HostRenderer.Gpu;

	/// <summary>The GPU device, once a window needed it.</summary>
	internal SdlGpuDevice? Gpu => _gpu;

	private (HostRenderer Renderer, string Reason) Selection => _selection ??= RendererSelection.Choose(
		RendererSelection.Requested,
		Environment.GetEnvironmentVariable(RendererSelection.RendererVariable),
		Environment.GetEnvironmentVariable(RendererSelection.WaylandNoGpuVariable),
		host.VideoDriver == "wayland");

	/// <summary>See <see cref="Graphics.IHeadGraphiteDevice.DeviceGoingAway"/>. It is about the device, whichever window asks.</summary>
	internal event Action<SKGraphiteContext>? DeviceGoingAway;

	/// <summary>Settles which renderer is tried first. Called once, when SDL's video driver is known.</summary>
	internal void Start()
	{
		if (Selection.Renderer == HostRenderer.Software)
		{
			this.LogInfo()?.Info($"The software renderer was chosen by {Selection.Reason}.");
		}
	}

	/// <summary>Creates the renderer of a window.</summary>
	/// <param name="window">The window.</param>
	/// <returns>The renderer.</returns>
	internal ISdlWindowRenderer CreateRenderer(SdlWindow window)
	{
		if (!IsGpuSelected)
		{
			return new SoftwareWindowRenderer();
		}

		if (_gpu is { } gpu)
		{
			var surface = SdlGpuSurface.Create(gpu.Instance, window, out var reason);
			if (surface is not null && surface.TryUse(gpu.Adapter, gpu.Device, out reason))
			{
				return new GraphiteWindowRenderer(gpu, surface);
			}

			surface?.Dispose();
			this.LogWarn()?.Warn($"The GPU cannot draw window {(uint)window.WindowId} ({reason}); this window uses the software renderer.");
			return new SoftwareWindowRenderer();
		}

		_gpu = SdlGpuDevice.TryCreate(window, host.Wake, AnnounceDeviceGoingAway, out var firstSurface, out var failedStep, out var failure);
		if (_gpu is not null)
		{
			return new GraphiteWindowRenderer(_gpu, firstSurface!);
		}

		_isGpuGivenUp = true;
		this.LogWarn()?.Warn($"GPU rendering is not available ({failedStep}: {failure}); using the software renderer.");
		return new SoftwareWindowRenderer();
	}

	/// <summary>Tells the add-ins and the elements that a device is about to go. Called by the device itself.</summary>
	/// <param name="context">The device's Graphite context.</param>
	internal void AnnounceDeviceGoingAway(SKGraphiteContext context)
	{
		foreach (var listener in DeviceGoingAway?.GetInvocationList() ?? [])
		{
			try
			{
				((Action<SKGraphiteContext>)listener)(context);
			}
			catch (Exception e)
			{
				// The device goes all the same, and the others have to know.
				this.LogError()?.Error("An add-in or an element failed to let go of the GPU device.", e);
			}
		}
	}

	/// <summary>Records that a window's frame went to the GPU.</summary>
	/// <param name="nowNs">The current time.</param>
	internal void OnFrameDrawn(ulong nowNs)
	{
		_lossPolicy.OnFrameDrawn();
		_upkeep.OnFrame(nowNs);
	}

	/// <summary>Records that drawing a window's frame with the GPU failed.</summary>
	internal void OnFrameFailed() => _isFailing |= _lossPolicy.OnFrameFailed();

	/// <summary>
	/// Replaces a lost device, or changes to the software renderer. Called between two frames.
	/// </summary>
	/// <remarks>
	/// Every window is recorded again before it is drawn: the framework keeps a recorded picture of each visual, and those
	/// may show images of the device that is gone.
	/// </remarks>
	/// <param name="nowNs">The current time.</param>
	internal void HandleLoss(ulong nowNs)
	{
		if (_gpu is not { } lost || (lost.LostReason ?? (_isFailing ? $"{GpuLossPolicy.FailedFramesLimit} frames in a row failed" : null)) is not { } reason)
		{
			return;
		}

		lost.LogErrors();
		_isFailing = false;
		_gpu = null;
		var decision = _lossPolicy.OnLost(nowNs, lost.WasDestroyed);
		_isGpuGivenUp = decision == GpuLossDecision.Software;
		this.LogWarn()?.Warn($"The GPU device was lost ({reason}); {(_isGpuGivenUp ? "using the software renderer from now on" : "making a new one")}.");

		// Every old surface goes before a new one is made: a window can have only one.
		var windows = host.Windows.Where(static window => window.Renderer is GraphiteWindowRenderer).ToArray();
		foreach (var window in windows)
		{
			window.DisposeRenderer();
		}

		VisualSkiaPlatform.DiscardAllRecordings();
		foreach (var window in windows)
		{
			try
			{
				window.EnsureRenderer();
				window.RecordAgain();
			}
			catch (Exception e)
			{
				this.LogError()?.Error($"Window {(uint)window.WindowId} could not be recorded again.", e);
			}
		}

		// Last, so that the recordings above let go of its images while it still exists.
		lost.Dispose();
	}

	/// <summary>Tidies up the GPU's memory when it is time to.</summary>
	/// <param name="nowNs">The current time.</param>
	/// <returns>When to come back, or null for "not until the next frame".</returns>
	internal ulong? RunUpkeep(ulong nowNs)
	{
		if (_gpu is not { IsUsable: true } gpu)
		{
			return null;
		}

		if (host.Windows.Any(static window => window.IsVisible))
		{
			_upkeep.OnVisible();
		}
		else
		{
			_upkeep.OnAllHidden(nowNs);
		}

		var (cleanUp, dropImages) = _upkeep.TakeDue(nowNs);
		if (cleanUp)
		{
			gpu.CleanUp(dropImages);
			gpu.LogErrors();
		}

		return _upkeep.NextDueNs;
	}

	/// <summary>Gives back what GPU memory can be given back: the system is short of memory.</summary>
	internal void OnLowMemory()
	{
		if (_gpu is { IsUsable: true } gpu)
		{
			gpu.CleanUp(dropImages: true);
		}
	}

	/// <inheritdoc />
	public void Dispose()
	{
		_gpu?.Dispose();
		_gpu = null;
	}
}
