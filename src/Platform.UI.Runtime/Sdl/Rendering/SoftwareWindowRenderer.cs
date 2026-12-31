using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Desktop;
using CodeBrix.Sdl3;
using Microsoft.UI.Xaml.Media;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Sdl;

/// <summary>
/// Draws on the CPU, straight into the pixels of the SDL window surface. Where the surface has another pixel format, it
/// draws into a buffer of its own and SDL converts the pixels.
/// </summary>
internal sealed unsafe class SoftwareWindowRenderer : ISdlWindowRenderer
{
	private GfxSurface? _surface;

	// What _surface was made for. SDL hands out another surface (or other pixels) after the window's size changed.
	private IntPtr _pixels;
	private int _width;
	private int _height;
	private int _pitch;

	// The pixels Skia draws into when the window surface's format is not BGRA in memory; else null.
	private GfxBitmap? _ownPixels;

	/// <inheritdoc />
	public string Description { get; private set; } = "software";

	/// <inheritdoc />
	public GfxPath? Render(SdlWindow window, CompositionTarget target)
	{
		var sdlSurface = SDL_GetWindowSurface(window.Handle);
		if (sdlSurface is null)
		{
			throw new InvalidOperationException($"SDL_GetWindowSurface failed: {SDL_GetError()}");
		}

		if (sdlSurface->w <= 0 || sdlSurface->h <= 0)
		{
			return null;
		}

		var mustLock = SDL_MUSTLOCK(sdlSurface);
		if (mustLock && !SDL_LockSurface(sdlSurface))
		{
			throw new InvalidOperationException($"SDL_LockSurface failed: {SDL_GetError()}");
		}

		GfxPath clip;
		var drawn = false;
		try
		{
			EnsureSurface(sdlSurface);
			var canvas = _surface!.Canvas;

			// No canvas is given, so the framework always asks for one: that call is the only sign that it draws at all.
			// It draws nothing before the first frame was recorded and while the root has no size.
			clip = CompositionTargetDesktopPlatform.OnNativePlatformFrameRequested(target, canvas: null, _ =>
			{
				drawn = true;
				return canvas;
			});

			if (window.IsClosed)
			{
				// Closed by a CompositionTarget.Rendering handler: the SDL window and its surface are gone.
				return null;
			}

			if (!drawn)
			{
				if (window.HasPresented)
				{
					return null;
				}

				// Nothing recorded yet: show the background, not whatever the memory holds.
				canvas.Clear(window.OpaqueBackground);
			}
			else if (window.HasOwnBackground)
			{
				// The framework clears to transparent; the window's background goes under what it drew.
				canvas.DrawColor(window.OpaqueBackground, GfxBlendMode.DstOver);
			}

			if (_ownPixels is { } own
				&& !SDL_ConvertPixels(_width, _height, SDL_PixelFormat.SDL_PIXELFORMAT_XRGB8888, own.GetPixels(), own.RowBytes, sdlSurface->format, sdlSurface->pixels, sdlSurface->pitch))
			{
				throw new InvalidOperationException($"SDL_ConvertPixels failed: {SDL_GetError()}");
			}
		}
		finally
		{
			if (mustLock && !window.IsClosed)
			{
				SDL_UnlockSurface(sdlSurface);
			}
		}

		if (!SDL_UpdateWindowSurface(window.Handle))
		{
			throw new InvalidOperationException($"SDL_UpdateWindowSurface failed: {SDL_GetError()}");
		}

		return drawn ? clip : null;
	}

#if DEBUG
	/// <summary>Saves the pixels of the last frame. For the debug hooks only.</summary>
	/// <param name="path">The PNG file to write.</param>
	/// <returns>True when a frame was saved.</returns>
	internal bool SaveFrame(string path)
	{
		if (_surface is null)
		{
			return false;
		}

		using var image = _surface.Snapshot();
		using var data = image.Encode(GfxEncodedImageFormat.Png, 100);
		using var file = File.Create(path);
		data.SaveTo(file);
		return true;
	}
#endif

	/// <inheritdoc />
	public void Dispose()
	{
		_surface?.Dispose();
		_surface = null;
		_ownPixels?.Dispose();
		_ownPixels = null;
	}

	private void EnsureSurface(SDL_Surface* sdlSurface)
	{
		if (_surface is not null
			&& _pixels == sdlSurface->pixels
			&& _width == sdlSurface->w
			&& _height == sdlSurface->h
			&& _pitch == sdlSurface->pitch)
		{
			return;
		}

		Dispose();

		_pixels = sdlSurface->pixels;
		_width = sdlSurface->w;
		_height = sdlSurface->h;
		_pitch = sdlSurface->pitch;

		// Both formats are B, G, R, (X or A) in memory; the window ignores the fourth byte.
		var direct = sdlSurface->format is SDL_PixelFormat.SDL_PIXELFORMAT_XRGB8888 or SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888;
		var info = new GfxImageInfo(_width, _height, GfxColorType.Bgra8888, GfxAlphaType.Premul);
		if (direct)
		{
			_surface = GfxSurface.Create(info, _pixels, _pitch);
		}
		else
		{
			_ownPixels = new GfxBitmap(info);
			_surface = GfxSurface.Create(info, _ownPixels.GetPixels(), _ownPixels.RowBytes);
		}

		if (_surface is null)
		{
			throw new InvalidOperationException($"Skia could not create a {_width} x {_height} surface on the window's pixels.");
		}

		Description = $"software, window surface {sdlSurface->format}{(direct ? "" : " (converted)")}";
		this.LogDebug()?.Debug($"Window surface: {_width} x {_height}, {sdlSurface->format}, pitch {_pitch}.");
	}
}
