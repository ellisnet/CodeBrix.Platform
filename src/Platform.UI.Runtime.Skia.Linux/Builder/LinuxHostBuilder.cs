using CodeBrix.Platform.UI.Runtime.Skia.Linux;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;

namespace CodeBrix.Platform.UI.Hosting;

/// <summary>
/// The options of the Linux head.
/// </summary>
public sealed class LinuxHostBuilder : IPlatformHostBuilder
{
	private readonly SdlHostOptions _options = new();
	private LinuxVideoDriver _videoDriver;

	internal LinuxHostBuilder()
	{
	}

	/// <summary>
	/// Sets the frame rate the application aims for while something on screen moves. Without this call it is the refresh
	/// rate of the display the window is on.
	/// </summary>
	/// <param name="renderFrameRate">Frames per second, above 0.</param>
	/// <returns>This builder, for chaining.</returns>
	public LinuxHostBuilder RenderFrameRate(int renderFrameRate)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(renderFrameRate);

		_options.RenderFrameRate = renderFrameRate;
		return this;
	}

	/// <summary>
	/// Forces the windowing system. Without this call the head chooses it from the session, and the user can force it
	/// with the environment variable <c>SDL_VIDEO_DRIVER</c>.
	/// </summary>
	/// <param name="driver">The windowing system.</param>
	/// <returns>This builder, for chaining.</returns>
	public LinuxHostBuilder VideoDriver(LinuxVideoDriver driver)
	{
		if (!Enum.IsDefined(driver))
		{
			throw new ArgumentOutOfRangeException(nameof(driver), driver, "Unknown video driver.");
		}

		_videoDriver = driver;
		return this;
	}

	/// <inheritdoc />
	bool IPlatformHostBuilder.IsSupported
		=> OperatingSystem.IsLinux() && LinuxVideoDriverSelection.IsSupported(_videoDriver, Environment.GetEnvironmentVariable);

	/// <inheritdoc />
	CodeBrixPlatformHost IPlatformHostBuilder.Create(Func<Microsoft.UI.Xaml.Application> appBuilder, Type applicationType)
		=> new LinuxHost(appBuilder, _options, new LinuxPlatform(_videoDriver));
}
