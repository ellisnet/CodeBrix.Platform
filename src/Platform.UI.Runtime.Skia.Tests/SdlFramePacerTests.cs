using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the frame clock: at most one frame per period, at an even rhythm, and at once after a pause.
/// </summary>
public class SdlFramePacerTests
{
	private const ulong Period = 16_666_667;
	private const ulong Start = 5_000_000_000;

	[Fact]
	public void the_first_frame_is_due_at_once()
	{
		//Arrange
		var pacer = new SdlFramePacer();

		//Act
		var isDue = pacer.IsDue(Start);

		//Assert
		isDue.Should().BeTrue();
	}

	[Fact]
	public void the_next_frame_is_due_a_period_later()
	{
		//Arrange
		var pacer = new SdlFramePacer();
		pacer.MarkDrawn(Start, Period);

		//Act
		var early = pacer.IsDue(Start + (Period / 2));
		var onTime = pacer.IsDue(Start + Period);

		//Assert
		early.Should().BeFalse();
		onTime.Should().BeTrue();
	}

	[Fact]
	public void frames_drawn_a_little_late_do_not_slow_the_rhythm()
	{
		//Arrange
		var pacer = new SdlFramePacer();
		pacer.MarkDrawn(Start, Period);

		//Act - every frame starts 2 ms after it was due.
		for (var i = 0; i < 60; i++)
		{
			pacer.MarkDrawn(pacer.NextDueNs + 2_000_000, Period);
		}

		//Assert
		pacer.NextDueNs.Should().Be(Start + (61 * Period));
	}

	[Fact]
	public void after_a_pause_the_rhythm_starts_again()
	{
		//Arrange
		var pacer = new SdlFramePacer();
		pacer.MarkDrawn(Start, Period);
		var later = Start + (100 * Period) + 123;

		//Act
		var isDue = pacer.IsDue(later);
		pacer.MarkDrawn(later, Period);

		//Assert
		isDue.Should().BeTrue();
		pacer.NextDueNs.Should().Be(later + Period);
	}

	[Fact]
	public void a_frame_drawn_before_its_time_does_not_let_the_next_one_wait_for_two_periods()
	{
		//Arrange - a resize draws at once.
		var pacer = new SdlFramePacer();
		pacer.MarkDrawn(Start, Period);

		//Act
		pacer.MarkDrawn(Start + 1_000_000, Period);

		//Assert
		pacer.NextDueNs.Should().Be(Start + 1_000_000 + Period);
	}

	[Theory]
	[InlineData(null, true, 144.0, 60.0, 144.0)]
	[InlineData(null, false, 144.0, 60.0, 60.0)]
	[InlineData(null, true, 0.0, 60.0, 60.0)]
	[InlineData(30, true, 144.0, 60.0, 30.0)]
	[InlineData(null, false, 144.0, 0.0, 60.0)]
	public void the_rate_is_the_applications_then_the_displays_then_the_default(int? requested, bool followDisplay, double display, double standard, double expectedRate)
	{
		//Act
		var period = SdlFramePacer.GetPeriodNs(requested, followDisplay, display, standard);

		//Assert
		period.Should().Be((ulong)System.Math.Round(1_000_000_000 / expectedRate));
	}
}
