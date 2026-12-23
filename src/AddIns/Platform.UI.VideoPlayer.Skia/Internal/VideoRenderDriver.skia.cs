using System;
using System.Threading;
using Microsoft.Extensions.Logging;
using Windows.Foundation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using CodeBrix.Platform.Extensions;
using CodeBrix.Platform.Extensions.Logging;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Graphics;
using CodeBrix.VideoPlayback.GraphicsCore;
using CodeBrix.VideoPlayback.Rendering;
using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.VideoPlayer.Skia.Internal;

/// <summary>
/// Drives one composed video frame at a time onto the <see cref="VideoSurfaceElement"/>, on the
/// user-interface thread, on either render path.
/// </summary>
/// <remarks>
/// <para>
/// The playback presenter owns the composition; this class is the ADAPTER that decides when a frame is composed and
/// how its picture reaches the surface element.
/// </para>
/// <list type="number">
/// <item>Frame notifications arrive on the decode thread and are coalesced to a single queued tick, latest wins, so a
/// slow user-interface thread never accumulates a backlog.</item>
/// <item><b>On the processor</b> the tick composes the frame, copies it once into a reference-counted BGRA buffer no
/// picture is still using (<see cref="VideoFrameReadback"/>), wraps that with no further copy and presents it. The
/// previous picture is disposed by the surface element under its own gate, and its buffer is freed or reused only once
/// Skia - including a recorded window frame replayed later - has let go of it.</item>
/// <item><b>On the graphics device</b> - the head's own, handed out by <see cref="IHeadGraphiteDevice"/> - the tick only
/// asks for a paint, and the frame is composed INSIDE that paint (<see cref="PaintLive"/>), on the Graphite context the
/// window itself is drawn with. The presenter submits each composition through a recorder of its own, so the finished
/// picture is on the device before the head submits the window frame that shows it. The picture never leaves the device,
/// and no frame is composed that no paint asked for.</item>
/// <item>The head's device is looked up on the first frame after the element is loaded and has a live XamlRoot, and
/// asked again on every frame whether it is there: a device that is lost sends the player to the processor (under
/// GpuAuto), and one that comes back brings it back. One informational log line says which is in use and why.</item>
/// <item>Teardown happens when the element leaves the visual tree, NOT at disposal: continued dispatcher posting after
/// the last window closed can keep a head's message loop from draining, and the device goes with the window. A volatile
/// detached flag turns an already-queued tick into a no-op, and re-entering the tree re-arms driving.</item>
/// <item>A paused present is available so a seek reaches the screen with playback stopped - and,
/// when there is nothing to decode, it rebuilds the picture from the frame already on screen, so a
/// change to the effect chain or the layers reaches a paused screen too.</item>
/// <item>Whether the graphics path came up is what the element reports as its active render
/// path, and the presented picture is the screenshot hook.</item>
/// </list>
/// <para>
/// The presenter is recreated after a detach rather than kept. Nothing is lost - the mailbox it reads belongs to the
/// playback session, so the picture simply resumes.
/// </para>
/// </remarks>
internal sealed class VideoRenderDriver : IVideoLiveSource, IDisposable
{
	private readonly FrameworkElement _owner;
	private readonly VideoSurfaceElement _surface;
	private readonly Action<GraphicsCoreVideoPresenter> _configurePresenter;
	private readonly Action _renderPathSettled;
	private readonly Action<string, Exception?> _reportFailure;

	private GraphicsCoreVideoPresenter? _presenter;
	private IHeadGraphiteDevice? _head;
	private bool _headResolved;
	private bool? _loggedGpu;

	// The processor readback targets. Reference-counted, not two alternating bitmaps: the heads may
	// replay a recorded window frame (with an older picture in it) after later frames, a resize or a
	// teardown, so a buffer is reused only once no picture draws it. Used on the UI thread.
	private readonly VideoFrameReadback _readback = new();

	private int _tickScheduled;

	// Set by PresentPausedFrame, cleared by the frame that honours it: a request to rebuild the
	// picture from the frame already on screen, for a change (an effect, a layer, whether effects
	// are allowed on the processor) that has to reach a PAUSED screen with nothing decoding.
	private int _recomposeRequested;

	private bool _disposed;

	// True while the owning element is off the visual tree (window closing or page navigated away).
	// Set on the UI thread; read from the UI thread and from the decode thread, so volatile.
	private volatile bool _detached;

