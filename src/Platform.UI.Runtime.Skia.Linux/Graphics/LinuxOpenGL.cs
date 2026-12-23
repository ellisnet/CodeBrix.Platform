using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using Microsoft.UI.Xaml;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// Creates the OpenGL contexts behind the OpenGL elements. They draw off-screen and hand over pixels, so it does not matter
/// how the window itself is drawn.
/// </summary>
internal static unsafe class LinuxOpenGL
{
	/// <summary>Creates a context for the window an element is in.</summary>
	/// <param name="xamlRoot">The window's root.</param>
	/// <returns>The context.</returns>
	internal static INativeOpenGLWrapper Create(XamlRoot xamlRoot)
	{
		if (XamlRootMap.GetHostForRoot(xamlRoot) is not SdlWindow { IsClosed: false } window)
		{
			throw new InvalidOperationException("An OpenGL element needs a window before it can have a context.");
		}

		var handles = SDLNativeWindowHandles.FromWindow(window.Handle);
		return handles.System == SDLNativeWindowSystem.Wayland
			? EglOpenGLWrapper.CreateForWayland(handles.WaylandDisplay)
			: CreateForX11(handles.X11Display);
	}

	private static INativeOpenGLWrapper CreateForX11(IntPtr display)
	{
		var glx = new GlxOpenGLWrapper(display);
		if (!glx.LacksModernShaders)
		{
			return glx;
		}

		try
		{
			var egl = EglOpenGLWrapper.CreateForX11(display);
			glx.Dispose();
			return egl;
		}
		catch (Exception e)
		{
			// It draws little, but it says clearly what it cannot compile.
			typeof(LinuxOpenGL).LogError()?.Error("OpenGL ES is not available either; keeping the old desktop OpenGL.", e);
			return glx;
		}
	}
}
