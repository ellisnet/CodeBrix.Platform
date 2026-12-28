using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.ApplicationModel.DataTransfer;
using CodeBrix.Platform.Extensions.Storage.Pickers;
using CodeBrix.Platform.Extensions.System;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.NativeElementHosting;
using CodeBrix.Platform.UI.Runtime.Skia.Extensions.System;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Platform.UI.UI.Input.Internal;
using CodeBrix.Sdl3;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.ApplicationModel.DataTransfer.DragDrop.Core;
using Windows.Graphics;
using Windows.Networking.Connectivity;
using Windows.Storage.Pickers;
using Windows.System.Profile.Internal;
using Windows.Win32;
using Windows.Win32.Graphics.GdiPlus;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// What the shared SDL host needs to know about Windows, and the registration of everything SDL has no call for.
/// </summary>
internal sealed unsafe class WindowsPlatform : ISdlPlatform
{
	/// <summary>SDL's name for its Windows driver.</summary>
	private const string VideoDriver = "windows";

	private static nuint _gdiPlusToken;

	// SDL's clipboard on Windows knows text and pictures only; WindowsClipboard knows the rest.
	/// <inheritdoc />
	public bool UsesSdlClipboard => false;

	/// <inheritdoc />
	public bool SupportsWindowPosition => true;

	/// <inheritdoc />
	public bool KeypadFollowsNumLock => true;

	/// <inheritdoc />
	public double WheelUnitsPerNotch => ScrollContentPresenter.ScrollViewerDefaultMouseWheelDelta;

	// Right is positive on Windows and negative on Linux, as it always was; changing it would turn horizontal scrolling
	// around in existing applications.
	/// <inheritdoc />
	public int HorizontalWheelSign => 1;

	/// <inheritdoc />
	public SdlVideoDriverChoice ChooseVideoDriver()
		=> new(VideoDriver, "it is the driver for Windows desktops", "A window needs a desktop session: a service or a remote shell has none.");

	/// <inheritdoc />
	public void BeforeSdlInit()
	{
		// The software renderer must not need the GPU. (It is SDL's default on Windows; here so that it stays so.)
		SDL_SetHint(SDL_HINT_FRAMEBUFFER_ACCELERATION, "0"u8);

		// SDL would paint a new window black. WindowsWindowSubclass paints its first frame instead.
		SDL_SetHint(SDL_HINT_WINDOWS_ERASE_BACKGROUND_MODE, "never"u8);
	}

	/// <inheritdoc />
	public void AfterSdlInit(string videoDriver)
	{
		// SDL has declared the process aware of each monitor's scale by now, which must come before anything here.

		// SDL initialises OLE too, but goes on without when it fails. Never undone: the head needs OLE until the end.
		var result = PInvoke.OleInitialize();
		if (result.Failed)
		{
			this.LogError()?.Error(WindowsApartment.Explain($"OLE could not be started, so nothing can be dragged into or out of the application and the clipboard may fail: {WindowsHelper.GetErrorMessage(result)}"));
		}

		// Only for the outlines of hosted native windows.
		GdiplusStartupOutput output = default;
		var status = PInvoke.GdiplusStartup(ref _gdiPlusToken, new GdiplusStartupInput { GdiplusVersion = 1 }, ref output);
		if (status != Status.Ok)
		{
			this.LogError()?.Error($"{nameof(PInvoke.GdiplusStartup)} failed: {status}");
		}
	}

