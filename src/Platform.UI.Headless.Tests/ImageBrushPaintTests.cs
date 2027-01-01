#nullable enable

using System;
using System.Threading.Tasks;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Composition.Desktop;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Headless.Tests;

/// <summary>
/// What an ImageBrush paints for its Opacity, its Transform and a source that was taken away. Every test paints the
/// composition brush the elements paint with, over white, and reads the pixels. The picture is 4 by 2: the left half red,
/// the right half blue; the area it is stretched over is 40 by 20.
/// </summary>
public class ImageBrushPaintTests
{
	private const int Width = 40;
	private const int Height = 20;

	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

	[Fact]
	public async Task When_Nothing_Is_Set_Then_The_Picture_Is_Painted_As_It_Is()
	{
		//Arrange
		var brush = await OpenAsync();

		//Act
		using var pixels = Paint(brush);

		//Assert
		ShouldBe(pixels.GetPixel(5, 10), 255, 0, 0);
		ShouldBe(pixels.GetPixel(35, 10), 0, 0, 255);
	}

	[Theory]
	[InlineData(0.5, 1f, 128)]
	[InlineData(0.5, 0.5f, 191)]
	[InlineData(0d, 1f, 255)]
	[InlineData(-1d, 1f, 255)]
	[InlineData(2d, 1f, 0)]
	public async Task When_The_Opacity_Is_Set_Then_The_Picture_Is_Painted_With_It(double opacity, float visualOpacity, int whiteLeft)
	{
		//Arrange
		var brush = await OpenAsync();

		//Act
		brush.Opacity = opacity;
		using var pixels = Paint(brush, visualOpacity);

		//Assert
		ShouldBe(pixels.GetPixel(5, 10), 255, whiteLeft, whiteLeft);
		ShouldBe(pixels.GetPixel(35, 10), whiteLeft, whiteLeft, 255);
	}

	[Fact]
	public async Task When_The_Opacity_Changes_After_A_Paint_Then_The_Next_Paint_Uses_It()
	{
		//Arrange
		var brush = await OpenAsync();
		brush.Opacity = 0;
		Paint(brush).Dispose();

		//Act
		brush.Opacity = 1;
		using var pixels = Paint(brush);

		//Assert
		ShouldBe(pixels.GetPixel(5, 10), 255, 0, 0);
	}

	[Fact]
	public async Task When_The_Transform_Is_Set_Then_It_Moves_The_Picture_By_Pixels_Of_The_Area()
	{
		//Arrange
		var brush = await OpenAsync();

		//Act
		brush.Transform = new TranslateTransform { X = 10 };
		using var pixels = Paint(brush);

		//Assert
		ShouldBe(pixels.GetPixel(5, 10), 255, 255, 255);
		ShouldBe(pixels.GetPixel(25, 10), 255, 0, 0);
		ShouldBe(pixels.GetPixel(35, 10), 0, 0, 255);
	}

	[Fact]
	public async Task When_The_Transform_Itself_Changes_Or_Is_Removed_Then_The_Next_Paint_Follows()
	{
		//Arrange
		var brush = await OpenAsync();
		var transform = new TranslateTransform();
		brush.Transform = transform;

		//Act
		transform.X = 10;
		using var moved = Paint(brush);
		brush.ClearValue(Brush.TransformProperty);
		using var back = Paint(brush);

		//Assert
		ShouldBe(moved.GetPixel(5, 10), 255, 255, 255);
		ShouldBe(back.GetPixel(5, 10), 255, 0, 0);
	}

	[Fact]
	public async Task When_Both_Transforms_Are_Set_Then_The_Relative_One_Comes_First()
	{
		//Arrange
		var brush = await OpenAsync();

		//Act
		//Half as wide first, then 10 to the right: 10 to 30. The other way round it would be 5 to 25.
		brush.RelativeTransform = new ScaleTransform { ScaleX = 0.5 };
		brush.Transform = new TranslateTransform { X = 10 };
		using var pixels = Paint(brush);

		//Assert
		ShouldBe(pixels.GetPixel(7, 10), 255, 255, 255);
		ShouldBe(pixels.GetPixel(17, 10), 255, 0, 0);
		ShouldBe(pixels.GetPixel(27, 10), 0, 0, 255);
		ShouldBe(pixels.GetPixel(33, 10), 255, 255, 255);
	}

	[Fact]
	public async Task When_The_Source_Is_Taken_Away_Then_Nothing_Is_Painted_And_A_New_Source_Is_Shown()
	{
		//Arrange
		var brush = await OpenAsync();
		Paint(brush).Dispose();

		//Act
		brush.ImageSource = null;
		var canPaint = PlatformOf(brush).CanPaint();
		using var empty = Paint(brush);
		await OpenAsync(brush);
		using var again = Paint(brush);

		//Assert
		canPaint.Should().BeFalse();
		ShouldBe(empty.GetPixel(5, 10), 255, 255, 255);
		ShouldBe(again.GetPixel(5, 10), 255, 0, 0);
	}

	/// <summary>Gives the brush (a new one unless it is given) the picture, and waits until it has opened.</summary>
	private static async Task<ImageBrush> OpenAsync(ImageBrush? brush = null)
	{
		brush ??= new ImageBrush();
		var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		brush.ImageOpened += (_, _) => opened.TrySetResult();
		brush.ImageFailed += (_, args) => opened.TrySetException(new InvalidOperationException(args.ErrorMessage));
		var assembly = typeof(ImageBrushPaintTests).Assembly.GetName().Name;
		brush.ImageSource = new BitmapImage(new Uri($"embedded://{assembly}/(assembly).Assets.two-colours.png"));
		await opened.Task.WaitAsync(Timeout, TestContext.Current.CancellationToken);
		return brush;
	}

	private static CompositionBrushDesktopPlatform PlatformOf(ImageBrush brush)
		=> CompositionBrushDesktopPlatform.Of(brush.GetOrCreateCompositionBrush(ElementCompositionPreview.GetElementVisual(new Border()).Compositor));

	private static GfxBitmap Paint(ImageBrush brush, float visualOpacity = 1f)
	{
		var bitmap = new GfxBitmap(new GfxImageInfo(Width, Height, GfxColorType.Bgra8888, GfxAlphaType.Premul));
		using var canvas = new GfxCanvas(bitmap);
		canvas.Clear(GfxColors.White);
		PlatformOf(brush).Paint(canvas, visualOpacity, new GfxRect(0, 0, Width, Height));
		return bitmap;
	}

	private static void ShouldBe(GfxColor actual, int red, int green, int blue)
	{
		((int)actual.Red).Should().BeCloseTo(red, 2u);
		((int)actual.Green).Should().BeCloseTo(green, 2u);
		((int)actual.Blue).Should().BeCloseTo(blue, 2u);
	}
}
