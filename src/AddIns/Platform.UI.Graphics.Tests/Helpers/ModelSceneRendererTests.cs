using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using CodeBrix.GraphicsCore.Skia;
using Microsoft.UI;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>A scene of models on the software adapter. The model is a square panel that faces the camera: unlit, so its colour is
/// its texture's, whatever the light.</summary>
public sealed class ModelSceneRendererTests
{
	private readonly ModelSceneRenderer _scene = new();
	private readonly List<string> _events = new();
	private readonly List<Exception> _errors = new();

	public ModelSceneRendererTests()
	{
		_scene.ModelLoaded += (_, e) =>
		{
			e.Error.Should().BeNull();
			e.Model.IsLoaded.Should().BeTrue();
			_events.Add("loaded " + e.Model.Name);
		};
		_scene.ModelFailed += (_, e) =>
		{
			_events.Add("failed " + (e.Model?.Name ?? "skybox"));
			_errors.Add(e.Error);
		};
	}

	private SceneHarness Start() => new(new WebGpuRenderView { Renderer = _scene, ClearColor = Colors.Blue });

	private static bool IsRed(GfxColor color) => color.Red > 200 && color.Green < 60 && color.Blue < 60;

	private static Stream OpenGlb() => GraphicsAssets.OpenModelAsGlbAsync(TestAssets.EmbeddedPanel).GetAwaiter().GetResult();

	// ------------------------------------------------------------ defaults

	[Fact]
	public void a_new_scene_is_empty_without_a_sky_and_its_camera_stands_still()
	{
		//Assert
		_scene.Models.Should().BeEmpty();
		_scene.ShowSky.Should().BeFalse();
		_scene.Skybox.Should().BeNull();
		_scene.Orbit.IsAutoOrbiting.Should().BeFalse();
		_scene.SunDirection.Length().Should().BeApproximately(1f, 1e-5f);
		_scene.IsLoaded.Should().BeFalse();
	}

	[Fact]
	public void a_new_model_stands_at_the_origin_and_plays_nothing()
	{
		//Act
		var model = _scene.AddModel(TestAssets.EmbeddedPanel);

		//Assert
		_scene.Models.Should().Equal(model);
		model.Source.Should().Be(TestAssets.EmbeddedPanel);
		model.Name.Should().Be("(assembly).Assets.models.panel.panel.gltf");
		model.Transform.Should().Be(Matrix4x4.Identity);
		model.AnimationClip.Should().BeNull();
		model.AnimationNames.Should().BeEmpty();
		model.IsLoaded.Should().BeFalse();
		model.Model.Should().BeNull();
	}

	// ------------------------------------------------------------ loading and drawing

	[Fact]
	public void a_model_added_before_the_device_is_loaded_framed_and_drawn()
	{
		//Arrange
		var model = _scene.AddModel(TestAssets.EmbeddedPanel);
		_scene.FrameAll();
		using var harness = Start();

		//Act
		harness.FramesUntil(() => model.IsLoaded, "the model is loaded");

		//Assert: the panel in the middle, the view's clear colour round it.
		_events.Should().Equal("loaded " + model.Name);
		model.AnimationNames.Should().Equal("show", "hide");
		IsRed(harness.Pixel(0.5, 0.5)).Should().BeTrue();
		harness.Pixel(0.02, 0.02).Should().Be(GfxColors.Blue);
		_scene.Orbit.Orbit.Target.Should().Be(Vector3.Zero);
		_scene.Orbit.Orbit.Distance.Should().BeInRange(2.5f, 4f);
	}

	[Fact]
	public void a_model_added_while_it_runs_comes_from_a_stream_that_cannot_seek()
	{
		//Arrange
		ForwardOnlyStream? opened = null;
		using var harness = Start();
		harness.Frame();

		//Act
		var model = _scene.AddModel("from a stream", () => opened = new ForwardOnlyStream(OpenGlb()));
		harness.FramesUntil(() => model.IsLoaded, "the model is loaded");

		//Assert
		_events.Should().Equal("loaded from a stream");
		model.Source.Should().BeNull();
		model.Model!.Name.Should().Be("from a stream");
		opened!.IsDisposed.Should().BeTrue();
	}

