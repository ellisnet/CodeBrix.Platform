using System;
using System.Threading;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.UI.Runtime.Sdl;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Tests;

/// <summary>
/// Fences the head's GPU device with no window, on WebGPU's software adapter (Mesa's lavapipe, WARP): raster images reach
/// the picture, and stay right when they are dropped, short-lived or older than the device.
/// </summary>
public sealed class SdlGpuDeviceTests : IDisposable
{
	private static readonly GfxImageInfo _info = new(16, 16, GfxColorType.Bgra8888, GfxAlphaType.Premul);

	private readonly SdlGpuDevice _gpu = Create();

	public void Dispose() => _gpu.Dispose();

	[Theory]
	[InlineData((uint)NativeFeature.TextureFormat16bitNorm)]
	[InlineData(0x00050020u)] // SharedTextureMemoryOpaqueFD
	[InlineData(0x00050027u)] // SharedFenceSyncFD
	[InlineData(0x00050022u)] // SharedTextureMemoryDXGISharedHandle
	[InlineData(0x00050039u)] // SharedTextureMemoryD3D12Resource
	[InlineData(0x00050029u)] // SharedFenceDXGISharedHandle
	[InlineData(0x00050024u)] // SharedTextureMemoryIOSurface
	[InlineData(0x0005002Au)] // SharedFenceMTLSharedEvent
	public void the_device_has_an_optional_feature_exactly_where_the_gpu_offers_it(uint feature)
	{
		//Arrange
		var offered = WebGpu.AdapterHasFeature(_gpu.Adapter, (FeatureName)feature) != 0;

		//Act
		var has = WebGpu.DeviceHasFeature(_gpu.Device, (FeatureName)feature) != 0;

		//Assert
		has.Should().Be(offered);
	}

	[Fact]
	public void the_device_can_take_in_the_textures_of_another_renderer_on_linux()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The features are those of Linux.");

