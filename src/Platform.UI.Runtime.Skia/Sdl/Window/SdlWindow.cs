using System.Diagnostics;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.Xaml.Controls;
using CodeBrix.Sdl3;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel;
using Windows.UI.Core;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// One SDL window and the framework window it carries. Everything here runs on the main thread, except
/// <see cref="IXamlRootHost.InvalidateRender"/>.
/// </summary>
/// <remarks>
/// The parts: this file has creation, showing, closing and events; <c>.Sizing</c> has units, sizes and positions;
/// <c>.State</c> has the presenter; <c>.Rendering</c> has the frames.
/// </remarks>
internal sealed unsafe partial class SdlWindow : NativeWindowWrapperBase, IXamlRootHost
{
	/// <summary>How long after a mouse press an activation still counts as caused by it.</summary>
	private const ulong ClickActivationNs = 200_000_000;

	private readonly IDisposable? _backgroundSubscription;
	private SDL_Window* _handle;
	private SdlKeyboard? _keyboard;
	private SdlPointer? _pointer;

	/// <summary>Creates the window, hidden.</summary>
	/// <param name="host">The host.</param>
	/// <param name="window">The framework window.</param>
	/// <param name="xamlRoot">Its root.</param>
	internal SdlWindow(SdlHost host, Microsoft.UI.Xaml.Window window, XamlRoot xamlRoot)
		: base(window, xamlRoot)
	{
		Host = host;
		AppWindowId = window.AppWindow.Id;

		CreateSdlWindow();
		host.RegisterWindow(this);

		// Characters must come with key events whether or not a text control has the focus, as they always have.
		if (!SDL_StartTextInput(_handle))
		{
			this.LogWarn()?.Warn($"SDL_StartTextInput failed: {SDL_GetError()}");
		}

		// The order matters: the framework reads the scale as soon as it knows the window, and the window must exist for
		// that. From here on the keyboard and pointer sources exist too.
		XamlRootMap.Register(xamlRoot, this);

		// Set before anyone reads them.
		UpdateDisplay();
		UpdateMetrics();

		_backgroundSubscription = window.RegisterBackgroundChangedEvent((_, _) => UpdateBackground());
		UpdateBackground();

		Host.Platform.OnWindowCreated(this);
		if (window.AppWindow.TitleBar.ExtendsContentIntoTitleBar)
		{
			ExtendContentIntoTitleBar(true);
		}

		ApplyPackageProperties();

		this.LogInfo()?.Info($"Window {(uint)WindowId} created: {ClientSize.Width} x {ClientSize.Height} raw pixels, scale {Units.Scale}, density {Units.Density}.");
	}

	/// <summary>The host.</summary>
	internal SdlHost Host { get; }

	/// <summary>The SDL window. Null once <see cref="IsClosed"/>; the head must not keep it.</summary>
	internal SDL_Window* Handle => _handle;

	/// <summary>SDL's id of the window, which its events carry.</summary>
	internal SDL_WindowID WindowId { get; private set; }

	/// <summary>The framework's id of the window.</summary>
	internal Microsoft.UI.WindowId AppWindowId { get; }

	/// <summary>Whether the window was closed and its SDL window destroyed.</summary>
	internal bool IsClosed => _handle is null;

	/// <summary>The keyboard, once the framework asked for it.</summary>
	internal SdlKeyboard? Keyboard => _keyboard;

	/// <summary>The pointers, once the framework asked for them.</summary>
	internal SdlPointer? Pointer => _pointer;

	/// <inheritdoc />
	UIElement? IXamlRootHost.RootElement => Window?.RootElement;

	/// <inheritdoc />
	public override object? NativeWindow => IsClosed ? null : Host.Platform.NativeWindowFor(this);

	/// <inheritdoc />
	public override string Title
	{
		get => IsClosed ? "" : SDL_GetWindowTitle(_handle) ?? "";
		set
		{
			if (!IsClosed && !SDL_SetWindowTitle(_handle, value ?? ""))
			{
				this.LogError()?.Error($"SDL_SetWindowTitle failed: {SDL_GetError()}");
			}
		}
	}

	/// <summary>Takes the window's keyboard. Called by its constructor.</summary>
	/// <param name="keyboard">The keyboard.</param>
	internal void SetKeyboard(SdlKeyboard keyboard)
		=> _keyboard = _keyboard is null ? keyboard : throw new InvalidOperationException("The window has a keyboard already.");

	/// <summary>Takes the window's pointers. Called by their constructor.</summary>
	/// <param name="pointer">The pointers.</param>
	internal void SetPointer(SdlPointer pointer)
		=> _pointer = _pointer is null ? pointer : throw new InvalidOperationException("The window has a pointer source already.");

