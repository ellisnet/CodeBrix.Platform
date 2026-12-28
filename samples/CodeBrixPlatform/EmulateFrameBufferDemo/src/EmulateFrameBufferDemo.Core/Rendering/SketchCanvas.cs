using System;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Imaging.Drawing;
using CodeBrix.Platform.UI.Graphics;
using Windows.Foundation;

namespace EmulateFrameBufferDemo.Rendering;

/// <summary>
/// The drawing pane: shows a CodeBrix.Imaging.Drawing session through the
/// framework's <see cref="GfxCanvasElement"/>, which draws straight on the window.
/// </summary>
public sealed class SketchCanvas : GfxCanvasElement
{
    /// <summary>The drawing to show. Call Invalidate after changing it.</summary>
    public DrawingSession? Drawing { get; set; }

    /// <inheritdoc/>
    protected override void RenderOverride(GfxCanvas canvas, Size area)
    {
        if (Drawing is not { } drawing)
            return;

        // The canvas is in the page's units, but a session renders through a
        // bitmap of the size it is told, so tell it the size in screen pixels:
        // the strokes stay sharp on a scaled display.
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var info = new GfxImageInfo(
            Math.Max(1, (int) Math.Round(area.Width * scale)),
            Math.Max(1, (int) Math.Round(area.Height * scale)));

        canvas.Save();
        canvas.Scale((float) (1 / scale));
        // clearCanvas: false - this canvas is the window's own, and clearing it
        // would also wipe what is behind the pane.
        drawing.Render(canvas, info, clearCanvas: false);
        canvas.Restore();
    }
}
