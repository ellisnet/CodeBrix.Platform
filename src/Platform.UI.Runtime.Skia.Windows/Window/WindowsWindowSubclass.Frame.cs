using System.Runtime.InteropServices;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using Microsoft.UI.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Controls;
using Windows.Win32.UI.WindowsAndMessaging;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <remarks>
/// A window has no system frame when the application extends its content into the title bar or asks for no title bar. SDL
/// is told so (its "borderless" flag): it computes window sizes from the frame, and with the flag it leaves the frame
/// out and gives the whole window to the client area. The rest of the job is here: the desktop's shadow and round
/// corners, the window styles, the size limits, and the answers to "what is under the mouse".
/// </remarks>
internal sealed unsafe partial class WindowsWindowSubclass
{
	private WindowsFrameStyle _style = WindowsFrameStyle.Default;
	private bool _presenterHasBorder = true;
	private bool _presenterHasTitleBar = true;
	private bool _isFrameless;
	private bool _wasFullScreen;

	private bool IsFullScreen => (SDL_GetWindowFlags(Window.Handle) & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) != 0;

	/// <summary>Whether the user can change the window's size.</summary>
	/// <param name="isResizable">The wish.</param>
	internal void SetIsResizable(bool isResizable) => SetStyle(_style with { IsResizable = isResizable });

	/// <summary>Switches a caption button on or off.</summary>
	/// <param name="button">The button.</param>
	/// <param name="enabled">The wish.</param>
	internal void SetCaptionButton(SdlCaptionButton button, bool enabled)
		=> SetStyle(button == SdlCaptionButton.Minimize ? _style with { IsMinimizable = enabled } : _style with { IsMaximizable = enabled });

	/// <summary>Shows or hides the border and the title bar.</summary>
	/// <param name="hasBorder">Whether there is a border.</param>
	/// <param name="hasTitleBar">Whether there is a title bar.</param>
	internal void SetBorderAndTitleBar(bool hasBorder, bool hasTitleBar)
	{
		_presenterHasBorder = hasBorder;
		_presenterHasTitleBar = hasTitleBar;
		UpdateFrame();
	}

