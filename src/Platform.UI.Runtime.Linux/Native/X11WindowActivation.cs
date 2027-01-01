namespace CodeBrix.Platform.UI.Runtime.Linux;

/// <summary>
/// Asks the window manager to activate a window, which also brings it back when it is minimised.
/// </summary>
internal static unsafe class X11WindowActivation
{
	private const string NetActiveWindow = "_NET_ACTIVE_WINDOW";

	// SubstructureNotifyMask | SubstructureRedirectMask: what a window manager listens for on the root window.
	private const nint WindowManagerMask = (1 << 19) | (1 << 20);

	// The request comes from the user and not from the application on its own.
	private const long SourceUser = 2;

	/// <summary>Whether a window is mapped. A minimised one is with some window managers.</summary>
	/// <param name="display">SDL's X display.</param>
	/// <param name="window">The X window.</param>
	/// <returns>True when it is mapped.</returns>
	internal static bool IsMapped(IntPtr display, nuint window)
		=> Xlib.XGetWindowAttributes(display, window, out var attributes) != 0 && attributes.MapState != X11WindowAttributes.IsUnmapped;

	/// <summary>Sends the request.</summary>
	/// <param name="display">SDL's X display.</param>
	/// <param name="window">The X window.</param>
	internal static void Request(IntPtr display, nuint window)
	{
		var message = CreateMessage(window, Xlib.XInternAtom(display, NetActiveWindow, false));
		_ = Xlib.XSendEvent(display, Xlib.XDefaultRootWindow(display), false, WindowManagerMask, &message);
		_ = Xlib.XFlush(display);
	}

	/// <summary>The message of the request.</summary>
	/// <param name="window">The X window.</param>
	/// <param name="netActiveWindow">The atom <c>_NET_ACTIVE_WINDOW</c>.</param>
	/// <returns>The message.</returns>
	internal static X11Event CreateMessage(nuint window, nuint netActiveWindow)
	{
		var message = new X11Event
		{
			Type = X11Event.ClientMessage,
			Window = window,
			MessageType = netActiveWindow,
			Format = 32,
		};

		// The items after it stay 0: the current time, and no active window of the application.
		message.Data[0] = SourceUser;
		return message;
	}
}
