using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using CodeBrix.Platform.UI.Graphics.Internal;
using CodeBrix.GraphicsCore.WebGpu.Native;
using SilverAssertions;
using CodeBrix.GraphicsCore.Skia;
using Xunit;
using Wgpu = CodeBrix.GraphicsCore.WebGpu.Native.WebGpu;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>
/// The frame protocol on a real WebGPU device, this machine's software adapter (Readback path): pixels in, pixels out, from the threads the
/// drivers and modules use. Every test skips with the engine's reason where there is no adapter.
/// </summary>
public sealed unsafe class WebGpuRenderEngineGpuTests : IDisposable
{
	private readonly RecordingEngineHost _host = new();
	private readonly WebGpuRenderEngine _engine;
	private TrianglePipeline? _triangle;

	public WebGpuRenderEngineGpuTests()
	{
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
	}

	private void AttachAt(int width, int height)
	{
		_engine.Attach(WebGpuDeviceGateDecision.Proceed, null);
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

	[Fact]
	public void a_frame_cleared_to_the_clear_colour_reads_back_as_that_colour()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(64, 48);
		_engine.ClearColor = new GfxColor(200, 30, 40);

		//Act
		RenderOne(drawTriangle: false);

		//Assert
		_host.PictureSize.Should().Be((64, 48));
		_host.PixelAt(3, 3).Should().Be(new GfxColor(200, 30, 40));
		_host.PixelAt(60, 44).Should().Be(new GfxColor(200, 30, 40));
		_host.Presented.Should().Be(1);
	}

	[Fact]
	public void the_device_comes_with_the_first_frame_after_attach_and_the_path_is_readback()
	{
		//Arrange
		TestGpu.RequireAdapter();
		_engine.Attach(WebGpuDeviceGateDecision.Proceed, null);
		var readyBeforeFrame = _engine.IsDeviceReady;

		//Act
		var unsized = _engine.OpenFrame(wait: true); // creates the device, then finds no size
		_engine.SetPixelSize(16, 16);
		RenderOne(drawTriangle: false);

		//Assert
		readyBeforeFrame.Should().BeFalse();
		unsized.Should().Be(WebGpuFrameOutcome.NotReady);
		_host.Events.Should().Equal("Path:None->Readback", "DeviceReady");
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		_engine.IsDeviceReady.Should().BeTrue();
	}

