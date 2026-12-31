using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.UI.Desktop;
using CodeBrix.Sdl3;
using Microsoft.UI.Xaml.Media;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Sdl;

/// <summary>
/// Draws one window on the GPU, with Skia's Graphite renderer, straight into the texture the window shows next.
/// </summary>
/// <param name="gpu">The process's device. The host owns it and replaces this renderer when it is lost.</param>
/// <param name="surface">The window's surface, ready to use. The renderer owns it.</param>
internal sealed unsafe class GraphiteWindowRenderer(SdlGpuDevice gpu, SdlGpuSurface surface) : ISdlWindowRenderer
{
	// The framework must get a canvas, also when the window has no texture for it right now.
	private static readonly GfxNoDrawCanvas _nowhere = new(1, 1);

	private SdlGpuSurface _surface = surface;

	// The frame being drawn.
	private Texture _texture;
	private SurfaceGetCurrentTextureStatus _status;
	private GfxGpuBackendTexture? _backendTexture;
	private GfxSurface? _canvasSurface;

	/// <summary>The device.</summary>
	internal SdlGpuDevice Gpu { get; } = gpu;

	/// <inheritdoc />
	public string Description => $"Graphite on {Gpu.AdapterName}, {_surface.Choice.Format}, {_surface.Choice.PresentMode}";

	/// <inheritdoc />
	public GfxPath? Render(SdlWindow window, CompositionTarget target)
	{
		if (!Gpu.IsUsable)
		{
			// The host replaces the device, and this renderer with it, before it draws the next frame.
			return null;
		}

		var (width, height) = GetPixelSize(window.Handle);
		if (width <= 0 || height <= 0)
		{
			return null;
		}

		if (window.Host.VideoDriver == "wayland" && (SDL_GetWindowFlags(window.Handle) & SDL_WindowFlags.SDL_WINDOW_HIDDEN) != 0)
		{
			// Presenting would give the surface a picture before it has a role, which the protocol forbids. The window is
			// drawn again right after it is shown.
			return null;
		}

		try
		{
			if (_surface.IsStale)
			{
				RecreateSurface(window);
			}

			var drawn = false;
			var clip = CompositionTargetDesktopPlatform.OnNativePlatformFrameRequested(target, canvas: null, _ =>
			{
				drawn = true;
				return Begin(window, width, height) ?? _nowhere;
			});

			if (window.IsClosed)
			{
				// Closed by a CompositionTarget.Rendering handler: the window and its surface are gone, and what was drawn
				// must not reach the GPU with another window's frame.
				Gpu.Abandon();
				return null;
			}

			if (!drawn)
			{
				if (window.HasPresented || Begin(window, width, height) is not { } canvas)
				{
					return null;
				}

				// Nothing recorded yet: show the background, not whatever the texture holds.
				canvas.Clear(window.OpaqueBackground);
			}
			else if (_canvasSurface is null)
			{
				if (_status != SurfaceGetCurrentTextureStatus.Timeout)
				{
					throw new InvalidOperationException($"The window has no texture to draw into ({_status}).");
				}

				// The screen was not ready. The frame is still wanted.
				window.RequestFrame();
				return null;
			}
			else if (window.HasOwnBackground)
			{
				// The framework clears to transparent; the window's background goes under what it drew.
				_canvasSurface.Canvas.DrawColor(window.OpaqueBackground, GfxBlendMode.DstOver);
			}

#if DEBUG
			if (FailsForDebug)
			{
				throw new InvalidOperationException("Failed on purpose, for the debug hook.");
			}

			var savePath = _savePath;
			_savePath = null;
			Gpu.Submit(savePath is null ? null : () => RequestSave(savePath), wait: savePath is not null);
#else
			Gpu.Submit();
#endif
			if (!_surface.Present(_status))
			{
				throw new InvalidOperationException("The frame could not be presented.");
			}

			return drawn ? clip : null;
		}
		finally
		{
			End();
			Gpu.LogErrors();
			Gpu.Images.Trim();
		}
	}

	/// <inheritdoc />
	public void OnFrameSkipped()
	{
		// The framework still paints a window that shows nothing, and what a paint puts on the recorder (the frames of a
		// video, for one) would pile up there.
		if (Gpu.IsUsable)
		{
			Gpu.Submit();
			Gpu.LogErrors();
			Gpu.Images.Trim();
		}
	}

	/// <inheritdoc />
	public void Dispose() => _surface.Dispose();

	private static (int Width, int Height) GetPixelSize(SDL_Window* window)
	{
		int width, height;
		return SDL_GetWindowSizeInPixels(window, &width, &height) ? (width, height) : default;
	}

	private GfxCanvas? Begin(SdlWindow window, int width, int height)
	{
		_texture = _surface.Acquire(width, height, out _status);
		if (_status == SurfaceGetCurrentTextureStatus.Lost)
		{
			RecreateSurface(window);
			_texture = _surface.Acquire(width, height, out _status);
		}

		if (_texture.IsNull)
		{
			return null;
		}

		_backendTexture = GfxGpuBackendTexture.CreateWebGpu(_texture.Handle);
		_canvasSurface = GfxSurface.Create(Gpu.Recorder, _backendTexture, _surface.Choice.ColorType)
			?? throw new InvalidOperationException($"Skia cannot draw into the window's {_surface.Choice.Format} texture.");
		return _canvasSurface.Canvas;
	}

	private void End()
	{
		_canvasSurface?.Dispose();
		_canvasSurface = null;
		_backendTexture?.Dispose();
		_backendTexture = null;
		if (!_texture.IsNull)
		{
			WebGpu.TextureRelease(_texture);
			_texture = Texture.Null;
		}
	}

	private void RecreateSurface(SdlWindow window)
	{
		_surface.Dispose();
		var surface = SdlGpuSurface.Create(Gpu.Instance, window, out var reason);
		if (surface is null || !surface.TryUse(Gpu.Adapter, Gpu.Device, out reason))
		{
			surface?.Dispose();
			throw new InvalidOperationException($"The window's surface was lost and could not be made again: {reason}.");
		}

		_surface = surface;
	}

#if DEBUG
	/// <summary>Makes every frame fail. For the debug hooks only.</summary>
	internal static bool FailsForDebug { get; set; }

	private string? _savePath;

	/// <summary>Saves the pixels of the next frame, read back from the window's own texture. For the debug hooks only.</summary>
	/// <param name="path">The PNG file to write.</param>
	/// <returns>False when the window's textures cannot be read.</returns>
	internal bool SaveNextFrame(string path)
	{
		if (!_surface.Choice.CanBeRead)
		{
			return false;
		}

		_savePath = path;
		return true;
	}

	private void RequestSave(string path)
	{
		var info = new GfxImageInfo((int)WebGpu.TextureGetWidth(_texture), (int)WebGpu.TextureGetHeight(_texture), GfxColorType.Bgra8888, GfxAlphaType.Premul);
		Gpu.Graphite.RequestReadPixels(_canvasSurface!, info, new GfxRectI(0, 0, info.Width, info.Height), result =>
		{
			if (result is null)
			{
				Console.Error.WriteLine($"dump: {path} could not be read back");
				return;
			}

			using var image = GfxImage.FromPixelCopy(info, result.GetPlaneData(0), result.GetPlaneRowBytes(0));
			using var data = image.Encode(GfxEncodedImageFormat.Png, 100);
			using var file = File.Create(path);
			data.SaveTo(file);
			Console.Error.WriteLine($"dump: {path} read back from the GPU");
		});
	}
#endif
}
