using System;
using System.Collections.Generic;
using SkiaSharp;

namespace SkiaSharpViewsDemo.Drawing;

/// <summary>A free-hand sketch: strokes collected from pointer positions, plus a mark where the pointer is.</summary>
public sealed class SketchDrawing : IDisposable
{
    private readonly List<List<SKPoint>> _strokes = [];
    private readonly SKPaint _ink = new()
    {
        IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 4, Color = SKColors.MidnightBlue,
        StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
    };
    private readonly SKPaint _mark = new()
    {
        IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2, Color = SKColors.Crimson,
    };

    private SKPoint? _pointer;

    /// <summary>Whether a stroke is being drawn.</summary>
    public bool IsDrawing { get; private set; }

    /// <summary>Starts a stroke.</summary>
    /// <param name="position">Where the pointer was pressed.</param>
    public void Begin(SKPoint position)
    {
        _strokes.Add([position]);
        _pointer = position;
        IsDrawing = true;
    }

    /// <summary>Continues the current stroke.</summary>
    /// <param name="position">Where the pointer is now.</param>
    public void MoveTo(SKPoint position)
    {
        if (IsDrawing)
        {
            _strokes[^1].Add(position);
            _pointer = position;
        }
    }

    /// <summary>Ends the current stroke.</summary>
    public void End() => IsDrawing = false;

    /// <summary>Removes every stroke.</summary>
    public void Clear()
    {
        _strokes.Clear();
        _pointer = null;
        IsDrawing = false;
    }

    /// <summary>Draws the sketch.</summary>
    /// <param name="canvas">The canvas to draw on.</param>
    public void Draw(SKCanvas canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);

        // Left clear on purpose: the element behind the canvas shows through.
        canvas.Clear(SKColors.Transparent);

        foreach (var stroke in _strokes)
        {
            for (var i = 1; i < stroke.Count; i++)
            {
                canvas.DrawLine(stroke[i - 1], stroke[i], _ink);
            }
        }

        if (_pointer is { } pointer)
        {
            canvas.DrawCircle(pointer, 12, _mark);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _mark.Dispose();
        _ink.Dispose();
    }
}
