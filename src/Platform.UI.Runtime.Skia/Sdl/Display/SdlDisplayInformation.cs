using CodeBrix.Sdl3;
using Windows.Graphics.Display;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// What an application reads about the display a window is on. Before the window exists it answers for the primary display.
/// </summary>
internal sealed class SdlDisplayInformation : IDisplayInformationExtension
{
	private readonly DisplayInformation _owner;
	private readonly SdlHost _host;
	private DisplayDetails _details;

	/// <summary>Creates the extension. Called by <see cref="DisplayInformation"/>.</summary>
	/// <param name="owner">The <see cref="DisplayInformation"/>.</param>
	/// <param name="host">The host.</param>
	internal SdlDisplayInformation(object owner, SdlHost host)
	{
		_owner = (DisplayInformation)owner;
		_host = host;
		_details = Read();
		host.AddDisplayInformation(this);
	}

	/// <inheritdoc />
	public DisplayOrientations CurrentOrientation => _details.Orientation;

	/// <inheritdoc />
	public uint ScreenHeightInRawPixels => _details.ScreenHeight;

	/// <inheritdoc />
	public uint ScreenWidthInRawPixels => _details.ScreenWidth;

	/// <inheritdoc />
	public float LogicalDpi => (float)(_details.Scale * DisplayInformation.BaseDpi);

	/// <inheritdoc />
	public double RawPixelsPerViewPixel => _details.Scale;

	/// <inheritdoc />
	public ResolutionScale ResolutionScale => (ResolutionScale)(int)(_details.Scale * 100);

	// SDL knows no physical sizes.
	/// <inheritdoc />
	public double? DiagonalSizeInInches => null;

	/// <summary>Whether this answers for the given window.</summary>
	/// <param name="window">The window.</param>
	/// <returns>True when it does.</returns>
	internal bool IsFor(SdlWindow window) => _host.FindWindow(_owner.WindowId) == window;

	/// <summary>Reads the values again and tells the application when one really changed.</summary>
	internal void Refresh()
	{
		var old = _details;
		_details = Read();

		if (old with { Orientation = _details.Orientation } != _details)
		{
			_owner.NotifyDpiChanged();
		}

		if (old.Orientation != _details.Orientation)
		{
			_owner.NotifyOrientationChanged();
		}
	}

	/// <summary>The framework's orientation for SDL's.</summary>
	/// <param name="orientation">SDL's orientation.</param>
	/// <returns>The orientation; landscape when SDL does not know.</returns>
	internal static DisplayOrientations ToOrientation(SDL_DisplayOrientation orientation) => orientation switch
	{
		SDL_DisplayOrientation.SDL_ORIENTATION_LANDSCAPE_FLIPPED => DisplayOrientations.LandscapeFlipped,
		SDL_DisplayOrientation.SDL_ORIENTATION_PORTRAIT => DisplayOrientations.Portrait,
		SDL_DisplayOrientation.SDL_ORIENTATION_PORTRAIT_FLIPPED => DisplayOrientations.PortraitFlipped,
		_ => DisplayOrientations.Landscape,
	};

	private unsafe DisplayDetails Read()
	{
		var window = _host.FindWindow(_owner.WindowId);
		var display = window is null ? SDL_GetPrimaryDisplay() : SDL_GetDisplayForWindow(window.Handle);
		var scale = (window?.Units ?? SdlUnits.OfPrimaryDisplay()).Scale;
		var mode = SDL_GetCurrentDisplayMode(display);

		return new(
			mode is null ? 0 : (uint)Math.Round(mode->w * WindowSizeConversion.NormalizeScale(mode->pixel_density)),
			mode is null ? 0 : (uint)Math.Round(mode->h * WindowSizeConversion.NormalizeScale(mode->pixel_density)),
			scale,
			ToOrientation(SDL_GetCurrentDisplayOrientation(display)));
	}

	private readonly record struct DisplayDetails(uint ScreenWidth, uint ScreenHeight, double Scale, DisplayOrientations Orientation);
}
