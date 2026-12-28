using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Runtime.Skia.Native;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences where the frame buffer head draws, how it waits for the refresh, and what it says about a device it cannot use.
/// The device's memory is an ordinary file here and its driver is a fake one, so no real frame buffer is ever opened.
/// </summary>
public sealed unsafe class FrameBufferDeviceTests : IDisposable
{
	private const int EBUSY = 16;
	private const int EINVAL = 22;

	private const int Width = 4;
	private const int Height = 3;
	private const int LineLength = 40;
	private const int Lines = 9;

	private readonly string _path = Path.GetTempFileName();
	private readonly List<FbIoCtl> _calls = [];
	private readonly List<(uint X, uint Y)> _requestedOffsets = [];

	private fb_var_screeninfo _screenInfo = new()
	{
		xres = Width,
		yres = Height,
		xres_virtual = 8,
		yres_virtual = Lines,
		bits_per_pixel = 32,
		red = new fb_bitfield { offset = 16, length = 8 },
		green = new fb_bitfield { offset = 8, length = 8 },
		blue = new fb_bitfield { offset = 0, length = 8 },
	};

	private bool _wasWaitArgumentNull;
	private uint? _waitArgument;

	public FrameBufferDeviceTests()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The frame buffer is a Linux device.");
		File.WriteAllBytes(_path, new byte[LineLength * Lines]);
	}

	public void Dispose() => File.Delete(_path);

	[Theory]
	[InlineData(0, 0)]
	[InlineData(0, 6)]
	[InlineData(3, 0)]
	[InlineData(2, 5)]
	public void the_picture_goes_into_the_visible_part(int xOffset, int yOffset)
	{
		//Arrange
		SetOffsets(xOffset, yOffset);
		using var device = FrameBufferDevice.Open(_path, Ioctl);

		//Act
		Draw(device);

		//Assert
		GetDrawnPixels(4).Should().Equal(GetVisiblePixels(xOffset, yOffset));
	}

	[Fact]
	public void the_visible_part_is_found_with_16_bits_too()
	{
		//Arrange
		_screenInfo.bits_per_pixel = 16;
		_screenInfo.red = new fb_bitfield { offset = 11, length = 5 };
		_screenInfo.green = new fb_bitfield { offset = 5, length = 6 };
		_screenInfo.blue = new fb_bitfield { offset = 0, length = 5 };
		SetOffsets(3, 2);
		using var device = FrameBufferDevice.Open(_path, Ioctl);

		//Act
		Draw(device);

		//Assert
		GetDrawnPixels(2).Should().Equal(GetVisiblePixels(3, 2));
	}

	[Fact]
	public void the_picture_follows_when_something_else_moves_the_visible_part()
	{
		//Arrange
		using var device = FrameBufferDevice.Open(_path, Ioctl);
		SetOffsets(1, 4);

		//Act
		Draw(device);

		//Assert
		GetDrawnPixels(4).Should().Equal(GetVisiblePixels(1, 4));
	}

	[Fact]
	public void a_visible_part_outside_the_memory_is_not_followed()
	{
		//Arrange
		SetOffsets(0, 2);
		using var device = FrameBufferDevice.Open(_path, Ioctl);
		SetOffsets(0, Lines);

		//Act
		Draw(device);

		//Assert
		GetDrawnPixels(4).Should().Equal(GetVisiblePixels(0, 2));
	}

	[Fact]
	public void the_head_does_not_move_the_visible_part()
	{
		//Arrange
		SetOffsets(2, 5);

		//Act
		using var device = FrameBufferDevice.Open(_path, Ioctl);
		Draw(device);

		//Assert
		_requestedOffsets.Distinct().Should().Equal((2u, 5u));
	}

	[Fact]
	public void the_memory_is_mapped_as_far_as_the_visible_part_can_move()
	{
		//Arrange
		var fixedInfo = new fb_fix_screeninfo { line_length = 100, smem_len = 5000 };
		var screenInfo = new fb_var_screeninfo { yres = 10, yres_virtual = 30, yoffset = 5 };

		//Act
		var whole = FrameBufferDevice.GetMappedLength(fixedInfo, screenInfo);
		fixedInfo.smem_len = 0;
		var unknownSize = FrameBufferDevice.GetMappedLength(fixedInfo, screenInfo);

		//Assert
		whole.Should().Be(3000);
		unknownSize.Should().Be(1500);
	}

	[Fact]
	public void the_refresh_wait_names_screen_0()
	{
		//Arrange
		using var device = FrameBufferDevice.Open(_path, Ioctl);

		//Act
		device.VSync();

		//Assert
		_calls.Should().Contain(FbIoCtl.FBIO_WAITFORVSYNC);
		_wasWaitArgumentNull.Should().BeFalse();
		_waitArgument.Should().Be(0u);
	}

	[Fact]
	public void a_missing_device_is_reported_with_what_to_check()
	{
		//Arrange
		var path = Path.Combine(Path.GetTempPath(), $"no-such-frame-buffer-{Guid.NewGuid():N}");

		//Act
		var act = () => FrameBufferDevice.Open(path);

		//Assert
		var message = act.Should().Throw<FrameBufferDeviceException>().Which.Message;
		message.Should().Contain(path);
		message.Should().Contain("No such file or directory");
		message.Should().Contain("FRAMEBUFFER");
	}

	[Fact]
	public void a_file_that_is_no_frame_buffer_is_reported()
	{
		//Act
		var act = () => FrameBufferDevice.Open(_path);

		//Assert
		var message = act.Should().Throw<FrameBufferDeviceException>().Which.Message;
		message.Should().Contain(_path);
		message.Should().Contain("Inappropriate ioctl for device");
	}

	[Fact]
	public void a_device_that_may_not_be_opened_is_reported_with_the_group()
	{
		//Act
		var message = new FrameBufferDeviceException("/dev/some-fb", "Permission denied", 13).Message;

		//Assert
		message.Should().Contain("/dev/some-fb");
		message.Should().Contain("Permission denied");
		message.Should().Contain("'video'");
	}

	[Theory]
	[InlineData(8u, 0u)]
	[InlineData(32u, 8u)]
	public void a_pixel_format_the_head_cannot_draw_is_reported(uint bitsPerPixel, uint blueOffset)
	{
		//Arrange
		_screenInfo.bits_per_pixel = bitsPerPixel;
		_screenInfo.blue.offset = blueOffset;

		//Act
		var act = () => FrameBufferDevice.Open(_path, Ioctl);

		//Assert
		act.Should().Throw<FrameBufferDeviceException>().Which.Message.Should().Contain(_path);
	}

	[Fact]
	public void a_visible_part_that_does_not_fit_in_the_lines_is_reported()
	{
		//Arrange
		SetOffsets(LineLength / 4, 0);

		//Act
		var act = () => FrameBufferDevice.Open(_path, Ioctl);

		//Assert
		act.Should().Throw<FrameBufferDeviceException>().Which.Message.Should().Contain(_path);
	}

	private void SetOffsets(int x, int y) => (_screenInfo.xoffset, _screenInfo.yoffset) = ((uint)x, (uint)y);

	// What a DRM-backed driver answers: it refuses the head's own pixel format, and the refresh wait while a display
	// server runs.
	private int Ioctl(int fd, FbIoCtl code, void* argument)
	{
		_calls.Add(code);
		switch (code)
		{
			case FbIoCtl.FBIOGET_VSCREENINFO:
				*(fb_var_screeninfo*)argument = _screenInfo;
				return 0;
			case FbIoCtl.FBIOGET_FSCREENINFO:
				*(fb_fix_screeninfo*)argument = new fb_fix_screeninfo { line_length = LineLength, smem_len = LineLength * Lines };
				return 0;
			case FbIoCtl.FBIOPUT_VSCREENINFO:
				var requested = (fb_var_screeninfo*)argument;
				_requestedOffsets.Add((requested->xoffset, requested->yoffset));
				Marshal.SetLastPInvokeError(EINVAL);
				return -1;
			case FbIoCtl.FBIO_WAITFORVSYNC:
				_wasWaitArgumentNull = argument is null;
				_waitArgument = argument is null ? null : *(uint*)argument;
				Marshal.SetLastPInvokeError(EBUSY);
				return -1;
			default:
				throw new InvalidOperationException($"The head made an unexpected call: {code}.");
		}
	}

	private static void Draw(FrameBufferDevice device)
	{
		using var surface = GfxSurface.Create(new GfxImageInfo(Width, Height, device.PixelFormat, GfxAlphaType.Premul));
		surface.Canvas.Clear(GfxColors.White);
		device.VSync();
		device.Show(surface);
	}

	private int[] GetDrawnPixels(int bytesPerPixel)
		=> File.ReadAllBytes(_path)
			.Select((value, index) => (value, index))
			.Where(item => item.value != 0)
			.Select(item => item.index / LineLength * 1000 + item.index % LineLength / bytesPerPixel)
			.Distinct()
			.ToArray();

	// A pixel is its line times 1000 plus its column.
	private static int[] GetVisiblePixels(int xOffset, int yOffset)
		=> Enumerable.Range(yOffset, Height)
			.SelectMany(line => Enumerable.Range(xOffset, Width).Select(column => line * 1000 + column))
			.ToArray();
}