	/// <summary>Handles an SDL window event.</summary>
	/// <param name="e">The event.</param>
	internal void OnWindowEvent(in SDL_WindowEvent e)
	{
		if (IsClosed)
		{
			return;
		}

		this.LogTrace()?.Trace($"Window {(uint)WindowId}: {e.type} ({e.data1}, {e.data2}), flags {SDL_GetWindowFlags(_handle)}");

		switch (e.type)
		{
			case SDL_EventType.SDL_EVENT_WINDOW_MOVED:
			case SDL_EventType.SDL_EVENT_WINDOW_RESIZED:
			case SDL_EventType.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED:
				UpdateMetrics();
				break;

			case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_CHANGED:
			case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED:
				OnDisplayChanged();
				break;

			case SDL_EventType.SDL_EVENT_WINDOW_SHOWN:
			case SDL_EventType.SDL_EVENT_WINDOW_HIDDEN:
			case SDL_EventType.SDL_EVENT_WINDOW_OCCLUDED:
				UpdateVisibility();
				RequestFrameNow();
				break;

			case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
				UpdateVisibility();
				UpdateMetrics();
				RequestFrameNow();
				break;

			case SDL_EventType.SDL_EVENT_WINDOW_MINIMIZED:
			case SDL_EventType.SDL_EVENT_WINDOW_MAXIMIZED:
			case SDL_EventType.SDL_EVENT_WINDOW_RESTORED:
			case SDL_EventType.SDL_EVENT_WINDOW_ENTER_FULLSCREEN:
			case SDL_EventType.SDL_EVENT_WINDOW_LEAVE_FULLSCREEN:
				UpdateVisibility();
				UpdateMetrics();
				RequestFrameNow();
				OnStateChanged(e.type);
				break;

			case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
				ActivationState = IsActivationByClick(e.timestamp) ? CoreWindowActivationState.PointerActivated : CoreWindowActivationState.CodeActivated;
				break;

			case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
				ActivationState = CoreWindowActivationState.Deactivated;
				break;

			case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_ENTER:
				_pointer?.ProcessMouseEnter(e.timestamp);
				break;

			case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
				_pointer?.ProcessMouseLeave(e.timestamp);
				break;

			case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
				_ = RequestClose();
				break;
		}
	}

	/// <summary>Closes the window the way its close button does: the application may refuse.</summary>
	/// <returns>True when the window closed.</returns>
	internal bool RequestClose()
	{
		if (IsClosed)
		{
			return true;
		}

		if (RaiseClosing().Cancel)
		{
			this.LogDebug()?.Debug($"Window {(uint)WindowId}: the application cancelled the close.");
			return false;
		}

		Close();
		return true;
	}

	/// <inheritdoc />
	public override void ExtendContentIntoTitleBar(bool extend)
	{
		// The base constructor calls this before there is a window; this class's constructor calls it again.
		if (!IsClosed)
		{
			_ = Host.Platform.TryExtendContentIntoTitleBar(this, extend);
		}
	}

	/// <inheritdoc />
	public override void SetIcon(string iconPath)
	{
		if (DecodeIcon(iconPath) is { } icon)
		{
			using (icon)
			{
				ApplyIcon(icon);
			}
		}
	}

	/// <inheritdoc />
	protected internal override void Activate()
	{
		if (!IsClosed && !SDL_RaiseWindow(_handle))
		{
			this.LogDebug()?.Debug($"SDL_RaiseWindow failed: {SDL_GetError()}");
		}
	}

	/// <inheritdoc />
	protected override void ShowCore()
	{
		if (IsClosed)
		{
			return;
		}

		CorrectLaunchSize();
		_launchSize = null;

		// The window must not appear blank: one frame is ready before it is shown, and presented again right after,
		// because a windowing system may drop what is drawn into a window that is not visible yet.
		DrawFirstFrame();

		if (!SDL_ShowWindow(_handle))
		{
			this.LogError()?.Error($"SDL_ShowWindow failed: {SDL_GetError()}");
		}

		if (IsFullScreenWanted)
		{
			ApplyFullScreen(true);
		}

		UpdateDisplay();
		UpdateMetrics();
		DrawFrame(SDL_GetTicksNS());

		this.LogInfo()?.Info($"Window {(uint)WindowId} shown: {ClientSize.Width} x {ClientSize.Height} raw pixels at ({Position.X}, {Position.Y}), scale {Units.Scale}.");
	}

	/// <inheritdoc />
	protected override void CloseCore()
	{
		if (IsClosed)
		{
			return;
		}

		this.LogInfo()?.Info($"Window {(uint)WindowId} closing after {_presentedFrames} frames.");

		Host.Platform.OnWindowDestroying(this);
		if (XamlRoot is { } xamlRoot)
		{
			XamlRootMap.Unregister(xamlRoot);
		}

		_backgroundSubscription?.Dispose();
		_pointer?.ReleaseTouchAndPen();
		DisposeRenderer();

		Host.UnregisterWindow(this);
		var handle = _handle;
		_handle = null;
		SDL_DestroyWindow(handle);
	}

