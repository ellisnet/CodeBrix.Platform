================================================================================
AGENT-README: CodeBrix.Platform.Graphics
A Guide for AI Coding Agents — CONSUMING the CodeBrix.Platform.Graphics.ApacheLicenseForever NuGet package
================================================================================

OVERVIEW
========
The Graphics add-in: 3D models and 2D animation in a CodeBrix.Platform page. It
brings three libraries, and helper types that connect them to the framework's two
drawing elements.

The two drawing elements themselves are part of the framework package and need no
add-in. Use them alone when you draw everything yourself:

  GfxCanvasElement    drawing with Skia: the core AGENT-README, CUSTOM SKIA
                      DRAWING.
  WebGpuRenderView    rendering with WebGPU: AGENT-README-WEBGPU.txt, in the
                      framework package.

THE THREE LIBRARIES (each package has its own AGENT-README; read it before using
the library directly):

  CodeBrix.GraphicsCore.Graphics3D
      3D graphics over WebGPU: glTF models with physically based shading, clips,
      lights, shadows, skies, particles, water, text, picking. For anything in a
      WebGpuRenderView that is more than raw WebGPU calls.
  CodeBrix.Graphics3D.Gltf2
      Reads, writes and builds glTF files, on the CPU. For inspecting a model, for
      changing one, or for building one in memory.
  CodeBrix.Imaging.Drawing.GraphicsCore
      2D drawing and animation: a DrawingSession holds shapes, strokes, text,
      pictures, SVG and Lottie on layers, with keyframes and a time. For
      annotation, sketching, motion graphics.

THE HELPERS, all in the namespace CodeBrix.Platform.UI.Graphics, beside the two
elements:

  ModelView               element: shows a glTF model with one line of XAML.
  DrawingView             element: shows a DrawingSession, takes the pointer's
                          strokes and plays its time.
  ModelSceneRenderer      several models, a camera, a sun, a sky, in a
                          WebGpuRenderView of yours.
  SceneModel              one model of such a scene.
  SceneModelEventArgs     what the scene's events tell.
  GraphicsSceneRenderer   the base for your own drawing with Graphics3D.
  OrbitInput              pointer, wheel and two fingers turn a camera.
  GraphicsAssets          opens models, pictures and fonts from embedded
                          resources and from files of the application package.

Which one:
  one model in a page ............ ModelView
  several models, placed ......... WebGpuRenderView + ModelSceneRenderer
  your own passes and effects .... WebGpuRenderView + a GraphicsSceneRenderer
  raw WebGPU ..................... WebGpuRenderView + an IWebGpuRenderer
  a drawing or an animation ...... DrawingView
  your own Skia code ............. a GfxCanvasElement of yours


INSTALLATION
============
    dotnet add package CodeBrix.Platform.Graphics.ApacheLicenseForever

Reference it from the project that holds your pages' code (the .Core project in the
standard CodeBrix.Platform layout). Do not reference the three libraries yourself:
they come with it, at versions that fit each other and the framework.

Dependencies of this package (flow in automatically, no separate install):
  CodeBrix.Platform.ApacheLicenseForever                the framework
  CodeBrix.GraphicsCore.ApacheLicenseForever            Skia and the WebGPU binding
  CodeBrix.GraphicsCore.Graphics3D.ApacheLicenseForever
  CodeBrix.Graphics3D.Gltf2.MitLicenseForever
  CodeBrix.Imaging.Drawing.GraphicsCore.ApacheLicenseForever

The native libraries come with the head package; none of these brings any. The 3D
helpers need a GPU driver or the platform's software adapter, as WebGpuRenderView
does; DrawingView needs neither.

License: Apache-2.0.


