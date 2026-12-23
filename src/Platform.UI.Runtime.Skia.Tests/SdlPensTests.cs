using System.Collections.Generic;
using System.Linq;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using SilverAssertions;
using Windows.Foundation;
using Windows.UI.Input;
using Xunit;
using static CodeBrix.Sdl3.SDL_EventType;
using static CodeBrix.Sdl3.SDL_PenInputFlags;
using static CodeBrix.Platform.UI.Runtime.Skia.Sdl.SdlPointerAction;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences how SDL's pen events become the framework's pointer events. No pen is involved.
/// </summary>
public class SdlPensTests
{
	private readonly SdlPens _pens = new(new SdlPointerIds());

	[Fact]
	public void a_pen_in_range_hovers_and_is_not_pressed()
	{
		//Act
		var near = Proximity(isNear: true);
		var motion = Motion(10, 20);

		//Assert - coming into range has no position, so the pen enters with its first movement.
		near.Should().BeEmpty();
		Actions(motion).Should().Equal(Entered, Moved);
		motion[1].Position.Should().Be(new Point(5, 10));
		motion.Should().OnlyContain(step => !step.IsInContact && !step.Properties.IsLeftButtonPressed && step.Properties.IsInRange);
	}

	[Fact]
	public void the_tip_presses_and_releases()
	{
		//Arrange
		Motion(10, 20);

		//Act
		var down = Touch(isDown: true);
		var up = Touch(isDown: false);

		//Assert
		Actions(down).Should().Equal(Pressed);
		down[0].IsInContact.Should().BeTrue();
		down[0].Properties.PointerUpdateKind.Should().Be(PointerUpdateKind.LeftButtonPressed);
		Actions(up).Should().Equal(Released);
		up[0].IsInContact.Should().BeFalse();
		up[0].Properties.PointerUpdateKind.Should().Be(PointerUpdateKind.LeftButtonReleased);
	}

	[Fact]
	public void a_pen_that_touches_first_enters_first()
	{
		//Act
		var down = Touch(isDown: true);

		//Assert
		Actions(down).Should().Equal(Entered, Pressed);
		down[1].Properties.PointerUpdateKind.Should().Be(PointerUpdateKind.LeftButtonPressed);
	}

	[Fact]
	public void pressure_and_tilt_come_with_the_position()
	{
		//Arrange
		Touch(isDown: true);

		//Act
		var tilt = Axis(SDL_PenAxis.SDL_PEN_AXIS_XTILT, -30).Concat(Axis(SDL_PenAxis.SDL_PEN_AXIS_YTILT, 12));
		var pressure = Axis(SDL_PenAxis.SDL_PEN_AXIS_PRESSURE, 0.75f);

		//Assert
		tilt.Should().BeEmpty("it comes with the next event");
		Actions(pressure).Should().Equal(Moved);
		pressure[0].Properties.Pressure.Should().Be(0.75f);
		pressure[0].Properties.XTilt.Should().Be(-30);
		pressure[0].Properties.YTilt.Should().Be(12);
	}

	[Fact]
	public void the_barrel_button_and_the_eraser_are_told()
	{
		//Act
		var button = Motion(0, 0, SDL_PEN_INPUT_BUTTON_1);
		var eraser = Motion(1, 0, SDL_PEN_INPUT_ERASER_TIP);

		//Assert
		button[^1].Properties.IsBarrelButtonPressed.Should().BeTrue();
		button[^1].Properties.IsEraser.Should().BeFalse();
		eraser[^1].Properties.IsEraser.Should().BeTrue();
	}

	[Fact]
	public void a_pen_that_goes_away_exits()
	{
		//Arrange
		Motion(10, 20);

		//Act
		var steps = Proximity(isNear: false);

		//Assert
		Actions(steps).Should().Equal(Exited);
		steps[0].Properties.IsInRange.Should().BeFalse();
	}

	[Fact]
	public void a_pen_that_goes_away_while_it_is_down_is_cancelled()
	{
		//Arrange
		Touch(isDown: true);

		//Act
		var steps = Proximity(isNear: false);

		//Assert
		Actions(steps).Should().Equal(Cancelled);
		steps[0].IsInContact.Should().BeFalse();
	}

	private static IEnumerable<SdlPointerAction> Actions(IEnumerable<SdlPointerStep> steps) => steps.Select(step => step.Action);

	private IReadOnlyList<SdlPointerStep> Proximity(bool isNear)
	{
		SDL_Event e = default;
		e.pproximity.type = isNear ? SDL_EVENT_PEN_PROXIMITY_IN : SDL_EVENT_PEN_PROXIMITY_OUT;
		e.pproximity.which = (SDL_PenID)1;
		return Send(e);
	}

	private IReadOnlyList<SdlPointerStep> Motion(float x, float y, SDL_PenInputFlags state = 0)
	{
		SDL_Event e = default;
		e.pmotion.type = SDL_EVENT_PEN_MOTION;
		e.pmotion.which = (SDL_PenID)1;
		e.pmotion.pen_state = state;
		e.pmotion.x = x;
		e.pmotion.y = y;
		return Send(e);
	}

	private IReadOnlyList<SdlPointerStep> Touch(bool isDown)
	{
		SDL_Event e = default;
		e.ptouch.type = isDown ? SDL_EVENT_PEN_DOWN : SDL_EVENT_PEN_UP;
		e.ptouch.which = (SDL_PenID)1;
		e.ptouch.pen_state = isDown ? SDL_PEN_INPUT_DOWN : 0;
		return Send(e);
	}

	private IReadOnlyList<SdlPointerStep> Axis(SDL_PenAxis axis, float value)
	{
		SDL_Event e = default;
		e.paxis.type = SDL_EVENT_PEN_AXIS;
		e.paxis.which = (SDL_PenID)1;
		e.paxis.pen_state = SDL_PEN_INPUT_DOWN;
		e.paxis.axis = axis;
		e.paxis.value = value;
		return Send(e);
	}

	private IReadOnlyList<SdlPointerStep> Send(in SDL_Event e) => _pens.Process(e, new SdlUnits(2, 1).WindowToEffective);
}
