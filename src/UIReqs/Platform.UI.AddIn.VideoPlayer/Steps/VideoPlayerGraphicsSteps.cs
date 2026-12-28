using System;
using System.Globalization;
using System.Threading.Tasks;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Core.UIReqs.Canvas;
using CodeBrix.Platform.UI.Core.UIReqs.Hosting;
using CodeBrix.Platform.UI.Core.UIReqs.Support;
using CodeBrix.Platform.UI.TestHeads;
using CodeBrix.Platform.UI.VideoPlayer.Skia.Internal;
using CodeBrix.VideoPlayback.GraphicsCore;
using CodeBrix.VideoPlayback.Rendering;
using Microsoft.UI.Xaml.Media;
using Reqnroll;
using SilverAssertions;
using UIColors = CodeBrix.Platform.UI.Core.UIReqs.Support.Colors;
using VideoPlayerElement = CodeBrix.Platform.UI.VideoPlayer.Skia.VideoPlayer;

namespace CodeBrix.Platform.UI.AddIn.VideoPlayer.UIReqs.Steps;

/// <summary>
/// The graphics path's vocabulary: a window that is drawn on a graphics device (see <see cref="OfferedGraphiteHead"/>
/// for what stands in for it here), that device going away, and the player's picture read through its own capture - the
/// harness's window is a software one, which cannot show a picture that lives on a graphics device.
/// </summary>
[Binding]
public sealed class VideoPlayerGraphicsSteps
{
	/// <summary>The prerequisite name of <c>@needs-head-gpu</c>: a device a head could draw its window on.</summary>
	public const string HeadGpuPrerequisite = "head-gpu";

	/// <summary>Registers the window's device builder once, and finds out whether a device can be made here.</summary>
	[BeforeTestRun(Order = 20)]
	public static void Register_the_window_device()
	{
		if (!OfferedGraphiteHead.Prepare(out var reason))
		{
			Prerequisite.Missing(HeadGpuPrerequisite, "this machine has no WebGPU device for a head: " + reason);
		}
	}

	/// <summary>Every scenario ends with no device offered (the panel was emptied first).</summary>
	[AfterScenario(Order = 200)]
	public static void Withdraw_the_window_device() => OfferedGraphiteHead.Withdraw();

	/// <summary>Makes every window say it is drawn on a graphics device from now on.</summary>
	[Given("the window shares the head's graphics device")]
	public static void Given_the_window_shares_the_heads_graphics_device() => OfferedGraphiteHead.Offer();

