using System.Collections.Concurrent;
using CodeBrix.Sdl3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Takes the events of <see cref="SdlInputQueue"/>.
/// </summary>
internal interface ISdlInputSink
{
	/// <summary>A key went down (or repeats).</summary>
	/// <param name="e">The key event.</param>
	/// <param name="text">The text the press typed, or null.</param>
	void OnKeyDown(in SDL_KeyboardEvent e, string? text);

	/// <summary>A key went up.</summary>
	/// <param name="e">The key event.</param>
	void OnKeyUp(in SDL_KeyboardEvent e);

	/// <summary>Text arrived that no key press belongs to: an input method's commit, or a compose sequence.</summary>
	/// <param name="windowId">The window.</param>
	/// <param name="text">The text.</param>
	void OnText(SDL_WindowID windowId, string text);

	/// <summary>An input method composes text that is not committed yet, or stopped.</summary>
	/// <param name="windowId">The window.</param>
	/// <param name="text">The text so far; empty when it stopped.</param>
	/// <param name="start">Where the caret or the marked part is, in characters; -1 when not known.</param>
	/// <param name="length">The length of the marked part, in characters; -1 when not known.</param>
	void OnTextEditing(SDL_WindowID windowId, string text, int start, int length);

	/// <summary>Any other event.</summary>
	/// <param name="e">The event.</param>
	void OnEvent(in SdlInputEvent e);
}

/// <summary>
/// Holds SDL's events between SDL's event callback, which may run on any thread and touches no framework state, and the
/// next iterate on the main thread, which delivers them in order. Merges a key press with the text it typed.
/// </summary>
internal sealed class SdlInputQueue
{
	private readonly ConcurrentQueue<SdlInputEvent> _queue = new();
	private readonly List<SdlInputEvent> _batch = new();
	private readonly HashSet<SDL_Scancode> _heldBackKeys = new();
	private bool _isComposing;

	/// <summary>Whether nothing waits.</summary>
	internal bool IsEmpty => _queue.IsEmpty;

	/// <summary>Adds an event. Can be called from any thread.</summary>
	/// <param name="e">The event.</param>
	internal void Enqueue(in SdlInputEvent e) => _queue.Enqueue(e);

	/// <summary>Delivers every waiting event, in order.</summary>
	/// <param name="sink">Where to.</param>
	internal void Drain(ISdlInputSink sink)
	{
		// SDL queues the text of a key press in the same pump as the press, so both are in one batch.
		_batch.Clear();
		while (_queue.TryDequeue(out var e))
		{
			_batch.Add(e);
		}

		for (var i = 0; i < _batch.Count; i++)
		{
			var e = _batch[i];
			switch (e.Type)
			{
				case SDL_EventType.SDL_EVENT_KEY_DOWN:
					if (_isComposing)
					{
						// The input method has the keyboard. The framework would make up a character for the key.
						_heldBackKeys.Add(e.Event.key.scancode);
						break;
					}

					_heldBackKeys.Remove(e.Event.key.scancode);
					if (i + 1 < _batch.Count
						&& _batch[i + 1] is { Type: SDL_EventType.SDL_EVENT_TEXT_INPUT } next
						&& next.Event.text.windowID == e.Event.key.windowID)
					{
						i++;
						sink.OnKeyDown(e.Event.key, next.Text);
					}
					else
					{
						sink.OnKeyDown(e.Event.key, null);
					}

					break;
				case SDL_EventType.SDL_EVENT_KEY_UP:
					if (!_heldBackKeys.Remove(e.Event.key.scancode))
					{
						sink.OnKeyUp(e.Event.key);
					}

					break;
				case SDL_EventType.SDL_EVENT_TEXT_EDITING:
					_isComposing = !string.IsNullOrEmpty(e.Text);
					sink.OnTextEditing(e.Event.edit.windowID, e.Text ?? "", e.Event.edit.start, e.Event.edit.length);
					break;
				case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
					// Not every input method says that it gave up. The keyboard must not stay with it.
					StopComposing(sink, e.Event.window.windowID);
					sink.OnEvent(e);
					break;
				case SDL_EventType.SDL_EVENT_TEXT_INPUT:
					StopComposing(sink, e.Event.text.windowID);
					if (!string.IsNullOrEmpty(e.Text))
					{
						sink.OnText(e.Event.text.windowID, e.Text);
					}

					break;
				default:
					sink.OnEvent(e);
					break;
			}
		}

		_batch.Clear();
	}

	private void StopComposing(ISdlInputSink sink, SDL_WindowID windowId)
	{
		if (_isComposing)
		{
			_isComposing = false;
			sink.OnTextEditing(windowId, "", 0, 0);
		}
	}
}
