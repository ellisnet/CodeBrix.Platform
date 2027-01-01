using System;
using System.Collections.Generic;
using System.Linq;
using CodeBrix.Platform.UI.Graphics.Internal;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>
/// The PagePaced driver of the frame scheduler, with a page drawn by hand, a hand-run timer and a hand-set clock (1 tick =
/// 1 microsecond): one frame per frame of the page, which frames of the page a limit leaves out, and that the page is
/// asked for frames only while the driver needs them.
/// </summary>
public class WebGpuPagePacedSchedulerTests
{
	private readonly FakeFrameTimer _timer = new();
	private readonly FakePageFrames _page = new();
	private readonly Queue<WebGpuFrameOutcome> _outcomes = new();
	private long _now = 1_000_000;
	private int _frames;
	private Action? _duringFrame;

	private WebGpuFrameScheduler Create(double targetFrameRate = 0) =>
		new(_timer, RunFrame, () => _now, 1_000_000, _page) { Driver = WebGpuFrameDriver.PagePaced, TargetFrameRate = targetFrameRate };

	private WebGpuFrameOutcome RunFrame()
	{
		_frames++;
		_duringFrame?.Invoke();
		return _outcomes.Count > 0 ? _outcomes.Dequeue() : WebGpuFrameOutcome.Rendered;
	}

	// A running view: attached, its first frame rendered.
	private WebGpuFrameScheduler Running(double targetFrameRate = 0)
	{
		var scheduler = Create(targetFrameRate);
		scheduler.Attach();
		_timer.RunPosted();
		return scheduler;
	}

	// One frame of the page after some time, and what the scheduler queued behind it.
	private bool DrawPage(long after = 16_667)
	{
		_now += after;
		_page.Draw();
		return _timer.RunPosted() > 0;
	}

	// The distances between the pictures of a page that draws at a rate, in frames of the page, once the start is over.
	private int[] Distances(double targetFrameRate, double pageRate, int pageFrames, Func<int, long>? jitter = null)
	{
		Running(targetFrameRate);
		var start = _now;
		var rendered = new List<int>();
		for (var i = 1; i <= pageFrames; i++)
		{
			_now = start + (long)(i * 1_000_000.0 / pageRate) + (jitter?.Invoke(i) ?? 0);
			_page.IsRequested.Should().BeTrue();
			_page.Draw();
			if (_timer.RunPosted() > 0)
			{
				rendered.Add(i);
			}
		}

		rendered = rendered.Where(i => i > 20).ToList();
		return rendered.Zip(rendered.Skip(1), (a, b) => b - a).ToArray();
	}

	[Fact]
	public void it_starts_on_attach_and_asks_the_page_for_a_frame()
	{
		//Arrange
		var scheduler = Create();
		var followedBefore = _page.IsFollowed;

		//Act
		scheduler.Attach();
		_timer.RunPosted();

		//Assert
		followedBefore.Should().BeFalse();
		_frames.Should().Be(1);
		_page.IsFollowed.Should().BeTrue();
		_page.IsRequested.Should().BeTrue();
		_timer.ScheduleCalls.Should().Be(0); // it has no clock of its own
	}

	[Fact]
	public void each_frame_of_the_page_makes_one_frame_and_asks_for_the_next()
	{
		//Arrange
		var scheduler = Running();

		//Act
		var ran = Enumerable.Range(0, 100).Count(_ => _page.IsRequested && DrawPage());

		//Assert
		ran.Should().Be(100);
		scheduler.FramesRendered.Should().Be(101);
		_timer.ScheduleCalls.Should().Be(0);
	}

	[Fact]
	public void nothing_is_rendered_while_the_page_is_in_the_middle_of_its_frame()
	{
		//Arrange
		Running();

		//Act
		_page.Draw();

		//Assert
		_frames.Should().Be(1);
		_timer.PostedCount.Should().Be(1);
	}

	[Fact]
	public void the_page_records_right_after_each_frame_that_was_rendered_and_after_no_other()
	{
		//Arrange
		Running(30);
		_outcomes.Enqueue(WebGpuFrameOutcome.NotReady);

		//Act
		var afterTheFirst = _page.RecordCalls;
		var leftOut = DrawPage();
		var afterLeavingOne = _page.RecordCalls;
		var notReady = DrawPage();
		var afterNotReady = _page.RecordCalls;
		_timer.RunTimed();

		//Assert
		leftOut.Should().BeFalse();
		notReady.Should().BeTrue();
		new[] { afterTheFirst, afterLeavingOne, afterNotReady, _page.RecordCalls }.Should().Equal(1, 1, 1, 2);
	}

