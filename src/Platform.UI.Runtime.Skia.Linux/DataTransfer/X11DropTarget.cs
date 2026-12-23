using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// Data dropped on a window on X11, through the XDND protocol. Every format the other application offers can be dropped,
/// handlers see the data while it hovers, and the other application hears whether the target under the pointer takes it.
/// </summary>
/// <remarks>
/// <para>SDL has a target of its own for files and text only (<see cref="SdlDropTarget"/>); it is off on X11.</para>
/// <para>https://freedesktop.org/wiki/Specifications/XDND</para>
/// </remarks>
internal sealed class X11DropTarget
{
	private const int ProtocolVersion = 5;
	private const nuint XaAtom = 4;

	private static readonly TimeSpan _readTimeout = TimeSpan.FromSeconds(3);

	private static X11DropTarget? _instance;

	private readonly SdlHost _host;

	private IntPtr _display;
	private Atoms _atoms;
	private Session? _session;

	/// <summary>Creates the target. There is one per process.</summary>
	/// <param name="host">The host.</param>
	internal X11DropTarget(SdlHost host)
	{
		_host = host;
		_instance = this;
	}

	/// <summary>Lets a window take drops.</summary>
	/// <param name="window">The window.</param>
	internal unsafe void Add(SdlWindow window)
	{
		var handles = SDLNativeWindowHandles.FromWindow(window.Handle);
		if (_display == IntPtr.Zero)
		{
			_display = handles.X11Display;
			_atoms = new Atoms(_display);
			SDL_SetX11EventHook(&OnX11Event, IntPtr.Zero);
		}

		var version = (nint)ProtocolVersion;
		_ = Xlib.XChangeProperty(_display, (nuint)handles.X11Window, _atoms.Aware, XaAtom, 32, Xlib.PropModeReplace, &version, 1);
		_ = Xlib.XFlush(_display);
	}

	/// <summary>Ends what hovers over a window that closes.</summary>
	/// <param name="window">The window.</param>
	internal void Remove(SdlWindow window)
	{
		if (_session?.Window == window)
		{
			_session = null;
		}
	}

	// SDL calls this for every X event, inside its own calls, so it only takes a copy of ours.
	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static unsafe SDLBool OnX11Event(IntPtr userdata, IntPtr xevent)
	{
		var e = (X11Event*)xevent;
		if (_instance is not { } target || e->Type != X11Event.ClientMessage || !target._atoms.IsMessage(e->MessageType))
		{
			return true;
		}

		var copy = *e;
		target._host.Post(() => target.Process(copy));

		// SDL must not answer as well.
		return false;
	}

	private void Process(in X11Event e)
	{
		var source = (nuint)e.GetData(0);
		if (e.MessageType == _atoms.Enter)
		{
			Enter(e, source);
		}
		else if (_session is { } session && session.Source == source)
		{
			if (e.MessageType == _atoms.Position)
			{
				Move(session, e);
			}
			else if (e.MessageType == _atoms.Leave)
			{
				_session = null;
				session.Dropping?.Abort();
			}
			else
			{
				Drop(session);
			}
		}

		// A Leave with no session: GNOME sends one after a drop. Nothing to do.
	}

	private unsafe void Enter(in X11Event e, nuint source)
	{
		// The end of the last one got lost.
		_session?.Dropping?.Abort();
		_session = null;

		var xWindow = e.Window;
		if (_host.Windows.FirstOrDefault(window => SDLNativeWindowHandles.FromWindow(window.Handle).X11Window == xWindow) is not { } window)
		{
			return;
		}

		var formats = ReadFormats(e, source);
		_session = new Session(window, xWindow, source, formats);
		this.LogDebug()?.Debug($"Window 0x{source:X} drags {string.Join(", ", formats)} into window {(uint)window.WindowId}.");
	}

	private unsafe void Move(Session session, in X11Event e)
	{
		if (session.Window.IsClosed)
		{
			return;
		}

		_ = Xlib.XTranslateCoordinates(_display, Xlib.XDefaultRootWindow(_display), session.XWindow, (int)(e.GetData(2) >> 16) & 0xFFFF, (int)e.GetData(2) & 0xFFFF, out var x, out var y, out _);
		session.Position = session.Window.Units.WindowToEffective(x, y);

		if (session.Dropping is { } dropping)
		{
			SendStatus(session, dropping.Move(session.Position));
		}
		else if (!session.IsReading)
		{
			// The first position. It is answered when the data is there, so the answer can be right.
			session.IsReading = true;
			_ = StartAsync(session, (nuint)e.GetData(3));
		}
	}

	private async Task StartAsync(Session session, nuint time)
	{
		try
		{
			var displayName = Marshal.PtrToStringUTF8(Xlib.XDisplayString(_display)) ?? "";
			var data = session.Formats.Count == 0 ? [] : await Task.Run(() => X11SelectionReader.Read(displayName, "XdndSelection", session.Formats, time, _readTimeout));
			if (_session != session || session.Window.XamlRoot is not { } xamlRoot)
			{
				return;
			}

			var package = SdlDataFormats.CreatePackage(data.Keys, data.GetValueOrDefault, mimeType => Task.FromResult(data.GetValueOrDefault(mimeType)));
			session.Dropping = new SdlDropSession(xamlRoot, package.GetView(), session.Position);
			SendStatus(session, session.Dropping.Move(session.Position));

			if (session.IsDropped)
			{
				Finish(session);
			}
		}
		catch (Exception e)
		{
			this.LogError()?.Error("Data dragged into a window could not be read.", e);
			SendStatus(session, DataPackageOperation.None);
		}
	}

