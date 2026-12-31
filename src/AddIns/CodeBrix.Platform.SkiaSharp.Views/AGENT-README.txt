================================================================================
AGENT-README: CodeBrix.Platform.SkiaSharp.Views
A Guide for AI Coding Agents — CONSUMING the
CodeBrix.Platform.SkiaSharp.Views.MitLicenseForever NuGet package
================================================================================

OVERVIEW
========
CodeBrix.Platform.SkiaSharp.Views is for ONE situation: an application that
must use SkiaSharp (its own drawing code, or a library that takes SkiaSharp
types) inside a CodeBrix.Platform application (.NET 10 or later).
CodeBrix.Platform itself does not use SkiaSharp. It draws with
CodeBrix.GraphicsCore, whose GfxCanvas, GfxPaint, ... are other types than
SkiaSharp's SKCanvas, SKPaint, ..., and no other CodeBrix.Platform package
depends on this one.

If your code does not need SkiaSharp, do not reference this package. Draw
with CodeBrix.GraphicsCore through the framework's own GfxCanvasElement
(namespace CodeBrix.Platform.UI.Graphics, in the core package): it draws
straight on the compositor's canvas and is the direct, GPU-capable route.

The package carries the SkiaSharp XAML view types in the same namespace
(SkiaSharp.Views.Windows) and with the same members as SkiaSharp's own WinUI
views, so code and control libraries written against those types compile
unchanged:

    SKXamlCanvas               a Canvas that raises PaintSurface with a CPU
                               SKSurface. SkiaSharp draws, on the CPU, into
                               the memory of a WriteableBitmap, and the
                               framework is handed that memory to present.
    SKPaintSurfaceEventArgs    Surface / Info / RawInfo for that event.
    UWPExtensions              Point/Rect/Size/Color <-> SKPoint/SKRect/SKSize/
                               SKColor conversion extension methods.

There is no GPU surface in this package: SkiaSharp's swap-chain and OpenGL
views are not part of it.

Provenance: vendored from the SkiaSharp repository's views source (MIT;
portions copyright Microsoft Corporation). Keep using the upstream namespace
SkiaSharp.Views.Windows — that is the point of the package. Do NOT also
reference SkiaSharp's own SkiaSharp.Views.WinUI (or any other
SkiaSharp.Views.* XAML view package): the type names would collide.

VERSIONING RULE (durable): this package is versioned to track the SkiaSharp
release it vendors, NOT the CodeBrix.Platform family version. The SkiaSharp
native packages your application adds (see INSTALLATION) must be the same
release as the SkiaSharp this package brings.

INSTALLATION
============
Package id:   CodeBrix.Platform.SkiaSharp.Views.MitLicenseForever
License:      MIT

    dotnet add package CodeBrix.Platform.SkiaSharp.Views.MitLicenseForever

Reference it in the .Core (shared UI) project. NuGet dependencies (resolved
automatically): SkiaSharp and CodeBrix.Platform.ApacheLicenseForever (the
core framework).

SKIASHARP'S NATIVE LIBRARIES ARE YOUR APPLICATION'S JOB. This package depends
on the SkiaSharp package and on none of its native packages, and the
CodeBrix.Platform head packages bring CodeBrix.GraphicsCore's natives, not
SkiaSharp's:

    Linux      add SkiaSharp.NativeAssets.Linux to the head project, at the
               version of SkiaSharp this package depends on
    Windows    nothing to add: the SkiaSharp package carries these natives
    macOS      nothing to add: the SkiaSharp package carries these natives

Without them the first SKXamlCanvas that paints throws
DllNotFoundException / TypeInitializationException for libSkiaSharp. The two
Skia libraries (libSkiaSharp for this package, GraphicsCore's for the
framework) are loaded side by side in one process; that is supported.

Requirements: any CodeBrix.Platform head. Two net10.0 assemblies
(CodeBrix.Platform.SkiaSharp.Views.Core.dll, the element API, and
CodeBrix.Platform.SkiaSharp.Views.dll, the canvas's Skia surface).

KEY NAMESPACES / USINGS
=======================
    using SkiaSharp.Views.Windows;        // SKXamlCanvas, SKPaintSurfaceEventArgs,
                                          // UWPExtensions
    using SkiaSharp;                      // SKCanvas, SKPaint, SKSurface, SKImageInfo, ...
The framework's own drawing types (GfxCanvas, GfxPaint, ... of
CodeBrix.GraphicsCore.Skia) have other names, so one file can import both; the
two sets of types are not interchangeable.
XAML:
    xmlns:skia="using:SkiaSharp.Views.Windows"
    <skia:SKXamlCanvas x:Name="Canvas" PaintSurface="OnPaintSurface" />

