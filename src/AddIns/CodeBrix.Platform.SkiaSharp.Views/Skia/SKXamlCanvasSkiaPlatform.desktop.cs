using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SkiaSharp.Views.Windows.Contracts;

namespace SkiaSharp.Views.Windows.Skia;

//was previously: the Skia partial of SKXamlCanvas (SkiaSharp.Views.Platform.WinUI.Skia/SKXamlCanvas.Skia.cs), which
//painted into a staging array and copied it into the bitmap. The element's own state is reached through its internal
//accessors: IsInDesignMode/IsShown (designMode/isVisible), SetCanvasSize (the CanvasSize setter), GetSurfaceSize
//(CreateSize), RaisePaintSurface (OnPaintSurface); Background and IgnorePixelScaling are public.

/// <summary>
/// The Skia platform's surface for one <see cref="SKXamlCanvas"/>: a SkiaSharp CPU surface over the memory of a
/// <see cref="WriteableBitmap"/>, which an <see cref="ImageBrush"/> background shows. What the application paints is
/// already in the presented buffer when its handler returns; there is no staging buffer and no copy here.
/// </summary>
/// <remarks>
/// The framework composites the bitmap with its own Skia library (CodeBrix.GraphicsCore). The two libraries share no
/// object: the bitmap's bytes, BGRA8888 premultiplied, are all that passes from one to the other.
/// </remarks>
internal sealed class SKXamlCanvasSkiaPlatform : ISKXamlCanvasPlatform
{
	private readonly SKXamlCanvas owner;

	private WriteableBitmap bitmap;

	// Both are kept while the bitmap is: repainting at game rates (60-70+ Hz) must not allocate a
	// fresh surface + event args per frame.
	private SKSurface surface;
	private SKPaintSurfaceEventArgs args;

	/// <summary>Creates the surface for <paramref name="owner"/>.</summary>
	/// <param name="owner">The canvas this surface belongs to.</param>
	public SKXamlCanvasSkiaPlatform(SKXamlCanvas owner)
	{
		this.owner = owner;
	}

	/// <inheritdoc />
	public void Unload() =>
		FreeBitmap();

	/// <inheritdoc />
	public void Invalidate()
	{
		if (SKXamlCanvas.IsInDesignMode)
			return;

		if (!owner.IsShown)
			return;

		var size = owner.GetSurfaceSize(out var unscaledSize, out var dpi);

		// No size, or less than one whole pixel of it: there is nothing to paint on.
		if (size.Width <= 0 || size.Height <= 0)
		{
			owner.SetCanvasSize(SKSize.Empty);
			return;
		}

		var info = new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
		if (bitmap is null || bitmap.PixelWidth != info.Width || bitmap.PixelHeight != info.Height)
		{
			FreeBitmap();
			CreateBitmap(info);
		}

		var userVisibleSize = owner.IgnorePixelScaling ? unscaledSize : info.Size;
		owner.SetCanvasSize(userVisibleSize);

		if (args is null || args.Info.Size != userVisibleSize)
		{
			args = new SKPaintSurfaceEventArgs(surface, info.WithSize(userVisibleSize), info);
		}

		// The cached surface must be reset explicitly, or what the last handler did to the canvas
		// (and the scale below) would carry over into this frame.
		var painted = surface;
		var canvas = painted.Canvas;
		canvas.RestoreToCount(1);
		canvas.ResetMatrix();

		if (owner.IgnorePixelScaling)
		{
			canvas.Scale(dpi);
			canvas.Save();
		}

		owner.RaisePaintSurface(args);

		// The handler can resize or unload the canvas, which releases the surface it was painting on.
		if (!ReferenceEquals(painted, surface))
			return;

		painted.Flush();
		bitmap.Invalidate();
	}

	private void CreateBitmap(SKImageInfo info)
	{
		var created = new WriteableBitmap(info.Width, info.Height);
		surface = CreateSurfaceOver(created, info);
		bitmap = created;

		owner.Background = new ImageBrush
		{
			ImageSource = bitmap,
			AlignmentX = AlignmentX.Left,
			AlignmentY = AlignmentY.Top,
			Stretch = Stretch.Fill
		};
	}

	/// <summary>
	/// Wraps the bitmap's own memory in a SkiaSharp surface. The memory stays pinned exactly as long as the surface
	/// lives: Skia runs the release callback when it lets go of the pixels, whether the surface was disposed here or
	/// finalized with a canvas that was never unloaded.
	/// </summary>
	private static SKSurface CreateSurfaceOver(WriteableBitmap bitmap, SKImageInfo info)
	{
		// The framework's public API only copies into a PixelBuffer; painting straight into it takes the
		// internal accessor (src/Platform.UWP/AssemblyInfo.cs grants it to this assembly).
		var memory = global::Windows.Storage.Streams.Buffer.Cast(bitmap.PixelBuffer).GetSegment();
		var pin = GCHandle.Alloc(memory.Array, GCHandleType.Pinned);

		var surface = SKSurface.Create(info, pin.AddrOfPinnedObject() + memory.Offset, info.RowBytes,
			static (_, context) => ((GCHandle)context).Free(), pin);
		if (surface is null)
		{
			pin.Free();
			throw new InvalidOperationException($"SkiaSharp could not create a {info.Width} x {info.Height} surface.");
		}

		return surface;
	}

	private void FreeBitmap()
	{
		surface?.Dispose();
		surface = null;
		args = null;
		bitmap = null;
	}
}