	private void Drop(Session session)
	{
		session.IsDropped = true;
		if (session.Dropping is not null || !session.IsReading)
		{
			Finish(session);
		}
	}

	private void Finish(Session session)
	{
		_session = null;
		var accepted = session.Dropping?.Drop(session.Position) ?? DataPackageOperation.None;
		this.LogDebug()?.Debug($"Dropped {string.Join(", ", session.Formats)} at {session.Position}: {accepted}.");

		var isAccepted = accepted != DataPackageOperation.None;
		_ = Send(session, _atoms.Finished, isAccepted ? 1 : 0, isAccepted ? (long)_atoms.ActionCopy : 0, 0, 0);
	}

	// An empty rectangle: the other application is to report every movement.
	private void SendStatus(Session session, DataPackageOperation accepted)
	{
		var isAccepted = accepted != DataPackageOperation.None;
		if (!Send(session, _atoms.Status, isAccepted ? 1 : 0, 0, 0, isAccepted ? (long)_atoms.ActionCopy : 0) && _session == session)
		{
			// It ended while its data hovered. Nobody else will say that this is over.
			_session = null;
			session.Dropping?.Abort();
		}
	}

	/// <returns>False when the other application is gone.</returns>
	private unsafe bool Send(Session session, nuint message, long data1, long data2, long data3, long data4)
	{
		X11Event e = default;
		e.Type = X11Event.ClientMessage;
		e.Display = _display;
		e.Window = session.Source;
		e.MessageType = message;
		e.Format = 32;
		e.Data[0] = (long)session.XWindow;
		e.Data[1] = data1;
		e.Data[2] = data2;
		e.Data[3] = data3;
		e.Data[4] = data4;

		// The other application may be gone, and an X error would end this one.
		using var trap = new X11ErrorTrap(_display);
		_ = Xlib.XSendEvent(_display, session.Source, false, 0, &e);
		if (!trap.Check())
		{
			return true;
		}

		this.LogDebug()?.Debug($"Window 0x{session.Source:X}, the source of a drop, is gone.");
		return false;
	}

	private unsafe List<string> ReadFormats(in X11Event e, nuint source)
	{
		var atoms = new List<nuint>();
		using (var trap = new X11ErrorTrap(_display))
		{
			if ((e.GetData(1) & 1) == 0)
			{
				for (var i = 2; i < 5; i++)
				{
					atoms.Add((nuint)e.GetData(i));
				}
			}
			else
			{
				// More than three: the message only says so.
				var status = Xlib.XGetWindowProperty(_display, source, _atoms.TypeList, 0, 1024, false, XaAtom, out _, out var format, out var count, out _, out var list);
				if (status == 0 && list is not null)
				{
					for (nuint i = 0; format == 32 && i < count; i++)
					{
						atoms.Add((nuint)list[i]);
					}

					_ = Xlib.XFree(list);
				}
			}

			var names = new List<string>();
			foreach (var atom in atoms.Where(static atom => atom != 0))
			{
				var name = Xlib.XGetAtomName(_display, atom);
				if (name != 0)
				{
					names.Add(Marshal.PtrToStringUTF8(name)!);
					_ = Xlib.XFree((void*)name);
				}
			}

			return SortFormats(names);
		}
	}

	/// <summary>
	/// Puts the formats in the order to read them: what applications ask for most comes first, in case the time is short.
	/// </summary>
	/// <param name="formats">The formats offered.</param>
	/// <returns>The formats to read.</returns>
	internal static List<string> SortFormats(IEnumerable<string> formats)
	{
		// The first asks the target to say where to save, which this one does not do; reading it makes some sources wait.
		return [.. formats.Where(static format => format is not ("XdndDirectSave0" or "TARGETS" or "MULTIPLE" or "TIMESTAMP" or "SAVE_TARGETS" or "DELETE")).OrderBy(Rank)];

		static int Rank(string format)
			=> format == SdlDataFormats.UriList ? 0
				: format is "UTF8_STRING" or "TEXT" or "STRING" || format.StartsWith("text/", StringComparison.Ordinal) ? 1
				: format == SdlDataFormats.Png ? 2
				: 3;
	}

	private sealed class Session(SdlWindow window, nuint xWindow, nuint source, List<string> formats)
	{
		internal SdlWindow Window { get; } = window;

		internal nuint XWindow { get; } = xWindow;

		internal nuint Source { get; } = source;

		internal List<string> Formats { get; } = formats;

		internal Point Position { get; set; }

		internal bool IsReading { get; set; }

		internal bool IsDropped { get; set; }

		internal ISdlDropSession? Dropping { get; set; }
	}

	private readonly struct Atoms(IntPtr display)
	{
		internal readonly nuint Aware = Xlib.XInternAtom(display, "XdndAware", false);
		internal readonly nuint Enter = Xlib.XInternAtom(display, "XdndEnter", false);
		internal readonly nuint Position = Xlib.XInternAtom(display, "XdndPosition", false);
		internal readonly nuint Leave = Xlib.XInternAtom(display, "XdndLeave", false);
		internal readonly nuint Drop = Xlib.XInternAtom(display, "XdndDrop", false);
		internal readonly nuint Status = Xlib.XInternAtom(display, "XdndStatus", false);
		internal readonly nuint Finished = Xlib.XInternAtom(display, "XdndFinished", false);
		internal readonly nuint TypeList = Xlib.XInternAtom(display, "XdndTypeList", false);
		internal readonly nuint ActionCopy = Xlib.XInternAtom(display, "XdndActionCopy", false);

		internal bool IsMessage(nuint type) => type == Enter || type == Position || type == Leave || type == Drop;
	}
}
