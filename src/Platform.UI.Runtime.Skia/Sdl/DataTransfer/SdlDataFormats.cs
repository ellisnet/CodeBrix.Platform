using System.Text;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Streams;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Converts between the framework's data packages and the named formats other applications understand. The clipboard and
/// the drop targets share it. Needs no window and no SDL.
/// </summary>
internal static class SdlDataFormats
{
	/// <summary>HTML.</summary>
	internal const string Html = "text/html";

	/// <summary>A PNG picture, the only picture format offered to others.</summary>
	internal const string Png = "image/png";

	/// <summary>A list of files, one URI per line.</summary>
	internal const string UriList = "text/uri-list";

	private static readonly string[] _rtfTypes = ["text/rtf", "application/rtf"];

	// Best first. TIFF is what some macOS programs offer alone; next to another format it is only bigger.
	private static readonly string[] _imageTypes = [Png, "image/jpeg", "image/bmp", "image/tiff"];

	// The names text goes by, best first: a program that offers several often has fewer characters in the plain ones.
	private static readonly (string MimeType, Encoding Encoding)[] _textTypes =
	[
		("text/plain;charset=utf-8", Encoding.UTF8),
		("UTF8_STRING", Encoding.UTF8),
		("text/plain;charset=utf-16", Encoding.Unicode),
		("UTF16_STRING", Encoding.Unicode),
		("text/plain", Encoding.UTF8),
		("TEXT", Encoding.UTF8),
		("STRING", Encoding.Latin1),
	];

	// Names X11 uses to talk about a selection; they are not data.
	private static readonly HashSet<string> _protocolTargets = ["TARGETS", "MULTIPLE", "TIMESTAMP", "SAVE_TARGETS", "DELETE"];

	private static readonly HashSet<string> _standardFormats =
	[
		StandardDataFormats.Text,
		StandardDataFormats.Html,
		StandardDataFormats.Rtf,
		StandardDataFormats.Bitmap,
		StandardDataFormats.StorageItems,
		StandardDataFormats.Uri,
		StandardDataFormats.WebLink,
		StandardDataFormats.ApplicationLink,
	];

	/// <summary>
	/// Makes the offer for a data package. Everything is taken out of the package now; only the conversion to bytes waits.
	/// </summary>
	/// <param name="view">The package.</param>
	/// <returns>The formats, text first. Empty when the package has nothing another application could use.</returns>
	internal static async Task<IReadOnlyList<SdlDataEntry>> CreateOfferAsync(DataPackageView view)
	{
		var entries = new List<SdlDataEntry>();

		if (await GetTextAsync(view) is { } text)
		{
			foreach (var (mimeType, encoding) in _textTypes)
			{
				entries.Add(new(mimeType, () => encoding.GetBytes(text)));
			}
		}

		if (await TryGetAsync(view, StandardDataFormats.Html, static async v => await v.GetHtmlFormatAsync()) is { } html)
		{
			entries.Add(new(Html, () => Encoding.UTF8.GetBytes(html)));
		}

		if (await TryGetAsync(view, StandardDataFormats.Rtf, static async v => await v.GetRtfAsync()) is { } rtf)
		{
			foreach (var mimeType in _rtfTypes)
			{
				entries.Add(new(mimeType, () => Encoding.UTF8.GetBytes(rtf)));
			}
		}

		if (await TryGetAsync(view, StandardDataFormats.Bitmap, ReadBitmapAsync) is { } picture)
		{
			entries.Add(new(Png, () => ToPng(picture)));
		}

		if (await TryGetAsync(view, StandardDataFormats.StorageItems, static async v => await v.GetStorageItemsAsync()) is { } items
			&& ToUriList(items.Select(static item => item.Path)) is { Length: > 0 } uriList)
		{
			entries.Add(new(UriList, () => Encoding.UTF8.GetBytes(uriList)));
		}

		// The application's own formats go under their own names.
		foreach (var format in view.AvailableFormats)
		{
			if (_standardFormats.Contains(format))
			{
				continue;
			}

			switch (await TryGetAsync(view, format, async v => await v.GetDataAsync(format)))
			{
				case byte[] bytes:
					entries.Add(new(format, () => bytes));
					break;
				case string value:
					entries.Add(new(format, () => Encoding.UTF8.GetBytes(value)));
					break;
			}
		}

		return entries;
	}

	/// <summary>
	/// Makes a data package from the formats another application offers.
	/// </summary>
	/// <remarks>
	/// Text and files are read now. Everything else is there under its own name, as bytes, and is read when it is asked
	/// for; HTML, RTF and a picture are there under the framework's names as well.
	/// </remarks>
	/// <param name="mimeTypes">The formats offered.</param>
	/// <param name="read">Reads a format now; null when that fails.</param>
	/// <param name="readLater">Reads a format when the application asks for it, from any thread; null when that fails.</param>
	/// <returns>The package.</returns>
	internal static DataPackage CreatePackage(IEnumerable<string> mimeTypes, Func<string, byte[]?> read, Func<string, Task<byte[]?>> readLater)
	{
		var package = new DataPackage();
		var types = mimeTypes.Where(static type => !_protocolTargets.Contains(type)).Distinct().ToArray();

		foreach (var type in types)
		{
			package.SetDataProvider(type, async _ => await readLater(type) ?? []);
		}

		if (Find(types, [Html]) is { } html)
		{
			package.SetDataProvider(StandardDataFormats.Html, async _ => Decode(await readLater(html) ?? [], Encoding.UTF8));
		}

		if (Find(types, _rtfTypes) is { } rtf)
		{
			package.SetDataProvider(StandardDataFormats.Rtf, async _ => Decode(await readLater(rtf) ?? [], Encoding.UTF8));
		}

		if (Find(types, _imageTypes) is { } image)
		{
			package.SetDataProvider(StandardDataFormats.Bitmap, async _ => ToStreamReference(await readLater(image) ?? [], image));
		}

		foreach (var (mimeType, encoding) in _textTypes)
		{
			if (Find(types, [mimeType]) is { } type && read(type) is { } bytes)
			{
				package.SetText(Decode(bytes, encoding));
				break;
			}
		}

		if (Find(types, [UriList]) is { } uriList
			&& read(uriList) is { } list
			&& ToStorageItems(ParseUriList(Decode(list, Encoding.UTF8))) is { Count: > 0 } items)
		{
			package.SetStorageItems(items);
		}

		return package;
	}

