#nullable enable

using System;
using System.Linq;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.UI.TestHeads;
using CodeBrix.Platform.UI.Graphics.Internal;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>
/// The loss of the device under the view, on this machine's software adapter: between frames, inside a frame, with a
/// read-back in flight, during DeviceReady and together with a new size, on the view's own device and on the head's. The
/// view must raise DeviceLost once and draw again on a new device. Also a frame texture the device really refuses.
/// </summary>
public sealed class WebGpuDeviceLossGpuTests : IDisposable
{
	private readonly RecordingEngineHost _host = new();
	private readonly WebGpuRenderEngine _engine;
	private DirectGpuLatch? _latch;
	private TestGraphiteHead? _head;
	private TrianglePipeline? _triangle;

	public WebGpuDeviceLossGpuTests()
	{
		_engine = new WebGpuRenderEngine(_host, TestGpu.CreateDevice);
		_host.OnReady = MakeTriangle;
		_host.OnLost = _ =>
		{
			_triangle?.Dispose();
			_triangle = null;
		};
	}

	public void Dispose()
	{
		_engine.Detach();
		_triangle?.Dispose();
		_head?.Dispose();
		_latch?.Dispose();
	}

	private Device Device => ((IWebGpuDeviceSource)_engine).Device;

	private int Ready => _host.Events.Count(e => e == "DeviceReady");

	private string[] Lost => _host.Events.Where(e => e.StartsWith("DeviceLost:", StringComparison.Ordinal)).ToArray();

	private void MakeTriangle() => _triangle = new TrianglePipeline(Device, _engine.Format);

	private void Attach()
	{
		TestGpu.RequireAdapter();
		_engine.Attach(WebGpuDeviceGateDecision.Proceed, _head is null ? null : () => _head);
		_engine.SetPixelSize(32, 24);
	}

	private void AttachToHead()
	{
		_latch = DirectGpuLatch.On();
		_head = TestGpu.CreateHeadOrSkip();
		Attach();
	}

	// What the view does for one frame of a built-in driver: it logs a rejected frame and goes on.
	private WebGpuFrameOutcome Frame(bool deferred = false)
	{
		var outcome = _engine.OpenFrame(wait: true);
		if (outcome == WebGpuFrameOutcome.Rendered)
		{
			End(deferred);
		}

		return outcome;
	}

	private void End(bool deferred = false)
	{
		_triangle!.Draw(_engine.Frame.Encoder, _engine.Frame.TextureView);
		try
		{
			_engine.EndFrame(deferred);
		}
		catch (WebGpuValidationException)
		{
		}
	}

	private void Frames(int count, bool deferred = false)
	{
		for (var frame = 0; frame < count; frame++)
		{
			Frame(deferred);
		}
	}

	private void AssertDrawingAgain(WebGpuRenderPath path)
	{
		Ready.Should().Be(2, "the lost device is replaced once");
		Lost.Should().HaveCount(1);
		Lost[0].Should().StartWith("DeviceLost:The WebGPU device reported an error and was replaced:");
		_engine.RenderPath.Should().Be(path);
		_engine.IsDeviceReady.Should().BeTrue();
		_host.PixelAt(1, 1).Should().Be(GfxColors.Red, "the picture is one of the new device");
	}

	// ------------------------------------------------------------------ the view's own device

	[Theory]
	[InlineData(DeviceLossKind.Fault, false)]
	[InlineData(DeviceLossKind.Fault, true)]
	[InlineData(DeviceLossKind.Destroyed, false)]
	[InlineData(DeviceLossKind.Destroyed, true)]
	public void a_device_lost_between_frames_is_replaced(DeviceLossKind kind, bool deferred)
	{
		//Arrange
		Attach();
		Frames(3, deferred);
		_engine.ClearColor = GfxColors.Red;

		//Act
		DeviceLoss.Cause(Device, kind);
		Frames(4, deferred);

		//Assert
		AssertDrawingAgain(WebGpuRenderPath.Readback);
	}

	[Theory]
	[InlineData(DeviceLossKind.Fault)]
	[InlineData(DeviceLossKind.Destroyed)]
	public void a_device_lost_inside_a_frame_is_replaced(DeviceLossKind kind)
	{
		//Arrange
		Attach();
		Frames(1);
		_engine.ClearColor = GfxColors.Red;

		//Act
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
		DeviceLoss.Cause(Device, kind);
		End();
		Frames(2);

		//Assert
		AssertDrawingAgain(WebGpuRenderPath.Readback);
	}

	[Theory]
	[InlineData(DeviceLossKind.Fault)]
	[InlineData(DeviceLossKind.Destroyed)]
	public void a_device_lost_with_a_frame_in_flight_is_replaced_after_the_flush(DeviceLossKind kind)
	{
		//Arrange
		Attach();
		Frames(1, deferred: true);
		_engine.ClearColor = GfxColors.Red;

		//Act
		DeviceLoss.Cause(Device, kind);
		var flushed = _engine.FlushPendingFrame();
		var readyAfterFlush = _engine.IsDeviceReady;
		Frames(1);

		//Assert
		flushed.Should().BeTrue();
		readyAfterFlush.Should().BeFalse();
		AssertDrawingAgain(WebGpuRenderPath.Readback);
	}

