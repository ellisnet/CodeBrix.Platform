using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using SilverAssertions;
using Windows.System;
using Xunit;
using static CodeBrix.Sdl3.SDL_Keycode;
using static CodeBrix.Sdl3.SDL_Keymod;
using static CodeBrix.Sdl3.SDL_Scancode;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the table from SDL's keys to the framework's virtual keys: what a key means under the keyboard layout first,
/// where it is second.
/// </summary>
public class SdlKeyMapTests
{
	[Theory]
	[InlineData(SDL_SCANCODE_A, SDLK_A, VirtualKey.A)]
	[InlineData(SDL_SCANCODE_Z, SDLK_Z, VirtualKey.Z)]
	[InlineData(SDL_SCANCODE_0, SDLK_0, VirtualKey.Number0)]
	[InlineData(SDL_SCANCODE_1, SDLK_1, VirtualKey.Number1)]
	[InlineData(SDL_SCANCODE_9, SDLK_9, VirtualKey.Number9)]
	[InlineData(SDL_SCANCODE_F1, SDLK_F1, VirtualKey.F1)]
	[InlineData(SDL_SCANCODE_F12, SDLK_F12, VirtualKey.F12)]
	[InlineData(SDL_SCANCODE_F13, SDLK_F13, VirtualKey.F13)]
	[InlineData(SDL_SCANCODE_F24, SDLK_F24, VirtualKey.F24)]
	[InlineData(SDL_SCANCODE_RETURN, SDLK_RETURN, VirtualKey.Enter)]
	[InlineData(SDL_SCANCODE_KP_ENTER, SDLK_KP_ENTER, VirtualKey.Enter)]
	[InlineData(SDL_SCANCODE_ESCAPE, SDLK_ESCAPE, VirtualKey.Escape)]
	[InlineData(SDL_SCANCODE_BACKSPACE, SDLK_BACKSPACE, VirtualKey.Back)]
	[InlineData(SDL_SCANCODE_TAB, SDLK_TAB, VirtualKey.Tab)]
	[InlineData(SDL_SCANCODE_SPACE, SDLK_SPACE, VirtualKey.Space)]
	[InlineData(SDL_SCANCODE_LEFT, SDLK_LEFT, VirtualKey.Left)]
	[InlineData(SDL_SCANCODE_UP, SDLK_UP, VirtualKey.Up)]
	[InlineData(SDL_SCANCODE_RIGHT, SDLK_RIGHT, VirtualKey.Right)]
	[InlineData(SDL_SCANCODE_DOWN, SDLK_DOWN, VirtualKey.Down)]
	[InlineData(SDL_SCANCODE_HOME, SDLK_HOME, VirtualKey.Home)]
	[InlineData(SDL_SCANCODE_END, SDLK_END, VirtualKey.End)]
	[InlineData(SDL_SCANCODE_PAGEUP, SDLK_PAGEUP, VirtualKey.PageUp)]
	[InlineData(SDL_SCANCODE_PAGEDOWN, SDLK_PAGEDOWN, VirtualKey.PageDown)]
	[InlineData(SDL_SCANCODE_INSERT, SDLK_INSERT, VirtualKey.Insert)]
	[InlineData(SDL_SCANCODE_DELETE, SDLK_DELETE, VirtualKey.Delete)]
	[InlineData(SDL_SCANCODE_PRINTSCREEN, SDLK_PRINTSCREEN, VirtualKey.Snapshot)]
	[InlineData(SDL_SCANCODE_SCROLLLOCK, SDLK_SCROLLLOCK, VirtualKey.Scroll)]
	[InlineData(SDL_SCANCODE_PAUSE, SDLK_PAUSE, VirtualKey.Pause)]
	[InlineData(SDL_SCANCODE_CAPSLOCK, SDLK_CAPSLOCK, VirtualKey.CapitalLock)]
	[InlineData(SDL_SCANCODE_NUMLOCKCLEAR, SDLK_NUMLOCKCLEAR, VirtualKey.NumberKeyLock)]
	[InlineData(SDL_SCANCODE_APPLICATION, SDLK_APPLICATION, VirtualKey.Application)]
	[InlineData(SDL_SCANCODE_LSHIFT, SDLK_LSHIFT, VirtualKey.LeftShift)]
	[InlineData(SDL_SCANCODE_RSHIFT, SDLK_RSHIFT, VirtualKey.RightShift)]
	[InlineData(SDL_SCANCODE_LCTRL, SDLK_LCTRL, VirtualKey.LeftControl)]
	[InlineData(SDL_SCANCODE_RCTRL, SDLK_RCTRL, VirtualKey.RightControl)]
	[InlineData(SDL_SCANCODE_LALT, SDLK_LALT, VirtualKey.LeftMenu)]
	[InlineData(SDL_SCANCODE_RALT, SDLK_RALT, VirtualKey.RightMenu)]
	[InlineData(SDL_SCANCODE_LGUI, SDLK_LGUI, VirtualKey.LeftWindows)]
	[InlineData(SDL_SCANCODE_RGUI, SDLK_RGUI, VirtualKey.RightWindows)]
	[InlineData(SDL_SCANCODE_KP_DIVIDE, SDLK_KP_DIVIDE, VirtualKey.Divide)]
	[InlineData(SDL_SCANCODE_KP_MULTIPLY, SDLK_KP_MULTIPLY, VirtualKey.Multiply)]
	[InlineData(SDL_SCANCODE_KP_MINUS, SDLK_KP_MINUS, VirtualKey.Subtract)]
	[InlineData(SDL_SCANCODE_KP_PLUS, SDLK_KP_PLUS, VirtualKey.Add)]
	public void a_key_has_its_virtual_key(SDL_Scancode scancode, SDL_Keycode keycode, VirtualKey expected)
	{
		//Act
		var key = SdlKeyMap.ToVirtualKey(scancode, keycode, SDL_KMOD_NONE, keypadFollowsNumLock: true);

		//Assert
		key.Should().Be(expected);
	}

