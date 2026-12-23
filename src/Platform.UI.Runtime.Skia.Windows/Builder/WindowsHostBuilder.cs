using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using CodeBrix.Platform.UI.Runtime.Skia.Windows;

namespace CodeBrix.Platform.UI.Hosting;

/// <summary>
/// The options of the Windows head. There are none yet; the renderer is chosen with <c>UseRenderer</c>, for every head.
/// </summary>
public sealed class WindowsHostBuilder : IPlatformHostBuilder
{
	private readonly SdlHostOptions _options = new();

	internal WindowsHostBuilder()
	{
	}

	/// <inheritdoc />
	bool IPlatformHostBuilder.IsSupported => OperatingSystem.IsWindows();

	/// <inheritdoc />
	CodeBrixPlatformHost IPlatformHostBuilder.Create(Func<Microsoft.UI.Xaml.Application> appBuilder, Type applicationType)
		=> new WindowsHost(appBuilder, _options, new WindowsPlatform());
}
