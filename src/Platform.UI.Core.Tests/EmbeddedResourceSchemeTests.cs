#nullable enable

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Helpers;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Core.Tests;

/// <summary>
/// The rules of the embedded:// scheme (<see cref="EmbeddedResourceScheme"/>), the same ones the AudioPlayer and
/// VideoPlayer add-ins follow, and the one place the framework's image sources reach it through
/// (AppDataUriEvaluator.ToStream).
/// </summary>
public class EmbeddedResourceSchemeTests
{
	private const string AssemblyName = "CodeBrix.Platform.UI.Core.Tests";
	private const string Content = "A probe file, so the embedded:// scheme has something real to open.\n";

	[Theory]
	[InlineData("embedded://" + AssemblyName + "/" + AssemblyName + ".Assets.embedded probe.txt")] // the plain form
	[InlineData("embedded://codebrix.platform.ui.core.tests/" + AssemblyName + ".Assets.embedded probe.txt")] // the host in another letter case
	[InlineData("EMBEDDED://" + AssemblyName + "/" + AssemblyName + ".Assets.embedded probe.txt")] // the scheme too
	[InlineData("embedded://" + AssemblyName + "/(assembly).Assets.embedded probe.txt")] // the assembly token
	[InlineData("embedded://codebrix.platform.ui.core.tests/(assembly).Assets.embedded probe.txt")] // the token gives the name's real letter case
	[InlineData("embedded://" + AssemblyName + "/(assembly).Assets.embedded%20probe.txt")] // a percent-escape
	[InlineData("embedded://" + AssemblyName + "/%28assembly%29.Assets.embedded%20probe.txt")] // the token written escaped
	public void When_The_Uri_Names_An_Assembly_And_A_Resource_Then_The_Resource_Is_Opened(string uri)
	{
		//Act
		using var stream = EmbeddedResourceScheme.OpenRead(new Uri(uri));

		//Assert
		ReadText(stream).Should().Be(Content);
	}

	[Theory]
	[InlineData("embedded://./" + AssemblyName + ".Assets.embedded probe.txt")]
	[InlineData("embedded://./(assembly).Assets.embedded%20probe.txt")]
	public void When_The_Host_Is_A_Dot_Then_The_Application_Assembly_Is_Read(string uri)
	{
		//Act
		using var stream = EmbeddedResourceScheme.OpenRead(new Uri(uri), typeof(EmbeddedResourceSchemeTests).Assembly);

		//Assert
		ReadText(stream).Should().Be(Content);
	}

	[Fact]
	public void When_The_Host_Is_A_Dot_And_No_Application_Exists_Then_FileNotFound_Says_So()
	{
		//Act
		var act = () => EmbeddedResourceScheme.OpenRead(new Uri("embedded://./(assembly).Assets.x.png"), null);

		//Assert
		act.Should().Throw<FileNotFoundException>().Which.Message
			.Should().Contain("(assembly).Assets.x.png").And.Contain("no application was created");
	}

	[Fact]
	public void When_The_Resource_Is_Missing_Then_FileNotFound_Names_The_Resource_And_The_Assembly()
	{
		//Act
		var act = () => EmbeddedResourceScheme.OpenRead(new Uri($"embedded://{AssemblyName}/(assembly).Assets.missing.png"));

		//Assert
		act.Should().Throw<FileNotFoundException>().Which.Message
			.Should().Contain($"'{AssemblyName}.Assets.missing.png'").And.Contain($"'{AssemblyName}'");
	}

	[Fact]
	public void When_Only_The_Letter_Case_Of_The_Resource_Differs_Then_It_Is_Missing()
	{
		//Act
		var act = () => EmbeddedResourceScheme.OpenRead(new Uri($"embedded://{AssemblyName}/(assembly).assets.embedded%20probe.txt"));

		//Assert
		act.Should().Throw<FileNotFoundException>();
	}

	[Fact]
	public void When_The_Assembly_Is_Missing_Then_FileNotFound_Names_The_Resource_And_The_Assembly()
	{
		//Act
		var act = () => EmbeddedResourceScheme.OpenRead(new Uri("embedded://No.Such.Assembly/Some.Resource.png"));

		//Assert
		act.Should().Throw<FileNotFoundException>().Which.Message
			.Should().Contain("'Some.Resource.png'").And.Contain("'No.Such.Assembly'");
	}