	[Theory]
	[InlineData(SDL_SCANCODE_SEMICOLON, SDLK_SEMICOLON, 186)]
	[InlineData(SDL_SCANCODE_EQUALS, SDLK_EQUALS, 187)]
	[InlineData(SDL_SCANCODE_COMMA, SDLK_COMMA, 188)]
	[InlineData(SDL_SCANCODE_MINUS, SDLK_MINUS, 189)]
	[InlineData(SDL_SCANCODE_PERIOD, SDLK_PERIOD, 190)]
	[InlineData(SDL_SCANCODE_SLASH, SDLK_SLASH, 191)]
	[InlineData(SDL_SCANCODE_GRAVE, SDLK_GRAVE, 192)]
	[InlineData(SDL_SCANCODE_LEFTBRACKET, SDLK_LEFTBRACKET, 219)]
	[InlineData(SDL_SCANCODE_BACKSLASH, SDLK_BACKSLASH, 220)]
	[InlineData(SDL_SCANCODE_RIGHTBRACKET, SDLK_RIGHTBRACKET, 221)]
	[InlineData(SDL_SCANCODE_APOSTROPHE, SDLK_APOSTROPHE, 222)]
	public void punctuation_has_the_oem_values(SDL_Scancode scancode, SDL_Keycode keycode, int expected)
	{
		//Act
		var key = SdlKeyMap.ToVirtualKey(scancode, keycode, SDL_KMOD_NONE, keypadFollowsNumLock: true);

		//Assert
		((int)key).Should().Be(expected);
	}

	[Fact]
	public void a_letter_follows_the_keyboard_layout()
	{
		//Arrange - the key next to Tab on a French keyboard.

		//Act
		var key = SdlKeyMap.ToVirtualKey(SDL_SCANCODE_Q, SDLK_A, SDL_KMOD_NONE, keypadFollowsNumLock: true);

		//Assert
		key.Should().Be(VirtualKey.A);
	}

	[Fact]
	public void punctuation_follows_the_keyboard_layout()
	{
		//Arrange - the key right of the period on a German keyboard types a minus.

		//Act
		var key = SdlKeyMap.ToVirtualKey(SDL_SCANCODE_SLASH, SDLK_MINUS, SDL_KMOD_NONE, keypadFollowsNumLock: true);

		//Assert
		((int)key).Should().Be(189);
	}

	[Fact]
	public void a_letter_no_virtual_key_exists_for_is_known_by_its_position()
	{
		//Arrange - the key right of L on a German keyboard types an o with diaeresis.

		//Act
		var key = SdlKeyMap.ToVirtualKey(SDL_SCANCODE_SEMICOLON, (SDL_Keycode)0xF6, SDL_KMOD_NONE, keypadFollowsNumLock: true);

		//Assert
		((int)key).Should().Be(186);
	}

