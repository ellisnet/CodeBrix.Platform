using System;
using Windows.Foundation;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.UI.Graphics;
using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.VideoPlayer.Skia.Internal;

/// <summary>
/// Where the picture comes from on the graphics path: composed on demand, inside the paint that shows it. Implemented by
/// <see cref="VideoRenderDriver"/>.
/// </summary>
internal interface IVideoLiveSource
{
	/// <summary>
	/// Composes the newest frame on the head's device and draws it, on black, or draws nothing when there is none. Called
	/// only inside the head's paint.
	/// </summary>
	/// <param name="canvas">The canvas to draw on, clipped to the element.</param>
	/// <param name="area">The element's size.</param>
	/// <param name="stretch">How to fit the picture into it.</param>
	/// <returns>True when a picture was drawn.</returns>
	bool PaintLive(GfxCanvas canvas, Size area, Stretch stretch);

	/// <summary>An independent processor copy of the picture on screen (the caller owns it), or null. UI thread.</summary>
	/// <returns>The copy, or null.</returns>
	GfxImage? CaptureLiveFrame();
}

/// <summary>
/// The element the <see cref="VideoPlayer"/> puts its picture on. It paints the most recently
/// presented video frame straight into the Skia scene, so the video composites like any other XAML
/// content - clipping, transforms and z-order all behave normally and there is no native airspace
/// involved. The XAML <see cref="Stretch"/> mode is applied here, at paint time.
/// </summary>
/// <remarks>
/// <para>
/// The paint callback runs on the user-interface thread, while the framework RECORDS the window's
/// frame into a picture; the head draws that picture later, possibly more than once and possibly on
/// another thread. So what is drawn here must be an immutable image that outlives this element's
/// interest in it. On the processor path the driver hands over such a picture
/// (<see cref="PresentFrame"/>); on the graphics path the element asks the driver to draw one inside the
/// paint (<see cref="PresentLive"/>), because that is where the head's Graphite context may be used.
/// </para>
/// <para>
/// <b>Resize behaviour.</b> A resize drag raises <c>SizeChanged</c> continuously. While it does,
/// live presents are suppressed and the last picture is simply re-blitted, letterboxed, at the new
/// size; live presenting resumes once the size has been quiet for
/// <see cref="ResizeSettleMilliseconds"/>. Without that, a backlog of full-size blits piles up on
/// the render thread and the window "goes chunky, then catches up".
/// </para>
/// </remarks>
internal sealed class VideoSurfaceElement : FrameworkElement
{
	/// <summary>Quiet period after the last size change before live presenting resumes.</summary>
	private const double ResizeSettleMilliseconds = 500;

	private readonly Compositor _compositor;
	private readonly object _frameGate = new();
	private readonly DispatcherTimer _resizeSettleTimer;

	private GfxCanvasVisualBase? _canvasVisual;
	private GfxImage? _frame;
	private IVideoLiveSource? _live;
	private Stretch _stretch = Stretch.Uniform;
	private bool _isResizing;

