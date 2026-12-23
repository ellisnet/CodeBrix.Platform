using CodeBrix.Sdl3;
using Windows.Foundation;
using Windows.UI.Input;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The fingers on one window: turns SDL's finger events into the framework's pointer events. Needs no window.
/// </summary>
/// <remarks>
/// A finger's whole sequence is Entered, Pressed, Moved..., Released, Exited. The Exited at the end is not decoration:
/// for touch the framework's input manager releases pointer captures on Exited, not on Released. Without it every capture
/// leaks and touch stops working after one tap.
/// </remarks>
/// <param name="ids">Where the pointer ids come from.</param>
internal sealed class SdlTouchContacts(SdlPointerIds ids)
{
	private readonly Dictionary<(SDL_TouchID Device, SDL_FingerID Finger), Contact> _contacts = new();

	/// <summary>Whether no finger is down.</summary>
	internal bool IsEmpty => _contacts.Count == 0;

	/// <summary>Handles a finger event.</summary>
	/// <param name="e">The event. Its device must be a touch screen.</param>
	/// <param name="windowSize">The window's client size in effective pixels: SDL's positions are fractions of it.</param>
	/// <returns>The events to raise, in order.</returns>
	internal IReadOnlyList<SdlPointerStep> Process(in SDL_TouchFingerEvent e, Size windowSize)
	{
		var key = (e.touchID, e.fingerID);
		var position = new Point(e.x * windowSize.Width, e.y * windowSize.Height);
		_contacts.TryGetValue(key, out var contact);

		switch (e.type)
		{
			case SDL_EventType.SDL_EVENT_FINGER_DOWN:
				var steps = new List<SdlPointerStep>();
				if (contact is not null)
				{
					// The end of the last touch of this finger got lost.
					steps.Add(End(key, contact, SdlPointerAction.Cancelled));
				}

				contact = _contacts[key] = new Contact(ids.Take(), IsPrimary: _contacts.Count == 0, position);
				steps.Add(CreateStep(SdlPointerAction.Entered, contact, isInContact: true, PointerUpdateKind.LeftButtonPressed));
				steps.Add(CreateStep(SdlPointerAction.Pressed, contact, isInContact: true, PointerUpdateKind.LeftButtonPressed));
				return steps;

			case SDL_EventType.SDL_EVENT_FINGER_MOTION when contact is not null:
				contact = _contacts[key] = contact with { Position = position };
				return [CreateStep(SdlPointerAction.Moved, contact, isInContact: true, PointerUpdateKind.Other)];

			case SDL_EventType.SDL_EVENT_FINGER_UP when contact is not null:
				// At the finger's last position: systems do not agree on whether a release has one.
				var released = End(key, contact, SdlPointerAction.Released);
				return [released, released with { Action = SdlPointerAction.Exited }];

			case SDL_EventType.SDL_EVENT_FINGER_CANCELED when contact is not null:
				// The system took the touch for a gesture of its own. The input manager's cancel path releases captures
				// itself, so no Exited.
				return [End(key, contact, SdlPointerAction.Cancelled)];

			default:
				return [];
		}
	}

	/// <summary>Ends the contacts of touch screens that are gone. SDL drops their fingers without an event.</summary>
	/// <param name="isPresent">Whether a device is still there.</param>
	/// <returns>The events to raise.</returns>
	internal IReadOnlyList<SdlPointerStep> EndOfMissingDevices(Func<SDL_TouchID, bool> isPresent)
		=> [.. _contacts.Where(contact => !isPresent(contact.Key.Device)).ToArray().Select(contact => End(contact.Key, contact.Value, SdlPointerAction.Cancelled))];

	/// <summary>Forgets every contact, because the window is gone.</summary>
	internal void Clear()
	{
		foreach (var contact in _contacts.Values)
		{
			ids.Return(contact.PointerId);
		}

		_contacts.Clear();
	}

	private SdlPointerStep End((SDL_TouchID Device, SDL_FingerID Finger) key, Contact contact, SdlPointerAction action)
	{
		_contacts.Remove(key);
		ids.Return(contact.PointerId);
		return CreateStep(action, contact, isInContact: false, PointerUpdateKind.LeftButtonReleased);
	}

	private static SdlPointerStep CreateStep(SdlPointerAction action, Contact contact, bool isInContact, PointerUpdateKind updateKind)
		=> new(action, contact.PointerId, contact.Position, isInContact, new PointerPointProperties
		{
			IsLeftButtonPressed = isInContact,
			IsInRange = isInContact,
			IsPrimary = contact.IsPrimary,
			PointerUpdateKind = updateKind,
		});

	private sealed record Contact(uint PointerId, bool IsPrimary, Point Position);
}
