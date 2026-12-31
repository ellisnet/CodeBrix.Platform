using System;
using System.Numerics;
using CodeBrix.GraphicsCore.Graphics3D;
using Microsoft.UI.Xaml.Controls;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>What the pointer does to the camera. The events themselves are the business of the UIReqs scenarios.</summary>
public sealed class OrbitInputTests
{
	private readonly OrbitController _controller = new();
	private readonly OrbitInput _input;
	private int _changes;

	public OrbitInputTests()
	{
		_controller.SetAutoOrbit(false);
		_input = new OrbitInput(new Grid(), _controller);
		_input.Changed += (_, _) => _changes++;
	}

	[Fact]
	public void it_holds_what_it_was_given_and_is_enabled()
	{
		//Assert
		_input.IsEnabled.Should().BeTrue();
		_input.Controller.Should().BeSameAs(_controller);
		_input.Element.Should().BeOfType<Grid>();
		Record.Exception(() => new OrbitInput(null!, _controller)).Should().BeOfType<ArgumentNullException>();
		Record.Exception(() => new OrbitInput(new Grid(), null!)).Should().BeOfType<ArgumentNullException>();
	}

	[Fact]
	public void a_drag_turns_the_camera_and_a_pointer_that_passes_over_does_not()
	{
		//Arrange
		var (yaw, pitch) = (_controller.Orbit.Yaw, _controller.Orbit.Pitch);

		//Act
		var hover = _input.Move(1, new Vector2(50, 50), OrbitDragMode.Orbit) || _input.Move(1, new Vector2(90, 50), OrbitDragMode.Orbit);
		var yawAfterHover = _controller.Orbit.Yaw;
		_input.Press(1, new Vector2(10, 10));
		var drag = _input.Move(1, new Vector2(20, 15), OrbitDragMode.Orbit);
		var release = _input.Release(1);
		var after = _input.Move(1, new Vector2(80, 80), OrbitDragMode.Orbit);

		//Assert
		(hover, drag, release, after).Should().Be((false, true, true, false));
		yawAfterHover.Should().Be(yaw);
		_controller.Orbit.Yaw.Should().BeApproximately(yaw - 10 * _controller.YawPerPixel, 1e-5f);
		_controller.Orbit.Pitch.Should().BeApproximately(pitch + 5 * _controller.PitchPerPixel, 1e-5f);
		_changes.Should().Be(1);
	}

	[Fact]
	public void a_panning_drag_moves_the_target()
	{
		//Act
		_input.Press(1, Vector2.Zero);
		_input.Move(1, new Vector2(30, 0), OrbitDragMode.Pan);

		//Assert
		_controller.Orbit.Target.X.Should().BeLessThan(0);
	}

	[Fact]
	public void two_fingers_zoom()
	{
		//Arrange
		var distance = _controller.Orbit.Distance;

		//Act: apart to twice the spread.
		_input.Press(1, new Vector2(0, 0));
		_input.Press(2, new Vector2(100, 0));
		_input.Move(2, new Vector2(200, 0), OrbitDragMode.Orbit);

		//Assert
		_controller.Orbit.Distance.Should().BeApproximately(distance / 2, 1e-4f);
		_controller.PressedPointerCount.Should().Be(2);
	}

	[Fact]
	public void a_notch_of_the_wheel_is_a_step_of_the_controller_and_parts_of_it_add_up()
	{
		//Arrange
		var distance = _controller.Orbit.Distance;

		//Act: away from the user zooms in.
		_input.Wheel(120);
		var oneNotch = _controller.Orbit.Distance;
		_controller.Orbit.Distance = distance;
		for (var i = 0; i < 8; i++)
		{
			_input.Wheel(15);
		}

		var eighths = _controller.Orbit.Distance;
		_controller.Orbit.Distance = distance;
		_input.Wheel(-120);

		//Assert
		oneNotch.Should().BeApproximately(distance * _controller.WheelZoomIn, 1e-4f);
		eighths.Should().BeApproximately(oneNotch, 1e-3f);
		_controller.Orbit.Distance.Should().BeApproximately(distance * _controller.WheelZoomOut, 1e-4f);
		_input.Wheel(0).Should().BeFalse();
	}

	[Fact]
	public void switched_off_it_ends_the_drag_and_does_nothing()
	{
		//Arrange
		_input.Press(1, Vector2.Zero);
		var orbit = (_controller.Orbit.Yaw, _controller.Orbit.Distance);

		//Act
		_input.IsEnabled = false;
		var pressed = _controller.PressedPointerCount;
		_input.Press(2, Vector2.Zero);
		_input.Move(1, new Vector2(40, 0), OrbitDragMode.Orbit);
		_input.Move(2, new Vector2(40, 0), OrbitDragMode.Orbit);
		_input.Wheel(120);

		//Assert
		pressed.Should().Be(0);
		(_controller.Orbit.Yaw, _controller.Orbit.Distance).Should().Be(orbit);
		_changes.Should().Be(0);
	}

	[Fact]
	public void disposed_it_lets_go_and_may_be_disposed_again()
	{
		//Arrange
		_input.Press(1, Vector2.Zero);

		//Act
		_input.Dispose();
		_input.Dispose();

		//Assert
		_controller.PressedPointerCount.Should().Be(0);
	}
}
