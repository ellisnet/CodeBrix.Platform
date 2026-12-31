using System;
using System.Diagnostics;
using System.Threading;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Graphics.Internal;
using CodeBrix.Platform.UI.TestHeads;
using SilverAssertions;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>
/// Runs a view's frames by hand on the software adapter, for the tests of a renderer: the view is never loaded, so its engine is
/// attached and each frame goes to the renderer exactly as the built-in drivers do it.
/// </summary>
internal sealed class SceneHarness : IDisposable
{
	private readonly WebGpuRenderView _view;
	private readonly TestGraphiteHead? _head;
	private bool _isAttached;

	/// <summary>Attaches the view. Its first frame creates the device.</summary>
	/// <param name="view">A view with its renderer set.</param>
	/// <param name="hasDevice">False for a machine where no device can be created.</param>
	/// <param name="head">A window that shares the device it is drawn with, or null. (The direct GPU latch is the test's.)</param>
	internal SceneHarness(WebGpuRenderView view, bool hasDevice = true, TestGraphiteHead? head = null)
	{
		TestGpu.RequireAdapter();
		_view = view;
		_head = head;
		view.DeviceOptions = hasDevice ? TestGpu.Options() : TestGpu.AbsentOptions();
		view.FrameDriver = WebGpuFrameDriver.OnDemand;
		Attach();
		Resize(64, 48);
	}

	/// <summary>The view's own test seam.</summary>
	internal WebGpuRenderEngine Engine => _view.Engine();

	internal void Attach()
	{
		Engine.Attach(WebGpuDeviceGateDecision.Proceed, _head is null ? null : () => _head);
		_isAttached = true;
	}

	internal void Resize(int width, int height) => Engine.SetPixelSize(width, height);

	/// <summary>The view leaves the tree: its device goes.</summary>
	internal void Leave()
	{
		if (_isAttached)
		{
			_isAttached = false;
			_view.LeaveTree();
		}
	}

	/// <summary>Makes the view replace its device at the next frame.</summary>
	internal void ReplaceDevice() => _view.DeviceOptions = TestGpu.Options();

	/// <summary>One frame.</summary>
	/// <returns>What came of it.</returns>
	internal WebGpuFrameOutcome Frame()
	{
		var outcome = Engine.OpenFrame(wait: true);
		if (outcome == WebGpuFrameOutcome.Rendered)
		{
			try
			{
				_view.Renderer!.OnRender(Engine.Frame);
			}
			finally
			{
				Engine.EndFrame(false);
			}
		}

		return outcome;
	}

	/// <summary>Frames until something is so; the reads of a scene run in the background.</summary>
	/// <param name="condition">What to wait for.</param>
	/// <param name="what">Its name for the message.</param>
	internal void FramesUntil(Func<bool> condition, string what)
	{
		var start = Stopwatch.GetTimestamp();
		while (!condition())
		{
			Stopwatch.GetElapsedTime(start).Should().BeLessThan(TimeSpan.FromSeconds(20), what);
			Frame();
			Thread.Sleep(5);
		}
	}

	/// <summary>A pixel of the picture on screen.</summary>
	/// <param name="x">Its place across the picture, 0 to 1.</param>
	/// <param name="y">Its place down the picture, 0 to 1.</param>
	/// <returns>The colour.</returns>
	internal GfxColor Pixel(double x, double y)
	{
		using var picture = _view.Surface.CaptureFrame();
		picture.Should().NotBeNull();
		using var bitmap = new GfxBitmap(new GfxImageInfo(picture!.Width, picture.Height, GfxColorType.Bgra8888, GfxAlphaType.Unpremul));
		picture.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0).Should().BeTrue();
		return bitmap.GetPixel((int)(x * (picture.Width - 1)), (int)(y * (picture.Height - 1)));
	}

	public void Dispose() => Leave();
}
