using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using Microsoft.UI.Windowing;
using Windows.UI.Core;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS;

/// <summary>
/// What this head keeps per window: the title bar buttons, the clip of the native views, and leaving full screen.
/// </summary>
internal sealed unsafe class MacOSWindow : IDisposable
{
	private readonly SdlWindow _window;
	private readonly IntPtr _handle;
	private readonly AppWindow? _appWindow;

	private bool _isMinimizable = true;
	private bool _isMaximizable = true;
	private bool _wasFullScreen;
	private string? _lastClip;

	/// <summary>Attaches to a window that was just created.</summary>
	/// <param name="window">The window.</param>
	internal MacOSWindow(SdlWindow window)
	{
		_window = window;
		_handle = MacOSNativeWindow.HandleOf(window);
		_appWindow = window.Window?.AppWindow;

		if (_appWindow is not null)
		{
			_appWindow.Changed += OnAppWindowChanged;
		}

		if (window.Pointer is { } pointer)
		{
			pointer.PointerPressed += OnPointerPressed;
		}
	}

	/// <inheritdoc />
	public void Dispose()
	{
		if (_appWindow is not null)
		{
			_appWindow.Changed -= OnAppWindowChanged;
		}

		if (_window.Pointer is { } pointer)
		{
			pointer.PointerPressed -= OnPointerPressed;
		}
	}

	/// <summary>Enables or disables a button of the title bar.</summary>
	/// <param name="button">The button.</param>
	/// <param name="enabled">Whether it works.</param>
	internal void SetCaptionButton(SdlCaptionButton button, bool enabled)
	{
		if (button == SdlCaptionButton.Minimize)
		{
			_isMinimizable = enabled;
			NativeCodeBrix.codebrix_window_set_minimizable(_handle, enabled);
		}
		else
		{
			_isMaximizable = enabled;
			NativeCodeBrix.codebrix_window_set_maximizable(_handle, enabled);
		}
	}

	/// <summary>
	/// Switches the disabled buttons off again. SDL knows nothing of them and gives the window all of them back whenever it
	/// changes its style: when it becomes resizable or not, gets or loses its title bar, or leaves full screen.
	/// </summary>
	internal void ApplyCaptionButtons()
	{
		if (!_isMinimizable)
		{
			NativeCodeBrix.codebrix_window_set_minimizable(_handle, false);
		}

		if (!_isMaximizable)
		{
			NativeCodeBrix.codebrix_window_set_maximizable(_handle, false);
		}
	}

	/// <summary>Cuts the hosted native views to the part of the window the page leaves to them.</summary>
	/// <param name="path">The part, in raw pixels.</param>
	internal void ApplyClip(GfxPath path)
	{
		var clip = path.IsEmpty ? null : path.ToSvgPathData();

		// A native view that was not arranged yet has no place to cut from; the next frame tries again.
		if (clip != _lastClip && NativeCodeBrix.codebrix_window_clip_svg(_handle, clip))
		{
			_lastClip = clip;
		}
	}

	/// <summary>
	/// Leaves full screen, for the Escape key. AppKit does that for an ordinary window, but SDL's windows ignore the key.
	/// </summary>
	internal void LeaveFullScreen()
	{
		if (_window.IsClosed || (SDL_GetWindowFlags(_window.Handle) & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) == 0)
		{
			return;
		}

		if (_appWindow?.Presenter is FullScreenPresenter)
		{
			_appWindow.SetPresenter(AppWindowPresenterKind.Default);
		}
		else if (!SDL_SetWindowFullscreen(_window.Handle, false))
		{
			// The user went full screen with the title bar's green button, which leaves the presenter alone.
			this.LogError()?.Error($"SDL_SetWindowFullscreen failed: {SDL_GetError()}");
		}
	}

	private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
	{
		if (_window.IsClosed)
		{
			return;
		}

		ApplyCaptionButtons();

		// A media player that fills the window has to know that the window no longer fills the screen.
		var isFullScreen = sender.Presenter is FullScreenPresenter;
		if (_wasFullScreen && !isFullScreen)
		{
			MacOSMediaPlayerPresenterExtension.OnEscapingFullScreen();
		}

		_wasFullScreen = isFullScreen;
	}

	// A click on the page takes the keyboard back from a native view. A click on a native view never comes here.
	private void OnPointerPressed(object sender, PointerEventArgs args) => NativeCodeBrix.codebrix_native_resign_focus(_handle);
}
