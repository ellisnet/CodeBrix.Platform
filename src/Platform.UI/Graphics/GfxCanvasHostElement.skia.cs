#nullable enable

using System;
using CodeBrix.GraphicsCore.Skia;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// The element half of the Skia-canvas host seam (see <see cref="GfxCanvasHost"/>, which also says how an add-in's Core
/// assembly compiles these files): a <see cref="FrameworkElement"/> whose content is drawn with a
/// <see cref="GfxCanvas"/> by <see cref="OnPaint"/>. It owns its drawing surface (the platform's canvas visual, created
/// with the element), reports the paint area's size to every paint and the display scale through
/// <see cref="CanvasScale"/>, and repaints on <see cref="Invalidate"/>.
/// </summary>
/// <remarks>
/// It behaves as the public GfxCanvasElement does - the same visual, the same hit testing, the same "not supported"
/// check - for an add-in's Core assembly, which cannot derive from that one: it lives in the framework's Skia assembly.
/// </remarks>
internal abstract partial class GfxCanvasHostElement : FrameworkElement
{
	private GfxCanvasVisualBase? _canvasVisual;

	/// <summary>
	/// Creates the element.
	/// </summary>
	/// <exception cref="PlatformNotSupportedException">The platform registered no Skia canvas visual.</exception>
	protected GfxCanvasHostElement()
	{
		if (!GfxCanvasHost.IsSupported)
		{
			throw new PlatformNotSupportedException(
				$"This platform does not support {nameof(GfxCanvasHostElement)}: no {nameof(GfxCanvasVisualBaseFactory)} is registered.");
		}
	}

	private protected override ContainerVisual CreateElementVisual() =>
		_canvasVisual = GfxCanvasHost.CreateVisual(this, OnPaint);

	internal override bool IsViewHit() => true;

	/// <summary>
	/// The display scale the canvas is rasterized at (1.0 = 96 dpi). Paint code does not need it to draw - the canvas
	/// is already scaled, so one canvas unit is one device-independent pixel - only to pick pixel-exact detail.
	/// </summary>
	internal double CanvasScale => XamlRoot?.RasterizationScale ?? 1d;

	/// <summary>
	/// Requests a repaint: <see cref="OnPaint"/> runs again on the next frame.
	/// </summary>
	internal void Invalidate() => _canvasVisual?.Invalidate();

	/// <summary>
	/// Draws the element's content.
	/// </summary>
	/// <param name="canvas">The canvas, with the origin at the element's top-left corner, clipped to the element's size
	/// and scaled so that one canvas unit is one device-independent pixel.</param>
	/// <param name="area">The size of the area to draw, in device-independent pixels.</param>
	protected abstract void OnPaint(GfxCanvas canvas, Size area);
}
