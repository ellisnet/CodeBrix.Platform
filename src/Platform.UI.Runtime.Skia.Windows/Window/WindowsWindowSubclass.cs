using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// The Windows side of one SDL window: a window procedure in front of SDL's, for the messages whose answer SDL cannot know,
/// and what belongs to the window's HWND.
/// </summary>
/// <remarks>
/// <para>
/// Everything runs on the UI thread. The procedure is called by Windows, also from inside SDL's and our own calls, so it
/// never runs framework code: what the framework must hear of is pushed as an SDL event and comes back in order.
/// </para>
/// <para>
/// The parts: this file has the procedure; <c>.Frame</c> has the title bar, borders and styles; <c>.NonClientPointer</c>
/// has the mouse over a title bar the application draws; <c>.Theme</c> has the dark title bar.
/// </para>
/// </remarks>
internal sealed unsafe partial class WindowsWindowSubclass
{
	private static readonly Dictionary<HWND, WindowsWindowSubclass> _byHandle = new();

	// Wakes a window for the actions of RunFromMessageLoop. Unique in the session; SDL hands on what it does not know.
	private static readonly uint _runMessage = PInvoke.RegisterWindowMessage("CodeBrixPlatformRunFromMessageLoop");

	// All of SDL's windows share one procedure.
	private static nint _sdlProcedure;

	private readonly Queue<Action> _messageLoopActions = new();
	private AppWindowClosingEventArgs? _closing;
	private bool _paintsOnNextErase = true;

	private WindowsWindowSubclass(SdlWindow window)
	{
		Window = window;
		Hwnd = (HWND)WindowsPlatform.GetHandle(window);
	}

	/// <summary>Raised after a frame was presented, with the outline of what native elements may cover, in raw pixels.</summary>
	internal event Action? NativeElementClipChanged;

	/// <summary>The SDL window.</summary>
	internal SdlWindow Window { get; }

	/// <summary>Its handle.</summary>
	internal HWND Hwnd { get; }

	/// <summary>The outline of what native elements may cover, in raw pixels, as of the last frame.</summary>
	internal GfxPath NativeElementClip { get; } = new();

	private AppWindow AppWindow => Window.Window!.AppWindow;

	/// <summary>The Windows side of an SDL window.</summary>
	/// <param name="window">The window.</param>
	/// <returns>The Windows side, or null before the window is complete and after it closed.</returns>
	internal static WindowsWindowSubclass? For(SdlWindow window)
	{
		foreach (var subclass in _byHandle.Values)
		{
			if (subclass.Window == window)
			{
				return subclass;
			}
		}

		return null;
	}

	/// <summary>A window to be the owner of a system dialog: the active one, else any.</summary>
	/// <returns>The handle, or null when the application has no window.</returns>
	internal static HWND GetDialogOwner()
	{
		var active = PInvoke.GetActiveWindow();
		return !active.IsNull ? active : _byHandle.Keys.FirstOrDefault();
	}

	/// <summary>Puts the procedure in front of SDL's and applies what the application already asked for.</summary>
	/// <param name="window">The window. It is complete, and hidden.</param>
	internal static void Attach(SdlWindow window)
	{
		var subclass = new WindowsWindowSubclass(window);
		_byHandle.Add(subclass.Hwnd, subclass);

		var previous = WindowsHelper.SetWindowProcedure(subclass.Hwnd, (nint)(delegate* unmanaged[Stdcall]<HWND, uint, WPARAM, LPARAM, LRESULT>)&WindowProcedure);
		if (previous == 0)
		{
			typeof(WindowsWindowSubclass).LogError()?.Error($"The window procedure could not be replaced: {WindowsHelper.GetErrorMessage()}");
		}
		else
		{
			_sdlProcedure = previous;
		}

		window.Closing += subclass.OnClosing;
		subclass.AppWindow.TitleBar.Changed += subclass.OnTitleBarChanged;
		subclass.ReadPresenter();
		subclass.UpdateFrame();
		subclass.ApplyTheme();
	}

	/// <summary>Undoes <see cref="Attach"/>, just before SDL destroys the window.</summary>
	internal void Detach()
	{
		if (!_byHandle.Remove(Hwnd))
		{
			return;
		}

		AppWindow.TitleBar.Changed -= OnTitleBarChanged;
		Window.Closing -= OnClosing;

		// Someone else may have come in front of us since; then the procedure stays and hands everything on.
		if (_sdlProcedure != 0 && WindowsHelper.GetWindowProcedure(Hwnd) == (nint)(delegate* unmanaged[Stdcall]<HWND, uint, WPARAM, LPARAM, LRESULT>)&WindowProcedure)
		{
			_ = WindowsHelper.SetWindowProcedure(Hwnd, _sdlProcedure);
		}

		// OLE holds the drop target until it is told. An error only says that there was none.
		_ = PInvoke.RevokeDragDrop(Hwnd);
		NativeElementClip.Dispose();

		if (_closing is { Cancel: false })
		{
			// The user closed the window and the application let it happen. Closing it from code never raised this.
			Application.Current.RaiseSuspending();
		}
	}

	/// <summary>
	/// Runs an action from Windows' message loop instead of from the framework's dispatcher. That is the place for a call
	/// that runs a message loop of its own: no application code waits for its return, so the application goes on inside it.
	/// </summary>
	/// <param name="action">The action.</param>
	internal void RunFromMessageLoop(Action action)
	{
		_messageLoopActions.Enqueue(action);
		if (!PInvoke.PostMessage(Hwnd, _runMessage, default, default))
		{
			this.LogError()?.Error($"{nameof(PInvoke.PostMessage)} failed: {WindowsHelper.GetErrorMessage()}");
		}
	}

