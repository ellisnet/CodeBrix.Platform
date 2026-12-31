using System;
using System.Diagnostics;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Imaging.Drawing;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// Shows a <see cref="DrawingSession"/> of CodeBrix.Imaging.Drawing: the drawing is fitted into the element and drawn at the
/// window's full resolution, is drawn again whenever the session asks, takes the pointer's strokes, and plays its time.
/// </summary>
/// <remarks>
/// <code>
/// &lt;g:DrawingView Session="{x:Bind ViewModel.Session}" IsPlaying="True" /&gt;
/// </code>
/// <para>
/// The session is drawn over what is behind the element: its <see cref="DrawingSession.SurfaceClearColor"/> fills the element
/// first unless it is transparent, which is its default. The element does not create the session and does not dispose it. Use
/// the session on the user-interface thread while an element shows it.
/// </para>
/// </remarks>
[Bindable]
public sealed partial class DrawingView : GfxCanvasElement
{
	private readonly DispatcherQueue _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
	private DrawingSession _session;
	private bool _isListening;
	private bool _isFollowingSession;
	private bool _isReverting;
	private bool _isInTree;
	private bool _hasLeftTree;
	private bool _isClockRunning;
	private long _lastTick;
	private uint? _pointer;

	/// <summary>Creates the element.</summary>
	/// <exception cref="PlatformNotSupportedException">This platform has no <see cref="GfxCanvasElement"/>.</exception>
	public DrawingView()
	{
		Loaded += OnLoaded;
		Unloaded += OnUnloaded;
		PointerPressed += OnPointerPressed;
		PointerMoved += OnPointerMoved;
		PointerReleased += OnPointerReleased;
		PointerCanceled += OnPointerLost;
		PointerCaptureLost += OnPointerLost;
	}

	/// <summary>Identifies the <see cref="Session"/> dependency property.</summary>
	public static readonly DependencyProperty SessionProperty = DependencyProperty.Register(
		nameof(Session), typeof(DrawingSession), typeof(DrawingView),
		new PropertyMetadata(null, static (o, e) => ((DrawingView)o).OnSessionChanged(e.NewValue as DrawingSession)));

	/// <summary>
	/// The drawing; <see langword="null"/>, the default, shows nothing. <see cref="Time"/> takes the time of a session that is
	/// set. The application owns the session and disposes it.
	/// </summary>
	public DrawingSession Session
	{
		get => (DrawingSession)GetValue(SessionProperty);
		set => SetValue(SessionProperty, value);
	}

	/// <summary>Identifies the <see cref="IsPlaying"/> dependency property.</summary>
	public static readonly DependencyProperty IsPlayingProperty = DependencyProperty.Register(
		nameof(IsPlaying), typeof(bool), typeof(DrawingView),
		new PropertyMetadata(false, static (o, _) => ((DrawingView)o).UpdateClock()));

	/// <summary>
	/// Whether <see cref="Time"/> runs with the clock; the default is false. It runs while the element is in a window and has a
	/// session. A session has no length, so it does not end by itself: set <see cref="Time"/> back for a loop.
	/// </summary>
	public bool IsPlaying
	{
		get => (bool)GetValue(IsPlayingProperty);
		set => SetValue(IsPlayingProperty, value);
	}

	/// <summary>Identifies the <see cref="Time"/> dependency property.</summary>
	public static readonly DependencyProperty TimeProperty = DependencyProperty.Register(
		nameof(Time), typeof(double), typeof(DrawingView),
		new PropertyMetadata(0.0, static (o, e) => ((DrawingView)o).OnTimeChanged((double)e.OldValue, (double)e.NewValue)));

	/// <summary>
	/// The moment of the drawing that is shown, in seconds: the session's own <see cref="DrawingSession.Time"/>. Setting it sets
	/// the session's, and it follows when the application or the clock sets the session's. Bind it two-way.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
	public double Time
	{
		get => (double)GetValue(TimeProperty);
		set => SetValue(TimeProperty, value);
	}

	/// <summary>Identifies the <see cref="PlaybackRate"/> dependency property.</summary>
	public static readonly DependencyProperty PlaybackRateProperty = DependencyProperty.Register(
		nameof(PlaybackRate), typeof(double), typeof(DrawingView),
		new PropertyMetadata(1.0, static (o, e) => ((DrawingView)o).OnPlaybackRateChanged((double)e.OldValue, (double)e.NewValue)));

