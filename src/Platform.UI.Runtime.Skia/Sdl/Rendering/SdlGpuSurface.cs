using CodeBrix.GraphicsCore.WebGpu.Native;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Sdl3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The WebGPU surface of one SDL window: made from the window's native handles, configured at the window's pixel size, and
/// the source of the texture each frame is drawn into.
/// </summary>
/// <remarks>
/// The Windows (<c>HWND</c>) and macOS (<c>CAMetalLayer</c>) surfaces are written and compiled, but were not run yet.
/// </remarks>
internal sealed unsafe class SdlGpuSurface : IDisposable
{
	private readonly SdlWindow _window;
	private readonly SDLNativeWindowSystem _system;
	private readonly IntPtr _nativeSurface;
	private Surface _surface;
	private SdlSurfaceChoice _choice;
	private Device _device;
	private int _width;
	private int _height;

	private SdlGpuSurface(SdlWindow window, SDLNativeWindowSystem system, IntPtr nativeSurface, Surface surface)
	{
		_window = window;
		_system = system;
		_nativeSurface = nativeSurface;
		_surface = surface;
	}

	/// <summary>The WebGPU surface.</summary>
	internal Surface Handle => _surface;

	/// <summary>How the surface is configured, once <see cref="TryUse"/> succeeded.</summary>
	internal SdlSurfaceChoice Choice => _choice;

	/// <summary>
	/// Whether SDL gave the window another native surface since this one was made. On Wayland that happens when a window is
	/// hidden and shown again.
	/// </summary>
	internal bool IsStale
		=> _system == SDLNativeWindowSystem.Wayland && SDLNativeWindowHandles.FromWindow(_window.Handle).WaylandSurface != _nativeSurface;

	/// <summary>Makes the surface of a window.</summary>
	/// <param name="instance">The WebGPU instance.</param>
	/// <param name="window">The window.</param>
	/// <param name="reason">Why there is none, or null.</param>
	/// <returns>The surface, or null.</returns>
	internal static SdlGpuSurface? Create(Instance instance, SdlWindow window, out string? reason)
	{
		var handles = SDLNativeWindowHandles.FromWindow(window.Handle);
		if (!handles.IsAvailable)
		{
			reason = $"SDL has no native handles for a window of its '{handles.VideoDriver}' video driver";
			return null;
		}

		Surface surface;
		var nativeSurface = IntPtr.Zero;
		SurfaceDescriptor descriptor = default;
		switch (handles.System)
		{
			case SDLNativeWindowSystem.X11:
				var display = window.Host.Platform.GetX11SurfaceDisplay(window);
				if (display == IntPtr.Zero)
				{
					reason = "no second connection to the X server could be opened";
					return null;
				}

				var xlib = new SurfaceSourceXlibWindow { Display = (void*)display, Window = handles.X11Window };
				xlib.Chain.SType = SurfaceSourceXlibWindow.StructType;
				descriptor.NextInChain = &xlib.Chain;
				surface = WebGpu.InstanceCreateSurface(instance, &descriptor);
				break;

			case SDLNativeWindowSystem.Wayland:
				nativeSurface = handles.WaylandSurface;
				var wayland = new SurfaceSourceWaylandSurface { Display = (void*)handles.WaylandDisplay, Surface = (void*)handles.WaylandSurface };
				wayland.Chain.SType = SurfaceSourceWaylandSurface.StructType;
				descriptor.NextInChain = &wayland.Chain;
				surface = WebGpu.InstanceCreateSurface(instance, &descriptor);
				break;

			case SDLNativeWindowSystem.Windows:
				var hwnd = new SurfaceSourceWindowsHWND { Hinstance = (void*)handles.Win32Instance, Hwnd = (void*)handles.Win32Hwnd };
				hwnd.Chain.SType = SurfaceSourceWindowsHWND.StructType;
				descriptor.NextInChain = &hwnd.Chain;
				surface = WebGpu.InstanceCreateSurface(instance, &descriptor);
				break;

			case SDLNativeWindowSystem.Cocoa:
				nativeSurface = window.Host.Platform.GetMetalLayer(window);
				if (nativeSurface == IntPtr.Zero)
				{
					reason = "the window has no Metal layer";
					return null;
				}

				var layer = new SurfaceSourceMetalLayer { Layer = (void*)nativeSurface };
				layer.Chain.SType = SurfaceSourceMetalLayer.StructType;
				descriptor.NextInChain = &layer.Chain;
				surface = WebGpu.InstanceCreateSurface(instance, &descriptor);
				break;

			default:
				reason = $"no surface can be made for a window of SDL's '{handles.VideoDriver}' video driver";
				return null;
		}

		if (surface.IsNull)
		{
			reason = "wgpuInstanceCreateSurface returned null";
			ReleaseLayer(window, handles.System);
			return null;
		}

		reason = null;
		return new SdlGpuSurface(window, handles.System, nativeSurface, surface);
	}

