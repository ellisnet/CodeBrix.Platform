using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using SilverAssertions;
using Windows.Foundation;
using Windows.Graphics;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the unit rule: SDL's window coordinates are raw pixels on some systems and effective pixels on others, and one
/// formula with the scale and the density covers both.
/// </summary>
public class SdlUnitsTests
{
	// X11 and Windows: a coordinate is a raw pixel.
	private static readonly SdlUnits _rawCoordinates = SdlUnits.Create(null, displayScale: 1.5, density: 1);

	// Wayland and macOS: a coordinate is an effective pixel.
	private static readonly SdlUnits _effectiveCoordinates = SdlUnits.Create(null, displayScale: 1.5, density: 1.5);

	[Fact]
	public void a_pointer_position_is_in_effective_pixels_on_every_system()
	{
		//Act
		var fromRaw = _rawCoordinates.WindowToEffective(300, 150);
		var fromEffective = _effectiveCoordinates.WindowToEffective(200, 100);

		//Assert
		fromRaw.Should().Be(new Point(200, 100));
		fromEffective.Should().Be(new Point(200, 100));
	}

	[Fact]
	public void a_size_in_effective_pixels_becomes_the_same_window_on_every_system()
	{
		//Act
		var raw = _rawCoordinates.EffectiveToWindow(new Size(1024, 640));
		var effective = _effectiveCoordinates.EffectiveToWindow(new Size(1024, 640));

		//Assert - 1536 x 960 raw pixels both times.
		raw.Should().Be(new SizeInt32(1536, 960));
		effective.Should().Be(new SizeInt32(1024, 640));
	}

	[Fact]
	public void a_size_in_raw_pixels_becomes_the_same_window_on_every_system()
	{
		//Act
		var raw = _rawCoordinates.RawToWindow(new SizeInt32(1536, 960));
		var effective = _effectiveCoordinates.RawToWindow(new SizeInt32(1536, 960));

		//Assert
		raw.Should().Be(new SizeInt32(1536, 960));
		effective.Should().Be(new SizeInt32(1024, 640));
	}

	[Fact]
	public void bounds_are_the_client_pixels_divided_by_the_scale()
	{
		//Act
		var bounds = _rawCoordinates.RawToEffective(new SizeInt32(1536, 960));

		//Assert
		bounds.Should().Be(new Size(1024, 640));
	}

	[Fact]
	public void a_size_never_disappears()
	{
		//Act
		var fromRaw = _effectiveCoordinates.RawToWindow(new SizeInt32(0, -3));
		var fromEffective = _rawCoordinates.EffectiveToWindow(new Size(0, 0.1));

		//Assert
		fromRaw.Should().Be(new SizeInt32(1, 1));
		fromEffective.Should().Be(new SizeInt32(1, 1));
	}

	[Fact]
	public void a_position_may_be_negative()
	{
		//Act
		var raw = _effectiveCoordinates.WindowToRaw(-100);
		var window = _effectiveCoordinates.RawToWindow(-150.0);

		//Assert
		raw.Should().Be(-150);
		window.Should().Be(-100);
	}

	[Theory]
	[InlineData(null, 0)]
	[InlineData(0, 0)]
	[InlineData(-5, 0)]
	[InlineData(400, 600)]
	[InlineData(int.MaxValue, int.MaxValue)]
	public void a_limit_is_scaled_and_no_limit_stays_none(int? limit, int expected)
	{
		//Act
		var result = _rawCoordinates.LimitToWindow(limit, frame: 0);

		//Assert
		result.Should().Be(expected);
	}

	[Fact]
	public void a_limit_that_means_the_framed_window_loses_the_frame()
	{
		//Act
		var result = _rawCoordinates.LimitToWindow(400, frame: 20);

		//Assert
		result.Should().Be(580);
	}

	[Fact]
	public void the_override_replaces_the_scale_and_not_the_density()
	{
		//Act
		var units = SdlUnits.Create("2.5", displayScale: 1, density: 1.25);

		//Assert
		units.Should().Be(new SdlUnits(2.5, 1.25));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("large")]
	public void an_override_that_is_no_number_is_ignored(string? value)
	{
		//Act
		var units = SdlUnits.Create(value, displayScale: 1.25, density: 1);

		//Assert
		units.Scale.Should().Be(1.25);
	}

	[Theory]
	[InlineData("0", 1, 1)]
	[InlineData("-2", 1, 1)]
	[InlineData(null, 0, 0)]
	[InlineData(null, double.NaN, double.PositiveInfinity)]
	public void a_scale_that_cannot_be_used_becomes_one(string? value, double displayScale, double density)
	{
		//Act
		var units = SdlUnits.Create(value, displayScale, density);

		//Assert
		units.Should().Be(new SdlUnits(1, 1));
	}
}
