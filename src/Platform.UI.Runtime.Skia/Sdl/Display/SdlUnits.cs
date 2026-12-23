using System.Globalization;
using CodeBrix.Sdl3;
using Windows.Foundation;
using Windows.Graphics;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The one rule for converting between the three units of a window: SDL's window coordinates, raw device pixels and the
/// framework's effective pixels.
/// </summary>
/// <remarks>
/// An SDL window coordinate is a raw pixel on X11 and Windows and an effective pixel on Wayland and macOS. The density
/// says which, so no code here (or anywhere in the host) needs to know the system.
/// </remarks>
/// <param name="Scale">Raw pixels per effective pixel: the framework's <c>RasterizationScale</c>.</param>
/// <param name="Density">Raw pixels per SDL window coordinate.</param>
internal readonly record struct SdlUnits(double Scale, double Density)
{
	/// <summary>The environment variable that forces the scale of the whole process.</summary>
	internal const string ScaleOverrideVariable = "CODEBRIX_DISPLAY_SCALE_OVERRIDE";

	/// <summary>One of everything: a display that is not scaled.</summary>
	internal static SdlUnits Default { get; } = new(1, 1);

	/// <summary>Builds the units from what SDL reports, or from the override.</summary>
	/// <param name="scaleOverride">The value of <see cref="ScaleOverrideVariable"/>, or null.</param>
	/// <param name="displayScale">SDL's display scale of the window.</param>
	/// <param name="density">SDL's pixel density of the window.</param>
	/// <returns>Units whose scale and density are both usable.</returns>
	internal static SdlUnits Create(string? scaleOverride, double displayScale, double density)
		=> new(
			WindowSizeConversion.NormalizeScale(ParseScaleOverride(scaleOverride) ?? displayScale),
			WindowSizeConversion.NormalizeScale(density));

	/// <summary>Parses the override variable.</summary>
	/// <param name="value">Its value, or null.</param>
	/// <returns>The scale, or null when the variable is not set or is not a number.</returns>
	internal static double? ParseScaleOverride(string? value)
		=> double.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var scale) ? scale : null;

	/// <summary>Reads the units of a window.</summary>
	/// <param name="window">The SDL window.</param>
	/// <returns>The units.</returns>
	internal static unsafe SdlUnits OfWindow(SDL_Window* window)
		=> Create(Environment.GetEnvironmentVariable(ScaleOverrideVariable), SDL_GetWindowDisplayScale(window), SDL_GetWindowPixelDensity(window));

	/// <summary>
	/// The units to size a window with before it exists: those of the primary display. The window is corrected once when
	/// it turns out to have others.
	/// </summary>
	/// <returns>The units.</returns>
	internal static unsafe SdlUnits OfPrimaryDisplay()
	{
		var display = SDL_GetPrimaryDisplay();
		var mode = SDL_GetCurrentDisplayMode(display);
		var density = WindowSizeConversion.NormalizeScale(mode is null ? 1 : mode->pixel_density);
		return Create(
			Environment.GetEnvironmentVariable(ScaleOverrideVariable),
			WindowSizeConversion.NormalizeScale(SDL_GetDisplayContentScale(display)) * density,
			density);
	}

	/// <summary>Converts a distance in SDL window coordinates to effective pixels.</summary>
	/// <param name="coordinate">The distance.</param>
	/// <returns>The same distance in effective pixels.</returns>
	internal double WindowToEffective(double coordinate) => coordinate * Density / Scale;

	/// <summary>Converts a point in SDL window coordinates to effective pixels.</summary>
	/// <param name="x">The horizontal coordinate.</param>
	/// <param name="y">The vertical coordinate.</param>
	/// <returns>The same point in effective pixels.</returns>
	internal Point WindowToEffective(double x, double y) => new(WindowToEffective(x), WindowToEffective(y));

	/// <summary>Converts a size in raw pixels to effective pixels.</summary>
	/// <param name="size">The size.</param>
	/// <returns>The same size in effective pixels, not rounded.</returns>
	internal Size RawToEffective(SizeInt32 size) => new(size.Width / Scale, size.Height / Scale);

	/// <summary>Converts a position or a border in SDL window coordinates to raw pixels.</summary>
	/// <param name="coordinate">The value.</param>
	/// <returns>The nearest raw pixel.</returns>
	internal int WindowToRaw(double coordinate) => (int)Math.Round(coordinate * Density, MidpointRounding.AwayFromZero);

	/// <summary>Converts a position in raw pixels to SDL window coordinates.</summary>
	/// <param name="raw">The value.</param>
	/// <returns>The nearest window coordinate.</returns>
	internal int RawToWindow(double raw) => (int)Math.Round(raw / Density, MidpointRounding.AwayFromZero);

	/// <summary>Converts a client size in raw pixels to SDL window coordinates.</summary>
	/// <param name="size">The size.</param>
	/// <returns>The size to give SDL: at least 1 by 1.</returns>
	internal SizeInt32 RawToWindow(SizeInt32 size)
		=> new(Math.Max(1, RawToWindow((double)size.Width)), Math.Max(1, RawToWindow((double)size.Height)));

	/// <summary>Converts a client size in effective pixels to SDL window coordinates.</summary>
	/// <param name="size">The size.</param>
	/// <returns>The size to give SDL: at least 1 by 1.</returns>
	internal SizeInt32 EffectiveToWindow(Size size)
	{
		var converted = WindowSizeConversion.LogicalToNative(size, Scale / Density);
		return new(Math.Max(1, (int)converted.Width), Math.Max(1, (int)converted.Height));
	}

	/// <summary>
	/// Converts a size limit in effective pixels to SDL window coordinates. Null, zero and negative mean "no limit" and
	/// give 0, which means the same to SDL.
	/// </summary>
	/// <param name="limit">The limit, or null.</param>
	/// <param name="frame">The part of the limit that is the window's frame, in SDL window coordinates.</param>
	/// <returns>The limit to give SDL.</returns>
	internal int LimitToWindow(int? limit, int frame)
		=> limit is > 0 ? Math.Max(1, WindowSizeConversion.LogicalToNative(limit.Value, Scale / Density) - frame) : 0;
}