CORE API REFERENCE
==================

SKXamlCanvas
------------
    namespace SkiaSharp.Views.Windows;

    public partial class SKXamlCanvas : Canvas
    {
        public SKXamlCanvas();
        public event EventHandler<SKPaintSurfaceEventArgs> PaintSurface;
        protected virtual void OnPaintSurface(SKPaintSurfaceEventArgs e);
        public new void Invalidate();
        public SKSize CanvasSize { get; }        // size of the last painted surface
        public bool IgnorePixelScaling { get; set; }
        public double Dpi { get; }               // display scale factor (logical DPI / 96)
    }

How it paints: Invalidate() IS the paint. On the UI thread it synchronously
creates, when the size changed, a WriteableBitmap of (ActualWidth x Dpi) by
(ActualHeight x Dpi) physical pixels, BGRA8888 premultiplied, and an SKSurface
over that bitmap's own memory; resets the canvas state (RestoreToCount(1) and
ResetMatrix); raises PaintSurface; flushes; and tells the framework that the
bitmap changed. The bitmap is the element's Background (an ImageBrush,
top-left aligned, Stretch = Fill). There is no staging buffer and no copy in
this package; the framework takes the pixels from the bitmap as memory when it
composites. Everything is CPU drawing. Called from another thread,
Invalidate() marshals itself to the UI thread. The element invalidates itself
on Loaded, SizeChanged, display-DPI change and Visibility change. While
Visibility is Collapsed nothing is painted; while the element is smaller than
one whole pixel nothing is painted and CanvasSize becomes empty.

Nothing else repaints it: after any state change call Invalidate(). The
surface is NOT cleared between paints (the same buffer is reused), so start
each handler with canvas.Clear(...) unless you intend to accumulate.

IgnorePixelScaling and the two sizes:

    IgnorePixelScaling == false (default)
        e.Info.Width/Height  = PHYSICAL pixels (ActualWidth x Dpi, ...)
        canvas matrix        = identity: you draw in physical pixels
        CanvasSize           = physical pixels
        -> a 100-DIP-wide element on a 200 % display yields a 200-px-wide
           canvas; multiply pointer positions (DIPs) by Dpi before use.

    IgnorePixelScaling == true
        e.Info.Width/Height  = DIPs (ActualWidth, ActualHeight, truncated)
        canvas matrix        = pre-scaled by Dpi: draw in DIPs, output stays
                               crisp at the physical resolution
        CanvasSize           = DIPs
        -> pointer positions can be used directly.

    e.RawInfo is ALWAYS the physical pixel buffer (its size, and
    Bgra8888 / Premul). Setting IgnorePixelScaling calls Invalidate() itself.

Because it derives from Canvas, ordinary XAML children may be placed inside
it and are drawn above the painted background.

SKPaintSurfaceEventArgs
-----------------------
    public class SKPaintSurfaceEventArgs : EventArgs
    {
        public SKPaintSurfaceEventArgs(SKSurface surface, SKImageInfo info);
        public SKPaintSurfaceEventArgs(SKSurface surface, SKImageInfo info, SKImageInfo rawInfo);
        public SKSurface Surface { get; }     // draw on Surface.Canvas
        public SKImageInfo Info { get; }      // user-visible size (see IgnorePixelScaling)
        public SKImageInfo RawInfo { get; }   // the actual pixel buffer
    }

UWPExtensions (conversion helpers)
----------------------------------
    namespace SkiaSharp.Views.Windows;

    public static class UWPExtensions
    {
        public static SKPoint ToSKPoint(this Windows.Foundation.Point point);
        public static Windows.Foundation.Point ToPoint(this SKPoint point);
        public static SKRect ToSKRect(this Windows.Foundation.Rect rect);
        public static Windows.Foundation.Rect ToRect(this SKRect rect);
        public static SKSize ToSKSize(this Windows.Foundation.Size size);
        public static Windows.Foundation.Size ToSize(this SKSize size);
        public static SKColor ToSKColor(this Windows.UI.Color color);
        public static Windows.UI.Color ToColor(this SKColor color);
    }

