using System;
using System.Linq;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.UI.Graphics.Internal;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>
/// The engine's lifetime rules that hold with or without a GPU: nothing before attach, the head's gate, a machine
/// without an adapter, and protocol misuse.
/// </summary>
public class WebGpuRenderEngineTests
{
	private readonly RecordingEngineHost _host = new();
	private int _devicesCreated;

	private WebGpuRenderEngine Create(WebGpuRenderEngine.CreateDeviceFunc factory) => new(_host, (WebGpuDeviceOptions? options, out string? reason) =>
	{
		_devicesCreated++;
		return factory(options, out reason);
	});

	[Fact]
	public void no_frame_and_no_device_before_attach()
	{
		//Arrange
		var engine = Create(TestGpu.CreateAbsentDevice);
		engine.SetPixelSize(64, 64);

		//Act
		var outcome = engine.OpenFrame(wait: true);

		//Assert
		outcome.Should().Be(WebGpuFrameOutcome.NotReady);
		_devicesCreated.Should().Be(0);
		engine.RenderPath.Should().Be(WebGpuRenderPath.None);
		engine.Frame.IsOpen.Should().BeFalse();
	}

	[Fact]
	public void a_gate_that_says_no_device_reports_its_reason_once_and_creates_nothing()
	{
		//Arrange
		var engine = Create(TestGpu.CreateAbsentDevice);
		engine.Attach(new WebGpuDeviceGateDecision(false, "PlayTestOptions.WebGpu is Unavailable for this launch.", null, false), null);
		engine.SetPixelSize(64, 64);

		//Act
		var first = engine.OpenFrame(wait: true);
		var second = engine.OpenFrame(wait: true);

		//Assert
		first.Should().Be(WebGpuFrameOutcome.Unavailable);
		second.Should().Be(WebGpuFrameOutcome.Unavailable);
		_devicesCreated.Should().Be(0);
		_host.Events.Should().Equal("DeviceLost:PlayTestOptions.WebGpu is Unavailable for this launch.");
		engine.RenderPath.Should().Be(WebGpuRenderPath.None);
		engine.IsDeviceReady.Should().BeFalse();
	}

	[Fact]
	public void a_failed_gate_is_swallowed_into_no_device()
	{
		//Arrange
		var engine = Create(TestGpu.CreateAbsentDevice);
		engine.Attach(new WebGpuDeviceGateDecision(false, "No WebGPU provider is registered.", null, true), null);
		engine.SetPixelSize(8, 8);

		//Act
		var outcome = engine.OpenFrame(wait: true);

		//Assert
		outcome.Should().Be(WebGpuFrameOutcome.Unavailable);
		_host.LastLostReason.Should().Be("No WebGPU provider is registered.");
	}

	[Fact]
	public void no_adapter_reports_the_engines_reason_once_until_the_next_attach()
	{
		//Arrange
		var engine = Create(TestGpu.CreateAbsentDevice);
		engine.Attach(WebGpuDeviceGateDecision.Proceed, null);
		engine.SetPixelSize(64, 64);

		//Act
		var first = engine.OpenFrame(wait: true);
		var second = engine.OpenFrame(wait: true);
		var lostAfterTwoFrames = _host.Events.Count(e => e.StartsWith("DeviceLost:", StringComparison.Ordinal));
		engine.Attach(WebGpuDeviceGateDecision.Proceed, null);
		var third = engine.OpenFrame(wait: true);

		//Assert
		first.Should().Be(WebGpuFrameOutcome.Unavailable);
		second.Should().Be(WebGpuFrameOutcome.Unavailable);
		third.Should().Be(WebGpuFrameOutcome.Unavailable);
		lostAfterTwoFrames.Should().Be(1);
		_devicesCreated.Should().Be(2);
		_host.LastLostReason.Should().NotBeNullOrEmpty();
		engine.RenderPath.Should().Be(WebGpuRenderPath.None);
	}

	[Fact]
	public void a_device_factory_that_throws_is_reported_as_no_device()
	{
		//Arrange
		var engine = Create((WebGpuDeviceOptions? _, out string? _) => throw new InvalidOperationException("boom"));
		engine.Attach(WebGpuDeviceGateDecision.Proceed, null);

		//Act
		var outcome = engine.OpenFrame(wait: true);

		//Assert
		outcome.Should().Be(WebGpuFrameOutcome.Unavailable);
		_host.LastLostReason.Should().Contain("boom");
	}

	[Fact]
	public void ending_a_frame_that_was_never_opened_is_refused()
	{
		//Arrange
		var engine = Create(TestGpu.CreateAbsentDevice);

		//Act
		Action act = engine.EndFrame;

		//Assert
		act.Should().Throw<InvalidOperationException>().WithMessage("*without BeginFrame*");
	}

	[Fact]
	public void detach_without_a_device_only_settles_the_path()
	{
		//Arrange
		var engine = Create(TestGpu.CreateAbsentDevice);
		engine.Attach(WebGpuDeviceGateDecision.Proceed, null);

		//Act
		engine.Detach();

		//Assert
		engine.IsLive.Should().BeFalse();
		_host.Events.Should().BeEmpty();
	}

	[Fact]
	public void the_texture_target_is_empty_outside_a_frame()
	{
		//Arrange
		var engine = Create(TestGpu.CreateAbsentDevice);
		IWebGpuTextureTarget target = engine;

		//Act
		var encoder = target.BeginWebGpuPass();

		//Assert
		encoder.IsNull.Should().BeTrue();
		target.Texture.IsNull.Should().BeTrue();
		target.Width.Should().Be(0);
		target.SampleCount.Should().Be(1);
		target.Format.Should().Be(TextureFormat.BGRA8Unorm);
		target.IsInWebGpuPass.Should().BeFalse();
	}

	[Fact]
	public unsafe void the_view_hand_off_is_filled_once_with_the_thunks_and_a_context()
	{
		//Arrange
		var engine = Create(TestGpu.CreateAbsentDevice);

		//Act
		var handoff = engine.ViewHandoff;

		//Assert
		handoff->Size.Should().Be(40u);
		handoff->Version.Should().Be(WebGpuRenderViewHandoff.CurrentVersion);
		((nint)handoff->Context).Should().NotBe(0);
		((nint)handoff->BeginFrame).Should().NotBe(0);
		((nint)handoff->EndFrame).Should().NotBe(0);
		(engine.DeviceHandoff == handoff->Device).Should().BeTrue();
		(handoff->Device != null).Should().BeTrue();
		((nint)handoff->Device % 8).Should().Be(0);
		handoff->Device->Device.IsNull.Should().BeTrue();
		((byte*)handoff->Device >= (byte*)handoff + sizeof(WebGpuRenderViewHandoff)).Should().BeTrue();
	}

	[Fact]
	public unsafe void begin_frame_through_the_hand_off_returns_null_when_the_view_cannot_render()
	{
		//Arrange
		var engine = Create(TestGpu.CreateAbsentDevice);
		var handoff = engine.ViewHandoff;

		//Act
		var frame = handoff->BeginFrame(handoff->Context);

		//Assert
		(frame == null).Should().BeTrue();
	}
}
