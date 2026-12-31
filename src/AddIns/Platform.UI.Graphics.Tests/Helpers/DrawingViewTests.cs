using System;
using System.Reflection;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Imaging;
using CodeBrix.Imaging.Drawing;
using SilverAssertions;
using Xunit;
using Point = Windows.Foundation.Point;
using Size = Windows.Foundation.Size;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>The element that shows a drawing session, painted onto a raster canvas. The clock, the pointer events and the window
/// are the business of the UIReqs scenarios.</summary>
public sealed class DrawingViewTests
{
	// The paint, which the platform calls through the canvas visual.
	private static readonly MethodInfo Paint = typeof(DrawingView).GetMethod("RenderOverride", BindingFlags.NonPublic | BindingFlags.Instance)!;

	/// <summary>A drawing space of 100 by 100 that is red on its left half until second 1, and lime from then on.</summary>
	private static DrawingSession CreateSession()
	{
		var session = new DrawingSession(new DrawingSessionOptions { CalibrationSize = new CodeBrix.Imaging.Size(100, 100), LayerOpacity = 255, ActiveStrokeOpacity = 255 });
		session.AddLayer("shapes", Color.White);
		session.DrawRectangle(0, 0, 50, 100, color: Color.FromRgb(255, 0, 0), filled: true).EndTime = 1;
		session.DrawRectangle(0, 0, 50, 100, color: Color.FromRgb(0, 255, 0), filled: true).StartTime = 1;
		return session;
	}

	private static GfxBitmap PaintOver(DrawingView view, int width, int height, GfxColor behind)
	{
		var bitmap = new GfxBitmap(width, height);
		using var canvas = new GfxCanvas(bitmap);
		canvas.Clear(behind);
		Paint.Invoke(view, [canvas, new Size(width, height)]);
		canvas.TotalMatrix.IsIdentity.Should().BeTrue();
		return bitmap;
	}

	[Fact]
	public void its_defaults_are_the_documented_ones()
	{
		//Act
		var view = new DrawingView();

		//Assert
		view.Session.Should().BeNull();
		view.IsPlaying.Should().BeFalse();
		view.Time.Should().Be(0);
		view.PlaybackRate.Should().Be(1.0);
		view.IsInputEnabled.Should().BeTrue();
	}

	[Fact]
	public void a_session_is_fitted_into_the_element_over_what_is_behind_it()
	{
		//Arrange
		using var session = CreateSession();
		var view = new DrawingView { Session = session };

		//Act: a square drawing in a wide element is in the middle.
		using var picture = PaintOver(view, 200, 100, GfxColors.Blue);

		//Assert
		picture.GetPixel(25, 50).Should().Be(GfxColors.Blue);
		picture.GetPixel(75, 50).Should().Be(GfxColors.Red);
		picture.GetPixel(125, 50).Should().Be(GfxColors.Blue);
	}

	[Fact]
	public void the_sessions_clear_colour_fills_the_element()
	{
		//Arrange
		using var session = CreateSession();
		session.SurfaceClearColor = Color.FromRgb(0, 255, 255);
		var view = new DrawingView { Session = session };

		//Act
		using var picture = PaintOver(view, 200, 100, GfxColors.Blue);

		//Assert
		picture.GetPixel(5, 50).Should().Be(GfxColors.Cyan);
		picture.GetPixel(75, 50).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void without_a_session_or_with_a_disposed_one_nothing_is_drawn()
	{
		//Arrange
		var session = CreateSession();
		var view = new DrawingView();
		using var without = PaintOver(view, 20, 20, GfxColors.Blue);

		//Act
		view.Session = session;
		session.Dispose();
		using var disposed = PaintOver(view, 20, 20, GfxColors.Blue);
		view.Advance(1);
		view.Session = null;

		//Assert
		without.GetPixel(5, 10).Should().Be(GfxColors.Blue);
		disposed.GetPixel(5, 10).Should().Be(GfxColors.Blue);
	}

	[Fact]
	public void its_time_is_the_sessions_time()
	{
		//Arrange
		using var session = CreateSession();
		session.Time = 0.25;

		//Act
		var view = new DrawingView { Session = session };
		var taken = view.Time;
		view.Time = 2;
		var given = session.Time;
		session.Time = 0.5;

		//Assert
		(taken, given, view.Time).Should().Be((0.25, 2.0, 0.5));
	}

	[Fact]
	public void the_picture_is_the_one_of_its_time()
	{
		//Arrange
		using var session = CreateSession();
		var view = new DrawingView { Session = session, Time = 1.5 };

		//Act
		using var picture = PaintOver(view, 100, 100, GfxColors.Blue);

		//Assert
		picture.GetPixel(25, 50).Should().Be(GfxColors.Lime);
	}

	[Fact]
	public void the_clock_moves_the_time_at_the_playback_rate()
	{
		//Arrange
		using var session = CreateSession();
		var view = new DrawingView { Session = session, Time = 1 };

		//Act
		view.Advance(0.5);
		var normal = session.Time;
		view.PlaybackRate = -2;
		view.Advance(0.5);

		//Assert
		normal.Should().Be(1.5);
		session.Time.Should().Be(0.5);
	}

	[Theory]
	[InlineData(double.NaN)]
	[InlineData(double.PositiveInfinity)]
	public void a_time_or_a_rate_that_is_not_finite_is_refused_and_the_old_one_stays(double value)
	{
		//Arrange
		using var session = CreateSession();
		var view = new DrawingView { Session = session, Time = 1, PlaybackRate = 3 };

		//Assert
		Record.Exception(() => view.Time = value).Should().BeOfType<ArgumentOutOfRangeException>();
		Record.Exception(() => view.PlaybackRate = value).Should().BeOfType<ArgumentOutOfRangeException>();
		(view.Time, session.Time, view.PlaybackRate).Should().Be((1.0, 1.0, 3.0));
	}

	[Fact]
	public void a_session_that_was_replaced_is_not_listened_to()
	{
		//Arrange
		using var first = CreateSession();
		using var second = CreateSession();
		var view = new DrawingView { Session = first };

		//Act
		view.Session = second;
		first.Time = 7;

		//Assert
		view.Time.Should().Be(0);
	}

	[Fact]
	public void a_session_without_a_layer_or_a_view_without_input_takes_no_stroke()
	{
		//Arrange
		using var empty = new DrawingSession();
		using var session = CreateSession();
		var view = new DrawingView { Session = empty };
		using var _ = PaintOver(view, 100, 100, GfxColors.Blue);

		//Act
		var onEmpty = view.Press(1, new Point(10, 10));
		view.Session = session;
		view.IsInputEnabled = false;
		var withoutInput = view.Press(1, new Point(10, 10));

		//Assert
		(onEmpty, withoutInput).Should().Be((false, false));
		view.Move(1, new Point(20, 20)).Should().BeFalse();
		view.EndStroke(1, keepStroke: true).Should().BeFalse();
	}
}
