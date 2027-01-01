using CodeBrix.Platform.Extensions.Disposables;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Sdl3;
using Microsoft.UI.Windowing;
using Microsoft.UI.Windowing.Native;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Sdl;

internal sealed unsafe partial class SdlWindow : INativeOverlappedPresenter
{
	// Set while the application wants full screen. SDL's flag follows later, when the window manager agrees.
	private bool _isFullScreenRequested;

	// Restore() must leave the minimised and the maximised state. A window that was minimised while maximised first comes
	// back maximised, and is restored once more then.
	private bool _restoreAgain;

	// Minimize() was asked for and SDL's flag does not say so yet: the window system answers later.
	private bool _isMinimizeRequested;

	/// <inheritdoc />
	public OverlappedPresenterState State => IsClosed ? OverlappedPresenterState.Restored : ToPresenterState(SDL_GetWindowFlags(_handle));

	private bool IsFullScreenWanted => Window?.AppWindow.Presenter is FullScreenPresenter;

	/// <summary>The presenter state for SDL's window flags: minimised wins over maximised.</summary>
	/// <param name="flags">The flags.</param>
	/// <returns>The state.</returns>
	internal static OverlappedPresenterState ToPresenterState(SDL_WindowFlags flags)
		=> (flags & SDL_WindowFlags.SDL_WINDOW_MINIMIZED) != 0
			? OverlappedPresenterState.Minimized
			: (flags & SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) != 0
				? OverlappedPresenterState.Maximized
				: OverlappedPresenterState.Restored;

	/// <inheritdoc />
	public void SetIsResizable(bool isResizable)
	{
		if (!IsClosed && !Host.Platform.TrySetResizable(this, isResizable))
		{
			Check(SDL_SetWindowResizable(_handle, isResizable), nameof(SDL_SetWindowResizable));
		}
	}

	/// <inheritdoc />
	public void SetIsModal(bool isModal)
	{
		if (isModal)
		{
			this.LogDebug()?.Debug("Modal windows are not implemented; IsModal has no effect.");
		}
	}

	/// <inheritdoc />
	public void SetIsMinimizable(bool isMinimizable)
	{
		if (!IsClosed)
		{
			Host.Platform.SetCaptionButton(this, SdlCaptionButton.Minimize, isMinimizable);
		}
	}

	/// <inheritdoc />
	public void SetIsMaximizable(bool isMaximizable)
	{
		if (!IsClosed)
		{
			Host.Platform.SetCaptionButton(this, SdlCaptionButton.Maximize, isMaximizable);
		}
	}

	/// <inheritdoc />
	public void SetIsAlwaysOnTop(bool isAlwaysOnTop)
	{
		// Asked only for a change: switching off what is off would be a needless error on a system that cannot do it.
		if (!IsClosed
			&& isAlwaysOnTop != ((SDL_GetWindowFlags(_handle) & SDL_WindowFlags.SDL_WINDOW_ALWAYS_ON_TOP) != 0)
			&& !SDL_SetWindowAlwaysOnTop(_handle, isAlwaysOnTop))
		{
			Host.Platform.ReportUnsupported("OverlappedPresenter.IsAlwaysOnTop", $"the windowing system refused: {SDL_GetError()}.");
		}
	}

	/// <inheritdoc />
	public void SetBorderAndTitleBar(bool hasBorder, bool hasTitleBar)
	{
		if (!IsClosed)
		{
			Host.Platform.SetBorderAndTitleBar(this, hasBorder, hasTitleBar);
		}
	}

	/// <inheritdoc />
	public void SetSizeConstraints(int? minWidth, int? minHeight, int? maxWidth, int? maxHeight)
	{
		if (!IsClosed)
		{
			_sizeConstraints = (minWidth, minHeight, maxWidth, maxHeight);
			ApplySizeConstraints();
		}
	}

	// Asked before the window is shown, SDL remembers the state and applies it when it shows the window.

	/// <inheritdoc />
	public void Maximize()
	{
		_restoreAgain = false;
		Check(IsClosed || SDL_MaximizeWindow(_handle), nameof(SDL_MaximizeWindow));
	}