	/// <summary>Creates the driver for one <see cref="VideoPlayer"/> element.</summary>
	/// <param name="owner">The element whose dispatcher, XamlRoot and loaded state drive the frames.</param>
	/// <param name="surface">The element the composed picture is presented to.</param>
	/// <param name="configurePresenter">
	/// Applies the owning element's settings (render path, effects, layers, event hooks, the
	/// session mailbox) to a freshly created presenter.
	/// </param>
	/// <param name="renderPathSettled">Called after every resolve so the element can publish what is running.</param>
	/// <param name="reportFailure">Called with a message a person can act on when a frame cannot be produced.</param>
	public VideoRenderDriver(
		FrameworkElement owner,
		VideoSurfaceElement surface,
		Action<GraphicsCoreVideoPresenter> configurePresenter,
		Action renderPathSettled,
		Action<string, Exception?> reportFailure)
	{
		_owner = owner;
		_surface = surface;
		_configurePresenter = configurePresenter;
		_renderPathSettled = renderPathSettled;
		_reportFailure = reportFailure;

		_owner.Loaded += OnOwnerLoaded;
		_owner.Unloaded += OnOwnerUnloaded;
	}

	/// <summary>
	/// The presenter currently composing frames, creating one if there is none. Null only after
	/// disposal.
	/// </summary>
	public GraphicsCoreVideoPresenter? Presenter
	{
		get
		{
			if (_disposed)
			{
				return null;
			}

			if (_presenter is null)
			{
				var presenter = new GraphicsCoreVideoPresenter();
				presenter.Invalidated += OnPresenterInvalidated;
				_presenter = presenter;
				_configurePresenter(presenter);
			}

			return _presenter;
		}
	}

	/// <summary>
	/// Asks for one frame to be produced and presented, whether or not playback is running -
	/// the paused present, for a seek or a settings change that has to reach the screen.
	/// </summary>
	/// <remarks>
	/// A seek produces a new frame, which the next frame composes as usual. A change to the effect
	/// chain, the layers or whether effects are allowed on the processor produces NOTHING to decode,
	/// so this also asks the presenter to build the picture again from the frame it is still holding
	/// (<see cref="GraphicsCoreVideoPresenter.Recompose"/>) - exactly where an ordinary composition runs. Without that a grade dialled
	/// in while paused would not reach the screen until the next seek or Play.
	/// </remarks>
	public void PresentPausedFrame()
	{
		Interlocked.Exchange(ref _recomposeRequested, 1);
		RequestTick();
	}

	/// <summary>
	/// Settles the render path now and publishes it, rather than waiting for the next frame.
	/// </summary>
	public void ResolveRenderPath()
	{
		if (_disposed || Presenter is not { } presenter)
		{
			return;
		}

		if (presenter.RenderPath != VideoRenderPath.Cpu)
		{
			FollowHead(presenter);

			if (!_headResolved)
			{
				// The element is not loaded yet, so the head has not even been asked. Settling now would
				// report a fallback - or, under GpuNoFallback, refuse outright - for a device that may
				// well be there. The first frame settles it instead.
				return;
			}
		}

		try
		{
			presenter.ResolveRenderPath();
		}
		catch (Exception e)
		{
			// GpuNoFallback with no usable graphics device. That setting exists to say so rather
			// than degrade quietly, so the message goes to the application.
			_reportFailure(e.Message, e);
		}

		_renderPathSettled();
	}

	/// <summary>Drops the picture on screen and the readback buffers behind it.</summary>
	public void ClearPresentedFrame()
	{
		_surface.ClearFrame();
	}

	// Decode thread, once per decoded frame. Coalesce to a single queued tick so a slow UI thread
	// never accumulates a backlog of frames.
	private void OnPresenterInvalidated(object? sender, EventArgs e) => RequestTick();

	private void RequestTick()
	{
		if (_disposed || _detached || Interlocked.CompareExchange(ref _tickScheduled, 1, 0) != 0)
		{
			return;
		}

		var dispatcherQueue = _owner.DispatcherQueue;
		if (dispatcherQueue is null || !dispatcherQueue.TryEnqueue(Tick))
		{
			Interlocked.Exchange(ref _tickScheduled, 0);
		}
	}

