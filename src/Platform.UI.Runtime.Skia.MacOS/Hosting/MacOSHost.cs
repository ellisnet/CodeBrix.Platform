using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using Microsoft.UI.Xaml;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS;

/// <summary>
/// The host of the macOS head: the shared SDL host with <see cref="MacOSPlatform"/>.
/// </summary>
/// <param name="appBuilder">Creates the application object.</param>
/// <param name="options">What the host-builder chain asked for.</param>
/// <param name="platform">What is macOS's own.</param>
internal sealed class MacOSHost(Func<Application> appBuilder, SdlHostOptions options, MacOSPlatform platform)
	: SdlHost(appBuilder, options, platform);
