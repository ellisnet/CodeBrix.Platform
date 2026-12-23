using CodeBrix.Platform.UI.Runtime.Skia.Linux;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the X11 title bar hints: each function is switched separately, and a property that does not mention functions
/// means all of them.
/// </summary>
public class MotifHintsTests
{
	private const nint Resize = 1 << 1;
	private const nint Move = 1 << 2;
	private const nint Close = 1 << 5;

	// What SDL writes for a decorated window: all decorations, nothing about functions.
	private static readonly MotifHints _sdl = new(2, 0, 1, 0, 0);

	[Fact]
	public void switching_on_what_is_on_changes_nothing()
	{
		//Act
		var result = _sdl.WithFunction(MotifHints.FunctionMinimize, enabled: true).WithDecoration(MotifHints.DecorationTitle, shown: true);

		//Assert
		result.Should().Be(_sdl);
	}

	[Fact]
	public void switching_one_function_off_keeps_the_others()
	{
		//Act
		var result = _sdl.WithFunction(MotifHints.FunctionMinimize, enabled: false);

		//Assert
		result.Flags.Should().Be(3);
		result.Functions.Should().Be(Resize | Move | MotifHints.FunctionMaximize | Close);
		result.Decorations.Should().Be(_sdl.Decorations);
	}

	[Fact]
	public void functions_are_switched_separately()
	{
		//Act
		var result = _sdl
			.WithFunction(MotifHints.FunctionMinimize, enabled: false)
			.WithFunction(MotifHints.FunctionMaximize, enabled: false)
			.WithFunction(MotifHints.FunctionMinimize, enabled: true);

		//Assert
		result.Functions.Should().Be(Resize | Move | MotifHints.FunctionMinimize | Close);
	}

	[Fact]
	public void hiding_the_title_bar_and_showing_it_again_brings_it_back()
	{
		//Act
		var hidden = _sdl.WithDecoration(MotifHints.DecorationTitle, shown: false);
		var shown = hidden.WithDecoration(MotifHints.DecorationTitle, shown: true);

		//Assert
		(hidden.Decorations & MotifHints.DecorationTitle).Should().Be(0);
		(hidden.Decorations & 1).Should().Be(0);
		(shown.Decorations & MotifHints.DecorationTitle).Should().Be(MotifHints.DecorationTitle);
	}

	[Fact]
	public void a_missing_property_means_everything_is_on()
	{
		//Act
		var result = default(MotifHints).WithFunction(MotifHints.FunctionMaximize, enabled: false);

		//Assert
		result.Flags.Should().Be(1);
		result.Functions.Should().Be(Resize | Move | MotifHints.FunctionMinimize | Close);
	}
}
