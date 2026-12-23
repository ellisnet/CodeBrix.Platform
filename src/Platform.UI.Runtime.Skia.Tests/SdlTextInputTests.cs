using CodeBrix.Platform.Helpers.Theming;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using SilverAssertions;
using Windows.Foundation;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences where an input method is told that text is typed, and what counts as a dark system.
/// </summary>
public class SdlTextInputTests
{
	[Fact]
	public void the_area_is_the_carets_line()
	{
		//Act - scale 1.5 on a system whose window coordinates are raw pixels.
		var (area, cursor) = SdlTextInput.ToArea(new Rect(10, 100, 200, 60), new Rect(50, 110, 1, 20), new SdlUnits(1.5, 1));

		//Assert
		(area.x, area.y, area.w, area.h).Should().Be((15, 165, 300, 30));
		cursor.Should().Be(60);
	}

	[Fact]
	public void without_a_caret_the_area_is_the_control()
	{
		//Act - a system whose window coordinates are effective pixels.
		var (area, cursor) = SdlTextInput.ToArea(new Rect(10, 100, 200, 60), caret: null, new SdlUnits(2, 2));

		//Assert
		(area.x, area.y, area.w, area.h).Should().Be((10, 100, 200, 60));
		cursor.Should().Be(0);
	}

	[Fact]
	public void a_caret_scrolled_out_of_the_control_stays_at_its_edge()
	{
		//Act
		var (_, cursor) = SdlTextInput.ToArea(new Rect(10, 100, 200, 60), new Rect(900, 110, 1, 20), SdlUnits.Default);

		//Assert
		cursor.Should().Be(200);
	}

	[Theory]
	[InlineData(SDL_SystemTheme.SDL_SYSTEM_THEME_DARK, true)]
	[InlineData(SDL_SystemTheme.SDL_SYSTEM_THEME_LIGHT, false)]
	[InlineData(SDL_SystemTheme.SDL_SYSTEM_THEME_UNKNOWN, false)]
	public void a_system_that_does_not_say_is_light(SDL_SystemTheme theme, bool isDark)
	{
		//Act
		var result = SdlSystemTheme.ToSystemTheme(theme);

		//Assert
		result.Should().Be(isDark ? SystemTheme.Dark : SystemTheme.Light);
	}
}
