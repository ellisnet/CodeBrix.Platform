using System;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Graphics;
using CodeBrix.Platform.UI.Lottie.Contracts;
using Microsoft.UI.Xaml;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.Lottie.Desktop;

/// <summary>
/// The Skia platform's canvas supply for Lottie animations: the framework's <see cref="GfxCanvasElement"/>, whose
/// canvas visual the framework's Skia renderer composites, clipped to the element and scaled to the rasterization scale.
/// </summary>
internal sealed class LottieCanvasDesktopPlatform : ILottieCanvasPlatform
{
	/// <inheritdoc />
	public UIElement CreateRenderSurface(Action<object, Size> render) => new LottieGfxCanvasElement(render);

	/// <inheritdoc />
	public void Invalidate(UIElement renderSurface) => ((GfxCanvasElement)renderSurface).Invalidate();

	//was previously: LottieVisualSourceBase.LottieSKCanvasElement (LottieVisualSource.Skottie.cs, __CODEBRIX_DESKTOP__ only), which
	//called the source's OnRenderOverride directly; the source now hands its render callback over.
	private sealed partial class LottieGfxCanvasElement(Action<object, Size> render) : GfxCanvasElement
	{
		protected override void RenderOverride(GfxCanvas canvas, Size area) => render(canvas, area);
	}
}