	/// <inheritdoc />
	public void RegisterExtensions(SdlHost host)
	{
		ApiExtensibility.Register<AppWindow>(typeof(INativeInputNonClientPointerSource), appWindow => WindowsWindowSubclass.For((SdlWindow)appWindow.NativeAppWindow)!);

		ApiExtensibility.Register(typeof(ILauncherExtension), owner => new WindowsLauncherExtension(owner));
		ApiExtensibility.Register(typeof(IAnalyticsInfoExtension), _ => WindowsAnalyticsInfoExtension.Instance);
		ApiExtensibility.Register(typeof(IConnectionProfileExtension), _ => WindowsConnectionProfileExtension.Instance);

		ApiExtensibility.Register<FileOpenPicker>(typeof(IFileOpenPickerExtension), picker => new WindowsFileOpenPickerExtension(picker));
		ApiExtensibility.Register<FolderPicker>(typeof(IFolderPickerExtension), picker => new WindowsFileOpenPickerExtension(picker));
		ApiExtensibility.Register<FileSavePicker>(typeof(IFileSavePickerExtension), picker => new WindowsFileSavePickerExtension(picker));

		ApiExtensibility.Register<ContentPresenter>(typeof(ContentPresenter.INativeElementHostingExtension), presenter => new WindowsNativeElementHostingExtension(presenter));
		ApiExtensibility.Register<CoreWebView2>(typeof(INativeWebViewProvider), owner => new WindowsNativeWebViewProvider(owner));
		ApiExtensibility.Register<XamlRoot>(typeof(INativeOpenGLWrapper), _ => new WindowsNativeOpenGLWrapper());

		var clipboard = new WindowsClipboard(host);
		ApiExtensibility.Register(typeof(IClipboardExtension), _ => clipboard);

		// SDL's drops are files and text only. SdlDropTarget is not attached here, so SDL's drop events stay off: with them
		// on, SDL would take the one drop target a window can have.
		ApiExtensibility.Register<DragDropManager>(typeof(IDragDropExtension), manager => new WindowsDragDrop(manager));
	}

	/// <inheritdoc />
	public void OnWindowCreated(SdlWindow window) => WindowsWindowSubclass.Attach(window);

	/// <inheritdoc />
	public void OnWindowDestroying(SdlWindow window) => WindowsWindowSubclass.For(window)?.Detach();

	/// <inheritdoc />
	public object? NativeWindowFor(SdlWindow window) => new Win32NativeWindow(GetHandle(window));

	/// <inheritdoc />
	public void ReportUnsupported(string api, string reason) => this.LogError()?.Error($"{api} had no effect: {reason}");

	/// <inheritdoc />
	public bool TryExtendContentIntoTitleBar(SdlWindow window, bool extend)
	{
		WindowsWindowSubclass.For(window)?.UpdateFrame();
		return true;
	}

	/// <inheritdoc />
	public bool TrySetResizable(SdlWindow window, bool isResizable)
	{
		WindowsWindowSubclass.For(window)?.SetIsResizable(isResizable);
		return true;
	}

	/// <inheritdoc />
	public void SetCaptionButton(SdlWindow window, SdlCaptionButton button, bool enabled)
		=> WindowsWindowSubclass.For(window)?.SetCaptionButton(button, enabled);

	/// <inheritdoc />
	public void SetBorderAndTitleBar(SdlWindow window, bool hasBorder, bool hasTitleBar)
		=> WindowsWindowSubclass.For(window)?.SetBorderAndTitleBar(hasBorder, hasTitleBar);

	// Launch sizes and size limits are those of the framed window on Windows, as they always were.

	/// <inheritdoc />
	public SizeInt32 LaunchSizeFrame(SdlWindow window) => MeasureFrame(window);

	/// <inheritdoc />
	public SizeInt32 SizeLimitFrame(SdlWindow window) => MeasureFrame(window);

	/// <inheritdoc />
	public void ApplyNativeElementClip(SdlWindow window, GfxPath clip) => WindowsWindowSubclass.For(window)?.OnNativeElementClip(clip);

	// SDL gives the scan code with a prefix in the high byte for the extended keys (the arrows, for one). Applications have
	// always seen the low byte, which is what the message carries.
	/// <inheritdoc />
	public uint NormalizeScanCode(ushort raw) => raw & 0xFFu;

	/// <summary>The window's handle.</summary>
	/// <param name="window">The window.</param>
	/// <returns>The HWND.</returns>
	internal static nint GetHandle(SdlWindow window) => (nint)SDLNativeWindowHandles.FromWindow(window.Handle).Win32Hwnd;

	// What SDL measures: the difference between the window's and the client area's rectangles right now, so it is right with
	// content extended into the title bar as well.
	private static SizeInt32 MeasureFrame(SdlWindow window)
	{
		int left = 0, top = 0, right = 0, bottom = 0;
		return SDL_GetWindowBordersSize(window.Handle, &top, &left, &bottom, &right) ? new SizeInt32(left + right, top + bottom) : default;
	}
}
