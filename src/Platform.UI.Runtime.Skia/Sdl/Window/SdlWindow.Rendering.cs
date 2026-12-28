using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Composition;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Sdl3;
using Microsoft.UI.Xaml.Media;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

internal sealed unsafe partial class SdlWindow
{
	private ISdlWindowRenderer? _renderer;
	private SdlFramePacer _pacer;
	private int _frameRequested;
	private bool _isFrameUrgent;
	private bool _isDrawing;
	private long _presentedFrames;
	private ISdlWindowRenderer? _reportedRenderer;
	private HeadGraphiteDevice? _graphiteDevice;

	/// <summary>Whether a frame was asked for since the last one. Can be read from any thread.</summary>
	internal bool IsFrameRequested => Volatile.Read(ref _frameRequested) != 0;

	/// <summary>The time from which the next frame may be drawn, on SDL's clock; 0 for "at once".</summary>
	internal ulong NextFrameDueNs => _isFrameUrgent ? 0 : _pacer.NextDueNs;

	/// <summary>Whether a frame was presented already.</summary>
	internal bool HasPresented => _presentedFrames > 0;

	/// <summary>How many frames were presented.</summary>
	internal long PresentedFrames => _presentedFrames;

	/// <summary>The renderer, once the first frame was drawn. Can be read from any thread.</summary>
	internal ISdlWindowRenderer? Renderer => Volatile.Read(ref _renderer);

	/// <summary>What add-ins get of the window's GPU device. Only for a window that is, or will be, drawn with the GPU.</summary>
	internal HeadGraphiteDevice GraphiteDevice => _graphiteDevice ??= new HeadGraphiteDevice(this);

	/// <summary>What shows where the content is transparent. Always opaque: a translucent colour lies on white.</summary>
	internal GfxColor OpaqueBackground { get; private set; } = GfxColors.White;

	/// <summary>Whether the application gave the window a background.</summary>
	internal bool HasOwnBackground { get; private set; }

	/// <summary>Asks for a frame. Called by the framework, from any thread.</summary>
	void IXamlRootHost.InvalidateRender() => RequestFrame();

	/// <summary>Asks for a frame at the window's frame rate. Can be called from any thread.</summary>
	internal void RequestFrame()
	{
		if (Interlocked.Exchange(ref _frameRequested, 1) == 0)
		{
			Host.Wake();
		}
	}

	/// <summary>Asks for a frame at once: the window's size or visibility changed.</summary>
	internal void RequestFrameNow()
	{
		_isFrameUrgent = true;
		RequestFrame();
	}

	/// <summary>Whether a frame is wanted and may be drawn now.</summary>
	/// <param name="nowNs">The time on SDL's clock.</param>
	/// <returns>True when it is time to draw.</returns>
	internal bool IsFrameDue(ulong nowNs) => _isFrameUrgent || _pacer.IsDue(nowNs);

	/// <summary>
	/// Draws the framework's last recorded frame and presents it. While the window shows nothing, only the framework's
	/// side of a frame happens, so animations and <c>CompositionTarget.Rendering</c> go on.
	/// </summary>
	/// <param name="nowNs">The time on SDL's clock.</param>
	internal void DrawFrame(ulong nowNs) => DrawFrame(nowNs, evenIfHidden: false);

	private void DrawFrame(ulong nowNs, bool evenIfHidden)
	{
		if (_isDrawing || IsClosed)
		{
			return;
		}

		Interlocked.Exchange(ref _frameRequested, 0);
		_isFrameUrgent = false;
		_pacer.MarkDrawn(nowNs, SdlFramePacer.GetPeriodNs(
			Host.Options.RenderFrameRate,
			FeatureConfiguration.CompositionTarget.SetFrameRateAsScreenRefreshRate,
			DisplayRefreshRate,
			FeatureConfiguration.CompositionTarget.FrameRate));

		if (((IXamlRootHost)this).RootElement?.Visual.CompositionTarget is not CompositionTarget target)
		{
			return;
		}

		const SDL_WindowFlags showsNothing = SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_MINIMIZED | SDL_WindowFlags.SDL_WINDOW_OCCLUDED;

		_isDrawing = true;
		try
		{
			if (!evenIfHidden && (SDL_GetWindowFlags(_handle) & showsNothing) != 0)
			{
				target.OnNativePlatformFrameRequested();
				CompositionTarget.InvokeRendering();
				_renderer?.OnFrameSkipped();
				return;
			}

			var clip = EnsureRenderer().Render(this, target);
#if DEBUG
			_drawTimesMs.Add((SDL_GetTicksNS() - nowNs) / 1e6);
#endif
			if (clip is not null)
			{
				OnPresented(clip, nowNs);
			}
		}
		catch (Exception e)
		{
			// The run goes on; the next request draws again.
			this.LogError()?.Error($"Window {(uint)WindowId}: drawing a frame failed.", e);
			if (_renderer is GraphiteWindowRenderer)
			{
				// Another frame soon, also when nothing else asks for one: either it works, or the host gives up on the GPU.
				Host.Rendering.OnFrameFailed();
				RequestFrame();
			}
		}
		finally
		{
			_isDrawing = false;
		}
	}

