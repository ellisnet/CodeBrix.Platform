using System;
using System.Collections.Concurrent;
using System.Linq;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Runtime.Skia.Linux;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the one Warning per API for what Wayland cannot do: it must reach the application's log.
/// </summary>
public class WaylandNotSupportedTests
{
	[Fact]
	public void the_warning_is_logged_once_under_the_name_of_the_class()
	{
		//Arrange - a static class logs with typeof(X), which once ended in a logger named "System.Type".
		var log = new Recorder();
		var before = LoggerFactory.ExternalLoggerFactory;
		LoggerFactory.ExternalLoggerFactory = log;
		try
		{
			//Act
			WaylandNotSupported.WarnOnce("Test.Api", "a test says so.");
			WaylandNotSupported.WarnOnce("Test.Api", "a test says so.");
		}
		finally
		{
			LoggerFactory.ExternalLoggerFactory = before;
		}

		//Assert
		var entry = log.Entries.Where(static entry => entry.Message.Contains("Test.Api", StringComparison.Ordinal)).Should().ContainSingle().Subject;
		entry.Category.Should().Be("CodeBrix.Platform.UI.Runtime.Skia.Linux.WaylandNotSupported");
		entry.Level.Should().Be(LogLevel.Warning);
	}

	private sealed class Recorder : IExternalLoggerFactory
	{
		// Other tests may log at the same time.
		internal ConcurrentQueue<(string Category, LogLevel Level, string Message)> Entries { get; } = new();

		public IExternalLogger CreateLogger(string categoryName) => new Writer(this, categoryName);

		private sealed class Writer(Recorder recorder, string category) : IExternalLogger
		{
			public LogLevel LogLevel => LogLevel.Trace;

			public void Log(LogLevel logLevel, string? message, Exception? exception = null)
				=> recorder.Entries.Enqueue((category, logLevel, message ?? ""));
		}
	}
}
