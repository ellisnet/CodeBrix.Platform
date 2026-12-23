using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.UI.Input.Internal;
using CodeBrix.Sdl3;
using Microsoft.UI.Input;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <remarks>
/// Windows must believe that the application's caption buttons are its own (its flyout with the window layouts depends on
/// it), so the mouse over them is "non-client" and SDL does not report it. It is reported here, as SDL's own mouse
/// events, or the buttons would show neither hover nor press. Touch and pen come the same way: Windows turns them into
/// mouse messages there.
/// </remarks>
internal sealed unsafe partial class WindowsWindowSubclass : INativeInputNonClientPointerSource
{
	private const byte LeftButton = 1;

	private readonly Dictionary<NonClientRegionKind, RectInt32[]> _regions = new();
	private bool _isOverButton;
	private bool _isButtonPressed;

	/// <inheritdoc />
	public void ClearAllRegionRects() => _regions.Clear();

	/// <inheritdoc />
	public void ClearRegionRects(NonClientRegionKind region) => _regions.Remove(region);

	/// <inheritdoc />
	public RectInt32[] GetRegionRects(NonClientRegionKind region) => _regions.TryGetValue(region, out var rectangles) ? rectangles : [];

	/// <inheritdoc />
	public void SetRegionRects(NonClientRegionKind region, RectInt32[] rects)
	{
		if (rects.Length == 0)
		{
			_ = _regions.Remove(region);
		}
		else
		{
			_regions[region] = rects;
		}
	}

	private bool TryHandleNonClientPointer(uint msg, WPARAM wParam, LPARAM lParam)
	{
		switch (msg)
		{
			case PInvoke.WM_NCMOUSEMOVE:
				if (IsOwnButton(wParam))
				{
					_isOverButton = true;
					TrackLeave();
					PushMotion(ToClient(PointOf(lParam)));
					return true;
				}

				if (_isOverButton)
				{
					// From a button onto the title bar: the framework must see that the button is no longer under the mouse.
					_isOverButton = false;
					PushMotion(ToClient(PointOf(lParam)));
				}

				return false;

			// Taking the mouse for a press ends the tracking too; that is no leave.
			case PInvoke.WM_NCMOUSELEAVE when !_isButtonPressed:
				if (_isOverButton)
				{
					_isOverButton = false;
					if (SDL_GetMouseFocus() != Window.Handle)
					{
						PushLeave();
					}
				}

				return false;

			// Windows would draw the buttons of old times over the application's when it got the press.
			case PInvoke.WM_NCLBUTTONDOWN or PInvoke.WM_NCLBUTTONDBLCLK when IsOwnButton(wParam):
				_isButtonPressed = true;

				// Until the release every mouse message is a client one, wherever the mouse is.
				_ = PInvoke.SetCapture(Hwnd);
				PushButton(ToClient(PointOf(lParam)), isDown: true);
				return true;

			case PInvoke.WM_NCLBUTTONUP when IsOwnButton(wParam):
				Release(ToClient(PointOf(lParam)));
				return true;

			case PInvoke.WM_MOUSEMOVE when _isButtonPressed:
				PushMotion(PointOf(lParam));
				return true;

			case PInvoke.WM_LBUTTONUP when _isButtonPressed:
				Release(PointOf(lParam));
				return true;

			case PInvoke.WM_CAPTURECHANGED when _isButtonPressed && (nint)lParam.Value != (nint)Hwnd:
				// Something else took the mouse. The press must not stay down in the framework.
				_isButtonPressed = false;
				PushButton(new(-1, -1), isDown: false);
				PushLeave();
				return false;
		}

		return false;
	}

	private bool IsOwnButton(WPARAM wParam) => !_style.HasTitleBar && WindowsHitTest.IsButton((WindowsHitTestKind)(int)wParam.Value);

	private void Release(System.Drawing.Point position)
	{
		if (!_isButtonPressed)
		{
			return;
		}

		_isButtonPressed = false;
		_ = PInvoke.ReleaseCapture();
		PushButton(position, isDown: false);
	}

	private void TrackLeave()
	{
		var track = new TRACKMOUSEEVENT
		{
			cbSize = (uint)sizeof(TRACKMOUSEEVENT),
			dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE | TRACKMOUSEEVENT_FLAGS.TME_NONCLIENT,
			hwndTrack = Hwnd,
		};

		if (!PInvoke.TrackMouseEvent(ref track))
		{
			this.LogDebug()?.Debug($"{nameof(PInvoke.TrackMouseEvent)} failed: {WindowsHelper.GetErrorMessage()}");
		}
	}

	private System.Drawing.Point ToClient(System.Drawing.Point point)
	{
		_ = PInvoke.ScreenToClient(Hwnd, ref point);
		return point;
	}

	private void PushMotion(System.Drawing.Point position)
	{
		SDL_Event e = default;
		e.type = (uint)SDL_EventType.SDL_EVENT_MOUSE_MOTION;
		e.motion.timestamp = SDL_GetTicksNS();
		e.motion.windowID = Window.WindowId;
		e.motion.state = _isButtonPressed ? SDL_MouseButtonFlags.SDL_BUTTON_LMASK : 0;
		e.motion.x = position.X;
		e.motion.y = position.Y;
		Push(e);
	}

	private void PushButton(System.Drawing.Point position, bool isDown)
	{
		SDL_Event e = default;
		e.type = (uint)(isDown ? SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN : SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP);
		e.button.timestamp = SDL_GetTicksNS();
		e.button.windowID = Window.WindowId;
		e.button.button = LeftButton;
		e.button.down = isDown;
		e.button.clicks = 1;
		e.button.x = position.X;
		e.button.y = position.Y;
		Push(e);
	}

	private void PushLeave()
	{
		SDL_Event e = default;
		e.type = (uint)SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE;
		e.window.timestamp = SDL_GetTicksNS();
		e.window.windowID = Window.WindowId;
		Push(e);
	}

	private void Push(SDL_Event e)
	{
		if (!SDL_PushEvent(&e))
		{
			this.LogError()?.Error($"SDL_PushEvent failed: {SDL_GetError()}");
		}
	}
}
