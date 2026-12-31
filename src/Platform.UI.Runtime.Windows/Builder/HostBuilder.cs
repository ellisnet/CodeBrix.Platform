namespace CodeBrix.Platform.UI.Hosting;

/// <summary>
/// The host-builder calls of the Windows head.
/// </summary>
public static class HostBuilder
{
	/// <summary>
	/// Runs the application in windows on a Windows desktop.
	/// </summary>
	/// <remarks>
	/// The application's <c>Main</c> must be synchronous and marked with <see cref="STAThreadAttribute"/>: web views, and
	/// dragging between applications, need that.
	/// </remarks>
	/// <param name="builder">The host builder.</param>
	/// <returns>The same host builder, for chaining.</returns>
	public static ICodeBrixPlatformHostBuilder UseWindows(this ICodeBrixPlatformHostBuilder builder)
	{
		builder.AddHostBuilder(() => new WindowsHostBuilder());
		return builder;
	}

	/// <summary>
	/// Runs the application in windows on a Windows desktop.
	/// </summary>
	/// <remarks><inheritdoc cref="UseWindows(ICodeBrixPlatformHostBuilder)" path="/remarks/node()"/></remarks>
	/// <param name="builder">The host builder.</param>
	/// <param name="configure">Sets the head's options.</param>
	/// <returns>The same host builder, for chaining.</returns>
	public static ICodeBrixPlatformHostBuilder UseWindows(this ICodeBrixPlatformHostBuilder builder, Action<WindowsHostBuilder> configure)
	{
		ArgumentNullException.ThrowIfNull(configure);

		builder.AddHostBuilder(() =>
		{
			var windowsBuilder = new WindowsHostBuilder();
			if (OperatingSystem.IsWindows())
			{
				configure(windowsBuilder);
			}

			return windowsBuilder;
		});

		return builder;
	}
}