	/// <summary>The local paths in a list of URIs. Lines that are comments, or no local files, are left out.</summary>
	/// <param name="uriList">The list, one URI per line.</param>
	/// <returns>The paths.</returns>
	internal static IEnumerable<string> ParseUriList(string uriList)
	{
		foreach (var line in uriList.Split(['\r', '\n', '\0'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
		{
			if (!line.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			// file:///path, file://localhost/path, file:/path, and file://path from programs that count badly.
			var path = line["file:".Length..];
			if (path.StartsWith("//localhost/", StringComparison.OrdinalIgnoreCase))
			{
				path = path["//localhost".Length..];
			}
			else if (path.StartsWith("//", StringComparison.Ordinal))
			{
				path = "/" + path.TrimStart('/');
			}

			// Not UrlDecode, which makes a space of a plus sign.
			yield return ToSystemPath(Uri.UnescapeDataString(path));
		}
	}

	/// <summary>The list of URIs for a number of local paths.</summary>
	/// <param name="paths">The paths. Empty ones are left out.</param>
	/// <returns>The list, one URI per line.</returns>
	internal static string ToUriList(IEnumerable<string?> paths)
	{
		var list = new StringBuilder();
		foreach (var path in paths)
		{
			if (!string.IsNullOrEmpty(path))
			{
				list.Append(new Uri(path).AbsoluteUri).Append("\r\n");
			}
		}

		return list.ToString();
	}

	/// <summary>The storage items for a number of local paths.</summary>
	/// <param name="paths">The paths. Those where there is no file and no folder are left out.</param>
	/// <returns>The items.</returns>
	internal static IReadOnlyList<IStorageItem> ToStorageItems(IEnumerable<string> paths)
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
		}

		return items;
	}

	/// <summary>Turns bytes into text. A byte order mark beats the format's name.</summary>
	/// <param name="bytes">The bytes. Zeros at the end, which some programs add, are ignored.</param>
	/// <param name="encoding">The encoding the format's name says.</param>
	/// <returns>The text.</returns>
	internal static string Decode(byte[] bytes, Encoding encoding)
	{
		var text = bytes switch
		{
			[0xEF, 0xBB, 0xBF, ..] => Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3),
			[0xFF, 0xFE, ..] => Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2),
			[0xFE, 0xFF, ..] => Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2),
			_ => encoding.GetString(bytes),
		};

		return text.TrimEnd('\0');
	}

	private static string? Find(string[] available, string[] wanted)
		=> wanted.Select(name => Array.Find(available, type => string.Equals(type, name, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(static type => type is not null);

	// file:///C:/folder/file
	private static string ToSystemPath(string path)
		=> Path.DirectorySeparatorChar == '\\' ? path.TrimStart('/').Replace('/', '\\') : path;

	private static async Task<string?> GetTextAsync(DataPackageView view)
	{
		if (await TryGetAsync(view, StandardDataFormats.Text, static async v => await v.GetTextAsync()) is { } text)
		{
			return text;
		}

		// A copied link pastes as text elsewhere. Uri and WebLink are the same format.
		var link = await TryGetAsync(view, StandardDataFormats.Uri, static async v => await v.GetUriAsync())
			?? await TryGetAsync(view, StandardDataFormats.ApplicationLink, static async v => await v.GetApplicationLinkAsync());
		return link?.OriginalString;
	}

	private static async Task<byte[]?> ReadBitmapAsync(DataPackageView view)
	{
		var reference = await view.GetBitmapAsync();
		using var stream = await reference.OpenReadAsync();
		using var bytes = new MemoryStream();
		await stream.AsStreamForRead().CopyToAsync(bytes);
		return bytes.ToArray();
	}

	private static byte[] ToPng(byte[] picture)
	{
		if (picture is [0x89, (byte)'P', (byte)'N', (byte)'G', ..])
		{
			return picture;
		}

		using var bitmap = GfxBitmap.Decode(picture);
		if (bitmap is null)
		{
			typeof(SdlDataFormats).LogWarn()?.Warn("A picture for the clipboard could not be decoded; it is offered as it is.");
			return picture;
		}

		using var image = GfxImage.FromBitmap(bitmap);
		using var png = image.Encode(GfxEncodedImageFormat.Png, 100);
		return png.ToArray();
	}

	private static RandomAccessStreamReference ToStreamReference(byte[] bytes, string contentType)
		=> new(_ => Task.FromResult(new MemoryStream(bytes, writable: false).AsRandomAccessStream().TrySetContentType(contentType)));

	// One format that cannot be had does not cost the others.
	private static async Task<T?> TryGetAsync<T>(DataPackageView view, string format, Func<DataPackageView, Task<T?>> get)
		where T : class
	{
		if (!view.Contains(format))
		{
			return null;
		}

		try
		{
			return await get(view);
		}
		catch (Exception e)
		{
			typeof(SdlDataFormats).LogWarn()?.Warn($"The format '{format}' could not be read from the data package; it is not offered.", e);
			return null;
		}
	}
}
