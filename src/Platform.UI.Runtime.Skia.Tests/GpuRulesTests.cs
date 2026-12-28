using System.Collections.Generic;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the GPU renderer's pure rules: how a window's surface is configured, what follows a lost device, when memory is
/// tidied up, and how much the uploaded images may take.
/// </summary>
public class GpuRulesTests
{
	private const ulong Second = 1_000_000_000;
	private const ulong Start = 100 * Second;

	private static readonly CompositeAlphaMode[] _opaque = [CompositeAlphaMode.Opaque, CompositeAlphaMode.Inherit];
	private static readonly PresentMode[] _allPresentModes = [PresentMode.Immediate, PresentMode.Mailbox, PresentMode.Fifo];

	[Fact]
	public void a_window_never_gets_an_srgb_format()
	{
		//Act
		var choice = SdlSurfaceChoice.Choose([TextureFormat.BGRA8UnormSrgb, TextureFormat.RGBA8Unorm, TextureFormat.BGRA8Unorm], _opaque, _allPresentModes, TextureUsage.RenderAttachment, isWayland: false);

		//Assert
		choice!.Value.Format.Should().Be(TextureFormat.BGRA8Unorm);
		choice.Value.ColorType.Should().Be(GfxColorType.Bgra8888);
	}

	[Fact]
	public void the_other_byte_order_is_used_where_it_is_the_only_one()
	{
		//Act
		var choice = SdlSurfaceChoice.Choose([TextureFormat.RGBA8UnormSrgb, TextureFormat.RGBA8Unorm], _opaque, _allPresentModes, TextureUsage.RenderAttachment, isWayland: false);

		//Assert
		choice!.Value.Format.Should().Be(TextureFormat.RGBA8Unorm);
		choice.Value.ColorType.Should().Be(GfxColorType.Rgba8888);
	}

	[Fact]
	public void a_window_without_a_usable_format_gets_no_gpu_surface()
	{
		//Act
		var none = SdlSurfaceChoice.Choose([], [], [], TextureUsage.None, isWayland: false);
		var srgbOnly = SdlSurfaceChoice.Choose([TextureFormat.BGRA8UnormSrgb], _opaque, _allPresentModes, TextureUsage.RenderAttachment, isWayland: false);

		//Assert
		none.Should().BeNull();
		srgbOnly.Should().BeNull();
	}

	[Fact]
	public void frames_wait_for_the_screen_except_on_wayland()
	{
		//Act
		var x11 = SdlSurfaceChoice.Choose([TextureFormat.BGRA8Unorm], _opaque, _allPresentModes, TextureUsage.RenderAttachment, isWayland: false);
		var wayland = SdlSurfaceChoice.Choose([TextureFormat.BGRA8Unorm], _opaque, _allPresentModes, TextureUsage.RenderAttachment, isWayland: true);
		var oldWayland = SdlSurfaceChoice.Choose([TextureFormat.BGRA8Unorm], _opaque, [PresentMode.Fifo], TextureUsage.RenderAttachment, isWayland: true);

		//Assert
		x11!.Value.PresentMode.Should().Be(PresentMode.Fifo);
		wayland!.Value.PresentMode.Should().Be(PresentMode.Mailbox);
		oldWayland!.Value.PresentMode.Should().Be(PresentMode.Fifo);
	}

	[Fact]
	public void the_window_can_be_read_where_the_surface_allows_it()
	{
		//Act
		var readable = SdlSurfaceChoice.Choose([TextureFormat.BGRA8Unorm], _opaque, _allPresentModes, TextureUsage.RenderAttachment | TextureUsage.CopySrc | TextureUsage.TextureBinding | TextureUsage.StorageBinding, isWayland: false);
		var writeOnly = SdlSurfaceChoice.Choose([TextureFormat.BGRA8Unorm], [CompositeAlphaMode.Inherit], _allPresentModes, TextureUsage.RenderAttachment, isWayland: false);

		//Assert
		readable!.Value.Usage.Should().Be(TextureUsage.RenderAttachment | TextureUsage.CopySrc | TextureUsage.TextureBinding);
		readable.Value.CanBeRead.Should().BeTrue();
		readable.Value.AlphaMode.Should().Be(CompositeAlphaMode.Opaque);
		writeOnly!.Value.Usage.Should().Be(TextureUsage.RenderAttachment);
		writeOnly.Value.CanBeRead.Should().BeFalse();
		writeOnly.Value.AlphaMode.Should().Be(CompositeAlphaMode.Auto);
	}

	[Fact]
	public void a_lost_device_is_replaced_once_and_again_only_after_a_while()
	{
		//Arrange
		var policy = new GpuLossPolicy();

		//Act
		var first = policy.OnLost(Start, wasDestroyed: false);
		var muchLater = policy.OnLost(Start + GpuLossPolicy.RecoveryNs, wasDestroyed: false);
		var soonAfter = policy.OnLost(Start + GpuLossPolicy.RecoveryNs + Second, wasDestroyed: false);

		//Assert
		first.Should().Be(GpuLossDecision.NewDevice);
		muchLater.Should().Be(GpuLossDecision.NewDevice);
		soonAfter.Should().Be(GpuLossDecision.Software);
	}