	private void CreateSdlWindow()
	{
		// The package is known only now: it comes with the application object.
		SDL_SetHint(SDL_HINT_APP_ID, SdlHost.GetApplicationId());

		var size = GetLaunchSize();
		var flags = SDL_WindowFlags.SDL_WINDOW_HIDDEN
			| SDL_WindowFlags.SDL_WINDOW_RESIZABLE
			| SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY
			| Host.Platform.ExtraWindowFlags(Host.Rendering.IsGpuSelected);

		// The position is left to the window manager.
		var properties = SDL_CreateProperties();
		SDL_SetStringProperty(properties, SDL_PROP_WINDOW_CREATE_TITLE_STRING, "");
		SDL_SetNumberProperty(properties, SDL_PROP_WINDOW_CREATE_WIDTH_NUMBER, size.Width);
		SDL_SetNumberProperty(properties, SDL_PROP_WINDOW_CREATE_HEIGHT_NUMBER, size.Height);
		SDL_SetNumberProperty(properties, SDL_PROP_WINDOW_CREATE_FLAGS_NUMBER, (long)flags);
		_handle = SDL_CreateWindowWithProperties(properties);
		var error = _handle is null ? SDL_GetError() : null;
		SDL_DestroyProperties(properties);

		if (_handle is null)
		{
			throw new InvalidOperationException($"SDL could not create a window: {error}");
		}

		WindowId = SDL_GetWindowID(_handle);
		Units = SdlUnits.OfWindow(_handle);
		CorrectLaunchSize();
	}

	// SDL delivers the focus before the click that caused it, so a button that is down right now counts as well.
	private bool IsActivationByClick(ulong timestampNs)
	{
		if (_pointer is { LastButtonDownNs: > 0 and var pressed } && timestampNs >= pressed && timestampNs - pressed < ClickActivationNs)
		{
			return true;
		}

		return SDL_GetMouseFocus() == _handle && SDL_GetGlobalMouseState(null, null) != 0;
	}

	private void UpdateVisibility()
	{
		if (WasShown)
		{
			IsVisible = (SDL_GetWindowFlags(_handle) & (SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_MINIMIZED)) == 0;
		}
	}

	private void ApplyPackageProperties()
	{
		var package = Package.Current;
		if (!string.IsNullOrEmpty(package.DisplayName))
		{
			Title = package.DisplayName;
		}

		if (package.Logo is not { } logo)
		{
			return;
		}

		var basePath = logo.OriginalString.Replace('\\', Path.DirectorySeparatorChar);
		var iconPath = Path.Combine(package.InstalledPath, basePath);
		if (!File.Exists(iconPath))
		{
			if (Microsoft.UI.Xaml.Media.Imaging.BitmapImage.GetScaledPath(basePath) is { } scaledPath && File.Exists(scaledPath))
			{
				iconPath = scaledPath;
			}
			else
			{
				this.LogWarn()?.Warn($"Unable to find icon file [{iconPath}] specified in the Package.appxmanifest file.");
				return;
			}
		}

		this.LogInfo()?.Info($"Loading icon file [{iconPath}] from Package.appxmanifest file");

		// Decoding can take a while, and nothing waits for the icon.
		_ = Task.Run(() =>
		{
			if (DecodeIcon(iconPath) is { } icon)
			{
				Host.Post(() =>
				{
					using (icon)
					{
						ApplyIcon(icon);
					}
				});
			}
		});
	}

	// Can run on any thread.
	private GfxBitmap? DecodeIcon(string iconPath)
	{
		if (!File.Exists(iconPath))
		{
			this.LogError()?.Error($"Couldn't find icon file [{iconPath}].");
			return null;
		}

		try
		{
			using var codec = GfxCodec.Create(iconPath);
			if (codec is not null)
			{
				var bitmap = new GfxBitmap(codec.Info.Width, codec.Info.Height, GfxColorType.Rgba8888, GfxAlphaType.Unpremul);
				if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) == GfxCodecResult.Success)
				{
					return bitmap;
				}

				bitmap.Dispose();
			}
		}
		catch (Exception e)
		{
			this.LogError()?.Error($"Couldn't read icon file [{iconPath}].", e);
			return null;
		}

		this.LogError()?.Error($"Couldn't decode icon file [{iconPath}].");
		return null;
	}

	private void ApplyIcon(GfxBitmap icon)
	{
		if (IsClosed)
		{
			return;
		}

		// SDL copies the pixels.
		var surface = SDL_CreateSurfaceFrom(icon.Width, icon.Height, SDL_PIXELFORMAT_RGBA32, icon.GetPixels(), icon.RowBytes);
		if (surface is null || !SDL_SetWindowIcon(_handle, surface))
		{
			// Some Wayland compositors take no icon from a window; the desktop file's stays.
			this.LogDebug()?.Debug($"SDL_SetWindowIcon failed: {SDL_GetError()}");
		}

		SDL_DestroySurface(surface);
	}
}