The class is named UWPExtensions (not WindowsExtensions) in this build. The
upstream WriteableBitmap <-> SKBitmap / SKImage / SKPixmap helpers
(ToWriteableBitmap, ToSKBitmap, ToSKImage, ToSKPixmap) are NOT compiled into
this package — see WHAT THIS PACKAGE DOES NOT DO.

WHEN TO USE WHICH SURFACE
=========================
    GfxCanvasElement (core package, CodeBrix.Platform.UI.Graphics)
        The default choice. Subclass + RenderOverride; draws with
        CodeBrix.GraphicsCore directly into the compositor's frame — no
        bitmap, no copy, always in DIPs, on the GPU when the head renders on
        the GPU.
    SKXamlCanvas (this package)
        Only for code that must use SkiaSharp: ported SkiaSharp drawing code,
        and libraries that take SkiaSharp types. CPU drawing into a bitmap.
    GLCanvasElement (CodeBrix.Platform.Graphics3DGL.ApacheLicenseForever)
        Raw OpenGL 3.0+.

COMPLETE EXAMPLES
=================

1. Paint on demand (XAML + code-behind)
---------------------------------------
MainPage.xaml:

    <Page x:Class="MyApp.Views.MainPage"
          xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
          xmlns:skia="using:SkiaSharp.Views.Windows">
        <Grid RowSpacing="8" Padding="12">
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto" />
                <RowDefinition Height="*" />
            </Grid.RowDefinitions>
            <Button Content="Shuffle" Click="OnShuffle" />
            <skia:SKXamlCanvas x:Name="Chart" Grid.Row="1" MinHeight="160"
                               PaintSurface="OnChartPaintSurface" />
        </Grid>
    </Page>

MainPage.xaml.cs:

    using System;
    using Microsoft.UI.Xaml;
    using Microsoft.UI.Xaml.Controls;
    using SkiaSharp;
    using SkiaSharp.Views.Windows;

    namespace MyApp.Views;

    public sealed partial class MainPage : Page
    {
        private readonly float[] _values = { 0.3f, 0.8f, 0.5f, 0.9f, 0.2f, 0.6f };
        private readonly SKPaint _bar = new() { Color = SKColors.SteelBlue, IsAntialias = true };
        private readonly Random _random = new();

        public MainPage() => InitializeComponent();

        private void OnChartPaintSurface(object sender, SKPaintSurfaceEventArgs e)
        {
            var canvas = e.Surface.Canvas;
            var w = e.Info.Width;             // physical pixels (IgnorePixelScaling is false)
            var h = e.Info.Height;

            canvas.Clear(SKColors.White);     // the buffer is reused: always clear
            var slot = w / (float)_values.Length;
            for (var i = 0; i < _values.Length; i++)
            {
                var barHeight = _values[i] * (h - 10);
                canvas.DrawRect(i * slot + slot * 0.15f, h - barHeight,
                                slot * 0.7f, barHeight, _bar);
            }
        }

        private void OnShuffle(object sender, RoutedEventArgs e)
        {
            for (var i = 0; i < _values.Length; i++)
                _values[i] = (float)_random.NextDouble();
            Chart.Invalidate();               // nothing repaints until you ask
        }
    }

2. Drawing in DIPs with pointer input (IgnorePixelScaling = true)
-----------------------------------------------------------------
    <skia:SKXamlCanvas x:Name="Sketch" IgnorePixelScaling="True"
                       PaintSurface="OnSketchPaintSurface"
                       PointerPressed="OnSketchPointerPressed"
                       PointerMoved="OnSketchPointerMoved"
                       PointerReleased="OnSketchPointerReleased" />

    private readonly SKPathBuilder _stroke = new();
    private readonly SKPaint _ink = new()
    {
        Color = SKColors.Black, StrokeWidth = 3, Style = SKPaintStyle.Stroke,
        IsAntialias = true, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round
    };
    private bool _drawing;

    private void OnSketchPaintSurface(object sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;        // already scaled by Dpi: DIP coordinates
        canvas.Clear(SKColors.White);
        using var path = _stroke.Snapshot();
        canvas.DrawPath(path, _ink);
    }

    private void OnSketchPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(Sketch).Position;   // DIPs — usable as-is
        _stroke.MoveTo((float)p.X, (float)p.Y);
        _drawing = true;
        Sketch.CapturePointer(e.Pointer);
        Sketch.Invalidate();
        e.Handled = true;
    }

    private void OnSketchPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_drawing) return;
        var p = e.GetCurrentPoint(Sketch).Position;
        _stroke.LineTo((float)p.X, (float)p.Y);
        Sketch.Invalidate();
    }

    private void OnSketchPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _drawing = false;
        Sketch.ReleasePointerCapture(e.Pointer);
    }

