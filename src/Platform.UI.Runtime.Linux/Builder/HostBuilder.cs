namespace CodeBrix.Platform.UI.Hosting;

/// <summary>
/// The host-builder calls of the Linux head.
/// </summary>
public static class HostBuilder
{
	/// <summary>
	/// Runs the application in windows on a Linux desktop, on X11 or on Wayland.
	/// </summary>
	/// <param name="builder">The host builder.</param>
	/// <returns>The same host builder, for chaining.</returns>
	public static ICodeBrixPlatformHostBuilder UseLinux(this ICodeBrixPlatformHostBuilder builder)
	{
		builder.AddHostBuilder(() => new LinuxHostBuilder());
		return builder;
	}

	/// <summary>
	/// Runs the application in windows on a Linux desktop, on X11 or on Wayland.
	/// </summary>
	/// <param name="builder">The host builder.</param>
	/// <param name="configure">Sets the head's options.</param>
	/// <returns>The same host builder, for chaining.</returns>
	public static ICodeBrixPlatformHostBuilder UseLinux(this ICodeBrixPlatformHostBuilder builder, Action<LinuxHostBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(configure);

		builder.AddHostBuilder(() =>
		{
			// The options come first: a forced video driver decides whether the head is supported.
			var linuxBuilder = new LinuxHostBuilder();
			if (OperatingSystem.IsLinux())
			{
				configure(linuxBuilder);
			}

			return linuxBuilder;
		});

		return builder;
	}
}
