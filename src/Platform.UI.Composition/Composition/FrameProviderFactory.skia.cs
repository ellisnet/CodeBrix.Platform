#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using CodeBrix.GraphicsCore.Skia;

namespace Microsoft.UI.Composition;

internal static class FrameProviderFactory
{
	public static IFrameProvider Create(GfxImage image)
		=> new SingleFrameProvider(image);

	public static bool TryCreate(GfxManagedStream stream, Action onFrameChanged, [NotNullWhen(true)] out IFrameProvider? provider)
	{
		using var codec = GfxCodec.Create(stream);

		if (codec is null)
		{
			provider = null;
			return false;
		}

		var imageInfo = codec.Info;
		var frameInfos = codec.FrameInfo;
		imageInfo = new GfxImageInfo(imageInfo.Width, imageInfo.Height, GfxColorType.Bgra8888, GfxAlphaType.Premul);
		using var bitmap = new GfxBitmap(imageInfo);

		if (codec.FrameInfo.Length < 2)
		{
			// FrameInfo can be zero for single-frame images
			codec.GetPixels(imageInfo, bitmap.GetPixels());
			provider = new SingleFrameProvider(GetImage(bitmap, codec.EncodedOrigin));
			return true;
		}

		var images = GC.AllocateUninitializedArray<GfxImage>(frameInfos.Length);
		var totalDuration = 0;
		for (int i = 0; i < frameInfos.Length; i++)
		{
			var options = new GfxCodecOptions(i);
			codec.GetPixels(imageInfo, bitmap.GetPixels(), options);

			var currentBitmap = GetImage(bitmap, codec.EncodedOrigin);
			if (currentBitmap is null)
			{
				provider = null;
				return false;
			}

			images[i] = currentBitmap;
			totalDuration += frameInfos[i].Duration;
		}

		provider = new GifFrameProvider(images, frameInfos, totalDuration, onFrameChanged);
		return true;
	}

	private static GfxImage GetImage(GfxBitmap bitmap, GfxEncodedOrigin origin)
	{
		var info = bitmap.Info;
		if (SkEncodedOriginSwapsWidthHeight(origin))
		{
			info = new GfxImageInfo(info.Height, info.Width, GfxColorType.Bgra8888, GfxAlphaType.Premul);
		}

		var matrix = GetExifMatrix(origin, info.Width, info.Height);
		if (matrix.IsIdentity)
		{
			return GfxImage.FromBitmap(bitmap);
		}

		var newBitmap = new GfxBitmap(info);
		using var canvas = new GfxCanvas(newBitmap);
		canvas.SetMatrix(matrix);
		canvas.DrawBitmap(bitmap, new GfxPoint(0, 0), GfxSamplingOptions.Default);
		return GfxImage.FromBitmap(newBitmap);
	}

	// https://github.com/google/skia/blob/b20651c1aad43e3447830d6ce7a68ca507b398a4/include/codec/SkEncodedOrigin.h#L32-L42
	private static GfxMatrix GetExifMatrix(GfxEncodedOrigin origin, int width, int height)
	{
		return origin switch
		{
			GfxEncodedOrigin.TopLeft => GfxMatrix.Identity,
			GfxEncodedOrigin.TopRight => new GfxMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
			GfxEncodedOrigin.BottomRight => new GfxMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
			GfxEncodedOrigin.BottomLeft => new GfxMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
			GfxEncodedOrigin.LeftTop => new GfxMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
			GfxEncodedOrigin.RightTop => new GfxMatrix(0, -1, width, 1, 0, 0, 0, 0, 1),
			GfxEncodedOrigin.RightBottom => new GfxMatrix(0, -1, width, -1, 0, height, 0, 0, 1),
			GfxEncodedOrigin.LeftBottom => new GfxMatrix(0, 1, 0, -1, 0, height, 0, 0, 1),
			_ => throw new ArgumentException($"Unexpected GfxEncodedOrigin value '{origin}'.", nameof(origin)),
		};
	}

	private static bool SkEncodedOriginSwapsWidthHeight(GfxEncodedOrigin origin)
	{
		return origin is
			// Reflected across x - axis.Rotated 90� counter - clockwise.
			GfxEncodedOrigin.LeftTop or

			// Rotated 90� clockwise.
			GfxEncodedOrigin.RightTop or

			// Reflected across x-axis. Rotated 90� clockwise.
			GfxEncodedOrigin.RightBottom or

			// Rotated 90� counter-clockwise.
			GfxEncodedOrigin.LeftBottom;
	}

}
