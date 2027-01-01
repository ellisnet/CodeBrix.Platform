using CodeBrix.Platform.Extensions.Storage.Pickers;
using CodeBrix.Platform.Extensions.System;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.NativeElementHosting;
using CodeBrix.Platform.UI.Runtime.Extensions.System;
using CodeBrix.Platform.UI.Runtime.Sdl;
using CodeBrix.Sdl3;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using Windows.UI.ViewManagement;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Linux;

/// <summary>
/// What the shared SDL host needs to know about Linux. The one place that knows whether SDL runs on X11 or on Wayland.
/// </summary>
/// <param name="videoDriver">What the application asked for in the host-builder chain.</param>
internal sealed unsafe class LinuxPlatform(LinuxVideoDriver videoDriver) : ISdlPlatform
{
	// The X keycode of a key is its evdev code plus 8.
	private const uint EvdevToXkbOffset = 8;

	private SdlVideoDriverChoice _choice;
	private bool _isX11;
	private bool _isWayland;
	private X11DropTarget? _dropTarget;
	private IntPtr _surfaceDisplay;

	/// <inheritdoc />
	public bool SupportsWindowPosition => !_isWayland;

	/// <inheritdoc />
	public bool CanRestoreWithoutActivation => !_isWayland;

	/// <inheritdoc />
	/// <remarks>
	/// SDL maps the window, and asks for its activation with the time of the last input the window got. A compositing
	/// window manager may keep a minimised window mapped, for its live previews. Mapping does nothing then, and the
	/// request is refused as stealing the focus as soon as the user has worked elsewhere. What such a window manager
	/// accepts is a request on behalf of the user.
	/// </remarks>
	public bool RestoreMinimized(SdlWindow window)
	{
		if (!_isX11)
		{
			return SDL_RestoreWindow(window.Handle);
		}

		// Asked first: SDL maps the window.
		var handles = SDLNativeWindowHandles.FromWindow(window.Handle);
		var wasMapped = X11WindowActivation.IsMapped(handles.X11Display, (nuint)handles.X11Window);
		var isRestored = SDL_RestoreWindow(window.Handle);
		if (wasMapped)
		{
			X11WindowActivation.Request(handles.X11Display, (nuint)handles.X11Window);
		}

		return isRestored;
	}

	/// <inheritdoc />
	public bool KeypadFollowsNumLock => true;

	/// <inheritdoc />
	public double WheelUnitsPerNotch => ScrollContentPresenter.ScrollViewerDefaultMouseWheelDelta;

	// Right is negative on Linux and positive on Windows, as it always was; changing it would turn horizontal scrolling
	// around in existing applications.
	/// <inheritdoc />
	public int HorizontalWheelSign => -1;

	/// <inheritdoc />
	public SdlVideoDriverChoice ChooseVideoDriver()
		=> _choice = LinuxVideoDriverSelection.Choose(videoDriver, Environment.GetEnvironmentVariable);

	/// <inheritdoc />
	public void BeforeSdlInit()
	{
		// SDL's default asks the window manager to stop compositing for this window. That is for games.
		SDL_SetHint(SDL_HINT_VIDEO_X11_NET_WM_BYPASS_COMPOSITOR, "0"u8);

		// The software renderer must not need the GPU: SDL may otherwise show a window surface through OpenGL.
		SDL_SetHint(SDL_HINT_FRAMEBUFFER_ACCELERATION, "0"u8);
	}

	/// <inheritdoc />
	public void AfterSdlInit(string videoDriver)
	{
		_isX11 = videoDriver == LinuxVideoDriverSelection.X11;
		_isWayland = videoDriver == LinuxVideoDriverSelection.Wayland;

		if (_isX11 && _choice.Hint?.StartsWith(LinuxVideoDriverSelection.Wayland, StringComparison.Ordinal) == true)
		{
			this.LogWarn()?.Warn($"SDL could not start its Wayland driver, although {_choice.Reason}. The application runs on X11, through XWayland. {_choice.Advice}");
		}
	}

	/// <inheritdoc />
	public void RegisterExtensions(SdlHost host)
	{
		ApiExtensibility.Register(typeof(ILauncherExtension), owner => new LinuxLauncherExtension(owner));

		ApiExtensibility.Register<FileOpenPicker>(typeof(IFileOpenPickerExtension), picker => new LinuxFilePickerExtension(picker, () => GetPortalParent(host)));
		ApiExtensibility.Register<FolderPicker>(typeof(IFolderPickerExtension), picker => new LinuxFilePickerExtension(picker, () => GetPortalParent(host)));
		ApiExtensibility.Register<FileSavePicker>(typeof(IFileSavePickerExtension), picker => new LinuxFileSaverExtension(picker, () => GetPortalParent(host)));

		ApiExtensibility.Register<XamlRoot>(typeof(INativeOpenGLWrapper), LinuxOpenGL.Create);

		// SDL knows files and text only. X11 lets the head do better; Wayland needs the seat, which SDL keeps to itself.
		if (_isX11)
		{
			_dropTarget = new X11DropTarget(host);
		}
		else
		{
			SdlDropTarget.Attach(host);
		}
	}

