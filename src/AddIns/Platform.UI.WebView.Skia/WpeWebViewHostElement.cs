using System;
using Windows.Foundation;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.UI.Graphics;
using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.WebView.Skia.Linux;

/// <summary>
/// The element placed inside the WebView2 control's template root. It paints the most recent
/// frame produced by the offscreen WPE WebKit view directly into the Skia scene, so the web
/// content is composited like any other XAML content (clipping, transforms, and z-order all
/// behave normally - there is no native airspace involved).
/// </summary>
internal sealed class WpeWebViewHostElement : FrameworkElement
{
	private readonly Compositor _compositor;
	private GfxCanvasVisualBase? _canvasVisual;
	private GfxImage? _frame;
	private readonly object _frameGate = new();

	/// <summary>
	/// The colour behind the web content - the same colour the engine paints behind the page - shown where no
	/// frame covers the area. Set on the UI thread.
	/// </summary>
	internal GfxColor BackgroundColor { get; set; } = GfxColors.White;

	/// <param name="compositor">
	/// The shared compositor, obtained from an existing visual (the hosting ContentPresenter's)
	/// rather than Compositor.GetSharedCompositor, which is internal to the Composition assembly -
	/// this AddIn only holds InternalsVisibleTo grants from Platform.UI and Platform.UWP.
	/// </param>
	public WpeWebViewHostElement(Compositor compositor)
	{
		_compositor = compositor;
	}

	private protected override ContainerVisual CreateElementVisual()
	{
		if (ApiExtensibility.CreateInstance<GfxCanvasVisualBaseFactory>(this, out var factory))
		{
			return _canvasVisual = factory.CreateInstance((o, size) => PaintFrame((GfxCanvas)o, size), _compositor);
		}

		throw new InvalidOperationException($"Failed to create an instance of {nameof(GfxCanvasVisualBase)} - the WPE WebView requires a Skia composition target.");
	}

	internal override bool IsViewHit() => true;

	/// <summary>
	/// Publishes a new web-content frame and requests a repaint. May be called from any thread;
	/// ownership of <paramref name="frame"/> transfers to this element (the previous frame is disposed).
	/// </summary>
	internal void PresentFrame(GfxImage frame)
	{
		GfxImage? previous;
		lock (_frameGate)
		{
			previous = _frame;
			_frame = frame;
		}
		previous?.Dispose();
		_canvasVisual?.Invalidate();
	}

	/// <summary>
	/// Where a frame of <paramref name="frameWidth"/> x <paramref name="frameHeight"/> device pixels is drawn, in the
	/// element's coordinates: at the top-left, at its own size (device pixels divided by the display scale).
	/// </summary>
	internal static GfxRect GetFrameDestination(int frameWidth, int frameHeight, float scale)
		=> new(0, 0, frameWidth / scale, frameHeight / scale);

	private void PaintFrame(GfxCanvas canvas, Size area)
	{
		GfxImage? frame;
		lock (_frameGate)
		{
			frame = _frame;
			// Keep the reference alive while drawing: GfxImage disposal only happens in
			// PresentFrame under the same gate, so drawing inside the lock is the simple,
			// safe option (the draw is a fast blit of an already-rasterized image).
			if (frame is not null)
			{
				// Draw the frame at its own size (device pixels / scale), anchored top-left and clipped to the
				// area - never stretched. A frame made for another size (the engine's start-up size, or the size
				// before a resize, until the engine delivers the next frame) then shows undistorted, with the
				// web view's background colour behind any part of the area it does not cover.
				var scale = XamlRoot?.RasterizationScale is > 0 and var s ? (float)s : 1f;
				canvas.Save();
				canvas.ClipRect(new GfxRect(0, 0, (float)area.Width, (float)area.Height));
				canvas.Clear(BackgroundColor);
				canvas.DrawImage(frame, GetFrameDestination(frame.Width, frame.Height, scale), new GfxSamplingOptions(GfxFilterMode.Linear, GfxMipmapMode.None));
				canvas.Restore();
			}
		}

		// No frame yet (engine still starting or page not painted): draw NOTHING, so whatever the
		// application put behind the web view shows through until the first frame. Not a
		// Clear(Transparent): this canvas is the one everything behind the element was already
		// painted on, and a clear would punch a transparent hole through it.
	}
}
