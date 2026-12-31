#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.UI.TestHeads;
using CodeBrix.Platform.UI.Graphics.Internal;
using Microsoft.UI;
using SilverAssertions;
using Windows.Foundation;
using Xunit;
using Wgpu = CodeBrix.GraphicsCore.WebGpu.Native.WebGpu;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>
/// The one frame an OnDemand view asks for itself after its device was lost, counted in Render events of the element. The
/// view is host-free: its engine and scheduler are attached here, its driver runs a requested frame at once, and the
/// tests paint it as the head does. That a hidden view is not painted, and that the loss brings a paint, are UIReqs
/// scenarios.
/// </summary>
public sealed class WebGpuOnDemandLossGpuTests : IDisposable
{
	private readonly List<string> _events = new();
	private readonly WebGpuDeviceOptions _options = TestGpu.Options();
	private WebGpuRenderView? _view;
	private DirectGpuLatch? _latch;
	private TestGraphiteHead? _head;
	private int _renders;

	public void Dispose()
	{
		_view?.LeaveTree();
		_head?.Dispose();
		_latch?.Dispose();
	}

	private WebGpuRenderView View => _view!;

	// A loaded view of 32 x 24 pixels that has run its first frame, all red.
	private void Show(WebGpuFrameDriver driver = WebGpuFrameDriver.OnDemand)
	{
		TestGpu.RequireAdapter();
		_view = new WebGpuRenderView
		{
			DeviceOptions = _options, FrameDriver = driver, ClearColor = Colors.Red,
			TargetFrameRate = 0.001, // Continuous: no second frame by itself during a test
		};
		_view.Render += (_, _) =>
		{
			_renders++;
			_events.Add("Render");
		};
		_view.DeviceReady += (_, _) => _events.Add("DeviceReady");
		_view.DeviceLost += (_, _) => _events.Add("DeviceLost");
		_view.RenderPathChanged += (_, e) => _events.Add($"{e.OldPath}->{e.NewPath}");
		_view.Engine().Attach(WebGpuDeviceGateDecision.Proceed, _head is null ? null : () => _head);
		_view.Engine().SetPixelSize(32, 24);
		_view.Scheduler.Attach();
		_renders.Should().Be(1);
		_events.Clear();
	}

	private void ShowOnHead()
	{
		_latch = DirectGpuLatch.On();
		_head = TestGpu.CreateHeadOrSkip();
		Show();
		View.RenderPath.Should().NotBe(WebGpuRenderPath.Readback);
	}

	private void Paint(int times = 1)
	{
		using var window = new GfxBitmap(new GfxImageInfo(32, 24, GfxColorType.Bgra8888, GfxAlphaType.Premul));
		using var canvas = new GfxCanvas(window);
		for (var i = 0; i < times; i++)
		{
			View.Paint(canvas, new Size(32, 24));
		}
	}