KEY NAMESPACES / USINGS
=======================
    xmlns:g="using:CodeBrix.Platform.UI.Graphics"       (XAML: the helpers AND the
                                                        framework's two elements)
    using CodeBrix.Platform.UI.Graphics;                (C#: the same)
    using CodeBrix.GraphicsCore.Graphics3D;             (GraphicsContext, Model,
                                                        OrbitController, ...)
    using CodeBrix.Imaging.Drawing;                     (DrawingSession)

Names to alias when they meet: Color (Windows.UI, CodeBrix.Imaging,
CodeBrix.GraphicsCore.WebGpu.Native), Size and Point (Windows.Foundation,
CodeBrix.Imaging), Model and Camera (Graphics3D, and possibly your own).


ASSETS: THE TWO SOURCES
=======================
Every helper that loads something takes a URI of one of two kinds:

  embedded://AssemblyName/Manifest.Resource.Name
      A file compiled into an assembly of the application (EmbeddedResource).
      A "." as the assembly name is the application's own assembly, the one that
      holds its Application class. The token (assembly) in the resource name is
      replaced by the assembly's name. Example:
          embedded://./(assembly).Assets.chest.glb
      The build names a resource RootNamespace.folder.file, and the root namespace
      need not be the assembly's name.
  ms-appx:///path/file
      A file of the application package (Content). Example:
          ms-appx:///Assets/models/chest.glb

Any other scheme, and a relative URI, is a NotSupportedException that names it.

GraphicsAssets (static; every call is asynchronous)
---------------------------------------------------
  Task<Stream> OpenAsync(Uri source, CancellationToken = default)
      A stream that can seek, whatever the source. You dispose it.
  Task<byte[]> ReadAllBytesAsync(Uri source, CancellationToken = default)
      For fonts, which the libraries take as bytes.
  Task<Model> LoadModelAsync(GraphicsContext, Uri source,
          ModelLoadOptions = null, CancellationToken = default)
  Task<GpuTexture> LoadTextureAsync(GraphicsContext, Uri source,
          TextureLoadOptions = null, CancellationToken = default)
      You dispose the result. Reading runs in the background; the GPU part runs
      where the call is awaited from. Call them on the thread that uses the
      context (the user-interface thread, for a view's built-in drivers).
  Task<Stream> OpenModelAsGlbAsync(Uri source, CancellationToken = default)
      The model as one GLB with everything inside, for Gltf2 or for a file. A model of
      several files is packed into one in memory.

What is missing or wrong:
  FileNotFoundException   the file, the resource or the assembly is not there. For a
                          resource the message names the assembly and candidates.
  InvalidDataException    the file is not what it should be, or a .gltfjson cannot
                          be used (see below).

    byte[] bytes = await GraphicsAssets.ReadAllBytesAsync(
        new Uri("embedded://./(assembly).Assets.OpenSans-Regular.ttf"));
    session.Fonts.RegisterFont(bytes);                    // Imaging.Drawing
    Font font = Font.FromBytes(bytes);                    // Graphics3D.Text

MODELS: .glb, .gltf, .gltfjson
------------------------------
  .glb       Usually one file with everything inside. Prefer that: nothing below
             matters then. Some have pictures beside them (the models of a kit that
             share one), and those are side files as for a .gltf.
  .gltf      A JSON file with side files: buffers (.bin) and pictures.
             From the package: found by the paths the model uses.
             From resources: found beside the model, by the names the build gives.
  .gltfjson  Only for resources, and only when the side files are NOT beside the
             model: a small JSON file you write, which names the model and its
             files. Use its URI as the source.

A model of several files is packed into one GLB in memory before it is loaded, so a
picture that several models share is on the GPU once per model.

HOW THE BUILD NAMES A RESOURCE. RootNamespace, the folders and the file name, joined
with dots. In a FOLDER's name, each part between dots becomes an identifier: a
character that cannot be in one becomes "_", and one that cannot be first gets a "_" in
front ("1st" is "_1st", "two-part folder" is "two_part_folder", "v1.0" is "v1._0"); a
folder named "_" becomes "__". The FILE name is kept as it is. The helpers apply this
rule, so you write paths. Two things to avoid: a second dot in the name of a model or a
.gltfjson with side files (a resource name does not say where the folder ends, and the helper takes one
dot for the file name), and a file name such as wood.de.png (the build takes "de" for a
language and puts the file into another assembly).

THE .gltfjson FILE
------------------
    { "assembly": "MyApp.Models",
      "model": "chest.gltf",
      "files": { "textures/colormap.png": "shared/colormap.png" },
      "fileList": [ "chest.bin", "embedded://MyApp.Common/MyApp.Common.wood.png" ] }

  assembly   Optional. The name of the assembly that is searched; "." is the
             application's own. Without it: the assembly that holds the .gltfjson.
  model      The model.
  files      Optional. A path the model uses, and the entry it means.
  fileList   Optional. Entries only. Each path the model uses is matched to the entry
             whose resource name ends with it.
Both lists may be there; "files" decides for the paths it names. With neither, the
side files are taken from beside the model.

AN ENTRY (model, a value in files, an entry in fileList) is one of two things:
  * an embedded:// URI, which names its assembly and the full resource name;
  * a relative path. A bare name is ALWAYS a relative path: to name a resource by its
    full name, write it as embedded://.
A relative path is relative to the .gltfjson's own folder, and may use "..". When
"assembly" is given it is instead the end of a resource name in that assembly.

The four usual forms:

    { "model": "embedded://MyApp/MyApp.Assets.kit.chest.gltf",
      "files": { "chest.bin": "embedded://MyApp/MyApp.Assets.kit.chest.bin" } }

    { "assembly": "MyApp.Models", "model": "chest.gltf",
      "files": { "chest.bin": "chest.bin", "textures/map.png": "textures/map.png" } }

    { "model": "embedded://MyApp/MyApp.Assets.kit.chest.gltf",
      "fileList": [ "embedded://MyApp/MyApp.Assets.kit.chest.bin" ] }

    { "assembly": "MyApp.Models", "model": "chest.gltf",
      "fileList": [ "chest.bin", "textures/map.png" ] }

Nothing is guessed. An entry that matches no resource or several, a path of the model
that no entry covers or several do, and an assembly that is not there are an
InvalidDataException that names the path, the candidates and the assembly that was
searched. Nothing is ever taken from an assembly the file does not name.


CORE API REFERENCE
==================

ModelView : Control (sealed)
----------------------------
    <g:ModelView Source="embedded://./(assembly).Assets.chest.glb" AutoOrbit="True" />

Dependency properties:
  Uri Source                    The model. A new one replaces it and is framed.
  string AnimationClip          Null (default): the first clip when AutoPlay is
                                true, else none.
  bool AutoPlay                 Default true.
  bool AutoOrbit                Default false. The camera turns by itself until the
                                pointer first moves it.
  bool IsOrbitEnabled           Default true: pointer, wheel and two fingers move the
                                camera.
  Windows.UI.Color ClearColor   Default transparent: what is behind the element
                                shows round the model. A sky (Scene.ShowSky, off by
                                default) or a Scene.Skybox covers it.
  string DeviceUnavailableText  Shown in place of the model on a machine without a GPU
                                device. The default is an English sentence.
  bool IsModelLoaded            Read-only.
Properties:
  ModelSceneRenderer Scene      The scene inside: more models, the sun, the sky.
  WebGpuRenderView RenderView   The view inside: FrameDriver, DeviceOptions, ...
                                Leave its Renderer alone.
Events (user-interface thread):
  ModelLoaded                   Also when the model is back after a lost device.
  ModelFailed(SceneModelEventArgs: Model, Error)
It needs a size, as every view does (a Grid cell, or Width and Height). A model that
does not move costs a frame sixty times a second under the default driver; set
view.RenderView.FrameDriver = WebGpuFrameDriver.OnDemand, and the element asks for the
frames it needs. After changing Scene.Orbit or a SceneModel yourself, call
view.RenderView.Invalidate().

ModelSceneRenderer : GraphicsSceneRenderer
------------------------------------------
  SceneModel AddModel(Uri source, ModelLoadOptions options = null)
  SceneModel AddModel(string name, Func<Stream> open, ModelLoadOptions options = null)
      A .glb from anywhere, with everything inside. The function is called on a background thread, and again
      after the device was replaced: return a new stream each time.
  bool RemoveModel(SceneModel model)
  IReadOnlyList<SceneModel> Models
  OrbitController Orbit         The camera (Graphics3D's type). It stands still until
                                Orbit.SetAutoOrbit(true).
  void FrameAll()               Shows every model whole. It waits for the models that
                                are still loading, so call it right after AddModel.
  Vector3 SunDirection          The way the light travels.
  bool ShowSky                  Default false: the view's ClearColor behind the
                                models. True: the library's sky. The sky lights the
                                models either way.
  Uri Skybox                    A panorama (twice as wide as high; .hdr, JPEG XL or
                                an ordinary picture) in place of the sky,
                                whatever ShowSky says.
  event ModelLoaded, ModelFailed(SceneModelEventArgs)
      Raised on the thread that runs the frames. ModelFailed has a null Model when it
      is about the skybox.
AddModel does not throw for a missing or broken asset: that is a ModelFailed. The scene
remembers its models: after a lost device they load again by themselves, with their
Transform and clip. Derive from it to add passes of your own: override OnDraw and call
the base.

    private readonly ModelSceneRenderer _scene = new();
    ...
    SceneModel chest = _scene.AddModel(new Uri("ms-appx:///Assets/chest.glb"));
    chest.AnimationClip = "open";
    SceneModel cat = _scene.AddModel(new Uri("ms-appx:///Assets/cat.glb"));
    cat.Transform = Matrix4x4.CreateTranslation(2, 0, 0);
    _scene.FrameAll();
    View.Renderer = _scene;                       // before the view is loaded
    _input = new OrbitInput(View, _scene.Orbit);
    _input.Changed += (_, _) => View.Invalidate();   // for an OnDemand view

SceneModel (sealed; made by AddModel)
-------------------------------------
  string Name; Uri Source (null for a stream)
  Matrix4x4 Transform           Default identity.
  string AnimationClip          Null = none. An unknown name plays nothing.
  IReadOnlyList<string> AnimationNames     Empty until loaded.
  bool IsLoaded
  Model Model                   Graphics3D's model; null until loaded and after a lost
                                device. The scene owns it.

GraphicsSceneRenderer : IWebGpuRenderer (abstract)
--------------------------------------------------
Your own drawing with Graphics3D. It shares the view's device with a GraphicsContext,
keeps a depth texture, and opens and submits each frame.
  protected GraphicsContext Graphics       Null while not loaded.
  protected GpuTexture DepthTexture        The frame's size; attached to the frame.
  bool IsLoaded
  protected virtual void OnLoad(GraphicsContext graphics)
      Create pipelines and assets. Called again after a lost device.
  protected abstract void OnDraw(GraphicsFrame frame, float deltaSeconds)
      frame.BeginRenderPass(null) keeps the view's clear colour.
  protected virtual void OnOverlay(GfxCanvas canvas, GfxSize size)
      Skia over the frame, while the window is painted: no GPU objects here.
  protected virtual void OnUnload(string reason)
      Forget what OnLoad made; the base releases it. Also called, without an OnLoad, on
      a machine without a device: Graphics is null then.

    public sealed class CubeRenderer : GraphicsSceneRenderer
    {
        private MeshRenderer _meshes; private Mesh _cube; private LitMaterial _red;
        private readonly Camera _camera = new() { Position = new Vector3(3, 2, 4) };
        private float _angle;

        protected override void OnLoad(GraphicsContext graphics)
        {
            _meshes = graphics.CreateMeshRenderer();
            _cube = graphics.CreateMesh(MeshShapes.Cube(2f));
            _red = _meshes.CreateMaterial(Color4.Red);
        }

        protected override void OnDraw(GraphicsFrame frame, float deltaSeconds)
        {
            _angle += deltaSeconds;
            using RenderPass pass = frame.BeginRenderPass(null);
            _meshes.Begin(pass, _camera);
            _meshes.Draw(_cube, _red, Matrix4x4.CreateRotationY(_angle));
            _meshes.End();
        }
    }

OrbitInput : IDisposable (sealed)
---------------------------------
  OrbitInput(UIElement element, OrbitController controller)
  UIElement Element; OrbitController Controller; bool IsEnabled (true)
  event EventHandler Changed    Input moved the camera.
  void Dispose()
A drag turns; a drag with the right or middle button, or with Shift, moves sideways; the
wheel zooms; two fingers zoom and move. It captures the pointer, marks what it uses as
handled, and keeps a ScrollViewer around the element from taking the finger. ModelView
has one already.

DrawingView : GfxCanvasElement (sealed)
---------------------------------------
    <g:DrawingView Session="{x:Bind ViewModel.Session}" IsPlaying="True" />

Dependency properties:
  DrawingSession Session        The drawing. You create it and dispose it.
  bool IsPlaying                Default false: Time runs with the clock.
  double Time                   Seconds; the session's own Time, both ways. A session
                                that is set brings its time with it. Bind it TwoWay.
  double PlaybackRate           Default 1.0. Negative runs backwards.
  bool IsInputEnabled           Default true: the pointer draws strokes on the
                                session's active layer. A session without a layer takes
                                none.
The drawing is fitted into the element, over what is behind it; set the session's
SurfaceClearColor to fill the element. The element draws again whenever the session asks.
A session has no length, so nothing ends or loops by itself: set Time back.

    view.RegisterPropertyChangedCallback(DrawingView.TimeProperty, (_, _) =>
    {
        if (view.Time > 5) view.Time = 0;          // a loop of five seconds
    });

A layer's elements that you change behind the session's back (an element's own
properties, a layer's opacity) do not make the session ask: set session.Time, or call
view.Invalidate().


THREADS
=======
  * The elements' properties and events: the user-interface thread.
  * A renderer's OnLoad, OnDraw, OnUnload and the scene's events: the thread that runs
    the view's frames, which is the user-interface thread under the Continuous,
    PagePaced and OnDemand drivers.
  * Scenes read assets in the background. The GPU part of loading a model is done at the
    start of a frame, so a large model makes one long frame.
  * Under the Manual driver the view does not call its renderer: whoever opens a frame
    calls ((IWebGpuRenderer)renderer).OnRender(frame) before EndFrame.


COMMON PITFALLS TO AVOID
========================
  - Setting WebGpuRenderView.Renderer after the view was loaded: the renderer is never
    told about the device and draws nothing.
  - One renderer for two views. Make one for each.
  - Giving a scene model a ModelLoadOptions with a TextureCache: the cached textures
    belong to a device that may be replaced.
  - Expecting ClearColor to show behind the models with ShowSky or Skybox set.
  - Setting DrawingView.Time in XAML before Session: the session brings its own time.
    Write Session first.
  - Using a DrawingSession from another thread while a DrawingView shows it.
  - Handling neither ModelFailed nor the trace output, and wondering about an empty
    view: a missing asset is an event, not an exception.
  - Writing a full resource name into a .gltfjson without embedded:// in front.
  - Changing SunDirection in every frame: each new direction makes the sky again.


WHAT THE HELPERS DO NOT DO
==========================
Lights other than the sun, shadows, picking, effects and post-processing have no helper:
reach them through Scene, SceneModel.Model and a renderer of your own. There is no end
event and no loop for a drawing, and no synchronous form of the asset calls.


WORKING EXAMPLES ON GITHUB
==========================
  https://github.com/ellisnet/CodeBrix.Platform/tree/main/src/AddIns/Platform.UI.Graphics.Tests/Helpers
      The helpers' tests: every rule above, and the .gltfjson forms.
  https://github.com/ellisnet/CodeBrix.Platform/tree/main/src/UIReqs/Platform.UI.AddIn.Graphics.WebGpu/Features/WebGpu
      ModelView and DrawingView in a page written in XAML, with a finger.
  https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/WebGpuDemo
      A page that uses Graphics3D directly, without the helpers (Models), and the rest
      of WebGpuRenderView.


QUICK REFERENCE CARD
====================
xmlns:g="using:CodeBrix.Platform.UI.Graphics"
<g:ModelView Source="embedded://./(assembly).Assets.chest.glb" AnimationClip="open" AutoOrbit="True" />
<g:DrawingView Session="{x:Bind Session}" IsPlaying="True" Time="{x:Bind Seconds, Mode=TwoWay}" />
<g:WebGpuRenderView x:Name="View" Renderer="{x:Bind Scene}" />

ModelSceneRenderer   AddModel(uri | name, open)  RemoveModel  Models  Orbit  FrameAll()
                     SunDirection  ShowSky  Skybox  ModelLoaded  ModelFailed
SceneModel           Name  Source  Transform  AnimationClip  AnimationNames  IsLoaded  Model
GraphicsSceneRenderer OnLoad  OnDraw  OnOverlay  OnUnload  Graphics  DepthTexture  IsLoaded
OrbitInput           new(element, controller)  IsEnabled  Changed  Dispose()
GraphicsAssets       OpenAsync  ReadAllBytesAsync  LoadModelAsync  LoadTextureAsync
                     OpenModelAsGlbAsync
.gltfjson            { "assembly"?, "model", "files"?: { path: entry }, "fileList"?: [ entry ] }
                     entry = embedded://Assembly/Full.Name  |  relative/path

================================================================================
END OF AGENT-README
================================================================================
