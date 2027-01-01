================================================================================
AGENT-README: CodeBrix.Platform.VideoPlayer
A Guide for AI Coding Agents — CONSUMING the CodeBrix.Platform.VideoPlayer.ApacheLicenseForever NuGet package
================================================================================

OVERVIEW
========
Video playback for CodeBrix.Platform applications, delivered as one
XAML-declarable element. Plays AV1 video from WebM and Matroska containers and
from CodeBrix ".cbv" video files, with Ogg Vorbis or Opus sound. Target: .NET 10
or later. The public types, all in one namespace:

  VideoPlayer     A [Bindable] Panel that shows the picture: a file player with
                  Play/Pause/Stop/Seek, volume, muting, looping, a position that
                  two-way binds to a Slider for scrubbing, Stretch letterboxing,
                  an effect chain, drawable layers, and captions and chapters as
                  data.
  VideoPlayerFailedEventArgs
                  The payload of the MediaFailed event.
  VideoPlayerRenderPathChangedEventArgs
                  The payload of the RenderPathChanged event.

The transport surface is a superset of the AudioPlayer add-in's element - the
same members, plus IsMuted - so ONE scrubber markup drives either kind of
player.

There is no per-OS engine and nothing to apt install: the container readers, the
demultiplexer, the clock and the sound are fully managed, and the picture is
composed with Skia (CodeBrix.GraphicsCore). The add-in works on every head:
Linux (X11 and Wayland), Windows, macOS, the Linux frame buffer and PlayTest.

The picture is composed by GraphicsCoreVideoPresenter of the
CodeBrix.VideoPlayback.GraphicsCore package, which also defines the two drawing
seams (IVideoLayer, VideoComposingEventArgs).

TWO PACKAGES THE APPLICATION SUPPLIES (this add-in does not, and must not)
-------------------------------------------------------------------------
  AV1 decoding is BSD-2-Clause, and Opus is BSD-3-Clause; this package is
  Apache-2.0 and takes neither as a dependency. An application that plays video
  therefore references and registers them itself:

      CodeBrix.VideoPlayback.Dav1d.BsdLicenseForever   CodeBrixVideoPlaybackDav1d.Register()
      CodeBrix.Audio.Opus.BsdLicenseForever            CodeBrixAudioOpus.Register()

  The first is needed for every AV1 file — which is every file this family
  AUTHORS; no coded video decodes without it. The one thing that plays with
  neither package is an uncompressed (V_UNCOMPRESSED) track, whose decoder is
  built into the playback core: a test-clip and tooling format, enormous on
  disk, never something to ship. The second is needed only for a soundtrack
  encoded as Opus (Vorbis needs nothing). Both calls go in the application's
  start-up, once, before a source is opened; there is deliberately no module
  initializer doing it for you, because that works in a debug build and silently
  does not run in a trimmed publish.
  Until the calls are made, MediaFailed carries a message naming the package and
  the call.

CONSUMPTION PATTERN: the Lottie / AudioPlayer pattern — application code
references this add-in's own public types directly (there is no framework
contract control for video that this add-in extends):

    xmlns:video="using:CodeBrix.Platform.UI.VideoPlay"
    <video:VideoPlayer x:Name="Player"
                       Source="ms-appx:///Assets/video/clip.cbv"
                       Stretch="Uniform" />

Unlike the AudioPlayer element, this one IS visual: give it a place with a size
(a Grid cell, or Width/Height) or you will see nothing.

INSTALLATION
============
    dotnet add package CodeBrix.Platform.VideoPlayer.ApacheLicenseForever
    dotnet add package CodeBrix.VideoPlayback.Dav1d.BsdLicenseForever
    dotnet add package CodeBrix.Audio.Opus.BsdLicenseForever        (Opus sound only)

