using System;
using System.IO;
using SkiaSharp;

namespace SkiaSharpViewsDemo.Drawing;

/// <summary>
/// A still picture drawn with SkiaSharp: filled and stroked shapes, a gradient, text and a decoded image. Every
/// SkiaSharp object is created once and reused, as a paint handler should.
/// </summary>
public sealed class ShapesDrawing : IDisposable
{
    private readonly SKPaint _fill = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 4 };
    private readonly SKPaint _text = new() { IsAntialias = true, Color = new SKColor(0x20, 0x2A, 0x38) };
    private readonly SKTypeface _typeface;
    private readonly SKFont _titleFont;
    private readonly SKFont _smallFont;
    private readonly SKImage _icon;
    private readonly SKPath _star = CreateStar(5, 1f, 0.45f);

    /// <summary>Loads the typeface and decodes the image.</summary>
    /// <param name="fontPath">The .ttf file to draw text with.</param>
    public ShapesDrawing(string fontPath)
    {
        _typeface = SKTypeface.FromFile(fontPath)
            ?? throw new FileNotFoundException("The bundled font could not be loaded.", fontPath);
        _titleFont = new SKFont(_typeface, 30);
        _smallFont = new SKFont(_typeface, 14);

        using var stream = typeof(ShapesDrawing).Assembly.GetManifestResourceStream("SkiaSharpViewsDemo.Icon.png")
            ?? throw new InvalidOperationException("The sample's image is not embedded in the assembly.");
        using var data = SKData.Create(stream);
        _icon = SKImage.FromEncodedData(data);
    }

    /// <summary>Draws the picture into a surface of the given size.</summary>
    /// <param name="canvas">The canvas to draw on.</param>
    /// <param name="width">The surface's width, in the canvas's own units.</param>
    /// <param name="height">The surface's height, in the canvas's own units.</param>
    public void Draw(SKCanvas canvas, float width, float height)
    {
        ArgumentNullException.ThrowIfNull(canvas);

        // The pixel buffer is reused between paints: always clear.
        canvas.Clear(SKColors.White);

        // Laid out on a fixed 460 x 280 board that is scaled to fit.
        var scale = Math.Min(width / 460f, height / 280f);
        canvas.Translate((width - (460f * scale)) / 2f, (height - (280f * scale)) / 2f);
        canvas.Scale(scale);

        canvas.DrawText("Drawn with SkiaSharp", 20, 42, SKTextAlign.Left, _titleFont, _text);
        canvas.DrawText("libSkiaSharp " + SkiaSharpVersion.Native, 20, 64, SKTextAlign.Left, _smallFont, _text);

        using (var gradient = SKShader.CreateLinearGradient(new SKPoint(20, 90), new SKPoint(160, 190),
            [SKColors.SteelBlue, SKColors.MediumOrchid], SKShaderTileMode.Clamp))
        {
            _fill.Shader = gradient;
            _fill.Color = SKColors.White;
            canvas.DrawRoundRect(SKRect.Create(20, 90, 140, 100), 18, 18, _fill);
            _fill.Shader = null;
        }

        _stroke.Color = SKColors.DarkOrange;
        canvas.DrawCircle(230, 140, 48, _stroke);

        // Half transparent over the circle.
        _fill.Color = SKColors.SeaGreen.WithAlpha(0x80);
        canvas.DrawRect(SKRect.Create(230, 140, 70, 60), _fill);

        canvas.Save();
        canvas.Translate(90, 235);
        canvas.Scale(32);
        _fill.Color = SKColors.Goldenrod;
        canvas.DrawPath(_star, _fill);
        canvas.Restore();

        canvas.DrawImage(_icon, SKRect.Create(320, 90, 120, 120), new SKSamplingOptions(SKCubicResampler.Mitchell));
        canvas.DrawText("shapes, text and an image", 150, 240, SKTextAlign.Left, _smallFont, _text);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _star.Dispose();
        _icon.Dispose();
        _smallFont.Dispose();
        _titleFont.Dispose();
        _typeface.Dispose();
        _text.Dispose();
        _stroke.Dispose();
        _fill.Dispose();
    }

    private static SKPath CreateStar(int points, float outer, float inner)
    {
        using var builder = new SKPathBuilder();
        for (var i = 0; i < points * 2; i++)
        {
            var radius = i % 2 == 0 ? outer : inner;
            var angle = (MathF.PI * i / points) - (MathF.PI / 2f);
            var point = new SKPoint(radius * MathF.Cos(angle), radius * MathF.Sin(angle));
            if (i == 0)
            {
                builder.MoveTo(point);
            }
            else
            {
                builder.LineTo(point);
            }
        }

        builder.Close();
        return builder.Detach();
    }
}
