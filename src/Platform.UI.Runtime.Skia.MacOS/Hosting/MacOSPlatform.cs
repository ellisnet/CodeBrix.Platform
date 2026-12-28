using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using Windows.Graphics;
using Windows.System;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS;

/// <summary>
/// What the shared SDL host needs to know about macOS.
/// </summary>
/// <remarks>
/// SDL owns <c>NSApplication</c>, its delegate, the windows and the event loop. <c>libCodeBrixNativeMac.dylib</c> adds what
/// SDL has no call for, to the <c>NSWindow</c> SDL made. Nothing may create <c>NSApplication</c> before SDL does: SDL would
/// then neither see the key events nor turn Quit into a request.
/// </remarks>
/// <param name="systemAppName">The name <c>UseSystemAppName</c> gave the application, or null.</param>
/// <param name="useSystemMenuBar">Whether <c>UseSystemMenuBar</c> was called.</param>
internal sealed unsafe class MacOSPlatform(string? systemAppName, bool useSystemMenuBar) : ISdlPlatform
{
	private readonly Dictionary<SdlWindow, MacOSWindow> _windows = new();
	private readonly Dictionary<SdlWindow, IntPtr> _metalViews = new();

	/// <inheritdoc />
	public bool SupportsWindowPosition => true;

	// A Mac keyboard has no Num Lock.
	/// <inheritdoc />
	public bool KeypadFollowsNumLock => false;

	// SDL gives a precise device a tenth of its delta, and a wheel its lines. Times 10, that is the delta as it is and ten
	// per line, the numbers this head always gave.
	/// <inheritdoc />
	public double WheelUnitsPerNotch => 10;

	// SDL turns the sign of NSEvent.scrollingDeltaX around; this turns it back, so right stays negative.
	/// <inheritdoc />
	public int HorizontalWheelSign => -1;

	/// <inheritdoc />
	public SdlVideoDriverChoice ChooseVideoDriver()
		=> new("cocoa", "it is the driver for macOS", "Start the application in a desktop session, not over a remote shell.");

	/// <inheritdoc />
	public void BeforeSdlInit()
	{
		// SDL's defaults suit games. Without these, a trackpad stops scrolling the moment the fingers leave it, and a held
		// letter offers accents instead of repeating.
		SDL_SetHint(SDL_HINT_MAC_SCROLL_MOMENTUM, "1"u8);
		SDL_SetHint(SDL_HINT_MAC_PRESS_AND_HOLD, "0"u8);

		if (systemAppName is null)
		{
			return;
		}

		// AppKit reads the name when NSApplication starts, which SDL_Init does.
		if (!NativeCodeBrix.codebrix_application_set_name(systemAppName))
		{
			throw new InvalidOperationException("The macOS application name could not be configured. Run the host on the main thread; this macOS version must support updating AppKit's in-process bundle-name cache.");
		}

		// The names in SDL's own application menu ("Hide ...", "Quit ...").
		SDL_SetAppMetadataProperty(SDL_PROP_APP_METADATA_NAME_STRING, systemAppName);
	}

	/// <inheritdoc />
	public void AfterSdlInit(string videoDriver)
	{
		// Commented out: this gave the running process the name of UseSystemAppName in the Dock, which only non-public macOS
		// API can do (App Review guideline 2.5.1). The Dock's name comes from the .app and its Info.plist. The menu bar's
		// name does not depend on this; BeforeSdlInit sets it. See the note in CDBRXApplication.m.
		//NativeCodeBrix.codebrix_application_update_running_name();

		// SDL gives an application without menus a standard menu bar. The shortcuts of its Window menu (Cmd+W, Cmd+M,
		// Ctrl+Cmd+F) belong to the application, as they always did; the menu entries themselves stay.
		NativeMenus.codebrix_menu_release_window_shortcuts();

		if (NativeCodeBrix.codebrix_application_is_bundled())
		{
			// An application bundle keeps its content in its Resources folder.
			Windows.Storage.StorageFile.ResourcePathBase = Path.Combine(Windows.ApplicationModel.Package.Current.InstalledPath, "Resources");
		}
	}

