using System;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the head's GPU device with no window, on WebGPU's software adapter (Mesa's lavapipe, WARP): raster images reach
/// the picture, and stay right when they are dropped, short-lived or older than the device.
/// </summary>
public sealed class SdlGpuDeviceTests : IDisposable
{
	private static readonly SKImageInfo _info = new(16, 16, SKColorType.Bgra8888, SKAlphaType.Premul);

	private readonly SdlGpuDevice _gpu = Create();

	public void Dispose() => _gpu.Dispose();

	[Fact]
	public void raster_images_are_uploaded_once_and_drawn()
	{
		//Arrange
		using var image = Plain(SKColors.Red);

		//Act
		var first = Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default));
		var second = Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default));

		//Assert
		first.Should().Be(SKColors.Red);
		second.Should().Be(SKColors.Red);
		_gpu.Images.Bytes.Should().Be(16 * 16 * 4);
	}

	[Fact]
	public void an_image_is_uploaded_again_after_a_flush()
	{
		//Arrange
		using var image = Plain(SKColors.Blue);
		Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default));

		//Act
		_gpu.CleanUp(dropImages: true);
		var color = Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default));

		//Assert
		_gpu.Images.FlushCount.Should().Be(1);
		color.Should().Be(SKColors.Blue);
	}

	[Fact]
	public void abandoned_work_does_not_leave_images_without_content()
	{
		//Arrange
		using var image = Plain(SKColors.Lime);
		using (var surface = SKSurface.Create(_gpu.Recorder, _info))
		{
			surface.Canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default);
		}

		//Act
		_gpu.Abandon();
		var color = Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default));

		//Assert
		color.Should().Be(SKColors.Lime);
	}

	/// <summary>
	/// The framework replays recorded pictures, whose images the application disposed long ago, and a native image often
	/// gets the address of an earlier one. CodeBrix.GraphicsCore 1.0.355.1098 took the one for the other: the process
	/// ended here with a segmentation fault, or an image showed another one's content.
	/// </summary>
	[Fact]
	public void short_lived_images_never_take_each_others_place()
	{
		//Act
		var wrong = 0;
		for (var i = 0; i < 300; i++)
		{
			var expected = new SKColor((byte)i, (byte)(i * 7), 40);
			using var recorder = new SKPictureRecorder();
			using (var image = Plain(expected))
			{
				recorder.BeginRecording(new SKRect(0, 0, 16, 16)).DrawImage(image, 0, 0, SKSamplingOptions.Default);
			}

			using var picture = recorder.EndRecording();
			wrong += Draw(_gpu, canvas => canvas.DrawPicture(picture)) == expected ? 0 : 1;
		}

		//Assert
		wrong.Should().Be(0);
	}

	[Fact]
	public void a_picture_with_an_image_of_an_earlier_device_can_still_be_let_go()
	{
		//Arrange
		SKPicture picture;
		using (var earlier = Create())
		{
			using var raster = Plain(SKColors.Red);
			using var texture = raster.ToTextureImage(earlier.Recorder);
			using var recorder = new SKPictureRecorder();
			recorder.BeginRecording(new SKRect(0, 0, 16, 16)).DrawImage(texture, 0, 0, SKSamplingOptions.Default);
			picture = recorder.EndRecording();
			Draw(earlier, canvas => canvas.DrawPicture(picture)).Should().Be(SKColors.Red);
		}

		//Act
		picture.Dispose();
		using var image = Plain(SKColors.Blue);
		var color = Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default));

		//Assert
		color.Should().Be(SKColors.Blue);
	}

	[Fact]
	public void disposing_the_device_is_not_a_loss()
	{
		//Arrange
		var losses = 0;
		var gpu = SdlGpuDevice.TryCreateWithoutWindow(() => losses++, out var reason);
		gpu.Should().NotBeNull(reason);

		//Act
		gpu!.Dispose();
		gpu.Dispose();

		//Assert
		losses.Should().Be(0);
		gpu.LostReason.Should().BeNull();
		gpu.IsUsable.Should().BeFalse();
	}

	[Fact]
	public void the_device_says_so_once_before_it_goes_while_it_can_still_be_used()
	{
		//Arrange
		var said = 0;
		var couldBeUsed = false;
		SKGraphiteContext? named = null;
		SdlGpuDevice? gpu = null;
		gpu = SdlGpuDevice.TryCreateWithoutWindow(static () => { }, out var reason, context =>
		{
			said++;
			named = context;
			using var image = Plain(SKColors.Red);
			couldBeUsed = gpu!.IsUsable && Draw(gpu, canvas => canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default)) == SKColors.Red;
		});
		gpu.Should().NotBeNull(reason);
		var expected = gpu!.Graphite;

		//Act
		gpu.Dispose();
		gpu.Dispose();

		//Assert
		said.Should().Be(1);
		couldBeUsed.Should().BeTrue();
		ReferenceEquals(named, expected).Should().BeTrue();
	}

	[Fact]
	public void an_add_in_that_fails_does_not_keep_the_others_from_hearing_that_the_device_goes()
	{
		//Arrange
		using var rendering = new SdlRendering(null!);
		var heard = 0;
		rendering.DeviceGoingAway += _ => heard++;
		rendering.DeviceGoingAway += static _ => throw new InvalidOperationException("on purpose");
		rendering.DeviceGoingAway += _ => heard++;

		//Act
		rendering.AnnounceDeviceGoingAway(_gpu.Graphite);

		//Assert
		heard.Should().Be(2);
	}

	private static SdlGpuDevice Create()
		=> SdlGpuDevice.TryCreateWithoutWindow(static () => { }, out var reason) ?? throw new InvalidOperationException(reason);

	private static SKImage Plain(SKColor color)
	{
		using var bitmap = new SKBitmap(_info);
		bitmap.Erase(color);
		return SKImage.FromBitmap(bitmap);
	}

	/// <summary>Draws into a texture and reads the pixel in the middle back.</summary>
	private static SKColor Draw(SdlGpuDevice gpu, Action<SKCanvas> draw)
	{
		using var surface = SKSurface.Create(gpu.Recorder, _info);
		surface.Canvas.Clear(SKColors.Transparent);
		draw(surface.Canvas);

		var color = SKColors.Empty;
		gpu.Submit(
			() => gpu.Graphite.RequestReadPixels(surface, _info, new SKRectI(0, 0, 16, 16), result =>
			{
				var offset = (8 * result!.GetPlaneRowBytes(0)) + (8 * 4);
				var pixels = result.GetPlaneData(0);
				color = new SKColor(pixels[offset + 2], pixels[offset + 1], pixels[offset], pixels[offset + 3]);
			}),
			wait: true);
		return color;
	}
}
