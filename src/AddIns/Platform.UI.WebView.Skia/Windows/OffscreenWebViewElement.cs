using System;
using Windows.Foundation;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.UI.Graphics;
using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.WebView.Skia.Offscreen;

internal sealed class OffscreenWebViewElement(Compositor compositor) : FrameworkElement
{
    private GfxCanvasVisualBase? _canvas;
    private GfxImage? _frame;
    private readonly object _gate = new();

    private protected override ContainerVisual CreateElementVisual()
    {
        if (ApiExtensibility.CreateInstance<GfxCanvasVisualBaseFactory>(this, out var factory))
            return _canvas = factory.CreateInstance((canvas, area) => Paint((GfxCanvas)canvas, area), compositor);
        throw new InvalidOperationException("The offscreen WebView requires a Skia composition target.");
    }

    internal override bool IsViewHit() => true;

    internal void PresentFrame(GfxImage frame)
    {
        lock (_gate) { _frame?.Dispose(); _frame = frame; }
        _canvas?.Invalidate();
    }

    internal void ClearFrame()
    {
        lock (_gate) { _frame?.Dispose(); _frame = null; }
        _canvas?.Invalidate();
    }

    private void Paint(GfxCanvas canvas, Size area)
    {
        lock (_gate)
        {
            if (_frame is not null)
                canvas.DrawImage(_frame, new GfxRect(0, 0, (float)area.Width, (float)area.Height),
                    new GfxSamplingOptions(GfxFilterMode.Linear, GfxMipmapMode.None));
        }
    }
}