	[Theory]
	[InlineData(DeviceLossKind.Fault)]
	[InlineData(DeviceLossKind.Destroyed)]
	public void a_device_lost_together_with_a_new_size_is_replaced(DeviceLossKind kind)
	{
		//Arrange
		Attach();
		Frames(1);
		_engine.ClearColor = GfxColors.Red;

		//Act
		DeviceLoss.Cause(Device, kind);
		_engine.SetPixelSize(48, 40);
		Frames(3);

		//Assert
		AssertDrawingAgain(WebGpuRenderPath.Readback);
		_host.PictureSize.Should().Be((48, 40));
	}

	[Theory]
	[InlineData(DeviceLossKind.Fault)]
	[InlineData(DeviceLossKind.Destroyed)]
	public void a_device_lost_during_device_ready_is_replaced(DeviceLossKind kind)
	{
		//Arrange
		var loseIt = true;
		_host.OnReady = () =>
		{
			MakeTriangle();
			if (loseIt)
			{
				loseIt = false;
				DeviceLoss.Cause(Device, kind);
			}
		};
		_engine.ClearColor = GfxColors.Red;
		Attach();

		//Act
		Frames(4);

		//Assert
		AssertDrawingAgain(WebGpuRenderPath.Readback);
	}

	[Theory]
	[InlineData(DeviceLossKind.Fault)]
	[InlineData(DeviceLossKind.Destroyed)]
	public void the_events_of_a_loss_come_in_the_order_of_every_other_replacement(DeviceLossKind kind)
	{
		//Arrange
		Attach();
		Frames(1);

		//Act
		DeviceLoss.Cause(Device, kind);
		Frames(3);

		//Assert
		Lost.Should().HaveCount(1);
		_host.Events.Should().Equal(
			"Path:None->Readback", "DeviceReady",
			Lost[0], "ClearPresented", "Path:Readback->None",
			"Path:None->Readback", "DeviceReady");
	}

	[Fact]
	public void an_unload_after_a_loss_raises_device_lost_once_and_the_next_load_draws_again()
	{
		//Arrange
		Attach();
		Frames(1, deferred: true);

		//Act
		DeviceLoss.Cause(Device, DeviceLossKind.Destroyed);
		_engine.Detach();
		var afterDetach = Lost;
		_engine.ClearColor = GfxColors.Red;
		Attach();
		Frames(1);

		//Assert
		afterDetach.Should().Equal("DeviceLost:The view was unloaded.");
		Lost.Should().HaveCount(1);
		Ready.Should().Be(2);
		_host.PixelAt(1, 1).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void the_views_own_release_of_its_device_is_not_a_loss()
	{
		//Arrange
		Attach();
		Frames(1);
		var device = _engine.ViewDevice!;

		//Act
		_engine.Detach();

		//Assert
		device.TakeUncapturedErrors().Should().BeEmpty();
		Lost.Should().Equal("DeviceLost:The view was unloaded.");
	}

	[Theory]
	[InlineData(DeviceLossKind.Fault)]
	[InlineData(DeviceLossKind.Destroyed)]
	public void the_owner_hears_of_a_loss_at_once_and_not_of_a_release(DeviceLossKind kind)
	{
		//Arrange
		Attach();
		Frames(1);

		//Act
		DeviceLoss.Cause(Device, kind);
		var gone = _host.DevicesGone;
		Frames(2);
		_engine.Detach();

		//Assert
		gone.Should().Be(1);
		_host.DevicesGone.Should().Be(1);
	}

	// ------------------------------------------------------------------ the head's device

	[Theory]
	[InlineData(DeviceLossKind.Fault, false)]
	[InlineData(DeviceLossKind.Fault, true)]
	[InlineData(DeviceLossKind.Destroyed, false)]
	[InlineData(DeviceLossKind.Destroyed, true)]
	public void a_head_device_that_is_lost_means_readback_and_then_the_heads_new_device(DeviceLossKind kind, bool insideFrame)
	{
		//Arrange
		AttachToHead();
		Frames(2);
		var direct = _engine.RenderPath;
		_engine.ClearColor = GfxColors.Red;

		//Act: the head hears of the loss at once (its device-lost callback) and has a new device a little later.
		if (insideFrame)
		{
			_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
		}

		DeviceLoss.Cause(_head!.Device, kind);
		_head.Available = false;
		if (insideFrame)
		{
			End();
		}

		Frames(2);
		var between = (_engine.RenderPath, Pixel: _host.PixelAt(1, 1));
		_head.ReplaceDevice();
		_head.Available = true;
		Frames(1);

		//Assert
		direct.Should().NotBe(WebGpuRenderPath.Readback);
		between.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		between.Pixel.Should().Be(GfxColors.Red);
		_engine.RenderPath.Should().Be(direct);
		Device.Should().Be(_head.Device);
		_host.PixelAt(1, 1).Should().Be(GfxColors.Red);
		Ready.Should().Be(3);
		Lost.Should().HaveCount(2);
	}

	[Fact]
	public void a_frame_texture_the_heads_device_really_refuses_ends_in_readback()
	{
		//Arrange: larger than any device's texture limit.
		AttachToHead();
		_engine.SetPixelSize(1_000_000, 16);

		//Act
		var refused = _engine.OpenFrame(wait: true);
		var after = _engine.RenderPath;
		Frames(2);
		_engine.ClearColor = GfxColors.Red;
		_engine.SetPixelSize(32, 24);
		Frames(1);

		//Assert
		refused.Should().Be(WebGpuFrameOutcome.NotReady);
		after.Should().Be(WebGpuRenderPath.Readback);
		Lost.Should().HaveCount(1);
		Lost[0].Should().Contain("Readback is used");
		Ready.Should().Be(2, "the head's device once, then the view's own");
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		_host.PixelAt(1, 1).Should().Be(GfxColors.Red);
	}
}
