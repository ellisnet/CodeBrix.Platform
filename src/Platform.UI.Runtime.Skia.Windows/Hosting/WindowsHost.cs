using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using Microsoft.UI.Xaml;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// The host of the Windows head: the shared SDL host with <see cref="WindowsPlatform"/>.
/// </summary>
/// <param name="appBuilder">Creates the application object.</param>
/// <param name="options">What the host-builder chain asked for.</param>
/// <param name="platform">What is Windows' own.</param>
internal sealed class WindowsHost(Func<Application> appBuilder, SdlHostOptions options, WindowsPlatform platform)
	: SdlHost(appBuilder, options, platform);
