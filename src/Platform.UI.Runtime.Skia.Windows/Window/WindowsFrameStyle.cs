namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// What an application wants of a window's frame, as Windows style bits. Pure.
/// </summary>
/// <remarks>
/// SDL writes the window style anew whenever it changes something about a window, and knows nothing of single buttons. So
/// the wishes are applied to every style on its way into the window, not once.
/// </remarks>
/// <param name="IsResizable">Whether the user can change the window's size.</param>
/// <param name="IsMinimizable">Whether the minimise button works.</param>
/// <param name="IsMaximizable">Whether the maximise button works.</param>
/// <param name="HasTitleBar">Whether the system draws the title bar.</param>
internal readonly record struct WindowsFrameStyle(bool IsResizable, bool IsMinimizable, bool IsMaximizable, bool HasTitleBar)
{
	/// <summary>WS_POPUP: a window without an overlapped window's defaults.</summary>
	internal const uint Popup = 0x80000000;

	/// <summary>WS_CAPTION: a title bar and a border. Two bits, both needed.</summary>
	internal const uint Caption = 0x00C00000;

	/// <summary>WS_SYSMENU: the window menu, and with it the caption buttons the system draws.</summary>
	internal const uint SystemMenu = 0x00080000;

	/// <summary>WS_THICKFRAME: a border the user can drag.</summary>
	internal const uint ThickFrame = 0x00040000;

	/// <summary>WS_MINIMIZEBOX.</summary>
	internal const uint MinimizeBox = 0x00020000;

	/// <summary>WS_MAXIMIZEBOX.</summary>
	internal const uint MaximizeBox = 0x00010000;

	/// <summary>A window as Windows and SDL make it: everything on.</summary>
	internal static WindowsFrameStyle Default { get; } = new(true, true, true, true);

	/// <summary>Whether a style is the one SDL gives a full-screen window: nothing around it.</summary>
	/// <param name="style">The style.</param>
	/// <returns>True for a full-screen window's style.</returns>
	internal static bool IsFullScreen(uint style) => (style & Popup) != 0 && (style & Caption) != Caption;

	/// <summary>Applies the wishes to a style.</summary>
	/// <param name="style">The style SDL (or anyone) wants to set.</param>
	/// <returns>The style to set.</returns>
	internal uint Apply(uint style)
	{
		if (IsFullScreen(style))
		{
			return style;
		}

		// SDL marks a window without a system frame as a pop-up. It stays an overlapped window: SDL needs only its own flag.
		style = Set(style, Popup, false);
		style = Set(style, ThickFrame, IsResizable);
		style = Set(style, MinimizeBox, IsMinimizable);
		style = Set(style, MaximizeBox, IsMaximizable);

		// Without the window menu Windows draws no caption buttons under the application's own, and its flyout with the
		// window layouts works on the application's maximise button.
		return Set(style, SystemMenu, HasTitleBar);
	}

	private static uint Set(uint style, uint bit, bool on) => on ? style | bit : style & ~bit;
}