3. Physical-pixel drawing (default) with converted pointer positions
--------------------------------------------------------------------
    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var p = e.GetCurrentPoint(Canvas).Position;          // DIPs
        var scale = (float)Canvas.Dpi;                        // e.g. 2.0 at 200 %
        _hit = new SKPoint((float)p.X * scale, (float)p.Y * scale);   // now pixels
        Canvas.Invalidate();
    }
    // In PaintSurface, e.Info is in pixels, e.RawInfo == e.Info, canvas matrix identity.

4. Conversions
--------------
    using SkiaSharp.Views.Windows;    // brings the extension methods into scope

    SKRect r = new Windows.Foundation.Rect(10, 20, 100, 50).ToSKRect();
    SKColor accent = ((SolidColorBrush)Resources["AccentBrush"]).Color.ToSKColor();
    Windows.Foundation.Point p = new SKPoint(3, 4).ToPoint();

MINIMUM VIABLE PROJECT
======================
.Core csproj additions:

    <ItemGroup>
      <PackageReference Include="CodeBrix.Platform.ApacheLicenseForever" />
      <PackageReference Include="CodeBrix.Platform.SkiaSharp.Views.MitLicenseForever" />
    </ItemGroup>

Every Linux head csproj, at the version of the SkiaSharp package this one
depends on (see INSTALLATION):

    <ItemGroup>
      <PackageReference Include="SkiaSharp.NativeAssets.Linux" />
    </ItemGroup>

Then the MainPage.xaml/.cs from example 1. See the core package's AGENT-README
for the head/bootstrap scaffold.

PERFORMANCE TIPS
================
  - Each Invalidate() paints synchronously on the UI thread, on the CPU, and
    the framework then takes a copy of the whole bitmap to composite it; cost
    scales with element area times Dpi squared. Keep canvases as small as the
    design allows.
  - The surface and event args are cached between paints; do not dispose
    e.Surface or keep references to it after the handler returns.
  - Cache SKPaint / SKPath / SKFont / SKTextBlob / SKImage in fields; never
    allocate them inside PaintSurface.
  - Invalidate() only when state changed; for animation drive it from a
    DispatcherQueueTimer or at the end of your handler (each call paints
    one frame).
  - Ported code that expects SKGLView performance will not get it here:
    SKXamlCanvas is CPU Skia. Move heavy drawing to GfxCanvasElement.

COMMON PITFALLS TO AVOID
========================
  - Declaring SkiaSharp's swap-chain panel in a ported page: this package has
    no such type. Use SKXamlCanvas, or GfxCanvasElement for drawing on the GPU.
  - Forgetting SkiaSharp.NativeAssets.Linux in a Linux head: the application
    starts, and the first SKXamlCanvas that paints throws because
    libSkiaSharp is not there.
  - Passing a SkiaSharp object to a CodeBrix.Platform API (or the reverse):
    the framework's Skia types are CodeBrix.GraphicsCore's. Hand over pixels.
  - Forgetting canvas.Clear(): the pixel buffer is reused, so old frames
    remain under the new drawing.
  - Mixing DIPs and pixels: by default e.Info is PHYSICAL pixels while
    pointer positions are DIPs. Either set IgnorePixelScaling = true
    (example 2) or multiply by Dpi (example 3). Do both and everything is
    double-scaled.
  - Assuming e.Info == e.RawInfo: with IgnorePixelScaling they differ (Info
    in DIPs, RawInfo in pixels). Use RawInfo when you need the buffer size.
  - Expecting automatic repaints: apart from load/resize/DPI/visibility
    changes, only Invalidate() paints.
  - Zero-size element: with no bounded size the canvas never paints and
    CanvasSize stays empty. Give it a star row or Height/MinHeight.
  - Calling Invalidate() in a tight loop from a background thread: each call
    is marshalled to the UI thread and paints a full frame; coalesce them.
  - Also referencing SkiaSharp.Views.WinUI (or another SkiaSharp views
    package): duplicate SkiaSharp.Views.Windows types, CS0433.
  - Looking for WindowsExtensions: the helper class here is UWPExtensions
    (same methods for Point/Rect/Size/Color; no bitmap helpers).

