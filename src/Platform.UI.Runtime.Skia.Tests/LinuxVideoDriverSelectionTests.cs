using System;
using System.Collections.Generic;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.Runtime.Skia.Linux;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences which windowing system the Linux head starts on, and when it steps aside for a head that needs none.
/// </summary>
public class LinuxVideoDriverSelectionTests
{
	[Theory]
	[InlineData(LinuxVideoDriver.X11, "x11")]
	[InlineData(LinuxVideoDriver.Wayland, "wayland")]
	public void the_applications_choice_beats_everything(LinuxVideoDriver option, string expected)
	{
		//Arrange
		var environment = Environment(("SDL_VIDEO_DRIVER", "dummy"), ("WAYLAND_DISPLAY", "wayland-0"), ("DISPLAY", ":0"));

		//Act
		var choice = LinuxVideoDriverSelection.Choose(option, environment);

		//Assert
		choice.Hint.Should().Be(expected);
	}

	[Fact]
	public void sdl_reads_the_users_own_choice_itself()
	{
		//Arrange
		var environment = Environment(("SDL_VIDEO_DRIVER", "x11"), ("WAYLAND_DISPLAY", "wayland-0"));

		//Act
		var choice = LinuxVideoDriverSelection.Choose(LinuxVideoDriver.Auto, environment);

		//Assert
		choice.Hint.Should().BeNull();
		choice.Reason.Should().Contain("SDL_VIDEO_DRIVER=x11");
	}

	[Theory]
	[InlineData("WAYLAND_DISPLAY", "wayland-0")]
	[InlineData("XDG_SESSION_TYPE", "wayland")]
	[InlineData("XDG_SESSION_TYPE", "Wayland")]
	public void a_wayland_session_uses_wayland_and_falls_back_to_x11(string variable, string value)
	{
		//Arrange
		var environment = Environment((variable, value), ("DISPLAY", ":0"));

		//Act
		var choice = LinuxVideoDriverSelection.Choose(LinuxVideoDriver.Auto, environment);

		//Assert
		choice.Hint.Should().Be("wayland,x11");
	}

	[Fact]
	public void any_other_session_uses_x11()
	{
		//Arrange
		var environment = Environment(("XDG_SESSION_TYPE", "x11"), ("DISPLAY", ":0"));

		//Act
		var choice = LinuxVideoDriverSelection.Choose(LinuxVideoDriver.Auto, environment);

		//Assert
		choice.Hint.Should().Be("x11");
	}

	[Fact]
	public void the_advice_names_what_is_missing()
	{
		//Act
		var x11 = LinuxVideoDriverSelection.Choose(LinuxVideoDriver.X11, Environment());
		var wayland = LinuxVideoDriverSelection.Choose(LinuxVideoDriver.Wayland, Environment(("WAYLAND_DISPLAY", "gone-0")));

		//Assert
		x11.Advice.Should().Contain("DISPLAY").And.Contain("not set");
		wayland.Advice.Should().Contain("WAYLAND_DISPLAY").And.Contain("'gone-0'");
	}

	[Theory]
	[InlineData(":0", true)]
	[InlineData(":10.0", true)]
	[InlineData("localhost:10.0", true)]
	[InlineData("127.0.0.1:0", true)]
	[InlineData("", false)]
	[InlineData("nonsense", false)]
	public void a_display_variable_must_name_a_display(string display, bool expected)
	{
		//Act
		var isSupported = LinuxVideoDriverSelection.IsSupported(LinuxVideoDriver.Auto, Environment(("DISPLAY", display)));

		//Assert
		isSupported.Should().Be(expected);
	}

	[Fact]
	public void a_bare_console_is_left_to_another_head()
	{
		//Act
		var isSupported = LinuxVideoDriverSelection.IsSupported(LinuxVideoDriver.Auto, Environment(("XDG_SESSION_TYPE", "tty")));

		//Assert
		isSupported.Should().BeFalse();
	}

	[Fact]
	public void a_forced_driver_is_tried_even_without_a_sign_of_it()
	{
		//Act
		var byOption = LinuxVideoDriverSelection.IsSupported(LinuxVideoDriver.Wayland, Environment());
		var byUser = LinuxVideoDriverSelection.IsSupported(LinuxVideoDriver.Auto, Environment(("SDL_VIDEO_DRIVER", "offscreen")));

		//Assert
		byOption.Should().BeTrue();
		byUser.Should().BeTrue();
	}

	private static Func<string, string?> Environment(params (string Name, string Value)[] variables)
	{
		var values = new Dictionary<string, string>();
		foreach (var (name, value) in variables)
		{
			values[name] = value;
		}

		return name => values.GetValueOrDefault(name);
	}
}
