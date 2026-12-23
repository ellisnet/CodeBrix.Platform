using CodeBrix.Sdl3;
using Windows.Foundation;
using Windows.UI.Input;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The pens over one window: turns SDL's pen events into the framework's pointer events. Needs no window.
/// </summary>
/// <param name="ids">Where the pointer ids come from.</param>
internal sealed class SdlPens(SdlPointerIds ids)
{
	private readonly Dictionary<SDL_PenID, Pen> _pens = new();

	/// <summary>Handles a pen event.</summary>
	/// <param name="e">The event.</param>
	/// <param name="toEffective">Converts SDL's window coordinates to effective pixels.</param>
	/// <returns>The events to raise, in order.</returns>
	internal IReadOnlyList<SdlPointerStep> Process(in SDL_Event e, Func<double, double, Point> toEffective)
	{
		switch (e.Type)
		{
			// Coming into range has no position; the pen enters with its first event that has one.
			case SDL_EventType.SDL_EVENT_PEN_PROXIMITY_OUT:
				return Leave(e.pproximity.which);

			case SDL_EventType.SDL_EVENT_PEN_MOTION:
				return Update(e.pmotion.which, e.pmotion.pen_state, toEffective(e.pmotion.x, e.pmotion.y), SdlPointerAction.Moved);

			case SDL_EventType.SDL_EVENT_PEN_DOWN:
				return Update(e.ptouch.which, e.ptouch.pen_state, toEffective(e.ptouch.x, e.ptouch.y), SdlPointerAction.Pressed);

			case SDL_EventType.SDL_EVENT_PEN_UP:
				return Update(e.ptouch.which, e.ptouch.pen_state, toEffective(e.ptouch.x, e.ptouch.y), SdlPointerAction.Released);

			case SDL_EventType.SDL_EVENT_PEN_BUTTON_DOWN:
			case SDL_EventType.SDL_EVENT_PEN_BUTTON_UP:
				return Update(e.pbutton.which, e.pbutton.pen_state, toEffective(e.pbutton.x, e.pbutton.y), SdlPointerAction.Moved);

			case SDL_EventType.SDL_EVENT_PEN_AXIS:
				return ProcessAxis(e.paxis, toEffective);

			default:
				return [];
		}
	}

	/// <summary>Forgets every pen, because the window is gone.</summary>
	internal void Clear()
	{
		foreach (var pen in _pens.Values)
		{
			if (pen.PointerId is { } id)
			{
				ids.Return(id);
			}
		}

		_pens.Clear();
	}

	private IReadOnlyList<SdlPointerStep> ProcessAxis(in SDL_PenAxisEvent e, Func<double, double, Point> toEffective)
	{
		var pen = GetPen(e.which);
		switch (e.axis)
		{
			case SDL_PenAxis.SDL_PEN_AXIS_PRESSURE:
				pen.Pressure = e.value;

				// Pressing harder without moving is something a drawing application wants to hear about.
				return (e.pen_state & SDL_PenInputFlags.SDL_PEN_INPUT_DOWN) != 0
					? Update(e.which, e.pen_state, toEffective(e.x, e.y), SdlPointerAction.Moved)
					: [];

			// These come with the next event, which is never far. The framework has no place for the pen's rotation.
			case SDL_PenAxis.SDL_PEN_AXIS_XTILT:
				pen.XTilt = e.value;
				break;
			case SDL_PenAxis.SDL_PEN_AXIS_YTILT:
				pen.YTilt = e.value;
				break;
		}

		return [];
	}

	private IReadOnlyList<SdlPointerStep> Update(SDL_PenID id, SDL_PenInputFlags state, Point position, SdlPointerAction action)
	{
		var pen = GetPen(id);
		pen.Position = position;
		pen.State = state;
		var steps = new List<SdlPointerStep>();

		if (pen.PointerId is null)
		{
			pen.PointerId = ids.Take();
			steps.Add(CreateStep(pen, SdlPointerAction.Entered, isInContact: pen.IsInContact && action != SdlPointerAction.Pressed));
		}

		steps.Add(CreateStep(pen, action, pen.IsInContact));
		return steps;
	}

	private IReadOnlyList<SdlPointerStep> Leave(SDL_PenID id)
	{
		if (!_pens.Remove(id, out var pen) || pen.PointerId is not { } pointerId)
		{
			return [];
		}

		ids.Return(pointerId);

		// SDL lifts a pen before it takes it away; a pen that is still down was unplugged.
		var action = pen.IsInContact ? SdlPointerAction.Cancelled : SdlPointerAction.Exited;
		pen.State = 0;
		return [CreateStep(pen, action, isInContact: false)];
	}

	private Pen GetPen(SDL_PenID id)
	{
		if (!_pens.TryGetValue(id, out var pen))
		{
			_pens[id] = pen = new Pen();
		}

		return pen;
	}

	private static SdlPointerStep CreateStep(Pen pen, SdlPointerAction action, bool isInContact)
	{
		var properties = new PointerPointProperties
		{
			IsLeftButtonPressed = isInContact,
			IsBarrelButtonPressed = (pen.State & SDL_PenInputFlags.SDL_PEN_INPUT_BUTTON_1) != 0,
			IsEraser = (pen.State & SDL_PenInputFlags.SDL_PEN_INPUT_ERASER_TIP) != 0,
			IsInRange = action is not (SdlPointerAction.Exited or SdlPointerAction.Cancelled),
			IsPrimary = true,
			Pressure = pen.Pressure,
			XTilt = pen.XTilt,
			YTilt = pen.YTilt,
		}.SetUpdateKindFromPrevious(pen.Previous);
		pen.Previous = properties;

		return new(action, pen.PointerId!.Value, pen.Position, isInContact, properties);
	}

	private sealed class Pen
	{
		internal uint? PointerId { get; set; }

		internal Point Position { get; set; }

		internal SDL_PenInputFlags State { get; set; }

		internal float Pressure { get; set; }

		internal float XTilt { get; set; }

		internal float YTilt { get; set; }

		internal PointerPointProperties? Previous { get; set; }

		internal bool IsInContact => (State & SDL_PenInputFlags.SDL_PEN_INPUT_DOWN) != 0;
	}
}
