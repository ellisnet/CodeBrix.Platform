using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SilverAssertions;
using SkiaSharp;
using SkiaSharp.Views.Windows;
using Xunit;
using UwpBuffer = Windows.Storage.Streams.Buffer;

namespace CodeBrix.Platform.SkiaSharp.Views.Tests;

/// <summary>
/// The canvas's one way of drawing: the SkiaSharp surface the handler is given IS the memory of the bitmap the
/// canvas presents. No staging buffer exists, so nothing is copied inside the add-in.
/// </summary>
public class SKXamlCanvasDirectDrawingTests
{
	[Fact]
	public void the_surface_the_handler_draws_on_is_the_memory_of_the_presented_bitmap()
	{
		//Arrange
		var canvas = new SKXamlCanvas();
		canvas.LayOutAt(40, 40);
		var surfaceAddress = IntPtr.Zero;
		var bitmapAddress = IntPtr.Zero;
		canvas.PaintSurface += (s, e) =>
		{
			using var pixmap = e.Surface.PeekPixels();
			surfaceAddress = pixmap.GetPixels();
			bitmapAddress = PresentedAddress(canvas);
		};

		//Act
		canvas.Invalidate();

		//Assert
		surfaceAddress.Should().NotBe(IntPtr.Zero);
		surfaceAddress.Should().Be(bitmapAddress);
	}

	[Fact]
	public void what_the_handler_draws_is_in_the_presented_bitmap_before_the_handler_returns()
	{
		//Arrange
		//The consequence of drawing directly, and what a staging buffer could not do.
		var canvas = new SKXamlCanvas();
		canvas.LayOutAt(40, 40);
		var insideTheHandler = SKColor.Empty;
		canvas.PaintSurface += (s, e) =>
		{
			e.FillWith(SKColors.White);
			e.FillRect(new SKRect(10, 10, 20, 20), SKColors.Blue);
			insideTheHandler = canvas.PresentedPixelAt(15, 15);
		};

		//Act
		canvas.Invalidate();

		//Assert
		insideTheHandler.Should().Be(SKColors.Blue);
		canvas.PresentedPixelAt(5, 5).Should().Be(SKColors.White);
	}

	[Fact]
	public void a_resize_moves_the_drawing_into_the_new_bitmap()
	{
		//Arrange
		var canvas = new SKXamlCanvas();
		canvas.LayOutAt(40, 40);
		var raised = new List<SKPaintSurfaceEventArgs>();
		canvas.PaintSurface += (s, e) =>
		{
			raised.Add(e);
			e.FillWith(SKColors.White);
			e.FillRect(new SKRect(0, 0, 10, 10), SKColors.Green);
		};
		canvas.Invalidate();
		var first = canvas.PresentedBitmap();

		//Act
		canvas.LayOutAt(80, 20);
		canvas.Invalidate();

		//Assert
		//A resize allocates a new bitmap; a surface that still pointed at the old one would paint into
		//memory nobody shows.
		var second = canvas.PresentedBitmap();
		ReferenceEquals(first, second).Should().BeFalse();
		second!.PixelWidth.Should().Be(80);
		second.PixelHeight.Should().Be(20);
		ReferenceEquals(raised[0].Surface, raised[1].Surface).Should().BeFalse();
		canvas.PresentedPixelAt(5, 5).Should().Be(SKColors.Green);
		canvas.PresentedPixelAt(79, 19).Should().Be(SKColors.White);
	}

	[Fact]
	public void the_presented_memory_stays_where_it_is_between_paints()
	{
		//Arrange
		//The surface is kept between paints, so the bitmap's memory must not move under it. A small canvas is
		//the case that matters: its buffer is in the part of the heap a collection compacts.
		var canvas = new SKXamlCanvas();
		canvas.LayOutAt(8, 8);
		canvas.PaintSurface += (s, e) => e.FillWith(SKColors.Red);
		canvas.Invalidate();
		var before = PresentedAddress(canvas);

		//Act
		var litter = new List<byte[]>();
		for (var i = 0; i < 5000; i++)
		{
			litter.Add(new byte[300]);
		}

		litter.Clear();
		GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
		var after = PresentedAddress(canvas);

		//Assert
		after.Should().Be(before);
	}

	[Fact]
	public void a_bitmap_the_canvas_no_longer_shows_is_not_kept_pinned()
	{
		//Arrange
		//The memory is pinned while the surface over it lives. A pin that outlived it would keep every buffer a
		//resized canvas ever had.
		var canvas = new SKXamlCanvas();
		canvas.PaintSurface += (s, e) => e.FillWith(SKColors.Red);
		var first = PaintAt(canvas, 16);

		//Act
		var second = PaintAt(canvas, 32);
		for (var i = 0; i < 10 && first.IsAlive; i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		//Assert
		first.IsAlive.Should().BeFalse();
		second.IsAlive.Should().BeTrue();
		GC.KeepAlive(canvas);
	}

	[Theory]
	[InlineData(0.5, 40)]
	[InlineData(40, 0.5)]
	public void a_canvas_smaller_than_one_pixel_paints_nothing(double width, double height)
	{
		//Arrange
		var canvas = new SKXamlCanvas();
		var paintCount = 0;
		canvas.PaintSurface += (s, e) => paintCount++;
		canvas.LayOutAt(width, height);

		//Act
		canvas.Invalidate();

		//Assert
		paintCount.Should().Be(0);
		canvas.CanvasSize.Should().Be(SKSize.Empty);
	}

	/// <summary>Paints the canvas at a size and returns a weak reference to the memory it presents.</summary>
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference PaintAt(SKXamlCanvas canvas, int size)
	{
		canvas.LayOutAt(size, size);
		canvas.Invalidate();
		return new WeakReference(PresentedMemory(canvas).Array);
	}

	private static ArraySegment<byte> PresentedMemory(SKXamlCanvas canvas) =>
		UwpBuffer.Cast(canvas.PresentedBitmap()!.PixelBuffer).GetSegment();

	/// <summary>Where the presented bitmap's first byte is right now.</summary>
	private static unsafe IntPtr PresentedAddress(SKXamlCanvas canvas) =>
		(IntPtr)Unsafe.AsPointer(ref MemoryMarshal.GetReference(PresentedMemory(canvas).AsSpan()));
}
