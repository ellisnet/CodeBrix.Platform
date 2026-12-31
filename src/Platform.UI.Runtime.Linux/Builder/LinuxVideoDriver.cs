namespace CodeBrix.Platform.UI.Hosting;

/// <summary>
/// The windowing system the Linux head uses.
/// </summary>
/// <remarks>
/// Member values are pinned: they never renumber when a member is added or removed.
/// </remarks>
public enum LinuxVideoDriver
{
	/// <summary>
	/// Wayland in a Wayland session, with X11 (through XWayland) as the fallback; X11 otherwise. The default.
	/// </summary>
	Auto = 0,

	/// <summary>
	/// X11 only. In a Wayland session the application runs through XWayland.
	/// </summary>
	X11 = 1,

	/// <summary>
	/// Wayland only.
	/// </summary>
	Wayland = 2,
}
