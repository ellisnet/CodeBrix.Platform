namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// What <c>Window.GetNativeWindow()</c> returns on Wayland: an opaque object. Wayland has no window id that another
/// program or library could use.
/// </summary>
public sealed class WaylandNativeWindow
{
	internal WaylandNativeWindow()
	{
	}
}
