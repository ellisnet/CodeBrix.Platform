#nullable enable

using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SilverAssertions;
using Windows.Foundation;
using Xunit;

namespace CodeBrix.Platform.UI.Headless.Tests;

/// <summary>
/// An <c>embedded://</c> URI as the source of a picture: BitmapImage (through an ImageBrush, which opens it as an Image
/// does) and LoadedImageSurface. SvgImageSource needs the Svg add-in; its tests are in the CommandBar add-in's suite.
/// The rules of the scheme are tested in Platform.UI.Core.Tests (EmbeddedResourceSchemeTests); a scenario of the Core
/// UIReqs (Image.feature) draws a picture from a running application's own assembly.
/// </summary>
public class EmbeddedImageSourceTests
{
	//4 by 2 pixels: the left half red, the right half blue.
	private const string Picture = "(assembly).Assets.two-colours.png";

	private static readonly string AssemblyName = typeof(EmbeddedImageSourceTests).Assembly.GetName().Name!;

	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

	[Fact]
	public async Task When_A_BitmapImage_Has_An_Embedded_Uri_Then_The_Picture_Opens()
	{
		//Arrange
		var uri = new Uri($"embedded://{AssemblyName}/{Picture}");
		var image = new BitmapImage(uri);

		//Act
		var failure = await OpenAsync(image);

		//Assert
		failure.Should().BeNull();
		image.UriSource.Should().BeSameAs(uri);
		image.PixelWidth.Should().Be(4);
		image.PixelHeight.Should().Be(2);
	}

	[Theory]
	[InlineData("embedded://CodeBrix.Platform.UI.Headless.Tests/(assembly).Assets.missing.png", "CodeBrix.Platform.UI.Headless.Tests.Assets.missing.png")]
	[InlineData("embedded://No.Such.Assembly/Some.Resource.png", "No.Such.Assembly")]
	public async Task When_The_Resource_Or_The_Assembly_Is_Missing_Then_The_BitmapImage_Fails_As_For_A_Missing_File(string uri, string named)
	{
		//Arrange
		var image = new BitmapImage(new Uri(uri));
		var missingFile = new BitmapImage(new Uri("file:///no/such/folder/missing.png"));

		//Act
		var failure = await OpenAsync(image);
		var fileFailure = await OpenAsync(missingFile);

		//Assert
		failure.Should().Contain(named);
		fileFailure.Should().NotBeNull();
		image.PixelWidth.Should().Be(missingFile.PixelWidth);
	}

	[Fact]
	public void When_Xaml_Gives_An_Image_An_Embedded_Uri_Then_The_Source_Keeps_It()
	{
		//Act
		var picture = Load($"embedded://{AssemblyName}/{Picture}");
		var drawing = Load($"embedded://{AssemblyName}/(assembly).Assets.drawing.svg");

		//Assert
		picture.Source.Should().BeOfType<BitmapImage>().Which.UriSource.OriginalString.Should().Be($"embedded://{AssemblyName}/{Picture}");
		drawing.Source.Should().BeOfType<SvgImageSource>().Which.UriSource.OriginalString.Should().Be($"embedded://{AssemblyName}/(assembly).Assets.drawing.svg");

		static Image Load(string source)
			=> (Image)XamlReader.Load($"<Image xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Source=\"{source}\" />");
	}

	[Fact]
	public async Task When_A_LoadedImageSurface_Has_An_Embedded_Uri_Then_The_Picture_Loads()
	{
		//Arrange
		var deadline = DateTime.UtcNow + Timeout;

		//Act
		//LoadCompleted can be raised before a caller has subscribed to it, so the size is watched instead.
		using var surface = LoadedImageSurface.StartLoadFromUri(new Uri($"embedded://{AssemblyName}/{Picture}"));
		while (surface.DecodedSize == default && DateTime.UtcNow < deadline)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}

		//Assert
		surface.DecodedSize.Should().Be(new Size(4, 2));
	}

	[Fact]
	public async Task When_The_Assembly_Is_Missing_Then_The_LoadedImageSurface_Fails_As_For_A_Missing_File()
	{
		//Arrange
		const string missing = "Missing.Assembly.Of.A.Surface";
		using var subscribed = new ManualResetEventSlim();
		var statuses = new ConcurrentQueue<LoadedImageSourceLoadStatus>();
		var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		//The load starts at once on another thread; the runtime's question for the assembly holds it until LoadCompleted
		//has its handler.
		Assembly? Hold(object? sender, ResolveEventArgs args)
		{
			if (args.Name.StartsWith(missing, StringComparison.OrdinalIgnoreCase))
			{
				subscribed.Wait(Timeout);
			}

			return null;
		}

		AppDomain.CurrentDomain.AssemblyResolve += Hold;
		try
		{
			//Act
			using var surface = LoadedImageSurface.StartLoadFromUri(new Uri($"embedded://{missing}/Some.Resource.png"));
			surface.LoadCompleted += (_, args) =>
			{
				statuses.Enqueue(args.Status);
				completed.TrySetResult();
			};
			subscribed.Set();
			await completed.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

			//Assert
			surface.DecodedSize.Should().Be(default(Size));
		}
		finally
		{
			AppDomain.CurrentDomain.AssemblyResolve -= Hold;
		}

		statuses.TryPeek(out var first).Should().BeTrue();
		first.Should().Be(LoadedImageSourceLoadStatus.NetworkError);
	}

	/// <summary>Opens the picture as an element does; returns the failure message, or null when it opened.</summary>
	private static async Task<string?> OpenAsync(BitmapImage image)
	{
		var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
		image.ImageOpened += (_, _) => result.TrySetResult(null);
		image.ImageFailed += (_, args) => result.TrySetResult(args.ErrorMessage);
		var brush = new ImageBrush { ImageSource = image };

		var failure = await result.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		GC.KeepAlive(brush);
		return failure;
	}
}
