using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using CodeBrix.Platform.UI.Svg;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SilverAssertions;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Streams;
using Xunit;

namespace CodeBrix.Platform.UI.CommandBar.Tests;

/// <summary>
/// The framework's <c>SvgImageSource</c> and what it reports of a load. A document that cannot be fetched is reported
/// once, as <c>NetworkError</c>, wherever it should have come from; a load the source has given up is not reported. The
/// second half is an <c>ImageBrush</c> that gets the source while it loads. That the events arrive on the UI thread, what
/// an Image makes of them, and what is drawn are scenarios of the Svg UIReqs (SvgDocument.feature and SvgFetch.feature).
/// </summary>
public class SvgImageSourceWebTests
{
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

	//How long a second event, or any event of a load that must not report one, is waited for.
	private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);

	[Theory]
	[InlineData("200/picture", "Opened")]
	[InlineData("redirect/200/picture", "Opened")]
	[InlineData("200/page", "OpenFailed: InvalidFormat")]
	[InlineData("404/page", "OpenFailed: NetworkError")]
	[InlineData("500/page", "OpenFailed: NetworkError")]
	[InlineData("404/picture", "OpenFailed: NetworkError")]
	[InlineData("500/picture", "OpenFailed: NetworkError")]
	[InlineData("redirect/404/picture", "OpenFailed: NetworkError")]
	public async Task an_SvgImageSource_reports_the_answer_of_a_web_server_once(string answer, string expected)
	{
		//Arrange
		using var server = new LoopbackWebServer(IconFixtures.Bytes(IconFixtures.MonochromeSvg));
		var (image, events, ended) = CreateSource();

		//Act
		image.UriSource = server.UriOf(answer);
		await ended.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		await Task.Delay(Settle, TestContext.Current.CancellationToken);

		//Assert
		events.Should().Equal(expected);
	}

	[Theory]
	[InlineData("file")]
	[InlineData("ms-appx:///Assets/no-such-drawing.svg")]
	[InlineData("ms-appdata:///local/no-such-drawing.svg")]
	[InlineData("ms-appdata:///no-such-root/drawing.svg")]
	[InlineData("ms-appdata://local/drawing.svg")]
	[InlineData("embedded://CodeBrix.Platform.UI.CommandBar.Tests/(assembly).Fixtures.no-such-drawing.svg")]
	[InlineData("embedded://No.Such.Assembly/Some.Resource.svg")]
	[InlineData("refused connection")]
	public async Task an_SvgImageSource_reports_a_document_it_cannot_fetch_once(string uri)
	{
		//Arrange
		var (image, events, ended) = CreateSource();

		//Act
		image.UriSource = UriTo(uri);
		await ended.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		await Task.Delay(Settle, TestContext.Current.CancellationToken);

		//Assert
		events.Should().Equal("OpenFailed: NetworkError");
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task an_empty_UriSource_is_no_failure(string? uri)
	{
		//Arrange
		using var server = new LoopbackWebServer(IconFixtures.Bytes(IconFixtures.MonochromeSvg));
		var (image, events, ended) = CreateSource();
		image.UriSource = server.UriOf("200/picture");
		await ended.WaitAsync(Timeout, TestContext.Current.CancellationToken);

		//Act
		image.UriSource = uri is null ? null : new Uri(uri, UriKind.RelativeOrAbsolute);
		await Task.Delay(Settle, TestContext.Current.CancellationToken);

		//Assert
		events.Should().Equal("Opened");
		SvgProvider.GetRasterizedPixelSize(image).Should().Be(default(Size));
	}

	//The answer is on its way when the source gets something else; it is sent after that.
	[Theory]
	[InlineData("404/page", "another uri", "Opened")]
	[InlineData("200/picture", "another uri", "Opened")]
	[InlineData("404/page", "a missing file", "OpenFailed: NetworkError")]
	[InlineData("404/page", "nothing", "")]
	[InlineData("200/picture", "nothing", "")]
	[InlineData("404/page", "Dispose", "")]
	public async Task a_load_the_source_has_given_up_is_not_reported(string answer, string replacement, string expected)
	{
		//Arrange
		var answers = new TaskCompletionSource();
		using var slowServer = new LoopbackWebServer(IconFixtures.Bytes(IconFixtures.MonochromeSvg), answers.Task);
		using var server = new LoopbackWebServer(IconFixtures.Bytes(IconFixtures.CurrentColorSvg));
		var (image, events, _) = CreateSource();
		image.UriSource = slowServer.UriOf(answer);
		await slowServer.Asked.WaitAsync(Timeout, TestContext.Current.CancellationToken);

		//Act
		switch (replacement)
		{
			case "another uri":
				image.UriSource = server.UriOf("200/picture");
				break;
			case "a missing file":
				image.UriSource = UriTo("file");
				break;
			case "nothing":
				image.UriSource = null;
				break;
			default:
				image.Dispose();
				break;
		}

		answers.SetResult();
		var deadline = DateTime.UtcNow + Timeout;
		while (expected != "" && events.IsEmpty && DateTime.UtcNow < deadline)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		await Task.Delay(Settle, TestContext.Current.CancellationToken);

		//Assert
		string.Join(", ", events).Should().Be(expected);
	}

	[Fact]
	public async Task a_document_that_is_unloaded_while_it_is_parsed_is_not_reported()
	{
		//Arrange
		//A long document, so that the parse is still running when the provider is unloaded.
		var document = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\">");
		document.Insert(document.Length, "<path d=\"M0 0 L5 5 L9 1 Z\"/>", 20_000).Append("</svg>");
		var (image, events, _) = CreateSource();
		var provider = new SvgProvider(image);

		//Act
		var load = provider.TryLoadSvgDataAsync(Encoding.UTF8.GetBytes(document.ToString()));
		provider.Unload();
		var loaded = await load.WaitAsync(Timeout, TestContext.Current.CancellationToken);

		//Assert
		loaded.Should().BeFalse();
		provider.IsParsed.Should().BeFalse();
		events.Should().BeEmpty();
	}

	//The example of the OpenFailed event in Microsoft's documentation.
	[Fact]
	public async Task the_handler_of_a_failure_can_give_the_source_a_fallback()
	{
		//Arrange
		using var server = new LoopbackWebServer(IconFixtures.Bytes(IconFixtures.MonochromeSvg));
		var (image, events, _) = CreateSource();
		var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		image.Opened += (_, _) => opened.TrySetResult();
		image.OpenFailed += (sender, _) => sender.UriSource = server.UriOf("200/picture");

		//Act
		image.UriSource = UriTo("file");
		await opened.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		await Task.Delay(Settle, TestContext.Current.CancellationToken);

		//Assert
		events.Should().Equal("OpenFailed: NetworkError", "Opened");
	}

	//A new subscriber makes the source start again; the brush is that, and gets the source before the answer is there.
	[Theory]
	[InlineData("200/picture", "Opened, brush ImageOpened")]
	[InlineData("redirect/200/picture", "Opened, brush ImageOpened")]
	[InlineData("200/page", "OpenFailed: InvalidFormat, brush ImageFailed")]
	[InlineData("404/page", "OpenFailed: NetworkError, brush ImageFailed")]
	[InlineData("no-http", "OpenFailed: NetworkError, brush ImageFailed")]
	public async Task an_ImageBrush_that_gets_the_source_while_it_loads_gets_the_picture_or_the_failure_once(string answer, string expected)
	{
		//Arrange
		var answers = new TaskCompletionSource();
		using var server = new LoopbackWebServer(IconFixtures.Bytes(IconFixtures.MonochromeSvg), answers.Task);
		var (image, events, _) = CreateSource();
		image.UriSource = server.UriOf(answer);
		await server.Asked.WaitAsync(Timeout, TestContext.Current.CancellationToken);

		//Act
		var brush = CreateBrush(image, events, "brush");
		answers.SetResult();
		await brush.Ended.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		await Task.Delay(Settle, TestContext.Current.CancellationToken);

		//Assert
		string.Join(", ", events).Should().Be(expected);
	}

	[Theory]
	[InlineData("file")]
	[InlineData("refused connection")]
	public async Task an_ImageBrush_that_gets_a_source_after_it_has_failed_fails_and_the_source_does_not_report_again(string uri)
	{
		//Arrange
		var (image, events, ended) = CreateSource();
		image.UriSource = UriTo(uri);
		await ended.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		await Task.Delay(Settle, TestContext.Current.CancellationToken);

		//Act
		var brush = CreateBrush(image, events, "brush");
		await brush.Ended.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		await Task.Delay(Settle, TestContext.Current.CancellationToken);

		//Assert
		events.Should().Equal("OpenFailed: NetworkError", "brush ImageFailed");
	}

	[Fact]
	public async Task a_rasterize_size_set_while_the_source_loads_is_used_for_the_document()
	{
		//Arrange
		var answers = new TaskCompletionSource();
		using var server = new LoopbackWebServer(IconFixtures.Bytes(IconFixtures.MonochromeSvg), answers.Task);
		var (image, events, ended) = CreateSource();
		image.UriSource = server.UriOf("200/picture");
		await server.Asked.WaitAsync(Timeout, TestContext.Current.CancellationToken);

		//Act
		image.RasterizePixelWidth = 24;
		image.RasterizePixelHeight = 24;
		answers.SetResult();
		await ended.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		await Task.Delay(Settle, TestContext.Current.CancellationToken);

		//Assert
		events.Should().Equal("Opened");
		SvgProvider.GetRasterizedPixelSize(image).Should().Be(new Size(24, 24));
	}

	private static (SvgImageSource Image, ConcurrentQueue<string> Events, Task Ended) CreateSource()
	{
		var events = new ConcurrentQueue<string>();
		var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var image = new SvgImageSource();
		image.Opened += (_, _) => End("Opened");
		image.OpenFailed += (_, args) => End($"OpenFailed: {args.Status}");
		return (image, events, ended.Task);

		void End(string name)
		{
			events.Enqueue(name);
			ended.TrySetResult();
		}
	}

	//One load after the other: each has to end before the next, and none may be taken for cancelled.
	[Fact]
	public async Task every_file_stream_given_to_one_source_is_loaded()
	{
		//Arrange
		var file = await StorageFile.GetFileFromPathAsync(IconFixtures.FileUri(IconFixtures.MonochromeSvg).LocalPath);
		var (image, events, _) = CreateSource();

		//Act
		for (var i = 0; i < 20; i++)
		{
			(await image.SetSourceAsync(await file.OpenReadAsync())).Should().Be(SvgImageSourceLoadStatus.Success);
		}

		//Assert
		events.Should().Equal(Enumerable.Repeat("Opened", 20));
	}

	[Theory]
	[InlineData("200/picture", "Opened")]
	[InlineData("404/page", "OpenFailed: NetworkError")]
	public async Task the_stream_counts_when_it_is_given_after_the_uri(string answer, string first)
	{
		//Arrange
		using var server = new LoopbackWebServer(IconFixtures.Bytes(IconFixtures.MonochromeSvg));
		var (image, events, ended) = CreateSource();
		image.UriSource = server.UriOf(answer);
		await ended.WaitAsync(Timeout, TestContext.Current.CancellationToken);

		//Act
		//Not the document of the URI, so that the result says which one was loaded.
		var noDrawing = await image.SetSourceAsync(StreamOf("This is not a drawing."));
		var drawing = await image.SetSourceAsync(StreamOf(IconFixtures.Text(IconFixtures.CurrentColorSvg)));

		//Assert
		noDrawing.Should().Be(SvgImageSourceLoadStatus.InvalidFormat);
		drawing.Should().Be(SvgImageSourceLoadStatus.Success);
		events.Should().Equal(first, "OpenFailed: InvalidFormat", "Opened");
	}

	[Fact]
	public async Task the_uri_counts_when_it_is_set_after_a_stream()
	{
		//Arrange
		var (image, events, _) = CreateSource();
		image.RasterizePixelWidth = 24;
		image.RasterizePixelHeight = 24;
		await image.SetSourceAsync(StreamOf(IconFixtures.Text(IconFixtures.MonochromeSvg)));

		//Act
		image.UriSource = UriTo("file");
		await Task.Delay(Settle, TestContext.Current.CancellationToken);

		//Assert
		events.Should().Equal("Opened", "OpenFailed: NetworkError");
		SvgProvider.GetRasterizedPixelSize(image).Should().Be(default(Size));
	}

	private static IRandomAccessStream StreamOf(string text) => new MemoryStream(Encoding.UTF8.GetBytes(text)).AsRandomAccessStream();

	/// <summary>A brush of the source, whose events go into the same list.</summary>
	private static (ImageBrush Brush, Task Ended) CreateBrush(SvgImageSource image, ConcurrentQueue<string> events, string name)
	{
		var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var brush = new ImageBrush();
		brush.ImageOpened += (_, _) => End("ImageOpened");
		brush.ImageFailed += (_, _) => End("ImageFailed");
		brush.ImageSource = image;
		return (brush, ended.Task);

		void End(string what)
		{
			events.Enqueue($"{name} {what}");
			ended.TrySetResult();
		}
	}

	private static Uri UriTo(string uri) => uri switch
	{
		"file" => IconFixtures.FileUri("no-such-drawing.svg"),
		"refused connection" => RefusedUri(),
		_ => new Uri(uri),
	};

	/// <summary>An address on this machine where nobody listens: the port of a listener that has stopped.</summary>
	private static Uri RefusedUri()
	{
		using var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		return new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/drawing.svg");
	}
}
