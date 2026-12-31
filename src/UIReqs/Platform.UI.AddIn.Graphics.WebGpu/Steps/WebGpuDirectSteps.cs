using System;
using System.Reflection;
using System.Threading.Tasks;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Core.UIReqs.Canvas;
using CodeBrix.Platform.UI.Core.UIReqs.Hosting;
using CodeBrix.Platform.UI.Core.UIReqs.Support;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.TestHeads;
using CodeBrix.Platform.UI.Graphics;
using Reqnroll;
using SilverAssertions;
using UIColors = CodeBrix.Platform.UI.Core.UIReqs.Support.Colors;

namespace CodeBrix.Platform.UI.AddIn.Graphics.WebGpu.UIReqs.Steps;

/// <summary>
/// The direct render path's vocabulary: the application-wide direct GPU rendering latch, a window that shares the GPU
/// device it is drawn on (see <see cref="OfferedGraphiteHead"/>), and the view's picture read through its own capture.
/// </summary>
[Binding]
public sealed class WebGpuDirectSteps
{
	/// <summary>The prerequisite name of <c>@needs-head-gpu</c>: a WebGPU device a head could draw its window on.</summary>
	public const string HeadGpuPrerequisite = "head-gpu";

	private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

	// The latch is one-way in applications; scenarios need both states in one process, so they set it by reflection.
	private static readonly FieldInfo Latch =
		typeof(DirectGpuRenderingMode).GetField("_isEnabled", BindingFlags.NonPublic | BindingFlags.Static)
		?? throw new InvalidOperationException("DirectGpuRenderingMode no longer has a private static _isEnabled latch.");

	/// <summary>Registers the window's device builder once, and finds out whether a device can be made here.</summary>
	[BeforeTestRun(Order = 20)]
	public static void Register_the_window_device()
	{
		if (!OfferedGraphiteHead.Prepare(out var reason))
		{
			Prerequisite.Missing(HeadGpuPrerequisite, "this machine has no WebGPU device for a head: " + reason);
		}
	}

	/// <summary>Every scenario ends with the latch off and no device offered (the panel was emptied first).</summary>
	[AfterScenario(Order = 200)]
	public static void Turn_direct_rendering_off_again()
	{
		OfferedGraphiteHead.Withdraw();
		Latch.SetValue(null, false);
	}

	/// <summary>Turns the application-wide direct GPU rendering latch on (UseDirectGpuRenderingMode()).</summary>
	[Given("the application uses direct GPU rendering")]
	public static void Given_the_application_uses_direct_GPU_rendering() => Latch.SetValue(null, true);

	/// <summary>Makes every window share a GPU device from now on.</summary>
	[Given("the window shares the head's GPU device")]
	public static void Given_the_window_shares_the_heads_GPU_device() => OfferedGraphiteHead.Offer();

	/// <summary>
	/// Asserts, within a budget, that the view's own capture of its picture (the frame texture, read back from
	/// the head's device for a direct path) shows at least a share of a colour.
	/// </summary>
	/// <param name="name">The Gherkin name of the view.</param>
	/// <param name="percent">The share, 0-100.</param>
	/// <param name="color">The colour.</param>
	/// <param name="milliseconds">The budget.</param>
	/// <returns>A task that completes when the assertion has been made.</returns>
	[Then("the picture of {string} shows at least {int} percent {string} within {int} milliseconds")]
	public async Task Then_the_picture_of_shows_at_least_percent_within(string name, int percent, string color, int milliseconds)
	{
		var view = ElementRegistry.Resolve(name) as WebGpuRenderView
			?? throw new NotSupportedException($"\"{name}\" is not a WebGpuRenderView.");
		var expected = UIColors.Parse(GherkinValue.Unquote(color));
		var expectedSk = new GfxColor(expected.R, expected.G, expected.B, expected.A);
		double share = 0;
		var reached = await Poll.UntilAsync(() =>
		{
			share = ShareOf(view, expectedSk);
			return Task.FromResult(share * 100.0 >= percent);
		}, TimeSpan.FromMilliseconds(milliseconds), PollInterval).ConfigureAwait(false);

		reached.Should().BeTrue("the picture of \"{0}\" must show at least {1} percent {2}; it showed {3:0.0} percent",
			name, percent, color, share * 100.0);
	}

	private static double ShareOf(WebGpuRenderView view, GfxColor expected)
	{
		using var picture = view.Surface.CaptureFrame();
		if (picture is null)
		{
			return 0;
		}

		using var bitmap = new GfxBitmap(new GfxImageInfo(picture.Width, picture.Height, GfxColorType.Bgra8888, GfxAlphaType.Unpremul));
		if (!picture.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0))
		{
			return 0;
		}

		var matches = 0;
		for (var y = 0; y < bitmap.Height; y++)
		{
			for (var x = 0; x < bitmap.Width; x++)
			{
				if (ColorMatch.Matches(bitmap.GetPixel(x, y), expected))
				{
					matches++;
				}
			}
		}

		return matches / (double)(bitmap.Width * bitmap.Height);
	}
}
