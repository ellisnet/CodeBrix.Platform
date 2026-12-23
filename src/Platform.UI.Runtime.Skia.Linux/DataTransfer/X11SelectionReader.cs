using System.Diagnostics;
using System.Runtime.InteropServices;
using CodeBrix.Platform.Foundation.Logging;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// Reads what another application offers in an X11 selection.
/// </summary>
/// <remarks>
/// It has a connection to the X server of its own, because it waits for the other application: it runs on a worker thread,
/// and neither SDL's events nor the windows stand still for it.
/// </remarks>
internal static unsafe partial class X11SelectionReader
{
	/// <summary>More than this is not read.</summary>
	private const long MaxBytes = 64 * 1024 * 1024;

	private const short PollIn = 1;
	private const nint PropertyChangeMask = 1 << 22;

	/// <summary>Reads formats of a selection. Blocks.</summary>
	/// <param name="displayName">The X server, as <c>XOpenDisplay</c> wants it.</param>
	/// <param name="selection">The selection's name.</param>
	/// <param name="formats">The formats, the important ones first.</param>
	/// <param name="time">The X time of the event that caused this.</param>
	/// <param name="timeout">When to stop. What was read until then is returned.</param>
	/// <returns>The bytes per format. A format that could not be read is missing.</returns>
	internal static Dictionary<string, byte[]> Read(string displayName, string selection, IReadOnlyList<string> formats, nuint time, TimeSpan timeout)
	{
		var result = new Dictionary<string, byte[]>();
		var name = Marshal.StringToCoTaskMemUTF8(displayName);
		var display = Xlib.XOpenDisplay(name);
		Marshal.FreeCoTaskMem(name);
		if (display == IntPtr.Zero)
		{
			typeof(X11SelectionReader).LogError()?.Error($"The X server '{displayName}' accepts no second connection; dropped data cannot be read.");
			return result;
		}

		try
		{
			// The window is never shown. The other application puts the data into a property of it.
			var window = Xlib.XCreateSimpleWindow(display, Xlib.XDefaultRootWindow(display), 0, 0, 1, 1, 0, 0, 0);
			_ = Xlib.XSelectInput(display, window, PropertyChangeMask);

			var transfer = new Transfer(display, window, Stopwatch.GetTimestamp(), timeout);
			var selectionAtom = Xlib.XInternAtom(display, selection, false);
			long total = 0;
			foreach (var format in formats)
			{
				if (transfer.IsTimedOut || total > MaxBytes)
				{
					typeof(X11SelectionReader).LogWarn()?.Warn($"The other application's data is too much or too slow; '{format}' and what follows is left out.");
					break;
				}

				if (transfer.ReadFormat(selectionAtom, Xlib.XInternAtom(display, format, false), time, MaxBytes - total) is { } bytes)
				{
					result[format] = bytes;
					total += bytes.Length;
				}
			}
		}
		finally
		{
			_ = Xlib.XCloseDisplay(display);
		}

		return result;
	}

	[LibraryImport("libc", EntryPoint = "poll")]
	private static partial int Poll(PollDescriptor* descriptors, nuint count, int timeoutMs);

	[StructLayout(LayoutKind.Sequential)]
	private struct PollDescriptor
	{
		internal int Fd;
		internal short Events;
		internal short ReturnedEvents;
	}

	private sealed class Transfer(IntPtr display, nuint window, long start, TimeSpan timeout)
	{
		private readonly nuint _property = Xlib.XInternAtom(display, "CODEBRIX_SELECTION", false);
		private readonly nuint _incremental = Xlib.XInternAtom(display, "INCR", false);

		internal bool IsTimedOut => Stopwatch.GetElapsedTime(start) >= timeout;

		internal byte[]? ReadFormat(nuint selection, nuint format, nuint time, long maxBytes)
		{
			_ = Xlib.XConvertSelection(display, selection, format, _property, window, time);

			X11Event e;
			do
			{
				if (!WaitForEvent(&e))
				{
					return null;
				}
			}
			while (e.Type != X11Event.SelectionNotify);

			if (e.SelectionProperty == 0)
			{
				// The other application does not have it after all.
				return null;
			}

			var (bytes, type) = TakeProperty();
			if (type != _incremental)
			{
				return bytes;
			}

			// Large data comes in pieces. Taking one asks for the next; an empty one is the end.
			using var all = new MemoryStream();
			while (true)
			{
				do
				{
					if (!WaitForEvent(&e))
					{
						return null;
					}
				}
				while (e.Type != X11Event.PropertyNotify || e.PropertyAtom != _property || e.PropertyState != 0);

				var (piece, _) = TakeProperty();
				if (piece.Length == 0)
				{
					return all.ToArray();
				}

				if (all.Length + piece.Length > maxBytes)
				{
					return null;
				}

				all.Write(piece);
			}
		}

		private (byte[] Bytes, nuint Type) TakeProperty()
		{
			nint* data = null;
			try
			{
				var status = Xlib.XGetWindowProperty(display, window, _property, 0, int.MaxValue / 4, true, Xlib.AnyPropertyType, out var type, out var format, out var count, out _, out data);
				if (status != 0 || data is null)
				{
					return ([], 0);
				}

				// Xlib hands out 32-bit items as longs. Real data is bytes.
				var size = checked((int)count) * format switch { 32 => sizeof(nint), 16 => 2, _ => 1 };
				return (new ReadOnlySpan<byte>(data, size).ToArray(), type);
			}
			finally
			{
				if (data is not null)
				{
					_ = Xlib.XFree(data);
				}
			}
		}

		private bool WaitForEvent(X11Event* e)
		{
			while (Xlib.XPending(display) == 0)
			{
				var left = timeout - Stopwatch.GetElapsedTime(start);
				if (left <= TimeSpan.Zero)
				{
					return false;
				}

				var descriptor = new PollDescriptor { Fd = Xlib.XConnectionNumber(display), Events = PollIn };
				_ = Poll(&descriptor, 1, Math.Max(1, (int)left.TotalMilliseconds));
			}

			_ = Xlib.XNextEvent(display, e);
			return true;
		}
	}
}
