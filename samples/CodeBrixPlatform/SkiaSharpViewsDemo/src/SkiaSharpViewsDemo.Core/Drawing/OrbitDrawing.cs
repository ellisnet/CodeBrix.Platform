using System;
using SkiaSharp;

namespace SkiaSharpViewsDemo.Drawing;

/// <summary>
/// An animation: dots orbiting a centre, one step per <see cref="Advance"/>. It draws the state it is in; the page
/// advances it and invalidates its canvas, because nothing repaints an SKXamlCanvas by itself.
/// </summary>
public sealed class OrbitDrawing : IDisposable
{
    private const int DotCount = 12;

    private readonly SKPaint _dot = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    private readonly SKPaint _ring = new()
    {
        IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = new SKColor(0x40, 0x50, 0x68),
    };

    private float _angle;

    /// <summary>How many frames have been drawn.</summary>
    public int FrameCount { get; private set; }

    /// <summary>Moves the dots on.</summary>
    /// <param name="elapsed">The time since the last step.</param>
    public void Advance(TimeSpan elapsed) =>
        _angle = (_angle + (float)(elapsed.TotalSeconds * MathF.PI * 0.5)) % MathF.Tau;

    /// <summary>Draws the current state into a surface of the given size.</summary>
    /// <param name="canvas">The canvas to draw on.</param>
    /// <param name="width">The surface's width, in the canvas's own units.</param>
    /// <param name="height">The surface's height, in the canvas's own units.</param>
    public void Draw(SKCanvas canvas, float width, float height)
    {
        ArgumentNullException.ThrowIfNull(canvas);

        FrameCount++;
        canvas.Clear(new SKColor(0x18, 0x20, 0x2C));

        var orbit = Math.Min(width, height) * 0.36f;
        var center = new SKPoint(width / 2f, height / 2f);
        canvas.DrawCircle(center, orbit, _ring);

        for (var i = 0; i < DotCount; i++)
        {
            var angle = _angle + (MathF.Tau * i / DotCount);
            var wobble = orbit * (1f + (0.12f * MathF.Sin((_angle * 3f) + i)));
            _dot.Color = SKColor.FromHsl(360f * i / DotCount, 80, 60);
            canvas.DrawCircle(center.X + (wobble * MathF.Cos(angle)), center.Y + (wobble * MathF.Sin(angle)),
                orbit * 0.09f, _dot);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _ring.Dispose();
        _dot.Dispose();
    }
}
