#nullable enable

using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Headless.Tests;

/// <summary>
/// BitmapImage and the status of a web server's answer: an error is a failed fetch, whatever its body is. The same for
/// LoadedImageSurface is tested in LoadedImageSurfaceTests, and for SvgImageSource in the CommandBar add-in's suite.
/// </summary>
public class BitmapImageWebTests
{
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

	//How long a second event is waited for after the first.
	private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(250);

	[Theory]
	[InlineData("404/page", "404")]
	[InlineData("500/page", "500")]
	[InlineData("404/picture", "404")]
	[InlineData("500/picture", "500")]
	[InlineData("redirect/404/picture", "404")]
	public async Task When_A_Web_Server_Answers_With_An_Error_Then_ImageFailed_Is_Raised_Once_And_Names_It(string answer, string named)
	{
		//Act
		var (image, events) = await LoadAsync(answer);

		//Assert
		events.Should().ContainSingle().Which.Should().StartWith("ImageFailed").And.Contain(named);
		image.PixelWidth.Should().Be(0);
	}

	[Theory]
	[InlineData("200/picture")]
	[InlineData("redirect/200/picture")]
	public async Task When_A_Web_Server_Answers_With_A_Picture_Then_ImageOpened_Is_Raised_Once(string answer)
	{
		//Act
		var (image, events) = await LoadAsync(answer);

		//Assert
		events.Should().Equal("ImageOpened");
		image.PixelWidth.Should().Be(4);
		image.PixelHeight.Should().Be(2);
	}

	//An address that names no application data folder is refused; the caller that sets it gets the event, not an exception.
	[Theory]
	[InlineData("ms-appdata:///no-such-root/picture.png")]
	[InlineData("ms-appdata://local/picture.png")]
	public async Task When_The_Uri_Names_No_Application_Data_Folder_Then_ImageFailed_Is_Raised_Once(string uri)
	{
		//Act
		var (image, events) = await LoadAsync(new Uri(uri));

		//Assert
		events.Should().ContainSingle().Which.Should().StartWith("ImageFailed");
		image.PixelWidth.Should().Be(0);
	}

	private static async Task<(BitmapImage Image, string[] Events)> LoadAsync(string answer)
	{
		using var server = new LoopbackWebServer(LoadedImageSurfaceTests.ReadPicture());
		return await LoadAsync(server.UriOf(answer));
	}

	/// <summary>Loads the picture through an ImageBrush, which opens it as an Image does, and returns every event.</summary>
	private static async Task<(BitmapImage Image, string[] Events)> LoadAsync(Uri uri)
	{
		var events = new ConcurrentQueue<string>();
		var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var image = new BitmapImage(uri);
		image.ImageOpened += (_, _) => End("ImageOpened");
		image.ImageFailed += (_, args) => End($"ImageFailed: {args.ErrorMessage}");
		var brush = new ImageBrush { ImageSource = image };

		await ended.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		await Task.Delay(Settle, TestContext.Current.CancellationToken);
		GC.KeepAlive(brush);
		return (image, events.ToArray());

		void End(string name)
		{
			events.Enqueue(name);
			ended.TrySetResult();
		}
	}
}
