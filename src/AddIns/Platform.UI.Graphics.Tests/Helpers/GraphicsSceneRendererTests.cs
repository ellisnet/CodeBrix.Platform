using System;
using System.Collections.Generic;
using CodeBrix.GraphicsCore.Graphics3D;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Graphics.Internal;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>The base renderer on the software adapter: what a subclass is called for, and what it finds there.</summary>
public sealed class GraphicsSceneRendererTests
{
	[Fact]
	public void it_loads_draws_and_unloads_in_order()
	{
		//Arrange
		var renderer = new Probe();
		using var harness = new SceneHarness(new WebGpuRenderView { Renderer = renderer });

		//Act
		var before = renderer.IsLoaded;
		harness.Frame();
		harness.Frame();
		var during = renderer.IsLoaded;
		harness.Leave();

		//Assert
		before.Should().BeFalse();
		during.Should().BeTrue();
		renderer.IsLoaded.Should().BeFalse();
		renderer.Calls.Should().Equal("load", "draw 64x48", "draw 64x48", "unload: The view was unloaded.");
		renderer.Current.Should().BeNull();
		renderer.Last!.IsDisposed.Should().BeTrue();
		renderer.WasThereDuringUnload.Should().BeTrue();
	}

	[Fact]
	public void what_it_draws_is_the_picture_and_the_time_runs()
	{
		//Arrange
		var renderer = new Probe { Color = new Color4(0, 0, 1) };
		using var harness = new SceneHarness(new WebGpuRenderView { Renderer = renderer });

		//Act
		harness.Frame();
		System.Threading.Thread.Sleep(30);
		harness.Frame();

		//Assert
		harness.Pixel(0.5, 0.5).Should().Be(GfxColors.Blue);
		renderer.Deltas[0].Should().Be(0f);
		renderer.Deltas[1].Should().BeInRange(0.02f, 5f);
	}

	[Fact]
	public void the_depth_texture_has_the_size_of_the_frame()
	{
		//Arrange
		var renderer = new Probe();
		using var harness = new SceneHarness(new WebGpuRenderView { Renderer = renderer });

		//Act
		harness.Frame();
		var first = renderer.Depth;
		harness.Frame();
		var second = renderer.Depth;
		harness.Resize(32, 80);
		harness.Frame();

		//Assert
		second.Should().BeSameAs(first);
		first!.IsDisposed.Should().BeTrue();
		(renderer.Depth!.Width, renderer.Depth.Height).Should().Be((32, 80));
		renderer.Calls[^1].Should().Be("draw 32x80");
	}

	[Fact]
	public void a_replaced_device_loads_it_again()
	{
		//Arrange
		var renderer = new Probe();
		using var harness = new SceneHarness(new WebGpuRenderView { Renderer = renderer });
		harness.Frame();
		var first = renderer.Last;

		//Act
		harness.ReplaceDevice();
		harness.Frame();

		//Assert
		renderer.Calls.Should().Equal("load", "draw 64x48", "unload: Device options changed.", "load", "draw 64x48");
		renderer.Last.Should().NotBeSameAs(first);
		first!.IsDisposed.Should().BeTrue();
	}

	[Fact]
	public void without_a_device_it_is_told_why_and_never_loaded()
	{
		//Arrange
		var renderer = new Probe();
		using var harness = new SceneHarness(new WebGpuRenderView { Renderer = renderer }, hasDevice: false);

		//Act
		harness.Frame().Should().Be(WebGpuFrameOutcome.Unavailable);

		//Assert
		renderer.Calls.Should().ContainSingle().Which.Should().StartWith("unload: ").And.NotBe("unload: ");
		renderer.IsLoaded.Should().BeFalse();
		renderer.WasThereDuringUnload.Should().BeFalse();
	}

	[Fact]
	public void a_renderer_that_fails_to_load_is_not_drawn_and_its_context_is_released()
	{
		//Arrange
		var renderer = new Probe { LoadFailure = new InvalidOperationException("no shader") };
		using var harness = new SceneHarness(new WebGpuRenderView { Renderer = renderer });

		//Act
		var failure = Record.Exception(() => harness.Frame());
		harness.Frame();

		//Assert
		failure.Should().BeSameAs(renderer.LoadFailure);
		renderer.Calls.Should().Equal("load");
		renderer.IsLoaded.Should().BeFalse();
		renderer.Last!.IsDisposed.Should().BeTrue();
	}

	[Fact]
	public void a_drawing_that_submits_the_frame_itself_is_fine_and_one_that_throws_leaves_the_view_usable()
	{
		//Arrange
		var renderer = new Probe { SubmitsItself = true };
		using var harness = new SceneHarness(new WebGpuRenderView { Renderer = renderer });
		harness.Frame();

		//Act
		renderer.DrawFailure = new InvalidOperationException("a bug");
		var failure = Record.Exception(() => harness.Frame());
		renderer.DrawFailure = null;
		renderer.Color = new Color4(0, 1, 0);
		harness.Frame();

		//Assert
		failure.Should().BeOfType<InvalidOperationException>();
		harness.Pixel(0.5, 0.5).Should().Be(GfxColors.Lime);
	}

	[Fact]
	public void the_overlay_reaches_the_subclass()
	{
		//Arrange
		var renderer = new Probe();
		using var bitmap = new GfxBitmap(4, 4);
		using var canvas = new GfxCanvas(bitmap);

		//Act
		((IWebGpuRenderer)renderer).OnOverlay(canvas, new GfxSize(4, 4));

		//Assert
		renderer.Calls.Should().Equal("overlay 4x4");
	}

	private sealed class Probe : GraphicsSceneRenderer
	{
		internal List<string> Calls { get; } = new();

		internal List<float> Deltas { get; } = new();

		internal Color4 Color { get; set; } = new(1, 0, 0);

		internal Exception? LoadFailure { get; init; }

		internal Exception? DrawFailure { get; set; }

		internal bool SubmitsItself { get; init; }

		internal GraphicsContext? Current => Graphics;

		internal GraphicsContext? Last { get; private set; }

		internal GpuTexture? Depth { get; private set; }

		internal bool WasThereDuringUnload { get; private set; }

		protected override void OnLoad(GraphicsContext graphics)
		{
			Calls.Add("load");
			graphics.Should().BeSameAs(Graphics);
			Last = graphics;
			if (LoadFailure is not null)
			{
				throw LoadFailure;
			}
		}

		protected override void OnDraw(GraphicsFrame frame, float deltaSeconds)
		{
			Calls.Add($"draw {frame.Target.Width}x{frame.Target.Height}");
			Deltas.Add(deltaSeconds);
			Depth = DepthTexture;
			frame.Target.HasDepth.Should().BeTrue();
			using (frame.BeginRenderPass(Color))
			{
			}

			if (DrawFailure is not null)
			{
				throw DrawFailure;
			}

			if (SubmitsItself)
			{
				frame.Submit();
			}
		}

		protected override void OnOverlay(GfxCanvas canvas, GfxSize size) => Calls.Add($"overlay {size.Width}x{size.Height}");

		protected override void OnUnload(string reason)
		{
			Calls.Add("unload: " + reason);
			WasThereDuringUnload = Graphics is { IsDisposed: false };
		}
	}
}