	[Fact]
	public void shift_does_not_change_the_key()
	{
		//Act
		var key = SdlKeyMap.ToVirtualKey(SDL_SCANCODE_1, SDLK_1, SDL_KMOD_LSHIFT, keypadFollowsNumLock: true);

		//Assert
		key.Should().Be(VirtualKey.Number1);
	}

	[Fact]
	public void alt_gr_is_not_reported_as_the_menu_key()
	{
		//Act
		var key = SdlKeyMap.ToVirtualKey(SDL_SCANCODE_RALT, SDLK_MODE, SDL_KMOD_MODE, keypadFollowsNumLock: true);

		//Assert
		key.Should().Be(VirtualKey.None);
	}

	[Fact]
	public void an_unknown_key_is_none()
	{
		//Act
		var key = SdlKeyMap.ToVirtualKey(SDL_SCANCODE_MEDIA_PLAY, SDLK_MEDIA_PLAY, SDL_KMOD_NONE, keypadFollowsNumLock: true);

		//Assert
		key.Should().Be(VirtualKey.None);
	}

	[Theory]
	[InlineData(SDL_SCANCODE_KP_0, SDLK_KP_0, VirtualKey.NumberPad0, VirtualKey.Insert)]
	[InlineData(SDL_SCANCODE_KP_1, SDLK_KP_1, VirtualKey.NumberPad1, VirtualKey.End)]
	[InlineData(SDL_SCANCODE_KP_4, SDLK_KP_4, VirtualKey.NumberPad4, VirtualKey.Left)]
	[InlineData(SDL_SCANCODE_KP_8, SDLK_KP_8, VirtualKey.NumberPad8, VirtualKey.Up)]
	[InlineData(SDL_SCANCODE_KP_9, SDLK_KP_9, VirtualKey.NumberPad9, VirtualKey.PageUp)]
	[InlineData(SDL_SCANCODE_KP_PERIOD, SDLK_KP_PERIOD, VirtualKey.Decimal, VirtualKey.Delete)]
	public void the_keypad_follows_num_lock(SDL_Scancode scancode, SDL_Keycode keycode, VirtualKey on, VirtualKey off)
	{
		//Act
		var withNumLock = SdlKeyMap.ToVirtualKey(scancode, keycode, SDL_KMOD_NUM, keypadFollowsNumLock: true);
		var withoutNumLock = SdlKeyMap.ToVirtualKey(scancode, keycode, SDL_KMOD_NONE, keypadFollowsNumLock: true);
		var withNumLockAndShift = SdlKeyMap.ToVirtualKey(scancode, keycode, SDL_KMOD_NUM | SDL_KMOD_LSHIFT, keypadFollowsNumLock: true);

		//Assert
		withNumLock.Should().Be(on);
		withoutNumLock.Should().Be(off);
		withNumLockAndShift.Should().Be(off);
	}

	[Fact]
	public void the_keypad_always_types_digits_on_a_system_without_num_lock()
	{
		//Act
		var key = SdlKeyMap.ToVirtualKey(SDL_SCANCODE_KP_4, SDLK_KP_4, SDL_KMOD_NONE, keypadFollowsNumLock: false);

		//Assert
		key.Should().Be(VirtualKey.NumberPad4);
	}

	[Theory]
	[InlineData(SDL_KMOD_NONE, VirtualKeyModifiers.None)]
	[InlineData(SDL_KMOD_LSHIFT, VirtualKeyModifiers.Shift)]
	[InlineData(SDL_KMOD_RCTRL, VirtualKeyModifiers.Control)]
	[InlineData(SDL_KMOD_LALT, VirtualKeyModifiers.Menu)]
	[InlineData(SDL_KMOD_RGUI, VirtualKeyModifiers.Windows)]
	[InlineData(SDL_KMOD_LCTRL | SDL_KMOD_RSHIFT, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift)]
	[InlineData(SDL_KMOD_NUM | SDL_KMOD_CAPS | SDL_KMOD_SCROLL | SDL_KMOD_MODE, VirtualKeyModifiers.None)]
	public void modifiers_are_the_frameworks(SDL_Keymod modifiers, VirtualKeyModifiers expected)
	{
		//Act
		var result = SdlKeyMap.ToModifiers(modifiers);

		//Assert
		result.Should().Be(expected);
	}
}
