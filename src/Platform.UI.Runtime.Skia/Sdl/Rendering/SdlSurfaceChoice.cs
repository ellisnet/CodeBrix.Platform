using CodeBrix.GraphicsCore.Skia;
using CodeBrix.GraphicsCore.WebGpu.Native;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// How a window's WebGPU surface is configured, chosen from what the adapter offers for it. A pure rule, so it can be
/// tested without a GPU.
/// </summary>
/// <param name="Format">The texture format. Never an sRGB one: Skia cannot draw into those.</param>
/// <param name="ColorType">Skia's name for the format.</param>
/// <param name="AlphaMode">How the window is blended with what is behind it.</param>
/// <param name="PresentMode">How frames reach the screen.</param>
/// <param name="Usage">What the window's textures can be used for.</param>
internal readonly record struct SdlSurfaceChoice(TextureFormat Format, GfxColorType ColorType, CompositeAlphaMode AlphaMode, PresentMode PresentMode, TextureUsage Usage)
{
	/// <summary>
	/// Whether effects that read what is already drawn (a backdrop filter, <c>AcrylicBrush</c>) and a read-back work on the
	/// window's textures.
	/// </summary>
	internal bool CanBeRead => (Usage & TextureUsage.CopySrc) != 0;

	/// <summary>Chooses a configuration.</summary>
	/// <param name="formats">The formats offered.</param>
	/// <param name="alphaModes">The alpha modes offered.</param>
	/// <param name="presentModes">The present modes offered.</param>
	/// <param name="usages">The texture usages offered.</param>
	/// <param name="isWayland">Whether the window is on Wayland.</param>
	/// <returns>The configuration, or null when Skia cannot draw into any of the formats.</returns>
	internal static SdlSurfaceChoice? Choose(
		ReadOnlySpan<TextureFormat> formats,
		ReadOnlySpan<CompositeAlphaMode> alphaModes,
		ReadOnlySpan<PresentMode> presentModes,
		TextureUsage usages,
		bool isWayland)
	{
		GfxColorType colorType;
		TextureFormat format;
		if (formats.Contains(TextureFormat.BGRA8Unorm))
		{
			(format, colorType) = (TextureFormat.BGRA8Unorm, GfxColorType.Bgra8888);
		}
		else if (formats.Contains(TextureFormat.RGBA8Unorm))
		{
			(format, colorType) = (TextureFormat.RGBA8Unorm, GfxColorType.Rgba8888);
		}
		else
		{
			return null;
		}

		// Fifo is vsync, and every surface has it. On Wayland it can wait for ever for a window nobody sees (another
		// workspace), and the application with it; Mailbox never waits, and the host paces the frames anyway.
		var presentMode = isWayland && presentModes.Contains(PresentMode.Mailbox) ? PresentMode.Mailbox : PresentMode.Fifo;

		return new SdlSurfaceChoice(
			format,
			colorType,
			alphaModes.Contains(CompositeAlphaMode.Opaque) ? CompositeAlphaMode.Opaque : CompositeAlphaMode.Auto,
			presentMode,
			TextureUsage.RenderAttachment | (usages & (TextureUsage.CopySrc | TextureUsage.TextureBinding)));
	}
}
