using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// Records X protocol errors while it exists. Xlib's own handler ends the process on the first one, which no try and
/// catch can stop. Main thread only: the handler belongs to the whole process.
/// </summary>
/// <remarks>
/// The handler that was there before comes back afterwards, not Xlib's default: SDL, a web view or a media player may have
/// installed one.
/// </remarks>
internal readonly unsafe ref struct X11ErrorTrap
{
	private static bool _hasError;

	private readonly IntPtr _display;
	private readonly nint _previousHandler;

	/// <summary>Starts recording.</summary>
	/// <param name="display">The display whose requests are watched.</param>
	internal X11ErrorTrap(IntPtr display)
	{
		_display = display;

		// Errors of earlier requests are not ours.
		_ = Xlib.XSync(display, false);
		_hasError = false;
		_previousHandler = Xlib.XSetErrorHandler((nint)(delegate* unmanaged[Cdecl]<IntPtr, void*, int>)&OnError);
	}

	/// <summary>Waits until the server handled every request so far.</summary>
	/// <returns>True when one of them failed.</returns>
	internal bool Check()
	{
		_ = Xlib.XSync(_display, false);
		return _hasError;
	}

	/// <summary>Stops recording.</summary>
	public void Dispose()
	{
		_ = Xlib.XSync(_display, false);
		_ = Xlib.XSetErrorHandler(_previousHandler);
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static int OnError(IntPtr display, void* error)
	{
		_hasError = true;
		return 0;
	}
}