		//Assert
		(WebGpu.DeviceHasFeature(_gpu.Device, (FeatureName)0x00050020) != 0).Should().BeTrue();
		(WebGpu.DeviceHasFeature(_gpu.Device, (FeatureName)0x00050027) != 0).Should().BeTrue();
	}

	[Fact]
	public void raster_images_are_uploaded_once_and_drawn()
	{
		//Arrange
		using var image = Plain(GfxColors.Red);

		//Act
		var first = Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, GfxSamplingOptions.Default));
		var second = Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, GfxSamplingOptions.Default));

		//Assert
		first.Should().Be(GfxColors.Red);
		second.Should().Be(GfxColors.Red);
		_gpu.Images.Bytes.Should().Be(16 * 16 * 4);
	}

	[Fact]
	public void an_image_is_uploaded_again_after_a_flush()
	{
		//Arrange
		using var image = Plain(GfxColors.Blue);
		Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, GfxSamplingOptions.Default));

		//Act
		_gpu.CleanUp(dropImages: true);
		var color = Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, GfxSamplingOptions.Default));

		//Assert
		_gpu.Images.FlushCount.Should().Be(1);
		color.Should().Be(GfxColors.Blue);
	}

	[Fact]
	public void dropping_everything_empties_the_recorder_too()
	{
		//Arrange
		var before = DrawLayers(_gpu);
		var filled = _gpu.Recorder.CurrentBudgetedBytes;

		//Act
		_gpu.CleanUp(dropImages: true);
		var left = _gpu.Recorder.CurrentBudgetedBytes;
		var after = DrawLayers(_gpu);

		//Assert
		filled.Should().BeGreaterThan(LayersBytes);
		left.Should().BeLessThan(filled / 10);
		after.Should().Be(before);
	}

	[Fact]
	public void the_recorder_keeps_what_was_used_lately_and_gives_back_the_rest()
	{
		//Arrange
		DrawLayers(_gpu);
		var filled = _gpu.Recorder.CurrentBudgetedBytes;

		//Act
		_gpu.CleanUp(dropImages: false);
		var soon = _gpu.Recorder.CurrentBudgetedBytes;
		Thread.Sleep(TimeSpan.FromMilliseconds((GpuUpkeep.UnusedNs / 1_000_000) + 200));
		_gpu.CleanUp(dropImages: false);
		var later = _gpu.Recorder.CurrentBudgetedBytes;

		//Assert
		filled.Should().BeGreaterThan(LayersBytes);
		soon.Should().BeGreaterThan(LayersBytes);
		later.Should().BeLessThan(filled / 10);
	}

	[Fact]
	public void cleaning_up_loses_nothing_that_was_drawn_and_not_submitted()
	{
		//Arrange
		using var image = Plain(GfxColors.Lime);

		//Act
		var color = Draw(_gpu, canvas =>
		{
			canvas.DrawImage(image, 0, 0, GfxSamplingOptions.Default);
			_gpu.CleanUp(dropImages: true);
		});

		//Assert
		color.Should().Be(GfxColors.Lime);
	}

	[Fact]
	public void abandoned_work_does_not_leave_images_without_content()
	{
		//Arrange
		using var image = Plain(GfxColors.Lime);
		using (var surface = GfxSurface.Create(_gpu.Recorder, _info))
		{
			surface.Canvas.DrawImage(image, 0, 0, GfxSamplingOptions.Default);
		}

		//Act
		_gpu.Abandon();
		var color = Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, GfxSamplingOptions.Default));

		//Assert
		color.Should().Be(GfxColors.Lime);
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
			var expected = new GfxColor((byte)i, (byte)(i * 7), 40);
			using var recorder = new GfxPictureRecorder();
			using (var image = Plain(expected))
			{
				recorder.BeginRecording(new GfxRect(0, 0, 16, 16)).DrawImage(image, 0, 0, GfxSamplingOptions.Default);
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
		GfxPicture picture;
		using (var earlier = Create())
		{
			using var raster = Plain(GfxColors.Red);
			using var texture = raster.ToTextureImage(earlier.Recorder);
			using var recorder = new GfxPictureRecorder();
			recorder.BeginRecording(new GfxRect(0, 0, 16, 16)).DrawImage(texture, 0, 0, GfxSamplingOptions.Default);
			picture = recorder.EndRecording();
			Draw(earlier, canvas => canvas.DrawPicture(picture)).Should().Be(GfxColors.Red);
		}

		//Act
		picture.Dispose();
		using var image = Plain(GfxColors.Blue);
		var color = Draw(_gpu, canvas => canvas.DrawImage(image, 0, 0, GfxSamplingOptions.Default));

		//Assert
		color.Should().Be(GfxColors.Blue);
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
		GfxGpuContext? named = null;
		SdlGpuDevice? gpu = null;
		gpu = SdlGpuDevice.TryCreateWithoutWindow(static () => { }, out var reason, context =>
		{
			said++;
			named = context;
			using var image = Plain(GfxColors.Red);
			couldBeUsed = gpu!.IsUsable && Draw(gpu, canvas => canvas.DrawImage(image, 0, 0, GfxSamplingOptions.Default)) == GfxColors.Red;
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

	/// <summary>Less than what the layers of <see cref="DrawLayers"/> take on the GPU.</summary>
	private const long LayersBytes = 1024 * 1024;

	/// <summary>Draws blurred layers, whose textures the recorder keeps, and returns the pixel in the middle.</summary>
	private static GfxColor DrawLayers(SdlGpuDevice gpu)
	{
		var large = new GfxImageInfo(1024, 1024, GfxColorType.Bgra8888, GfxAlphaType.Premul);
		using var surface = GfxSurface.Create(gpu.Recorder, large);
		using var blur = new GfxPaint { ImageFilter = GfxImageFilter.CreateBlur(4, 4) };
		using var red = new GfxPaint { Color = GfxColors.Red };
		surface.Canvas.Clear(GfxColors.White);
		for (var size = 400; size <= 1000; size += 200)
		{
			surface.Canvas.SaveLayer(new GfxRect(0, 0, size, size), blur);
			surface.Canvas.DrawRect(new GfxRect(20, 20, size - 20, size - 20), red);
			surface.Canvas.Restore();
		}

		return Draw(gpu, canvas => surface.Draw(canvas, -504, -504, null));
	}

	private static SdlGpuDevice Create()
		=> SdlGpuDevice.TryCreateWithoutWindow(static () => { }, out var reason) ?? throw new InvalidOperationException(reason);

	private static GfxImage Plain(GfxColor color)
	{
		using var bitmap = new GfxBitmap(_info);
		bitmap.Erase(color);
		return GfxImage.FromBitmap(bitmap);
	}

	/// <summary>Draws into a texture and reads the pixel in the middle back.</summary>
	private static GfxColor Draw(SdlGpuDevice gpu, Action<GfxCanvas> draw)
	{
		using var surface = GfxSurface.Create(gpu.Recorder, _info);
		surface.Canvas.Clear(GfxColors.Transparent);
		draw(surface.Canvas);

		var color = GfxColors.Empty;
		gpu.Submit(
			() => gpu.Graphite.RequestReadPixels(surface, _info, new GfxRectI(0, 0, 16, 16), result =>
			{
				var offset = (8 * result!.GetPlaneRowBytes(0)) + (8 * 4);
				var pixels = result.GetPlaneData(0);
				color = new GfxColor(pixels[offset + 2], pixels[offset + 1], pixels[offset], pixels[offset + 3]);
			}),
			wait: true);
		return color;
	}
}