	/// <summary>Brings the window's frame in line with the presenter and with the title bar's settings.</summary>
	internal void UpdateFrame()
	{
		var titleBar = AppWindow.TitleBar;
		if (titleBar.ExtendsContentIntoTitleBar && !IsCompositionEnabled())
		{
			// Comes back here through the property's change event.
			titleBar.ExtendsContentIntoTitleBar = false;
			return;
		}

		var hasTitleBar = _presenterHasTitleBar && !titleBar.ExtendsContentIntoTitleBar;
		var isFrameless = !_presenterHasBorder || !hasTitleBar;
		_style = _style with { HasTitleBar = hasTitleBar };

		if (isFrameless != _isFrameless)
		{
			_isFrameless = isFrameless;

			// SDL keeps the client area's size when the frame changes. Here the window keeps its size.
			var hasRectangle = PInvoke.GetWindowRect(Hwnd, out var rectangle);
			if (!SDL_SetWindowBordered(Window.Handle, !isFrameless))
			{
				this.LogError()?.Error($"SDL_SetWindowBordered failed: {SDL_GetError()}");
			}

			if (hasRectangle)
			{
				SetPosition(rectangle, SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
			}

			// What a size limit leaves for the client area depends on the frame.
			if (AppWindow.Presenter is OverlappedPresenter presenter)
			{
				Window.SetSizeConstraints(presenter.PreferredMinimumWidth, presenter.PreferredMinimumHeight, presenter.PreferredMaximumWidth, presenter.PreferredMaximumHeight);
			}
		}

		ApplyStyle();
		UpdateDesktopFrame();
	}

	private void ReadPresenter()
	{
		if (AppWindow.Presenter is OverlappedPresenter presenter)
		{
			_presenterHasBorder = presenter.HasBorder;
			_presenterHasTitleBar = presenter.HasTitleBar;
			_style = new WindowsFrameStyle(presenter.IsResizable, presenter.IsMinimizable, presenter.IsMaximizable, HasTitleBar: true);
		}
	}

	private bool TryHandleFrame(uint msg, WPARAM wParam, LPARAM lParam, out LRESULT result)
	{
		if (_isFrameless && PInvoke.DwmDefWindowProc(Hwnd, msg, wParam, lParam, out result))
		{
			// The desktop itself draws something there.
			return true;
		}

		result = default;
		switch (msg)
		{
			case PInvoke.WM_STYLECHANGING when (int)(nint)wParam.Value == (int)WINDOW_LONG_PTR_INDEX.GWL_STYLE:
				var styles = (STYLESTRUCT*)lParam.Value;
				styles->styleNew = _style.Apply(styles->styleNew);
				return false;

			case PInvoke.WM_GETMINMAXINFO when AppWindow.Presenter is OverlappedPresenter presenter:
				// The limits are effective pixels of the framed window. SDL's own answer works out the frame from the
				// window's style, and lets a window of fixed size not be maximised.
				var scale = Window.Units.Scale;
				var info = (MINMAXINFO*)lParam.Value;
				info->ptMinTrackSize = new System.Drawing.Point(
					WindowSizeConversion.LogicalToNative(presenter.PreferredMinimumWidth ?? 0, scale),
					WindowSizeConversion.LogicalToNative(presenter.PreferredMinimumHeight ?? 0, scale));
				info->ptMaxTrackSize = new System.Drawing.Point(
					WindowSizeConversion.LogicalToNative(presenter.PreferredMaximumWidth ?? int.MaxValue, scale),
					WindowSizeConversion.LogicalToNative(presenter.PreferredMaximumHeight ?? int.MaxValue, scale));
				return true;

			case PInvoke.WM_NCHITTEST:
				var kind = HitTest(PointOf(lParam));
				result = new LRESULT((nint)kind);
				return kind != WindowsHitTestKind.Nowhere;
		}

		return false;
	}

	/// <summary>The part of the window at a point, when the application has a say in it.</summary>
	private WindowsHitTestKind HitTest(System.Drawing.Point point)
	{
		if (IsFullScreen || (_style.HasTitleBar && _regions.Count == 0) || !PInvoke.GetWindowRect(Hwnd, out var window))
		{
			return WindowsHitTestKind.Nowhere;
		}

		System.Drawing.Point client = default;
		_ = PInvoke.ClientToScreen(Hwnd, ref client);

		RECT border = default;
		_ = PInvoke.AdjustWindowRectExForDpi(ref border, WINDOW_STYLE.WS_OVERLAPPEDWINDOW & ~WINDOW_STYLE.WS_CAPTION, false, 0, PInvoke.GetDpiForWindow(Hwnd));

		return WindowsHitTest.HitTest(
			point.X,
			point.Y,
			new WindowsHitTestGeometry(new(window.left, window.top, window.Width, window.Height), client.X, client.Y, -border.top, _style.HasTitleBar, _style.IsResizable),
			_regions);
	}

	private void SetStyle(WindowsFrameStyle style)
	{
		if (style != _style)
		{
			_style = style;
			ApplyStyle();
		}
	}

	private void ApplyStyle()
	{
		var current = (uint)PInvoke.GetWindowLong(Hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
		var wanted = _style.Apply(current);
		if (wanted == current)
		{
			return;
		}

		if (PInvoke.SetWindowLong(Hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE, (int)wanted) == 0 && Marshal.GetLastWin32Error() is var error and not 0)
		{
			this.LogError()?.Error($"{nameof(PInvoke.SetWindowLong)} failed: {WindowsHelper.GetErrorMessage((uint)error)}");
		}

		// Windows looks at the new style only when it is told that the frame changed.
		SetPosition(default, SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE);
	}

	private void SetPosition(RECT rectangle, SET_WINDOW_POS_FLAGS flags)
	{
		if (!PInvoke.SetWindowPos(
			Hwnd,
			HWND.Null,
			rectangle.left,
			rectangle.top,
			rectangle.Width,
			rectangle.Height,
			flags | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE))
		{
			this.LogError()?.Error($"{nameof(PInvoke.SetWindowPos)} failed: {WindowsHelper.GetErrorMessage()}");
		}
	}

	private void OnPlacementChanged()
	{
		if (IsFullScreen != _wasFullScreen)
		{
			_wasFullScreen = !_wasFullScreen;

			// SDL resets the corners on both ways.
			UpdateDesktopFrame();
		}
	}

	/// <summary>
	/// Has the desktop draw its shadow and round corners around a window without a title bar. It does so only for a
	/// window that has some frame left inside its client area.
	/// </summary>
	private void UpdateDesktopFrame()
	{
		var isExtended = !_style.HasTitleBar && !IsFullScreen;
		var margins = isExtended
			? new MARGINS { cxLeftWidth = 1, cxRightWidth = 1, cyBottomHeight = 1, cyTopHeight = GetTopMargin() }
			: default;

		var result = PInvoke.DwmExtendFrameIntoClientArea(Hwnd, in margins);
		if (result.Failed)
		{
			this.LogError()?.Error($"{nameof(PInvoke.DwmExtendFrameIntoClientArea)} failed: {WindowsHelper.GetErrorMessage(result)}");
		}

		if (!IsFullScreen)
		{
			// Fails before Windows 11, which has square corners anyway.
			var corners = (int)(isExtended ? DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND : DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_DEFAULT);
			_ = PInvoke.DwmSetWindowAttribute(Hwnd, DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE, &corners, sizeof(int));
		}
	}

	private int GetTopMargin()
	{
		var titleBar = AppWindow.TitleBar;

		// AppWindowTitleBar.Height asks the native window, which the AppWindow does not know yet while this one is created.
		var height = titleBar.PreferredHeightOption switch
		{
			TitleBarHeightOption.Collapsed => 0,
			TitleBarHeightOption.Tall => 48,
			_ => 32,
		};

		return titleBar.ExtendsContentIntoTitleBar && height > 0
			? (int)(height * PInvoke.GetDpiForWindow(Hwnd) / PInvoke.USER_DEFAULT_SCREEN_DPI)
			: 1;
	}

	private static bool IsCompositionEnabled() => PInvoke.DwmIsCompositionEnabled(out var isEnabled).Succeeded && isEnabled;

	// The coordinates are signed: a monitor left of or above the primary one has negative ones.
	private static System.Drawing.Point PointOf(LPARAM lParam) => new((short)(lParam.Value & 0xFFFF), (short)((lParam.Value >> 16) & 0xFFFF));
}
