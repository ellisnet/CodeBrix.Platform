using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Sdl3;
using Windows.Devices.Input;
using Windows.Foundation;
using Windows.UI.Core;
using Windows.UI.Input;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

internal sealed partial class SdlPointer
{
	/// <summary>The pointer id of the mouse. Other kinds of pointers never use it.</summary>
	internal const uint MousePointerId = 1;

	private Point _mousePosition;
	private SDL_MouseButtonFlags _mouseButtons;
	private PointerPointProperties? _previousMouseProperties;
	private SdlWheelAccumulator _wheelX;
	private SdlWheelAccumulator _wheelY;

	private MouseDevice? _relativeMouse;
	private SdlWheelAccumulator _relativeX;
	private SdlWheelAccumulator _relativeY;

	/// <summary>The time a mouse button last went down in this window, on SDL's clock.</summary>
	internal ulong LastButtonDownNs { get; private set; }

	/// <inheritdoc />
	public unsafe void StartRelativeMouse(MouseDevice device)
	{
		_relativeMouse = device;
		_relativeX.Reset();
		_relativeY.Reset();
		if (!_window.IsClosed && !SDL_SetWindowRelativeMouseMode(_window.Handle, true))
		{
			this.LogError()?.Error($"Relative mouse movement is not available: {SDL_GetError()}");
		}
	}

	/// <inheritdoc />
	public unsafe void StopRelativeMouse()
	{
		_relativeMouse = null;
		if (!_window.IsClosed)
		{
			_ = SDL_SetWindowRelativeMouseMode(_window.Handle, false);
		}

		ApplyCursor();
	}

	/// <summary>Handles a mouse event of this window.</summary>
	/// <param name="e">The event.</param>
	internal void ProcessMouse(in SDL_Event e)
	{
		switch (e.Type)
		{
			case SDL_EventType.SDL_EVENT_MOUSE_MOTION when IsMouse(e.motion.which):
				_mousePosition = _window.Units.WindowToEffective(e.motion.x, e.motion.y);
				_mouseButtons = e.motion.state;
				PointerMoved?.Invoke(this, CreateMouseArgs(e.motion.timestamp));

				if (_relativeMouse is { } device)
				{
					var x = _relativeX.Add(e.motion.xrel);
					var y = _relativeY.Add(e.motion.yrel);
					if (x != 0 || y != 0)
					{
						device.RaiseMouseMoved(x, y);
					}
				}

				break;
			case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN when IsMouse(e.button.which):
				LastButtonDownNs = e.button.timestamp;
				_mousePosition = _window.Units.WindowToEffective(e.button.x, e.button.y);
				_mouseButtons |= SDL_BUTTON(e.button.Button);
				PointerPressed?.Invoke(this, CreateMouseArgs(e.button.timestamp));
				break;
			case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP when IsMouse(e.button.which):
				_mousePosition = _window.Units.WindowToEffective(e.button.x, e.button.y);
				_mouseButtons &= ~SDL_BUTTON(e.button.Button);
				PointerReleased?.Invoke(this, CreateMouseArgs(e.button.timestamp));
				break;
			case SDL_EventType.SDL_EVENT_MOUSE_WHEEL when IsMouse(e.wheel.which):
				ProcessWheel(e.wheel);
				break;
		}
	}

	/// <summary>Handles the mouse coming into the window.</summary>
	/// <param name="timestampNs">When.</param>
	internal unsafe void ProcessMouseEnter(ulong timestampNs)
	{
		// The shape of the cursor is undefined at this point: it may still be the resize arrow of the window's edge.
		ApplyCursor();

		if (SDL_GetMouseFocus() == _window.Handle)
		{
			float x, y;
			_mouseButtons = SDL_GetMouseState(&x, &y);
			_mousePosition = _window.Units.WindowToEffective(x, y);
		}

		PointerEntered?.Invoke(this, CreateMouseArgs(timestampNs));
	}

	/// <summary>Handles the mouse leaving the window.</summary>
	/// <param name="timestampNs">When.</param>
	internal void ProcessMouseLeave(ulong timestampNs)
	{
		_wheelX.Reset();
		_wheelY.Reset();
		PointerExited?.Invoke(this, CreateMouseArgs(timestampNs));
	}

	// Touch and pen have events of their own. SDL also sends them as a mouse unless told not to, which the host does.
	private static bool IsMouse(SDL_MouseID which) => which is not (SDL_TOUCH_MOUSEID or SDL_PEN_MOUSEID);

	private void ProcessWheel(in SDL_MouseWheelEvent e)
	{
		_mousePosition = _window.Units.WindowToEffective(e.mouse_x, e.mouse_y);

		// The framework's event has one axis, so a diagonal movement is two events.
		var platform = _window.Host.Platform;
		RaiseWheel(e.timestamp, _wheelY.Add(e.y * platform.WheelUnitsPerNotch), isHorizontal: false);
		RaiseWheel(e.timestamp, _wheelX.Add(e.x * platform.WheelUnitsPerNotch * platform.HorizontalWheelSign), isHorizontal: true);
	}

	private void RaiseWheel(ulong timestampNs, int delta, bool isHorizontal)
	{
		if (delta == 0)
		{
			return;
		}

		var args = CreateMouseArgs(timestampNs);
		args.CurrentPoint.Properties.MouseWheelDelta = delta;
		args.CurrentPoint.Properties.IsHorizontalMouseWheel = isHorizontal;
		PointerWheelChanged?.Invoke(this, args);
	}

	private PointerEventArgs CreateMouseArgs(ulong timestampNs)
	{
		var properties = CreateMouseProperties(_mouseButtons, _previousMouseProperties);
		_previousMouseProperties = properties;

		return new PointerEventArgs(
			new PointerPoint(
				frameId: (uint)(timestampNs / 1_000_000),
				timestamp: timestampNs / 1_000,
				PointerDevice.For(PointerDeviceType.Mouse),
				MousePointerId,
				_mousePosition,
				_mousePosition,
				properties.HasPressedButton,
				properties),
			SdlKeyMap.ToModifiers(SDL_GetModState()));
	}

	/// <summary>The properties of a mouse pointer with the given buttons down.</summary>
	/// <param name="buttons">The buttons.</param>
	/// <param name="previous">The properties of the pointer's previous event, or null; the update kind is the difference.</param>
	/// <returns>The properties.</returns>
	internal static PointerPointProperties CreateMouseProperties(SDL_MouseButtonFlags buttons, PointerPointProperties? previous)
		=> new PointerPointProperties
		{
			IsLeftButtonPressed = (buttons & SDL_MouseButtonFlags.SDL_BUTTON_LMASK) != 0,
			IsMiddleButtonPressed = (buttons & SDL_MouseButtonFlags.SDL_BUTTON_MMASK) != 0,
			IsRightButtonPressed = (buttons & SDL_MouseButtonFlags.SDL_BUTTON_RMASK) != 0,
			IsXButton1Pressed = (buttons & SDL_MouseButtonFlags.SDL_BUTTON_X1MASK) != 0,
			IsXButton2Pressed = (buttons & SDL_MouseButtonFlags.SDL_BUTTON_X2MASK) != 0,
		}.SetUpdateKindFromPrevious(previous);
}
