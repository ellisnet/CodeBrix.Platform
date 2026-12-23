using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using Microsoft.UI.Xaml;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// The host of the Linux head: the shared SDL host with <see cref="LinuxPlatform"/>.
/// </summary>
/// <param name="appBuilder">Creates the application object.</param>
/// <param name="options">What the host-builder chain asked for.</param>
/// <param name="platform">What is Linux's own.</param>
internal sealed class LinuxHost(Func<Application> appBuilder, SdlHostOptions options, LinuxPlatform platform)
	: SdlHost(appBuilder, options, platform);
