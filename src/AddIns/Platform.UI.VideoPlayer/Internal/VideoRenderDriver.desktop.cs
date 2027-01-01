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

namespace CodeBrix.Platform.UI.VideoPlay.Internal;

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
/// asks for a paint (<see cref="PaintLive"/>), and the paint draws the picture. The picture never leaves the device. Who
/// composes it is the application's choice (<see cref="ComposeOffThread"/>):
/// <list type="bullet">
/// <item><b>Off the UI thread</b>, the default: the presenter composes on a thread of its own and asks for the tick when a
/// picture is finished; the paint hands its recorded work to the head's context, which submits it with the window frame.
/// With a layer or a <see cref="VideoPlayer.Composing"/> handler, and for a picture that is not ready when a window is
/// painted for the first time in a while, the frame is composed inside the paint.</item>
/// <item><b>On the window's recorder</b>: the frame is composed inside the paint, with the very recorder the window itself is
/// drawn with. Nothing is submitted here: the head submits the recorder once per window frame. Composing in the tick
/// instead would pile uploads into that recorder whenever the window is not being drawn (minimised, covered).</item>
/// </list></item>
/// <item>The head's device is looked up on the first frame after the element is loaded and has a live XamlRoot, and
/// asked again on every frame whether it is there: a device that is lost sends the player to the processor (under
/// GpuAuto), and one that comes back brings it back. One informational log line says which is in use and why. The head
/// says so before it gives a device up (<see cref="IHeadGraphiteDevice.DeviceGoingAway"/>), and the presenter has let go of
/// it, its own thread included, when that call returns.</item>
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
	private bool _composeOffThread = true;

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
	/// Whether the presenter composes on a thread of its own (true, the default) or on the recorder the window is drawn
	/// with. Set on the UI thread at any time; the next paint does as it says. Without a graphics device it means nothing.
	/// </summary>
	public bool ComposeOffThread
	{
		get => _composeOffThread;
		set
		{
			if (_composeOffThread == value)
			{
				return;
			}

			_composeOffThread = value;

			// A paused video on the graphics device has no next paint coming. Where there is no such picture there is
			// nothing to change.
			if (_surface.IsLive)
			{
				RequestTick();
			}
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
			var settled = presenter.ResolveRenderPath();

			// On the head's device the presenter always draws live - also a video the device could not compose, which
			// GpuAuto moved to the processor: its picture still has to become a texture of the window's device.
			if (presenter.GraphicsContext is not null)
			{
				if (before != settled)
				{
					_renderPathSettled();
				}

				// A paint that came late has shown this picture already. Painting the window again for nothing would cost the
				// next picture its turn.
				if (!_surface.IsLive || presenter.HasNewerFrame || Volatile.Read(ref _recomposeRequested) != 0 || before != settled)
				{
					_surface.PresentLive(this);
				}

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
	public bool PaintLive(GfxCanvas canvas, Size area, Stretch stretch)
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

			ComposeNewest(presenter);
			if (!presenter.HasComposedFrame)
			{
				return false;
			}

			// The surface element works out the letterboxing, so the presenter fills the rectangle it is given. It puts the
			// composed surface itself into the window; CurrentImage would be a copy of it.
			var destination = VideoSurfaceElement.ComputeDestinationRect(presenter.ComposedWidth, presenter.ComposedHeight, area, stretch);
			canvas.Clear(GfxColors.Black);
			presenter.DrawComposedFrame(canvas, destination, VideoStretch.Fill);
			return true;
		}
		catch (Exception e)
		{
			_owner.DispatcherQueue?.TryEnqueue(() => _reportFailure(e.Message, e));
			return false;
		}
	}

	/// <inheritdoc/>
	public GfxImage? CaptureLiveFrame() =>
		_disposed || _detached || _presenter is not { GraphicsContext: not null } presenter ? null : presenter.CaptureComposedFrame();

	// UI thread. Reads the frame into a buffer no picture is using, wraps it with no copy, and presents it.
	private void ReadbackAndPresent(GfxImage image)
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

	// UI thread. Asked before every frame: a resolved head is live, and the application may have changed its mind.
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
			if (_head is not null)
			{
				_head.DeviceGoingAway += OnDeviceGoingAway;
			}
		}

		if (UseDeviceOf(_head, presenter, _composeOffThread))
		{
			// The picture on screen belongs to what was used before: built again from the frame still held.
			Interlocked.Exchange(ref _recomposeRequested, 1);
		}

		LogGpu(presenter.GraphicsContext is not null);
	}

	/// <summary>
	/// Gives the presenter what the head draws the window with, for the way of composing that is wanted - or takes it away
	/// when there is nothing (any more). On the UI thread, before every frame: context and recorder are different objects
	/// after the head replaced a lost device, and everything made with the old ones goes.
	/// </summary>
	/// <param name="head">The head's device, or null when the window has none.</param>
	/// <param name="presenter">The presenter.</param>
	/// <param name="composeOffThread">True for a thread of the presenter's own, false for the window's recorder.</param>
	/// <returns>Whether the presenter composes with something else than before.</returns>
	internal static bool UseDeviceOf(IHeadGraphiteDevice? head, GraphicsCoreVideoPresenter presenter, bool composeOffThread)
	{
		var context = head is { IsAvailable: true, GraphiteContext: { IsDeviceLost: false } live } ? live : null;
		var recorder = context is null || composeOffThread ? null : head!.Recorder;
		var changed = !ReferenceEquals(presenter.GraphicsContext, context) || !ReferenceEquals(presenter.GraphicsRecorder, recorder);
		if (changed)
		{
			if (recorder is null)
			{
				presenter.UseGpu(context);
			}
			else
			{
				presenter.UseGpu(context, recorder);
			}
		}

		presenter.ComposeOffThread = composeOffThread;
		return changed;
	}

	/// <summary>
	/// Takes a device that is about to go away from the presenter, if it uses that one. The presenter may be composing on
	/// a thread of its own, and a device that is destroyed under that thread ends the process; this returns once the
	/// thread is done with it. The frame is kept, so the picture can be built again.
	/// </summary>
	/// <param name="context">The device's Graphite context.</param>
	/// <param name="presenter">The presenter.</param>
	/// <returns>Whether the presenter used that device.</returns>
	internal static bool LetGoOf(GfxGpuContext context, GraphicsCoreVideoPresenter presenter)
	{
		if (!ReferenceEquals(presenter.GraphicsContext, context))
		{
			return false;
		}

		presenter.UseGpu(null);
		return true;
	}

	// The head's main thread, which is this element's. The next frame finds out what the window is drawn with then.
	private void OnDeviceGoingAway(GfxGpuContext context)
	{
		if (_presenter is { } presenter && LetGoOf(context, presenter))
		{
			Interlocked.Exchange(ref _recomposeRequested, 1);
		}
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

	// UI thread. The element entered the visual tree. After a detach, resume frame driving: the head's device is
	// asked for again on the next frame (it may be another window's).
	private void OnOwnerLoaded(object sender, RoutedEventArgs e)
	{
		if (_disposed)
		{
			return;
		}

		if (!_detached)
		{
			// The first time. A frame that was decoded before could not be drawn yet, and a clip that is not
			// playing decodes no other one: ask for it again.
			RequestTick();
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

	// UI thread. The presenter's composition surface and textures go; the context and the recorder are the head's.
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

		if (_head is not null)
		{
			_head.DeviceGoingAway -= OnDeviceGoingAway;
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