	/// <summary>How many seconds of the drawing pass in one second of the clock; the default is 1. 0 stands still, and a negative
	/// rate runs backwards.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is not finite.</exception>
	public double PlaybackRate
	{
		get => (double)GetValue(PlaybackRateProperty);
		set => SetValue(PlaybackRateProperty, value);
	}

	/// <summary>Identifies the <see cref="IsInputEnabled"/> dependency property.</summary>
	public static readonly DependencyProperty IsInputEnabledProperty = DependencyProperty.Register(
		nameof(IsInputEnabled), typeof(bool), typeof(DrawingView),
		new PropertyMetadata(true, static (o, e) => ((DrawingView)o).OnIsInputEnabledChanged((bool)e.NewValue)));

	/// <summary>
	/// Whether the pointer draws: a press, its moves and its release go to the session, which draws a stroke on its active layer;
	/// the default is true. A session without a layer takes no strokes, and input it does not take goes on to the element's
	/// parents.
	/// </summary>
	public bool IsInputEnabled
	{
		get => (bool)GetValue(IsInputEnabledProperty);
		set => SetValue(IsInputEnabledProperty, value);
	}

	/// <inheritdoc/>
	protected override void RenderOverride(GfxCanvas canvas, Size area)
	{
		ArgumentNullException.ThrowIfNull(canvas);
		if (_session is not { IsDisposed: false } session || area.Width <= 0 || area.Height <= 0)
		{
			return;
		}

		// Not with the session's own clearing: that replaces the pixels, and with them what is behind the element.
		var clearColor = session.GetSurfaceClearColorAsGfx();
		if (clearColor.Alpha > 0)
		{
			using var paint = new GfxPaint { Color = clearColor };
			canvas.DrawRect(0, 0, (float)area.Width, (float)area.Height, paint);
		}

		// The session renders its layers into bitmaps of the size it is given, so it gets the size in pixels.
		var scale = XamlRoot?.RasterizationScale ?? 1.0;
		var width = Math.Max(1, (int)Math.Round(area.Width * scale));
		var height = Math.Max(1, (int)Math.Round(area.Height * scale));
		var restore = canvas.Save();
		canvas.Scale((float)(area.Width / width), (float)(area.Height / height));
		session.Render(canvas, new GfxImageInfo(width, height), clearCanvas: false);
		canvas.RestoreToCount(restore);
	}

	/// <summary>Moves the time on by some seconds of the clock.</summary>
	/// <param name="seconds">The seconds.</param>
	internal void Advance(double seconds)
	{
		if (_session is { IsDisposed: false })
		{
			var time = Time + seconds * PlaybackRate;
			if (double.IsFinite(time))
			{
				Time = time;
			}
		}
	}

	/// <summary>A pointer was pressed on the element.</summary>
	/// <param name="pointerId">The pointer.</param>
	/// <param name="position">Where, in the element's coordinates.</param>
	/// <returns>True when a stroke was begun.</returns>
	internal bool Press(uint pointerId, Point position)
	{
		if (!IsInputEnabled || _pointer is not null || _session is not { IsDisposed: false } session
			|| !session.PointerPressed(ToGfx(position), ViewSize))
		{
			return false;
		}

		_pointer = pointerId;
		return true;
	}

	/// <summary>A pointer moved.</summary>
	/// <param name="pointerId">The pointer.</param>
	/// <param name="position">Where to.</param>
	/// <returns>True when it is the one that draws.</returns>
	internal bool Move(uint pointerId, Point position)
	{
		if (_pointer != pointerId)
		{
			return false;
		}

		if (_session is { IsDisposed: false } session)
		{
			session.PointerMoved(ToGfx(position), ViewSize);
		}

		return true;
	}

	/// <summary>The pointer that draws was released, or taken away.</summary>
	/// <param name="pointerId">The pointer.</param>
	/// <param name="keepStroke">True to complete the stroke, false to discard it.</param>
	/// <returns>True when it was the one that draws.</returns>
	internal bool EndStroke(uint pointerId, bool keepStroke)
	{
		if (_pointer != pointerId)
		{
			return false;
		}

		_pointer = null;
		if (_session is { IsDisposed: false } session)
		{
			if (keepStroke)
			{
				session.PointerReleased();
			}
			else
			{
				session.PointerCanceled();
			}
		}

		return true;
	}

	private GfxSize ViewSize => new((float)ActualWidth, (float)ActualHeight);

	private static GfxPoint ToGfx(Point point) => new((float)point.X, (float)point.Y);

	private void OnSessionChanged(DrawingSession session)
	{
		DiscardStroke();
		Listen(false);
		_session = session;
		Listen(true);
		FollowSession();
		UpdateClock();
		Invalidate();
	}

