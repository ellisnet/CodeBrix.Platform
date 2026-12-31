using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using SilverAssertions;
using SkiaSharp;
using SkiaSharp.Views.Windows;
using Xunit;
using FrameworkSkia = CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.SkiaSharp.Views.Tests;

/// <summary>
/// The configuration every application that uses this add-in runs in: two Skia libraries in one process, SkiaSharp's
/// for the canvas and CodeBrix.GraphicsCore's for the framework. Only pixels pass from one to the other.
/// </summary>
public class TwoSkiaLibrariesTests
{
	[Fact]
	public void the_framework_s_Skia_library_reads_what_SkiaSharp_painted()
	{
		//Arrange
		var canvas = new SKXamlCanvas();
		canvas.LayOutAt(40, 40);
		canvas.PaintSurface += (s, e) =>
		{
			e.FillWith(SKColors.Transparent);
			e.FillRect(new SKRect(10, 10, 20, 20), new SKColor(0x10, 0x20, 0x30, 0xFF));
			e.FillRect(new SKRect(20, 20, 30, 30), new SKColor(0xFF, 0x00, 0x00, 0x80));
		};

		//Act
		//The hand-over the framework makes (CompositionSurfaceDesktopPlatform.CopyPixels), then a draw over white.
		canvas.Invalidate();
		using var frame = CompositeOverWhite(canvas);

		//Assert
		frame.GetPixel(15, 15).Should().Be(new FrameworkSkia.GfxColor(0x10, 0x20, 0x30, 0xFF));
		frame.GetPixel(5, 5).Should().Be(FrameworkSkia.GfxColors.White, "what the handler left clear is transparent");
		var blended = frame.GetPixel(25, 25);
		blended.Red.Should().Be(0xFF);
		blended.Green.Should().BeInRange((byte)0x7D, (byte)0x81, "half red over white");
		blended.Blue.Should().Be(blended.Green);
	}

	[Fact]
	public void both_native_libraries_are_loaded_and_each_keeps_drawing()
	{
		//Arrange
		var canvas = new SKXamlCanvas();
		canvas.LayOutAt(8, 8);
		var colour = SKColors.Red;
		canvas.PaintSurface += (s, e) => e.FillWith(colour);

		//Act
		//SkiaSharp, the framework's library, SkiaSharp again, the framework's library again.
		canvas.Invalidate();
		using var first = CompositeOverWhite(canvas);
		colour = SKColors.Blue;
		canvas.Invalidate();
		using var second = CompositeOverWhite(canvas);
		using var process = Process.GetCurrentProcess();
		var modules = process.Modules.Cast<ProcessModule>().Select(m => m.ModuleName).ToArray();

		//Assert
		first.GetPixel(4, 4).Should().Be(FrameworkSkia.GfxColors.Red);
		second.GetPixel(4, 4).Should().Be(FrameworkSkia.GfxColors.Blue);
		modules.Should().Contain(n => n.Contains("libSkiaSharp", StringComparison.OrdinalIgnoreCase));
		modules.Should().Contain(n => n.Contains("CodeBrixSkia", StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>Draws what the canvas presents over a white frame, with the framework's Skia library.</summary>
	private static FrameworkSkia.GfxBitmap CompositeOverWhite(SKXamlCanvas canvas)
	{
		var presented = canvas.PresentedBitmap()!;
		var info = new FrameworkSkia.GfxImageInfo(presented.PixelWidth, presented.PixelHeight,
			FrameworkSkia.GfxColorType.Bgra8888, FrameworkSkia.GfxAlphaType.Premul);
		var pin = GCHandle.Alloc(canvas.PresentedPixels(), GCHandleType.Pinned);
		try
		{
			using var image = FrameworkSkia.GfxImage.FromPixelCopy(info, pin.AddrOfPinnedObject(), info.RowBytes);
			var frame = new FrameworkSkia.GfxBitmap(info);
			using var target = new FrameworkSkia.GfxCanvas(frame);
			target.Clear(FrameworkSkia.GfxColors.White);
			target.DrawImage(image, 0, 0, FrameworkSkia.GfxSamplingOptions.Default);
			target.Flush();
			return frame;
		}
		finally
		{
			pin.Free();
		}
	}
}
