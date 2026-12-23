using System.Linq;
using CodeBrix.Platform.UI.Runtime.Skia.MacOS;
using SilverAssertions;
using Windows.System;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the rule that keeps a shortcut of the macOS menu bar from running its command twice.
/// </summary>
public class MacOSMenuShortcutsTests
{
	private readonly MacOSMenuShortcuts _shortcuts = new();

	[Fact]
	public void a_press_the_menu_took_is_dropped_once()
	{
		//Arrange
		_shortcuts.Add(VirtualKey.S, VirtualKeyModifiers.Windows, nowMs: 1000);

		//Act
		var first = _shortcuts.TryTake(VirtualKey.S, VirtualKeyModifiers.Windows, nowMs: 1001);
		var second = _shortcuts.TryTake(VirtualKey.S, VirtualKeyModifiers.Windows, nowMs: 1002);

		//Assert
		first.Should().BeTrue();
		second.Should().BeFalse("the menu took one press only; it may be disabled now");
	}

	[Fact]
	public void another_key_or_other_modifiers_are_not_the_menus()
	{
		//Arrange
		_shortcuts.Add(VirtualKey.S, VirtualKeyModifiers.Windows, nowMs: 1000);

		//Act
		var otherKey = _shortcuts.TryTake(VirtualKey.A, VirtualKeyModifiers.Windows, nowMs: 1000);
		var otherModifiers = _shortcuts.TryTake(VirtualKey.S, VirtualKeyModifiers.Windows | VirtualKeyModifiers.Shift, nowMs: 1000);
		var theShortcut = _shortcuts.TryTake(VirtualKey.S, VirtualKeyModifiers.Windows, nowMs: 1000);

		//Assert
		otherKey.Should().BeFalse();
		otherModifiers.Should().BeFalse();
		theShortcut.Should().BeTrue("the presses before it left the note alone");
	}

	[Fact]
	public void a_held_shortcut_is_dropped_as_often_as_the_menu_took_it()
	{
		//Arrange - two repeats before the main loop delivers any key.
		_shortcuts.Add(VirtualKey.Z, VirtualKeyModifiers.Windows, nowMs: 1000);
		_shortcuts.Add(VirtualKey.Z, VirtualKeyModifiers.Windows, nowMs: 1030);

		//Act
		var taken = Enumerable.Range(0, 3).Select(_ => _shortcuts.TryTake(VirtualKey.Z, VirtualKeyModifiers.Windows, nowMs: 1040)).ToArray();

		//Assert
		taken.Should().Equal(true, true, false);
	}

	[Fact]
	public void a_note_nobody_asked_for_is_forgotten()
	{
		//Arrange - SDL reports no press while none of its windows has the keyboard.
		_shortcuts.Add(VirtualKey.Q, VirtualKeyModifiers.Windows, nowMs: 1000);

		//Act
		var taken = _shortcuts.TryTake(VirtualKey.Q, VirtualKeyModifiers.Windows, nowMs: 1001 + MacOSMenuShortcuts.ValidMs);

		//Assert
		taken.Should().BeFalse();
	}
}