	[Fact]
	public void frames_of_the_page_that_arrive_before_the_tick_has_run_add_nothing()
	{
		//Arrange
		Running();

		//Act
		for (var i = 0; i < 5; i++)
		{
			_now += 16_667;
			_page.Draw();
		}

		//Assert
		_timer.RunPosted().Should().Be(1);
		_timer.PostedCount.Should().Be(0);
		_frames.Should().Be(2);
	}

	[Fact]
	public void a_frame_that_takes_longer_than_one_of_the_page_never_makes_a_backlog()
	{
		//Arrange
		Running();
		_duringFrame = () => _now += 100_000;

		//Act
		DrawPage();
		var posted = _timer.PostedCount;
		_duringFrame = null;
		var next = DrawPage(1_000);

		//Assert
		posted.Should().Be(0); // the next one waits for the page
		next.Should().BeTrue();
		_frames.Should().Be(3);
	}

	[Theory]
	[InlineData(60.0, 60.0, 1)]
	[InlineData(60.0, 60.1, 1)] // a page that is a little faster than it says
	[InlineData(60.0, 59.94, 1)]
	[InlineData(30.0, 60.0, 2)]
	[InlineData(30.0, 60.1, 2)]
	[InlineData(30.0, 59.94, 2)]
	[InlineData(20.0, 60.0, 3)]
	[InlineData(60.0, 120.0, 2)]
	[InlineData(75.0, 60.0, 1)]
	[InlineData(0.0, 144.0, 1)]
	public void a_limit_that_divides_the_rate_of_the_page_is_even(double limit, double pageRate, int expected)
	{
		//Act: a page that is up to 2 ms late, now and then.
		var distances = Distances(limit, pageRate, 20_000, i => i % 7 == 0 ? 2_000 : i % 5 * 100);

		//Assert
		distances.Should().OnlyContain(d => d == expected);
	}

	[Theory]
	[InlineData(60.0, 75.0)]
	[InlineData(60.0, 144.0)]
	[InlineData(45.0, 60.0)]
	[InlineData(50.0, 60.0)]
	[InlineData(24.0, 60.0)]
	public void any_other_limit_is_kept_on_average_with_two_distances(double limit, double pageRate)
	{
		//Act
		var distances = Distances(limit, pageRate, 20_000);

		//Assert
		var ideal = pageRate / limit;
		distances.Average().Should().BeApproximately(ideal, 0.02 * ideal);
		distances.Should().OnlyContain(d => d == Math.Floor(ideal) || d == Math.Ceiling(ideal));
	}

	[Fact]
	public void missed_frames_of_the_page_are_not_caught_up()
	{
		//Arrange
		Running(30);
		for (var i = 0; i < 20; i++)
		{
			DrawPage();
		}

		//Act: until it has just rendered, then half a second without a frame of the page.
		while (!DrawPage())
		{
		}

		var afterTheGap = DrawPage(500_000);
		var next = new[] { DrawPage(), DrawPage(), DrawPage(), DrawPage() };

		//Assert
		afterTheGap.Should().BeTrue();
		next.Should().Equal(false, true, false, true);
	}

	[Fact]
	public void a_frame_of_the_page_that_is_left_out_still_asks_for_the_next()
	{
		//Arrange
		Running(30);

		//Act
		var ran = DrawPage();

		//Assert
		ran.Should().BeFalse();
		_page.IsRequested.Should().BeTrue();
	}

	[Fact]
	public void pausing_lets_the_page_rest_and_resuming_starts_again()
	{
		//Arrange
		var scheduler = Running();
		DrawPage();

		//Act
		scheduler.IsPaused = true;
		var followedWhilePaused = _page.IsFollowed;
		var ranWhilePaused = DrawPage();
		var requestedWhilePaused = _page.IsRequested;
		scheduler.IsPaused = false;
		_timer.RunPosted();

		//Assert
		followedWhilePaused.Should().BeFalse();
		ranWhilePaused.Should().BeFalse();
		requestedWhilePaused.Should().BeFalse();
		_frames.Should().Be(3);
		_page.IsFollowed.Should().BeTrue();
		_page.IsRequested.Should().BeTrue();
	}