	private void Tick()
	{
		Interlocked.Exchange(ref _tickScheduled, 0);
		RunFrame();
	}

	// UI thread. One frame: composed and presented here on the processor, asked for as a paint on the
	// graphics path. The detached guard covers every frame driver - a tick that was already queued when
	// the element unloaded included - so nothing happens against a window that is going away.
	private void RunFrame()
	{
		if (_disposed || _detached || Presenter is not { } presenter)
		{
			return;
		}

		try
		{
			// A player asked for the processor path never looks at the head's device at all: that is
			// what Cpu means.
			if (presenter.RenderPath != VideoRenderPath.Cpu)
			{
				FollowHead(presenter);
				if (!_headResolved)
				{
					// The element is not loaded yet; try again on the next frame notification.
					return;
				}
			}

			var before = presenter.ActiveRenderPath;
			if (presenter.ResolveRenderPath() == VideoRenderBackend.Gpu)
			{
				if (before != VideoRenderBackend.Gpu)
				{
					_renderPathSettled();
				}

				_surface.PresentLive(this);
				return;
			}

			ComposeAndPresent(presenter);
		}
		catch (Exception e)
		{
			_reportFailure(e.Message, e);
		}
	}

	// UI thread, processor path. One composition, one readback, one present.
	private void ComposeAndPresent(GraphicsCoreVideoPresenter presenter)
	{
		var before = presenter.ActiveRenderPath;
		var effectsBefore = presenter.EffectsActive;

		ComposeNewest(presenter);

		if (presenter.ActiveRenderPath != before || presenter.EffectsActive != effectsBefore)
		{
			_renderPathSettled();
		}

		if (!presenter.HasComposedFrame)
		{
			return;
		}

		var image = presenter.CurrentImage;
		if (image is not null)
		{
			// The presenter OWNS this image and replaces it at the next composition, so it is read
			// and let go, never held and never disposed here.
			ReadbackAndPresent(image);
		}
	}

