using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.Runtime.Skia.Linux;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences what the Linux head tells the shared host about X11 and Wayland.
/// </summary>
public class LinuxPlatformTests
{
	[Theory]
	[InlineData("x11", 38, 38u)]
	[InlineData("wayland", 30, 38u)]
	public void the_scan_code_is_the_xkb_keycode_on_both(string driver, int raw, uint expected)
	{
		//Arrange - the A key: X keycode 38, evdev code 30. The web view types with this value.
		var platform = Start(driver);

		//Act
		var scanCode = platform.NormalizeScanCode((ushort)raw);

		//Assert
		scanCode.Should().Be(expected);
	}

	[Theory]
	[InlineData("x11", true)]
	[InlineData("wayland", false)]
	public void only_x11_lets_an_application_place_its_windows(string driver, bool expected)
	{
		//Act
		var platform = Start(driver);

		//Assert
		platform.SupportsWindowPosition.Should().Be(expected);
	}

	[Theory]
	[InlineData("x11", true)]
	[InlineData("wayland", false)]
	public void only_x11_brings_a_minimised_window_back_without_activating_it(string driver, bool expected)
	{
		//Act
		var platform = Start(driver);

		//Assert
		platform.CanRestoreWithoutActivation.Should().Be(expected);
	}

	[Fact]
	public void a_wheel_notch_is_120_and_scrolling_right_is_negative()
	{
		//Act
		var platform = Start("x11");

		//Assert
		platform.WheelUnitsPerNotch.Should().Be(120);
		platform.HorizontalWheelSign.Should().Be(-1);
	}

	[Fact]
	public void content_extended_into_the_title_bar_keeps_the_systems_decorations()
	{
		//Arrange - ruling WPE1-13.
		var platform = Start("x11");

		//Act
		var isExtended = platform.TryExtendContentIntoTitleBar(null!, extend: true);

		//Assert
		isExtended.Should().BeFalse();
	}

	private static ISdlPlatform Start(string driver)
	{
		ISdlPlatform platform = new LinuxPlatform(LinuxVideoDriver.Auto);
		platform.AfterSdlInit(driver);
		return platform;
	}
}
