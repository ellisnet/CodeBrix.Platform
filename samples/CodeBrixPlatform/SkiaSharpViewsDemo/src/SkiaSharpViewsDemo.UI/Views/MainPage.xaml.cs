using System;
using System.Diagnostics;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using SkiaSharp.Views.Windows;
using SkiaSharpViewsDemo.Drawing;

namespace SkiaSharpViewsDemo.Views;

public sealed partial class MainPage : Page
{
    private readonly ShapesDrawing _shapes;
    private readonly OrbitDrawing _orbit = new();
    private readonly SketchDrawing _sketch = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _clock = new();

    public MainPage()
    {
        //Before InitializeComponent: a canvas can ask for a paint as soon as it exists.
        _shapes = new ShapesDrawing(Path.Combine(AppContext.BaseDirectory,
            "CodeBrix.Platform.Fonts.Roboto", "Fonts", "Roboto.ttf"));

        InitializeComponent();

        _timer.Tick += (_, _) => AdvanceAnimation();
        Loaded += (_, _) => StartAnimation();
        Unloaded += (_, _) => StopAnimation();
    }

    private void OnShapesPaintSurface(object sender, SKPaintSurfaceEventArgs e) =>
        _shapes.Draw(e.Surface.Canvas, e.Info.Width, e.Info.Height);

    private void OnOrbitPaintSurface(object sender, SKPaintSurfaceEventArgs e) =>
        _orbit.Draw(e.Surface.Canvas, e.Info.Width, e.Info.Height);

    private void OnSketchPaintSurface(object sender, SKPaintSurfaceEventArgs e) =>
        _sketch.Draw(e.Surface.Canvas);

    private void OnAnimationClick(object sender, RoutedEventArgs e)
    {
        if (_timer.IsEnabled)
        {
            StopAnimation();
        }
        else
        {
            StartAnimation();
        }
    }

    private void StartAnimation()
    {
        _clock.Restart();
        _timer.Start();
        AnimationButton.Content = "Pause";
    }

    private void StopAnimation()
    {
        _timer.Stop();
        AnimationButton.Content = "Run";
    }

    private void AdvanceAnimation()
    {
        _orbit.Advance(_clock.Elapsed);
        _clock.Restart();

        //Paints now: Invalidate() raises PaintSurface before it returns.
        OrbitCanvas.Invalidate();
        AnimationText.Text = $"Animation driven by Invalidate(): frame {_orbit.FrameCount}";
    }

    private void OnClearClick(object sender, RoutedEventArgs e)
    {
        _sketch.Clear();
        SketchCanvas.Invalidate();
        PointerText.Text = "Press and drag below to draw";
    }

    private void OnSketchPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _sketch.Begin(e.GetCurrentPoint(SketchCanvas).Position.ToSKPoint());
        SketchCanvas.CapturePointer(e.Pointer);
        ShowSketch(e);
    }

    private void OnSketchPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_sketch.IsDrawing)
        {
            _sketch.MoveTo(e.GetCurrentPoint(SketchCanvas).Position.ToSKPoint());
            ShowSketch(e);
        }
    }

    private void OnSketchPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _sketch.End();
        SketchCanvas.ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    private void OnSketchPointerCaptureLost(object sender, PointerRoutedEventArgs e) => _sketch.End();

    private void ShowSketch(PointerRoutedEventArgs e)
    {
        SketchCanvas.Invalidate();
        var position = e.GetCurrentPoint(SketchCanvas).Position;
        PointerText.Text = $"Pointer at {position.X:0}, {position.Y:0}";
        e.Handled = true;
    }
}
