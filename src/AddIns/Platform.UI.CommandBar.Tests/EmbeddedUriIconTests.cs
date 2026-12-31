using System;
using System.Threading.Tasks;
using CodeBrix.Platform.UI.Svg;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SilverAssertions;
using Windows.Foundation;
using Xunit;

namespace CodeBrix.Platform.UI.CommandBar.Tests;

/// <summary>
/// The framework's own <c>embedded://</c> scheme as a source of artwork: an <c>SvgImageSource</c> loads it, and an icon
/// handed such a URI passes it on to its image source. The add-in's <c>cb-res://</c> scheme is a separate one.
/// </summary>
public class EmbeddedUriIconTests
{
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

	private static Uri EmbeddedUri(string fileName)
		=> new($"embedded://{IconFixtures.AssemblyName}/(assembly).Fixtures.{fileName}");

	[Fact]
	public async Task an_SvgImageSource_loads_an_embedded_uri()
	{
		//Arrange
		var image = new SvgImageSource { RasterizePixelWidth = 24, RasterizePixelHeight = 24 };
		var status = new TaskCompletionSource<SvgImageSourceLoadStatus>();
		image.Opened += (_, _) => status.TrySetResult(SvgImageSourceLoadStatus.Success);
		image.OpenFailed += (_, args) => status.TrySetResult(args.Status);

		//Act
		image.UriSource = EmbeddedUri(IconFixtures.MonochromeSvg);
		var result = await status.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		await WaitUntilAsync(() => SvgProvider.GetRasterizedPixelSize(image) != default); //Opened comes before the bitmap

		//Assert
		result.Should().Be(SvgImageSourceLoadStatus.Success);
		SvgProvider.GetRasterizedPixelSize(image).Should().Be(new Size(24, 24));
	}

	[Theory]
	[InlineData("(assembly).Fixtures.missing.svg")]
	[InlineData("missing-assembly")]
	public async Task an_SvgImageSource_stays_empty_when_the_resource_or_the_assembly_is_missing(string missing)
	{
		//Arrange
		var uri = missing == "missing-assembly"
			? new Uri("embedded://No.Such.Assembly/Some.Resource.svg")
			: new Uri($"embedded://{IconFixtures.AssemblyName}/{missing}");
		var image = new SvgImageSource { RasterizePixelWidth = 24, RasterizePixelHeight = 24 };
		var missingFile = new SvgImageSource { RasterizePixelWidth = 24, RasterizePixelHeight = 24 };

		//Act
		var opened = await OpenAsync(image, uri);
		var fileOpened = await OpenAsync(missingFile, IconFixtures.FileUri("missing.svg"));

		//Assert
		//Exactly what an unreadable file does: nothing is drawn and nothing is thrown.
		opened.Should().Be(fileOpened);
		SvgProvider.GetRasterizedPixelSize(image).Should().Be(SvgProvider.GetRasterizedPixelSize(missingFile));
		SvgProvider.GetRasterizedPixelSize(image).Should().Be(default(Size));
	}

	[Fact]
	public async Task an_SvgIconSource_draws_an_embedded_uri()
	{
		//Arrange
		IconRasterCache.Clear();
		var source = new SvgIconSource { Source = EmbeddedUri(IconFixtures.CurrentColorSvg), Size = 20d };

		//Act
		var icon = (SvgIcon)source.CreateIconElement();
		var image = icon.Source.Should().BeOfType<SvgImageSource>().Subject;
		await WaitUntilAsync(() => SvgProvider.GetRasterizedPixelSize(image) != default);

		//Assert
		icon.ResolvedUriSource.Should().Be(source.Source);
		image.UriSource.Should().Be(source.Source);
		SvgProvider.GetRasterizedPixelSize(image).Should().Be(new Size(20, 20));
	}

	[Fact]
	public async Task a_RasterIconSource_draws_an_embedded_uri()
	{
		//Arrange
		var source = new RasterIconSource { Source = EmbeddedUri(IconFixtures.AlphaPng), Size = 20d };

		//Act
		var icon = (RasterIcon)source.CreateIconElement();
		var image = FindImage(icon)!.Source.Should().BeOfType<BitmapImage>().Subject;
		await WaitUntilAsync(() => image.PixelWidth != 0);

		//Assert
		//The URI goes on as it is: no temporary file as for cb-res://, and no look for a scale-qualified neighbour.
		icon.ResolvedUriSource.Should().Be(source.Source);
		image.UriSource.Should().Be(source.Source);
		image.PixelWidth.Should().Be(8);
		image.PixelHeight.Should().Be(8);
	}

	/// <summary>Gives the source its URI and waits for the end of the load; says whether there is something to draw.</summary>
	private static async Task<bool> OpenAsync(SvgImageSource image, Uri uri)
	{
		var brush = new ImageBrush();
		var opened = new TaskCompletionSource();
		brush.ImageOpened += (_, _) => opened.TrySetResult();
		brush.ImageFailed += (_, _) => opened.TrySetResult();
		image.UriSource = uri;
		brush.ImageSource = image;
		await opened.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		return SvgProvider.GetRasterizedPixelSize(image) != default;
	}

	private static Image? FindImage(DependencyObject element)
	{
		if (element is Image image)
		{
			return image;
		}

		for (var i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
		{
			if (FindImage(VisualTreeHelper.GetChild(element, i)) is { } found)
			{
				return found;
			}
		}

		return null;
	}

	private static async Task WaitUntilAsync(Func<bool> condition)
	{
		var deadline = DateTime.UtcNow + Timeout;
		while (!condition() && DateTime.UtcNow < deadline)
		{
			await Task.Delay(10, TestContext.Current.CancellationToken);
		}
	}
}
