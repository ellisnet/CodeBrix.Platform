using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Platform.UI.Runtime.Skia.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences what the Windows head tells the shared host about Windows. Nothing here calls Windows.
/// </summary>
public class WindowsPlatformTests
{
	private readonly ISdlPlatform _platform = new WindowsPlatform();

	[Fact]
	public void a_wheel_notch_is_120_and_scrolling_right_is_positive()
	{
		//Assert
		_platform.WheelUnitsPerNotch.Should().Be(120);
		_platform.HorizontalWheelSign.Should().Be(1);
	}

	[Theory]
	[InlineData(0x1E, 0x1Eu)] // A
	[InlineData(0xE048, 0x48u)] // the up arrow: SDL marks an extended key in the high byte
	public void the_scan_code_is_the_low_byte(int raw, uint expected)
	{
		//Act
		var scanCode = _platform.NormalizeScanCode((ushort)raw);

		//Assert
		scanCode.Should().Be(expected);
	}

	[Fact]
	public void windows_places_windows_and_has_num_lock()
	{
		//Assert
		_platform.SupportsWindowPosition.Should().BeTrue();
		_platform.KeypadFollowsNumLock.Should().BeTrue();
		_platform.ChooseVideoDriver().Hint.Should().Be("windows");
	}

	[Fact]
	public void windows_has_a_clipboard_of_its_own()
		=> _platform.UsesSdlClipboard.Should().BeFalse("the head registers its own, and a contract can be registered only once");
}
