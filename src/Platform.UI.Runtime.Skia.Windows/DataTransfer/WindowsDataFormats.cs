using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.Win32;
using Windows.Win32.System.Ole;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// Converts between the framework's <see cref="DataPackage"/> and the formats Windows applications exchange, for the
/// clipboard and for drag and drop alike.
/// </summary>
internal static class WindowsDataFormats
{
	private const int BitmapFileHeaderSize = 14;
	private const int BitmapInfoHeaderSize = 40;
	private const int DropFilesHeaderSize = 20;

	private static readonly Lazy<uint> _html = new(() => PInvoke.RegisterClipboardFormat("HTML Format"));
	private static readonly Lazy<uint> _rtf = new(() => PInvoke.RegisterClipboardFormat("Rich Text Format"));

	/// <summary>The registered format of HTML: UTF-8 with a header that names the offsets of its parts.</summary>
	internal static uint Html => _html.Value;

	/// <summary>The registered format of RTF.</summary>
	internal static uint Rtf => _rtf.Value;

	/// <summary>Whether <see cref="Read"/> does something with a format.</summary>
	/// <param name="format">The format.</param>
	/// <returns>True when it does.</returns>
	internal static bool CanRead(uint format)
		=> format == (uint)CLIPBOARD_FORMAT.CF_UNICODETEXT
			|| format == (uint)CLIPBOARD_FORMAT.CF_HDROP
			|| format == (uint)CLIPBOARD_FORMAT.CF_DIB
			|| format == Html
			|| format == Rtf;

	/// <summary>Adds data in one of Windows' formats to a package.</summary>
	/// <param name="package">The package.</param>
	/// <param name="format">The format.</param>
	/// <param name="getData">
	/// Gets the bytes, or null when they are not to be had. For a picture it is called when the application asks for it,
	/// otherwise at once.
	/// </param>
	internal static void Read(DataPackage package, uint format, Func<byte[]?> getData)
	{
		if (format == (uint)CLIPBOARD_FORMAT.CF_DIB)
		{
			package.SetDataProvider(StandardDataFormats.Bitmap, _ =>
				getData() is { } dib && ToBmpFile(dib) is { } bmp
					? Task.FromResult<object>(RandomAccessStreamReference.CreateFromStream(new MemoryStream(bmp).AsRandomAccessStream()))
					: Task.FromException<object>(new InvalidOperationException("The picture is no longer available, or it is damaged.")));
			return;
		}

		if (getData() is not { } data)
		{
			return;
		}

		if (format == (uint)CLIPBOARD_FORMAT.CF_UNICODETEXT)
		{
			package.SetText(ToText(MemoryMarshal.Cast<byte, char>(data)));
		}
		else if (format == (uint)CLIPBOARD_FORMAT.CF_HDROP)
		{
			package.SetStorageItems(ToStorageItems(ParseDropFiles(data)));
		}
		else if (format == Html)
		{
			package.SetHtmlFormat(Encoding.UTF8.GetString(UpToNul(data)));
		}
		else if (format == Rtf)
		{
			package.SetRtf(Encoding.Latin1.GetString(UpToNul(data)));
		}
	}

