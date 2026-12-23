using CodeBrix.Platform.Foundation.Logging;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// Reads and writes the <see cref="MotifHints"/> of an SDL window, on SDL's own X connection.
/// </summary>
internal static unsafe class X11WindowHints
{
	private const string MotifWmHints = "_MOTIF_WM_HINTS";

	/// <summary>Changes the hints of a window.</summary>
	/// <param name="display">SDL's X display.</param>
	/// <param name="window">The X window.</param>
	/// <param name="change">Makes the new hints from the current ones.</param>
	internal static void Update(IntPtr display, nuint window, Func<MotifHints, MotifHints> change)
	{
		if (display == IntPtr.Zero || window == 0)
		{
			return;
		}

		var atom = Xlib.XInternAtom(display, MotifWmHints, false);
		var current = Read(display, window, atom);
		var changed = change(current);
		if (changed == current)
		{
			return;
		}

		// Xlib takes the members of a 32-bit property as C longs.
		var members = stackalloc nint[MotifHints.Length] { changed.Flags, changed.Functions, changed.Decorations, changed.InputMode, changed.Status };
		_ = Xlib.XChangeProperty(display, window, atom, atom, 32, Xlib.PropModeReplace, members, MotifHints.Length);
		_ = Xlib.XFlush(display);

		typeof(X11WindowHints).LogDebug()?.Debug($"{MotifWmHints} of window 0x{window:X}: {current} -> {changed}");
	}

	private static MotifHints Read(IntPtr display, nuint window, nuint atom)
	{
		nint* members = null;
		try
		{
			var result = Xlib.XGetWindowProperty(display, window, atom, 0, MotifHints.Length, false, Xlib.AnyPropertyType, out _, out var format, out var count, out _, out members);
			return result == 0 && members is not null && format == 32 && count >= MotifHints.Length
				? new MotifHints(members[0], members[1], members[2], members[3], members[4])
				: default;
		}
		finally
		{
			if (members is not null)
			{
				_ = Xlib.XFree(members);
			}
		}
	}
}
