using System;
using System.Linq;
using System.Threading;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.TestHeads;
using CodeBrix.Platform.UI.Graphics.Internal;
using CodeBrix.GraphicsCore.WebGpu.Native;
using SilverAssertions;
using CodeBrix.GraphicsCore.Skia;
using Xunit;
using Wgpu = CodeBrix.GraphicsCore.WebGpu.Native.WebGpu;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>
/// The direct render path on a head's own GPU device: a <see cref="TestGraphiteHead"/> behind the seam a GPU head
/// registers. Render the clear colour and a triangle into the frame textures on the head's device -> wrap the published
/// texture as a GfxImage on the head's Graphite recorder -> draw it the way a head draws a window frame (recorded into a
/// picture, played onto a surface of the recorder, submitted once) -> read the pixels. Every forced failure ends on
/// Readback. Each test skips with the reason where this machine has no software adapter.
/// </summary>
public sealed unsafe class WebGpuDirectGpuTests : IDisposable
{
	private readonly RecordingEngineHost _host = new();
	private readonly WebGpuRenderEngine _engine;
	private readonly DirectGpuLatch _latch = DirectGpuLatch.On();
	private TestGraphiteHead? _head;
	private TrianglePipeline? _triangle;
	private Func<IHeadGraphiteDevice?>? _probe;
	private string _path = "";

	public WebGpuDirectGpuTests()
	{
		WebGpuSharedDevicePresenter.InjectedFailure = WebGpuDirectFailurePoint.None;
		_engine = new WebGpuRenderEngine(_host, TestGpu.CreateDevice);
		_host.OnReady = () => _triangle = new TrianglePipeline(((IWebGpuDeviceSource)_engine).Device, _engine.Format);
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
		_latch.Dispose();
		WebGpuSharedDevicePresenter.InjectedFailure = WebGpuDirectFailurePoint.None;
	}

	private TestGraphiteHead Head => _head ??= TestGpu.CreateHeadOrSkip();

	// The direct path's name on this platform: the software adapter's backend is Vulkan on Linux, Direct3D 12 on Windows.
	private WebGpuRenderPath DirectPath => WebGpuSharedDevicePresenter.PathFor(Head.Backend);

	private void AttachAt(int width, int height)
	{
		_path = DirectPath.ToString();
		_probe = () => Head;
		_engine.Attach(WebGpuDeviceGateDecision.Proceed, _probe);
		_engine.SetPixelSize(width, height);
	}

	private void RenderOne(bool drawTriangle)
	{
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
		if (drawTriangle)
		{
			_triangle!.Draw(_engine.Frame.Encoder, _engine.Frame.TextureView);
		}

		_engine.EndFrame();
	}

	// The head's part: what the surface's paint would draw, recorded and played back onto the head's GPU surface.
	private GfxBitmap Paint(int width, int height) =>
		Head.DrawFrame(width, height, canvas =>
		{
			var image = _host.DirectSource?.AcquirePaintImage();
			if (image is not null)
			{
				canvas.DrawImage(image, new GfxRect(0, 0, width, height), new GfxSamplingOptions(GfxFilterMode.Nearest));
			}
		});

	private WebGpuSharedDevicePresenter Direct => (WebGpuSharedDevicePresenter)_engine.Presenter!;

	[Fact]
	public void the_view_renders_on_the_heads_device_and_the_path_is_its_backends()
	{
		//Arrange
		AttachAt(32, 32);

		//Act
		RenderOne(drawTriangle: false);
		IWebGpuDeviceSource source = _engine;

		//Assert
		_host.Events.Should().Equal($"Path:None->{_path}", "DeviceReady");
		_engine.RenderPath.Should().Be(DirectPath);
		source.Device.Should().Be(Head.Device);
		source.Queue.Should().Be(Head.Queue);
		source.Backend.Should().Be(Head.Backend);
		source.HasUncapturedErrorHandler.Should().BeFalse();
		(_engine.DeviceHandoff->Flags & CodebrixDeviceHandoff.FlagUncapturedErrorHandler).Should().Be(0u);
		_engine.ViewDevice!.IsOwned.Should().BeFalse();
		_host.DirectSource.Should().BeSameAs(Direct);
	}