	private GfxColor? Picture()
	{
		using var captured = View.Surface.CaptureFrame();
		if (captured is null)
		{
			return null;
		}

		using var bitmap = new GfxBitmap(new GfxImageInfo(captured.Width, captured.Height, GfxColorType.Bgra8888, GfxAlphaType.Unpremul));
		captured.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0).Should().BeTrue();
		return bitmap.GetPixel(8, 8);
	}

	[Theory]
	[InlineData(DeviceLossKind.Fault)]
	[InlineData(DeviceLossKind.Destroyed)]
	public void an_idle_view_renders_once_more_on_a_new_device(DeviceLossKind kind)
	{
		//Arrange
		Show();
		var presented = View.Surface.FramesPresented;

		//Act
		DeviceLoss.Cause(View.Device, kind);
		Paint(5);

		//Assert: nothing is rendered on the lost device, and the resources can be made before the frame renders.
		_events.Should().Equal("DeviceLost", "Readback->None", "None->Readback", "DeviceReady", "Render");
		View.Surface.FramesPresented.Should().Be(presented + 1);
		Picture().Should().Be(GfxColors.Red);
	}

	[Theory]
	[InlineData(DeviceLossKind.Fault)]
	[InlineData(DeviceLossKind.Destroyed)]
	public void a_loss_that_the_applications_own_frame_meets_is_followed_by_one_more_frame(DeviceLossKind kind)
	{
		//Arrange
		Show();
		var once = true;
		View.Render += (_, _) =>
		{
			if (once)
			{
				once = false;
				DeviceLoss.Cause(View.Device, kind);
			}
		};

		//Act
		View.Invalidate();
		var afterLoss = Picture();
		Paint(5);

		//Assert
		afterLoss.Should().BeNull("the picture of the lost device is dropped");
		_events.Should().Equal("Render", "DeviceLost", "Readback->None", "None->Readback", "DeviceReady", "Render");
		Picture().Should().Be(GfxColors.Red);
	}

	[Fact]
	public void every_loss_gets_its_own_frame()
	{
		//Arrange
		Show();

		//Act
		for (var i = 0; i < 3; i++)
		{
			DeviceLoss.Cause(View.Device, DeviceLossKind.Fault);
			Paint(2);
		}

		//Assert
		_renders.Should().Be(1 + 3);
		_events.Count(e => e == "DeviceReady").Should().Be(3);
		Picture().Should().Be(GfxColors.Red);
	}

	[Fact]
	public void a_renderer_that_loses_every_device_does_not_make_the_view_replace_devices_for_ever()
	{
		//Arrange
		Show();
		View.Render += (_, _) => DeviceLoss.Cause(View.Device, DeviceLossKind.Fault);

		//Act
		View.Invalidate();
		Paint(20);
		var rendered = _renders;
		View.Invalidate();
		Paint(20);

		//Assert: the invalidated frame and the view's own one; then only what the application asks for.
		rendered.Should().Be(1 + 2);
		_renders.Should().Be(1 + 3);
	}

	[Fact]
	public void without_a_loss_a_view_renders_exactly_what_was_asked_for()
	{
		//Arrange
		Show();

		//Act
		Paint(10);
		var afterPaints = _renders;
		for (var i = 0; i < 3; i++)
		{
			View.Invalidate();
			Paint(4);
		}

		var afterInvalidates = _renders;
		View.ClearColor = Colors.Blue;
		Paint(4);
		var afterProperty = _renders;
		View.Engine().SetPixelSize(48, 40);
		View.Scheduler.NotifyResized();
		Paint(4);
		var afterResize = _renders;
		View.DeviceOptions = TestGpu.Options();
		Paint(4);

		//Assert
		afterPaints.Should().Be(1);
		afterInvalidates.Should().Be(4);
		afterProperty.Should().Be(5);
		afterResize.Should().Be(6);
		_renders.Should().Be(7, "new options replace the device at the next frame, as ever");
	}

	[Fact]
	public void an_error_that_is_not_a_loss_is_followed_by_no_extra_frame()
	{
		//Arrange
		Show();
		var once = true;
		View.Render += (_, _) =>
		{
			if (once)
			{
				once = false;
				ReportError(View.Device);
			}
		};

		//Act
		View.Invalidate();
		Paint(5);

		//Assert
		_events.Should().Equal("Render", "DeviceLost", "Readback->None");
	}

	[Theory]
	[InlineData(WebGpuFrameDriver.Continuous)]
	[InlineData(WebGpuFrameDriver.Manual)]
	public void the_other_drivers_get_no_extra_frame(WebGpuFrameDriver driver)
	{
		//Arrange: under Manual nothing renders by itself, so its first frame is made here.
		if (driver == WebGpuFrameDriver.Continuous)
		{
			Show(driver);
		}
		else
		{
			Show();
			View.FrameDriver = driver;
		}

		//Act
		DeviceLoss.Cause(View.Device, DeviceLossKind.Fault);
		Paint(5);
		var afterLoss = _events.Count;
		View.BeginFrame().Should().NotBeNull();
		View.EndFrame();
		Paint(5);
		var afterFrame = _events.ToArray();
		View.BeginFrame().Should().NotBeNull();
		View.EndFrame();

		//Assert: found when a frame ends and replaced by the next one, as before.
		afterLoss.Should().Be(0);
		afterFrame.Should().Equal("DeviceLost", "Readback->None");
		_events.Should().Equal("DeviceLost", "Readback->None", "None->Readback", "DeviceReady");
		Picture().Should().Be(GfxColors.Red);
	}

	[Fact]
	public void a_view_that_is_not_loaded_renders_nothing()
	{
		//Arrange
		Show();

		//Act
		DeviceLoss.Cause(View.Device, DeviceLossKind.Fault);
		View.LeaveTree();
		Paint(5);

		//Assert
		_events.Should().Equal("DeviceLost", "Readback->None");
		_renders.Should().Be(1);
	}

	[Fact]
	public void a_replacement_that_cannot_be_created_renders_nothing_and_is_not_tried_again()
	{
		//Arrange: the options object is read again when the next device is created.
		Show();
		_options.RenderPath = TestGpu.AbsentOptions().RenderPath;
		_options.Backends = TestGpu.AbsentOptions().Backends;

		//Act
		DeviceLoss.Cause(View.Device, DeviceLossKind.Fault);
		Paint(5);
		View.Invalidate();
		Paint(5);

		//Assert: the loss, then the reason why there is no new device - once.
		_events.Should().Equal("DeviceLost", "Readback->None", "DeviceLost");
		View.IsDeviceReady.Should().BeFalse();
		Picture().Should().BeNull();
	}

	[Theory]
	[InlineData(DeviceLossKind.Fault)]
	[InlineData(DeviceLossKind.Destroyed)]
	public void a_lost_head_device_is_followed_by_one_frame_too(DeviceLossKind kind)
	{
		//Arrange
		ShowOnHead();

		//Act: the head has no device for a while.
		DeviceLoss.Cause(_head!.Device, kind);
		_head.Available = false;
		Paint(5);

		//Assert
		_events.Count(e => e == "Render").Should().Be(1);
		_events.Should().EndWith(new[] { "DeviceReady", "Render" });
		View.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		Picture().Should().Be(GfxColors.Red);
	}

	[Fact]
	public void a_head_that_has_a_new_device_already_gets_the_frame_on_it()
	{
		//Arrange
		ShowOnHead();
		var direct = View.RenderPath;

		//Act
		_head!.ReplaceDevice();
		Paint(5);

		//Assert
		_events.Should().Equal("DeviceLost", $"{direct}->None", $"None->{direct}", "DeviceReady", "Render");
		View.Device.Should().Be(_head.Device);
		Picture().Should().Be(GfxColors.Red);
	}

	private static unsafe void ReportError(Device device)
	{
		var invalid = new BufferDescriptor { Usage = BufferUsage.MapRead | BufferUsage.Storage, Size = 64 };
		var buffer = Wgpu.DeviceCreateBuffer(device, &invalid);
		if (!buffer.IsNull)
		{
			Wgpu.BufferRelease(buffer);
		}
	}
}
