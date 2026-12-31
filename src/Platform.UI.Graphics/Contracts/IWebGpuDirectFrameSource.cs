using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.Graphics.Contracts;

/// <summary>
/// What the paint side of a direct render path reads: the most recently published frame as an image on the head's own
/// Graphite recorder. The provider hands one to its view with <see cref="IWebGpuRenderEngineHost.PresentDirect"/>; the
/// view's paint surface holds it while the path runs.
/// </summary>
internal interface IWebGpuDirectFrameSource
{
	/// <summary>
	/// The latest published frame as a GfxImage the head's canvas samples, or null when there is none (or the path
	/// has failed). The image is BORROWED and cached by the source - draw it, never dispose it. Called from the paint
	/// (with the surface's gate held).
	/// </summary>
	/// <returns>The image, or null.</returns>
	GfxImage? AcquirePaintImage();

	/// <summary>An independent raster copy of the latest published frame (the caller owns it), or null. Any thread.</summary>
	/// <returns>The copy, or null.</returns>
	GfxImage? CaptureFrame();
}
