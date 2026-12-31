# CodeBrix.Platform.Graphics

3D models and 2D animation for [CodeBrix.Platform](https://github.com/ellisnet/CodeBrix.Platform) applications.

```xml
<Page xmlns:g="using:CodeBrix.Platform.UI.Graphics">
  <Grid ColumnDefinitions="*,*">
    <g:ModelView Source="embedded://./(assembly).Assets.chest.glb" AutoOrbit="True" />
    <g:DrawingView Grid.Column="1" Session="{x:Bind ViewModel.Session}" IsPlaying="True" />
  </Grid>
</Page>
```

## What it brings

Three libraries, at versions that fit each other and the framework:

| Library | For |
|---|---|
| [CodeBrix.GraphicsCore.Graphics3D](https://github.com/ellisnet/CodeBrix.GraphicsCore) | 3D graphics over WebGPU: glTF models, physically based shading, lights, shadows, skies, effects |
| [CodeBrix.Graphics3D.Gltf2](https://github.com/ellisnet/CodeBrix.Graphics3D.Gltf2) | Reading, writing and building glTF files |
| [CodeBrix.Imaging.Drawing.GraphicsCore](https://github.com/ellisnet/CodeBrix.Imaging.Drawing) | 2D drawing and animation: layers, shapes, strokes, text, SVG, Lottie, keyframes |

And helpers that connect them to the framework:

| Helper | What it does |
|---|---|
| `ModelView` | An element that shows a glTF model: loads it, frames it, plays its clips, and lets the pointer turn it |
| `DrawingView` | An element that shows a `DrawingSession`: fits it, takes the pointer's strokes, and plays its time |
| `ModelSceneRenderer` | Several models in a `WebGpuRenderView`, lit by a sun, over the view's colour or under a sky; the scene is back by itself after a lost GPU device |
| `GraphicsSceneRenderer` | The base for your own drawing with Graphics3D: the device, a depth texture, the frame and its time |
| `OrbitInput` | Pointer, wheel and two fingers turn a camera |
| `GraphicsAssets` | Opens models with their side files, pictures and fonts, from embedded resources and from package files |

The two elements for drawing everything yourself, `GfxCanvasElement` (Skia) and `WebGpuRenderView` (WebGPU), are part of
the framework: an application that references `CodeBrix.Platform.ApacheLicenseForever` has both and needs no add-in for
them. They are in the same XAML namespace as the helpers.

## Several models

```csharp
var scene = new ModelSceneRenderer();
scene.AddModel(new Uri("ms-appx:///Assets/chest.glb")).AnimationClip = "open";
scene.AddModel(new Uri("ms-appx:///Assets/cat.glb")).Transform = Matrix4x4.CreateTranslation(2, 0, 0);
scene.FrameAll();
View.Renderer = scene;                       // a WebGpuRenderView, before it is loaded
var input = new OrbitInput(View, scene.Orbit);
```

## Assets

An asset is named by an `embedded://AssemblyName/Resource.Name` URI (a file compiled into an assembly) or an `ms-appx:///`
URI (a file of the application package). A `.gltf` with side files works from both; where its files are embedded somewhere
else, a small `.gltfjson` file says where.

The package's `AGENT-README.txt` documents the full API, the asset rules, the `.gltfjson` form, the threads and the
pitfalls.

License: Apache-2.0.
