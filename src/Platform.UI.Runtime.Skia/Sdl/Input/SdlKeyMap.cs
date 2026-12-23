using CodeBrix.Sdl3;
using Windows.System;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Turns SDL's key codes into the framework's <see cref="VirtualKey"/> and <see cref="VirtualKeyModifiers"/>. A pure
/// table: no SDL function is called.
/// </summary>
internal static class SdlKeyMap
{
	/// <summary>
	/// The virtual key of a key event. What the key means under the user's keyboard layout comes first (letters, digits
	/// and punctuation), then where the key is.
	/// </summary>
	/// <param name="scancode">SDL's scan code: the position of the key.</param>
	/// <param name="keycode">SDL's key code: the key's meaning under the layout, without modifiers.</param>
	/// <param name="modifiers">SDL's modifier state of the event.</param>
	/// <param name="keypadFollowsNumLock">Whether the keypad's digits are navigation keys while Num Lock is off.</param>
	/// <returns>The virtual key, or <see cref="VirtualKey.None"/>.</returns>
	internal static VirtualKey ToVirtualKey(SDL_Scancode scancode, SDL_Keycode keycode, SDL_Keymod modifiers, bool keypadFollowsNumLock)
	{
		if (keycode == SDL_Keycode.SDLK_MODE)
		{
			// AltGr chooses characters. Reported as the right Alt key it would open menus.
			return VirtualKey.None;
		}

		if (scancode is >= SDL_Scancode.SDL_SCANCODE_KP_1 and <= SDL_Scancode.SDL_SCANCODE_KP_PERIOD)
		{
			// Shift turns the meaning of Num Lock around.
			var numLock = (modifiers & SDL_Keymod.SDL_KMOD_NUM) != 0;
			var shift = (modifiers & SDL_Keymod.SDL_KMOD_SHIFT) != 0;
			return keypadFollowsNumLock && numLock == shift
				? KeypadNavigationKey(scancode)
				: KeypadDigitKey(scancode);
		}

		if (FromKeycode(keycode) is var byMeaning && byMeaning != VirtualKey.None)
		{
			return byMeaning;
		}

		return FromScancode(scancode);
	}

	/// <summary>The framework's modifiers for SDL's modifier state.</summary>
	/// <param name="modifiers">SDL's modifier state.</param>
	/// <returns>The modifiers. Alt is <see cref="VirtualKeyModifiers.Menu"/>; Super and Command are Windows.</returns>
	internal static VirtualKeyModifiers ToModifiers(SDL_Keymod modifiers)
	{
		var result = VirtualKeyModifiers.None;
		if ((modifiers & SDL_Keymod.SDL_KMOD_SHIFT) != 0)
		{
			result |= VirtualKeyModifiers.Shift;
		}

		if ((modifiers & SDL_Keymod.SDL_KMOD_CTRL) != 0)
		{
			result |= VirtualKeyModifiers.Control;
		}

		if ((modifiers & SDL_Keymod.SDL_KMOD_ALT) != 0)
		{
			result |= VirtualKeyModifiers.Menu;
		}

		if ((modifiers & SDL_Keymod.SDL_KMOD_GUI) != 0)
		{
			result |= VirtualKeyModifiers.Windows;
		}

		return result;
	}

	private static VirtualKey FromKeycode(SDL_Keycode keycode) => keycode switch
	{
		>= SDL_Keycode.SDLK_A and <= SDL_Keycode.SDLK_Z => VirtualKey.A + (int)(keycode - SDL_Keycode.SDLK_A),
		>= SDL_Keycode.SDLK_0 and <= SDL_Keycode.SDLK_9 => VirtualKey.Number0 + (int)(keycode - SDL_Keycode.SDLK_0),
		SDL_Keycode.SDLK_SEMICOLON => VirtualKeyHelper.Oem1,
		SDL_Keycode.SDLK_EQUALS or SDL_Keycode.SDLK_PLUS => VirtualKeyHelper.OemPlus,
		SDL_Keycode.SDLK_COMMA => VirtualKeyHelper.OemComma,
		SDL_Keycode.SDLK_MINUS => VirtualKeyHelper.OemMinus,
		SDL_Keycode.SDLK_PERIOD => VirtualKeyHelper.OemPeriod,
		SDL_Keycode.SDLK_SLASH => VirtualKeyHelper.Oem2,
		SDL_Keycode.SDLK_GRAVE => VirtualKeyHelper.Oem3,
		SDL_Keycode.SDLK_LEFTBRACKET => VirtualKeyHelper.Oem4,
		SDL_Keycode.SDLK_BACKSLASH => VirtualKeyHelper.Oem5,
		SDL_Keycode.SDLK_RIGHTBRACKET => VirtualKeyHelper.Oem6,
		SDL_Keycode.SDLK_APOSTROPHE => VirtualKeyHelper.Oem7,
		_ => VirtualKey.None,
	};

