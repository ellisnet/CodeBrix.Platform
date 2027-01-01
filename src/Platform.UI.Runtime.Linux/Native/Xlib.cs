using System.Runtime.InteropServices;

namespace CodeBrix.Platform.UI.Runtime.Linux;

/// <summary>
/// The few Xlib calls the head makes itself. They go through SDL's connection, on the main thread.
/// </summary>
internal static unsafe partial class Xlib
{
	/// <summary><c>PropModeReplace</c>.</summary>
	internal const int PropModeReplace = 0;

	/// <summary><c>AnyPropertyType</c>.</summary>
	internal const nuint AnyPropertyType = 0;

	private const string LibraryName = "libX11.so.6";

	[LibraryImport(LibraryName, StringMarshalling = StringMarshalling.Utf8)]
	internal static partial nuint XInternAtom(IntPtr display, string name, [MarshalAs(UnmanagedType.Bool)] bool onlyIfExists);

	[LibraryImport(LibraryName)]
	internal static partial int XGetWindowProperty(IntPtr display, nuint window, nuint property, nint offset, nint length, [MarshalAs(UnmanagedType.Bool)] bool delete, nuint requestedType, out nuint actualType, out int actualFormat, out nuint itemCount, out nuint bytesAfter, out nint* value);

	[LibraryImport(LibraryName)]
	internal static partial int XChangeProperty(IntPtr display, nuint window, nuint property, nuint type, int format, int mode, nint* data, int elementCount);

	[LibraryImport(LibraryName)]
	internal static partial int XFree(void* data);

	[LibraryImport(LibraryName)]
	internal static partial int XFlush(IntPtr display);

	[LibraryImport(LibraryName)]
	internal static partial int XSync(IntPtr display, [MarshalAs(UnmanagedType.Bool)] bool discard);

	[LibraryImport(LibraryName)]
	internal static partial nint XSetErrorHandler(nint handler);

	[LibraryImport(LibraryName)]
	internal static partial int XDefaultScreen(IntPtr display);

	[LibraryImport(LibraryName)]
	internal static partial nuint XDefaultRootWindow(IntPtr display);

	[LibraryImport(LibraryName)]
	internal static partial nint XDisplayString(IntPtr display);

	[LibraryImport(LibraryName)]
	internal static partial IntPtr XOpenDisplay(nint name);

	[LibraryImport(LibraryName)]
	internal static partial int XCloseDisplay(IntPtr display);

	[LibraryImport(LibraryName)]
	internal static partial int XConnectionNumber(IntPtr display);

	[LibraryImport(LibraryName)]
	internal static partial int XPending(IntPtr display);

	[LibraryImport(LibraryName)]
	internal static partial int XNextEvent(IntPtr display, X11Event* e);

	[LibraryImport(LibraryName)]
	internal static partial int XSendEvent(IntPtr display, nuint window, [MarshalAs(UnmanagedType.Bool)] bool propagate, nint eventMask, X11Event* e);

	[LibraryImport(LibraryName)]
	internal static partial int XGetWindowAttributes(IntPtr display, nuint window, out X11WindowAttributes attributes);

	[LibraryImport(LibraryName)]
	internal static partial int XSelectInput(IntPtr display, nuint window, nint eventMask);

	[LibraryImport(LibraryName)]
	internal static partial nuint XCreateSimpleWindow(IntPtr display, nuint parent, int x, int y, uint width, uint height, uint borderWidth, nuint border, nuint background);

	[LibraryImport(LibraryName)]
	internal static partial int XConvertSelection(IntPtr display, nuint selection, nuint target, nuint property, nuint requestor, nuint time);

	[LibraryImport(LibraryName)]
	internal static partial int XDeleteProperty(IntPtr display, nuint window, nuint property);

	[LibraryImport(LibraryName)]
	internal static partial nint XGetAtomName(IntPtr display, nuint atom);

	[LibraryImport(LibraryName)]
	internal static partial int XTranslateCoordinates(IntPtr display, nuint source, nuint destination, int x, int y, out int destinationX, out int destinationY, out nuint child);
}