	/// <summary>How a window's surface would be configured on an adapter.</summary>
	/// <param name="adapter">The adapter.</param>
	/// <param name="reason">Why the adapter cannot show the window, or null.</param>
	/// <returns>The configuration, or null.</returns>
	internal SdlSurfaceChoice? Ask(Adapter adapter, out string? reason)
	{
		SurfaceCapabilities capabilities = default;
		var status = WebGpu.SurfaceGetCapabilities(_surface, adapter, &capabilities);
		if (status != Status.Success)
		{
			reason = $"the surface's capabilities could not be read ({status})";
			return null;
		}

		var choice = SdlSurfaceChoice.Choose(
			new ReadOnlySpan<TextureFormat>(capabilities.Formats, (int)capabilities.FormatCount),
			new ReadOnlySpan<CompositeAlphaMode>(capabilities.AlphaModes, (int)capabilities.AlphaModeCount),
			new ReadOnlySpan<PresentMode>(capabilities.PresentModes, (int)capabilities.PresentModeCount),
			capabilities.Usages,
			_system == SDLNativeWindowSystem.Wayland);

#if DEBUG
		// To measure one present mode against another.
		if (choice is { } chosen && Enum.TryParse<PresentMode>(Environment.GetEnvironmentVariable("CODEBRIX_SDL_DEBUG_PRESENT"), ignoreCase: true, out var wanted)
			&& new ReadOnlySpan<PresentMode>(capabilities.PresentModes, (int)capabilities.PresentModeCount).Contains(wanted))
		{
			choice = chosen with { PresentMode = wanted };
		}
#endif

		if (choice is null)
		{
			reason = capabilities.FormatCount == 0
				? "it cannot present to the window"
				: $"the window offers no format Skia can draw into, only {string.Join(", ", new ReadOnlySpan<TextureFormat>(capabilities.Formats, (int)capabilities.FormatCount).ToArray())}";
		}
		else
		{
			reason = null;
			this.LogDebug()?.Debug($"Surface: formats {string.Join(", ", new ReadOnlySpan<TextureFormat>(capabilities.Formats, (int)capabilities.FormatCount).ToArray())}; present modes {string.Join(", ", new ReadOnlySpan<PresentMode>(capabilities.PresentModes, (int)capabilities.PresentModeCount).ToArray())}; alpha modes {string.Join(", ", new ReadOnlySpan<CompositeAlphaMode>(capabilities.AlphaModes, (int)capabilities.AlphaModeCount).ToArray())}; usages {capabilities.Usages}.");
		}

		WebGpu.SurfaceCapabilitiesFreeMembers(capabilities);
		return choice;
	}

	/// <summary>Prepares the surface for a device. It is configured when the first frame asks for a texture.</summary>
	/// <param name="adapter">The device's adapter.</param>
	/// <param name="device">The device.</param>
	/// <param name="reason">Why the device cannot show the window, or null.</param>
	/// <returns>True when it can.</returns>
	internal bool TryUse(Adapter adapter, Device device, out string? reason)
	{
		if (Ask(adapter, out reason) is not { } choice)
		{
			return false;
		}

		_choice = choice;
		_device = device;
		_width = _height = 0;
		return true;
	}

	/// <summary>
	/// The texture of the next frame, at the given size. It may wait for the screen. The caller presents it with
	/// <see cref="Present"/> and releases it.
	/// </summary>
	/// <param name="width">The window's width in pixels.</param>
	/// <param name="height">The window's height in pixels.</param>
	/// <param name="status">What the surface said.</param>
	/// <returns>The texture, or a null handle.</returns>
	internal Texture Acquire(int width, int height, out SurfaceGetCurrentTextureStatus status)
	{
		if (width != _width || height != _height)
		{
			Configure(width, height);
		}

		SurfaceTexture frame = default;
		WebGpu.SurfaceGetCurrentTexture(_surface, &frame);
		if (frame.Status == SurfaceGetCurrentTextureStatus.Outdated)
		{
			// The window changed under it.
			ReleaseTexture(frame.Texture);
			Configure(width, height);
			frame = default;
			WebGpu.SurfaceGetCurrentTexture(_surface, &frame);
		}

		status = frame.Status;
		if (status is SurfaceGetCurrentTextureStatus.SuccessOptimal or SurfaceGetCurrentTextureStatus.SuccessSuboptimal)
		{
			return frame.Texture;
		}

		ReleaseTexture(frame.Texture);
		return Texture.Null;
	}

	/// <summary>Shows the texture that was acquired last.</summary>
	/// <param name="status">What <see cref="Acquire"/> said about it.</param>
	/// <returns>True when it was handed to the windowing system.</returns>
	internal bool Present(SurfaceGetCurrentTextureStatus status)
	{
		var isPresented = WebGpu.SurfacePresent(_surface) == Status.Success;
		if (status == SurfaceGetCurrentTextureStatus.SuccessSuboptimal)
		{
			// Good enough for one frame; the next one gets textures that fit.
			_width = _height = 0;
		}

		return isPresented;
	}

	/// <inheritdoc />
	public void Dispose()
	{
		if (_surface.IsNull)
		{
			return;
		}

		if (!_device.IsNull)
		{
			WebGpu.SurfaceUnconfigure(_surface);
		}

		WebGpu.SurfaceRelease(_surface);
		_surface = Surface.Null;
		ReleaseLayer(_window, _system);
	}

	private static void ReleaseLayer(SdlWindow window, SDLNativeWindowSystem system)
	{
		if (system == SDLNativeWindowSystem.Cocoa)
		{
			window.Host.Platform.ReleaseMetalLayer(window);
		}
	}

	private static void ReleaseTexture(Texture texture)
	{
		if (!texture.IsNull)
		{
			WebGpu.TextureRelease(texture);
		}
	}

	private void Configure(int width, int height)
	{
		var configuration = new SurfaceConfiguration
		{
			Device = _device,
			Format = _choice.Format,
			Usage = _choice.Usage,
			Width = (uint)width,
			Height = (uint)height,
			AlphaMode = _choice.AlphaMode,
			PresentMode = _choice.PresentMode,
		};
		WebGpu.SurfaceConfigure(_surface, &configuration);
		_width = width;
		_height = height;
		this.LogDebug()?.Debug($"Window {(uint)_window.WindowId}: surface configured at {width} x {height}.");
	}
}
