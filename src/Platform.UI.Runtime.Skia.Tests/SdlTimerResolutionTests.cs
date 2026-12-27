using System.Collections.Generic;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences when Windows' 1 ms timer is on: while frames follow each other quickly, and not for an application that is idle.
/// </summary>
public class SdlTimerResolutionTests
{
	private const ulong Period = 16_666_667;
	private const ulong Start = 5_000_000_000;

	private readonly List<bool> _changes = [];

	[Fact]
	public void a_single_frame_leaves_it_off()
	{
		//Arrange
		var resolution = new SdlTimerResolution(_changes.Add);

		//Act
		resolution.OnFrame(Start);
		var next = resolution.Relax(Start);

		//Assert
		_changes.Should().BeEmpty();
		next.Should().BeNull();
	}

	[Fact]
	public void a_blinking_caret_leaves_it_off()
	{
		//Arrange
		var resolution = new SdlTimerResolution(_changes.Add);

		//Act
		for (var i = 0ul; i < 20; i++)
		{
			resolution.OnFrame(Start + (i * 500_000_000));
		}

		//Assert
		_changes.Should().BeEmpty();
	}

	[Theory]
	[InlineData(60)]
	[InlineData(24)]
	[InlineData(15)]
	public void an_animation_turns_it_on_once(int framesPerSecond)
	{
		//Arrange
		var resolution = new SdlTimerResolution(_changes.Add);

		//Act
		for (var i = 0ul; i < 100; i++)
		{
			var now = Start + (i * 1_000_000_000 / (ulong)framesPerSecond);
			resolution.OnFrame(now);
			resolution.Relax(now);
		}

		//Assert
		_changes.Should().Equal(true);
		resolution.IsFine.Should().BeTrue();
	}

	[Fact]
	public void it_goes_off_a_second_after_the_last_movement()
	{
		//Arrange
		var resolution = new SdlTimerResolution(_changes.Add);
		resolution.OnFrame(Start);
		resolution.OnFrame(Start + Period);
		var due = Start + Period + SdlTimerResolution.IdleNs;

		//Act
		var early = resolution.Relax(due - 1);
		var wasFineBefore = resolution.IsFine;
		var onTime = resolution.Relax(due);

		//Assert
		early.Should().Be(due);
		wasFineBefore.Should().BeTrue();
		onTime.Should().BeNull();
		_changes.Should().Equal(true, false);
	}

	[Fact]
	public void it_comes_on_again_for_the_next_movement()
	{
		//Arrange
		var resolution = new SdlTimerResolution(_changes.Add);
		resolution.OnFrame(Start);
		resolution.OnFrame(Start + Period);
		var later = Start + (10 * SdlTimerResolution.IdleNs);
		resolution.Relax(later);

		//Act
		resolution.OnFrame(later);
		resolution.OnFrame(later + Period);

		//Assert
		_changes.Should().Equal(true, false, true);
	}

	[Fact]
	public void it_does_nothing_when_the_timer_is_not_its_to_change()
	{
		//Arrange
		var resolution = new SdlTimerResolution(null);

		//Act
		resolution.OnFrame(Start);
		resolution.OnFrame(Start + Period);
		var next = resolution.Relax(Start + Period);

		//Assert
		resolution.IsFine.Should().BeFalse();
		next.Should().BeNull();
	}
}
