================================================================================
AGENT-README: WebGpuRenderView (CodeBrix.Platform)
A Guide for AI Coding Agents — the WebGPU element of the CodeBrix.Platform.ApacheLicenseForever NuGet package
================================================================================

OVERVIEW
========
This guide belongs to AGENT-README.txt, the guide to the framework, and ships
beside it.

WebGpuRenderView is WebGPU rendering inside a CodeBrix.Platform page, delivered
as one XAML-declarable element. It is part of the framework package and needs no
add-in. (The framework's element for drawing with Skia is GfxCanvasElement: see
CUSTOM SKIA DRAWING in AGENT-README.txt.) Put it in a Grid cell, then either
handle its Render event or give it an IWebGpuRenderer, and record WebGPU
commands - CodeBrix.GraphicsCore's raw WebGPU API - into the frame it hands you.
Target: .NET 10 or later. Live on every desktop head (Linux desktop and
FrameBuffer, Windows, macOS) and under the PlayTest head.

The public types, all in one namespace (CodeBrix.Platform.UI.Graphics):

  WebGpuRenderView    A [Bindable] FrameworkElement that owns a WebGPU device,
                      renders frames into a texture the size of the element and
                      shows them. It is also an IWebGpuDeviceSource and an
                      IWebGpuTextureTarget (CodeBrix.GraphicsCore's sharing
                      contracts), and it hands itself to native modules.
  IWebGpuRenderer     The class-shaped alternative to the view's events.
  WebGpuFrame         One open frame: the command encoder, the texture, its
                      size and format, the frame number and the timing.
  WebGpuFrameDriver   Continuous (default), PagePaced, OnDemand, Manual.
  WebGpuRenderPath    None, Readback, DirectVulkan, DirectMetal, DirectSurface,
                      DirectD3D12.
  WebGpuDeviceInfo    What the view's device is: adapter, backend, the features
                      and limits the device was created with, and the ones its
                      adapter offers.
  WebGpuRenderViewHandoff
                      The view as a native module sees it (C-compatible).
  WebGpuValidationException
                      What EndFrame throws when WebGPU rejects a frame's commands.
  WebGpuDeviceReadyEventArgs, WebGpuRenderEventArgs, WebGpuOverlayEventArgs,
  WebGpuDeviceLostEventArgs, WebGpuRenderPathChangedEventArgs
                      The event payloads.

Android: the same element exists in CodeBrix.Android - the same
WebGpuRenderView with the same API, so renderers written in C# move between the
two unchanged. Two things are different there. Native modules cannot draw in the
view: the hand-off methods exist, but begin_frame always returns NULL. And the
view draws on the GPU device of the app's canvases by default, without an opt-in
(see RENDER PATHS). That package's own AGENT-README has the Android specifics.

The view never wraps WebGPU: pipelines, buffers, shaders and passes are the
binding in CodeBrix.GraphicsCore.WebGpu.Native, exactly as in C. Read
CodeBrix.GraphicsCore's AGENT-README (inside its package) for the API itself, its
async pattern, its errors and what is not there. A higher layer is optional: the
Graphics add-in, CodeBrix.Platform.Graphics.ApacheLicenseForever, brings
CodeBrix.GraphicsCore.Graphics3D (models, lights, skies), which composes with the
view through the sharing contracts (see SHARING THE DEVICE), and helpers over it:
a scene of models and a base class for a renderer of your own.


INSTALLATION
============
WebGpuRenderView needs nothing beyond the framework package,
CodeBrix.Platform.ApacheLicenseForever, which the application's .Core project
references in the standard CodeBrix.Platform layout; the XAML in the shared .UI
project resolves the webGpu: namespace from it. The code behind the view comes
with the framework too, on every desktop head, and registers itself when the
application starts.

Recording WebGPU commands takes pointers to descriptor structs, so the project
that writes your renderer needs:

    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>

The framework brings CodeBrix.GraphicsCore.ApacheLicenseForever: the raw WebGPU
binding, the sharing contracts, the native-module hand-off structs, and Skia (the
overlay canvas).

The native libraries come with the head package. Nothing else:
CodeBrix.GraphicsCore.Graphics3D is not a dependency of the framework (the
Graphics add-in brings it). A GPU driver is needed at run time (Vulkan on Linux, Direct3D 12
or Vulkan on Windows, Metal on macOS); without a GPU the view's own device runs on
the platform's software adapter (Mesa's lavapipe on Linux, WARP on Windows), much
more slowly, and a machine without either reports it through DeviceLost and shows
what is behind the view.

License: Apache-2.0.