	/// <inheritdoc />
	public void Minimize(bool activateWindow)
	{
		if (IsClosed)
		{
			return;
		}

		_restoreAgain = false;
		if ((SDL_GetWindowFlags(_handle) & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) != 0)
		{
			// Window managers differ in what they do with a minimised full-screen window.
			ApplyFullScreen(false);
		}

		Check(SDL_MinimizeWindow(_handle), nameof(SDL_MinimizeWindow));
		_isMinimizeRequested = true;
	}

	/// <inheritdoc />
	public void Restore(bool activateWindow)
	{
		if (IsClosed)
		{
			return;
		}

		if (_isMinimizeRequested)
		{
			// Without the answer the window would look as if there were nothing to restore.
			_isMinimizeRequested = false;
			_ = SDL_SyncWindow(_handle);
		}

		var flags = SDL_GetWindowFlags(_handle);
		if ((flags & SDL_WindowFlags.SDL_WINDOW_HIDDEN) != 0)
		{
			// Forgets a state asked for before the window is shown.
			Check(SDL_RestoreWindow(_handle), nameof(SDL_RestoreWindow));
			return;
		}

		var isMinimized = (flags & SDL_WindowFlags.SDL_WINDOW_MINIMIZED) != 0;
		if (isMinimized || (flags & SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) != 0)
		{
			_restoreAgain = isMinimized;
			Check(isMinimized ? Host.Platform.RestoreMinimized(this) : SDL_RestoreWindow(_handle), nameof(SDL_RestoreWindow));
		}

		if (activateWindow || (isMinimized && !Host.Platform.CanRestoreWithoutActivation))
		{
			Activate();
		}
	}

	/// <inheritdoc />
	protected override IDisposable ApplyOverlappedPresenter(OverlappedPresenter presenter)
	{
		presenter.SetNative(this);
		return Disposable.Create(() => presenter.SetNative(null));
	}

	/// <inheritdoc />
	protected override IDisposable ApplyFullScreenPresenter()
	{
		// Before the window is shown this waits: ShowCore applies it.
		if (WasShown)
		{
			ApplyFullScreen(true);
		}

		return Disposable.Create(() =>
		{
			if (WasShown)
			{
				ApplyFullScreen(false);
			}
		});
	}

	private void ApplyFullScreen(bool isFullScreen)
	{
		_isFullScreenRequested = isFullScreen;
		Check(IsClosed || SDL_SetWindowFullscreen(_handle, isFullScreen), nameof(SDL_SetWindowFullscreen));
	}

	private void OnStateChanged(SDL_EventType type)
	{
		if (type == SDL_EventType.SDL_EVENT_WINDOW_MINIMIZED)
		{
			_isMinimizeRequested = false;
		}

		if (_restoreAgain && type is SDL_EventType.SDL_EVENT_WINDOW_RESTORED or SDL_EventType.SDL_EVENT_WINDOW_MAXIMIZED && !IsClosed)
		{
			var flags = SDL_GetWindowFlags(_handle);
			if ((flags & SDL_WindowFlags.SDL_WINDOW_MINIMIZED) == 0)
			{
				_restoreAgain = false;
				if ((flags & SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) != 0)
				{
					Check(SDL_RestoreWindow(_handle), nameof(SDL_RestoreWindow));
				}
			}
		}

		this.LogDebug()?.Debug($"Window {(uint)WindowId}: {type}, presenter state {State}.");

		if (type == SDL_EventType.SDL_EVENT_WINDOW_LEAVE_FULLSCREEN && _isFullScreenRequested && IsFullScreenWanted)
		{
			// The user left full screen with the system's own means, so the application's presenter no longer holds.
			_isFullScreenRequested = false;
			Window!.AppWindow.SetPresenter(AppWindowPresenterKind.Default);
			return;
		}

		Window?.AppWindow.OnAppWindowChanged(AppWindowChangedEventArgs.PresenterChangedEventArgs);
	}

	private void Check(bool succeeded, string function)
	{
		if (!succeeded)
		{
			this.LogError()?.Error($"{function} failed: {SDL_GetError()}");
		}
	}
}