WHAT THIS PACKAGE DOES NOT DO
=============================
  - It does not provide a GPU surface: SkiaSharp draws on the CPU here.
  - It does not include the upstream WriteableBitmap conversion helpers
    (ToWriteableBitmap, ToSKBitmap, ToSKImage, ToSKPixmap). To show Skia
    output in an Image, paint it in an SKXamlCanvas, or read the SKImage's
    pixels into a WriteableBitmap's PixelBuffer yourself.
  - It does not contain SkiaSharp itself (SKCanvas, SKPaint, ...); that is
    the SkiaSharp package, pulled in as a dependency. SkiaSharp's Linux
    natives are not pulled in (see INSTALLATION).
  - It does not offer a render loop, vsync, or background-thread painting.
  - It has nothing to do with the Lottie, Svg, TextLayout, PlotterView,
    AdvancedTextEdit or TerminalView add-ins: they draw with
    CodeBrix.GraphicsCore and do not use this package.

HOW THIS PACKAGE IS VERIFIED
===========================
  src/AddIns/CodeBrix.Platform.SkiaSharp.Views.Tests is this add-in's unit-test
  suite, registered in the Tests folder of all three solutions. It runs with no
  application head: it constructs an SKXamlCanvas, lays it out, invalidates it,
  and reads the presented pixels back out of the WriteableBitmap the control
  paints into, so the whole paint-and-present path is measured, not just the
  API shape. It also pins the managed/native SkiaSharp agreement, the tie
  between this add-in's version and the SkiaSharp it vendors, the conversions in
  UWPExtensions, the control at a scaled display, and SkiaSharp and
  CodeBrix.GraphicsCore working side by side in one process.

  Run it after any change to the vendored sources or to the SkiaSharp version:

      dotnet test --project src/AddIns/CodeBrix.Platform.SkiaSharp.Views.Tests/CodeBrix.Platform.SkiaSharp.Views.Tests.csproj -c Release

  What it cannot cover without a head: Loaded/Unloaded (never raised outside a
  visual tree), a live DPI change from the system, and the on-screen present of
  the ImageBrush through the compositor. The last is covered by the UIReqs pair
  src/UIReqs/Platform.UI.AddIn.SkiaSharpViews (+ .Portrait), whose scenarios
  look at the composited frame.

WORKING EXAMPLES ON GITHUB
==========================
  https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/SkiaSharpViewsDemo
      The sample for this package: SkiaSharp shapes, text and an image in one
      SKXamlCanvas, an animation driven by Invalidate(), and a canvas that
      follows the pointer (IgnorePixelScaling = true). Its Linux head projects
      show the SkiaSharp.NativeAssets.Linux reference a consumer must add.

QUICK REFERENCE CARD
====================
    Package:    CodeBrix.Platform.SkiaSharp.Views.MitLicenseForever  (.Core)
                version follows the vendored SkiaSharp release
    Natives:    SkiaSharp.NativeAssets.Linux in every Linux head (Windows and
                macOS natives come with SkiaSharp)
    Namespace:  SkiaSharp.Views.Windows        XAML: xmlns:skia="using:SkiaSharp.Views.Windows"

    SKXamlCanvas : Canvas                       <skia:SKXamlCanvas PaintSurface="..."/>
      PaintSurface (SKPaintSurfaceEventArgs)    e.Surface.Canvas, e.Info, e.RawInfo
      Invalidate()                              paints NOW on the UI thread (marshals if needed)
      IgnorePixelScaling                        false: pixels (default) / true: DIPs, pre-scaled
      Dpi                                       scale factor;  CanvasSize: last painted size
      Always canvas.Clear() first; buffer is reused. CPU drawing.
    UWPExtensions                               ToSKPoint/ToPoint, ToSKRect/ToRect,
                                                ToSKSize/ToSize, ToSKColor/ToColor
    Not SkiaSharp?  GfxCanvasElement (CodeBrix.Platform.UI.Graphics, core package)