	/// <summary>Writes what other applications can take of a package in Windows' formats.</summary>
	/// <param name="package">The package.</param>
	/// <returns>The formats and their bytes, best first. Empty when the package has nothing for others.</returns>
	internal static async Task<IReadOnlyList<(uint Format, byte[] Data)>> WriteAsync(DataPackageView package)
	{
		var result = new List<(uint, byte[])>();

		if (package.Contains(StandardDataFormats.Text))
		{
			result.Add(((uint)CLIPBOARD_FORMAT.CF_UNICODETEXT, FromText(await package.GetTextAsync())));
		}
		else if (await GetUriAsync(package) is { Length: > 0 } uri)
		{
			// Windows applications exchange a link as text.
			result.Add(((uint)CLIPBOARD_FORMAT.CF_UNICODETEXT, FromText(uri)));
		}

		if (package.Contains(StandardDataFormats.Html))
		{
			result.Add((Html, [.. Encoding.UTF8.GetBytes(await package.GetHtmlFormatAsync()), 0]));
		}

		if (package.Contains(StandardDataFormats.Rtf))
		{
			result.Add((Rtf, [.. Encoding.Latin1.GetBytes(await package.GetRtfAsync()), 0]));
		}

		if (package.Contains(StandardDataFormats.Bitmap))
		{
			var reference = await package.GetBitmapAsync();
			using var stream = (await reference.OpenReadAsync()).AsStreamForRead();
			using var file = new MemoryStream();
			await stream.CopyToAsync(file);

			if (ToDib(file.ToArray()) is { } dib)
			{
				result.Add(((uint)CLIPBOARD_FORMAT.CF_DIB, dib));
			}
			else
			{
				typeof(WindowsDataFormats).LogError()?.Error("A picture is not offered to other applications: its format is unknown.");
			}
		}

		if (package.Contains(StandardDataFormats.StorageItems))
		{
			var items = await package.GetStorageItemsAsync();
			var paths = items.Select(item => item.Path).Where(path => !string.IsNullOrEmpty(path)).ToArray();
			if (paths.Length > 0)
			{
				result.Add(((uint)CLIPBOARD_FORMAT.CF_HDROP, CreateDropFiles(paths)));
			}
		}

		return result;
	}

	/// <summary>The storage items at some paths.</summary>
	/// <param name="paths">The paths. One that does not exist is left out, with an error in the log.</param>
	/// <returns>The items.</returns>
	internal static List<IStorageItem> ToStorageItems(IEnumerable<string> paths)
	{
		var items = new List<IStorageItem>();
		foreach (var path in paths)
		{
			if (Directory.Exists(path))
			{
				items.Add(new StorageFolder(path));
			}
			else if (File.Exists(path))
			{
				items.Add(StorageFile.GetFileFromPath(path));
			}
			else
			{
				typeof(WindowsDataFormats).LogError()?.Error($"'{path}' is neither a file nor a folder.");
			}
		}

		return items;
	}

	/// <summary>Reads the paths of a file list as it is on the clipboard: a <c>DROPFILES</c> header, then the names.</summary>
	/// <param name="data">The bytes.</param>
	/// <returns>The paths. Empty when the data is damaged.</returns>
	internal static IReadOnlyList<string> ParseDropFiles(ReadOnlySpan<byte> data)
	{
		if (data.Length < DropFilesHeaderSize)
		{
			return [];
		}

		var start = BinaryPrimitives.ReadUInt32LittleEndian(data);
		if (start > data.Length)
		{
			return [];
		}

		var isWide = BinaryPrimitives.ReadInt32LittleEndian(data[16..]) != 0;
		var names = data[(int)start..];
		var text = isWide ? new string(MemoryMarshal.Cast<byte, char>(names)) : Encoding.Latin1.GetString(names);

		// Each name ends with a NUL, the list with an empty one. Behind that there may be anything.
		var end = text.IndexOf("\0\0", StringComparison.Ordinal);
		return (end < 0 ? text : text[..end]).Split('\0', StringSplitOptions.RemoveEmptyEntries);
	}