	[Theory]
	[InlineData("embedded:///Some.Resource.png")] // no assembly
	[InlineData("embedded://" + AssemblyName)] // no resource
	[InlineData("embedded://" + AssemblyName + "/")]
	public void When_A_Part_Of_The_Uri_Is_Missing_Then_FileNotFound_Is_Thrown(string uri)
	{
		//Act
		var act = () => EmbeddedResourceScheme.OpenRead(new Uri(uri));

		//Assert
		act.Should().Throw<FileNotFoundException>();
	}

	[Theory]
	[InlineData("embedded://Some.Assembly/Some.Resource.png", true)]
	[InlineData("Embedded://./x", true)]
	[InlineData("ms-appx:///Assets/embedded.png", false)]
	[InlineData("cb-res://Some.Assembly/x.svg", false)]
	[InlineData("https://embedded/x.png", false)]
	[InlineData("Assets/x.png", false)]
	public void When_A_Uri_Is_Tested_Then_Only_The_Embedded_Scheme_Counts(string uri, bool expected)
	{
		//Act
		var result = EmbeddedResourceScheme.IsResourceUri(new Uri(uri, UriKind.RelativeOrAbsolute));

		//Assert
		result.Should().Be(expected);
	}

	[Fact]
	public void When_The_Uri_Is_Null_Or_Has_Another_Scheme_Then_It_Is_Not_Opened()
	{
		//Act
		var openNull = () => EmbeddedResourceScheme.OpenRead(null!);
		var openOther = () => EmbeddedResourceScheme.OpenRead(new Uri("ms-appx:///Assets/x.png"));

		//Assert
		EmbeddedResourceScheme.IsResourceUri(null).Should().BeFalse();
		openNull.Should().Throw<ArgumentNullException>();
		openOther.Should().Throw<ArgumentException>();
	}

	[Fact]
	public async Task When_The_Image_Loaders_Open_An_Embedded_Uri_Then_The_Resource_Is_Read()
	{
		//Act
		using var stream = await AppDataUriEvaluator.ToStream(new Uri($"embedded://{AssemblyName}/(assembly).Assets.embedded%20probe.txt"), TestContext.Current.CancellationToken);

		//Assert
		ReadText(stream).Should().Be(Content);
	}

	[Fact]
	public async Task When_The_Image_Loaders_Open_A_Missing_Embedded_Uri_Then_The_Log_Names_The_Resource_And_The_Assembly()
	{
		//Arrange
		var log = new Recorder();
		var before = LoggerFactory.ExternalLoggerFactory;
		LoggerFactory.ExternalLoggerFactory = log;
		try
		{
			//Act
			await Assert.ThrowsAsync<FileNotFoundException>(() => AppDataUriEvaluator.ToStream(new Uri($"embedded://{AssemblyName}/(assembly).Assets.missing.png"), TestContext.Current.CancellationToken));
			await Assert.ThrowsAsync<FileNotFoundException>(() => AppDataUriEvaluator.ToStream(new Uri("embedded://No.Such.Assembly/Some.Resource.png"), TestContext.Current.CancellationToken));
		}
		finally
		{
			LoggerFactory.ExternalLoggerFactory = before;
		}

		//Assert
		var entries = log.Entries.Where(static entry => entry.Category == typeof(AppDataUriEvaluator).FullName).ToArray();
		entries.Should().HaveCount(2);
		entries.Should().OnlyContain(entry => entry.Level == LogLevel.Warning);
		entries[0].Message.Should().Contain($"'{AssemblyName}.Assets.missing.png'").And.Contain($"'{AssemblyName}'");
		entries[1].Message.Should().Contain("'Some.Resource.png'").And.Contain("'No.Such.Assembly'");
	}

	private static string ReadText(Stream stream)
	{
		using var reader = new StreamReader(stream);
		return reader.ReadToEnd();
	}

	private sealed class Recorder : IExternalLoggerFactory
	{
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