	private static VirtualKey FromScancode(SDL_Scancode scancode) => scancode switch
	{
		// A letter or digit key whose meaning under the layout is something else (an accented letter, say).
		>= SDL_Scancode.SDL_SCANCODE_A and <= SDL_Scancode.SDL_SCANCODE_Z => VirtualKey.A + (int)(scancode - SDL_Scancode.SDL_SCANCODE_A),
		>= SDL_Scancode.SDL_SCANCODE_1 and <= SDL_Scancode.SDL_SCANCODE_9 => VirtualKey.Number1 + (int)(scancode - SDL_Scancode.SDL_SCANCODE_1),
		SDL_Scancode.SDL_SCANCODE_0 => VirtualKey.Number0,

		SDL_Scancode.SDL_SCANCODE_SEMICOLON => VirtualKeyHelper.Oem1,
		SDL_Scancode.SDL_SCANCODE_EQUALS => VirtualKeyHelper.OemPlus,
		SDL_Scancode.SDL_SCANCODE_COMMA => VirtualKeyHelper.OemComma,
		SDL_Scancode.SDL_SCANCODE_MINUS => VirtualKeyHelper.OemMinus,
		SDL_Scancode.SDL_SCANCODE_PERIOD => VirtualKeyHelper.OemPeriod,
		SDL_Scancode.SDL_SCANCODE_SLASH => VirtualKeyHelper.Oem2,
		SDL_Scancode.SDL_SCANCODE_GRAVE => VirtualKeyHelper.Oem3,
		SDL_Scancode.SDL_SCANCODE_LEFTBRACKET => VirtualKeyHelper.Oem4,
		SDL_Scancode.SDL_SCANCODE_BACKSLASH or SDL_Scancode.SDL_SCANCODE_NONUSHASH => VirtualKeyHelper.Oem5,
		SDL_Scancode.SDL_SCANCODE_RIGHTBRACKET => VirtualKeyHelper.Oem6,
		SDL_Scancode.SDL_SCANCODE_APOSTROPHE => VirtualKeyHelper.Oem7,

		SDL_Scancode.SDL_SCANCODE_RETURN or SDL_Scancode.SDL_SCANCODE_KP_ENTER or SDL_Scancode.SDL_SCANCODE_RETURN2 => VirtualKey.Enter,
		SDL_Scancode.SDL_SCANCODE_ESCAPE => VirtualKey.Escape,
		SDL_Scancode.SDL_SCANCODE_BACKSPACE => VirtualKey.Back,
		SDL_Scancode.SDL_SCANCODE_TAB => VirtualKey.Tab,
		SDL_Scancode.SDL_SCANCODE_SPACE => VirtualKey.Space,

		>= SDL_Scancode.SDL_SCANCODE_F1 and <= SDL_Scancode.SDL_SCANCODE_F12 => VirtualKey.F1 + (int)(scancode - SDL_Scancode.SDL_SCANCODE_F1),
		>= SDL_Scancode.SDL_SCANCODE_F13 and <= SDL_Scancode.SDL_SCANCODE_F24 => VirtualKey.F13 + (int)(scancode - SDL_Scancode.SDL_SCANCODE_F13),

		SDL_Scancode.SDL_SCANCODE_PRINTSCREEN => VirtualKey.Snapshot,
		SDL_Scancode.SDL_SCANCODE_SCROLLLOCK => VirtualKey.Scroll,
		SDL_Scancode.SDL_SCANCODE_PAUSE => VirtualKey.Pause,
		SDL_Scancode.SDL_SCANCODE_INSERT => VirtualKey.Insert,
		SDL_Scancode.SDL_SCANCODE_DELETE => VirtualKey.Delete,
		SDL_Scancode.SDL_SCANCODE_HOME => VirtualKey.Home,
		SDL_Scancode.SDL_SCANCODE_END => VirtualKey.End,
		SDL_Scancode.SDL_SCANCODE_PAGEUP => VirtualKey.PageUp,
		SDL_Scancode.SDL_SCANCODE_PAGEDOWN => VirtualKey.PageDown,
		SDL_Scancode.SDL_SCANCODE_LEFT => VirtualKey.Left,
		SDL_Scancode.SDL_SCANCODE_UP => VirtualKey.Up,
		SDL_Scancode.SDL_SCANCODE_RIGHT => VirtualKey.Right,
		SDL_Scancode.SDL_SCANCODE_DOWN => VirtualKey.Down,

		SDL_Scancode.SDL_SCANCODE_CAPSLOCK => VirtualKey.CapitalLock,
		SDL_Scancode.SDL_SCANCODE_NUMLOCKCLEAR => VirtualKey.NumberKeyLock,
		SDL_Scancode.SDL_SCANCODE_KP_DIVIDE => VirtualKey.Divide,
		SDL_Scancode.SDL_SCANCODE_KP_MULTIPLY => VirtualKey.Multiply,
		SDL_Scancode.SDL_SCANCODE_KP_MINUS => VirtualKey.Subtract,
		SDL_Scancode.SDL_SCANCODE_KP_PLUS => VirtualKey.Add,

		SDL_Scancode.SDL_SCANCODE_LSHIFT => VirtualKey.LeftShift,
		SDL_Scancode.SDL_SCANCODE_RSHIFT => VirtualKey.RightShift,
		SDL_Scancode.SDL_SCANCODE_LCTRL => VirtualKey.LeftControl,
		SDL_Scancode.SDL_SCANCODE_RCTRL => VirtualKey.RightControl,
		SDL_Scancode.SDL_SCANCODE_LALT => VirtualKey.LeftMenu,
		SDL_Scancode.SDL_SCANCODE_RALT => VirtualKey.RightMenu,
		SDL_Scancode.SDL_SCANCODE_LGUI => VirtualKey.LeftWindows,
		SDL_Scancode.SDL_SCANCODE_RGUI => VirtualKey.RightWindows,
		SDL_Scancode.SDL_SCANCODE_APPLICATION => VirtualKey.Application,

		SDL_Scancode.SDL_SCANCODE_SELECT => VirtualKey.Select,
		SDL_Scancode.SDL_SCANCODE_EXECUTE => VirtualKey.Execute,
		SDL_Scancode.SDL_SCANCODE_HELP => VirtualKey.Help,
		SDL_Scancode.SDL_SCANCODE_CANCEL => VirtualKey.Cancel,
		SDL_Scancode.SDL_SCANCODE_CLEAR => VirtualKey.Clear,

		_ => VirtualKey.None,
	};

