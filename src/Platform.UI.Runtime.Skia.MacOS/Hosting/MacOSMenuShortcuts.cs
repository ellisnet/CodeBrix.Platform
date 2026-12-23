using Windows.System;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS;

/// <summary>
/// The key presses the system menu bar has taken. SDL reports a press first and AppKit then offers it to the menus, so a
/// menu's shortcut arrives twice: as the menu's command, and as a key event that would run the same command again.
/// </summary>
/// <remarks>
/// Both happen while SDL handles one event, before the main loop delivers any key. So each press the menu took is noted
/// here, and the key event that matches it is dropped. A note nobody asks for is forgotten: SDL reports no press while none
/// of its windows has the keyboard.
/// </remarks>
internal sealed class MacOSMenuShortcuts
{
	/// <summary>How long a note stays valid, in milliseconds. Long, for a busy main loop; it only bounds stale notes.</summary>
	internal const long ValidMs = 2000;

	private readonly List<(VirtualKey Key, VirtualKeyModifiers Modifiers, long TimeMs)> _notes = new();

	/// <summary>Notes that the menu bar took a press.</summary>
	/// <param name="key">The key of the shortcut.</param>
	/// <param name="modifiers">Its modifiers.</param>
	/// <param name="nowMs">The time, in milliseconds.</param>
	internal void Add(VirtualKey key, VirtualKeyModifiers modifiers, long nowMs) => _notes.Add((key, modifiers, nowMs));

	/// <summary>Whether the menu bar took this press. Each note answers for one press; a held key makes one each time.</summary>
	/// <param name="key">The key.</param>
	/// <param name="modifiers">The modifiers.</param>
	/// <param name="nowMs">The time, in milliseconds.</param>
	/// <returns>True when the press is the menu's.</returns>
	internal bool TryTake(VirtualKey key, VirtualKeyModifiers modifiers, long nowMs)
	{
		_notes.RemoveAll(note => nowMs - note.TimeMs > ValidMs);

		var index = _notes.FindIndex(note => note.Key == key && note.Modifiers == modifiers);
		if (index < 0)
		{
			return false;
		}

		_notes.RemoveAt(index);
		return true;
	}
}
