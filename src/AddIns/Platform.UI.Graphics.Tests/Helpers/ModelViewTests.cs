using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeBrix.GraphicsCore.Skia;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>The element that shows one model, with the view inside it run by hand on the software adapter. In a window it is the
/// business of the UIReqs scenarios.</summary>
public sealed class ModelViewTests
{
	private static TextBlock MessageOf(ModelView view)
	{
		view.ApplyTemplate();
		var root = (Grid)VisualTreeHelper.GetChild(view, 0);
		root.Children.Should().HaveCount(2);
		root.Children[0].Should().BeSameAs(view.RenderView);
		return (TextBlock)root.Children[1];
	}

	private static bool IsRed(GfxColor color) => color.Red > 200 && color.Green < 60 && color.Blue < 60;

	[Fact]
	public void its_defaults_are_the_documented_ones()
	{
		//Act
		var view = new ModelView();

		//Assert
		view.Source.Should().BeNull();
		view.AnimationClip.Should().BeNull();
		view.AutoPlay.Should().BeTrue();
		view.AutoOrbit.Should().BeFalse();
		view.IsOrbitEnabled.Should().BeTrue();
		view.ClearColor.Should().Be(Colors.Transparent);
		view.DeviceUnavailableText.Should().NotBeNullOrWhiteSpace();
		view.IsModelLoaded.Should().BeFalse();
		view.RenderView.Renderer.Should().BeSameAs(view.Scene);
		view.RenderView.ClearColor.Should().Be(Colors.Transparent);
		view.Scene.Orbit.IsAutoOrbiting.Should().BeFalse();
		view.Scene.ShowSky.Should().BeFalse();
	}

	[Fact]
	public void a_source_is_loaded_framed_and_shown()
	{
		//Arrange
		var view = new ModelView { ClearColor = Colors.Blue, Source = TestAssets.EmbeddedPanel };
		var loaded = 0;
		view.ModelLoaded += (sender, _) =>
		{
			sender.Should().BeSameAs(view);
			view.IsModelLoaded.Should().BeTrue();
			loaded++;
		};
		using var harness = new SceneHarness(view.RenderView);

		//Act
		harness.FramesUntil(() => view.IsModelLoaded, "the model is loaded");
		harness.Frame();

		//Assert
		loaded.Should().Be(1);
		IsRed(harness.Pixel(0.5, 0.5)).Should().BeTrue();
		harness.Pixel(0.02, 0.02).Should().Be(GfxColors.Blue);
		view.Scene.Orbit.Orbit.Distance.Should().BeInRange(2.5f, 4f);
	}

	[Fact]
	public void with_nothing_but_a_source_what_is_behind_it_shows_and_then_the_clear_colour()
	{
		//Arrange: one line of XAML. No property of the scene is touched.
		var view = new ModelView { Source = TestAssets.EmbeddedPanel };
		using var harness = new SceneHarness(view.RenderView);
		harness.FramesUntil(() => view.IsModelLoaded, "the model is loaded");
		harness.Frame();
		var (middle, corner) = (harness.Pixel(0.5, 0.5), harness.Pixel(0.02, 0.02));

		//Act
		view.ClearColor = Colors.Lime;
		harness.Frame();
		var coloured = harness.Pixel(0.02, 0.02);
		view.Scene.ShowSky = true;
		harness.Frame();

		//Assert: the model over transparency, over the colour, and under the sky that was asked for.
		IsRed(middle).Should().BeTrue(middle.ToString());
		corner.Alpha.Should().Be(0);
		coloured.Should().Be(GfxColors.Lime);
		harness.Pixel(0.02, 0.02).Should().NotBe(GfxColors.Lime);
		IsRed(harness.Pixel(0.5, 0.5)).Should().BeTrue();
	}

	[Fact]
	public void the_first_clip_plays_by_itself_unless_it_is_told_otherwise()
	{
		//Arrange
		var view = new ModelView { Source = TestAssets.EmbeddedPanel };
		using var harness = new SceneHarness(view.RenderView);
		harness.FramesUntil(() => view.IsModelLoaded, "the model is loaded");
		string? Playing()
		{
			harness.Frame();
			var player = view.Scene.Models.Single().Prepare()!.Animation;
			return player.IsPlaying ? player.GetState(0).Name : null;
		}

		//Act
		var first = Playing();
		view.AnimationClip = "hide";
		var named = Playing();
		view.AnimationClip = null;
		view.AutoPlay = false;
		var none = Playing();
		view.AutoPlay = true;
		var again = Playing();

		//Assert
		(first, named, none, again).Should().Be(("show", "hide", null, "show"));
	}