	/// <summary>The window's renderer. The first call chooses it.</summary>
	/// <returns>The renderer.</returns>
	internal ISdlWindowRenderer EnsureRenderer()
	{
		if (_renderer is null)
		{
			Volatile.Write(ref _renderer, Host.Rendering.CreateRenderer(this));
		}

		return _renderer!;
	}

	/// <summary>
	/// Records the window's content again and asks for a frame. For a new GPU device: the last recording may hold images of
	/// the old one.
	/// </summary>
	internal void RecordAgain()
	{
		XamlRoot?.VisualTree.RootElement.UpdateLayout();
		if (((IXamlRootHost)this).RootElement?.Visual.CompositionTarget is CompositionTarget target)
		{
			((ICompositionTarget)target).RequestNewFrame();
			target.RenderPendingFrameNow();
		}

		RequestFrameNow();
	}

	private void OnPresented(GfxPath clip, ulong nowNs)
	{
		_presentedFrames++;
		Host.TimerResolution.OnFrame(nowNs);
		if (_renderer is GraphiteWindowRenderer)
		{
			Host.Rendering.OnFrameDrawn(nowNs);
		}

		if (_renderer is not null && !ReferenceEquals(_reportedRenderer, _renderer))
		{
			_reportedRenderer = _renderer;
			this.LogInfo()?.Info($"Rendering: {_renderer.Description}. Frame {_presentedFrames} of window {(uint)WindowId}: {ClientSize.Width} x {ClientSize.Height} raw pixels.");
		}

		if (!IsClosed)
		{
			Host.Platform.ApplyNativeElementClip(this, clip);
		}
	}

	/// <summary>Lays out, records and draws the first frame of a window that is still hidden.</summary>
	private void DrawFirstFrame()
	{
		XamlRoot?.VisualTree.RootElement.UpdateLayout();
		(((IXamlRootHost)this).RootElement?.Visual.CompositionTarget as CompositionTarget)?.OnRenderFrameOpportunity();
		DrawFrame(SDL_GetTicksNS(), evenIfHidden: true);
	}

	/// <summary>Drops the renderer, and with it everything that is attached to the SDL window. The next frame makes a new one.</summary>
	internal void DisposeRenderer()
	{
		var renderer = _renderer;
		Volatile.Write(ref _renderer, null);
		renderer?.Dispose();
	}

#if DEBUG
	private readonly List<double> _drawTimesMs = [];

	/// <summary>How long the frames since the last call took to draw. For the debug hooks only.</summary>
	/// <returns>A description.</returns>
	internal string TakeDrawTimes()
	{
		if (_drawTimesMs.Count == 0)
		{
			return "none";
		}

		_drawTimesMs.Sort();
		var text = $"{_drawTimesMs.Count} drawn, average {_drawTimesMs.Average():F2} ms, median {_drawTimesMs[_drawTimesMs.Count / 2]:F2} ms, 95 % under {_drawTimesMs[(int)(_drawTimesMs.Count * 0.95)]:F2} ms, longest {_drawTimesMs[^1]:F2} ms";
		_drawTimesMs.Clear();
		return text;
	}
#endif

	private void UpdateBackground()
	{
		HasOwnBackground = false;
		OpaqueBackground = GfxColors.White;

		if (Window?.Background is SolidColorBrush brush)
		{
			HasOwnBackground = true;
			OpaqueBackground = OverWhite(new GfxColor(brush.Color.AsUInt32()));
		}
		else if (Window?.Background is not null)
		{
			this.LogError()?.Error("This platform only supports SolidColorBrush for the Window background");
		}

		RequestFrame();
	}

	/// <summary>The colour a translucent colour makes on white.</summary>
	/// <param name="color">The colour.</param>
	/// <returns>The opaque result.</returns>
	internal static GfxColor OverWhite(GfxColor color)
	{
		return new GfxColor(Blend(color.Red), Blend(color.Green), Blend(color.Blue));

		byte Blend(byte channel) => (byte)(((channel * color.Alpha) + (255 * (255 - color.Alpha)) + 127) / 255);
	}
}