	[Fact]
	public void clear_colour_and_triangle_reach_the_heads_surface_with_no_readback()
	{
		//Arrange
		AttachAt(80, 80);
		_engine.ClearColor = new GfxColor(200, 30, 40);

		//Act
		RenderOne(drawTriangle: true);
		using var pixels = Paint(80, 80);

		//Assert
		pixels.GetPixel(2, 2).Should().Be(new GfxColor(200, 30, 40));
		pixels.GetPixel(77, 77).Should().Be(new GfxColor(200, 30, 40));
		pixels.GetPixel(40, 45).Should().Be(new GfxColor(0, 255, 0));
		Direct.ReadbackCount.Should().Be(0L);
		Direct.FrameCount.Should().Be(1L);
	}

	[Fact]
	public void the_wrapped_image_is_the_texture_itself_and_is_cached_per_texture()
	{
		//Arrange
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);

		//Act
		var first = _host.DirectSource!.AcquirePaintImage();
		var again = _host.DirectSource!.AcquirePaintImage();

		//Assert
		first.Should().NotBeNull();
		first!.IsTextureBacked.Should().BeTrue();
		again.Should().BeSameAs(first);
		(first.Width, first.Height).Should().Be((16, 16));
	}

	[Fact]
	public void every_frame_shows_the_newest_picture_through_the_head()
	{
		//Arrange
		AttachAt(24, 24);
		var colours = new[] { GfxColors.Red, GfxColors.Blue, new GfxColor(255, 255, 0), GfxColors.White, new GfxColor(0, 128, 255) };

		//Act + Assert
		foreach (var colour in colours)
		{
			_engine.ClearColor = colour;
			RenderOne(drawTriangle: false);
			using var pixels = Paint(24, 24);
			pixels.GetPixel(12, 12).Should().Be(colour);
		}

		Direct.ReadbackCount.Should().Be(0L);
	}

	[Fact]
	public void a_frame_never_renders_into_the_published_texture_nor_the_one_painted_last()
	{
		//Arrange
		AttachAt(8, 8);
		var violations = 0;
		var slotsUsed = new System.Collections.Generic.HashSet<int>();

		//Act: paint after some frames and not others, so "published" and "painted" diverge.
		for (var i = 0; i < 24; i++)
		{
			_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
			var write = Direct.WriteSlot;
			slotsUsed.Add(write);
			if (write == Direct.PublishedSlot || write == Direct.PaintedSlot)
			{
				violations++;
			}

			_engine.EndFrame();
			if (i % 3 == 0)
			{
				_host.DirectSource!.AcquirePaintImage();
			}
		}

		//Assert
		violations.Should().Be(0);
		slotsUsed.Count.Should().Be(WebGpuSharedDevicePresenter.SlotCount);
	}

	[Fact]
	public void a_resize_renders_new_textures_and_the_last_frame_stays_paintable_until_then()
	{
		//Arrange
		AttachAt(40, 20);
		_engine.ClearColor = GfxColors.Blue;
		RenderOne(drawTriangle: false);
		_host.DirectSource!.AcquirePaintImage();

		//Act
		_engine.SetPixelSize(20, 40);
		var beforeNextFrame = _host.DirectSource!.AcquirePaintImage()!;
		var beforeSize = (beforeNextFrame.Width, beforeNextFrame.Height);
		_engine.ClearColor = GfxColors.Red;
		RenderOne(drawTriangle: false);
		var after = _host.DirectSource!.AcquirePaintImage()!;
		using var pixels = Paint(20, 40);

		//Assert
		beforeSize.Should().Be((40, 20));
		(after.Width, after.Height).Should().Be((20, 40));
		pixels.GetPixel(10, 30).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void a_picture_recorded_before_teardown_still_plays_after_it()
	{
		//Arrange
		AttachAt(16, 16);
		_engine.ClearColor = GfxColors.Blue;
		RenderOne(drawTriangle: false);
		using var recorder = new GfxPictureRecorder();
		var canvas = recorder.BeginRecording(new GfxRect(0, 0, 16, 16));
		canvas.DrawImage(_host.DirectSource!.AcquirePaintImage()!, 0, 0, new GfxSamplingOptions(GfxFilterMode.Nearest), null);
		using var picture = recorder.EndRecording();

		//Act: the view leaves the tree (its frame textures released) while the picture still holds the wrapper - Skia's
		// release callback keeps the texture alive until the picture is gone.
		_engine.Detach();
		using var pixels = Head.DrawFrame(16, 16, c => c.DrawPicture(picture));

		//Assert
		pixels.GetPixel(8, 8).Should().Be(GfxColors.Blue);
		_engine.RenderPath.Should().Be(WebGpuRenderPath.None);
	}

	[Fact]
	public void detach_raises_device_lost_and_reattach_uses_the_heads_device_again()
	{
		//Arrange
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);

		//Act
		_engine.Detach();
		var afterDetach = (_engine.RenderPath, Source: _host.DirectSource);
		_engine.Attach(WebGpuDeviceGateDecision.Proceed, _probe);
		RenderOne(drawTriangle: true);
		using var pixels = Paint(16, 16);

		//Assert
		afterDetach.RenderPath.Should().Be(WebGpuRenderPath.None);
		afterDetach.Source.Should().BeNull();
		_host.Events.Should().Equal(
			$"Path:None->{_path}", "DeviceReady",
			"DeviceLost:The view was unloaded.", "ClearPresented", $"Path:{_path}->None",
			$"Path:None->{_path}", "DeviceReady");
		pixels.GetPixel(8, 9).Should().Be(new GfxColor(0, 255, 0));
	}

	[Fact]
	public void the_manual_driver_renders_direct_frames_from_a_worker_thread_while_the_paint_reads_them()
	{
		//Arrange
		AttachAt(32, 32);
		_engine.ClearColor = GfxColors.Blue;
		var rendered = 0;
		var stop = 0;
		Exception? failure = null;
		var worker = new Thread(() =>
		{
			try
			{
				while (Volatile.Read(ref stop) == 0)
				{
					if (_engine.OpenFrame(wait: true) == WebGpuFrameOutcome.Rendered)
					{
						_triangle?.Draw(_engine.Frame.Encoder, _engine.Frame.TextureView);
						_engine.EndFrame();
						Interlocked.Increment(ref rendered);
					}
				}
			}
			catch (Exception e)
			{
				failure = e;
			}
		}) { Name = "direct manual render thread" };

		//Act: the test thread is the head (paints and plays back) while the worker renders.
		worker.Start();
		var paints = 0;
		var deadline = DateTime.UtcNow.AddSeconds(1.5);
		GfxColor centre = default;
		while (DateTime.UtcNow < deadline)
		{
			if (_host.DirectSource is not null)
			{
				using var pixels = Paint(32, 32);
				centre = pixels.GetPixel(16, 18);
				paints++;
			}
		}

		Volatile.Write(ref stop, 1);
		worker.Join();

		//Assert
		failure.Should().BeNull();
		rendered.Should().BeGreaterThan(10);
		paints.Should().BeGreaterThan(5);
		centre.Should().Be(new GfxColor(0, 255, 0));
		Direct.ReadbackCount.Should().Be(0L);
	}

	[Fact]
	public void an_error_a_renderer_causes_on_the_heads_device_is_caught_and_starts_over()
	{
		//Arrange
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);
		var device = ((IWebGpuDeviceSource)_engine).Device;

		//Act: without the frame's error scope the head would hear about this invalid buffer, and the view would not.
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
		var invalid = new BufferDescriptor { Usage = BufferUsage.MapRead | BufferUsage.Storage, Size = 64 };
		var buffer = Wgpu.DeviceCreateBuffer(device, &invalid);
		if (!buffer.IsNull)
		{
			Wgpu.BufferRelease(buffer);
		}

		_engine.EndFrame();
		var afterError = (_engine.IsDeviceReady, _host.LastLostReason);
		RenderOne(drawTriangle: false);

		//Assert
		afterError.IsDeviceReady.Should().BeFalse();
		afterError.LastLostReason.Should().StartWith("The WebGPU device reported an error and was replaced:");
		_engine.RenderPath.Should().Be(DirectPath);
		_host.Events.Count(e => e == "DeviceReady").Should().Be(2);
	}

	[Fact]
	public void an_error_in_device_ready_on_the_heads_device_is_caught()
	{
		//Arrange
		var failOnce = true;
		_host.OnReady = () =>
		{
			if (failOnce)
			{
				failOnce = false;
				var invalid = new BufferDescriptor { Usage = BufferUsage.MapRead | BufferUsage.Storage, Size = 64 };
				var buffer = Wgpu.DeviceCreateBuffer(((IWebGpuDeviceSource)_engine).Device, &invalid);
				if (!buffer.IsNull)
				{
					Wgpu.BufferRelease(buffer);
				}
			}
		};
		AttachAt(16, 16);

		//Act
		var first = _engine.OpenFrame(wait: true);
		RenderOne(drawTriangle: false);

		//Assert
		first.Should().Be(WebGpuFrameOutcome.NotReady);
		_host.LastLostReason.Should().StartWith("The WebGPU device reported an error and was replaced:");
		_engine.RenderPath.Should().Be(DirectPath);
	}

	// ------------------------------------------------------------------ fallback to Readback

	[Fact]
	public void with_the_latch_off_the_view_runs_readback_even_on_a_gpu_head()
	{
		//Arrange
		using var off = DirectGpuLatch.Off();
		AttachAt(16, 16);

		//Act
		RenderOne(drawTriangle: false);

		//Assert
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		_engine.ViewDevice!.IsOwned.Should().BeTrue();
		_host.DirectSource.Should().BeNull();
	}

	[Fact]
	public void the_heads_device_reports_its_adapter_features_and_limits_the_same_way()
	{
		//Arrange
		AttachAt(16, 16);
		WebGpuDeviceInfo? atReady = null;
		_host.OnReady += () => atReady = _engine.DeviceInfo;

		//Act
		RenderOne(drawTriangle: false);
		var info = _engine.DeviceInfo;

		//Assert
		_engine.RenderPath.Should().Be(DirectPath);
		atReady.Should().BeSameAs(info);
		info!.Backend.Should().Be(Head.Backend);
		info.AdapterName.Should().NotBeNullOrEmpty();
		foreach (var feature in info.Features)
		{
			Wgpu.DeviceHasFeature(((IWebGpuDeviceSource)_engine).Device, feature).Should().Be(1u);
		}

		info.Limits.MaxTextureDimension2D.Should().BeGreaterThanOrEqualTo(8192u);
		info.AdapterFeatures.Should().NotBeEmpty();
		info.Features.Should().BeSubsetOf(info.AdapterFeatures);
	}

	[Fact]
	public void require_owned_device_runs_readback_on_an_owned_device_although_the_head_shares_its_own()
	{
		//Arrange
		_engine.RequireOwnedDevice = true;
		AttachAt(32, 32);
		_engine.ClearColor = new GfxColor(200, 30, 40);

		//Act
		RenderOne(drawTriangle: true);

		//Assert
		Head.IsAvailable.Should().BeTrue();
		_host.Events.Should().Equal("Path:None->Readback", "DeviceReady");
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		_engine.ViewDevice!.IsOwned.Should().BeTrue();
		((IWebGpuDeviceSource)_engine).HasUncapturedErrorHandler.Should().BeTrue();
		_engine.DeviceInfo.Should().NotBeNull();
		_host.DirectSource.Should().BeNull();
		_host.PixelAt(2, 2).Should().Be(new GfxColor(200, 30, 40));
		_host.PixelAt(16, 18).Should().Be(new GfxColor(0, 255, 0));
	}

	[Fact]
	public void switching_require_owned_device_replaces_the_device_at_the_next_frame_both_ways()
	{
		//Arrange
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);
		var shared = _engine.RenderPath;

		//Act
		_engine.RequireOwnedDevice = true;
		RenderOne(drawTriangle: false);
		var owned = (_engine.RenderPath, _engine.ViewDevice!.IsOwned);
		_engine.RequireOwnedDevice = false;
		RenderOne(drawTriangle: false);

		//Assert
		shared.Should().Be(DirectPath);
		owned.Should().Be((WebGpuRenderPath.Readback, true));
		_engine.RenderPath.Should().Be(DirectPath);
		_host.Events.Should().Equal(
			$"Path:None->{_path}", "DeviceReady",
			"DeviceLost:Device options changed.", "ClearPresented", $"Path:{_path}->None", "Path:None->Readback", "DeviceReady",
			"DeviceLost:Device options changed.", "ClearPresented", "Path:Readback->None", $"Path:None->{_path}", "DeviceReady");
	}

	[Fact]
	public void changing_the_device_options_leaves_the_heads_device_alone()
	{
		//Arrange
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);

		//Act
		_engine.DeviceOptions = TestGpu.Options();
		RenderOne(drawTriangle: false);

		//Assert
		_host.Events.Should().Equal($"Path:None->{_path}", "DeviceReady");
	}

	[Fact]
	public void a_head_that_shares_no_device_means_readback()
	{
		//Arrange
		TestGpu.RequireAdapter();
		_engine.Attach(WebGpuDeviceGateDecision.Proceed, () => null);
		_engine.SetPixelSize(16, 16);
		_engine.ClearColor = GfxColors.Red;

		//Act
		RenderOne(drawTriangle: false);

		//Assert
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		_host.PixelAt(8, 8).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void a_head_without_a_recorder_falls_back_to_readback_at_the_next_frame()
	{
		//Arrange
		Head.HideRecorder = true;
		AttachAt(16, 16);
		_engine.ClearColor = GfxColors.Red;
		RenderOne(drawTriangle: false);

		//Act
		var painted = _host.DirectSource!.AcquirePaintImage();
		RenderOne(drawTriangle: false);

		//Assert
		painted.Should().BeNull();
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		_host.LastLostReason.Should().Contain("no Graphite recorder");
		_host.PixelAt(8, 8).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void an_injected_device_refusal_falls_back_to_readback()
	{
		//Arrange
		TestGpu.RequireAdapter();
		WebGpuSharedDevicePresenter.InjectedFailure = WebGpuDirectFailurePoint.Device;
		AttachAt(16, 16);
		_engine.ClearColor = GfxColors.Red;

		//Act
		RenderOne(drawTriangle: false);

		//Assert
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		_host.PixelAt(8, 8).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void a_frame_texture_the_heads_device_refuses_falls_back_to_readback_in_the_same_frame()
	{
		//Arrange
		TestGpu.RequireAdapter();
		WebGpuSharedDevicePresenter.InjectedFailure = WebGpuDirectFailurePoint.Target;
		AttachAt(16, 16);
		_engine.ClearColor = GfxColors.Red;

		//Act
		var first = _engine.OpenFrame(wait: true);
		WebGpuSharedDevicePresenter.InjectedFailure = WebGpuDirectFailurePoint.None;
		RenderOne(drawTriangle: false);

		//Assert
		first.Should().Be(WebGpuFrameOutcome.NotReady);
		_host.Events.Take(5).Should().Equal(
			$"Path:None->{_path}", "DeviceReady",
			$"DeviceLost:The {_path} render path could not be used (the frame texture was refused (injected failure)) - Readback is used.",
			"ClearPresented", $"Path:{_path}->Readback");
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		_host.PixelAt(8, 8).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void a_frame_the_paint_cannot_wrap_falls_back_to_readback_at_the_next_frame()
	{
		//Arrange
		AttachAt(16, 16);
		_engine.ClearColor = GfxColors.Red;
		RenderOne(drawTriangle: false);

		//Act
		WebGpuSharedDevicePresenter.InjectedFailure = WebGpuDirectFailurePoint.Wrap;
		var wrapped = _host.DirectSource!.AcquirePaintImage();
		WebGpuSharedDevicePresenter.InjectedFailure = WebGpuDirectFailurePoint.None;
		RenderOne(drawTriangle: false);

		//Assert
		wrapped.Should().BeNull();
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		_host.LastLostReason.Should().Contain("could not be wrapped");
		_host.PixelAt(8, 8).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void a_fallback_holds_until_the_view_is_loaded_again()
	{
		//Arrange
		TestGpu.RequireAdapter();
		WebGpuSharedDevicePresenter.InjectedFailure = WebGpuDirectFailurePoint.Device;
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);
		WebGpuSharedDevicePresenter.InjectedFailure = WebGpuDirectFailurePoint.None;

		//Act: a lost device inside the same attach stays on Readback; a new attach tries the direct path again.
		_engine.Detach();
		_engine.Attach(WebGpuDeviceGateDecision.Proceed, _probe);
		RenderOne(drawTriangle: false);

		//Assert
		_host.Events.First().Should().Be("Path:None->Readback");
		_engine.RenderPath.Should().Be(DirectPath);
	}

	[Fact]
	public void a_head_device_that_is_not_created_yet_is_waited_for()
	{
		//Arrange: a window before its first frame.
		AttachAt(16, 16);
		Head.Available = false;

		//Act
		var whileWaiting = _engine.OpenFrame(wait: true);
		Head.Available = true;
		RenderOne(drawTriangle: false);

		//Assert
		whileWaiting.Should().Be(WebGpuFrameOutcome.NotReady);
		_engine.IsDeviceReady.Should().BeTrue();
		_engine.RenderPath.Should().Be(DirectPath);
	}

	[Fact]
	public void a_head_that_never_gets_a_device_is_given_up_on_for_readback()
	{
		//Arrange
		AttachAt(16, 16);
		Head.Available = false;

		//Act
		var whileWaiting = _engine.OpenFrame(wait: true);
		Thread.Sleep(TimeSpan.FromMilliseconds(WebGpuRenderViewRules.DirectProviderWaitMilliseconds + 100));
		RenderOne(drawTriangle: false);

		//Assert
		whileWaiting.Should().Be(WebGpuFrameOutcome.NotReady);
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
	}

	[Fact]
	public void a_head_device_that_goes_away_means_readback_until_it_is_back()
	{
		//Arrange
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);
		_engine.ClearColor = GfxColors.Red;

		//Act
		Head.Available = false;
		RenderOne(drawTriangle: false);
		var whileGone = (_engine.RenderPath, _host.LastLostReason, Pixel: _host.PixelAt(8, 8));
		Head.Available = true;
		RenderOne(drawTriangle: false);
		using var pixels = Paint(16, 16);

		//Assert
		whileGone.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		whileGone.LastLostReason.Should().Contain(_path);
		whileGone.Pixel.Should().Be(GfxColors.Red);
		_engine.RenderPath.Should().Be(DirectPath);
		pixels.GetPixel(8, 8).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void a_head_that_replaced_its_lost_device_gets_the_view_onto_the_new_one_at_the_next_frame()
	{
		//Arrange
		AttachAt(16, 16);
		RenderOne(drawTriangle: true);
		_host.DirectSource!.AcquirePaintImage().Should().NotBeNull();
		_engine.ClearColor = GfxColors.Red;

		//Act: everything on the old device is gone before the view hears of it.
		Head.ReplaceDevice();
		var betweenFrames = _host.DirectSource!.AcquirePaintImage();
		RenderOne(drawTriangle: true);
		using var pixels = Paint(16, 16);

		//Assert
		betweenFrames.Should().BeNull("the old device's texture cannot be drawn on the new one");
		_engine.RenderPath.Should().Be(DirectPath);
		((IWebGpuDeviceSource)_engine).Device.Should().Be(Head.Device);
		_host.Events.Should().Equal(
			$"Path:None->{_path}", "DeviceReady",
			"DeviceLost:The head has a new GPU device.", "ClearPresented", $"Path:{_path}->None",
			$"Path:None->{_path}", "DeviceReady");
		pixels.GetPixel(1, 1).Should().Be(GfxColors.Red);
		pixels.GetPixel(8, 9).Should().Be(new GfxColor(0, 255, 0));
	}

	[Theory]
	[InlineData(BackendType.Vulkan, WebGpuRenderPath.DirectVulkan)]
	[InlineData(BackendType.Metal, WebGpuRenderPath.DirectMetal)]
	[InlineData(BackendType.D3D12, WebGpuRenderPath.DirectD3D12)]
	public void the_path_is_named_after_the_api_the_heads_device_runs_on(BackendType backend, WebGpuRenderPath expected)
	{
		//Assert
		WebGpuSharedDevicePresenter.PathFor(backend).Should().Be(expected);
	}
}