	[Fact]
	public void detaching_lets_the_page_rest_and_attaching_follows_it_again()
	{
		//Arrange
		var scheduler = Running();
		_page.Draw(); // one tick queued

		//Act
		scheduler.Detach();
		_timer.RunPosted();
		var followed = _page.IsFollowed;
		var frames = _frames;
		scheduler.Attach();
		_timer.RunPosted();

		//Assert
		followed.Should().BeFalse();
		frames.Should().Be(1);
		_frames.Should().Be(2);
		_page.StartCalls.Should().Be(2);
	}

	[Theory]
	[InlineData(WebGpuFrameDriver.Continuous)]
	[InlineData(WebGpuFrameDriver.OnDemand)]
	[InlineData(WebGpuFrameDriver.Manual)]
	public void the_other_drivers_never_touch_the_page(WebGpuFrameDriver driver)
	{
		//Arrange
		var scheduler = Running();
		_page.Draw();

		//Act
		scheduler.Driver = driver;
		var followed = _page.IsFollowed;
		_page.Draw();
		_timer.RunPosted();
		scheduler.Invalidate();
		_timer.RunPosted();

		//Assert
		followed.Should().BeFalse();
		_page.IsFollowed.Should().BeFalse();
		_page.IsRequested.Should().BeFalse();
	}

	[Fact]
	public void switching_from_continuous_starts_at_once()
	{
		//Arrange
		var scheduler = Create();
		scheduler.Driver = WebGpuFrameDriver.Continuous;
		scheduler.TargetFrameRate = 60;
		scheduler.Attach();
		_timer.RunPosted();

		//Act
		scheduler.Driver = WebGpuFrameDriver.PagePaced;
		_timer.RunPosted();

		//Assert
		_frames.Should().Be(2);
		_timer.PendingDelay.Should().BeNull();
		_page.IsRequested.Should().BeTrue();
	}

	[Fact]
	public void a_frame_that_is_not_ready_waits_without_asking_the_page_for_anything()
	{
		//Arrange
		var scheduler = Create();
		_outcomes.Enqueue(WebGpuFrameOutcome.NotReady);
		scheduler.Attach();

		//Act
		_timer.RunPosted();
		var delay = _timer.PendingDelay;
		var requested = _page.IsRequested;
		var ranBeforeTheRetry = DrawPage(); // something else in the page moves
		_timer.RunTimed();

		//Assert
		delay.Should().Be(WebGpuFrameScheduler.NotReadyRetry);
		requested.Should().BeFalse();
		ranBeforeTheRetry.Should().BeFalse();
		scheduler.FramesRendered.Should().Be(1);
		_page.IsRequested.Should().BeTrue();
	}

	[Fact]
	public void an_unavailable_frame_lets_the_page_rest_until_the_next_attach()
	{
		//Arrange
		var scheduler = Create();
		_outcomes.Enqueue(WebGpuFrameOutcome.Unavailable);
		scheduler.Attach();

		//Act
		_timer.RunPosted();
		var followed = _page.IsFollowed;
		scheduler.Attach();
		_timer.RunPosted();

		//Assert
		followed.Should().BeFalse();
		_page.IsFollowed.Should().BeTrue();
		_frames.Should().Be(2);
	}

	[Fact]
	public void a_render_handler_that_pauses_is_obeyed()
	{
		//Arrange
		var scheduler = Running();
		DrawPage();
		_duringFrame = () => scheduler.IsPaused = true;

		//Act
		DrawPage();

		//Assert
		_page.IsFollowed.Should().BeFalse();
		_page.IsRequested.Should().BeFalse();
		scheduler.IsTickPending.Should().BeFalse();
	}

	[Fact]
	public void without_a_page_it_renders_nothing()
	{
		//Arrange
		var scheduler = new WebGpuFrameScheduler(_timer, RunFrame, () => _now, 1_000_000) { Driver = WebGpuFrameDriver.PagePaced };

		//Act
		scheduler.Attach();
		_timer.RunPosted();

		//Assert
		_frames.Should().Be(0);
	}
}
