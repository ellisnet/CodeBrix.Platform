using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Sdl3;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The keyboard of one window.
/// </summary>
internal sealed class SdlKeyboard : ICodeBrixKeyboardInputSource
{
	private const string DeviceId = "keyboard";

	private readonly ISdlPlatform _platform;
	private readonly SdlWindow? _window;

	// Per scan code: how often the key was reported down since it went down, and the character of that press.
	private readonly uint[] _repeatCounts = new uint[(int)SDL_Scancode.SDL_SCANCODE_COUNT];
	private readonly char?[] _characters = new char?[(int)SDL_Scancode.SDL_SCANCODE_COUNT];

	// Per scan code: whether the operating system took the press, so its release is not the framework's either.
	private readonly bool[] _taken = new bool[(int)SDL_Scancode.SDL_SCANCODE_COUNT];

	/// <summary>Creates the keyboard of a window. Called by the framework's input manager.</summary>
	/// <param name="host">The window.</param>
	internal SdlKeyboard(IXamlRootHost host)
	{
		if (host is not SdlWindow window)
		{
			throw new ArgumentException($"{nameof(host)} must be an {nameof(SdlWindow)}.", nameof(host));
		}

		_window = window;
		_platform = window.Host.Platform;
		window.SetKeyboard(this);
	}

	/// <summary>Creates a keyboard that belongs to no window, for tests.</summary>
	/// <param name="platform">The platform.</param>
	internal SdlKeyboard(ISdlPlatform platform) => _platform = platform;

	/// <inheritdoc />
	public event TypedEventHandler<object, KeyEventArgs>? KeyDown;

	/// <inheritdoc />
	public event TypedEventHandler<object, KeyEventArgs>? KeyUp;

	/// <summary>Raises a key press, and one more press for each further character it typed.</summary>
	/// <param name="e">SDL's event.</param>
	/// <param name="text">The text the press typed, or null.</param>
	internal void ProcessKeyDown(in SDL_KeyboardEvent e, string? text)
	{
		var key = ToVirtualKey(e);
		var slot = Slot(e.scancode);
		_taken[slot] = IsTaken(key, SdlKeyMap.ToModifiers(e.mod));
		if (_taken[slot])
		{
			return;
		}

		var character = SdlKeyText.CharacterOf(key, text);
		var repeatCount = ++_repeatCounts[slot];
		_characters[slot] = character;

		this.LogTrace()?.Trace($"Key down: scancode {e.scancode}, keycode 0x{(uint)e.key:X}, raw {e.raw}, modifiers {e.mod}, repeat {(bool)e.repeat} -> {key}, character {(character is { } c ? $"U+{(int)c:X4}" : "none")}");

		Raise(KeyDown, new KeyEventArgs(
			DeviceId,
			key,
			SdlKeyMap.ToModifiers(e.mod),
			new CorePhysicalKeyStatus
			{
				ScanCode = _platform.NormalizeScanCode(e.raw),
				RepeatCount = repeatCount,
				WasKeyDown = e.repeat,
			},
			character));

		if (text is not null)
		{
			ProcessCharacters(SdlKeyText.RemainderOf(key, text, alreadyDelivered: character is not null));
		}
	}

	/// <summary>Raises a key release.</summary>
	/// <param name="e">SDL's event.</param>
	internal void ProcessKeyUp(in SDL_KeyboardEvent e)
	{
		var slot = Slot(e.scancode);
		var character = _characters[slot];
		_repeatCounts[slot] = 0;
		_characters[slot] = null;

		var wasTaken = _taken[slot];
		_taken[slot] = false;
		if (wasTaken || IsReleaseByFocusLoss(e))
		{
			return;
		}

		Raise(KeyUp, new KeyEventArgs(
			DeviceId,
			ToVirtualKey(e),
			SdlKeyMap.ToModifiers(e.mod),
			new CorePhysicalKeyStatus
			{
				ScanCode = _platform.NormalizeScanCode(e.raw),
				RepeatCount = 1,
			},
			character));
	}

	/// <summary>Raises text that no key press belongs to: a press and a release with no key per character.</summary>
	/// <param name="text">The text.</param>
	internal void ProcessText(string text)
	{
		if (!IsTaken(VirtualKey.None, VirtualKeyModifiers.None))
		{
			ProcessCharacters(SdlKeyText.RemainderOf(VirtualKey.None, text, alreadyDelivered: false));
		}
	}

	/// <summary>
	/// Whether a release is SDL's own clean-up when a window loses the keyboard, not a key the user let go. The framework
	/// is not told: it forgets held keys itself when the window is deactivated, and the release of the Alt of an Alt+Tab
	/// would open the menus' access keys.
	/// </summary>
	/// <param name="e">The key-up event.</param>
	/// <returns>True for SDL's own release: it names no device and carries no raw code.</returns>
	internal static bool IsReleaseByFocusLoss(in SDL_KeyboardEvent e) => e.raw == 0 && e.which == 0;

	private bool IsTaken(VirtualKey key, VirtualKeyModifiers modifiers)
		=> _window is not null && _platform.PreviewKeyDown(_window, key, modifiers);

	private static int Slot(SDL_Scancode scancode)
		=> scancode is >= 0 and < SDL_Scancode.SDL_SCANCODE_COUNT ? (int)scancode : 0;

	private VirtualKey ToVirtualKey(in SDL_KeyboardEvent e)
		=> SdlKeyMap.ToVirtualKey(e.scancode, e.key, e.mod, _platform.KeypadFollowsNumLock);

	// One text can be several key events. A handler that fails for one (a text box, for the first half of a surrogate pair)
	// must not lose the others.
	private void Raise(TypedEventHandler<object, KeyEventArgs>? handler, KeyEventArgs args)
	{
		try
		{
			handler?.Invoke(this, args);
		}
		catch (Exception e)
		{
			this.LogError()?.Error($"Handling the key {args.VirtualKey} failed.", e);
		}
	}

	private void ProcessCharacters(IEnumerable<char> characters)
	{
		foreach (var character in characters)
		{
			Raise(KeyDown, CreateArgs(character));
			Raise(KeyUp, CreateArgs(character));
		}

		static KeyEventArgs CreateArgs(char character)
			=> new(DeviceId, VirtualKey.None, VirtualKeyModifiers.None, new CorePhysicalKeyStatus { RepeatCount = 1 }, character);
	}
}
