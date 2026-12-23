using CodeBrix.Platform.UI.Runtime.Skia.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the window styles of the Windows head: SDL writes a whole style, and the application's wishes must survive it.
/// </summary>
public class WindowsFrameStyleTests
{
	private const uint Visible = 0x10000000;

	// What SDL writes, from its source: SDL_windowswindow.c, STYLE_NORMAL, STYLE_BORDERLESS_WINDOWED, STYLE_RESIZABLE, STYLE_FULLSCREEN.
	private const uint SdlResizable = WindowsFrameStyle.ThickFrame | WindowsFrameStyle.MaximizeBox;
	private const uint SdlNormal = WindowsFrameStyle.Caption | WindowsFrameStyle.SystemMenu | WindowsFrameStyle.MinimizeBox | SdlResizable;
	private const uint SdlBorderless = WindowsFrameStyle.Popup | SdlNormal;
	private const uint SdlFullScreen = WindowsFrameStyle.Popup | WindowsFrameStyle.MinimizeBox;

	[Fact]
	public void an_ordinary_window_keeps_the_style_of_sdl()
	{
		//Act
		var result = WindowsFrameStyle.Default.Apply(SdlNormal | Visible);

		//Assert
		result.Should().Be(SdlNormal | Visible);
	}

	[Fact]
	public void a_window_of_fixed_size_keeps_its_maximize_button()
	{
		//Arrange
		var style = WindowsFrameStyle.Default with { IsResizable = false };

		//Act
		var result = style.Apply(SdlNormal);

		//Assert
		result.Should().Be(SdlNormal & ~WindowsFrameStyle.ThickFrame);
	}

	[Fact]
	public void the_buttons_are_switched_separately()
	{
		//Arrange
		var style = WindowsFrameStyle.Default with { IsMinimizable = false };

		//Act
		var withoutMinimize = style.Apply(SdlNormal);
		var withoutMaximize = (WindowsFrameStyle.Default with { IsMaximizable = false }).Apply(withoutMinimize);

		//Assert
		withoutMinimize.Should().Be(SdlNormal & ~WindowsFrameStyle.MinimizeBox);
		withoutMaximize.Should().Be(SdlNormal & ~WindowsFrameStyle.MaximizeBox);
	}

	[Fact]
	public void a_window_without_a_title_bar_is_an_overlapped_window_without_a_window_menu()
	{
		//Arrange
		var style = WindowsFrameStyle.Default with { HasTitleBar = false };

		//Act
		var result = style.Apply(SdlBorderless | Visible);

		//Assert
		result.Should().Be((SdlNormal | Visible) & ~WindowsFrameStyle.SystemMenu);
	}

	[Fact]
	public void a_full_screen_window_is_left_alone()
	{
		//Arrange
		var style = new WindowsFrameStyle(IsResizable: true, IsMinimizable: false, IsMaximizable: true, HasTitleBar: true);

		//Act
		var result = style.Apply(SdlFullScreen | Visible);

		//Assert
		result.Should().Be(SdlFullScreen | Visible);
	}
}
