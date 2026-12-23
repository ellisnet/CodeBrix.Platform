using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS;

/// <summary>
/// What <c>Window.GetNativeWindow()</c> returns on macOS: an object with nothing to see for an application. The head reads
/// the <c>NSWindow</c> from it.
/// </summary>
/// <param name="handle">The <c>NSWindow</c> SDL made.</param>
internal sealed class MacOSNativeWindow(IntPtr handle)
{
	/// <summary>The <c>NSWindow</c>. SDL owns it.</summary>
	internal IntPtr Handle { get; } = handle;

	/// <summary>The native window of an open SDL window.</summary>
	/// <param name="window">The window.</param>
	/// <returns>The native window.</returns>
	internal static MacOSNativeWindow Of(SdlWindow window) => new(HandleOf(window));

	/// <summary>The <c>NSWindow</c> of an SDL window.</summary>
	/// <param name="window">The window.</param>
	/// <returns>The handle, or zero when the window is closed.</returns>
	internal static unsafe IntPtr HandleOf(SdlWindow window)
		=> window.IsClosed ? IntPtr.Zero : SDLNativeWindowHandles.FromWindow(window.Handle).CocoaWindow;
}
