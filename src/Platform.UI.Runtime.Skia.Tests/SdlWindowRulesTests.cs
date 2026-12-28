using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Sdl3;
using Microsoft.UI.Windowing;
using SilverAssertions;
using Windows.Graphics.Display;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences how an SDL window's flags and colours are read.
/// </summary>
public class SdlWindowRulesTests
{
	[Theory]
	[InlineData((SDL_WindowFlags)0, OverlappedPresenterState.Restored)]
	[InlineData(SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_RESIZABLE, OverlappedPresenterState.Restored)]
	[InlineData(SDL_WindowFlags.SDL_WINDOW_MAXIMIZED, OverlappedPresenterState.Maximized)]
	[InlineData(SDL_WindowFlags.SDL_WINDOW_MINIMIZED, OverlappedPresenterState.Minimized)]
	[InlineData(SDL_WindowFlags.SDL_WINDOW_MINIMIZED | SDL_WindowFlags.SDL_WINDOW_MAXIMIZED, OverlappedPresenterState.Minimized)]
	public void minimised_wins_over_maximised(SDL_WindowFlags flags, OverlappedPresenterState expected)
	{
		//Act
		var state = SdlWindow.ToPresenterState(flags);

		//Assert
		state.Should().Be(expected);
	}

	[Fact]
	public void an_opaque_background_stays_as_it_is()
	{
		//Act
		var color = SdlWindow.OverWhite(new GfxColor(10, 20, 30));

		//Assert
		color.Should().Be(new GfxColor(10, 20, 30, 255));
	}

	[Fact]
	public void a_translucent_background_lies_on_white()
	{
		//Act
		var transparent = SdlWindow.OverWhite(new GfxColor(10, 20, 30, 0));
		var half = SdlWindow.OverWhite(new GfxColor(0, 0, 0, 128));

		//Assert
		transparent.Should().Be(GfxColors.White);
		half.Should().Be(new GfxColor(127, 127, 127, 255));
	}

	[Theory]
	[InlineData(SDL_DisplayOrientation.SDL_ORIENTATION_UNKNOWN, DisplayOrientations.Landscape)]
	[InlineData(SDL_DisplayOrientation.SDL_ORIENTATION_LANDSCAPE, DisplayOrientations.Landscape)]
	[InlineData(SDL_DisplayOrientation.SDL_ORIENTATION_PORTRAIT, DisplayOrientations.Portrait)]
	[InlineData(SDL_DisplayOrientation.SDL_ORIENTATION_PORTRAIT_FLIPPED, DisplayOrientations.PortraitFlipped)]
	public void an_unknown_orientation_is_landscape(SDL_DisplayOrientation orientation, DisplayOrientations expected)
	{
		//Act
		var result = SdlDisplayInformation.ToOrientation(orientation);

		//Assert
		result.Should().Be(expected);
	}
}
