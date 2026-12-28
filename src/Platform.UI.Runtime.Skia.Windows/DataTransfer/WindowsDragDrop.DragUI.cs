using System.Runtime.InteropServices;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.Com;
using Windows.Win32.System.Ole;
using Windows.Win32.UI.WindowsAndMessaging;
using IDataObject = Windows.Win32.System.Com.IDataObject;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <remarks>
/// The framework draws the picture of a drag itself, also when the drag comes from another application. It is the dragged
/// picture, else the first dragged file that is one, else the icon of the first file.
/// </remarks>
internal sealed unsafe partial class WindowsDragDrop
{
	private const uint IconFlags = 0x100; // SHGFI_ICON, with SHGFI_LARGEICON, which is 0
	private const uint UseFileAttributes = 0x10; // SHGFI_USEFILEATTRIBUTES
	private const uint NormalFile = 0x80; // FILE_ATTRIBUTE_NORMAL

	// The structure's layout depends on the kind of processor, so CsWin32 does not generate it for a project that is bound
	// to none. This is the layout of 64-bit Windows, the only kind the head's native libraries exist for.
	[DllImport("shell32.dll", ExactSpelling = true)]
	private static extern nint SHGetFileInfoW(char* pszPath, uint dwFileAttributes, SHFILEINFOW* psfi, uint cbFileInfo, uint uFlags);

	private static DragUI CreateDragUI(IDataObject* dataObject, FORMATETC[] formats)
	{
		var dragUI = new DragUI();
		try
		{
			if (CreateImage(dataObject, formats) is { } image)
			{
				dragUI.SetContentFromExternalBitmapImage(image);
			}
		}
		catch (Exception e)
		{
			// The drag works without a picture.
			typeof(WindowsDragDrop).LogDebug()?.Debug($"The drag has no picture: {e}");
		}

		return dragUI;
	}

	private static BitmapImage? CreateImage(IDataObject* dataObject, FORMATETC[] formats)
	{
		if (Read(CLIPBOARD_FORMAT.CF_DIB) is { } dib && WindowsDataFormats.ToBmpFile(dib) is { } bmp)
		{
			using var stream = new MemoryStream(bmp);
			return Load(stream);
		}

		if (Read(CLIPBOARD_FORMAT.CF_HDROP) is not { } list || WindowsDataFormats.ParseDropFiles(list) is not { Count: > 0 } files)
		{
			return null;
		}

		if (files.FirstOrDefault(IsImageFile) is { } imageFile && File.Exists(imageFile))
		{
			using var stream = File.OpenRead(imageFile);
			return Load(stream);
		}

		return LoadIcon(files[0]);

		byte[]? Read(CLIPBOARD_FORMAT wanted)
		{
			var index = Array.FindIndex(formats, format => format.cfFormat == (ushort)wanted);
			return index < 0 ? null : GetData(dataObject, formats[index]);
		}
	}

	private static bool IsImageFile(string path)
		=> Path.GetExtension(path).ToUpperInvariant() is ".PNG" or ".JPG" or ".JPEG" or ".GIF" or ".BMP" or ".TIFF" or ".ICO";

	private static BitmapImage Load(Stream stream)
	{
		var image = new BitmapImage();
		image.SetSource(stream.AsRandomAccessStream());
		return image;
	}

	/// <summary>The icon the shell shows for a file: its own, or that of its type.</summary>
	private static BitmapImage? LoadIcon(string path)
	{
		var icon = GetIcon(path);
		if (icon.IsNull)
		{
			return null;
		}

		try
		{
			if (DrawIcon(icon) is not { } png)
			{
				return null;
			}

			using var stream = new MemoryStream(png);
			return Load(stream);
		}
		finally
		{
			_ = PInvoke.DestroyIcon(icon);
		}
	}

	private static HICON GetIcon(string path)
	{
		// The first icon inside a program or library.
		HICON large = default;
		fixed (char* pathPointer = path)
		{
			if (PInvoke.ExtractIconEx(pathPointer, 0, &large, null, 1) == 1 && !large.IsNull)
			{
				return large;
			}

			SHFILEINFOW info = default;
			var exists = File.Exists(path) || Directory.Exists(path);
			return SHGetFileInfoW(pathPointer, exists ? 0 : NormalFile, &info, (uint)sizeof(SHFILEINFOW), exists ? IconFlags : IconFlags | UseFileAttributes) != 0
				? new HICON(info.Icon)
				: default;
		}
	}

	private static byte[]? DrawIcon(HICON icon)
	{
		ICONINFO info;
		if (!PInvoke.GetIconInfo(icon, &info))
		{
			return null;
		}

		BITMAP bitmap = default;
		var hasSize = PInvoke.GetObject((HGDIOBJ)info.hbmColor, sizeof(BITMAP), &bitmap) != 0;
		_ = PInvoke.DeleteObject((HGDIOBJ)info.hbmColor);
		_ = PInvoke.DeleteObject((HGDIOBJ)info.hbmMask);
		if (!hasSize || bitmap.bmWidth <= 0 || bitmap.bmHeight <= 0)
		{
			// A black and white icon has no colour bitmap.
			return null;
		}

		var memoryDc = PInvoke.CreateCompatibleDC(default);
		if (memoryDc.IsNull)
		{
			return null;
		}

		HBITMAP pixelBitmap = default;
		try
		{
			// B, G, R, A; the negative height puts the top row first.
			var format = new BITMAPINFO
			{
				bmiHeader = new BITMAPINFOHEADER
				{
					biSize = (uint)sizeof(BITMAPINFOHEADER),
					biWidth = bitmap.bmWidth,
					biHeight = -bitmap.bmHeight,
					biPlanes = 1,
					biBitCount = 32,
					biCompression = (uint)BI_COMPRESSION.BI_RGB,
				},
			};

			void* bits;
			pixelBitmap = PInvoke.CreateDIBSection(memoryDc, &format, DIB_USAGE.DIB_RGB_COLORS, &bits, HANDLE.Null, 0);
			if (pixelBitmap.IsNull)
			{
				return null;
			}

			var previous = PInvoke.SelectObject(memoryDc, (HGDIOBJ)pixelBitmap);
			var isDrawn = PInvoke.DrawIconEx(memoryDc, 0, 0, icon, bitmap.bmWidth, bitmap.bmHeight, 0, HBRUSH.Null, DI_FLAGS.DI_NORMAL);
			_ = PInvoke.SelectObject(memoryDc, previous);
			if (!isDrawn)
			{
				return null;
			}

			// Blending onto nothing leaves the colours multiplied with their alpha.
			using var image = GfxImage.FromPixelCopy(new GfxImageInfo(bitmap.bmWidth, bitmap.bmHeight, GfxColorType.Bgra8888, GfxAlphaType.Premul), (nint)bits, bitmap.bmWidth * 4);
			using var png = image.Encode(GfxEncodedImageFormat.Png, 100);
			return png.ToArray();
		}
		finally
		{
			if (!pixelBitmap.IsNull)
			{
				_ = PInvoke.DeleteObject((HGDIOBJ)pixelBitmap);
			}

			_ = PInvoke.DeleteDC(memoryDc);
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct SHFILEINFOW
	{
		internal nint Icon;
		internal int IconIndex;
		internal uint Attributes;
		internal fixed char DisplayName[260];
		internal fixed char TypeName[80];
	}
}
