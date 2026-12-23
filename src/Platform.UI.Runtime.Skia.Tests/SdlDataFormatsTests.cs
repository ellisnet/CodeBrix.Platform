using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using SilverAssertions;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences how data packages become the formats other applications know, and back. The clipboard and the drop targets
/// share these rules.
/// </summary>
public sealed class SdlDataFormatsTests : IDisposable
{
	private readonly string _folder = Directory.CreateTempSubdirectory("codebrix-formats").FullName;

	public void Dispose() => Directory.Delete(_folder, recursive: true);

	[Fact]
	public async Task text_goes_under_every_name_it_is_known_by()
	{
		//Arrange
		var package = new DataPackage();
		package.SetText("Ölberg");

		//Act
		var offer = await SdlDataFormats.CreateOfferAsync(package.GetView());

		//Assert
		offer.Select(entry => entry.MimeType).Should().Equal(
			"text/plain;charset=utf-8", "UTF8_STRING", "text/plain;charset=utf-16", "UTF16_STRING", "text/plain", "TEXT", "STRING");
		BytesOf(offer, "text/plain;charset=utf-8").Should().Equal(Encoding.UTF8.GetBytes("Ölberg"));
		BytesOf(offer, "text/plain;charset=utf-16").Should().Equal(Encoding.Unicode.GetBytes("Ölberg"));
		BytesOf(offer, "STRING").Should().Equal(Encoding.Latin1.GetBytes("Ölberg"));
	}

	[Fact]
	public async Task a_link_goes_as_text()
	{
		//Arrange
		var package = new DataPackage();
		package.SetWebLink(new Uri("https://example.org/a%20b"));

		//Act
		var offer = await SdlDataFormats.CreateOfferAsync(package.GetView());

		//Assert
		Encoding.UTF8.GetString(BytesOf(offer, "text/plain")).Should().Be("https://example.org/a%20b");
	}

	[Fact]
	public async Task html_files_and_custom_formats_go_under_their_names()
	{
		//Arrange
		var file = Path.Combine(_folder, "My Models+100% #1.txt");
		File.WriteAllText(file, "");
		var package = new DataPackage();
		package.SetHtmlFormat("<b>é</b>");
		package.SetStorageItems([StorageFile.GetFileFromPath(file), new StorageFolder(_folder)]);
		package.SetData("application/x-own", new byte[] { 1, 2, 3 });
		package.SetData("application/x-own-text", "ü");
		package.SetData("not for others", new object());

		//Act
		var offer = await SdlDataFormats.CreateOfferAsync(package.GetView());

		//Assert
		offer.Select(entry => entry.MimeType).Should().BeEquivalentTo(["text/html", "text/uri-list", "application/x-own", "application/x-own-text"]);
		Encoding.UTF8.GetString(BytesOf(offer, "text/html")).Should().Be("<b>é</b>");
		BytesOf(offer, "application/x-own").Should().Equal(1, 2, 3);
		BytesOf(offer, "application/x-own-text").Should().Equal(0xC3, 0xBC);
		SdlDataFormats.ParseUriList(Encoding.UTF8.GetString(BytesOf(offer, "text/uri-list"))).Should().Equal(file, _folder);
	}

	[Fact]
	public async Task a_format_that_fails_does_not_cost_the_others()
	{
		//Arrange
		var package = new DataPackage();
		package.SetText("kept");
		package.SetDataProvider(StandardDataFormats.Html, new DataProviderHandler(_ => throw new InvalidOperationException("no")));

		//Act
		var offer = await SdlDataFormats.CreateOfferAsync(package.GetView());

		//Assert
		Encoding.UTF8.GetString(BytesOf(offer, "UTF8_STRING")).Should().Be("kept");
		offer.Should().NotContain(entry => entry.MimeType == "text/html");
	}

	[Fact]
	public async Task an_empty_package_offers_nothing()
	{
		//Act
		var offer = await SdlDataFormats.CreateOfferAsync(new DataPackage().GetView());

		//Assert
		offer.Should().BeEmpty();
	}