	[Fact]
	public void the_device_source_and_its_hand_off_name_the_views_own_device()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);
		IWebGpuDeviceSource source = _engine;

		//Assert
		source.Device.IsNull.Should().BeFalse();
		source.Queue.IsNull.Should().BeFalse();
		source.HasUncapturedErrorHandler.Should().BeTrue();
		source.Backend.Should().NotBe(BackendType.Undefined);
		_engine.DeviceHandoff->Device.Should().Be(source.Device);
		_engine.DeviceHandoff->Version.Should().Be(CodebrixDeviceHandoff.CurrentVersion);
		(_engine.DeviceHandoff->Flags & CodebrixDeviceHandoff.FlagUncapturedErrorHandler).Should().NotBe(0u);
	}

	[Fact]
	public void a_triangle_drawn_into_the_frame_reaches_the_picture_over_the_clear_colour()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(80, 80);
		_engine.ClearColor = GfxColors.Black;

		//Act
		RenderOne(drawTriangle: true);

		//Assert
		_host.PixelAt(40, 45).Should().Be(new GfxColor(0, 255, 0));
		_host.PixelAt(2, 2).Should().Be(GfxColors.Black);
	}

	[Fact]
	public void a_transparent_clear_colour_stays_transparent()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(8, 8);
		_engine.ClearColor = GfxColors.Transparent;

		//Act
		RenderOne(drawTriangle: false);

		//Assert
		_host.PixelAt(4, 4)!.Value.Alpha.Should().Be((byte)0);
	}

	[Fact]
	public void the_frame_describes_its_texture_and_counts_and_times_itself()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(40, 30);

		//Act
		RenderOne(drawTriangle: false);
		Thread.Sleep(20);
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
		var frame = _engine.Frame;
		var snapshot = (frame.Width, frame.Height, frame.Format, frame.FrameIndex, frame.IsOpen,
			NullTexture: frame.Texture.IsNull, NullEncoder: frame.Encoder.IsNull, frame.ElapsedSeconds, frame.DeltaSeconds);
		var handoff = frame.GetHandoff();
		var handoffWidth = handoff->Width;
		var handoffEncoder = handoff->CommandEncoder;
		frame.Dispose(); // == EndFrame

		//Assert
		snapshot.Width.Should().Be(40);
		snapshot.Height.Should().Be(30);
		snapshot.Format.Should().Be(TextureFormat.BGRA8Unorm);
		snapshot.FrameIndex.Should().Be(1L);
		snapshot.IsOpen.Should().BeTrue();
		snapshot.NullTexture.Should().BeFalse();
		snapshot.NullEncoder.Should().BeFalse();
		snapshot.DeltaSeconds.Should().BeGreaterThan(0.015);
		snapshot.ElapsedSeconds.Should().BeGreaterThanOrEqualTo(snapshot.DeltaSeconds);
		handoffWidth.Should().Be(40u);
		handoffEncoder.IsNull.Should().BeFalse();
		frame.IsOpen.Should().BeFalse();
		frame.Encoder.IsNull.Should().BeTrue();
	}

	[Fact]
	public void a_new_size_is_a_new_target_at_the_next_frame()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(64, 48);
		RenderOne(drawTriangle: false);

		//Act
		_engine.SetPixelSize(32, 16);
		RenderOne(drawTriangle: false);

		//Assert
		_host.PictureSize.Should().Be((32, 16));
	}

	[Fact]
	public void detach_tears_down_after_device_lost_and_the_next_attach_creates_a_new_device()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderOne(drawTriangle: true);
		var firstDevice = ((IWebGpuDeviceSource)_engine).Device;

		//Act
		_engine.Detach();
		var afterDetach = (_engine.IsDeviceReady, _engine.RenderPath, NullHandoff: _engine.DeviceHandoff->Device.IsNull, _host.Events.ToArray());
		var whileDetached = _engine.OpenFrame(wait: true);
		_engine.Attach(WebGpuDeviceGateDecision.Proceed, null);
		RenderOne(drawTriangle: true);

		//Assert
		afterDetach.IsDeviceReady.Should().BeFalse();
		afterDetach.RenderPath.Should().Be(WebGpuRenderPath.None);
		afterDetach.NullHandoff.Should().BeTrue();
		afterDetach.Item4.Should().Equal("Path:None->Readback", "DeviceReady", "DeviceLost:The view was unloaded.", "ClearPresented", "Path:Readback->None");
		whileDetached.Should().Be(WebGpuFrameOutcome.NotReady);
		_host.Events.Count(e => e == "DeviceReady").Should().Be(2);
		_engine.Frame.FrameIndex.Should().Be(0L);
		((IWebGpuDeviceSource)_engine).Device.IsNull.Should().BeFalse();
		firstDevice.IsNull.Should().BeFalse();
		_host.PixelAt(8, 9).Should().Be(new GfxColor(0, 255, 0));
	}

	[Fact]
	public void the_manual_driver_renders_from_a_worker_thread()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(32, 32);
		var testThread = Environment.CurrentManagedThreadId;
		var workerThread = 0;
		Exception? failure = null;

		//Act
		var worker = new Thread(() =>
		{
			try
			{
				workerThread = Environment.CurrentManagedThreadId;
				for (var i = 0; i < 5; i++)
				{
					RenderOne(drawTriangle: true);
				}
			}
			catch (Exception e)
			{
				failure = e;
			}
		});
		worker.Start();
		worker.Join(TimeSpan.FromSeconds(30)).Should().BeTrue();

		//Assert
		failure.Should().BeNull();
		workerThread.Should().NotBe(testThread);
		_host.Presented.Should().Be(5);
		_host.EventThreads.Should().AllSatisfy(id => id.Should().Be(workerThread)); // DeviceReady came on the worker
		_host.PixelAt(16, 18).Should().Be(new GfxColor(0, 255, 0));
	}

	[Fact]
	public void a_second_thread_waits_for_the_open_frame_and_a_built_in_driver_skips_it()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered); // held by the test thread
		var other = WebGpuFrameOutcome.Unavailable;
		var otherTry = WebGpuFrameOutcome.Unavailable;
		using var started = new ManualResetEventSlim();

		//Act
		var thread = new Thread(() =>
		{
			otherTry = _engine.OpenFrame(wait: false);
			started.Set();
			other = _engine.OpenFrame(wait: true);
			_engine.EndFrame();
		});
		thread.Start();
		started.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).Should().BeTrue();
		var finishedWhileHeld = thread.Join(TimeSpan.FromMilliseconds(200));
		_engine.EndFrame();
		thread.Join(TimeSpan.FromSeconds(10)).Should().BeTrue();

		//Assert
		otherTry.Should().Be(WebGpuFrameOutcome.NotReady);
		finishedWhileHeld.Should().BeFalse();
		other.Should().Be(WebGpuFrameOutcome.Rendered);
		_host.Presented.Should().Be(3);
	}

	[Fact]
	public void opening_a_second_frame_on_the_same_thread_is_refused()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(8, 8);
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);

		//Act
		Action act = () => _engine.OpenFrame(wait: true);

		//Assert
		act.Should().Throw<InvalidOperationException>().WithMessage("*twice*");
		_engine.EndFrame();
	}

	[Fact]
	public void rejected_commands_throw_keep_the_previous_picture_and_leave_the_view_usable()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(32, 32);
		_engine.ClearColor = GfxColors.Blue;
		RenderOne(drawTriangle: false);
		using var wrongFormat = new TrianglePipeline(((IWebGpuDeviceSource)_engine).Device, TextureFormat.RGBA8Unorm);
		_engine.ClearColor = GfxColors.Red;

		//Act
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
		wrongFormat.Draw(_engine.Frame.Encoder, _engine.Frame.TextureView);
		Action end = _engine.EndFrame;

		//Assert
		end.Should().Throw<WebGpuValidationException>();
		_engine.Frame.IsOpen.Should().BeFalse();
		_host.PixelAt(16, 16).Should().Be(GfxColors.Blue);
		RenderOne(drawTriangle: false);
		_host.PixelAt(16, 16).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void an_error_the_device_reports_replaces_the_device()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);
		var first = ((IWebGpuDeviceSource)_engine).Device;

		//Act
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
		var invalid = new BufferDescriptor { Usage = BufferUsage.MapRead | BufferUsage.Storage, Size = 64 };
		var buffer = Wgpu.DeviceCreateBuffer(first, &invalid);
		if (!buffer.IsNull)
		{
			Wgpu.BufferRelease(buffer);
		}

		_engine.EndFrame();
		var afterError = (_engine.IsDeviceReady, _engine.RenderPath, _host.LastLostReason);
		RenderOne(drawTriangle: false);

		//Assert
		afterError.IsDeviceReady.Should().BeFalse();
		afterError.RenderPath.Should().Be(WebGpuRenderPath.None);
		afterError.LastLostReason.Should().StartWith("The WebGPU device reported an error and was replaced:");
		_host.Events.Count(e => e == "DeviceReady").Should().Be(2);
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
	}

	[Fact]
	public void a_library_driving_the_pass_protocol_gets_the_open_frames_encoder()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(8, 8);
		IWebGpuTextureTarget target = _engine;
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);

		var frameEncoder = _engine.Frame.Encoder;

		//Act
		var encoder = target.BeginWebGpuPass();
		var inPass = target.IsInWebGpuPass;
		Action twice = () => target.BeginWebGpuPass();
		var description = (target.Width, target.Height, NullTexture: target.Texture.IsNull, target.Usage);
		twice.Should().Throw<InvalidOperationException>();
		target.EndWebGpuPass();
		Action endAgain = target.EndWebGpuPass;
		endAgain.Should().Throw<InvalidOperationException>();
		_engine.EndFrame();

		//Assert
		encoder.Should().Be(frameEncoder);
		encoder.IsNull.Should().BeFalse();
		inPass.Should().BeTrue();
		description.Width.Should().Be(8);
		description.Height.Should().Be(8);
		description.NullTexture.Should().BeFalse();
		(description.Usage & TextureUsage.RenderAttachment).Should().Be(TextureUsage.RenderAttachment);
		target.IsInWebGpuPass.Should().BeFalse();
	}

	[Fact]
	public void a_native_module_drives_frames_through_the_hand_off_from_its_own_thread()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(48, 48);
		_engine.ClearColor = GfxColors.Black;
		var view = _engine.ViewHandoff;
		var results = new string[3];
		Exception? failure = null;

		//Act
		// The "module": it sees only the C struct - the function pointers, the context, the device hand-off with its
		// function table - and records through that table, never through this process's binding.
		var module = new Thread(() =>
		{
			try
			{
				for (var i = 0; i < 3; i++)
				{
					var frame = view->BeginFrame(view->Context);
					if (frame == null)
					{
						results[i] = "skipped";
						continue;
					}

					// Layered validation: the view's struct first, then the device hand-off it points at.
					var device = view->Device;
					if (view->Size < (uint)sizeof(WebGpuRenderViewHandoff) || view->Version != WebGpuRenderViewHandoff.CurrentVersion
						|| device == null || device->Size < (uint)sizeof(CodebrixDeviceHandoff) || device->Version != CodebrixDeviceHandoff.CurrentVersion)
					{
						results[i] = "refused";
						view->EndFrame(view->Context);
						continue;
					}

					var procs = device->Procs;
					results[i] = $"{frame->Width}x{frame->Height} v{frame->Version} device:{!device->Device.IsNull} procs:{procs->FunctionCount}";
					_triangle!.Draw(frame->CommandEncoder, frame->TextureView, procs);
					view->EndFrame(view->Context);
				}
			}
			catch (Exception e)
			{
				failure = e;
			}
		});
		module.Start();
		module.Join(TimeSpan.FromSeconds(30)).Should().BeTrue();

		//Assert
		failure.Should().BeNull();
		results.Should().AllSatisfy(r => r.Should().StartWith("48x48 v1 device:True procs:"));
		_host.Presented.Should().Be(3);
		_host.PixelAt(24, 26).Should().Be(new GfxColor(0, 255, 0));
		_host.PixelAt(1, 1).Should().Be(GfxColors.Black);
	}

	[Fact]
	public void the_device_info_reports_the_real_adapter_and_the_devices_features_and_limits()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		var before = _engine.DeviceInfo;
		WebGpuDeviceInfo? atReady = null;
		_host.OnReady += () => atReady = _engine.DeviceInfo;

		//Act
		RenderOne(drawTriangle: false);
		var info = _engine.DeviceInfo!;
		IWebGpuDeviceSource source = _engine;
		var backend = source.Backend;
		var (deviceHas, adapterFeatures) = DeviceAndAdapterFeatures(source.Device, source.Adapter);
		_engine.Detach();

		//Assert
		before.Should().BeNull();
		atReady.Should().BeSameAs(info);
		info.AdapterName.Should().NotBeNullOrEmpty();
		info.Backend.Should().Be(backend);
		info.Backend.Should().NotBe(BackendType.Undefined);
		info.AdapterType.Should().NotBe((AdapterType)0);
		// The features are exactly what the device answers to DeviceHasFeature, and a subset of its adapter's
		// (a device has only the features it was created with: the owned route asks for none today).
		info.Features.Select(f => (uint)f).Concat(info.NativeFeatures.Select(f => (uint)f)).Should().BeEquivalentTo(deviceHas);
		info.Features.Select(f => (uint)f).Should().BeSubsetOf(adapterFeatures);
		adapterFeatures.Should().NotBeEmpty();
		// The adapter's offer is reported beside them, so "not enabled" can be told from "not available".
		info.AdapterFeatures.Select(f => (uint)f).Concat(info.AdapterNativeFeatures.Select(f => (uint)f)).Should().BeEquivalentTo(adapterFeatures);
		info.AdapterHasFeature(info.AdapterFeatures[0]).Should().BeTrue();
		info.HasFeature(info.AdapterFeatures[0]).Should().Be(deviceHas.Contains((uint)info.AdapterFeatures[0]));
		info.AdapterLimits.MaxTextureDimension2D.Should().BeGreaterThanOrEqualTo(info.Limits.MaxTextureDimension2D);
		// The limits are the device's real ones: at least WebGPU's guaranteed minimums.
		info.Limits.MaxTextureDimension2D.Should().BeGreaterThanOrEqualTo(8192u);
		info.Limits.MaxBindGroups.Should().BeGreaterThanOrEqualTo(4u);
		info.Limits.MaxBufferSize.Should().BeGreaterThanOrEqualTo(256UL * 1024 * 1024);
		info.ToString().Should().Contain(info.AdapterName);
		_engine.DeviceInfo.Should().BeNull();
	}

	// What the device says it has, feature by feature (every standard value and every adapter-reported one), and what
	// its adapter offers.
	private static (uint[] DeviceHas, uint[] Adapter) DeviceAndAdapterFeatures(Device device, Adapter adapter)
	{
		SupportedFeatures supported = default;
		Wgpu.AdapterGetFeatures(adapter, &supported);
		var adapterFeatures = new uint[(int)supported.FeatureCount];
		for (var i = 0; i < adapterFeatures.Length; i++)
		{
			adapterFeatures[i] = (uint)supported.Features[i];
		}

		Wgpu.SupportedFeaturesFreeMembers(supported);
		var candidates = Enum.GetValues<FeatureName>().Select(f => (uint)f).Concat(adapterFeatures).Distinct();
		var deviceHas = candidates.Where(f => Wgpu.DeviceHasFeature(device, (FeatureName)f) == 1u).ToArray();
		return (deviceHas, adapterFeatures);
	}

	[Fact]
	public void the_device_options_decide_how_the_owned_device_is_created()
	{
		//Arrange
		TestGpu.RequireAdapter();
		_engine.DeviceOptions = TestGpu.AbsentOptions();
		AttachAt(16, 16);

		//Act
		var refused = _engine.OpenFrame(wait: true);
		var lostWithOptions = _host.LastLostReason;
		var latched = _engine.OpenFrame(wait: true);
		_engine.DeviceOptions = null; // a working choice: tried again at the next frame
		RenderOne(drawTriangle: false);

		//Assert
		refused.Should().Be(WebGpuFrameOutcome.Unavailable);
		latched.Should().Be(WebGpuFrameOutcome.Unavailable);
		lostWithOptions.Should().NotBeNullOrEmpty();
		_host.Events.Count(e => e.StartsWith("DeviceLost:")).Should().Be(1);
		_engine.IsDeviceReady.Should().BeTrue();
		_engine.RenderPath.Should().Be(WebGpuRenderPath.Readback);
		_host.Events.Last().Should().Be("DeviceReady");
	}

	[Fact]
	public void changing_the_device_options_replaces_the_device_at_the_next_frame()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(32, 32);
		_engine.ClearColor = GfxColors.Black;
		RenderOne(drawTriangle: false);
		var firstDevice = ((IWebGpuDeviceSource)_engine).Device;
		var view = _engine.ViewHandoff;
		var deviceHandoff = view->Device;

		//Act
		_engine.DeviceOptions = TestGpu.Options();
		var stillOld = ((IWebGpuDeviceSource)_engine).Device;
		RenderOne(drawTriangle: true);

		//Assert
		stillOld.Should().Be(firstDevice);
		_host.Events.Should().Equal(
			"Path:None->Readback", "DeviceReady",
			"DeviceLost:Device options changed.", "ClearPresented", "Path:Readback->None",
			"Path:None->Readback", "DeviceReady");
		((IWebGpuDeviceSource)_engine).Device.IsNull.Should().BeFalse();
		_engine.DeviceInfo.Should().NotBeNull();
		(view->Device == deviceHandoff).Should().BeTrue();          // the hand-off never moves...
		deviceHandoff->Device.Should().Be(((IWebGpuDeviceSource)_engine).Device); // ...and names the new device
		_host.PixelAt(16, 18).Should().Be(new GfxColor(0, 255, 0));
	}

	[Fact]
	public void setting_require_owned_device_without_the_latch_keeps_the_device()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderOne(drawTriangle: false);

		//Act
		_engine.RequireOwnedDevice = true;
		RenderOne(drawTriangle: false);

		//Assert
		_host.Events.Should().Equal("Path:None->Readback", "DeviceReady");
		_engine.ViewDevice!.IsOwned.Should().BeTrue();
	}

	[Fact]
	public void on_demand_renders_exactly_once_per_invalidate()
	{
		//Arrange
		TestGpu.RequireAdapter();
		using var owner = new ThreadFrameTimer();
		var frames = 0;
		WebGpuFrameScheduler? scheduler = null;
		owner.Invoke(() =>
		{
			scheduler = new WebGpuFrameScheduler(owner, () => RunBuiltIn(ref frames, scheduler)) { Driver = WebGpuFrameDriver.OnDemand };
			AttachAt(16, 16);
			scheduler.Attach();
		});
		WaitFor(() => Volatile.Read(ref frames) == 1);

		//Act
		owner.Invoke(() =>
		{
			scheduler!.Invalidate();
			scheduler.Invalidate();
			scheduler.Invalidate();
		});
		WaitFor(() => Volatile.Read(ref frames) == 2);
		Thread.Sleep(150);
		var afterCoalesced = Volatile.Read(ref frames);
		scheduler!.Invalidate(); // from this (non-owner) thread
		WaitFor(() => Volatile.Read(ref frames) == 3);
		Thread.Sleep(150);
		owner.Invoke(scheduler.Detach);

		//Assert: OnDemand frames are presented inside their own EndFrame - one picture per frame, none left pending.
		afterCoalesced.Should().Be(2);
		Volatile.Read(ref frames).Should().Be(3);
		_host.Presented.Should().Be(3);
		((WebGpuReadbackPresenter)_engine.Presenter!).HasPendingFrame.Should().BeFalse();
	}

	[Fact]
	public void continuous_reaches_its_target_rate_without_a_backlog()
	{
		// Deterministic: REAL frames on the real device, scheduled by the real scheduler, but on a virtual clock (1 tick
		// = 1 microsecond) and a hand-run timer, so the machine's load cannot change the outcome. Every timed tick the
		// scheduler asks for lands exactly when it asked; the clock advances only by what the scheduler requested (or by
		// a frame's simulated cost). The wall-clock twin below adds a live, load-proof bound.
		//Arrange
		TestGpu.RequireAdapter();
		var timer = new FakeFrameTimer();
		long now = 1_000_000;
		var frames = 0;
		var frameCost = 0L;
		WebGpuFrameScheduler? scheduler = null;
		scheduler = new WebGpuFrameScheduler(timer, () =>
		{
			var outcome = RunBuiltIn(ref frames, scheduler);
			now += frameCost;
			return outcome;
		}, () => now, 1_000_000) { TargetFrameRate = 60 };
		AttachAt(128, 128);
		scheduler.Attach();
		timer.RunPosted().Should().Be(1); // the first frame: the device is created and its read-back begun
		frames.Should().Be(1);
		_host.Presented.Should().Be(0); // Continuous on Readback runs one frame behind

		//Act 1: two virtual seconds at 60 frames a second, every frame taking a quarter of a period.
		frameCost = 4_000;
		var deadlines = 0;
		while (now < 3_000_000)
		{
			timer.PendingDelay.Should().NotBeNull("Continuous always has exactly one timed tick waiting");
			timer.PostedCount.Should().Be(0, "an on-time frame never queues an extra tick");
			now += (long)(timer.PendingDelay!.Value.Ticks / 10); // the timer runs its callback exactly when asked
			timer.RunTimed().Should().BeTrue();
			deadlines++;
		}

		//Assert 1: one real frame per period - 120 periods in two seconds - and never more; every frame but the newest
		// presented (one frame behind).
		deadlines.Should().Be(120);
		frames.Should().Be(121);
		_host.Presented.Should().Be(120);

		//Act 2: one frame takes three and a half periods (a stall); then frames are cheap again.
		frameCost = 58_000;
		now += (long)(timer.PendingDelay!.Value.Ticks / 10);
		timer.RunTimed().Should().BeTrue();
		frameCost = 1_000;

		//Assert 2: the late frame queues ONE tick to run at once (latest wins: the missed frames are dropped, not
		// replayed), and the rate then resumes from the new deadline with one timed tick at a time.
		frames.Should().Be(122);
		timer.PostedCount.Should().Be(1);
		timer.PendingDelay.Should().BeNull();
		timer.RunPosted().Should().Be(1);
		frames.Should().Be(123);
		timer.PostedCount.Should().Be(0);
		timer.PendingDelay.Should().Be(TimeSpan.FromTicks((16_667 - 1_000) * 10));

		// As the view does when ticking stops: the frame in flight is presented, then the driver detaches.
		_engine.FlushPendingFrame().Should().BeTrue();
		scheduler.Detach();
		scheduler.IsTickPending.Should().BeFalse();
		_host.Presented.Should().Be(123);
	}

	[Fact]
	public void continuous_on_a_real_timer_never_runs_above_its_target_rate()
	{
		// The live twin of the test above, on a real thread and a real timer against the wall clock. Load can only
		// SLOW a frame loop, so the one bound a busy machine cannot break is the upper one: never above the target
		// (a catch-up policy would burst past it). The measured rate is written to the output for the record.
		//Arrange
		TestGpu.RequireAdapter();
		using var owner = new ThreadFrameTimer();
		var frames = 0;
		WebGpuFrameScheduler? scheduler = null;
		owner.Invoke(() =>
		{
			scheduler = new WebGpuFrameScheduler(owner, () => RunBuiltIn(ref frames, scheduler)) { TargetFrameRate = 60 };
			AttachAt(128, 128);
		});
		owner.Invoke(scheduler!.Attach);
		WaitFor(() => Volatile.Read(ref frames) >= 3); // the device exists and frames flow

		//Act
		var start = Volatile.Read(ref frames);
		var clock = Stopwatch.StartNew();
		Thread.Sleep(2000);
		var counted = Volatile.Read(ref frames) - start;
		var seconds = clock.Elapsed.TotalSeconds;
		owner.Invoke(() =>
		{
			// The view's order when ticking stops: present the frame in flight, then detach the driver.
			_engine.FlushPendingFrame();
			scheduler.Detach();
		});
		var rate = counted / seconds;
		TestContext.Current.TestOutputHelper?.WriteLine($"Continuous at TargetFrameRate 60: {counted} frames in {seconds:F2} s = {rate:F1} fps (128x128 Readback).");

		//Assert
		counted.Should().BeGreaterThan(0);
		rate.Should().BeLessThanOrEqualTo(61.5);
		scheduler.IsTickPending.Should().BeFalse();
		_host.Presented.Should().Be(Volatile.Read(ref frames));
	}

	[Fact]
	public void a_recorded_picture_keeps_its_pixels_while_later_frames_render()
	{
		// The desktop heads record the window frame (with the view's picture in it) on the user-interface thread and
		// replay the recording later on the render thread. Later frames must not read back into the pixels that
		// recording still draws (they used to: two alternating bitmaps, so the third frame rewrote the first's).
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		_engine.ClearColor = GfxColors.Red;
		RenderOne(drawTriangle: false);
		using var recording = _host.RecordLatestPicture()!;

		//Act
		foreach (var colour in new[] { GfxColors.Lime, GfxColors.Blue, GfxColors.Yellow, GfxColors.Blue })
		{
			_engine.ClearColor = colour;
			RenderOne(drawTriangle: false);
		}

		//Assert
		Replay(recording, 16, 16).GetPixel(8, 8).Should().Be(GfxColors.Red);
		_host.PixelAt(8, 8).Should().Be(GfxColors.Blue);
	}

	[Fact]
	public void a_picture_recorded_before_a_resize_and_a_teardown_still_plays_after_them()
	{
		// A recording can outlive a resize (a new pixel size: the old buffers are let go) and the view leaving the tree
		// (the presenter is disposed). Its pixels must stay alive until the recording is gone - they used to be freed
		// underneath it, which crashed the render thread's replay (a use-after-free).
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		_engine.ClearColor = GfxColors.Red;
		RenderOne(drawTriangle: false);
		using var recording = _host.RecordLatestPicture()!;

		//Act
		_engine.SetPixelSize(40, 30);
		_engine.ClearColor = GfxColors.Blue;
		RenderOne(drawTriangle: false);
		RenderOne(drawTriangle: false);
		_engine.Detach();
		GC.Collect();
		GC.WaitForPendingFinalizers();

		//Assert
		Replay(recording, 16, 16).GetPixel(8, 8).Should().Be(GfxColors.Red);
	}

	[Fact]
	public void steady_state_reads_back_into_two_buffers_and_allocates_no_more()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(32, 32);

		//Act: the host holds only the newest picture, as the surface does when nothing recorded the older ones.
		for (var i = 0; i < 30; i++)
		{
			RenderOne(drawTriangle: false);
		}

		//Assert
		((WebGpuReadbackPresenter)_engine.Presenter!).BufferCount.Should().Be(2);
	}

	// ------------------------------------------------------------------ the Continuous driver's deferred read-back

	private static readonly GfxColor[] FrameColours =
	{
		new(200, 0, 0), new(0, 200, 0), new(0, 0, 200), new(200, 200, 0), new(0, 200, 200), new(200, 0, 200),
	};

	// One frame cleared to its own colour, ended as the Continuous driver ends it (deferred) or as every other one does.
	private void RenderColour(GfxColor colour, bool deferred)
	{
		_engine.ClearColor = colour;
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
		_engine.EndFrame(deferred);
	}

	private WebGpuReadbackPresenter Readback => (WebGpuReadbackPresenter)_engine.Presenter!;

	[Fact]
	public void deferred_frames_present_one_frame_behind_and_the_flush_presents_the_last_one()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);

		//Act
		for (var i = 0; i < 5; i++)
		{
			RenderColour(FrameColours[i], deferred: true);
		}

		var beforeFlush = (_host.Presented, Pixel: _host.PixelAt(8, 8), Readback.HasPendingFrame, Readback.Target!.PendingReadbackCount);
		var flushed = _engine.FlushPendingFrame();

		//Assert: after N deferred frames N-1 pictures, the newest being frame N-1's; the flush shows frame N.
		beforeFlush.Presented.Should().Be(4);
		beforeFlush.Pixel.Should().Be(FrameColours[3]);
		beforeFlush.HasPendingFrame.Should().BeTrue();
		beforeFlush.PendingReadbackCount.Should().Be(1);
		flushed.Should().BeTrue();
		_host.Presented.Should().Be(5);
		_host.PixelAt(8, 8).Should().Be(FrameColours[4]);
		Readback.HasPendingFrame.Should().BeFalse();
		Readback.Target!.PendingReadbackCount.Should().Be(0);
	}

	[Fact]
	public void a_flush_with_nothing_pending_presents_nothing()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderColour(FrameColours[0], deferred: false);

		//Act
		var flushed = _engine.FlushPendingFrame();
		var withoutDevice = new WebGpuRenderEngine(new RecordingEngineHost()).FlushPendingFrame();

		//Assert
		flushed.Should().BeTrue();
		withoutDevice.Should().BeTrue();
		_host.Presented.Should().Be(1);
	}

	[Fact]
	public void a_synchronous_frame_after_deferred_ones_drops_the_older_pending_frame_and_presents_itself()
	{
		// A Manual frame or a native module's frame while the Continuous driver runs: the newer picture wins, the
		// pending one is never shown after it.
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderColour(FrameColours[0], deferred: true);
		RenderColour(FrameColours[1], deferred: true);

		//Act
		RenderColour(FrameColours[2], deferred: false);
		var flushed = _engine.FlushPendingFrame();

		//Assert
		flushed.Should().BeTrue();
		_host.Presented.Should().Be(2);
		_host.PixelAt(8, 8).Should().Be(FrameColours[2]);
		Readback.HasPendingFrame.Should().BeFalse();
		Readback.Target!.PendingReadbackCount.Should().Be(0);
	}

	[Fact]
	public void a_resize_with_a_pending_frame_cancels_it_and_nothing_stale_is_presented()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderColour(FrameColours[0], deferred: true);
		RenderColour(FrameColours[1], deferred: true); // presents frame 0; frame 1 pending on the 16x16 target
		var oldTarget = Readback.Target!;

		//Act: the next frame is at a new size - a new target; the pending frame on the old one is dropped.
		_engine.SetPixelSize(32, 16);
		_engine.ClearColor = FrameColours[2];
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
		var whileOpen = (Readback.HasPendingFrame, NewTarget: !ReferenceEquals(Readback.Target, oldTarget), Readback.Target!.PendingReadbackCount, _host.Presented);
		_engine.EndFrame(allowDeferredPresent: true);
		var afterEnd = (_host.Presented, _host.PictureSize, Pixel: _host.PixelAt(8, 8));
		_engine.FlushPendingFrame();

		//Assert
		whileOpen.HasPendingFrame.Should().BeFalse();
		whileOpen.NewTarget.Should().BeTrue();
		whileOpen.PendingReadbackCount.Should().Be(0);
		whileOpen.Presented.Should().Be(1);
		afterEnd.Presented.Should().Be(1);          // frame 1 never shown; frame 2 pending
		afterEnd.PictureSize.Should().Be((16, 16));
		afterEnd.Pixel.Should().Be(FrameColours[0]);
		_host.Presented.Should().Be(2);
		_host.PictureSize.Should().Be((32, 16));
		_host.PixelAt(20, 8).Should().Be(FrameColours[2]);
	}

	[Fact]
	public void flushing_before_detach_presents_the_pending_frame_before_the_teardown()
	{
		// The view's Unloaded order: FlushPendingFrame, then the scheduler and the engine detach.
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderColour(FrameColours[0], deferred: true);
		_host.RecordPresents = true;

		//Act
		_engine.FlushPendingFrame();
		_engine.Detach();

		//Assert
		_host.Events.Should().EndWith(new[] { "Present", "DeviceLost:The view was unloaded.", "ClearPresented", "Path:Readback->None" });
	}

	[Fact]
	public void a_detach_without_a_flush_cancels_the_pending_frame_and_presents_nothing()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderColour(FrameColours[0], deferred: true);
		RenderColour(FrameColours[1], deferred: true);
		_host.RecordPresents = true;

		//Act
		_engine.Detach();

		//Assert
		_host.Presented.Should().Be(1);
		_host.Events.Should().NotContain("Present");
		_host.Events.Should().EndWith(new[] { "DeviceLost:The view was unloaded.", "ClearPresented", "Path:Readback->None" });
	}

	[Fact]
	public void a_rejected_frame_begins_no_read_back_and_the_pending_one_still_completes()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(16, 16);
		RenderColour(FrameColours[0], deferred: true);

		//Act: a frame whose commands fail validation (a pipeline of another format drawn into the frame).
		using var wrongFormat = new TrianglePipeline(((IWebGpuDeviceSource)_engine).Device, TextureFormat.RGBA8Unorm);
		_engine.ClearColor = FrameColours[1];
		_engine.OpenFrame(wait: true).Should().Be(WebGpuFrameOutcome.Rendered);
		wrongFormat.Draw(_engine.Frame.Encoder, _engine.Frame.TextureView);
		Action act = () => _engine.EndFrame(allowDeferredPresent: true);
		act.Should().Throw<WebGpuValidationException>();
		var afterRejected = (_host.Presented, Readback.Target!.PendingReadbackCount);
		_engine.FlushPendingFrame();

		//Assert: nothing begun for the rejected frame; the earlier pending frame is still shown by the flush.
		afterRejected.Presented.Should().Be(0);
		afterRejected.PendingReadbackCount.Should().Be(1);
		_host.Presented.Should().Be(1);
		_host.PixelAt(8, 8).Should().Be(FrameColours[0]);
	}

	[Fact]
	public void steady_state_of_the_deferred_path_reads_back_into_two_buffers_over_200_frames()
	{
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(32, 32);
		for (var i = 0; i < 10; i++)
		{
			RenderColour(FrameColours[i % FrameColours.Length], deferred: true);
		}

		var early = Readback.BufferCount;

		//Act
		for (var i = 0; i < 200; i++)
		{
			RenderColour(FrameColours[i % FrameColours.Length], deferred: true);
		}

		//Assert: the host holds the newest picture while the next completes into the other buffer - two, no growth.
		early.Should().Be(2);
		Readback.BufferCount.Should().Be(2);
		_host.Presented.Should().Be(209);
		Readback.Target!.PendingReadbackCount.Should().Be(1);
	}

	[Fact]
	public void the_deferral_rule_allows_only_the_unpaused_continuous_and_page_paced_drivers()
	{
		//Arrange
		var scheduler = new WebGpuFrameScheduler(new FakeFrameTimer(), () => WebGpuFrameOutcome.NotReady);

		//Act
		var continuous = scheduler.MayDeferPresent;
		scheduler.IsPaused = true;
		var paused = scheduler.MayDeferPresent;
		scheduler.IsPaused = false;
		scheduler.Driver = WebGpuFrameDriver.OnDemand;
		var onDemand = scheduler.MayDeferPresent;
		scheduler.Driver = WebGpuFrameDriver.Manual;
		var manual = scheduler.MayDeferPresent;
		scheduler.Driver = WebGpuFrameDriver.PagePaced;
		var pagePaced = scheduler.MayDeferPresent;
		scheduler.IsPaused = true;
		var pagePacedPaused = scheduler.MayDeferPresent;

		//Assert
		continuous.Should().BeTrue();
		paused.Should().BeFalse();
		onDemand.Should().BeFalse();
		manual.Should().BeFalse();
		pagePaced.Should().BeTrue();
		pagePacedPaused.Should().BeFalse();
	}

	[Fact]
	public void readback_timing_at_1080p_synchronous_versus_deferred()
	{
		// A record for the report, not a claim: the time per frame of the two Readback presentations at 1920x1080.
		//Arrange
		TestGpu.RequireAdapter();
		AttachAt(1920, 1080);
		RenderColour(FrameColours[0], deferred: false); // device, target, buffers and pipelines exist before timing

		//Act
		var synchronous = TimeFrames(deferred: false);
		var deferred = TimeFrames(deferred: true);
		_engine.FlushPendingFrame();

		//Assert
		TestContext.Current.TestOutputHelper?.WriteLine(
			$"Readback 1920x1080, 120 frames: synchronous {synchronous:F2} ms/frame, deferred (Continuous) {deferred:F2} ms/frame.");
		_host.Presented.Should().Be(1 + 120 + 120);
		_host.PixelAt(960, 540).Should().Be(FrameColours[119 % FrameColours.Length]);
	}

	private double TimeFrames(bool deferred)
	{
		var clock = Stopwatch.StartNew();
		for (var i = 0; i < 120; i++)
		{
			RenderColour(FrameColours[i % FrameColours.Length], deferred);
		}

		return clock.Elapsed.TotalMilliseconds / 120;
	}

	private static GfxBitmap Replay(GfxPicture recording, int width, int height)
	{
		var bitmap = new GfxBitmap(new GfxImageInfo(width, height, GfxColorType.Bgra8888, GfxAlphaType.Premul));
		using var canvas = new GfxCanvas(bitmap);
		canvas.Clear(GfxColors.Transparent);
		canvas.DrawPicture(recording);
		return bitmap;
	}

	// The built-in drivers' frame, as the view runs it (minus the events): the presentation may be deferred exactly when
	// the view would defer it (Continuous, not paused).
	private WebGpuFrameOutcome RunBuiltIn(ref int frames, WebGpuFrameScheduler? scheduler)
	{
		var outcome = _engine.OpenFrame(wait: false);
		if (outcome != WebGpuFrameOutcome.Rendered)
		{
			return outcome;
		}

		_engine.EndFrame(scheduler is not null && scheduler.MayDeferPresent);
		Interlocked.Increment(ref frames);
		return outcome;
	}

	private static void WaitFor(Func<bool> condition)
	{
		var clock = Stopwatch.StartNew();
		while (!condition())
		{
			if (clock.Elapsed > TimeSpan.FromSeconds(15))
			{
				throw new TimeoutException("The condition was not met within 15 s.");
			}

			Thread.Sleep(5);
		}
	}
}
