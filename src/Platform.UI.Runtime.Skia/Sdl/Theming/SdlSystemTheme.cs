using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Helpers.Theming;
using CodeBrix.Sdl3;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The system's light or dark theme, through SDL. On Linux SDL asks the desktop portal; without one the theme is light.
/// </summary>
internal sealed class SdlSystemTheme : ISystemThemeHelperExtension
{
	/// <summary>Creates the theme. There is one per process.</summary>
	/// <param name="host">The host.</param>
	internal SdlSystemTheme(SdlHost host)
		=> host.AddEventHandler(SDL_EventType.SDL_EVENT_SYSTEM_THEME_CHANGED, _ =>
		{
			this.LogDebug()?.Debug($"The system's theme is now {SDL_GetSystemTheme()}.");
			SystemThemeChanged?.Invoke(this, EventArgs.Empty);
		});

	/// <inheritdoc />
	public event EventHandler? SystemThemeChanged;

	/// <inheritdoc />
	public SystemTheme GetSystemTheme() => ToSystemTheme(SDL_GetSystemTheme());

	/// <summary>The framework's theme for SDL's.</summary>
	/// <param name="theme">SDL's theme.</param>
	/// <returns>Dark only when the system says so.</returns>
	internal static SystemTheme ToSystemTheme(SDL_SystemTheme theme)
		=> theme == SDL_SystemTheme.SDL_SYSTEM_THEME_DARK ? SystemTheme.Dark : SystemTheme.Light;
}
