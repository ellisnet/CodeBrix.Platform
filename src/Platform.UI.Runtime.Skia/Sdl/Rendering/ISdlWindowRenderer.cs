using CodeBrix.GraphicsCore.Skia;
using Microsoft.UI.Xaml.Media;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Draws the framework's frames into one SDL window. <see cref="SdlRendering"/> decides which implementation a
/// window gets; a window creates its renderer on its first frame.
/// </summary>
internal interface ISdlWindowRenderer : IDisposable
{
	/// <summary>What the renderer is and how it presents, for the log.</summary>
	string Description { get; }

	/// <summary>
	/// Draws the last recorded frame of the window's composition target at the window's current pixel size, and presents it.
	/// </summary>
	/// <remarks>
	/// Drawing raises <c>CompositionTarget.Rendering</c>, whose handlers may do anything, closing the window included:
	/// an implementation must check <see cref="SdlWindow.IsClosed"/> after the framework has drawn and before it
	/// touches the SDL window again.
	/// </remarks>
	/// <param name="window">The window. It is open, and neither minimised nor being drawn already.</param>
	/// <param name="target">The composition target of the window's root.</param>
	/// <returns>The clip path of the native elements in the frame, or null when nothing was presented.</returns>
	GfxPath? Render(SdlWindow window, CompositionTarget target);

	/// <summary>
	/// Called instead of <see cref="Render"/> when the window shows nothing. The framework may have painted it all the same.
	/// </summary>
	void OnFrameSkipped()
	{
	}
}
