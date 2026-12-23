using System.Text.RegularExpressions;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// Chooses SDL's video driver on Linux. Pure: the environment is a parameter.
/// </summary>
/// <remarks>
/// SDL's own order is not relied on; it may start on X11 in a Wayland session.
/// </remarks>
internal static partial class LinuxVideoDriverSelection
{
	/// <summary>SDL's name for its X11 driver.</summary>
	internal const string X11 = "x11";

	/// <summary>SDL's name for its Wayland driver.</summary>
	internal const string Wayland = "wayland";

	/// <summary>The variable with which the user names SDL's driver; SDL reads it itself.</summary>
	internal const string SdlVariable = "SDL_VIDEO_DRIVER";

	/// <summary>Chooses the driver.</summary>
	/// <param name="option">What the application asked for in the host-builder chain.</param>
	/// <param name="environment">Reads an environment variable.</param>
	/// <returns>The driver for SDL's hint, the reason, and advice for when it does not start.</returns>
	internal static SdlVideoDriverChoice Choose(LinuxVideoDriver option, Func<string, string?> environment)
	{
		switch (option)
		{
			case LinuxVideoDriver.X11:
				return new(X11, "the application asked for X11", X11Advice(environment));
			case LinuxVideoDriver.Wayland:
				return new(Wayland, "the application asked for Wayland", WaylandAdvice(environment));
		}

		if (environment(SdlVariable) is { Length: > 0 } named)
		{
			return new(null, $"{SdlVariable}={named} is set in the environment", $"Unset {SdlVariable} to let the application choose.");
		}

		if (GetWaylandSessionSign(environment) is { } sign)
		{
			// SDL tries them in order: through XWayland the application still starts.
			return new($"{Wayland},{X11}", $"this is a Wayland session ({sign})", WaylandAdvice(environment));
		}

		return new(X11, "this is not a Wayland session", X11Advice(environment));
	}

	/// <summary>
	/// Whether there is any sign of a desktop to open windows on. False on a bare console, so a head that needs none can
	/// be chosen instead. True does not promise that the display server answers.
	/// </summary>
	/// <param name="option">What the application asked for in the host-builder chain.</param>
	/// <param name="environment">Reads an environment variable.</param>
	/// <returns>True when the head should be used.</returns>
	internal static bool IsSupported(LinuxVideoDriver option, Func<string, string?> environment)
		=> option != LinuxVideoDriver.Auto
			|| environment(SdlVariable) is { Length: > 0 }
			|| GetWaylandSessionSign(environment) is not null
			|| (environment("DISPLAY") is { } display && DisplayRegex().IsMatch(display));

	private static string? GetWaylandSessionSign(Func<string, string?> environment)
	{
		if (environment("WAYLAND_DISPLAY") is { Length: > 0 } display)
		{
			return $"WAYLAND_DISPLAY={display}";
		}

		return string.Equals(environment("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase)
			? "XDG_SESSION_TYPE=wayland"
			: null;
	}

	private static string X11Advice(Func<string, string?> environment)
		=> $"Check that DISPLAY names a running X server (it is {Describe(environment("DISPLAY"))}).";

	private static string WaylandAdvice(Func<string, string?> environment)
		=> $"Check that a Wayland compositor is running and that WAYLAND_DISPLAY names its socket (it is {Describe(environment("WAYLAND_DISPLAY"))}).";

	private static string Describe(string? value) => string.IsNullOrEmpty(value) ? "not set" : $"'{value}'";

	// [hostname]:display[.screen], e.g. 127.0.0.1:0.0 or most likely just :0
	[GeneratedRegex(@"^(?:(?<hostname>[\w\.-]+))?:(?<displaynumber>\d+)(?:\.(?<screennumber>\d+))?$")]
	private static partial Regex DisplayRegex();
}