	/// <summary>
	/// Registers what only this head has. Everything else (windows, input, clipboard, theme, display) is the shared host's.
	/// </summary>
	/// <param name="host">The host.</param>
	public void RegisterExtensions(SdlHost host)
	{
		MacOSAnalyticsInfoExtension.Register();
		MacOSBadgeUpdaterExtension.Register();
		MacOSPickerPanel.Register(host);
		MacOSFileOpenPickerExtension.Register();
		MacOSFileSavePickerExtension.Register();
		MacOSFolderPickerExtension.Register();
		MacOSLauncherExtension.Register();
		MacOSNativeElementHostingExtension.Register();
		MacOSNativeOpenGLWrapper.Register();
		MacOSNativeWebViewProvider.Register();
		MacOSMediaPlayerExtension.Register();
		MacOSMediaPlayerPresenterExtension.Register();

		// Files and text can be dropped on a window. The head could not do that before it ran on SDL.
		SdlDropTarget.Attach(host);

		if (useSystemMenuBar)
		{
			MacOSMenuBarExtension.Register(systemAppName);
		}
	}

	/// <inheritdoc />
	public SDL_WindowFlags ExtraWindowFlags(bool gpu) => gpu ? SDL_WindowFlags.SDL_WINDOW_METAL : 0;

	/// <inheritdoc />
	public void OnWindowCreated(SdlWindow window) => _windows.Add(window, new MacOSWindow(window));

	/// <inheritdoc />
	public void OnWindowDestroying(SdlWindow window)
	{
		if (_windows.Remove(window, out var native))
		{
			native.Dispose();
		}
	}

	/// <inheritdoc />
	public object? NativeWindowFor(SdlWindow window) => MacOSNativeWindow.Of(window);

	/// <inheritdoc />
	public void ReportUnsupported(string api, string reason) => this.LogError()?.Error($"{api} had no effect: {reason}");

	/// <inheritdoc />
	public void SetCaptionButton(SdlWindow window, SdlCaptionButton button, bool enabled) => Find(window)?.SetCaptionButton(button, enabled);

	/// <inheritdoc />
	public void SetBorderAndTitleBar(SdlWindow window, bool hasBorder, bool hasTitleBar)
	{
		// Only the title bar. An NSWindow has no border of its own to switch off, so that flag never had an effect here.
		_ = SDL_SetWindowBordered(window.Handle, hasTitleBar);
		Find(window)?.ApplyCaptionButtons();
	}

	/// <summary>
	/// The title bar's height: this head's size limits have always meant the framed window. SDL cannot tell the size of the
	/// frame on macOS.
	/// </summary>
	/// <param name="window">The window.</param>
	/// <returns>The frame to subtract, in points, which are SDL's window coordinates here.</returns>
	public SizeInt32 SizeLimitFrame(SdlWindow window)
	{
		NativeCodeBrix.codebrix_window_get_frame_size(MacOSNativeWindow.HandleOf(window), out var width, out var height);
		return new SizeInt32((int)Math.Round(width), (int)Math.Round(height));
	}

	/// <inheritdoc />
	public void ApplyNativeElementClip(SdlWindow window, GfxPath clip) => Find(window)?.ApplyClip(clip);

	/// <inheritdoc />
	public IntPtr GetMetalLayer(SdlWindow window)
	{
		if (!_metalViews.TryGetValue(window, out var view))
		{
			view = SDL_Metal_CreateView(window.Handle);
			if (view == IntPtr.Zero)
			{
				this.LogError()?.Error($"SDL_Metal_CreateView failed: {SDL_GetError()}");
				return IntPtr.Zero;
			}

			_metalViews.Add(window, view);
		}

		return SDL_Metal_GetLayer(view);
	}

	/// <inheritdoc />
	public void ReleaseMetalLayer(SdlWindow window)
	{
		if (_metalViews.Remove(window, out var view))
		{
			SDL_Metal_DestroyView(view);
		}
	}

	/// <inheritdoc />
	public bool PreviewKeyDown(SdlWindow window, VirtualKey key, VirtualKeyModifiers modifiers)
	{
		if (key == VirtualKey.Escape)
		{
			Find(window)?.LeaveFullScreen();
		}

		// SDL sees every key event before AppKit gives it to a menu or a view. What one of those took is not for the page.
		return (key != VirtualKey.None && MacOSMenuBarExtension.TryTakeShortcut(key, modifiers))
			|| NativeCodeBrix.codebrix_native_has_focus(MacOSNativeWindow.HandleOf(window));
	}

	/// <inheritdoc />
	public uint NormalizeScanCode(ushort raw) => raw;

	// Cocoa leaves objects for the enclosing pool to free, and SDL's own pools do not span the calls it makes to us.

	/// <inheritdoc />
	public IntPtr BeginIterate() => NativeObjC.objc_autoreleasePoolPush();

	/// <inheritdoc />
	public void EndIterate(IntPtr token) => NativeObjC.objc_autoreleasePoolPop(token);

	private MacOSWindow? Find(SdlWindow window) => _windows.GetValueOrDefault(window);
}