	/// <summary>
	/// Runs a call that has a message loop of its own, and keeps the application running meanwhile. Only inside
	/// <see cref="RunFromMessageLoop"/>.
	/// </summary>
	/// <remarks>
	/// SDL keeps the main loop alive in the modal loops Windows announces with a message (moving and sizing a window, its
	/// menus). OLE announces nothing, so this sends SDL the message of a menu.
	/// </remarks>
	/// <param name="modalCall">The call.</param>
	internal void KeepRunningDuring(Action modalCall)
	{
		_ = PInvoke.SendMessage(Hwnd, PInvoke.WM_ENTERMENULOOP, default, default);
		try
		{
			modalCall();
		}
		finally
		{
			_ = PInvoke.SendMessage(Hwnd, PInvoke.WM_EXITMENULOOP, default, default);
		}
	}

	/// <summary>Takes the clip path of a frame that was just presented.</summary>
	/// <param name="clip">The path. It belongs to the framework.</param>
	internal void OnNativeElementClip(GfxPath clip)
	{
		if (NativeElementClipChanged is null)
		{
			return;
		}

		NativeElementClip.Reset();
		_ = clip.Op(clip, GfxPathOp.Union, NativeElementClip);
		NativeElementClipChanged.Invoke();
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
	private static LRESULT WindowProcedure(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
	{
		_ = _byHandle.TryGetValue(hwnd, out var subclass);

		// An exception must not reach Windows.
		try
		{
			if (subclass is not null && subclass.TryHandle(msg, wParam, lParam, out var result))
			{
				return result;
			}
		}
		catch (Exception e)
		{
			typeof(WindowsWindowSubclass).LogError()?.Error($"Handling the message 0x{msg:X4} failed.", e);
		}

		var sdlResult = WindowsHelper.CallWindowProcedure(_sdlProcedure, hwnd, msg, wParam, lParam);

		try
		{
			subclass?.AfterSdl(msg, lParam);
		}
		catch (Exception e)
		{
			typeof(WindowsWindowSubclass).LogError()?.Error($"Following up the message 0x{msg:X4} failed.", e);
		}

		return sdlResult;
	}

	/// <summary>Handles a message instead of SDL.</summary>
	/// <returns>True when SDL must not see it.</returns>
	private bool TryHandle(uint msg, WPARAM wParam, LPARAM lParam, out LRESULT result)
	{
		result = default;

		if (msg == _runMessage && _runMessage != 0)
		{
			if (_messageLoopActions.TryDequeue(out var action))
			{
				action();
			}

			return true;
		}

		if (TryHandleFrame(msg, wParam, lParam, out result) || TryHandleNonClientPointer(msg, wParam, lParam))
		{
			return true;
		}

		switch (msg)
		{
			case PInvoke.WM_ERASEBKGND when _paintsOnNextErase:
				// The frame that was drawn while the window was hidden is lost. Painting right here, and not when SDL has
				// shown the window, is what keeps it from flashing. Only the first time: hosted native windows would
				// flicker otherwise.
				_paintsOnNextErase = false;
				Window.DrawFrame(SDL_GetTicksNS());
				result = new LRESULT(1);
				return true;

			case PInvoke.WM_LBUTTONDOWN:
			case PInvoke.WM_RBUTTONDOWN:
			case PInvoke.WM_MBUTTONDOWN:
			case PInvoke.WM_XBUTTONDOWN:
			case PInvoke.WM_POINTERDOWN:
			case PInvoke.WM_TOUCH:
				// After a hosted native window (a web view) had the keyboard, a click on the page must bring it back:
				// Windows does that only when it activates the window, which is active already.
				if (PInvoke.GetFocus() != Hwnd)
				{
					_ = PInvoke.SetFocus(Hwnd);
				}

				return false;

			case PInvoke.WM_SYSCOMMAND when ((uint)wParam.Value & 0xFFF0) == PInvoke.SC_KEYMENU && lParam.Value == ' ':
				// Alt+Space opens the window's menu. SDL suppresses it together with the mnemonics of a menu bar.
				result = PInvoke.DefWindowProc(Hwnd, msg, wParam, lParam);
				return true;
		}

		return false;
	}

	/// <summary>Follows up a message SDL has handled.</summary>
	private void AfterSdl(uint msg, LPARAM lParam)
	{
		switch (msg)
		{
			case PInvoke.WM_WINDOWPOSCHANGED:
				OnPlacementChanged();
				break;
			case PInvoke.WM_DPICHANGED:
			case PInvoke.WM_DWMCOMPOSITIONCHANGED:
				UpdateDesktopFrame();
				break;
			case PInvoke.WM_SETTINGCHANGE when lParam.Value != 0 && new PCWSTR((char*)lParam.Value).ToString() == "ImmersiveColorSet":
				ApplyTheme();
				break;
		}
	}

	// Raised for a close the user asked for. The application may still cancel it, so the arguments are looked at later.
	private void OnClosing(object? sender, AppWindowClosingEventArgs e) => _closing = e;

	private void OnTitleBarChanged(object? sender, EventArgs e) => UpdateFrame();
}