	/// <summary>Writes a file list as it goes on the clipboard.</summary>
	/// <param name="paths">The paths.</param>
	/// <returns>The bytes.</returns>
	internal static byte[] CreateDropFiles(IEnumerable<string> paths)
	{
		var names = MemoryMarshal.AsBytes<char>((string.Join('\0', paths) + "\0\0").ToCharArray());
		var data = new byte[DropFilesHeaderSize + names.Length];
		BinaryPrimitives.WriteUInt32LittleEndian(data, DropFilesHeaderSize);
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16), 1);
		names.CopyTo(data.AsSpan(DropFilesHeaderSize));
		return data;
	}

	/// <summary>Makes a BMP file of a device-independent bitmap, which is the file without its first header.</summary>
	/// <param name="dib">The bitmap.</param>
	/// <returns>The file, or null when the bitmap is damaged.</returns>
	internal static byte[]? ToBmpFile(ReadOnlySpan<byte> dib)
	{
		if (dib.Length <= BitmapInfoHeaderSize)
		{
			return null;
		}

		var headerSize = BinaryPrimitives.ReadUInt32LittleEndian(dib);
		var bitsPerPixel = BinaryPrimitives.ReadUInt16LittleEndian(dib[14..]);
		var compression = BinaryPrimitives.ReadUInt32LittleEndian(dib[16..]);
		var usedColors = BinaryPrimitives.ReadUInt32LittleEndian(dib[32..]);

		// https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-bitmapinfoheader#color-tables
		long colorTableSize = compression switch
		{
			0 when bitsPerPixel <= 8 => 4L * (usedColors == 0 ? 1u << bitsPerPixel : usedColors),
			0 => 0,

			// BI_BITFIELDS: three masks. The longer headers have them inside.
			3 => headerSize == BitmapInfoHeaderSize ? 12 : 0,
			_ => 4L * usedColors,
		};

		var pixelOffset = headerSize + colorTableSize;
		if (headerSize < BitmapInfoHeaderSize || pixelOffset >= dib.Length)
		{
			return null;
		}

		var file = new byte[BitmapFileHeaderSize + dib.Length];
		file[0] = (byte)'B';
		file[1] = (byte)'M';
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(2), (uint)file.Length);
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(10), (uint)(BitmapFileHeaderSize + pixelOffset));
		dib.CopyTo(file.AsSpan(BitmapFileHeaderSize));
		return file;
	}

	/// <summary>Makes a device-independent bitmap of a picture file.</summary>
	/// <param name="file">The file: BMP, or any format Skia decodes.</param>
	/// <returns>The bitmap, or null when the format is unknown.</returns>
	internal static byte[]? ToDib(byte[] file)
	{
		if (file.Length > BitmapFileHeaderSize + BitmapInfoHeaderSize && file[0] == 'B' && file[1] == 'M')
		{
			return file[BitmapFileHeaderSize..];
		}

		using var decoded = GfxBitmap.Decode(file);
		if (decoded is null)
		{
			return null;
		}

		// 32 bits per pixel in the order B, G, R, A, without compression, the bottom row first.
		var info = new GfxImageInfo(decoded.Width, decoded.Height, GfxColorType.Bgra8888, GfxAlphaType.Unpremul);
		using var pixels = new GfxBitmap(info);
		using (var pixmap = decoded.PeekPixels())
		{
			if (pixmap is null || !pixmap.ReadPixels(info, pixels.GetPixels(), pixels.RowBytes))
			{
				return null;
			}
		}

		var stride = info.Width * 4;
		var dib = new byte[BitmapInfoHeaderSize + (stride * info.Height)];
		BinaryPrimitives.WriteInt32LittleEndian(dib, BitmapInfoHeaderSize);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), info.Width);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), info.Height);
		BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(12), 1);
		BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(14), 32);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(20), stride * info.Height);

		var source = pixels.GetPixelSpan();
		for (var row = 0; row < info.Height; row++)
		{
			source.Slice(row * pixels.RowBytes, stride).CopyTo(dib.AsSpan(BitmapInfoHeaderSize + ((info.Height - 1 - row) * stride)));
		}

		return dib;
	}

	private static async Task<string?> GetUriAsync(DataPackageView package)
		=> DataPackage.CombineUri(
			package.Contains(StandardDataFormats.WebLink) ? (await package.GetWebLinkAsync()).ToString() : null,
			package.Contains(StandardDataFormats.ApplicationLink) ? (await package.GetApplicationLinkAsync()).ToString() : null,
			package.Contains(StandardDataFormats.Uri) ? (await package.GetUriAsync()).ToString() : null);

	private static byte[] FromText(string text) => MemoryMarshal.AsBytes<char>((text + '\0').ToCharArray()).ToArray();

	private static string ToText(ReadOnlySpan<char> text) => new(text.IndexOf('\0') is var end and >= 0 ? text[..end] : text);

	private static ReadOnlySpan<byte> UpToNul(ReadOnlySpan<byte> data) => data.IndexOf((byte)0) is var end and >= 0 ? data[..end] : data;
}