	private static VirtualKey KeypadDigitKey(SDL_Scancode scancode) => scancode switch
	{
		SDL_Scancode.SDL_SCANCODE_KP_0 => VirtualKey.NumberPad0,
		SDL_Scancode.SDL_SCANCODE_KP_PERIOD => VirtualKey.Decimal,
		_ => VirtualKey.NumberPad1 + (int)(scancode - SDL_Scancode.SDL_SCANCODE_KP_1),
	};

	private static VirtualKey KeypadNavigationKey(SDL_Scancode scancode) => scancode switch
	{
		SDL_Scancode.SDL_SCANCODE_KP_1 => VirtualKey.End,
		SDL_Scancode.SDL_SCANCODE_KP_2 => VirtualKey.Down,
		SDL_Scancode.SDL_SCANCODE_KP_3 => VirtualKey.PageDown,
		SDL_Scancode.SDL_SCANCODE_KP_4 => VirtualKey.Left,
		SDL_Scancode.SDL_SCANCODE_KP_5 => VirtualKey.Clear,
		SDL_Scancode.SDL_SCANCODE_KP_6 => VirtualKey.Right,
		SDL_Scancode.SDL_SCANCODE_KP_7 => VirtualKey.Home,
		SDL_Scancode.SDL_SCANCODE_KP_8 => VirtualKey.Up,
		SDL_Scancode.SDL_SCANCODE_KP_9 => VirtualKey.PageUp,
		SDL_Scancode.SDL_SCANCODE_KP_0 => VirtualKey.Insert,
		_ => VirtualKey.Delete,
	};
}