	[Fact]
	public void the_sky_is_drawn_when_it_is_switched_on()
	{
		//Arrange
		using var harness = Start();

		//Act
		harness.Frame();
		var byDefault = harness.Pixel(0.5, 0.1);
		_scene.ShowSky = true;
		harness.Frame();
		var withSky = harness.Pixel(0.5, 0.1);
		_scene.ShowSky = false;
		harness.Frame();

		//Assert: without it the view's clear colour is there.
		byDefault.Should().Be(GfxColors.Blue);
		withSky.Should().NotBe(GfxColors.Blue);
		harness.Pixel(0.5, 0.1).Should().Be(GfxColors.Blue);
	}

	[Fact]
	public void another_sun_is_another_sky()
	{
		//Arrange
		using var harness = Start();
		_scene.ShowSky = true;
		_scene.Orbit.Limits = new(-1.4f, 1.4f, 3, 30);
		_scene.Orbit.Orbit.Pitch = -0.5f;
		_scene.SunDirection = new Vector3(0, -1, 0);
		harness.Frame();
		var before = harness.Pixel(0.5, 0.5);

		//Act: from straight above to just in front of the camera.
		_scene.SunDirection = new Vector3(0, -1, 2);
		harness.Frame();

		//Assert
		harness.Pixel(0.5, 0.5).Should().NotBe(before);
		_scene.SunDirection.Length().Should().BeApproximately(1f, 1e-5f);
	}

	[Theory]
	[InlineData(0f)]
	[InlineData(float.NaN)]
	[InlineData(float.PositiveInfinity)]
	public void a_sun_without_a_direction_is_refused(float y)
	{
		//Arrange
		var before = _scene.SunDirection;

		//Assert
		Record.Exception(() => _scene.SunDirection = new Vector3(0, y, 0)).Should().BeOfType<ArgumentOutOfRangeException>();
		_scene.SunDirection.Should().Be(before);
	}

	[Fact]
	public void a_skybox_is_the_background_until_it_is_taken_away()
	{
		//Arrange: the panorama is green everywhere. ShowSky is about the procedural sky, so it stays off here.
		_scene.Skybox = TestAssets.EmbeddedGreenSky;
		using var harness = Start();

		//Act
		harness.FramesUntil(() => harness.Frame() == Internal.WebGpuFrameOutcome.Rendered && harness.Pixel(0.5, 0.5).Green > 200, "the skybox is shown");
		var shown = harness.Pixel(0.1, 0.9);
		_scene.Skybox = null;
		harness.Frame();

		//Assert
		(shown.Red < 20 && shown.Green > 200 && shown.Blue < 20).Should().BeTrue(shown.ToString());
		harness.Pixel(0.5, 0.5).Should().Be(GfxColors.Blue);
	}

	// ------------------------------------------------------------ placing and playing

	[Fact]
	public void a_model_goes_where_its_transform_puts_it()
	{
		//Arrange
		var model = _scene.AddModel(TestAssets.EmbeddedPanel);
		_scene.FrameAll();
		using var harness = Start();
		harness.FramesUntil(() => model.IsLoaded, "the model is loaded");

		//Act
		model.Transform = Matrix4x4.CreateTranslation(100, 0, 0);
		harness.Frame();

		//Assert
		harness.Pixel(0.5, 0.5).Should().Be(GfxColors.Blue);
	}

	[Fact]
	public void frame_all_waits_for_the_last_model_and_sees_them_all()
	{
		//Arrange: the second model is slow, and far to the side.
		using var gate = new ManualResetEventSlim();
		var first = _scene.AddModel(TestAssets.EmbeddedPanel);
		var second = _scene.AddModel("slow", () =>
		{
			gate.Wait(TimeSpan.FromSeconds(20));
			return OpenGlb();
		});
		second.Transform = Matrix4x4.CreateTranslation(10, 0, 0);
		_scene.FrameAll();
		using var harness = Start();
		harness.FramesUntil(() => first.IsLoaded, "the first model is loaded");
		harness.Frame();
		var targetBefore = _scene.Orbit.Orbit.Target;

		//Act
		gate.Set();
		harness.FramesUntil(() => second.IsLoaded, "the second model is loaded");
		harness.Frame();

		//Assert
		targetBefore.Should().Be(Vector3.Zero);
		_scene.Orbit.Orbit.Target.X.Should().BeApproximately(5f, 0.01f);
		_scene.Orbit.Orbit.Distance.Should().BeGreaterThan(8f);
	}