	// UI thread. The newest decoded frame, or - when that is asked for and there is none - the frame on screen again.
	private void ComposeNewest(GraphicsCoreVideoPresenter presenter)
	{
		// Consumed whether or not it is needed: a request that arrived while a new frame was already
		// waiting is satisfied by composing that frame, which uses the new settings anyway.
		var recomposeRequested = Interlocked.Exchange(ref _recomposeRequested, 0) != 0;

		if (!presenter.Update() && recomposeRequested && presenter.HasComposedFrame)
		{
			// Nothing was decoded, so the picture on screen is the only one there is: build it again
			// through the settings as they now stand. Recompose raises Invalidated, which costs one
			// extra tick that finds an empty mailbox and re-presents the same picture - a frame's
			// work, once, in exchange for keeping the coalescing rule simple and thread-safe.
			presenter.Recompose();
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Nothing here may raise an event or write a dependency property: the framework is in the middle of recording the
	/// window. What there is to say goes through the dispatcher.
	/// </remarks>
	public bool PaintLive(SKCanvas canvas, Size area, Stretch stretch)
	{
		if (_disposed || _detached || _presenter is not { } presenter)
		{
			return false;
		}

		try
		{
			FollowHead(presenter);
			if (presenter.GraphicsContext is null)
			{
				// The device went away since the tick asked for this paint. The next tick is the processor's.
				PresentPausedFrame();
				return false;
			}

			// Draw takes the newest frame itself, so nothing else may do it here in the ordinary case: a frame that arrived
			// in between would be composed too, and one paint would cost two. Only a picture that has to be built again,
			// or the very first one, whose size is not known yet, is composed beforehand.
			if (Volatile.Read(ref _recomposeRequested) != 0 || !presenter.HasComposedFrame)
			{
				ComposeNewest(presenter);
				if (!presenter.HasComposedFrame)
				{
					return false;
				}
			}

			// The surface element works out the letterboxing, so the presenter fills the rectangle it is given. Draw, not
			// CurrentImage: it puts the composed surface itself into the window, where an image would be a copy of it.
			// Once more when the frame Draw took has another size than the one before it.
			int width, height;
			do
			{
				(width, height) = (presenter.ComposedWidth, presenter.ComposedHeight);
				canvas.Clear(SKColors.Black);
				presenter.Draw(canvas, VideoSurfaceElement.ComputeDestinationRect(width, height, area, stretch), VideoStretch.Fill);
			}
			while (presenter.ComposedWidth != width || presenter.ComposedHeight != height);

			return true;
		}
		catch (Exception e)
		{
			_owner.DispatcherQueue?.TryEnqueue(() => _reportFailure(e.Message, e));
			return false;
		}
	}

	/// <inheritdoc/>
	public SKImage? CaptureLiveFrame() =>
		_disposed || _detached || _presenter is not { GraphicsContext: not null } presenter ? null : presenter.CaptureComposedFrame();

	// UI thread. Reads the frame into a buffer no picture is using, wraps it with no copy, and presents it.
	private void ReadbackAndPresent(SKImage image)
	{
		if (image.Width <= 0 || image.Height <= 0)
		{
			return;
		}

		if (_readback.Read(image) is not { } picture)
		{
			if (this.Log().IsEnabled(LogLevel.Warning))
			{
				this.Log().Warn("The composed video frame could not be read back for presentation.");
			}
			return;
		}

		_surface.PresentFrame(picture);
	}

	// UI thread. Gives the presenter the Graphite context the head draws the window with - or takes it away when there is
	// none (any more). A resolved head is live, so this is asked before every frame: the context is a different object
	// after the head replaced a lost device, and everything made with the old one goes.
	private void FollowHead(GraphicsCoreVideoPresenter presenter)
	{
		if (!_headResolved)
		{
			// Before the element is loaded there is no window to ask about; the next frame tries again.
			if (!_owner.IsLoaded || _owner.XamlRoot is not { } xamlRoot)
			{
				return;
			}

			_head = ApiExtensibility.CreateInstance<IHeadGraphiteDevice>(xamlRoot, out var resolved) ? resolved : null;
			_headResolved = true;
		}

		var context = _head is { IsAvailable: true, GraphiteContext: { IsDeviceLost: false } live } ? live : null;
		if (!ReferenceEquals(presenter.GraphicsContext, context))
		{
			presenter.UseGpu(context);

			// The picture on screen is the other device's (or the processor's): built again from the frame still held.
			Interlocked.Exchange(ref _recomposeRequested, 1);
		}

		LogGpu(context is not null);
	}

	private void LogGpu(bool available)
	{
		if (_loggedGpu == available || !this.Log().IsEnabled(LogLevel.Information))
		{
			return;
		}

		_loggedGpu = available;
		this.Log().Info(available
			? $"Video is rendered on the head's graphics device ({_head!.Backend})."
			: "Video is rendered on the processor: "
				+ (_head is null ? "this head draws its windows on the processor." : _head.UnavailableReason ?? "the head has no graphics device now."));
	}

	// UI thread. The element re-entered the visual tree after a detach: resume frame driving. The head's
	// device is asked for again on the next frame (it may be another window's).
	private void OnOwnerLoaded(object sender, RoutedEventArgs e)
	{
		if (_disposed || !_detached)
		{
			return;
		}

		_detached = false;

		// Re-create the presenter (the old one went at the detach) and ask for one frame,
		// so a paused player shows its picture again straight away.
		_ = Presenter;
		RequestTick();
	}

	// UI thread. The element left the visual tree: the window is closing or the page navigated
	// away. See the class remarks for why this cannot wait until disposal.
	private void OnOwnerUnloaded(object sender, RoutedEventArgs e)
	{
		if (_disposed || _detached)
		{
			return;
		}

		_detached = true; // an already-queued tick becomes a no-op
		ReleaseRenderResources();
	}

	// UI thread. The presenter's composition surface and textures go; the context they were made on is the head's.
	private void ReleaseRenderResources()
	{
		_surface.ClearFrame();

		var presenter = _presenter;
		_presenter = null;
		if (presenter is not null)
		{
			presenter.Invalidated -= OnPresenterInvalidated;
			presenter.Dispose();
		}

		_head = null;
		_headResolved = false;
		_loggedGpu = null;
	}

	/// <summary>
	/// Releases the driver's resources: unhooks the element's events and disposes the presenter and the readback
	/// buffers.
	/// </summary>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;

		_owner.Loaded -= OnOwnerLoaded;
		_owner.Unloaded -= OnOwnerUnloaded;

		ReleaseRenderResources();

		// A buffer a recorded picture still draws is freed by that picture, not here.
		_readback.Dispose();
	}
}