	/// <summary>
	/// The device goes away, and the head has everything in the window painted afresh, because what was recorded before
	/// may show pictures of that device.
	/// </summary>
	/// <returns>A task that completes once the UI thread is idle again.</returns>
	[When("the head loses its graphics device under {string}")]
	public static async Task When_the_head_loses_its_graphics_device_under(string name)
	{
		var player = PlayerOf(name);
		await TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			OfferedGraphiteHead.Lose();
			((VideoSurfaceElement)VisualTreeHelper.GetChild(player, 0)).Invalidate();
		}).ConfigureAwait(false);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
	}

	/// <summary>The head destroys the device while the player uses it, and has the window painted afresh.</summary>
	/// <returns>A task that completes once the UI thread is idle again.</returns>
	[When("the head destroys its graphics device under {string}")]
	public static async Task When_the_head_destroys_its_graphics_device_under(string name)
	{
		var player = PlayerOf(name);
		await TestTargetFixture.RunOnUIThreadAsync(() =>
		{
			OfferedGraphiteHead.Destroy();
			((VideoSurfaceElement)VisualTreeHelper.GetChild(player, 0)).Invalidate();
		}).ConfigureAwait(false);
		await TestTargetFixture.WaitForIdleAsync().ConfigureAwait(false);
	}

	/// <summary>Asserts that a player settles on a render path within a budget.</summary>
	/// <param name="name">The Gherkin name of the player.</param>
	/// <param name="backend">Gpu or Cpu.</param>
	/// <param name="milliseconds">The budget.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("the ActiveRenderPath of {string} becomes {string} within {int} milliseconds")]
	public static async Task Then_the_ActiveRenderPath_of_becomes_within(string name, string backend, int milliseconds)
	{
		var player = PlayerOf(name);
		var expected = GherkinValue.ToEnum<VideoRenderBackend>(backend);
		var reached = await Poll.UntilAsync(async () =>
		{
			var active = VideoRenderBackend.Gpu;
			await TestTargetFixture.RunOnUIThreadAsync(() => active = player.ActiveRenderPath).ConfigureAwait(false);
			return active == expected;
		}, TimeSpan.FromMilliseconds(milliseconds), VideoPlayerSteps.PollInterval).ConfigureAwait(false);

		reached.Should().BeTrue("the ActiveRenderPath of \"{0}\" must become {1}", name, expected);
	}

	/// <summary>Asserts, within a budget, that a thread of the player's own composes its picture.</summary>
	/// <param name="name">The Gherkin name of the player.</param>
	/// <param name="milliseconds">The budget.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("the picture of {string} is composed off the UI thread within {int} milliseconds")]
	public static Task Then_the_picture_of_is_composed_off_the_UI_thread_within(string name, int milliseconds) =>
		IsComposedAsync(name, presenter => presenter is { GraphicsContext: not null, GraphicsRecorder: null, ComposeOffThread: true },
			"off the UI thread", milliseconds);

	/// <summary>Asserts, within a budget, that a player composes its picture as part of the window's own recording.</summary>
	/// <param name="name">The Gherkin name of the player.</param>
	/// <param name="milliseconds">The budget.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("the picture of {string} is composed on the window's recorder within {int} milliseconds")]
	public static Task Then_the_picture_of_is_composed_on_the_windows_recorder_within(string name, int milliseconds) =>
		IsComposedAsync(name, presenter => presenter is { GraphicsContext: not null, GraphicsRecorder: not null },
			"on the window's recorder", milliseconds);

	/// <summary>Asserts, within a budget, the colour in the middle of the picture a player captures of itself.</summary>
	/// <param name="name">The Gherkin name of the player.</param>
	/// <param name="color">The colour.</param>
	/// <param name="milliseconds">The budget.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Given("the presented picture of {string} is {string} within {int} milliseconds")]
	[Then("the presented picture of {string} is {string} within {int} milliseconds")]
	public static async Task Then_the_presented_picture_of_is_within(string name, string color, int milliseconds)
	{
		var player = PlayerOf(name);
		var parsed = UIColors.Parse(GherkinValue.Unquote(color));
		var expected = new GfxColor(parsed.R, parsed.G, parsed.B, parsed.A);
		GfxColor? actual = null;
		var reached = await Poll.UntilAsync(async () =>
		{
			await TestTargetFixture.RunOnUIThreadAsync(() =>
			{
				using var picture = player.CapturePresentedFrame();
				if (picture is not null)
				{
					using var pixels = GfxBitmap.FromImage(picture);
					actual = pixels.GetPixel(pixels.Width / 2, pixels.Height / 2);
				}
			}).ConfigureAwait(false);
			return actual is { } colour && ColorMatch.Matches(colour, expected);
		}, TimeSpan.FromMilliseconds(milliseconds), VideoPlayerSteps.PollInterval).ConfigureAwait(false);

		reached.Should().BeTrue("the picture of \"{0}\" must be {1}; it was {2}", name, color,
			string.Create(CultureInfo.InvariantCulture, $"{actual}"));
	}

	private static async Task IsComposedAsync(
		string name, Func<GraphicsCoreVideoPresenter, bool> asWanted, string where, int milliseconds)
	{
		var player = PlayerOf(name);
		var reached = await Poll.UntilAsync(async () =>
		{
			var composed = false;
			await TestTargetFixture.RunOnUIThreadAsync(() =>
				composed = player.ActiveRenderPath == VideoRenderBackend.Gpu
					&& player.RenderDriver.Presenter is { HasComposedFrame: true } presenter && asWanted(presenter)).ConfigureAwait(false);
			return composed;
		}, TimeSpan.FromMilliseconds(milliseconds), VideoPlayerSteps.PollInterval).ConfigureAwait(false);

		reached.Should().BeTrue("the picture of \"{0}\" must be composed {1}", name, where);
	}

	private static VideoPlayerElement PlayerOf(string name) =>
		ElementRegistry.Resolve(name) as VideoPlayerElement
		?? throw new NotSupportedException($"\"{name}\" is not a VideoPlayer.");
}
