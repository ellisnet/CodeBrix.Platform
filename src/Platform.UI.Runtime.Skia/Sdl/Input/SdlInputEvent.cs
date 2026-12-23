using CodeBrix.Sdl3;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// A copy of an SDL event that outlives SDL's callback. The text an event points at is copied into managed strings; the
/// pointers inside <see cref="Event"/> are dead and must not be read.
/// </summary>
internal readonly struct SdlInputEvent
{
	/// <summary>Creates a copy from its parts.</summary>
	/// <param name="e">The event.</param>
	/// <param name="text">The event's text or data, if it has any.</param>
	/// <param name="source">The source of a drop, if any.</param>
	internal SdlInputEvent(in SDL_Event e, string? text = null, string? source = null)
	{
		Event = e;
		Text = text;
		Source = source;
	}

	/// <summary>The event.</summary>
	internal readonly SDL_Event Event;

	/// <summary>The text of a text event, or the data of a drop event.</summary>
	internal readonly string? Text;

	/// <summary>The source application of a drop event.</summary>
	internal readonly string? Source;

	/// <summary>The event's type.</summary>
	internal SDL_EventType Type => Event.Type;

	/// <summary>Copies an event inside SDL's event callback.</summary>
	/// <param name="e">The event.</param>
	/// <returns>The copy.</returns>
	internal static unsafe SdlInputEvent Copy(SDL_Event* e) => e->Type switch
	{
		SDL_EventType.SDL_EVENT_TEXT_INPUT => new(*e, e->text.GetText()),
		SDL_EventType.SDL_EVENT_TEXT_EDITING => new(*e, e->edit.GetText()),
		>= SDL_EventType.SDL_EVENT_DROP_FIRST and <= SDL_EventType.SDL_EVENT_DROP_LAST => new(*e, e->drop.GetData(), e->drop.GetSource()),
		_ => new(*e),
	};
}