Reference them from the project that carries your framework package references
(the application's .Core project in the standard CodeBrix.Platform layout); the
XAML in the shared .UI project then resolves the video: namespace.

Dependencies of this package (flow in automatically, no separate install):
  CodeBrix.Platform.ApacheLicenseForever            the core framework
  CodeBrix.GraphicsCore.ApacheLicenseForever        Skia: the canvas and image
                                                    types of this package's API
  CodeBrix.VideoPlayback.MitLicenseForever          containers, demultiplexer,
                                                    clock, transport, captions,
                                                    chapters, the effect chain
                                                    and the colour-shader source
  CodeBrix.VideoPlayback.GraphicsCore.MitLicenseForever
                                                    the presenter that composes
                                                    the picture, and the drawing
                                                    seams for layers
  CodeBrix.Audio.MitLicenseForever                  audio output: the video's
                                                    sound plays through
                                                    CodeBrix.Audio and its
                                                    bundled desktop backend

That is the whole list. This package depends on CodeBrix.Audio for audio output;
nothing more is needed for sound. In particular there is no
CodeBrix.VideoPlayback.Skia - that package is the same presenter for hosts that
draw with SkiaSharp, which this family does not - and no other add-in.

<video:VideoPlayer Source="…"/> needs zero GPU wiring from the application: the
element uses the graphics device the running head draws its window with.

License: Apache-2.0. Requirements: none beyond the framework's own.

KEY NAMESPACES / USINGS
=======================
    xmlns:video="using:CodeBrix.Platform.UI.VideoPlay"      (XAML)
    using CodeBrix.Platform.UI.VideoPlay;                    (C#)

Every type this package defines lives in that one namespace. Several types on the
element's surface belong to the playback packages that flow in with it, and are
surfaced deliberately rather than wrapped, so nothing has to be converted:

    using CodeBrix.VideoPlayback.GraphicsCore.Composition;
                                                  // IVideoLayer, VideoComposingEventArgs
    using CodeBrix.VideoPlayback.Rendering;        // VideoRenderPath, VideoRenderBackend,
                                                  //   VideoCompositionContext
    using CodeBrix.VideoPlayback.Effects;          // IVideoFrameEffect, LutEffect
    using CodeBrix.VideoPlayback.Captions;         // CaptionTrack, CaptionCue
    using CodeBrix.VideoPlayback.Chapters;         // Chapter
    using CodeBrix.VideoPlayback.Playback;         // ChapterChangedEventArgs
    using CodeBrix.VideoPlayback.Sources;          // FileSourceMode
    using CodeBrix.VideoPlayback.Containers;       // MediaTrackInfo
    using CodeBrix.VideoPlayback.Presentation;     // VideoFramePresenterStatistics

Stretch is the XAML one (Microsoft.UI.Xaml.Media.Stretch), so it reads exactly as
it does on an Image.

CORE API REFERENCE
==================

VideoPlayer — the source
------------------------
  string Source
      A file path, a file:// URI, an http:// or https:// address, an
      ms-appx:///Assets/... application-asset URI, or an
      embedded://AssemblyName/Manifest.Resource.Name embedded resource. In the
      embedded form "." means the application's own assembly and "(assembly)"
      inside the resource name is replaced with the resolved assembly's name.
      Setting it opens the file — Duration is available the moment it returns —
      and, when AutoPlay is true, starts playback. Set "" to unload.

  void SetSourceStream(Stream stream)
      For bytes that are neither a file nor an embedded resource. The stream
      should be seekable (a forward-only one plays but cannot seek). Clears
      Source.

  FileSourceMode SourceMode        Streaming (default) | MemoryMapped | Preloaded
      How a LOCAL FILE is read. Preloaded reads the whole file into memory once,
      which is what makes a short clip loop with no disk access at all; it costs
      the file's size in memory, and the read happens while Source is being set.
      Ignored for streams and addresses. Read AT OPEN, so set it BEFORE Source.

  bool AutoPlay                    default false. Set true at run time while a
      source is open and not playing, it starts playback - a paused player
      included; false never stops one.

VideoPlayer — the transport (the AudioPlayer element's members, plus IsMuted)
-----------------------------------------------------------------------------
  TimeSpan Position         (two-way)   TimeSpan Duration          (read-only)
  double   PositionSeconds  (two-way)   double   DurationSeconds   (read-only)
  bool     IsPlaying        (read-only) double   Volume            0.0 .. 1.0
  bool     IsMuted                      bool     IsLooping
  TimeSpan PositionUpdateInterval       default 150 ms

  void Play()      void Pause()      void Stop()      void Seek(TimeSpan)

  Position/PositionSeconds are refreshed on the UI thread by a dispatcher timer
  while playing, and writing either one seeks — debounced, so a whole slider drag
  lands ONE seek when the thumb is released. Seek(TimeSpan) is immediate and not
  debounced. A seek while paused still puts the new frame on screen.

  events  MediaOpened, PlaybackEnded, MediaFailed

VideoPlayer — the picture
-------------------------
  Stretch Stretch                  None | Fill | Uniform (default) | UniformToFill
      Applied at paint time, so changing it costs a repaint and nothing else.
      Uniform letterboxes; UniformToFill covers and crops. The picture keeps the
      aspect ratio of its pixels, so a portrait recording is drawn portrait
      inside a landscape window with bars either side. A pixel aspect ratio in
      the file (anamorphic video) is not applied: such a picture looks squeezed,
      and Fill in an element of the right shape corrects it.

  GfxImage? CapturePresentedFrame()
      An independent copy of the picture on screen — the COMPOSED frame, with the
      effect chain and every layer already in it — which the CALLER owns and must
      dispose. Null before the first frame. Call it on the UI thread: on the
      graphics path it waits for the device to read the picture back. This is the
      screenshot hook, and the way a headless verification proves pixels flowed.

  VideoFramePresenterStatistics FrameStatistics   (read-only)
      Posted / Presented / Superseded / Late / Dropped frame counters.

VideoPlayer — the render path
-----------------------------
  VideoRenderPath RenderPath       GpuAuto (default) | GpuNoFallback | Cpu
      What this player wants, and what to do when the graphics device cannot be
      had. GpuAuto takes the graphics device wherever the head draws its window
      with one and quietly falls back to the processor where it does not, when
      the device is lost, and for a single video the device cannot compose (a
      picture larger than its largest texture, for example) — no exception, no
      user-facing error. The next video is offered to the device again.
      GpuNoFallback fails with a message instead of degrading, for an application
      whose picture is meaningless without its effect chain. Cpu forces the
      processor path even where a graphics device exists.

      MUST BE SET BEFORE A SOURCE IS OPENED. Changing it while a source is open
      throws InvalidOperationException; close the source (Source = "") first.

  bool ComposeOffThread            default true
      Who composes the picture on the graphics path. True: a thread of the
      player's own. False: the UI thread, inside the window's paint, as part of
      the window's own recording. See WHERE THE PICTURE IS COMPOSED for when to
      pick which.
      Set it whenever you like, also while a video plays or is paused: it takes
      effect at the next paint, no frame is lost, and a paused video keeps its
      picture. No effect where the processor path runs.

  bool AllowEffectsOnCpu           default false
      True to apply the effect chain on the processor path too, at the cost of a
      table lookup per pixel of every frame. Left false, a configured chain stays
      configured but is not applied when the processor path is running.

  VideoRenderBackend ActiveRenderPath   (read-only)   Gpu | Cpu
  bool               EffectsActive      (read-only)
  event RenderPathChanged
      What is ACTUALLY running, and whether the chain is actually being applied.
      Bind a status line to these rather than assuming what RenderPath got you.

VideoPlayer — effects and composition
-------------------------------------
  ObservableCollection<IVideoFrameEffect> Effects
      The ordered chain applied to the picture — colour lookup tables first and
      foremost (LutEffect.FromCubeFile(path, percent)). However many are in the
      chain they are composed into ONE resultant table and cost a single lookup
      per pixel. The collection belongs to the element and keeps its identity for
      the element's whole life, so a binding to it never goes stale.
      A change reaches the screen straight away whether playback is running or
      not: while playing the next frame is composed through the new chain, and
      while PAUSED the element composes the frame already on screen again. No
      seek and no Play is needed to see a grade you just dialled in. The same is
      true of Layers and of AllowEffectsOnCpu.

  ObservableCollection<IVideoLayer> Layers
  event EventHandler<VideoComposingEventArgs> Composing
      Drawn OVER the video, INSIDE the composition, in VIDEO coordinates — so
      what they draw is part of the picture and CapturePresentedFrame() captures
      it. Subtitles, a heads-up display, annotation, a webcam picture-in-picture.
      Use Composing for a one-off; write an IVideoLayer for anything reusable.

VideoPlayer — captions and chapters (data only)
-----------------------------------------------
  IReadOnlyList<CaptionTrack> CaptionTracks     (read-only)
  CaptionTrack? SelectedCaptionTrack            null = off
  bool ShowForcedCaptions                       default true
  IReadOnlyList<CaptionCue> ActiveCues          (read-only)
  event EventHandler CaptionCuesChanged

  IReadOnlyList<Chapter> Chapters               (read-only)
  Chapter? CurrentChapter                       (read-only)
  event EventHandler<ChapterChangedEventArgs> ChapterChanged
  void SeekToChapter(int index)
  bool NextChapter()      bool PreviousChapter()

  IReadOnlyList<MediaTrackInfo> Tracks          (read-only)

  Captions are DATA: the player says which cues are current and the application
  decides how — and whether — to draw them. An IVideoLayer is the natural place.

VideoPlayer — teardown
----------------------
  void Close()
      Stops playback and releases everything the player owns: the decode threads,
      the soundtrack, the composition surface and the graphics resources. The
      element cannot play again afterwards.

      CALL IT WHEN THE PAGE IS LEFT FOR GOOD. Leaving the visual tree only
      releases the graphics resources and pauses playback, because the element
      may come back: re-entering the tree brings the picture back. The open
      video, its decode threads and its buffers stay, and for a 720p clip they
      can take 30 MB or more. Close() gives them back at once:

          protected override void OnNavigatedFrom(NavigationEventArgs e)
          {
              base.OnNavigatedFrom(e);
              Player.Close();
          }

      Do not do this on a page that is kept and shown again (its
      NavigationCacheMode is Enabled or Required): set Source = "" there, which
      closes the video and leaves the element usable. Do not call Close() from
      Unloaded either, when the element can be moved or shown again.

      Without Close() nothing is lost for ever: when nobody holds the element any
      more, the garbage collector takes it, and the video is closed then. But the
      collector decides when, and it does not see how much memory the decoder
      has, so several players can pile up first.

      The name is Close rather than Shutdown because the framework's UIElement
      already has an internal Shutdown that nothing may hide.

FORMATS AND CONTAINERS
======================
  Video      AV1 ("av01"), 8/10/12-bit, 4:2:0 / 4:2:2 / 4:4:4, through the
             separately-registered Dav1d package; and uncompressed video
             (V_UNCOMPRESSED), which the playback core decodes itself with no
             package at all — a test and tooling format, enormous on disk.
             There is no H.264/HEVC and no MP4: that is the point of this
             family — nothing royalty-bearing and nothing LGPL/GPL in a shipped
             application.
  Sound      Ogg Vorbis (built in) and Opus (register CodeBrix.Audio.Opus).
  Containers WebM and Matroska (.webm, .mkv), and CodeBrix ".cbv" video in both
             its flavours: the WebM-profile one (which any browser also opens)
             and the bespoke one.
  Captions   WebVTT / SRT text tracks, carried as data.
  Chapters   Flat, single-edition, with per-language titles.

WHAT DECIDES WHICH RENDER PATH RUNS
===================================
On the graphics path the three colour planes are uploaded as textures, exactly as
the decoder wrote them, and ONE shader does the colour conversion and the whole
effect chain in a single pass at full precision. On the processor path the core's
vector converter turns the frame into BGRA pixels. Neither is a degraded version
of the other: the processor path is the right answer on a machine with no usable
graphics device — the frame-buffer head, for instance.

The graphics device is the head's own, the one it draws the window with; the
picture is drawn inside the window's paint and never leaves the device. A
head that draws in software (the frame-buffer head, the PlayTest head, a
windowed head on its software renderer) has none, and the processor path runs.
One informational log line says which is in use and why. The element looks for
the device on the first frame after it is loaded, and follows it from then on: a
head that loses its device sends a GpuAuto player to the processor, and brings
it back when it has a new one.

On the graphics path layers and the Composing event run inside the window's
paint, on the UI thread: draw, and leave XAML alone there.

Video of 10 and 12 bits a sample needs no special device feature: each plane goes
up as a texture of two 8-bit channels, and the shader joins the two bytes of a
sample. It is never uploaded as a 16-bit texture.

The graphics resources go when the element LEAVES THE VISUAL TREE, not when it
is disposed, and are made again when it comes back.

WHERE THE PICTURE IS COMPOSED (ComposeOffThread)
================================================
Only on the graphics path. The picture is the same either way, and so are the
fallback to the processor, GpuNoFallback's failures and ActiveRenderPath.

  true (default)  A thread of the player's own copies the planes to the device and
                  records the shader. The window's paint only draws the finished
                  picture, so a video costs the UI thread little, whatever its
                  size.
  false           The UI thread does that work inside the window's paint, with the
                  recorder the window itself is drawn with. No second thread, and
                  no recording or submission of the player's own.

WHICH ONE. Leave it true: it takes the most work off the UI thread, which is the
thread that has everything else to do. That is why it is the default. Set it to
false when the UI thread has time to spare and you would rather have the device
done with each frame a little earlier, or have no further thread; and for a player
that has a layer or a Composing handler most of the time (see below).

The larger the video, the more work composing off the thread takes off the UI
thread. Its price: the device is done with a frame a little later, and a few more
pictures can be replaced before they are shown.

WHEN THE SETTING HAS NO EFFECT. Where the processor path runs: a head that draws
in software, RenderPath = Cpu, a video the device could not compose.

LAYERS AND Composing run on the UI thread, so while a player has one the whole
picture is composed there, with either value. True then takes nothing off the UI
thread; false still saves the player a recording and a submission a frame. Remove
the last layer and handler, and true composes off the thread again.

COMPLETE EXAMPLES
=================

1. The smallest thing that plays a video
----------------------------------------
App.xaml.cs, once at start-up:

    using CodeBrix.VideoPlayback.Dav1d;
    using CodeBrix.Audio.Opus;

    public App()
    {
        CodeBrixVideoPlaybackDav1d.Register();   // AV1 - needed for every coded file
        CodeBrixAudioOpus.Register();            // only for Opus soundtracks
        InitializeComponent();
    }

MainPage.xaml:

    <Page xmlns:video="using:CodeBrix.Platform.UI.VideoPlay" ...>
        <Grid>
            <video:VideoPlayer Source="ms-appx:///Assets/video/clip.cbv"
                               AutoPlay="True" Stretch="Uniform" />
        </Grid>
    </Page>

2. Transport, scrubber and a duration readout — the AudioPlayer markup
----------------------------------------------------------------------
    <Grid RowDefinitions="*,Auto,Auto">
        <video:VideoPlayer x:Name="Player" Grid.Row="0"
                           Source="ms-appx:///Assets/video/clip.webm"
                           MediaFailed="Player_MediaFailed" />

        <StackPanel Grid.Row="1" Orientation="Horizontal" Spacing="8">
            <TextBlock Text="{Binding Position, ElementName=Player}" Width="80" />
            <Slider Width="420"
                    Maximum="{Binding DurationSeconds, ElementName=Player}"
                    Value="{Binding PositionSeconds, ElementName=Player, Mode=TwoWay}"
                    StepFrequency="0.1" />
            <TextBlock Text="{Binding Duration, ElementName=Player}" Width="80" />
        </StackPanel>

        <StackPanel Grid.Row="2" Orientation="Horizontal" Spacing="8">
            <Button Content="Play"  Click="Play_Click" />
            <Button Content="Pause" Click="Pause_Click" />
            <Button Content="Stop"  Click="Stop_Click" />
            <ToggleSwitch OnContent="Looping" OffContent="Loop"
                          IsOn="{Binding IsLooping, ElementName=Player, Mode=TwoWay}" />
            <TextBlock Text="{Binding ActiveRenderPath, ElementName=Player}"
                       VerticalAlignment="Center" />
        </StackPanel>
    </Grid>

3. A colour grade, and proving it is running
--------------------------------------------
    using CodeBrix.VideoPlayback.Effects;

    // Before Play, or while paused: the chain is composed once, not per frame.
    Player.Effects.Add(LutEffect.FromCubeFile(lutPath, applyAtPercent: 40));

    Player.RenderPathChanged += (_, e) =>
        Status.Text = e.EffectsActive
            ? $"grading on the {e.ActiveRenderPath} path"
            : $"running on the {e.ActiveRenderPath} path - the grade is not applied";

  EffectsActive is false, deliberately, when the processor path is running and
  AllowEffectsOnCpu was left false. Say so in the interface rather than quietly
  costing every pixel a table lookup.

4. Demanding the graphics device
--------------------------------
    // Before any Source is set.
    Player.RenderPath = VideoRenderPath.GpuNoFallback;
    Player.MediaFailed += (_, e) => Status.Text = e.Message;   // says why, plainly

5. A short clip looping out of memory
-------------------------------------
    Player.SourceMode = FileSourceMode.Preloaded;   // BEFORE Source
    Player.IsLooping = true;
    Player.Source = "ms-appx:///Assets/video/logo_sting.cbv";
    Player.Play();

6. Drawing on the picture
-------------------------
    Player.Composing += (_, e) =>
    {
        // e.Canvas is the composition surface; its coordinates are the VIDEO's, and
        // e.Context carries the video rect, the timestamp, the frame number, the
        // running backend and whether effects are active.
        using var paint = new GfxPaint { Color = GfxColors.White, IsAntialias = true };
        e.Canvas.DrawCircle(e.Context.VideoRect.MidX, e.Context.VideoRect.MidY, 24, paint);
    };

7. A screenshot of what is on screen
------------------------------------
    using GfxImage? shot = Player.CapturePresentedFrame();
    if (shot is not null)
    {
        using GfxData png = shot.Encode(GfxEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, png.ToArray());
    }

MINIMUM VIABLE PROJECT
======================
  MyApp.Core.csproj
      <PackageReference Include="CodeBrix.Platform.VideoPlayer.ApacheLicenseForever" Version="…" />
      <PackageReference Include="CodeBrix.VideoPlayback.Dav1d.BsdLicenseForever"     Version="…" />
      <PackageReference Include="CodeBrix.Audio.Opus.BsdLicenseForever"              Version="…" />
      <Content Include="..\assets\clip.cbv" Link="Assets\video\clip.cbv"
               CopyToOutputDirectory="PreserveNewest" />

  App.xaml.cs        CodeBrixVideoPlaybackDav1d.Register(); CodeBrixAudioOpus.Register();
  MainPage.xaml      xmlns:video + one <video:VideoPlayer/> in a Grid cell

  That is the whole integration. No head project changes, no native prerequisite,
  no GPU wiring.

PERFORMANCE TIPS
================
  - Leave ComposeOffThread true. A layer or a Composing handler moves the
    composing back to the UI thread; XAML above the player does not.
  - Let the graphics path have the effect chain. A LUT there is one texture
    sample per pixel; the same chain under AllowEffectsOnCpu is a table lookup
    per pixel on the processor, every frame.
  - Preloaded is for SHORT clips. A feature-length file read into memory is
    exactly as expensive as it sounds; Streaming is the default for a reason.
  - Set PositionUpdateInterval no finer than a scrubber can show. 150 ms is
    already 6-7 layout passes a second.
  - While the element is being resized, and for half a second after the last size
    change, new frames ask for no repaint of their own; the picture is drawn when
    the resize itself repaints. That is deliberate: a backlog of full-size draws
    is what makes a resize go chunky and then catch up. Nothing to configure;
    just do not be surprised by it.
  - A repaint (overlap, theme change, resize) costs drawing only. It never asks
    the decoder for anything.

COMMON PITFALLS TO AVOID
========================
  - Forgetting CodeBrixVideoPlaybackDav1d.Register(). No AV1 file plays without
    it — and every file this family authors is AV1 — so it is the single most
    likely reason a first attempt shows a black rectangle. An uncompressed test
    clip DOES play without it, which is exactly how a missing registration can
    hide until the first real file. Handle MediaFailed while developing: its
    message names the package and the call.
  - Setting RenderPath after Source. It throws, on purpose — the path is chosen
    once, before anything is opened. Set it first.
  - Setting SourceMode after Source. It does not throw; it simply has no effect
    until the NEXT open, because the mode is read when the file is opened.
  - Giving the element no size. It is a visual element: in a StackPanel with no
    Height it is measured to nothing and shows nothing. Put it in a Grid cell, or
    give it Width/Height.
  - Adding children to it. It is a Panel because it hosts its own picture
    surface; put an overlay in a Grid cell above it, or draw inside the picture
    with Layers / Composing.
  - Leaving a page without Close(). The video stays open, with its threads and
    its memory, until the garbage collector finds the element. Call Close() when
    the page is left for good (see VideoPlayer — teardown).
  - Disposing what the element's properties hand you. CapturePresentedFrame()
    returns an image the CALLER owns and must dispose; everything else the element
    exposes belongs to the element.
  - Assuming ActiveRenderPath == Gpu because RenderPath == GpuAuto. GpuAuto is
    permission, not a promise. Read ActiveRenderPath.
  - Naming IVideoLayer or VideoComposingEventArgs without
    "using CodeBrix.VideoPlayback.GraphicsCore.Composition;": they are the
    presenter package's types, not this namespace's (CS0246).
  - Expecting an Effects change to be applied on the PROCESSOR path. It is not,
    unless AllowEffectsOnCpu is true — that is deliberate and silent, and
    EffectsActive is what says which is happening. (A change while paused DOES
    reach the screen; the element recomposes the frame it is holding.)
  - Expecting captions to appear on screen. They are data. Drawing them is the
    application's, through an IVideoLayer.

WHAT THIS PACKAGE DOES NOT DO
=============================
  - No MP4/ISOBMFF, no H.264/HEVC/AAC. By design; see FORMATS.
  - No hardware (GPU/VA-API) video DECODING. The graphics device is used for
    colour conversion, grading and compositing, not for decoding.
  - No playback rate other than 1.0, no HDR tone-mapping, no rotation metadata
    for foreign files, no DRM.
  - No caption RENDERING, no built-in transport chrome. Both are the
    application's; the element gives it everything it needs.
  - No playlist or queue: one source per element. Chain PlaybackEnded, or declare
    several elements.
  - No streaming protocol beyond plain HTTP(S) progressive/range.
  - It does not decode AV1 or Opus itself; those arrive as the two packages the
    application registers. Uncompressed video is the one codec the playback core
    decodes on its own.

WORKING EXAMPLES ON GITHUB
==========================
  https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/VideoPlayerDemo
      The reference application for this package, with a head for every platform.
      Its main page declares one VideoPlayer, plays sample clips in the three
      container flavours, switches the render path, and shows ActiveRenderPath /
      EffectsActive and the chapters live. Start with
      VideoPlayerDemo.UI/Views/MainPage.xaml and its code-behind.
  https://github.com/ellisnet/CodeBrix.Platform/tree/main/src/AddIns/Platform.UI.VideoPlayer
      The add-in's own source (VideoPlayer.desktop.cs and the Internal/ folder), fully
      XML-documented.

QUICK REFERENCE CARD
====================
namespace CodeBrix.Platform.UI.VideoPlay
xmlns:video="using:CodeBrix.Platform.UI.VideoPlay"

[Bindable] sealed class VideoPlayer : Panel
    string   Source                     TimeSpan Duration          (ro)
    FileSourceMode SourceMode           double   DurationSeconds   (ro)
    bool     AutoPlay                   bool     IsPlaying         (ro)
    TimeSpan Position          (2-way)  double   Volume            0..1
    double   PositionSeconds   (2-way)  bool     IsMuted
    bool     IsLooping                  TimeSpan PositionUpdateInterval
    Stretch  Stretch                    VideoRenderPath RenderPath  (before Source!)
    bool     AllowEffectsOnCpu          VideoRenderBackend ActiveRenderPath (ro)
                                        bool     EffectsActive     (ro)
    ObservableCollection<IVideoFrameEffect> Effects
    ObservableCollection<IVideoLayer>       Layers
    CaptionTrack? SelectedCaptionTrack   bool ShowForcedCaptions
    IReadOnlyList<CaptionTrack> CaptionTracks   (ro)
    IReadOnlyList<CaptionCue>   ActiveCues      (ro)
    IReadOnlyList<Chapter>      Chapters        (ro)
    Chapter? CurrentChapter                     (ro)
    IReadOnlyList<MediaTrackInfo> Tracks        (ro)
    VideoFramePresenterStatistics FrameStatistics (ro)
    void Play();  void Pause();  void Stop();  void Seek(TimeSpan position);
    void SetSourceStream(Stream stream);        void Close();
    void SeekToChapter(int index);  bool NextChapter();  bool PreviousChapter();
    GfxImage? CapturePresentedFrame();          // caller owns it
    event EventHandler MediaOpened;             event EventHandler PlaybackEnded;
    event EventHandler<VideoPlayerFailedEventArgs> MediaFailed;
    event EventHandler<VideoPlayerRenderPathChangedEventArgs> RenderPathChanged;
    event EventHandler CaptionCuesChanged;
    event EventHandler<ChapterChangedEventArgs> ChapterChanged;
    event EventHandler<VideoComposingEventArgs> Composing;

sealed class VideoPlayerFailedEventArgs : EventArgs
    string Message { get; }     Exception? Error { get; }

sealed class VideoPlayerRenderPathChangedEventArgs : EventArgs
    VideoRenderBackend ActiveRenderPath { get; }    bool EffectsActive { get; }

Source forms: path | file:// | http(s):// | ms-appx:///Assets/x
              | embedded://Asm/Res.Name ("." = app assembly; "(assembly)"
              placeholder) | Stream

The application registers the two optional codecs, once, at start-up:
    CodeBrix.VideoPlayback.Dav1d.BsdLicenseForever → CodeBrixVideoPlaybackDav1d.Register()
    CodeBrix.Audio.Opus.BsdLicenseForever          → CodeBrixAudioOpus.Register()
