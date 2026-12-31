using System.Collections.Generic;
using CodeBrix.Platform.UI.Graphics.Internal;
using Microsoft.UI.Xaml.Media;
using SilverAssertions;
using CodeBrix.GraphicsCore.Skia;
using Windows.Foundation;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>
/// The paint side, on raster canvases: the frame lands where the stretch says, the overlay lands on top of it, and the
/// picture is handed over safely.
/// </summary>
public class WebGpuFrameSurfaceTests
{
	private static readonly Size Area = new(100, 80);

	private static GfxImage SolidImage(int width, int height, GfxColor color)
	{
		using var bitmap = new GfxBitmap(new GfxImageInfo(width, height, GfxColorType.Bgra8888, GfxAlphaType.Premul));
		bitmap.Erase(color);
		bitmap.SetImmutable();
		return GfxImage.FromBitmap(bitmap);
	}

	private static GfxBitmap Paint(WebGpuFrameSurface surface, GfxColor background)
	{
		var bitmap = new GfxBitmap(new GfxImageInfo((int)Area.Width, (int)Area.Height, GfxColorType.Bgra8888, GfxAlphaType.Premul));
		using var canvas = new GfxCanvas(bitmap);
		canvas.Clear(background);
		surface.Paint(canvas, Area);
		canvas.Flush();
		return bitmap;
	}

	[Fact]
	public void with_no_frame_what_is_behind_the_view_shows_through()
	{
		//Arrange
		var surface = new WebGpuFrameSurface(() => { }, null);

		//Act
		using var painted = Paint(surface, GfxColors.Blue);

		//Assert
		painted.GetPixel(50, 40).Should().Be(GfxColors.Blue);
	}

	[Fact]
	public void a_translucent_frame_is_composited_over_what_is_behind()
	{
		//Arrange
		var surface = new WebGpuFrameSurface(() => { }, null);
		surface.Present(SolidImage(100, 80, GfxColors.Transparent));

		//Act
		using var painted = Paint(surface, GfxColors.Blue);

		//Assert
		painted.GetPixel(50, 40).Should().Be(GfxColors.Blue);
	}

	[Fact]
	public void a_presented_frame_fills_the_area_under_fill()
	{
		//Arrange
		var surface = new WebGpuFrameSurface(() => { }, null);
		surface.Present(SolidImage(100, 80, GfxColors.Red));

		//Act
		using var painted = Paint(surface, GfxColors.Blue);

		//Assert
		painted.GetPixel(0, 0).Should().Be(GfxColors.Red);
		painted.GetPixel(99, 79).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void the_overlay_draws_over_the_frame()
	{
		//Arrange
		var order = new List<string>();
		var surface = new WebGpuFrameSurface(() => { }, (canvas, size) =>
		{
			order.Add($"overlay {size.Width}x{size.Height}");
			using var paint = new GfxPaint { Color = GfxColors.Lime };
			canvas.DrawRect(new GfxRect(10, 10, 30, 30), paint);
		});
		surface.Present(SolidImage(100, 80, GfxColors.Red));

		//Act
		using var painted = Paint(surface, GfxColors.Blue);

		//Assert
		painted.GetPixel(20, 20).Should().Be(GfxColors.Lime);
		painted.GetPixel(60, 60).Should().Be(GfxColors.Red);
		order.Should().ContainSingle().Which.Should().Be("overlay 100x80");
	}

	[Fact]
	public void the_overlay_runs_even_before_the_first_frame()
	{
		//Arrange
		var calls = 0;
		var surface = new WebGpuFrameSurface(() => { }, (_, _) => calls++);

		//Act
		using var painted = Paint(surface, GfxColors.Blue);

		//Assert
		calls.Should().Be(1);
	}

	[Fact]
	public void the_overlay_is_clipped_to_the_area()
	{
		//Arrange
		var surface = new WebGpuFrameSurface(() => { }, (canvas, _) => canvas.Clear(GfxColors.Lime));
		var bitmap = new GfxBitmap(new GfxImageInfo(200, 200, GfxColorType.Bgra8888, GfxAlphaType.Premul));
		using var canvas = new GfxCanvas(bitmap);
		canvas.Clear(GfxColors.Blue);

		//Act
		surface.Paint(canvas, Area);

		//Assert
		bitmap.GetPixel(150, 150).Should().Be(GfxColors.Blue);
		bitmap.Dispose();
	}

	[Fact]
	public void a_present_asks_for_a_repaint_except_while_resizing()
	{
		//Arrange
		var repaints = 0;
		var surface = new WebGpuFrameSurface(() => repaints++, null);

		//Act
		surface.Present(SolidImage(4, 4, GfxColors.Red));
		surface.IsResizing = true;
		surface.Present(SolidImage(4, 4, GfxColors.Red));

		//Assert
		repaints.Should().Be(1);
		surface.FramesPresented.Should().Be(2);
	}

	[Fact]
	public void clearing_drops_the_picture_and_repaints()
	{
		//Arrange
		var repaints = 0;
		var surface = new WebGpuFrameSurface(() => repaints++, null);
		surface.Present(SolidImage(4, 4, GfxColors.Red));

		//Act
		surface.ClearFrame();

		//Assert
		surface.HasFrame.Should().BeFalse();
		surface.CaptureFrame().Should().BeNull();
		repaints.Should().Be(2);
	}

	[Fact]
	public void a_capture_is_an_independent_copy()
	{
		//Arrange
		var surface = new WebGpuFrameSurface(() => { }, null);
		surface.Present(SolidImage(4, 4, GfxColors.Red));

		//Act
		using var capture = surface.CaptureFrame();
		surface.ClearFrame();

		//Assert
		capture.Should().NotBeNull();
		using var bitmap = GfxBitmap.FromImage(capture!);
		bitmap.GetPixel(1, 1).Should().Be(GfxColors.Red);
	}

	[Theory]
	[InlineData(Stretch.Fill, 0f, 0f, 100f, 80f)]
	[InlineData(Stretch.None, 30f, 25f, 40f, 30f)]
	[InlineData(Stretch.Uniform, 0f, 2.5f, 100f, 75f)]
	[InlineData(Stretch.UniformToFill, -3.333f, 0f, 106.666f, 80f)]
	public void the_destination_follows_the_stretch(Stretch stretch, float left, float top, float width, float height)
	{
		//Act
		var rect = WebGpuFrameSurface.ComputeDestinationRect(40, 30, Area, stretch);

		//Assert
		rect.Left.Should().BeApproximately(left, 0.01f);
		rect.Top.Should().BeApproximately(top, 0.01f);
		rect.Width.Should().BeApproximately(width, 0.01f);
		rect.Height.Should().BeApproximately(height, 0.01f);
	}
}
