#if DEBUG
using CodeBrix.Platform.Foundation.Logging;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Writes the framework's log to standard error, for maintainers who run an application that filters or drops it. In Debug
/// builds only, and off unless the environment variable <c>CODEBRIX_SDL_DEBUG_LOG</c> names a level.
/// </summary>
/// <remarks>The heads and the add-ins that draw with the GPU write at that level, everything else warnings only.</remarks>
internal static class SdlDebugLog
{
	private static readonly string[] _categories =
	[
		"CodeBrix.Platform.UI.Runtime.Skia",
		"CodeBrix.Platform.UI.VideoPlayer",
		"CodeBrix.Platform.UI.WebGpu",
	];

	/// <summary>Starts it, if asked for. Loggers made earlier keep what they had.</summary>
	internal static void Start()
	{
		if (Enum.TryParse<LogLevel>(Environment.GetEnvironmentVariable("CODEBRIX_SDL_DEBUG_LOG"), ignoreCase: true, out var level))
		{
			LoggerFactory.ExternalLoggerFactory = new Factory(level);
		}
	}

	private sealed class Factory(LogLevel level) : IExternalLoggerFactory
	{
		public IExternalLogger CreateLogger(string categoryName)
			=> new Writer(categoryName, _categories.Any(category => categoryName.StartsWith(category, StringComparison.Ordinal)) ? level : LogLevel.Warning);
	}

	private sealed class Writer(string category, LogLevel level) : IExternalLogger
	{
		public LogLevel LogLevel => level;

		public void Log(LogLevel logLevel, string? message, Exception? exception = null)
			=> Console.Error.WriteLine($"{logLevel}: {category[(category.LastIndexOf('.') + 1)..]}: {message}{(exception is null ? "" : $" {exception}")}");
	}
}
#endif
