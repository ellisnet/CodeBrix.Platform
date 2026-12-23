using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using SilverAssertions;
using Windows.UI.Core;
using Windows.UI.Input;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the mouse rules that need no window: buttons, wheel fractions, cursor shapes.
/// </summary>
public class SdlPointerRulesTests
{
	[Theory]
	[InlineData(SDL_MouseButtonFlags.SDL_BUTTON_LMASK, PointerUpdateKind.LeftButtonPressed, PointerUpdateKind.LeftButtonReleased)]
	[InlineData(SDL_MouseButtonFlags.SDL_BUTTON_MMASK, PointerUpdateKind.MiddleButtonPressed, PointerUpdateKind.MiddleButtonReleased)]
	[InlineData(SDL_MouseButtonFlags.SDL_BUTTON_RMASK, PointerUpdateKind.RightButtonPressed, PointerUpdateKind.RightButtonReleased)]
	[InlineData(SDL_MouseButtonFlags.SDL_BUTTON_X1MASK, PointerUpdateKind.XButton1Pressed, PointerUpdateKind.XButton1Released)]
	[InlineData(SDL_MouseButtonFlags.SDL_BUTTON_X2MASK, PointerUpdateKind.XButton2Pressed, PointerUpdateKind.XButton2Released)]
	public void a_button_has_its_update_kind(SDL_MouseButtonFlags button, PointerUpdateKind pressed, PointerUpdateKind released)
	{
		//Act
		var none = SdlPointer.CreateMouseProperties(0, null);
		var down = SdlPointer.CreateMouseProperties(button, none);
		var held = SdlPointer.CreateMouseProperties(button, down);
		var up = SdlPointer.CreateMouseProperties(0, held);

		//Assert
		down.PointerUpdateKind.Should().Be(pressed);
		down.HasPressedButton.Should().BeTrue();
		held.PointerUpdateKind.Should().Be(PointerUpdateKind.Other);
		up.PointerUpdateKind.Should().Be(released);
		up.HasPressedButton.Should().BeFalse();
	}

	[Fact]
	public void a_second_button_keeps_the_first()
	{
		//Act
		var left = SdlPointer.CreateMouseProperties(SDL_MouseButtonFlags.SDL_BUTTON_LMASK, null);
		var both = SdlPointer.CreateMouseProperties(SDL_MouseButtonFlags.SDL_BUTTON_LMASK | SDL_MouseButtonFlags.SDL_BUTTON_RMASK, left);

		//Assert
		both.IsLeftButtonPressed.Should().BeTrue();
		both.IsRightButtonPressed.Should().BeTrue();
		both.PointerUpdateKind.Should().Be(PointerUpdateKind.RightButtonPressed);
	}

	[Fact]
	public void fractions_of_a_wheel_notch_add_up()
	{
		//Arrange
		var wheel = new SdlWheelAccumulator();
		var total = 0;

		//Act - three notches in 400 steps, each less than one unit.
		for (var i = 0; i < 400; i++)
		{
			total += wheel.Add(3 * 120 / 400.0);
		}

		//Assert
		total.Should().Be(360);
	}

	[Fact]
	public void less_than_half_a_unit_reports_nothing_yet()
	{
		//Arrange
		var wheel = new SdlWheelAccumulator();

		//Act
		var first = wheel.Add(0.4);
		var second = wheel.Add(0.4);

		//Assert
		first.Should().Be(0);
		second.Should().Be(1);
	}

	[Fact]
	public void leaving_the_window_forgets_the_fraction()
	{
		//Arrange
		var wheel = new SdlWheelAccumulator();
		_ = wheel.Add(0.4);

		//Act
		wheel.Reset();
		var delta = wheel.Add(0.4);

		//Assert
		delta.Should().Be(0);
	}

	[Theory]
	[InlineData(CoreCursorType.Arrow, SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT)]
	[InlineData(CoreCursorType.Hand, SDL_SystemCursor.SDL_SYSTEM_CURSOR_POINTER)]
	[InlineData(CoreCursorType.IBeam, SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT)]
	[InlineData(CoreCursorType.SizeNortheastSouthwest, SDL_SystemCursor.SDL_SYSTEM_CURSOR_NESW_RESIZE)]
	[InlineData(CoreCursorType.SizeNorthwestSoutheast, SDL_SystemCursor.SDL_SYSTEM_CURSOR_NWSE_RESIZE)]
	[InlineData(CoreCursorType.Wait, SDL_SystemCursor.SDL_SYSTEM_CURSOR_WAIT)]
	[InlineData(CoreCursorType.Person, SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT)]
	public void a_cursor_type_has_its_system_cursor(CoreCursorType type, SDL_SystemCursor expected)
	{
		//Act
		var cursor = SdlPointer.ToSystemCursor(type);

		//Assert
		cursor.Should().Be(expected);
	}
}