KEY NAMESPACES / USINGS
=======================
    xmlns:webGpu="using:CodeBrix.Platform.UI.Graphics"        (XAML)
    using CodeBrix.Platform.UI.Graphics;                      (C#: the view)
    using CodeBrix.GraphicsCore.WebGpu.Native;                (C#: WebGpu, handles, structs)
    using CodeBrix.GraphicsCore.Skia;                         (C#: the overlay)

Name clashes to expect once CodeBrix.GraphicsCore.WebGpu.Native is imported:
  - WebGpuRenderPath exists in BOTH namespaces: the view's says how frames
    reach the screen, CodeBrix.GraphicsCore's says which adapter a device uses
    (GpuAuto, GpuNoFallback, Cpu; it is DeviceOptions.RenderPath). Alias one:
        using DeviceRenderPath = CodeBrix.GraphicsCore.WebGpu.Native.WebGpuRenderPath;
  - LogLevel also exists in Microsoft.Extensions.Logging:
        using LogLevel = Microsoft.Extensions.Logging.LogLevel;
  - Color (the clear-value struct) also exists in Windows.UI (ClearColor's type).
    Alias one of them.
  - Buffer collides with System.Buffer:
        using GpuBuffer = CodeBrix.GraphicsCore.WebGpu.Native.Buffer;
The examples in this guide write Wgpu for the binding's class WebGpu
(using Wgpu = CodeBrix.GraphicsCore.WebGpu.Native.WebGpu;).


CORE API REFERENCE
==================

WebGpuRenderView : FrameworkElement, IWebGpuDeviceSource, IWebGpuTextureTarget
------------------------------------------------------------------------------
Dependency properties (XAML-settable):
  WebGpuFrameDriver FrameDriver   Continuous (default) | PagePaced | OnDemand |
                                  Manual.
  double TargetFrameRate          Continuous rate, default 60. 0 = as fast as the
                                  UI thread allows (a new frame as soon as the
                                  previous one is presented; no timer, not tied
                                  to the display refresh). Under PagePaced it is
                                  a limit, and 0 is one frame for every frame of
                                  the page (see DRIVERS). Negative, NaN or
                                  infinite throws ArgumentOutOfRangeException
                                  and keeps the old value.
  bool IsPaused                   Pauses Continuous and PagePaced (the last frame
                                  stays up; on Readback the frame in flight is
                                  shown).
  IWebGpuRenderer? Renderer       Called before each matching event.
  Stretch Stretch                 Default Fill (the texture IS the element's
                                  size); the others matter only between a
                                  resize and the next frame.
  Windows.UI.Color ClearColor     Default opaque black. Every frame's texture is
                                  cleared to it before the renderer draws; a
                                  transparent colour lets what is behind the view
                                  show through.
  WebGpuDeviceOptions? DeviceOptions
                                  How the view's OWN device is created
                                  (CodeBrix.GraphicsCore: RenderPath - GPU or
                                  software adapter -, Backends, PowerPreference,
                                  RequiredFeatures, RequiredLimits, Label, and
                                  the UncapturedError / DeviceLost callbacks,
                                  which are called beside the view's own). Null
                                  (default) = the engine's defaults. Consulted at every owned
                                  device creation. Set while the view owns a
                                  device: that device is replaced at the next
                                  frame (DeviceLost("Device options changed."),
                                  then DeviceReady). Assign a NEW object to apply
                                  a change. Does not affect a direct path.
  bool RequireOwnedDevice         Default false. True: never use the head's
                                  device, even with UseDirectGpuRenderingMode()
                                  on - always the view's own device, created from
                                  DeviceOptions, on Readback. Changing it while a
                                  device exists with the latch on replaces the
                                  device at the next frame (same DeviceLost
                                  reason).

Read-only state:
  WebGpuRenderPath RenderPath     None until the first device; then how frames
                                  reach the screen (see RENDER PATHS).
  bool IsDeviceReady              Between DeviceReady and DeviceLost.
  TextureFormat PreferredFormat   BGRA8Unorm: the colour-target format every
                                  pipeline that draws into the view must use.
  double PixelScale               The window's rasterization scale.
  int TextureWidth, TextureHeight The pixel size the NEXT frame renders at
                                  (element size x PixelScale, rounded; 0 before
                                  layout; capped at 8192 per side).
  WebGpuDeviceInfo? DeviceInfo    What the current device is (null without one):
                                  set before DeviceReady, cleared at DeviceLost;
                                  the same on an owned device and on the head's.
                                  Any thread.

Events:
  DeviceReady(WebGpuDeviceReadyEventArgs: IWebGpuDeviceSource Device,
              WebGpuDeviceInfo DeviceInfo)
      A device was created: on the first frame after the view is loaded, and
      after a lost device is replaced. Check your requirements against
      DeviceInfo, then create pipelines and buffers here.
  Render(WebGpuRenderEventArgs: WebGpuFrame Frame)
      One per frame of the BUILT-IN drivers (Continuous, PagePaced, OnDemand),
      on the UI thread. Not raised under Manual (whoever opens the frame renders
      it).
      The args object is reused; keep nothing.
  Overlay(WebGpuOverlayEventArgs: GfxCanvas Canvas, GfxSize Size)
      Every paint of the view (during the head's paint, NOT on the frame's
      thread), over the frame, in effective pixels. The args object is reused;
      keep nothing.
  DeviceLost(WebGpuDeviceLostEventArgs: string Reason)
      The view has no usable device any more, or never got one: no adapter
      (the engine's reason), an error the device reported, the view unloaded,
      or a launch that said there is no device. Release device resources here;
      it is raised BEFORE the device is released.
  RenderPathChanged(WebGpuRenderPathChangedEventArgs: OldPath, NewPath)

Methods:
  WebGpuFrame? BeginFrame()       Opens a frame on the CALLING thread. Null when
                                  the view cannot render now (not loaded, no
                                  device, no size): skip, and do not call
                                  EndFrame. A second thread waits until the open
                                  frame ends. Throws InvalidOperationException
                                  when this thread already has a frame open.
  void EndFrame()                 Ends this thread's frame: validates and
                                  submits its commands, reads the picture back
                                  and shows it before returning (on every
                                  driver). Throws InvalidOperationException
                                  without an open frame on this thread, and
                                  WebGpuValidationException (WebGpuMessage: the
                                  engine's own text) when the commands fail
                                  WebGPU validation - nothing of them ran, the
                                  previous picture stays, the view stays usable.
  void Invalidate()               OnDemand: one frame soon (calls before it runs
                                  coalesce). No-op under the other drivers.
                                  Any thread.
  CodebrixDeviceHandoff* GetDeviceHandoff()
  WebGpuRenderViewHandoff* GetViewHandoff()
                                  Native-module hand-offs (see NATIVE MODULES).

IWebGpuDeviceSource members (public): Instance, Adapter, Device, Queue, Backend,
  HasUncapturedErrorHandler (true: somebody hears the errors no scope catches -
  the view for its own device). Null handles without a device. The view
  OWNS every handle; take your own reference (*AddRef) to keep one.

IWebGpuTextureTarget members: Texture, TextureView, Format (public) and Width,
  Height, SampleCount (1), Usage, IsInWebGpuPass, BeginWebGpuPass(),
  EndWebGpuPass() (explicit interface members - Width/Height on the element are
  its LAYOUT size). Texture and TextureView are valid ONLY between BeginFrame
  and EndFrame (null otherwise). BeginWebGpuPass() hands a library the OPEN
  frame's encoder (a null encoder outside a frame); EndWebGpuPass() closes that
  hand-out; the commands are submitted at EndFrame.

WebGpuDeviceInfo (sealed; one immutable instance per device)
--------------------------------------------------------------
  string AdapterName, AdapterVendor, AdapterDescription   (may be empty)
  AdapterType AdapterType; uint VendorId, DeviceId; BackendType Backend
  IReadOnlyList<FeatureName> Features            ENABLED on the device
  IReadOnlyList<NativeFeature> NativeFeatures    ENABLED engine-native features
  Limits Limits                                  the device's limits
  IReadOnlyList<FeatureName> AdapterFeatures     AVAILABLE on the adapter
  IReadOnlyList<NativeFeature> AdapterNativeFeatures
  Limits AdapterLimits                           the most a device could have
  bool HasFeature(FeatureName | NativeFeature)          enabled on the device
  bool AdapterHasFeature(FeatureName | NativeFeature)   offered by the adapter
All types are CodeBrix.GraphicsCore's (Limits.NextInChain is always null). See
MODULE CONTRACT for "enabled" versus "available".

IWebGpuRenderer
---------------
  void OnRender(WebGpuFrame frame);                     required
  void OnDeviceReady(IWebGpuDeviceSource device) { }    optional (default: nothing)
  void OnOverlay(GfxCanvas canvas, GfxSize size) { }    optional
  void OnDeviceLost(string reason) { }                  optional
The view calls the renderer FIRST, then raises the matching event.

WebGpuFrame : IDisposable (ONE instance per view, reused every frame)
---------------------------------------------------------------------
  CommandEncoder Encoder      record into it; never finish, submit or release it
  Texture Texture, TextureView TextureView, TextureFormat Format (BGRA8Unorm)
  int Width, Height           pixels
  long FrameIndex             0 for the first frame on a device, +1 per frame
  double ElapsedSeconds       since that first frame
  double DeltaSeconds         since the previous frame (0 for the first)
  bool IsOpen
  CodebrixFrameHandoff* GetHandoff()   the frame for a native module
  void Dispose()              == EndFrame() when open

WebGpuRenderViewHandoff (blittable, 40 bytes) - see NATIVE MODULES.


THE FRAME PROTOCOL AND THE THREADING CONTRACT
=============================================
  * A frame is BeginFrame ... EndFrame on ONE thread. The texture arrives
    already cleared to ClearColor: draw with LoadOp.Load to keep it, or
    LoadOp.Clear to clear again. Record only into frame.Encoder, close every
    pass you begin, and never finish, submit or release the encoder.
  * One frame at a time, from any thread: a second thread's BeginFrame waits
    until the open frame ends (WebGPU allows one thread on a device at a time;
    this is that rule enforced). The built-in drivers do not wait: a tick that
    finds a frame open on another thread is skipped.
  * The built-in drivers (Continuous, PagePaced, OnDemand) run frames on the UI
    thread.
    Manual lets the caller pick the thread - your own render thread included.
  * DeviceReady, Render, DeviceLost (and the renderer's matching calls) run on
    the thread that runs the frame; DeviceLost for an unloaded view runs on the
    UI thread. RenderPathChanged runs on the thread that changed the path.
  * The PAINT runs when the head paints the window - on the desktop heads that
    is the user-interface thread RECORDING the window's frame, which the head
    draws a moment later - so it is not the frame's thread under Manual,
    and what it draws may be shown after the next frame has started. It only
    draws a finished, immutable picture. The OVERLAY runs inside that paint, so:
    never touch WebGPU objects in Overlay/OnOverlay, and read only state that is
    safe to read from another thread (copy what the HUD shows into a field from
    Render).
  * Your own device resources (buffers, pipelines) may be created and written
    (QueueWriteBuffer) on the frame's thread at any time; queue writes run at the
    start of the frame's submit.


DRIVERS
=======
  Continuous (default)  A frame per period of TargetFrameRate, timed from the
                        previous frame's DEADLINE, so the rate holds while frames
                        take part of a period. A frame that ends late makes the
                        next start at once and drops the missed ones: a slow
                        frame costs frame rate, never a backlog. IsPaused stops
                        it; the last picture stays.
  PagePaced             A frame for each frame the PAGE (the view's window) draws,
                        rendered right after the page has drawn its own, so
                        every frame of the page shows a new picture and none is
                        rendered for nothing. Continuous has a clock of its own:
                        at the page's rate now and then two of its pictures fall
                        into one frame of the page and none into the next, which
                        shows as a small stutter in even motion. Take PagePaced
                        for games and animation. TargetFrameRate is a limit: 0
                        is every frame of the page, whatever the display's
                        refresh rate; a limit that divides the page's rate is
                        even (30 of 60: every second frame); any other gives the
                        limit on average, with uneven distances. The driver keeps
                        the page drawing at the page's rate, with a lower limit
                        too: for a slow picture in a still page Continuous costs
                        less. A frame that takes longer than one of the page
                        costs frame rate, never a backlog. IsPaused stops it.
  OnDemand              One frame per Invalidate() (coalesced), plus one when
                        the view is loaded and one when its pixel size changes.
                        One exception: after a LOST device the view renders one
                        frame by itself (see LIFETIME).
  Manual                Nothing by itself. Call BeginFrame/EndFrame (from any
                        one thread at a time), or let a native module call the
                        hand-off's begin_frame/end_frame.
Switching drivers at run time is allowed; whatever the old driver had pending is
cancelled.


LIFETIME
========
  * Construction creates nothing on the GPU. The device and the target are
    created LAZILY, on the first frame after the view is loaded with a live
    XamlRoot (DeviceReady fires there, on the frame's thread).
  * Unloaded (leaving the visual tree) tears the device down: DeviceLost("The
    view was unloaded.") first, then the picture is dropped and the device
    released; RenderPath becomes None. Loading the view again re-arms the
    driver and the next frame creates a new device (a new DeviceReady). Release
    and re-create your device resources in those two callbacks.
  * A new pixel size (layout or rasterization scale) is a new target - new
    texture handles - at the next frame. While the size keeps changing (a window
    drag) the view re-blits the last picture instead of asking for repaints of
    every new frame; live repainting resumes half a second after the last size
    change. The first size after the view is loaded is not a drag: frames show
    from the first one.
  * No adapter: DeviceLost is raised ONCE with the engine's reason, RenderPath
    stays None, IsDeviceReady stays false, and the view shows what is behind it.
    It is not retried until the view is loaded again.
  * An error the device reports (a validation error outside the frame's
    checked commands, a lost device) means its state cannot be trusted:
    DeviceLost with the error text, one log line, and a fresh device on the next
    frame (DeviceReady again; RenderPath goes through None). That includes a
    device of the view's own that your code or a native module destroyed
    (DeviceDestroy). A lost device of the HEAD's is replaced by the head - see
    DIRECT PATHS.
  * After a LOST device (the view's own or the head's) an OnDemand view renders
    one frame by itself, on the new device, so the picture comes back without an
    Invalidate(). As after every replacement, your code still re-creates its
    device resources in DeviceReady, which is raised before that frame's Render.
    A hidden view renders the frame when it is shown again, an unloaded one
    renders none. There is no such frame after an error that is not a loss, nor
    when the device is lost again before a frame was finished. Continuous and
    PagePaced simply go on with their next frame; under Manual your next
    BeginFrame gets the new device.
  * When the new device cannot be created, DeviceLost is raised with the reason
    and the view does not try again until it is loaded again.
  * DeviceOptions set while the view owns its device, or RequireOwnedDevice
    changed while a device exists with the latch on: the device is replaced at
    the next frame - DeviceLost("Device options changed."), RenderPath through
    None, DeviceReady on the new device. A device creation that failed with the
    old options is tried again with the new ones.


RENDER PATHS
============
  Readback   The default on every head. The view owns its device (Vulkan on
             Linux, Direct3D 12 on Windows, Metal on macOS - the engine's
             choice), renders off-screen, reads each finished frame back once
             and draws it through the head's own canvas, so the view clips,
             overlaps, transforms and fades like any other XAML content. Cost:
             one GPU-to-processor copy per frame.
             Under Continuous and PagePaced the copy is double-buffered: a frame's
             read-back is begun when it ends and completed when the NEXT frame
             ends, so the copy overlaps the next frame's recording and the
             picture on screen is ONE FRAME BEHIND the newest frame. OnDemand,
             Manual and native-module frames (and every frame ended through the
             public EndFrame) are read back and presented before EndFrame
             returns - one picture per frame, none left waiting. The frame in
             flight is presented when that ticking stops: FrameDriver leaves
             these two, IsPaused becomes true, or the view is unloaded.
             A frame still in flight when the view resizes or loses its device
             is dropped (it is never shown after a newer picture).
  Direct*    When the application opts in to direct GPU rendering
             (UseDirectGpuRenderingMode() on the host builder - EXPERIMENTAL,
             app-wide, one-way), the view uses the head's own GPU device where
             the head offers a direct path, and Readback everywhere else.
             Readback is ALWAYS the fallback; nothing fails. RenderPath says
             which path is running and RenderPathChanged says when it changes.
             The path is named after the API the head's device runs on:
             DirectVulkan (Linux), DirectD3D12 (Windows), DirectMetal (macOS).
             A head that draws its window in software has no such device and runs
             Readback: the frame buffer and PlayTest heads always. See DIRECT
             PATHS.
             CodeBrix.Android reports DirectVulkan too, as its default. Its
             opt-in gives DirectSurface instead: the view presents to a native
             window surface under the element. The CodeBrix.Platform heads
             never report DirectSurface.
             A view with RequireOwnedDevice = true runs Readback on its own
             device (from DeviceOptions) even with the latch on: latch +
             RequireOwnedDevice = Readback. Use it when the head's device cannot
             meet your renderer's requirements.
  None       No device (see LIFETIME).
Your renderer code is the same on every path: the frame protocol does not change.


DIRECT PATHS (DirectVulkan, DirectD3D12, DirectMetal)
=====================================================
  What happens. The view renders on the head's OWN WebGPU device - the one the
  head draws the window with - into GPU textures the size of the element, and the
  head's Skia renderer (Graphite, on that same device) samples the finished
  texture when it draws the window: no processor readback and no copy. Clipping,
  overlap, opacity and the overlay work exactly as on Readback.

  Whose device it is:
  * Device, Queue, Adapter, Instance are the HEAD's. Never destroy them; take
    your own references if you keep them.
  * Errors no error scope catches go to the head, not to the view
    (HasUncapturedErrorHandler and the device hand-off's flag say whether the
    head hears them). The view therefore opens a validation error scope around
    every frame (BeginFrame..EndFrame, your Render included) and around
    DeviceReady; what one catches becomes one log line, DeviceLost with the error
    text, and a fresh start on the next frame - the same outcome as an owned
    device's uncaptured error. Wrap device work you do OUTSIDE those (a timer, a
    native module's own thread) in DevicePushErrorScope/DevicePopErrorScope.

  Threading on a direct path. Exactly the frame protocol above. A frame is
  submitted to the head's own queue and never waits on the GPU: work on one queue
  runs in submission order, and the head submits its window after the frames it
  shows.

  Frames and formats. Three GPU textures per view, BGRA8Unorm, the same format as
  Readback, so your pipelines work on every path. A frame never renders into the
  texture shown newest nor the one the head drew last (the head records the window
  frame and draws it later, so two would not be enough). A resize makes new
  textures at the next frame; the last picture is drawn until then. Textures a
  recorded window frame still shows outlive the view's teardown for exactly as
  long as Skia needs them.

  When it does not run. Each of these is ONE log line and Readback, with the same
  picture: the latch is off; the head shares no device; a frame texture cannot be
  made; the head's recorder cannot wrap a frame (discovered by the paint, so the
  view switches at the next frame: DeviceLost, RenderPathChanged to Readback,
  DeviceReady on its own device). The decision is kept until the view is loaded
  again - with one exception: when the head LOSES its device, the view runs on
  Readback only until the head has a new one, and then moves onto that
  (DeviceLost, DeviceReady again).

  A head may create its device only with the window's first frame, which can come
  after the view's. With the latch on, the view's first device waits for it - up
  to two seconds after the view is loaded, rendering no frame meanwhile - and then
  takes the direct path or, if the device never appears, Readback.

  Testing notes. The UIReqs harness and PlayTest run on heads that render in
  software and share no GPU device, so they see Readback. The view's own suite
  and its UIReqs prove the direct path with a device on the software adapter
  behind the seam a GPU head registers, and read the picture through the view's
  own capture (a software head cannot draw a GPU image). A real window proof is a
  live run.


SHARING THE DEVICE
==================
The view is an IWebGpuDeviceSource and an IWebGpuTextureTarget, the two sharing
contracts of CodeBrix.GraphicsCore, so a library that accepts them renders
into the view without either knowing the other. With CodeBrix.GraphicsCore.Graphics3D,
which the Graphics add-in brings (its GraphicsSceneRenderer does the following for
you, with a depth texture and the lost device):

    GraphicsContext graphics;                       // create in DeviceReady
    view.DeviceReady += (s, e) => graphics = GraphicsContext.Wrap(e.Device);
    view.DeviceLost  += (s, e) => { graphics?.Dispose(); graphics = null; };
    view.Render += (s, e) =>
    {
        using GraphicsFrame frame = graphics.BeginFrame(view);   // the open frame's encoder
        using (RenderPass pass = frame.BeginRenderPass(null)) { /* draw */ }   // null = load
        frame.Submit();                                          // closes the hand-out
    };                                          // the view submits at EndFrame

Inside a frame, the view's BeginWebGpuPass() hands out the frame's encoder once;
outside a frame it returns a null encoder.


NATIVE MODULES (Rust, C, C++)
=============================
This section is for the CodeBrix.Platform heads. In CodeBrix.Android native modules
cannot draw in the view.

A native module renders on the view's device, on its own thread, through one C
struct. Set FrameDriver="Manual" and pass the module view.GetViewHandoff():

    #include "codebrix_wgpu_procs.h"   /* WGPUCodebrixDeviceHandoff, WGPUCodebrixFrameHandoff */

    typedef struct WGPUCodebrixRenderViewHandoff {
        uint32_t size;                                             /* offset 0:  40 */
        uint32_t version;                                          /* offset 4:  1  */
        void* context;                                             /* offset 8  */
        WGPUCodebrixFrameHandoff* (*begin_frame)(void* context);   /* offset 16 */
        void (*end_frame)(void* context);                          /* offset 24 */
        WGPUCodebrixDeviceHandoff const * device;                  /* offset 32 */
    } WGPUCodebrixRenderViewHandoff;        /* 40 bytes, 8-byte aligned */

  * The struct lives in memory the view owns, at the same address for the
    view's lifetime. Validate in layers: this struct's size >= 40 and
    version == 1 first, then device->size >= sizeof(WGPUCodebrixDeviceHandoff)
    and device->version == WGPU_CODEBRIX_DEVICE_HANDOFF_VERSION. The device
    hand-off is referenced, not embedded, so it may grow without moving any
    member of this struct; later members of this struct are added after
    `device` (check size before reading them).
  * `device` points into the same view-owned memory and never changes; its
    CONTENTS are refilled whenever the view creates a new device.
  * begin_frame(context) opens a frame exactly like BeginFrame (waiting while
    another thread holds one) and returns its WGPUCodebrixFrameHandoff, or NULL
    when the view cannot render now: skip the frame and do NOT call end_frame.
  * After a non-NULL begin_frame, record into frame->commandEncoder (render into
    frame->textureView, format frame->format) and call end_frame(context) on the
    SAME thread. Close every pass you begin; never finish, submit or release the
    encoder.
  * Read *device after a successful begin_frame: it is refilled whenever the
    view creates a new device, and its device member is NULL while the view has
    none. Its procs member is the function table of the one WebGPU library in
    the process; its flags carry FLAG_UNCAPTURED_ERROR_HANDLER when somebody
    hears the device's uncaptured errors.
  * Both functions are safe from any thread and never let an exception cross
    the boundary: a failure is logged and reported as NULL (begin) or ignored
    (end).
  * Stop calling them before the application lets go of the view. After the
    view is collected, begin_frame returns NULL until the memory is freed.
  * Every handle is BORROWED: device-level handles until DeviceLost, frame
    handles for that frame only. Take your own reference (*AddRef) to keep one.

From C#, the same values are view.GetDeviceHandoff() (what `device` points at)
and, inside a frame, frame.GetHandoff(). The rules a module follows are in
MODULE CONTRACT below.

THE LOAD-ORDER RULE. The view calls CodeBrixWebGpuNative.EnsureLoaded() in its
constructor, so the WebGPU library is loaded by .NET before any module library that
links against it - the module then reuses that one copy. If a module's .NET
wrapper can be loaded BEFORE any view exists, its own static constructor must
call CodeBrixWebGpuNative.EnsureLoaded() first (CodeBrix.GraphicsCore's
AGENT-README, NATIVE MODULES, has the linking rules per operating system).


MODULE CONTRACT (what a native module, or any renderer, may assume and must do)
===============================================================================
  The frame.
  * During a frame a module records into the frame's encoder
    (frame->commandEncoder / WebGpuFrame.Encoder) and renders into the frame's
    texture. It must NOT finish, submit or release that encoder - EndFrame
    (end_frame) does. It closes every pass it begins.
  * Private resources are fine: its own textures, buffers, pipelines, and its
    own encoders for work that does not touch the frame's texture. All
    submissions serialise on the one shared queue (the view's own queue, or the
    head's queue on a direct path). Its own submissions are not validated by
    the view: finish them inside an error scope and never submit on error.

  The target.
  * Format BGRA8Unorm (PreferredFormat), premultiplied alpha, 8 bits per
    channel holding sRGB-ENCODED values (the format is not an *Srgb format:
    what the module writes is what the head shows), origin top-left, one
    sample, size in DEVICE pixels = TextureWidth x TextureHeight (the frame's
    width/height). The texture arrives cleared to ClearColor, premultiplied.
  * A module that produces straight-alpha or linear RGBA16Float/RGBA32Float
    renders into its own texture and converts ON THE GPU into the frame's
    texture inside the frame's encoder (a full-screen pass that premultiplies
    and sRGB-encodes). Never read back to convert.

  Threads and lifetime.
  * The owner thread: the built-in drivers (Continuous, PagePaced, OnDemand) run
    frames on the UI thread; under Manual it is the thread that calls BeginFrame
    (begin_frame). Keep it ONE thread for the whole life of a module session: a
    module whose engine adopts the device through its own runtime needs a fixed
    attachment thread.
  * DeviceLost is raised on the UI thread when the view is unloaded, and on
    the frame's thread for device faults (an error the device reported, a
    direct path failing) and for "Device options changed.".
  * Teardown order on Unloaded: DeviceLost first (the device still exists:
    release your resources), then the picture on screen is dropped, then the
    targets and the device are released and the device hand-off is refilled
    with a NULL device; begin_frame returns NULL until the view is loaded
    again. A frame open on another thread at that moment is waited for (two
    seconds), otherwise the teardown runs at that frame's end_frame.

  Transports. Both are served by the ONE device hand-off:
  * direct linking against the WebGPU library - the view calls
    CodeBrixWebGpuNative.EnsureLoaded() in its constructor, so .NET has loaded
    the library before a module links to it (THE LOAD-ORDER RULE above);
  * the function table - device->procs, filled from that same library.

  Capabilities.
  * Export presence is NOT capability evidence: some functions of the table
    always fail on this engine. Ask CodeBrixWebGpuNative.GetProcStatus(symbol),
    and see "WEBGPU: WHAT IS NOT HERE" in CodeBrix.GraphicsCore's AGENT-README.
  * Requirements are checked BEFORE initialising, in DeviceReady, against
    WebGpuDeviceInfo. Features (and limits) cannot be added to a device after
    it was created. Features/NativeFeatures/Limits are what the device HAS
    (enabled when it was created); AdapterFeatures/AdapterNativeFeatures/
    AdapterLimits are what its adapter OFFERS. "Not enabled" (in the adapter's
    list, not the device's) differs from "not available" (in neither): only
    the first could be met by a device created differently.
  * The view's own device is created from DeviceOptions; on a direct path the
    device is the head's and reported the same way. A renderer the
    head's device cannot satisfy sets RequireOwnedDevice = true and runs on an
    owned device created from DeviceOptions (Readback).


PLAYTEST
========
PlayTests of an application that uses this view reference
CodeBrix.Platform.PlayTest.Graphics.ApacheLicenseForever (the PlayTests project
only, beside CodeBrix.Platform.PlayTest.ApacheLicenseForever) and call
CodeBrixPlayTestGraphics.Register() before PlayTestApplication.LaunchAsync; that
package's AGENT-README has the details. Under the PlayTest head the view asks
the launch whether it may create its own device, BEFORE creating it:
  * PlayTestOptions.WebGpu = Unavailable: no device. RenderPath stays None and
    DeviceLost is raised once with "PlayTestOptions.WebGpu is Unavailable for
    this launch." - so an application's no-GPU behaviour is testable.
  * Available (the default) without a WebGPU provider registered for the launch:
    the test fails with the PlayTest head's message naming the provider package
    and its Register() call; the view itself reports no device.
  * With a provider: the view runs its Readback path (no window needed), so
    PlayTest screenshots carry real pixels.


COMPLETE EXAMPLES
=================

1) XAML + Render event (Continuous)

    <Page xmlns:webGpu="using:CodeBrix.Platform.UI.Graphics" ...>
      <Grid>
        <webGpu:WebGpuRenderView x:Name="View" ClearColor="#FF101830"
                                 DeviceReady="OnDeviceReady" Render="OnRender"
                                 DeviceLost="OnDeviceLost" />
      </Grid>
    </Page>

    using CodeBrix.Platform.UI.Graphics;
    using CodeBrix.GraphicsCore.WebGpu.Native;
    using Wgpu = CodeBrix.GraphicsCore.WebGpu.Native.WebGpu;

    private RenderPipeline _pipeline;

    private unsafe void OnDeviceReady(object sender, WebGpuDeviceReadyEventArgs e)
    {
        // DeviceCreateShaderModule + DeviceCreateRenderPipeline on e.Device.Device,
        // colour target format = View.PreferredFormat (BGRA8Unorm).
    }

    private unsafe void OnRender(object sender, WebGpuRenderEventArgs e)
    {
        WebGpuFrame frame = e.Frame;
        var color = new RenderPassColorAttachment
        {
            View = frame.TextureView, DepthSlice = Constants.DepthSliceUndefined,
            LoadOp = LoadOp.Load, StoreOp = StoreOp.Store,     // keep the clear colour
        };
        var desc = new RenderPassDescriptor { ColorAttachmentCount = 1, ColorAttachments = &color };
        RenderPassEncoder pass = Wgpu.CommandEncoderBeginRenderPass(frame.Encoder, &desc);
        Wgpu.RenderPassEncoderSetPipeline(pass, _pipeline);
        Wgpu.RenderPassEncoderDraw(pass, 3, 1, 0, 0);
        Wgpu.RenderPassEncoderEnd(pass);
        Wgpu.RenderPassEncoderRelease(pass);
    }                                      // the view validates, submits and shows it

    private void OnDeviceLost(object sender, WebGpuDeviceLostEventArgs e)
    {
        if (!_pipeline.IsNull) { Wgpu.RenderPipelineRelease(_pipeline); _pipeline = default; }
    }

2) A renderer class with a HUD overlay

    public sealed class SceneRenderer : IWebGpuRenderer
    {
        private volatile string _hud = "";
        public void OnDeviceReady(IWebGpuDeviceSource device) { /* create resources */ }
        public void OnRender(WebGpuFrame frame)
        {
            /* record into frame.Encoder */
            _hud = $"frame {frame.FrameIndex}  {1 / Math.Max(frame.DeltaSeconds, 1e-6):F0} fps";
        }
        public void OnOverlay(GfxCanvas canvas, GfxSize size)   // the head's paint: no WebGPU here
        {
            using var font = new GfxFont(GfxTypeface.Default, 16);
            using var ink = new GfxPaint { Color = GfxColors.White, IsAntialias = true };
            canvas.DrawText(_hud, 12, 24, font, ink);
        }
        public void OnDeviceLost(string reason) { /* release resources */ }
    }

    <webGpu:WebGpuRenderView Renderer="{x:Bind ViewModel.Renderer}" />

3) OnDemand: render only when something changed

    View.FrameDriver = WebGpuFrameDriver.OnDemand;
    _model.Changed += (_, _) => View.Invalidate();      // any thread

4) Manual, from your own render thread

    View.FrameDriver = WebGpuFrameDriver.Manual;
    new Thread(() =>
    {
        while (_running)
        {
            WebGpuFrame? frame = View.BeginFrame();
            if (frame is null) { Thread.Sleep(16); continue; }   // not loaded / no device yet
            try { RecordScene(frame); }
            finally { View.EndFrame(); }                        // same thread
        }
    }) { IsBackground = true }.Start();

5) A native module driving its own loop

    View.FrameDriver = WebGpuFrameDriver.Manual;
    MyModule.Start(View.GetViewHandoff());   // the module calls begin_frame/end_frame on its thread


MINIMUM VIABLE PROJECT
======================
  MyApp.Core.csproj
      <PackageReference Include="CodeBrix.Platform.ApacheLicenseForever" Version="…" />
      <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
  MainPage.xaml      xmlns:webGpu + one <webGpu:WebGpuRenderView Render="…"/> in a Grid cell
  MainPage.xaml.cs   DeviceReady: create the pipeline; Render: record a pass

  That is the whole integration: no head project changes and no GPU wiring.


PERFORMANCE TIPS
================
  - On Readback under Continuous and PagePaced the read-back of one frame overlaps
    the recording of the next (one frame of latency, see RENDER PATHS); the other
    drivers wait for each frame's copy inside EndFrame.
  - The frame path reuses everything it can: the frame object, the event args,
    the hand-off structs and the read-back pixel buffers (two or three
    circulate; a buffer is only written once no picture of it can still be
    drawn, so a head that replays a recorded window frame later never sees it
    torn). Keep your Render handler the same way - descriptors on the stack,
    "main"u8 literals pinned with fixed, buffers created once in DeviceReady.
  - On a direct path (opt in with UseDirectGpuRenderingMode()) frames never
    leave the GPU, so the frame loop runs faster than on Readback.
  - Readback costs one GPU-to-processor copy per frame, proportional to the
    element's pixel count. A full-window view at 60 frames a second is
    comfortable; for heavier work, size the element to what it shows or lower
    TargetFrameRate.
  - Pause (IsPaused) or switch to OnDemand when the picture does not change: a
    static scene at 60 frames a second is 60 read-backs a second for nothing.
  - Even motion: FrameDriver = PagePaced with TargetFrameRate = 0, one picture
    for every frame of the page.
  - Under Continuous, TargetFrameRate = 0 renders as fast as the UI thread allows;
    use it for benchmarks, not for applications (it competes with input and
    layout).
  - Upload with QueueWriteBuffer/QueueWriteTexture inside Render: the writes run
    at the start of the frame's own submit, with no extra synchronisation.


LIMITS
======
  - What the WebGPU engine does not have is listed in CodeBrix.GraphicsCore's
    AGENT-README ("WEBGPU: WHAT IS NOT HERE"): GLSL shaders, pipeline-statistics
    queries, line and point polygon modes, binding arrays, pipeline caches.
  - Invalid commands inside a frame are caught: EndFrame throws
    WebGpuValidationException and nothing of them runs. Work you submit YOURSELF
    (your own encoder + QueueSubmit) is not checked by the view: an error there
    is an uncaptured error of the device. Record into the frame's encoder.
  - One texture format (BGRA8Unorm), one sample per pixel. For multisampling,
    render into your own multisampled texture and resolve into
    frame.TextureView.
  - Device loss is reported as DeviceLost at the next frame.


COMMON PITFALLS TO AVOID
========================
  - Touching WebGPU objects in Overlay/OnOverlay. They run during the head's
    paint, not on the frame's thread. Copy what the HUD needs into a field
    during Render.
  - On a direct path, a device call outside a frame or DeviceReady with no
    error scope of your own: the view never hears about an error in it (see
    DIRECT PATHS).
  - Calling EndFrame on another thread than BeginFrame, or calling EndFrame
    after BeginFrame returned null.
  - Keeping frame.Texture / TextureView / Encoder past EndFrame, or keeping the
    WebGpuFrame object itself: it is reused, and a resize replaces the texture.
  - Keeping device resources across DeviceLost. Unloading the view (navigating
    away) releases the device; DeviceReady on the next load is where they come
    back.
  - A pipeline whose colour-target format is not PreferredFormat (BGRA8Unorm):
    EndFrame throws WebGpuValidationException.
  - Expecting Render under the Manual driver. Under Manual the code that called
    BeginFrame renders; Render is the built-in drivers' event.
  - Giving the element no size. In a StackPanel with no Height it is measured
    to nothing and renders no frame (BeginFrame returns null). Put it in a Grid
    cell or give it Width/Height.
  - Forgetting AllowUnsafeBlocks in the project that records commands.
  - Ignoring the name clashes listed under KEY NAMESPACES / USINGS.


WHAT THE VIEW DOES NOT DO
=========================
  - No WebGPU object model: pipelines, shaders, buffers and passes are the raw
    CodeBrix.GraphicsCore WebGPU API (or CodeBrix.GraphicsCore.Graphics3D, which
    the Graphics add-in brings).
  - No window surface or swap chain of its own: frames reach the screen through
    the head (see RENDER PATHS).
  - No 3D scene, model loading or text rendering on the GPU: the Graphics add-in
    has them (ModelView, ModelSceneRenderer and the library below them). The overlay
    is the place for text with Skia.


WORKING EXAMPLES ON GITHUB
==========================
  https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/WebGpuDemo
      The reference application for the view (every head): a raw WGSL
      triangle through the Render event, glTF models drawn into the view with
      CodeBrix.GraphicsCore.Graphics3D (Wrap(view) + BeginFrame(view)), an
      IWebGpuRenderer set from XAML, and a Controls page with the three frame
      drivers, pausing, TargetFrameRate and a Skia HUD. Each head's
      Program.cs shows the UseDirectGpuRenderingMode() opt-in as a commented
      line. Its tests/WebGpuDemo.PlayTests measure the pages with PlayTest's
      PixelStats; tests/WebGpuDemo.NoWebGpu.PlayTests launches without WebGPU.
  https://github.com/ellisnet/CodeBrix.Platform/tree/main/src/Platform.UI.Graphics
      The view's own source, fully XML-documented (WebGpuRenderView.cs, and the
      frame protocol in Internal/WebGpuRenderEngine.desktop.cs).
  https://github.com/ellisnet/CodeBrix.Platform/tree/main/src/AddIns/Platform.UI.Graphics.Tests
      The view's tests: a WGSL triangle pipeline drawn into a frame, frames
      from a worker thread, the hand-off driven through its function pointers
      from a "module" thread, and the drivers' timing.


QUICK REFERENCE CARD
====================
namespace CodeBrix.Platform.UI.Graphics
xmlns:webGpu="using:CodeBrix.Platform.UI.Graphics"

[Bindable] sealed class WebGpuRenderView : FrameworkElement, IWebGpuDeviceSource, IWebGpuTextureTarget
    WebGpuFrameDriver FrameDriver       Continuous | OnDemand | Manual | PagePaced
    double TargetFrameRate              60; 0 = as fast as possible (PagePaced:
                                        every frame of the page)
    bool IsPaused                       IWebGpuRenderer? Renderer
    Stretch Stretch                     Fill
    Windows.UI.Color ClearColor         opaque black
    WebGpuDeviceOptions? DeviceOptions  null   bool RequireOwnedDevice  false
    WebGpuDeviceInfo? DeviceInfo (ro)
    WebGpuRenderPath RenderPath (ro)    bool IsDeviceReady (ro)
    TextureFormat PreferredFormat (ro)  double PixelScale (ro)
    int TextureWidth, TextureHeight (ro)
    Instance Instance  Adapter Adapter  Device Device  Queue Queue  BackendType Backend
    bool HasUncapturedErrorHandler
    Texture Texture  TextureView TextureView  TextureFormat Format   (inside a frame only)
    WebGpuFrame? BeginFrame();  void EndFrame();  void Invalidate();
    CodebrixDeviceHandoff* GetDeviceHandoff();  WebGpuRenderViewHandoff* GetViewHandoff();
    event DeviceReady(WebGpuDeviceReadyEventArgs)     Device, DeviceInfo
    event Render(WebGpuRenderEventArgs)               Frame
    event Overlay(WebGpuOverlayEventArgs)             Canvas, Size     (head's paint)
    event DeviceLost(WebGpuDeviceLostEventArgs)       Reason
    event RenderPathChanged(WebGpuRenderPathChangedEventArgs)  OldPath, NewPath

interface IWebGpuRenderer
    OnRender(WebGpuFrame)   [OnDeviceReady(IWebGpuDeviceSource)  OnOverlay(GfxCanvas, GfxSize)  OnDeviceLost(string)]

sealed class WebGpuFrame : IDisposable
    Encoder  Texture  TextureView  Format  Width  Height  FrameIndex
    ElapsedSeconds  DeltaSeconds  IsOpen  GetHandoff()  Dispose() == EndFrame()

enum WebGpuFrameDriver { Continuous, OnDemand, Manual, PagePaced }
enum WebGpuRenderPath  { None, Readback, DirectVulkan, DirectMetal, DirectSurface, DirectD3D12 }
sealed class WebGpuValidationException : Exception { string WebGpuMessage }   thrown by EndFrame

sealed class WebGpuDeviceInfo
    AdapterName  AdapterVendor  AdapterDescription  AdapterType  VendorId  DeviceId  Backend
    Features  NativeFeatures  Limits                (enabled on the device)
    AdapterFeatures  AdapterNativeFeatures  AdapterLimits   (offered by the adapter)
    HasFeature(...)  AdapterHasFeature(...)

struct WebGpuRenderViewHandoff (40 bytes)
    uint Size; uint Version; void* Context;
    delegate* unmanaged[Cdecl]<void*, CodebrixFrameHandoff*> BeginFrame;
    delegate* unmanaged[Cdecl]<void*, void> EndFrame;
    CodebrixDeviceHandoff* Device;

Frame:   var f = view.BeginFrame(); if (f != null) { record into f.Encoder; view.EndFrame(); }
Overlay: the head's paint, Skia only.
Opt-in:  UseDirectGpuRenderingMode() - direct path where the head offers one, else Readback.

================================================================================
END OF AGENT-README
================================================================================
