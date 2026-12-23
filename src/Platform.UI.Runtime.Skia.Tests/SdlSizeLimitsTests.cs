using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the size limits a window sends: always a pair the windowing system accepts.
/// </summary>
public class SdlSizeLimitsTests
{
	[Fact]
	public void valid_limits_stay_as_they_are()
	{
		//Act
		var limits = new SdlSizeLimits(400, 300, 1600, 1200).Normalize();

		//Assert
		limits.Should().Be(new SdlSizeLimits(400, 300, 1600, 1200));
	}

	[Fact]
	public void no_limits_stay_none()
	{
		//Act
		var limits = new SdlSizeLimits(0, 0, 0, 0).Normalize();

		//Assert
		limits.Should().Be(new SdlSizeLimits(0, 0, 0, 0));
	}

	[Fact]
	public void negative_limits_are_none()
	{
		//Act
		var limits = new SdlSizeLimits(-1, -2, -3, -4).Normalize();

		//Assert
		limits.Should().Be(new SdlSizeLimits(0, 0, 0, 0));
	}

	[Fact]
	public void a_maximum_is_never_below_the_minimum_on_the_same_axis()
	{
		//Act
		var limits = new SdlSizeLimits(800, 100, 400, 400).Normalize();

		//Assert
		limits.Should().Be(new SdlSizeLimits(800, 100, 800, 400));
	}

	[Fact]
	public void a_minimum_alone_sets_no_maximum()
	{
		//Act
		var limits = new SdlSizeLimits(800, 600, 0, 0).Normalize();

		//Assert
		limits.Should().Be(new SdlSizeLimits(800, 600, 0, 0));
	}
}