	[Fact]
	public async Task the_best_text_is_taken()
	{
		//Arrange - a program whose plain formats have lost the characters they do not know.
		var data = new Dictionary<string, byte[]>
		{
			["TARGETS"] = [],
			["STRING"] = "?"u8.ToArray(),
			["text/plain"] = "?"u8.ToArray(),
			["text/plain;charset=UTF-8"] = "日本\0"u8.ToArray(),
		};

		//Act
		var view = Read(data);

		//Assert
		(await view.GetTextAsync()).Should().Be("日本");
		view.AvailableFormats.Should().NotContain("TARGETS").And.Contain("STRING");
	}

	[Fact]
	public async Task data_can_be_had_as_bytes_under_its_own_name()
	{
		//Arrange
		var data = new Dictionary<string, byte[]> { ["application/x-own"] = [1, 2, 3] };

		//Act
		var bytes = await Read(data).GetDataAsync("application/x-own");

		//Assert
		((byte[])bytes).Should().Equal(1, 2, 3);
	}

	[Fact]
	public async Task html_and_pictures_have_the_frameworks_names_too()
	{
		//Arrange - a browser that writes HTML as UTF-16 with a byte order mark.
		var data = new Dictionary<string, byte[]>
		{
			["text/html"] = [0xFF, 0xFE, .. Encoding.Unicode.GetBytes("<i>x</i>")],
			["image/jpeg"] = [9, 9],
			["image/png"] = [7, 8],
		};

		//Act
		var view = Read(data);
		using var picture = await (await view.GetBitmapAsync()).OpenReadAsync();

		//Assert
		(await view.GetHtmlFormatAsync()).Should().Be("<i>x</i>");
		picture.ContentType.Should().Be("image/png");
		picture.Size.Should().Be(2);
	}

	[Theory]
	[InlineData("image/tiff", "image/tiff")]
	[InlineData("image/tiff image/png", "image/png")]
	public async Task a_tiff_picture_is_taken_only_when_there_is_no_better_one(string offered, string expected)
	{
		//Arrange
		var data = offered.Split(' ').ToDictionary(static type => type, static _ => new byte[] { 1 });

		//Act
		using var picture = await (await Read(data).GetBitmapAsync()).OpenReadAsync();

		//Assert
		picture.ContentType.Should().Be(expected);
	}

	[Fact]
	public async Task dropped_and_pasted_files_are_storage_items()
	{
		//Arrange
		var file = Path.Combine(_folder, "Ölberg.pdf");
		File.WriteAllText(file, "");
		var data = new Dictionary<string, byte[]>
		{
			["text/uri-list"] = Encoding.UTF8.GetBytes($"# comment\r\n{new Uri(file).AbsoluteUri}\r\nfile://localhost{_folder}\r\nfile:///not/there\r\nhttps://example.org\r\n\0"),
		};

		//Act
		var items = await Read(data).GetStorageItemsAsync();

		//Assert
		items.Select(item => item.Path).Should().Equal(file, _folder);
		items[0].Should().BeOfType<StorageFile>();
		items[1].Should().BeOfType<StorageFolder>();
	}

	[Theory]
	[InlineData("file:///a/My%20Models", "/a/My Models")]
	[InlineData("file://localhost/a/b", "/a/b")]
	[InlineData("file:/a/b", "/a/b")]
	[InlineData("file://a/b", "/a/b")]
	[InlineData("file:///a/1+1", "/a/1+1")]
	[InlineData("FILE:///a/b", "/a/b")]
	[InlineData("file:///a/b\0", "/a/b")]
	public void every_way_to_write_a_file_uri_is_understood(string line, string expected)
	{
		//Act
		var paths = SdlDataFormats.ParseUriList(line);

		//Assert
		paths.Should().Equal(expected);
	}

	private static byte[] BytesOf(IReadOnlyList<SdlDataEntry> offer, string mimeType)
		=> offer.Single(entry => entry.MimeType == mimeType).Bytes;

	private static DataPackageView Read(Dictionary<string, byte[]> data)
		=> SdlDataFormats.CreatePackage(data.Keys, data.GetValueOrDefault, mimeType => Task.FromResult(data.GetValueOrDefault(mimeType))).GetView();
}
