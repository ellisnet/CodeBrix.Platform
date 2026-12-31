using System.Collections.Generic;
using System.Threading;
using CodeBrix.Platform.UI.Graphics.Contracts;
using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.Graphics.Tests;

/// <summary>
/// The render engine's owner, as a test double: it records every callback (in order, with the thread it came on) and
/// keeps the latest presented picture, exactly as the view's surface would.
/// </summary>
internal sealed class RecordingEngineHost : IWebGpuRenderEngineHost
{
	private readonly object _gate = new();
	private readonly List<string> _events = new();
	private GfxImage? _picture;
	private IWebGpuDirectFrameSource? _direct;
	private int _presented;
	private int _devicesGone;

	/// <summary>The callbacks so far, e.g. "DeviceReady", "DeviceLost:reason", "Path:None->Readback".</summary>
	internal IReadOnlyList<string> Events
	{
		get
		{
			lock (_gate)
			{
				return _events.ToArray();
			}
		}
	}

	/// <summary>The managed thread ids the callbacks ran on, in the same order.</summary>
	internal List<int> EventThreads { get; } = new();

	/// <summary>How many pictures were presented.</summary>
	internal int Presented => Volatile.Read(ref _presented);

	/// <summary>The reason of the last DeviceLost, or null.</summary>
	internal string? LastLostReason { get; private set; }

	/// <summary>True to record every Readback present as "Present" in <see cref="Events"/> too (off by default, so the
	/// lifecycle sequences other tests assert stay as they are).</summary>
	internal bool RecordPresents { get; set; }

	/// <summary>Runs when DeviceReady is raised (the test's "renderer").</summary>
	internal System.Action? OnReady { get; set; }

	/// <summary>Runs when DeviceLost is raised.</summary>
	internal System.Action<string>? OnLost { get; set; }

	public void OnDeviceReady()
	{
		Record("DeviceReady");
		OnReady?.Invoke();
	}

	public void OnDeviceLost(string reason)
	{
		LastLostReason = reason;
		Record("DeviceLost:" + reason);
		OnLost?.Invoke(reason);
	}

	public void OnRenderPathChanged(WebGpuRenderPath oldPath, WebGpuRenderPath newPath) => Record($"Path:{oldPath}->{newPath}");

	public void Present(GfxImage frame)
	{
		GfxImage? previous;
		lock (_gate)
		{
			previous = _picture;
			_picture = frame;
			_direct = null;
		}

		previous?.Dispose();
		Interlocked.Increment(ref _presented);
		if (RecordPresents)
		{
			Record("Present");
		}
	}

	public void PresentDirect(IWebGpuDirectFrameSource source)
	{
		GfxImage? previous;
		lock (_gate)
		{
			previous = _picture;
			_picture = null;
			_direct = source;
		}

		previous?.Dispose();
		Interlocked.Increment(ref _presented);
	}

	// The desktop's engine has no window surface under the element.
	public void PresentSurfaceFrame() => Record("PresentSurfaceFrame");

	/// <summary>The direct path's frame source the engine presented last (null after a clear or a Readback present).</summary>
	internal IWebGpuDirectFrameSource? DirectSource
	{
		get
		{
			lock (_gate)
			{
				return _direct;
			}
		}
	}

	public void ClearPresented()
	{
		GfxImage? previous;
		lock (_gate)
		{
			previous = _picture;
			_picture = null;
			_direct = null;
		}

		previous?.Dispose();
		Record("ClearPresented");
	}

	/// <summary>How many times the engine said that the view's own device was lost.</summary>
	internal int DevicesGone => Volatile.Read(ref _devicesGone);

	public void OnDeviceGone() => Interlocked.Increment(ref _devicesGone);

	/// <summary>The colour of one pixel of the latest picture (unpremultiplied), or null when there is none.</summary>
	/// <param name="x">The column.</param>
	/// <param name="y">The row.</param>
	/// <returns>The colour.</returns>
	internal GfxColor? PixelAt(int x, int y)
	{
		lock (_gate)
		{
			if (_direct is { } direct)
			{
				using var captured = direct.CaptureFrame();
				if (captured is null)
				{
					return null;
				}

				using var copy = new GfxBitmap(new GfxImageInfo(captured.Width, captured.Height, GfxColorType.Bgra8888, GfxAlphaType.Unpremul));
				return captured.ReadPixels(copy.Info, copy.GetPixels(), copy.RowBytes, 0, 0) ? copy.GetPixel(x, y) : null;
			}

			if (_picture is not { } picture)
			{
				return null;
			}

			using var bitmap = new GfxBitmap(new GfxImageInfo(picture.Width, picture.Height, GfxColorType.Bgra8888, GfxAlphaType.Unpremul));
			if (!picture.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0))
			{
				return null;
			}

			return bitmap.GetPixel(x, y);
		}
	}

	/// <summary>
	/// Records the latest picture into a GfxPicture, as a desktop head records the window frame on the user-interface
	/// thread to replay it later on its render thread. Null when there is no picture.
	/// </summary>
	/// <returns>The recording (the caller disposes it).</returns>
	internal GfxPicture? RecordLatestPicture()
	{
		lock (_gate)
		{
			if (_picture is not { } picture)
			{
				return null;
			}

			using var recorder = new GfxPictureRecorder();
			var canvas = recorder.BeginRecording(new GfxRect(0, 0, picture.Width, picture.Height));
			canvas.DrawImage(picture, 0, 0, new GfxSamplingOptions(GfxFilterMode.Nearest), null);
			return recorder.EndRecording();
		}
	}

	/// <summary>The latest picture's size, or (0, 0).</summary>
	internal (int Width, int Height) PictureSize
	{
		get
		{
			lock (_gate)
			{
				if (_direct?.AcquirePaintImage() is { } image)
				{
					return (image.Width, image.Height);
				}

				return _picture is { } picture ? (picture.Width, picture.Height) : (0, 0);
			}
		}
	}

	private void Record(string entry)
	{
		lock (_gate)
		{
			_events.Add(entry);
			EventThreads.Add(System.Environment.CurrentManagedThreadId);
		}
	}
}
