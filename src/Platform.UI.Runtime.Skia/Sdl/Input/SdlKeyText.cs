using Windows.System;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The rules for the characters that go with key events. The framework takes one UTF-16 unit per key press, so text is
/// split over the press that made it and extra presses with no key.
/// </summary>
internal static class SdlKeyText
{
	/// <summary>
	/// The character a key press delivers.
	/// </summary>
	/// <param name="key">The key.</param>
	/// <param name="text">The text SDL sent for the press, or null.</param>
	/// <returns>The first UTF-16 unit of the text, or null when the key types nothing.</returns>
	internal static char? CharacterOf(VirtualKey key, string? text)
	{
		if (key == VirtualKey.Enter)
		{
			// SDL sends no text for Enter, but a multi-line text box breaks the line only for a press with a character.
			return '\r';
		}

		if (key == VirtualKey.Tab)
		{
			// Tab moves the focus; it is not text.
			return null;
		}

		return FirstPrintable(text, 0) is var index and >= 0 ? text![index] : null;
	}

	/// <summary>
	/// The units of the text that are left after <see cref="CharacterOf"/> took its one.
	/// </summary>
	/// <param name="key">The key, or <see cref="VirtualKey.None"/> for text no key press belongs to.</param>
	/// <param name="text">The text.</param>
	/// <param name="alreadyDelivered">Whether <see cref="CharacterOf"/> delivered the first unit.</param>
	/// <returns>The units to deliver, one press each, in order. The halves of a surrogate pair are two units.</returns>
	internal static IEnumerable<char> RemainderOf(VirtualKey key, string text, bool alreadyDelivered)
	{
		if (key == VirtualKey.Tab)
		{
			yield break;
		}

		var index = FirstPrintable(text, 0);
		if (alreadyDelivered && index >= 0 && key != VirtualKey.Enter)
		{
			index = FirstPrintable(text, index + 1);
		}

		while (index >= 0)
		{
			yield return text[index];
			index = FirstPrintable(text, index + 1);
		}
	}

	// Control characters are never text: Ctrl+A must not put U+0001 into a text box.
	private static int FirstPrintable(string? text, int start)
	{
		if (text is not null)
		{
			for (var i = start; i < text.Length; i++)
			{
				if (!char.IsControl(text[i]))
				{
					return i;
				}
			}
		}

		return -1;
	}
}