	/// <param name="compositor">
	/// The shared compositor, obtained from an existing visual (the hosting VideoPlayer's) rather
	/// than Compositor.GetSharedCompositor, which is internal to the Composition assembly - this
	/// AddIn only holds InternalsVisibleTo grants from Platform.UI and Platform.UWP.
	/// </param>
	public VideoSurfaceElement(Compositor compositor)
	{
		_compositor = compositor;

		_resizeSettleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ResizeSettleMilliseconds) };
		_resizeSettleTimer.Tick += OnResizeSettled;
		SizeChanged += OnSizeChanged;
	}

	private protected override ContainerVisual CreateElementVisual()
	{
		if (ApiExtensibility.CreateInstance<GfxCanvasVisualBaseFactory>(this, out var factory))
		{
			return _canvasVisual = factory.CreateInstance((o, size) => PaintFrame((GfxCanvas)o, size), _compositor);
		}

		throw new InvalidOperationException(
			$"Failed to create an instance of {nameof(GfxCanvasVisualBase)} - the video player requires a Skia composition target.");
	}

	internal override bool IsViewHit() => true;

	/// <summary>
	/// The stretch mode to apply when painting frames. Set from the UI thread by the owning
	/// element; takes effect on the next repaint.
	/// </summary>
	internal Stretch Stretch
	{
		get => _stretch;
		set
		{
			_stretch = value;
			_canvasVisual?.Invalidate();
		}
	}

	/// <summary>True while the element is being resized and live presents are being suppressed.</summary>
	internal bool IsResizing => _isResizing;

	/// <summary>
	/// Publishes a new video frame and requests a repaint. Called on the UI thread by the render
	/// driver; ownership of <paramref name="frame"/> transfers to this element (the previous frame
	/// is disposed).
	/// </summary>
	/// <param name="frame">The picture to show from now on.</param>
	internal void PresentFrame(GfxImage frame)
	{
		GfxImage? previous;
		lock (_frameGate)
		{
			previous = _frame;
			_frame = frame;
			_live = null;
		}
		previous?.Dispose();

		// A resize re-blits the picture it already has at the new size; pushing live frames while
		// the drag runs only piles work onto the render thread.
		if (!_isResizing)
		{
			_canvasVisual?.Invalidate();
		}
	}

	/// <summary>
	/// The graphics path: from now on every paint asks <paramref name="source"/> for the picture, starting with the
	/// one requested here. Called on the UI thread by the render driver for every new frame.
	/// </summary>
	/// <param name="source">Composes the frame inside the paint. Not owned here.</param>
	internal void PresentLive(IVideoLiveSource source)
	{
		GfxImage? previous;
		lock (_frameGate)
		{
			previous = _frame;
			_frame = null;
			_live = source;
		}
		previous?.Dispose();

		if (!_isResizing)
		{
			_canvasVisual?.Invalidate();
		}
	}

	/// <summary>Whether paints ask a live source for the picture now.</summary>
	internal bool IsLive
	{
		get
		{
			lock (_frameGate)
			{
				return _live is not null;
			}
		}
	}

	/// <summary>
	/// Drops the current frame (when the source changes, say), so a stale picture is not left on
	/// screen.
	/// </summary>
	internal void ClearFrame()
	{
		GfxImage? previous;
		lock (_frameGate)
		{
			previous = _frame;
			_frame = null;
			_live = null;
		}
		previous?.Dispose();
		_canvasVisual?.Invalidate();
	}

	/// <summary>Requests a repaint of whatever picture is current.</summary>
	internal void Invalidate() => _canvasVisual?.Invalidate();

	/// <summary>
	/// Returns an independent copy of the picture on screen, which the caller owns and must
	/// dispose, or null when nothing has been presented yet.
	/// </summary>
	/// <remarks>
	/// Taken under the same gate the present path uses, so it can never read a frame that is being
	/// replaced. On the graphics path it waits for the device to read the picture back, and must be
	/// called on the user-interface thread. This is the screenshot hook.
	/// </remarks>
	internal GfxImage? CapturePresentedFrame()
	{
		lock (_frameGate)
		{
			if (_live is { } live)
			{
				return live.CaptureLiveFrame();
			}

			if (_frame is not { } frame)
			{
				return null;
			}

			var info = new GfxImageInfo(frame.Width, frame.Height, GfxColorType.Bgra8888, GfxAlphaType.Premul);
			var copy = new GfxBitmap(info);
			if (!frame.ReadPixels(info, copy.GetPixels(), copy.RowBytes, 0, 0))
			{
				copy.Dispose();
				return null;
			}

			copy.SetImmutable();
			return GfxImage.FromBitmap(copy);
		}
	}

	/// <summary>Releases the picture this element is holding.</summary>
	internal void Teardown()
	{
		SizeChanged -= OnSizeChanged;
		_resizeSettleTimer.Stop();
		_resizeSettleTimer.Tick -= OnResizeSettled;
		ClearFrame();
	}

	private void OnSizeChanged(object sender, SizeChangedEventArgs e)
	{
		_isResizing = true;
		_resizeSettleTimer.Stop();
		_resizeSettleTimer.Start();
		_canvasVisual?.Invalidate();
	}

	private void OnResizeSettled(object? sender, object e)
	{
		_resizeSettleTimer.Stop();
		_isResizing = false;
		_canvasVisual?.Invalidate();
	}

	/// <summary>Paints the current picture (the visual's render callback).</summary>
	/// <param name="canvas">The canvas to draw on.</param>
	/// <param name="area">The element's size.</param>
	internal void PaintFrame(GfxCanvas canvas, Size area)
	{
		lock (_frameGate)
		{
			// Keep the reference alive while drawing: disposal only happens in PresentFrame and
			// ClearFrame under this same gate, so drawing inside the lock is the simple, safe
			// option (the draw is a fast blit of a finished image). A recorded picture that shows a live
			// source's picture holds a reference of its own.
			if (_live is { } live)
			{
				canvas.Save();
				canvas.ClipRect(new GfxRect(0, 0, (float)area.Width, (float)area.Height));
				live.PaintLive(canvas, area, _stretch);
				canvas.Restore();
				return;
			}

			if (_frame is { } frame)
			{
				var dest = ComputeDestinationRect(frame.Width, frame.Height, area, _stretch);
				canvas.Save();
				canvas.ClipRect(new GfxRect(0, 0, (float)area.Width, (float)area.Height));
				canvas.Clear(GfxColors.Black);
				canvas.DrawImage(frame, dest, new GfxSamplingOptions(GfxFilterMode.Linear, GfxMipmapMode.None));
				canvas.Restore();
				return;
			}
		}

		// No frame yet (nothing opened, or nothing decoded so far): draw NOTHING, so whatever the
		// application put behind the player shows through until the first picture. Not a
		// Clear(Transparent): this canvas is the one everything behind the element was already
		// painted on, and a clear would punch a transparent hole through it.
	}

	/// <summary>
	/// Works out where a picture of <paramref name="frameWidth"/> x <paramref name="frameHeight"/>
	/// goes inside <paramref name="area"/> under <paramref name="stretch"/>, centred, with the
	/// letterboxing the mode implies.
	/// </summary>
	/// <param name="frameWidth">The picture's width in pixels.</param>
	/// <param name="frameHeight">The picture's height in pixels.</param>
	/// <param name="area">The area available to draw into.</param>
	/// <param name="stretch">How to fit the picture into that area.</param>
	/// <returns>The rectangle the picture should be drawn into.</returns>
	/// <remarks>
	/// A pure function, internal so the test suite can hold it to the same four behaviours the
	/// MediaPlayer host has: None keeps the pixel size, Fill takes the whole area, Uniform fits
	/// inside it and UniformToFill covers it (the caller clips).
	/// </remarks>
	internal static GfxRect ComputeDestinationRect(int frameWidth, int frameHeight, Size area, Stretch stretch)
	{
		var areaWidth = (float)area.Width;
		var areaHeight = (float)area.Height;

		if (frameWidth <= 0 || frameHeight <= 0)
		{
			return new GfxRect(0, 0, areaWidth, areaHeight);
		}

		float scaleX = areaWidth / frameWidth;
		float scaleY = areaHeight / frameHeight;

		var (width, height) = stretch switch
		{
			Stretch.None => ((float)frameWidth, (float)frameHeight),
			Stretch.Fill => (areaWidth, areaHeight),
			Stretch.UniformToFill => Scaled(Math.Max(scaleX, scaleY)),
			_ => Scaled(Math.Min(scaleX, scaleY)), // Stretch.Uniform (the default)
		};

		var left = (areaWidth - width) / 2;
		var top = (areaHeight - height) / 2;
		return new GfxRect(left, top, left + width, top + height);

		(float, float) Scaled(float scale) => (frameWidth * scale, frameHeight * scale);
	}
}
