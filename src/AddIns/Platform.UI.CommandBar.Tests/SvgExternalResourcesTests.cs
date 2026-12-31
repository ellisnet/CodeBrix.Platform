using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Svg;
using Microsoft.UI.Xaml.Media.Imaging;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.CommandBar.Tests;

/// <summary>
/// The Svg add-in's switch for what a document links to outside itself, <c>SvgProvider.EnableExternalResources</c>. Every
/// document here is blue, and red where the picture it links to is drawn.
/// </summary>
public sealed class SvgExternalResourcesTests : IDisposable
{
	private const string RedDocument = "<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24'><rect id='r' width='24' height='24' fill='#FF0000'/></svg>";

	private static readonly GfxColor Red = new(0xFF, 0x00, 0x00, 0xFF);
	private static readonly GfxColor Blue = new(0x00, 0x00, 0xFF, 0xFF);

	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

	private readonly string _file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.svg");

	//One switch for the process, and the tests of this assembly run one after the other (AssemblyInfo.cs).
	private readonly bool _before = SvgProvider.EnableExternalResources;

	/// <inheritdoc />
	public void Dispose()
	{
		SvgProvider.EnableExternalResources = _before;
		File.Delete(_file);
	}

	[Fact]
	public void external_resources_are_enabled_by_default()
		=> SvgProvider.EnableExternalResources.Should().BeTrue();

	[Theory]
	[InlineData("<image width='24' height='24' xlink:href='{0}'/>", true)]
	[InlineData("<image width='24' height='24' xlink:href='{0}'/>", false)]
	[InlineData("<use xlink:href='{0}#r'/>", true)]
	[InlineData("<use xlink:href='{0}#r'/>", false)]
	public async Task a_web_address_in_a_document_is_asked_only_when_enabled(string body, bool enabled)
	{
		//Arrange
		//The server names no media type, so an <image> gets a picture that is known by its bytes.
		using var server = new LoopbackWebServer(body.StartsWith("<image", StringComparison.Ordinal) ? RedPng() : Encoding.UTF8.GetBytes(RedDocument));
		SvgProvider.EnableExternalResources = enabled;
		var provider = new SvgProvider(new SvgImageSource());

		//Act
		var loaded = await provider.TryLoadSvgDataAsync(BlueDocumentWith(string.Format(body, server.UriOf("200/picture"))));

		//Assert
		//Left out is no failure: the document itself is loaded in both cases.
		loaded.Should().BeTrue();
		PixelAtCentre(provider).Should().Be(enabled ? Red : Blue);
		server.Asked.IsCompleted.Should().Be(enabled);
	}

	[Theory]
	[InlineData("<image width='24' height='24' xlink:href='{0}'/>", true)]
	[InlineData("<image width='24' height='24' xlink:href='{0}'/>", false)]
	[InlineData("<use xlink:href='{0}#r'/>", true)]
	[InlineData("<use xlink:href='{0}#r'/>", false)]
	public async Task a_file_named_in_a_document_is_read_only_when_enabled(string body, bool enabled)
	{
		//Arrange
		await File.WriteAllTextAsync(_file, RedDocument, TestContext.Current.CancellationToken);
		SvgProvider.EnableExternalResources = enabled;
		var provider = new SvgProvider(new SvgImageSource());

		//Act
		var loaded = await provider.TryLoadSvgDataAsync(BlueDocumentWith(string.Format(body, new Uri(_file).AbsoluteUri)));

		//Assert
		loaded.Should().BeTrue();
		PixelAtCentre(provider).Should().Be(enabled ? Red : Blue);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task links_that_stay_inside_the_document_work_either_way(bool enabled)
	{
		//Arrange
		var data = $"data:image/svg+xml;base64,{Convert.ToBase64String(Encoding.UTF8.GetBytes(RedDocument))}";
		SvgProvider.EnableExternalResources = enabled;
		var withData = new SvgProvider(new SvgImageSource());
		var withReference = new SvgProvider(new SvgImageSource());

		//Act
		await withData.TryLoadSvgDataAsync(BlueDocumentWith($"<image width='24' height='24' xlink:href='{data}'/>"));
		await withReference.TryLoadSvgDataAsync(BlueDocumentWith("<defs><rect id='own' width='24' height='24' fill='#FF0000'/></defs><use xlink:href='#own'/>"));

		//Assert
		PixelAtCentre(withData).Should().Be(Red);
		PixelAtCentre(withReference).Should().Be(Red);
	}

	[Fact]
	public async Task the_switch_counts_for_the_next_document_and_not_for_one_that_is_parsed()
	{
		//Arrange
		await File.WriteAllTextAsync(_file, RedDocument, TestContext.Current.CancellationToken);
		var document = BlueDocumentWith($"<image width='24' height='24' xlink:href='{new Uri(_file).AbsoluteUri}'/>");
		var provider = new SvgProvider(new SvgImageSource());
		await provider.TryLoadSvgDataAsync(document);

		//Act
		SvgProvider.EnableExternalResources = false;
		var before = PixelAtCentre(provider);
		await provider.TryLoadSvgDataAsync(document);

		//Assert
		before.Should().Be(Red);
		PixelAtCentre(provider).Should().Be(Blue);
	}

	[Fact]
	public async Task the_address_the_application_gives_a_source_is_fetched_when_disabled()
	{
		//Arrange
		using var linked = new LoopbackWebServer(Encoding.UTF8.GetBytes(RedDocument));
		using var server = new LoopbackWebServer(BlueDocumentWith($"<image width='24' height='24' xlink:href='{linked.UriOf("200/picture")}'/>"));
		SvgProvider.EnableExternalResources = false;
		var ended = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
		var image = new SvgImageSource();
		image.Opened += (_, _) => ended.TrySetResult("Opened");
		image.OpenFailed += (_, args) => ended.TrySetResult($"OpenFailed: {args.Status}");

		//Act
		image.UriSource = server.UriOf("200/picture");
		var result = await ended.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);

		//Assert
		result.Should().Be("Opened");
		linked.Asked.IsCompleted.Should().BeFalse();
	}

	private static byte[] BlueDocumentWith(string body) => Encoding.UTF8.GetBytes(
		"<svg xmlns='http://www.w3.org/2000/svg' xmlns:xlink='http://www.w3.org/1999/xlink' width='24' height='24'>"
		+ $"<rect width='24' height='24' fill='#0000FF'/>{body}</svg>");

	private static byte[] RedPng()
	{
		using var bitmap = new GfxBitmap(24, 24);
		bitmap.Erase(Red);
		using var data = bitmap.Encode(GfxEncodedImageFormat.Png, 100);
		return data.ToArray();
	}

	private static GfxColor PixelAtCentre(SvgProvider provider)
	{
		var picture = (GfxPicture)provider.TryGetLoadedDataAsPictureAsync()!;
		using var bitmap = new GfxBitmap(24, 24);
		using var canvas = new GfxCanvas(bitmap);
		canvas.Clear(GfxColors.Transparent);
		canvas.DrawPicture(picture);
		return bitmap.GetPixel(12, 12);
	}
}
