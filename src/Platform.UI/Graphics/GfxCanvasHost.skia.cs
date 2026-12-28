#nullable enable

using System;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Extensibility;
using Microsoft.UI.Composition;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// The Skia-canvas host seam: the GfxCanvas-typed paint callback that <see cref="GfxCanvasElement"/> and the drawing
/// add-ins build on, over the framework's Skia-agnostic canvas visual.
/// </summary>
/// <remarks>
/// <para>
/// The framework's Core assembly carries <see cref="GfxCanvasVisualBase"/>, a composition visual whose content is drawn
/// by a render callback that receives the platform's drawing canvas as an <see cref="object"/>, and the contract
/// <see cref="GfxCanvasVisualBaseFactory"/> that a platform registers to create it. The framework's Core never
/// references a Skia library, so it cannot type that canvas; this class is the one place that does. On
/// CodeBrix.Platform the factory is registered by the framework's Skia assembly (GfxCanvasVisualFactory), whose visual
/// clips to the visual's size, applies the accumulated opacity and hands its paint callback the renderer's own
/// GfxCanvas, already scaled to the rasterization scale.
/// </para>
/// <para>
/// ONE source, compiled more than once: into the framework's Skia assembly, and link-compiled (internal in each) into
/// the Core assemblies of the add-ins that need it - Svg and Lottie - because an add-in's Core must not reference the
/// framework's Skia assembly. The shared text engine is arranged the same way. Such an assembly needs the
/// InternalsVisibleTo grants of the framework's UI and Composition Core assemblies.
/// </para>
/// </remarks>
internal static class GfxCanvasHost
{
	/// <summary>
	/// Whether the platform can host a Skia canvas: true when it registered a <see cref="GfxCanvasVisualBaseFactory"/>.
	/// </summary>
	internal static bool IsSupported => ApiExtensibility.IsRegistered<GfxCanvasVisualBaseFactory>();

	/// <summary>
	/// Wraps a GfxCanvas-typed paint method as the platform's render callback, which receives the canvas as an
	/// <see cref="object"/>. Allocates once, when it is called; the returned callback allocates nothing per paint.
	/// </summary>
	/// <param name="paint">Draws the content: the canvas, and the size of the area to draw in device-independent pixels.</param>
	/// <returns>The callback to give to the platform.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="paint"/> is null.</exception>
	internal static Action<object, Size> ToPlatformCallback(Action<GfxCanvas, Size> paint)
	{
		ArgumentNullException.ThrowIfNull(paint);

		return (canvas, area) => paint((GfxCanvas)canvas, area);
	}

	/// <summary>
	/// Creates the visual that paints with <paramref name="paint"/>, through the platform's registered
	/// <see cref="GfxCanvasVisualBaseFactory"/>. Call it from an element's <c>CreateElementVisual</c> override, once per
	/// element, and keep the visual to invalidate it.
	/// </summary>
	/// <param name="owner">The element the visual belongs to.</param>
	/// <param name="paint">Draws the content: the canvas, already clipped to the visual's size and scaled to the
	/// rasterization scale, and the size of the area to draw in device-independent pixels.</param>
	/// <returns>The visual; its <see cref="GfxCanvasVisualBase.Invalidate"/> requests a repaint.</returns>
	/// <exception cref="InvalidOperationException">No <see cref="GfxCanvasVisualBaseFactory"/> is registered.</exception>
	internal static GfxCanvasVisualBase CreateVisual(object owner, Action<GfxCanvas, Size> paint)
	{
		if (ApiExtensibility.CreateInstance<GfxCanvasVisualBaseFactory>(owner, out var factory))
		{
			return factory.CreateInstance(ToPlatformCallback(paint), Compositor.GetSharedCompositor());
		}

		throw new InvalidOperationException($"Failed to create an instance of {nameof(GfxCanvasVisualBase)}");
	}
}