	/// <inheritdoc />
	public void OnWindowCreated(SdlWindow window) => _dropTarget?.Add(window);

	/// <inheritdoc />
	public void OnWindowDestroying(SdlWindow window) => _dropTarget?.Remove(window);

	/// <inheritdoc />
	public object? NativeWindowFor(SdlWindow window)
		=> _isX11 ? new X11NativeWindow((IntPtr)SDLNativeWindowHandles.FromWindow(window.Handle).X11Window)
			: _isWayland ? new WaylandNativeWindow()
			: null;

	/// <inheritdoc />
	/// <remarks>
	/// Vulkan's present queue in Mesa waits for events on the connection of the surface. On SDL's connection it takes
	/// SDL's wake-up message off the socket while SDL sleeps on that socket, and the application stands still until
	/// SDL's own safety poll, up to three seconds later.
	/// </remarks>
	public IntPtr GetX11SurfaceDisplay(SdlWindow window)
	{
		var sdlDisplay = SDLNativeWindowHandles.FromWindow(window.Handle).X11Display;
		if (_surfaceDisplay == IntPtr.Zero)
		{
			_surfaceDisplay = Xlib.XOpenDisplay(Xlib.XDisplayString(sdlDisplay));
		}

		// Two connections have no common order: what SDL has asked for must have happened before the other one is used.
		_ = Xlib.XSync(sdlDisplay, false);
		return _surfaceDisplay;
	}

	/// <inheritdoc />
	public void ReportUnsupported(string api, string reason)
	{
		if (_isWayland)
		{
			WaylandNotSupported.WarnOnce(api, reason);
		}
		else
		{
			this.LogError()?.Error($"{api} had no effect: {reason}");
		}
	}

	/// <inheritdoc />
	public void SetCaptionButton(SdlWindow window, SdlCaptionButton button, bool enabled)
	{
		if (_isX11)
		{
			// A hint: the button goes and the menu entry is greyed, but a taskbar may still minimise the window.
			var function = button == SdlCaptionButton.Minimize ? MotifHints.FunctionMinimize : MotifHints.FunctionMaximize;
			UpdateHints(window, hints => hints.WithFunction(function, enabled));
		}
		else if (_isWayland && !enabled)
		{
			WaylandNotSupported.WarnOnce(
				button == SdlCaptionButton.Minimize ? "OverlappedPresenter.IsMinimizable" : "OverlappedPresenter.IsMaximizable",
				"the protocol has no request to remove a title bar button.");
		}
	}

	/// <inheritdoc />
	public void SetBorderAndTitleBar(SdlWindow window, bool hasBorder, bool hasTitleBar)
	{
		if (_isX11)
		{
			// Only the title bar. The border has no effect on its own, as in WinUI.
			UpdateHints(window, hints => hints.WithDecoration(MotifHints.DecorationTitle, hasTitleBar));
		}
		else
		{
			// Wayland's decorations are all or nothing.
			_ = SDL_SetWindowBordered(window.Handle, hasBorder || hasTitleBar);
		}
	}

	/// <inheritdoc />
	public uint NormalizeScanCode(ushort raw) => _isWayland ? raw + EvdevToXkbOffset : raw;

	/// <summary>The desktop portal's name for the window its dialogs belong to; empty for none.</summary>
	private string GetPortalParent(SdlHost host)
	{
		var window = host.FindWindow(ApplicationView.GetForCurrentViewSafe()) ?? (host.Windows is [.., var last] ? last : null);
		if (window is null)
		{
			return "";
		}

		if (_isWayland)
		{
			// The compositor exports the window when it is shown. One without that protocol gives no handle.
			return PortalFileChooserRequest.WaylandParent(SDL_GetStringProperty(SDL_GetWindowProperties(window.Handle), SDL_PROP_WINDOW_WAYLAND_XDG_TOPLEVEL_EXPORT_HANDLE_STRING, null));
		}

		return _isX11 ? PortalFileChooserRequest.X11Parent(SDLNativeWindowHandles.FromWindow(window.Handle).X11Window) : "";
	}

	private static void UpdateHints(SdlWindow window, Func<MotifHints, MotifHints> change)
	{
		var handles = SDLNativeWindowHandles.FromWindow(window.Handle);
		X11WindowHints.Update(handles.X11Display, (nuint)handles.X11Window, change);
	}
}
