using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Sdl3;
using Windows.Devices.Input;
using Windows.Foundation;
using Windows.UI.Core;
using Windows.UI.Input;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

// Fingers and pens. They never change the mouse's position, buttons or cursor.
internal sealed partial class SdlPointer
{
	private readonly SdlTouchContacts _touchContacts = new(SdlPointerIds.Shared);
	private readonly SdlPens _pens = new(SdlPointerIds.Shared);

	/// <summary>Sends the events of fingers and pens to the window they are over. Called once.</summary>
	/// <param name="host">The host.</param>
	internal static void AddTouchAndPenHandlers(SdlHost host)
	{
		SDL_EventType[] fingerEvents =
		[
			SDL_EventType.SDL_EVENT_FINGER_DOWN,
			SDL_EventType.SDL_EVENT_FINGER_UP,
			SDL_EventType.SDL_EVENT_FINGER_MOTION,
			SDL_EventType.SDL_EVENT_FINGER_CANCELED,
		];
		foreach (var type in fingerEvents)
		{
			host.AddEventHandler(type, e => host.FindWindow(e.Event.tfinger.windowID)?.Pointer?.ProcessTouch(e.Event.tfinger));
		}

		// The window id is at the same place in all of these.
		SDL_EventType[] penEvents =
		[
			SDL_EventType.SDL_EVENT_PEN_PROXIMITY_IN,
			SDL_EventType.SDL_EVENT_PEN_PROXIMITY_OUT,
			SDL_EventType.SDL_EVENT_PEN_DOWN,
			SDL_EventType.SDL_EVENT_PEN_UP,
			SDL_EventType.SDL_EVENT_PEN_BUTTON_DOWN,
			SDL_EventType.SDL_EVENT_PEN_BUTTON_UP,
			SDL_EventType.SDL_EVENT_PEN_MOTION,
			SDL_EventType.SDL_EVENT_PEN_AXIS,
		];
		foreach (var type in penEvents)
		{
			host.AddEventHandler(type, e => host.FindWindow(e.Event.pproximity.windowID)?.Pointer?.ProcessPen(e.Event));
		}
	}

	/// <summary>Handles a finger event of this window.</summary>
	/// <param name="e">The event.</param>
	internal void ProcessTouch(in SDL_TouchFingerEvent e)
	{
		if (e.type == SDL_EventType.SDL_EVENT_FINGER_DOWN)
		{
			if (SDL_GetTouchDeviceType(e.touchID) != SDL_TouchDeviceType.SDL_TOUCH_DEVICE_DIRECT)
			{
				// The fingers on a trackpad. It is a mouse, and arrives as one.
				return;
			}

			if (!_touchContacts.IsEmpty)
			{
				Raise(_touchContacts.EndOfMissingDevices(static device => SDL_GetTouchDeviceType(device) != SDL_TouchDeviceType.SDL_TOUCH_DEVICE_INVALID), PointerDeviceType.Touch, e.timestamp);
			}
		}

		RaiseTouch(e);
	}

	/// <summary>Raises the pointer events for a finger on a touch screen.</summary>
	/// <param name="e">The event.</param>
	internal void RaiseTouch(in SDL_TouchFingerEvent e)
		=> Raise(_touchContacts.Process(e, _window.Units.RawToEffective(_window.ClientSize)), PointerDeviceType.Touch, e.timestamp);

	/// <summary>Handles a pen event of this window.</summary>
	/// <param name="e">The event.</param>
	internal void ProcessPen(in SDL_Event e)
		=> Raise(_pens.Process(e, _window.Units.WindowToEffective), PointerDeviceType.Pen, e.common.timestamp);

	/// <summary>Forgets the fingers and pens of a window that closes.</summary>
	internal void ReleaseTouchAndPen()
	{
		_touchContacts.Clear();
		_pens.Clear();
	}

	private void Raise(IReadOnlyList<SdlPointerStep> steps, PointerDeviceType deviceType, ulong timestampNs)
	{
		var modifiers = steps.Count > 0 ? SdlKeyMap.ToModifiers(SDL_GetModState()) : default;
		foreach (var step in steps)
		{
			this.LogTrace()?.Trace($"{deviceType} {step.PointerId}: {step.Action} at {step.Position}.");

			var args = new PointerEventArgs(
				new PointerPoint(
					frameId: (uint)(timestampNs / 1_000_000),
					timestamp: timestampNs / 1_000,
					PointerDevice.For(deviceType),
					step.PointerId,
					step.Position,
					step.Position,
					step.IsInContact,
					step.Properties),
				modifiers);

			var handler = step.Action switch
			{
				SdlPointerAction.Entered => PointerEntered,
				SdlPointerAction.Pressed => PointerPressed,
				SdlPointerAction.Moved => PointerMoved,
				SdlPointerAction.Released => PointerReleased,
				SdlPointerAction.Exited => PointerExited,
				SdlPointerAction.Cancelled => PointerCancelled,
				_ => null,
			};
			handler?.Invoke(this, args);
		}
	}
}