	[Fact]
	public void a_clip_plays_by_its_name_and_stops()
	{
		//Arrange: the clip "hide" makes the panel next to nothing.
		var model = _scene.AddModel(TestAssets.EmbeddedPanel);
		_scene.FrameAll();
		using var harness = Start();
		harness.FramesUntil(() => model.IsLoaded, "the model is loaded");

		//Act
		model.AnimationClip = "hide";
		harness.Frame();
		var hidden = harness.Pixel(0.5, 0.5);
		model.AnimationClip = "no such clip";
		harness.Frame();
		var stopped = harness.Pixel(0.5, 0.5);
		model.AnimationClip = "hide";
		harness.Frame();
		model.AnimationClip = null;
		harness.Frame();

		//Assert
		IsRed(hidden).Should().BeFalse(hidden.ToString());
		IsRed(stopped).Should().BeTrue(stopped.ToString());
		IsRed(harness.Pixel(0.5, 0.5)).Should().BeTrue();
	}

	// ------------------------------------------------------------ the device goes and comes back

	[Fact]
	public void after_a_replaced_device_the_scene_is_there_again_with_no_code_in_the_application()
	{
		//Arrange
		var opened = 0;
		var asset = _scene.AddModel(TestAssets.EmbeddedPanel);
		var stream = _scene.AddModel("stream", () =>
		{
			Interlocked.Increment(ref opened);
			return OpenGlb();
		});
		stream.Transform = Matrix4x4.CreateTranslation(0, 0, -5);
		asset.AnimationClip = "show";
		_scene.FrameAll();
		using var harness = Start();
		harness.FramesUntil(() => asset.IsLoaded && stream.IsLoaded, "the models are loaded");
		harness.Frame();
		var libraryModel = asset.Model;
		var distance = _scene.Orbit.Orbit.Distance;

		//Act
		harness.ReplaceDevice();
		harness.Engine.OpenFrame(wait: true);
		var loadedOnTheNewDevice = asset.IsLoaded;
		harness.Engine.EndFrame(false);
		harness.FramesUntil(() => asset.IsLoaded && stream.IsLoaded, "the models are loaded again");

		//Assert
		loadedOnTheNewDevice.Should().BeFalse();
		_scene.Models.Should().Equal(asset, stream);
		asset.Model.Should().NotBeSameAs(libraryModel);
		libraryModel!.IsDisposed.Should().BeTrue();
		asset.AnimationClip.Should().Be("show");
		stream.Transform.Translation.Z.Should().Be(-5);
		opened.Should().Be(2);
		_events.Count(e => e.StartsWith("loaded", StringComparison.Ordinal)).Should().Be(4);
		_scene.Orbit.Orbit.Distance.Should().Be(distance);
		IsRed(harness.Pixel(0.5, 0.5)).Should().BeTrue();
	}

	[Fact]
	public void on_the_windows_own_device_it_is_the_same_picture_and_it_moves_to_the_windows_next_device()
	{
		//Arrange
		using var latch = DirectGpuLatch.On();
		using var head = TestGpu.CreateHeadOrSkip();
		var model = _scene.AddModel(TestAssets.EmbeddedPanel);
		_scene.FrameAll();
		using var harness = new SceneHarness(new WebGpuRenderView { Renderer = _scene, ClearColor = Colors.Blue }, head: head);
		harness.FramesUntil(() => model.IsLoaded, "the model is loaded");
		harness.Frame();
		var path = harness.Engine.RenderPath;
		var (middle, corner) = (harness.Pixel(0.5, 0.5), harness.Pixel(0.02, 0.02));
		var libraryModel = model.Model;

		//Act
		head.ReplaceDevice();
		harness.FramesUntil(() => model.IsLoaded && !ReferenceEquals(model.Model, libraryModel) && harness.Engine.RenderPath == path, "the model is loaded on the next device");
		harness.Frame();

		//Assert
		path.Should().NotBe(WebGpuRenderPath.Readback).And.NotBe(WebGpuRenderPath.None);
		IsRed(middle).Should().BeTrue(middle.ToString());
		corner.Should().Be(GfxColors.Blue);
		IsRed(harness.Pixel(0.5, 0.5)).Should().BeTrue();
	}

