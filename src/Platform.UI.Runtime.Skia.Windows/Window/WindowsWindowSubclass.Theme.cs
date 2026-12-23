using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Sdl3;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

internal sealed unsafe partial class WindowsWindowSubclass
{
	/// <summary>Makes the system's title bar dark when the system's theme for applications is dark.</summary>
	private void ApplyTheme()
	{
		BOOL isDark = SDL_GetSystemTheme() == SDL_SystemTheme.SDL_SYSTEM_THEME_DARK;
		var result = PInvoke.DwmSetWindowAttribute(Hwnd, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &isDark, (uint)sizeof(BOOL));
		if (result.Failed)
		{
			// Windows 10 before version 2004 does not know the attribute.
			this.LogDebug()?.Debug($"{nameof(PInvoke.DwmSetWindowAttribute)} failed: {WindowsHelper.GetErrorMessage(result)}");
		}
	}
}
