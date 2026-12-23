using System.Collections.Generic;
using System.Linq;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using SilverAssertions;
using Windows.System;
using Windows.UI.Core;
using Xunit;
using static CodeBrix.Sdl3.SDL_EventType;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences how a key press and the text it typed, two events for SDL, become the one key event the framework expects:
/// a typed letter is inserted once.
/// </summary>
public class SdlKeyTextPairingTests
{
	private readonly SdlInputQueue _queue = new();
	private readonly Sink _sink = new();

	[Fact]
	public void a_key_and_its_text_are_one_press_and_one_release()
	{
		//Arrange
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_A, SDL_Keycode.SDLK_A);
		Text("a");
		Key(SDL_EVENT_KEY_UP, SDL_Scancode.SDL_SCANCODE_A, SDL_Keycode.SDLK_A);

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("down A 'a'", "up A 'a'");
	}

	[Fact]
	public void a_key_without_text_has_no_character()
	{
		//Arrange
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_LEFT, SDL_Keycode.SDLK_LEFT);
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_B, SDL_Keycode.SDLK_B);
		Text("b");

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("down Left", "down B 'b'");
	}

	[Fact]
	public void enter_types_a_carriage_return_although_sdl_sends_no_text()
	{
		//Arrange
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_RETURN, SDL_Keycode.SDLK_RETURN);
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_KP_ENTER, SDL_Keycode.SDLK_KP_ENTER);

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("down Enter U+000D", "down Enter U+000D");
	}

	[Fact]
	public void tab_and_control_characters_are_not_text()
	{
		//Arrange
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_TAB, SDL_Keycode.SDLK_TAB);
		Text("\t");
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_A, SDL_Keycode.SDLK_A, SDL_Keymod.SDL_KMOD_LCTRL);
		Text("\u0001");

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("down Tab", "down A");
	}

	[Fact]
	public void further_characters_of_a_press_are_presses_without_a_key()
	{
		//Arrange - a key that types two characters, and an emoji (two halves).
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_A, SDL_Keycode.SDLK_A);
		Text("ab");
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_F1, SDL_Keycode.SDLK_F1);
		Text("\U0001F600");

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal(
			"down A 'a'", "down None 'b'", "up None 'b'",
			"down F1 U+D83D", "down None U+DE00", "up None U+DE00");
	}

	[Fact]
	public void text_without_a_key_is_a_press_and_a_release_per_character()
	{
		//Arrange
		Text("日本");

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("down None '日'", "up None '日'", "down None '本'", "up None '本'");
	}

	[Fact]
	public void text_of_another_window_is_not_the_keys()
	{
		//Arrange
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_A, SDL_Keycode.SDLK_A);
		Text("x", windowId: 2);

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("down A", "down None 'x'", "up None 'x'");
	}

	[Fact]
	public void keys_are_held_back_while_an_input_method_composes()
	{
		//Arrange - "n" starts a composition, "i" goes on with it, the commit ends it.
		Editing("n");
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_I, SDL_Keycode.SDLK_I);
		Editing("に");
		Key(SDL_EVENT_KEY_UP, SDL_Scancode.SDL_SCANCODE_I, SDL_Keycode.SDLK_I);
		Editing("");
		Text("に");
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_I, SDL_Keycode.SDLK_I);

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("down None 'に'", "up None 'に'", "down I");
		_sink.Compositions.Should().Equal("n", "に", "");
	}

	[Fact]
	public void a_commit_ends_the_composition()
	{
		//Arrange - no empty edit in between.
		Editing("ni");
		Text("に");
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_I, SDL_Keycode.SDLK_I);

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("down None 'に'", "up None 'に'", "down I");
		_sink.Compositions.Should().Equal("ni", "");
	}

	[Fact]
	public void a_window_that_loses_the_focus_gets_its_keyboard_back()
	{
		//Arrange - the input method says nothing when the user goes to another window.
		Editing("n");
		Other(SDL_EVENT_WINDOW_FOCUS_LOST);
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_I, SDL_Keycode.SDLK_I);

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("SDL_EVENT_WINDOW_FOCUS_LOST", "down I");
		_sink.Compositions.Should().Equal("n", "");
	}

	[Fact]
	public void other_events_keep_their_place()
	{
		//Arrange
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_A, SDL_Keycode.SDLK_A);
		Other(SDL_EVENT_MOUSE_WHEEL);
		Key(SDL_EVENT_KEY_UP, SDL_Scancode.SDL_SCANCODE_A, SDL_Keycode.SDLK_A);

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("down A", "SDL_EVENT_MOUSE_WHEEL", "up A");
	}

	[Fact]
	public void a_held_key_counts_up_and_is_released_once()
	{
		//Arrange
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_LEFT, SDL_Keycode.SDLK_LEFT);
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_LEFT, SDL_Keycode.SDLK_LEFT, repeat: true);
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_LEFT, SDL_Keycode.SDLK_LEFT, repeat: true);
		Key(SDL_EVENT_KEY_UP, SDL_Scancode.SDL_SCANCODE_LEFT, SDL_Keycode.SDLK_LEFT);
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_LEFT, SDL_Keycode.SDLK_LEFT);

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Status.Select(status => (status.RepeatCount, status.WasKeyDown)).Should().Equal(
			(1u, false), (2u, true), (3u, true), (1u, false), (1u, false));
		_sink.Log.Count(entry => entry.StartsWith("up")).Should().Be(1);
	}

	[Fact]
	public void a_release_sdl_makes_up_when_the_focus_is_lost_is_not_reported()
	{
		//Arrange - Alt+Tab: SDL lets go of Alt itself, without a device and without a raw code.
		Key(SDL_EVENT_KEY_DOWN, SDL_Scancode.SDL_SCANCODE_LALT, SDL_Keycode.SDLK_LALT);
		Key(SDL_EVENT_KEY_UP, SDL_Scancode.SDL_SCANCODE_LALT, SDL_Keycode.SDLK_LALT, raw: 0, device: 0);

		//Act
		_queue.Drain(_sink);

		//Assert
		_sink.Log.Should().Equal("down LeftMenu");
	}

	private void Key(SDL_EventType type, SDL_Scancode scancode, SDL_Keycode keycode, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE, bool repeat = false, ushort raw = 9, uint device = 1)
	{
		SDL_Event e = default;
		e.key.windowID = (SDL_WindowID)1;
		e.key.which = (SDL_KeyboardID)device;
		e.key.scancode = scancode;
		e.key.key = keycode;
		e.key.mod = modifiers;
		e.key.raw = raw;
		e.key.repeat = repeat;
		e.key.down = type == SDL_EVENT_KEY_DOWN;
		e.type = (uint)type;
		_queue.Enqueue(new SdlInputEvent(e));
	}

	private void Text(string text, uint windowId = 1)
	{
		SDL_Event e = default;
		e.text.windowID = (SDL_WindowID)windowId;
		e.type = (uint)SDL_EVENT_TEXT_INPUT;
		_queue.Enqueue(new SdlInputEvent(e, text));
	}

	private void Editing(string text)
	{
		SDL_Event e = default;
		e.edit.windowID = (SDL_WindowID)1;
		e.type = (uint)SDL_EVENT_TEXT_EDITING;
		_queue.Enqueue(new SdlInputEvent(e, text));
	}

	private void Other(SDL_EventType type)
	{
		SDL_Event e = default;
		e.type = (uint)type;
		_queue.Enqueue(new SdlInputEvent(e));
	}

	/// <summary>Writes down what a window's keyboard raises.</summary>
	private sealed class Sink : ISdlInputSink
	{
		private readonly SdlKeyboard _keyboard = new(new SdlTestPlatform());

		internal Sink()
		{
			_keyboard.KeyDown += (_, args) => Add("down", args);
			_keyboard.KeyUp += (_, args) => Add("up", args);
		}

		internal List<string> Log { get; } = [];

		internal List<CorePhysicalKeyStatus> Status { get; } = [];

		internal List<string> Compositions { get; } = [];

		public void OnKeyDown(in SDL_KeyboardEvent e, string? text) => _keyboard.ProcessKeyDown(e, text);

		public void OnKeyUp(in SDL_KeyboardEvent e) => _keyboard.ProcessKeyUp(e);

		public void OnText(SDL_WindowID windowId, string text) => _keyboard.ProcessText(text);

		public void OnTextEditing(SDL_WindowID windowId, string text, int start, int length) => Compositions.Add(text);

		public void OnEvent(in SdlInputEvent e) => Log.Add(e.Type.ToString());

		private void Add(string direction, KeyEventArgs args)
		{
			var character = args.UnicodeKey is not { } c
				? ""
				: char.IsControl(c) || char.IsSurrogate(c) ? $" U+{(int)c:X4}" : $" '{c}'";
			Log.Add($"{direction} {args.VirtualKey}{character}");
			Status.Add(args.KeyStatus);
		}
	}
}
