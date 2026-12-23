using System;
using CodeBrix.Platform.UI.Runtime.Skia.MacOS;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences what the macOS head tells the shared host. Nothing here calls the native library, which only exists on a Mac.
/// </summary>
public class MacOSPlatformTests
{
	private readonly ISdlPlatform _platform = new MacOSPlatform(systemAppName: null, useSystemMenuBar: false);

	[Theory]
	[InlineData(3.5, true, 35)]   // a trackpad: SDL reports a tenth of the 35 points
	[InlineData(1, false, 10)]    // one line of a wheel
	public void the_wheel_gives_a_trackpads_points_and_ten_per_line(double sdlUnits, bool isPrecise, int expected)
	{
		//Arrange
		var wheel = new SdlWheelAccumulator();

		//Act
		var delta = wheel.Add(sdlUnits * _platform.WheelUnitsPerNotch);

		//Assert
		delta.Should().Be(expected, isPrecise ? "a precise device gives its delta as it is" : "a wheel line counts ten");
	}

	[Fact]
	public void the_clipboard_is_the_shared_one()
		=> _platform.UsesSdlClipboard.Should().BeTrue();

	[Fact]
	public void scrolling_right_is_negative()
		=> _platform.HorizontalWheelSign.Should().Be(-1);

	[Fact]
	public void the_keypad_always_types_digits()
		=> _platform.KeypadFollowsNumLock.Should().BeFalse();

	[Fact]
	public void the_scan_code_is_the_macs_own_key_code()
		=> _platform.NormalizeScanCode(12).Should().Be(12u);

	[Fact]
	public void only_a_window_for_the_gpu_gets_the_metal_flag()
	{
		//Assert
		_platform.ExtraWindowFlags(gpu: true).Should().Be(SDL_WindowFlags.SDL_WINDOW_METAL);
		((ulong)_platform.ExtraWindowFlags(gpu: false)).Should().Be(0ul);
	}

	[Fact]
	public void content_extended_into_the_title_bar_keeps_the_systems_decorations()
		=> _platform.TryExtendContentIntoTitleBar(null!, extend: true).Should().BeFalse();

	[Fact]
	public void a_launch_size_is_the_client_area()
		=> _platform.LaunchSizeFrame(null!).Should().Be(default(global::Windows.Graphics.SizeInt32));

	[Fact]
	public void the_builder_accepts_the_name_and_the_menu_bar_in_either_order_and_rejects_bad_names()
	{
		//Act
		var builder = new MacOSHostBuilder();
		var chained = builder.UseSystemAppName("My App").UseSystemMenuBar().UseSystemAppName("My App");
		Action empty = () => builder.UseSystemAppName(" ");
		Action withNull = () => builder.UseSystemAppName("My\0App");

		//Assert
		chained.Should().BeSameAs(builder);
		empty.Should().Throw<ArgumentException>();
		withNull.Should().Throw<ArgumentException>();
		builder.IsSupported.Should().Be(OperatingSystem.IsMacOS());
	}
}
