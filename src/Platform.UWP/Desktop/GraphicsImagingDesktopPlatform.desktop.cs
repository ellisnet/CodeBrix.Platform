using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeBrix.Platform.Contracts;
using CodeBrix.GraphicsCore.Skia;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace CodeBrix.Platform.Desktop;

/// <summary>
/// The Skia implementation of <see cref="IGraphicsImagingPlatform"/>: a <see cref="SoftwareBitmap"/> is backed by
/// a <see cref="GfxBitmap"/>, and <see cref="BitmapEncoder"/> encodes through <see cref="GfxBitmap.Encode(GfxEncodedImageFormat, int)"/>.
/// </summary>
internal sealed class GraphicsImagingDesktopPlatform : IGraphicsImagingPlatform
{
	private static readonly Dictionary<Guid, GfxEncodedImageFormat> _encoderMap =
		new Dictionary<Guid, GfxEncodedImageFormat>()
		{
			{BitmapEncoder.BmpEncoderId, GfxEncodedImageFormat.Bmp},
			{BitmapEncoder.GifEncoderId, GfxEncodedImageFormat.Gif},
			{BitmapEncoder.JpegEncoderId, GfxEncodedImageFormat.Jpeg},
			{BitmapEncoder.PngEncoderId, GfxEncodedImageFormat.Png},
			{BitmapEncoder.HeifEncoderId, GfxEncodedImageFormat.Heif},
		};

	/// <inheritdoc />
	public object CreateBitmap(BitmapPixelFormat format, int width, int height)
	{
		var info = new GfxImageInfo(width, height, ToGfxColorType(format));
		return new GfxBitmap(info);
	}

	/// <inheritdoc />
	public object CreateBitmap(BitmapPixelFormat format, int width, int height, BitmapAlphaMode alphaMode)
	{
		var info = new GfxImageInfo(width, height, ToGfxColorType(format), ToGfxAlphaType(alphaMode));
		return new GfxBitmap(info);
	}

	/// <inheritdoc />
	public object CreateBitmapFromPixels(byte[] pixels, BitmapPixelFormat format, BitmapAlphaMode alphaMode, int width, int height)
	{
		var info = new GfxImageInfo(width, height, ToGfxColorType(format), ToGfxAlphaType(alphaMode));

		// create an empty bitmap
		var destination = new GfxBitmap();

		// pin the managed array so that the GC doesn't move it
		var gcHandle = GCHandle.Alloc(pixels, GCHandleType.Pinned);

		// install the pixels with the color type of the pixel data
		var success = destination.
			InstallPixels(info
			, gcHandle.AddrOfPinnedObject()
			, info.RowBytes
			, (address, context) => ((GCHandle)context).Free(), gcHandle);

		if (!success)
		{
			// Skia runs the release proc itself when InstallPixels fails (it frees the pin); only the empty bitmap is
			// left, and it was never disposed (WPA1 FIXLIST).
			destination.Dispose();
			return null;
		}

		return destination;
	}

	/// <inheritdoc />
	public BitmapPixelFormat GetPixelFormat(object bitmap) => ToBitmapPixelFormat(((GfxBitmap)bitmap).ColorType);

	/// <inheritdoc />
	public BitmapAlphaMode GetAlphaMode(object bitmap) => ToBitmapAlphaMode(((GfxBitmap)bitmap).AlphaType);

	/// <inheritdoc />
	public int GetPixelWidth(object bitmap) => ((GfxBitmap)bitmap).Width;

	/// <inheritdoc />
	public int GetPixelHeight(object bitmap) => ((GfxBitmap)bitmap).Height;

	/// <inheritdoc />
	public void CopyPixels(object source, object destination)
	{
		using var canvas = new GfxCanvas((GfxBitmap)destination);
		canvas.DrawBitmap((GfxBitmap)source, new GfxPoint(0, 0), GfxSamplingOptions.Default);
		canvas.Flush();
	}

	/// <inheritdoc />
	public object CopyBitmap(object source) => ((GfxBitmap)source).Copy();

	/// <inheritdoc />
	public void DisposeBitmap(object bitmap) => ((GfxBitmap)bitmap).Dispose();

	/// <inheritdoc />
	public bool IsEncoderSupported(Guid encoderId) => _encoderMap.ContainsKey(encoderId);

	/// <inheritdoc />
	public void Encode(object bitmap, Guid encoderId, IRandomAccessStream destination)
	{
		using var data = ((GfxBitmap)bitmap)?.Encode(_encoderMap[encoderId], 100);
		data?.SaveTo(destination.AsStream());
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static GfxColorType ToGfxColorType(BitmapPixelFormat format) =>
		format switch
		{
			BitmapPixelFormat.Unknown => GfxColorType.Unknown,
			BitmapPixelFormat.Rgba16 => GfxColorType.Rgba16161616,
			BitmapPixelFormat.Rgba8 => GfxColorType.Rgba8888,
			BitmapPixelFormat.Gray8 => GfxColorType.Gray8,
			BitmapPixelFormat.Bgra8 => GfxColorType.Bgra8888,
			_ => throw new NotSupportedException(nameof(format))
		};

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static BitmapPixelFormat ToBitmapPixelFormat(GfxColorType format) =>
		format switch
		{
			GfxColorType.Unknown => BitmapPixelFormat.Unknown,
			GfxColorType.Rgba16161616 => BitmapPixelFormat.Rgba16,
			GfxColorType.Rgba8888 => BitmapPixelFormat.Rgba8,
			GfxColorType.Gray8 => BitmapPixelFormat.Gray8,
			GfxColorType.Bgra8888 => BitmapPixelFormat.Bgra8,
			_ => throw new NotSupportedException(nameof(format))
		};

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static GfxAlphaType ToGfxAlphaType(BitmapAlphaMode alpha) =>
		alpha switch
		{
			BitmapAlphaMode.Ignore => GfxAlphaType.Opaque,
			BitmapAlphaMode.Straight => GfxAlphaType.Unpremul,
			BitmapAlphaMode.Premultiplied => GfxAlphaType.Premul,
			_ => throw new NotSupportedException(nameof(alpha))
		};

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static BitmapAlphaMode ToBitmapAlphaMode(GfxAlphaType alpha) =>
		alpha switch
		{
			GfxAlphaType.Opaque => BitmapAlphaMode.Ignore,
			GfxAlphaType.Unpremul => BitmapAlphaMode.Straight,
			GfxAlphaType.Premul => BitmapAlphaMode.Premultiplied,
			_ => throw new NotSupportedException(nameof(alpha))
		};
}