	[Fact]
	public void another_source_replaces_the_model_and_none_leaves_none()
	{
		//Arrange
		var view = new ModelView { Source = TestAssets.EmbeddedPanel };
		using var harness = new SceneHarness(view.RenderView);
		harness.FramesUntil(() => view.IsModelLoaded, "the model is loaded");
		var extra = view.Scene.AddModel(TestAssets.EmbeddedPanel);

		//Act
		view.Source = TestAssets.EmbeddedScatteredList;
		var loadedAtOnce = view.IsModelLoaded;
		harness.FramesUntil(() => view.IsModelLoaded, "the other model is loaded");
		var sources = view.Scene.Models.Select(model => model.Source).ToArray();
		view.Source = null;

		//Assert: the model the application added itself stays.
		loadedAtOnce.Should().BeFalse();
		sources.Should().BeEquivalentTo(new[] { TestAssets.EmbeddedPanel, TestAssets.EmbeddedScatteredList });
		view.Scene.Models.Should().Equal(extra);
		view.IsModelLoaded.Should().BeFalse();
	}

	[Fact]
	public void a_source_that_cannot_be_loaded_is_an_event_and_not_an_exception()
	{
		//Arrange
		var view = new ModelView();
		var failures = new List<SceneModelEventArgs>();
		view.ModelFailed += (_, e) => failures.Add(e);
		using var harness = new SceneHarness(view.RenderView);

		//Act
		view.Source = TestAssets.Embedded("models.missing.glb");
		harness.FramesUntil(() => failures.Count > 0, "the failure is reported");

		//Assert
		failures.Single().Error.Should().BeOfType<FileNotFoundException>();
		failures.Single().Model.Source.Should().Be(view.Source);
		view.IsModelLoaded.Should().BeFalse();
	}

	[Fact]
	public void after_a_lost_device_the_model_is_back_and_the_camera_where_it_was()
	{
		//Arrange
		var view = new ModelView { Source = TestAssets.EmbeddedPanel };
		var message = MessageOf(view);
		using var harness = new SceneHarness(view.RenderView);
		harness.FramesUntil(() => view.IsModelLoaded, "the model is loaded");
		harness.Frame();
		view.Scene.Orbit.Zoom(1.5f);
		var distance = view.Scene.Orbit.Orbit.Distance;
		var loadedWhenLost = true;
		view.RenderView.DeviceLost += (_, _) => loadedWhenLost = view.IsModelLoaded;

		//Act
		harness.ReplaceDevice();
		harness.Frame();
		harness.FramesUntil(() => view.IsModelLoaded, "the model is loaded again");
		harness.Frame();

		//Assert
		loadedWhenLost.Should().BeFalse();
		view.Scene.Orbit.Orbit.Distance.Should().Be(distance);
		message.Visibility.Should().Be(Visibility.Collapsed);
	}

	[Fact]
	public void without_a_device_it_shows_its_text()
	{
		//Arrange
		var view = new ModelView { Source = TestAssets.EmbeddedPanel, DeviceUnavailableText = "Nothing to see" };
		var message = MessageOf(view);
		var before = message.Visibility;
		using var harness = new SceneHarness(view.RenderView, hasDevice: false);

		//Act
		harness.Frame();
		var after = message.Visibility;
		view.DeviceUnavailableText = "Still nothing";

		//Assert
		(before, after).Should().Be((Visibility.Collapsed, Visibility.Visible));
		message.Text.Should().Be("Still nothing");
	}

	[Fact]
	public void the_camera_turns_by_itself_when_it_is_told_to()
	{
		//Arrange
		var view = new ModelView { AutoOrbit = true };
		using var harness = new SceneHarness(view.RenderView);
		harness.Frame();
		var yaw = view.Scene.Orbit.Orbit.Yaw;

		//Act
		System.Threading.Thread.Sleep(20);
		harness.Frame();
		var turned = view.Scene.Orbit.Orbit.Yaw;
		view.AutoOrbit = false;
		System.Threading.Thread.Sleep(20);
		harness.Frame();

		//Assert
		turned.Should().BeGreaterThan(yaw);
		view.Scene.Orbit.Orbit.Yaw.Should().Be(turned);
	}
}