	[Fact]
	public void a_view_that_leaves_while_a_model_is_read_forgets_what_arrives_late()
	{
		//Arrange
		using var gate = new ManualResetEventSlim();
		var model = _scene.AddModel("slow", () =>
		{
			gate.Wait(TimeSpan.FromSeconds(20));
			return OpenGlb();
		});
		using var harness = Start();
		harness.Frame();

		//Act: leave, come back, and only then let both reads end.
		harness.Leave();
		harness.Attach();
		harness.Frame();
		gate.Set();
		harness.FramesUntil(() => model.IsLoaded, "the model is loaded");
		for (var i = 0; i < 20; i++)
		{
			harness.Frame();
			Thread.Sleep(5);
		}

		//Assert
		_events.Should().Equal("loaded slow");
	}

	// ------------------------------------------------------------ removing and failing

	[Fact]
	public void a_removed_model_is_gone_from_the_scene_and_the_gpu()
	{
		//Arrange
		var model = _scene.AddModel(TestAssets.EmbeddedPanel);
		_scene.FrameAll();
		using var harness = Start();
		harness.FramesUntil(() => model.IsLoaded, "the model is loaded");
		var libraryModel = model.Model!;
		var models = _scene.Models;

		//Act
		var removed = _scene.RemoveModel(model);
		var again = _scene.RemoveModel(model);
		harness.Frame();

		//Assert
		removed.Should().BeTrue();
		again.Should().BeFalse();
		_scene.RemoveModel(null!).Should().BeFalse();
		models.Should().Equal(model);
		_scene.Models.Should().BeEmpty();
		model.IsLoaded.Should().BeFalse();
		libraryModel.IsDisposed.Should().BeTrue();
		harness.Pixel(0.5, 0.5).Should().Be(GfxColors.Blue);
	}

	[Fact]
	public void what_cannot_be_loaded_is_reported_and_nothing_is_thrown()
	{
		//Arrange
		var missing = _scene.AddModel(TestAssets.Embedded("models.missing.glb"));
		var scheme = _scene.AddModel(new Uri("https://example.com/a.glb"));
		var broken = _scene.AddModel(TestAssets.Embedded("models.not-a-model.gltf"));
		var notAGlb = _scene.AddModel("text", () => new MemoryStream("no model"u8.ToArray()));
		var nothing = _scene.AddModel("null", () => null!);
		_scene.Skybox = TestAssets.Embedded("pictures.missing.png");
		var good = _scene.AddModel(TestAssets.EmbeddedPanel);
		_scene.FrameAll();
		using var harness = Start();

		//Act
		harness.FramesUntil(() => _events.Count == 7, "everything was reported");
		harness.Frame();

		//Assert
		_events.Should().BeEquivalentTo(new[]
		{
			"failed " + missing.Name, "failed " + scheme.Name, "failed " + broken.Name, "failed " + notAGlb.Name, "failed " + nothing.Name, "failed skybox", "loaded " + good.Name,
		});
		_errors.Select(error => error.GetType()).Should().BeEquivalentTo(new[]
		{
			typeof(FileNotFoundException), typeof(FileNotFoundException), typeof(NotSupportedException), typeof(InvalidDataException), typeof(InvalidDataException), typeof(InvalidOperationException),
		});
		_scene.Models.Should().HaveCount(6);
		_scene.Orbit.Orbit.Distance.Should().BeLessThan(5f, "the models that failed do not hold up FrameAll");
	}

	[Fact]
	public void null_arguments_are_refused()
	{
		//Assert
		Record.Exception(() => _scene.AddModel(null!)).Should().BeOfType<ArgumentNullException>();
		Record.Exception(() => _scene.AddModel(null!, OpenGlb)).Should().BeOfType<ArgumentNullException>();
		Record.Exception(() => _scene.AddModel("name", null!)).Should().BeOfType<ArgumentNullException>();
	}
}
