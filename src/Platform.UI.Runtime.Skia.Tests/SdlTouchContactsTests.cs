using System.Collections.Generic;
using System.Linq;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using SilverAssertions;
using Windows.Foundation;
using Windows.UI.Input;
using Xunit;
using static CodeBrix.Sdl3.SDL_EventType;
using static CodeBrix.Platform.UI.Runtime.Skia.Sdl.SdlPointerAction;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences how SDL's finger events become the framework's pointer events. No touch screen is involved.
/// </summary>
public class SdlTouchContactsTests
{
	private static readonly Size _window = new(200, 100);

	private readonly SdlPointerIds _ids = new();
	private readonly SdlTouchContacts _contacts;

	public SdlTouchContactsTests() => _contacts = new(_ids);

	[Fact]
	public void a_finger_enters_and_presses_then_releases_and_exits()
	{
		//Act
		var down = Send(SDL_EVENT_FINGER_DOWN, 0.5f, 0.25f);
		var move = Send(SDL_EVENT_FINGER_MOTION, 0.6f, 0.25f);
		var up = Send(SDL_EVENT_FINGER_UP, 0.9f, 0.9f);

		//Assert - without the Exited the framework never lets go of captures.
		Actions(down).Should().Equal(Entered, Pressed);
		Actions(move).Should().Equal(Moved);
		Actions(up).Should().Equal(Released, Exited);
		down.Concat(move).Should().OnlyContain(step => step.IsInContact && step.Properties.IsLeftButtonPressed);
		up.Should().OnlyContain(step => !step.IsInContact && !step.Properties.IsLeftButtonPressed);
		down[1].Properties.PointerUpdateKind.Should().Be(PointerUpdateKind.LeftButtonPressed);
		up[0].Properties.PointerUpdateKind.Should().Be(PointerUpdateKind.LeftButtonReleased);
		_contacts.IsEmpty.Should().BeTrue();
	}

	[Fact]
	public void positions_are_fractions_of_the_window_and_a_release_is_where_the_finger_was()
	{
		//Act
		var down = Send(SDL_EVENT_FINGER_DOWN, 0.5f, 0.25f);
		var up = Send(SDL_EVENT_FINGER_UP, 0, 0);

		//Assert
		down[0].Position.Should().Be(new Point(100, 25));
		up[0].Position.Should().Be(new Point(100, 25));
	}

	[Fact]
	public void a_cancelled_touch_has_no_exit()
	{
		//Arrange
		Send(SDL_EVENT_FINGER_DOWN);

		//Act
		var cancelled = Send(SDL_EVENT_FINGER_CANCELED);

		//Assert
		Actions(cancelled).Should().Equal(Cancelled);
		cancelled[0].IsInContact.Should().BeFalse();
		_contacts.IsEmpty.Should().BeTrue();
	}

	[Fact]
	public void every_finger_is_a_pointer_of_its_own_and_none_is_the_mouse()
	{
		//Act
		var first = Send(SDL_EVENT_FINGER_DOWN, finger: 10)[0];
		var second = Send(SDL_EVENT_FINGER_DOWN, finger: 11)[0];
		Send(SDL_EVENT_FINGER_UP, finger: 10);
		var third = Send(SDL_EVENT_FINGER_DOWN, finger: 12)[0];

		//Assert
		first.PointerId.Should().Be(2);
		second.PointerId.Should().Be(3);
		third.PointerId.Should().Be(2, "the first finger gave its id back");
		first.Properties.IsPrimary.Should().BeTrue();
		second.Properties.IsPrimary.Should().BeFalse();
	}

	[Fact]
	public void fingers_on_two_windows_have_different_ids()
	{
		//Arrange
		var other = new SdlTouchContacts(_ids);
		var e = Event(SDL_EVENT_FINGER_DOWN, 0, 0, 1);

		//Act
		var here = _contacts.Process(e, _window)[0];
		var there = other.Process(e, _window)[0];

		//Assert
		there.PointerId.Should().NotBe(here.PointerId);
	}

	[Fact]
	public void a_touch_screen_that_disappears_ends_its_contacts()
	{
		//Arrange
		Send(SDL_EVENT_FINGER_DOWN, finger: 10);
		Send(SDL_EVENT_FINGER_DOWN, finger: 11);

		//Act
		var kept = _contacts.EndOfMissingDevices(_ => true);
		var ended = _contacts.EndOfMissingDevices(_ => false);

		//Assert
		kept.Should().BeEmpty();
		Actions(ended).Should().Equal(Cancelled, Cancelled);
		_contacts.IsEmpty.Should().BeTrue();
	}

	[Fact]
	public void a_finger_that_comes_down_twice_was_lost_in_between()
	{
		//Arrange
		Send(SDL_EVENT_FINGER_DOWN);

		//Act
		var steps = Send(SDL_EVENT_FINGER_DOWN);

		//Assert
		Actions(steps).Should().Equal(Cancelled, Entered, Pressed);
	}

	[Fact]
	public void a_finger_that_never_came_down_does_nothing()
	{
		//Act - a trackpad's fingers, whose touch down the host ignores.
		var steps = Send(SDL_EVENT_FINGER_MOTION).Concat(Send(SDL_EVENT_FINGER_UP));

		//Assert
		steps.Should().BeEmpty();
	}

	private static IEnumerable<SdlPointerAction> Actions(IEnumerable<SdlPointerStep> steps) => steps.Select(step => step.Action);

	private IReadOnlyList<SdlPointerStep> Send(SDL_EventType type, float x = 0, float y = 0, ulong finger = 1)
		=> _contacts.Process(Event(type, x, y, finger), _window);

	private static SDL_TouchFingerEvent Event(SDL_EventType type, float x, float y, ulong finger)
		=> new() { type = type, touchID = (SDL_TouchID)5, fingerID = (SDL_FingerID)finger, x = x, y = y };
}