	[Fact]
	public void a_device_the_application_destroyed_is_not_replaced()
	{
		//Act
		var decision = new GpuLossPolicy().OnLost(Start, wasDestroyed: true);

		//Assert
		decision.Should().Be(GpuLossDecision.Software);
	}

	[Fact]
	public void only_failures_in_a_row_count_as_a_loss()
	{
		//Arrange
		var policy = new GpuLossPolicy();
		policy.OnFrameFailed();
		policy.OnFrameFailed();
		policy.OnFrameDrawn();

		//Act
		var results = new[] { policy.OnFrameFailed(), policy.OnFrameFailed(), policy.OnFrameFailed() };

		//Assert
		results.Should().Equal(false, false, true);
	}

	[Fact]
	public void an_idle_application_is_not_woken_for_ever()
	{
		//Arrange
		var upkeep = new GpuUpkeep();
		var untouched = upkeep.NextDueNs;
		upkeep.OnFrame(Start);
		var cleanups = new List<ulong>();

		//Act
		while (upkeep.NextDueNs is { } due && cleanups.Count < 100)
		{
			upkeep.TakeDue(due).CleanUp.Should().BeTrue();
			cleanups.Add(due - Start);
		}

		//Assert
		untouched.Should().BeNull();
		cleanups[0].Should().Be(GpuUpkeep.PeriodNs);
		cleanups[^1].Should().Be(GpuUpkeep.UnusedNs + GpuUpkeep.PeriodNs, "the last one must find the last frame's memory unused");
		cleanups.Should().HaveCount(6);
	}

	[Fact]
	public void frames_do_not_postpone_the_cleaning_up()
	{
		//Arrange
		var upkeep = new GpuUpkeep();
		upkeep.OnFrame(Start);
		upkeep.OnFrame(Start + (Second / 2));

		//Act
		var early = upkeep.TakeDue(Start + (Second / 2));
		var onTime = upkeep.TakeDue(Start + Second);

		//Assert
		early.CleanUp.Should().BeFalse();
		onTime.CleanUp.Should().BeTrue();
		onTime.DropImages.Should().BeFalse();
	}

	[Fact]
	public void the_images_go_when_nothing_was_visible_for_a_while()
	{
		//Arrange
		var upkeep = new GpuUpkeep();
		upkeep.OnFrame(Start);
		upkeep.OnAllHidden(Start + Second);
		upkeep.OnAllHidden(Start + (5 * Second));
		while (upkeep.NextDueNs is { } due && due < Start + Second + GpuUpkeep.HiddenNs)
		{
			upkeep.TakeDue(due).DropImages.Should().BeFalse();
		}

		//Act
		var last = upkeep.NextDueNs;
		var (_, dropImages) = upkeep.TakeDue(last!.Value);
		upkeep.OnAllHidden(last.Value + Second);

		//Assert
		last.Should().Be(Start + Second + GpuUpkeep.HiddenNs);
		dropImages.Should().BeTrue();
		upkeep.NextDueNs.Should().BeNull();
	}

	[Fact]
	public void a_window_that_shows_again_keeps_the_images()
	{
		//Arrange
		var upkeep = new GpuUpkeep();
		upkeep.OnFrame(Start);
		upkeep.OnAllHidden(Start + Second);
		upkeep.OnVisible();

		//Act
		var (_, dropImages) = upkeep.TakeDue(Start + (60 * Second));

		//Assert
		dropImages.Should().BeFalse();
	}

	[Fact]
	public void an_image_counts_once_and_more_with_its_smaller_versions()
	{
		//Arrange
		var budget = new GpuImageBudget(1000);

		//Act
		budget.Add(1, 10, 10, isMipmapped: false);
		budget.Add(1, 10, 10, isMipmapped: false);
		var plain = budget.Bytes;
		budget.Add(1, 10, 10, isMipmapped: true);

		//Assert
		plain.Should().Be(400);
		budget.Bytes.Should().Be(400 + 533);
		budget.IsExceeded.Should().BeFalse();
	}

	[Fact]
	public void the_budget_counts_from_nothing_after_a_flush()
	{
		//Arrange
		var budget = new GpuImageBudget(1000);
		budget.Add(1, 100_000, 100_000, isMipmapped: false);
		var wasExceeded = budget.IsExceeded;

		//Act
		budget.Clear();
		budget.Add(1, 10, 10, isMipmapped: false);

		//Assert
		wasExceeded.Should().BeTrue();
		budget.Bytes.Should().Be(400);
		budget.IsExceeded.Should().BeFalse();
	}
}
