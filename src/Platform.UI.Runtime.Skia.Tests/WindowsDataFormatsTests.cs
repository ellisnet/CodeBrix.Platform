using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CodeBrix.Platform.UI.Runtime.Skia.Windows;
using SilverAssertions;
using Windows.ApplicationModel.DataTransfer;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the byte layouts the Windows head exchanges with other applications over the clipboard and by drag and drop.
/// </summary>
public class WindowsDataFormatsTests
{
	[Fact]
	public void a_file_list_survives_the_round_trip()
	{
		//Arrange
		string[] paths = [@"C:\My Models\Ölberg.pdf", @"\\server\share\a b", @"D:\𒀭.txt"];

		//Act
		var result = WindowsDataFormats.ParseDropFiles(WindowsDataFormats.CreateDropFiles(paths));

		//Assert
		result.Should().Equal(paths);
	}

	[Fact]
	public void a_file_list_has_the_layout_of_dropfiles()
	{
		//Act
		var data = WindowsDataFormats.CreateDropFiles(["ab"]);

		//Assert - offset of the names, point, "not client area", "wide", then "ab", NUL, NUL in UTF-16.
		data.Should().Equal([20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, (byte)'a', 0, (byte)'b', 0, 0, 0, 0, 0]);
	}

	[Fact]
	public void what_follows_the_end_of_a_file_list_is_ignored()
	{
		//Arrange - global memory is often larger than what was asked for.
		var data = WindowsDataFormats.CreateDropFiles(["ab"]).Concat(new byte[] { 1, 2, 3, 4 }).ToArray();

		//Act
		var result = WindowsDataFormats.ParseDropFiles(data);

		//Assert
		result.Should().Equal(["ab"]);
	}

	[Fact]
	public void a_file_list_in_the_old_character_set_is_read()
	{
		//Arrange
		byte[] data = [20, 0, 0, 0, .. new byte[16], (byte)'a', 0, (byte)'b', (byte)'c', 0, 0];

		//Act
		var result = WindowsDataFormats.ParseDropFiles(data);

		//Assert
		result.Should().Equal(["a", "bc"]);
	}

	[Fact]
	public void a_damaged_file_list_is_empty()
	{
		//Assert
		WindowsDataFormats.ParseDropFiles([20, 0, 0]).Should().BeEmpty();
		WindowsDataFormats.ParseDropFiles([255, 255, 255, 255, .. new byte[20]]).Should().BeEmpty();
	}

	[Theory]
	[InlineData(40, 32, 0, 0, 54)] // no compression
	[InlineData(40, 32, 3, 0, 66)] // three colour masks behind the short header
	[InlineData(124, 32, 3, 0, 138)] // the masks are inside the long header
	[InlineData(40, 8, 0, 0, 1078)] // a full palette
	[InlineData(40, 8, 0, 16, 118)] // a palette of 16 colours
	[InlineData(40, 24, 0x34363248, 2, 62)] // a compressed format (FOURCC) with a palette
	public void the_pixels_of_a_bitmap_are_found(int headerSize, int bitsPerPixel, int compression, int usedColors, int expectedOffset)
	{
		//Arrange
		var dib = CreateDib(headerSize, bitsPerPixel, compression, usedColors, length: 2000);

		//Act
		var file = WindowsDataFormats.ToBmpFile(dib);

		//Assert
		file.Should().NotBeNull();
		file!.Length.Should().Be(dib.Length + 14);
		file[0].Should().Be((byte)'B');
		file[1].Should().Be((byte)'M');
		BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(2)).Should().Be(file.Length);
		BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(10)).Should().Be(expectedOffset);
		file[14..].Should().Equal(dib);
	}

	[Fact]
	public void a_damaged_bitmap_gives_no_file()
	{
		//Assert
		WindowsDataFormats.ToBmpFile(new byte[40]).Should().BeNull();
		WindowsDataFormats.ToBmpFile(CreateDib(40, 8, 0, 0, length: 500)).Should().BeNull();
		WindowsDataFormats.ToBmpFile(CreateDib(12, 24, 0, 0, length: 500)).Should().BeNull();
	}

	[Fact]
	public void a_bmp_file_goes_on_the_clipboard_without_its_first_header()
	{
		//Arrange
		var dib = CreateDib(40, 32, 0, 0, length: 100);

		//Act
		var result = WindowsDataFormats.ToDib(WindowsDataFormats.ToBmpFile(dib)!);

		//Assert
		result.Should().Equal(dib);
	}

	[Fact]
	public async Task text_is_written_at_once()
	{
		//Arrange
		var package = CreatePackage();
		package.SetText("Ö𒀭");

		//Act - the clipboard is set when Clipboard.SetContent returns, so nothing may be left for later.
		var writing = WindowsDataFormats.WriteAsync(package.GetView());

		//Assert
		writing.IsCompletedSuccessfully.Should().BeTrue();
		var (format, data) = (await writing).Single();
		format.Should().Be(13u); // CF_UNICODETEXT
		data.Should().Equal(Encoding.Unicode.GetBytes("Ö𒀭\0"));
	}

	[Fact]
	public async Task a_link_is_written_as_text()
	{
		//Arrange
		var package = CreatePackage();
		package.SetWebLink(new Uri("https://example.com/a"));

		//Act
		var result = await WindowsDataFormats.WriteAsync(package.GetView());

		//Assert
		result.Single().Data.Should().Equal(Encoding.Unicode.GetBytes("https://example.com/a\0"));
	}

	[Fact]
	public async Task a_package_with_nothing_for_others_gives_nothing()
	{
		//Arrange - what an application drags inside itself.
		var package = CreatePackage();
		package.SetData("my.format", new object());

		//Act
		var result = await WindowsDataFormats.WriteAsync(package.GetView());

		//Assert
		result.Should().BeEmpty();
	}

	private static DataPackage CreatePackage()
	{
		var package = new DataPackage();

		// Its finalizer raises an event through the dispatcher, which these tests have none of.
		GC.SuppressFinalize(package);
		return package;
	}

	private static byte[] CreateDib(int headerSize, int bitsPerPixel, int compression, int usedColors, int length)
	{
		var dib = new byte[length];
		BinaryPrimitives.WriteInt32LittleEndian(dib, headerSize);
		BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(14), (short)bitsPerPixel);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(16), compression);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(32), usedColors);
		return dib;
	}
}