	// A session may outlive the element, so an element that left its window does not listen. It catches up when it is back.
	private void Listen(bool listen)
	{
		listen &= !_hasLeftTree;
		if (_session is null || listen == _isListening)
		{
			return;
		}

		_isListening = listen;
		if (listen)
		{
			_session.RedrawRequested += OnRedrawRequested;
		}
		else
		{
			_session.RedrawRequested -= OnRedrawRequested;
		}
	}

	private void OnRedrawRequested(object sender, EventArgs e)
	{
		if (_dispatcherQueue is null || _dispatcherQueue.HasThreadAccess)
		{
			FollowSession();
			Invalidate();
		}
		else
		{
			_dispatcherQueue.TryEnqueue(() =>
			{
				FollowSession();
				Invalidate();
			});
		}
	}

	private void FollowSession()
	{
		if (_session is { IsDisposed: false } session && session.Time != Time)
		{
			_isFollowingSession = true;
			try
			{
				Time = session.Time;
			}
			finally
			{
				_isFollowingSession = false;
			}
		}
	}

	private void OnTimeChanged(double oldValue, double newValue)
	{
		if (!Validate(newValue, () => Time = oldValue, nameof(Time)))
		{
			return;
		}

		// Setting the session's time raises RedrawRequested, which draws.
		if (!_isFollowingSession && _session is { IsDisposed: false } session && session.Time != newValue)
		{
			session.Time = newValue;
		}
	}

	private void OnPlaybackRateChanged(double oldValue, double newValue) =>
		Validate(newValue, () => PlaybackRate = oldValue, nameof(PlaybackRate));

	// A value that is not finite is put back and refused, as WebGpuRenderView does for its frame rate.
	private bool Validate(double value, Action putBack, string name)
	{
		if (_isReverting)
		{
			return false;
		}

		if (double.IsFinite(value))
		{
			return true;
		}

		_isReverting = true;
		try
		{
			putBack();
		}
		finally
		{
			_isReverting = false;
		}

		throw new ArgumentOutOfRangeException(name, value, $"{name} must be a finite number.");
	}

	private void OnIsInputEnabledChanged(bool isEnabled)
	{
		if (!isEnabled)
		{
			DiscardStroke();
		}
	}

	private void OnLoaded(object sender, RoutedEventArgs e)
	{
		_isInTree = true;
		_hasLeftTree = false;
		Listen(true);
		FollowSession();
		UpdateClock();
		Invalidate();
	}

	private void OnUnloaded(object sender, RoutedEventArgs e)
	{
		_isInTree = false;
		_hasLeftTree = true;
		DiscardStroke();
		Listen(false);
		UpdateClock();
	}

	private void UpdateClock()
	{
		var run = IsPlaying && _isInTree && _session is not null;
		if (run == _isClockRunning)
		{
			return;
		}

		_isClockRunning = run;
		if (run)
		{
			_lastTick = Stopwatch.GetTimestamp();
			CompositionTarget.Rendering += OnTick;
		}
		else
		{
			CompositionTarget.Rendering -= OnTick;
		}
	}

	private void OnTick(object sender, object e)
	{
		var now = Stopwatch.GetTimestamp();
		var seconds = Stopwatch.GetElapsedTime(_lastTick, now).TotalSeconds;
		_lastTick = now;
		Advance(seconds);
	}

	private void DiscardStroke()
	{
		if (_pointer is { } pointerId)
		{
			EndStroke(pointerId, keepStroke: false);
			ReleasePointerCaptures();
		}
	}

	private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
	{
		var point = e.GetCurrentPoint(this);
		if (point.Properties.IsRightButtonPressed || point.Properties.IsMiddleButtonPressed || !Press(e.Pointer.PointerId, point.Position))
		{
			return;
		}

		CapturePointer(e.Pointer);
		e.Handled = true;
	}

	private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
	{
		if (Move(e.Pointer.PointerId, e.GetCurrentPoint(this).Position))
		{
			// A ScrollViewer around the element would otherwise take a finger over once it has moved a little. It signs up while
			// the press goes up the tree, after this element saw it, so the press is too early to refuse.
			CancelDirectManipulations();
			e.Handled = true;
		}
	}

	private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
	{
		if (EndStroke(e.Pointer.PointerId, keepStroke: true))
		{
			ReleasePointerCapture(e.Pointer);
			e.Handled = true;
		}
	}

	private void OnPointerLost(object sender, PointerRoutedEventArgs e) =>
		e.Handled |= EndStroke(e.Pointer.PointerId, keepStroke: false);
}
