================================================================================
AGENT-README: CodeBrix.Platform
A Guide for AI Coding Agents - CONSUMING the CodeBrix.Platform.ApacheLicenseForever,
CodeBrix.Platform.Runtime.ApacheLicenseForever and
CodeBrix.Platform.Runtime.{Linux,Windows,MacOS,FrameBuffer,
FrameBuffer.Emulated}.ApacheLicenseForever NuGet packages
================================================================================

This file covers the CORE framework package, the shared Skia runtime package and
the platform HEAD packages - everything an application needs to build and run
with no optional add-ins. Each optional add-in package produced by this
repository has its own AGENT-README.txt; the catalogue in INSTALLATION routes
you to it.

An application written for the earlier X11, Wayland, Win32 or WPF head
packages, or for the framework while it drew with SkiaSharp: read MIGRATING
FROM THE EARLIER HEADS AND SKIASHARP first.

OVERVIEW
========
CodeBrix.Platform is a cross-platform desktop UI application framework for
.NET 10 or later. You write your app ONCE using the WinUI XAML API surface (the
same "Microsoft.UI.Xaml.*" controls, XAML, code-behind, and data binding you
would use in a Windows App SDK app), and CodeBrix.Platform renders it natively
on Windows, Linux, and macOS desktops using a Skia-based rendering engine.

In short: one shared UI + business-logic codebase, multiple thin per-platform
"head" executables. A coding agent that understands this document can scaffold
a complete multi-platform CodeBrix.Platform application from scratch.

Key facts:
  - Target framework: net10.0, for every project and every head.
  - UI API surface: WinUI / Microsoft.UI.Xaml (controls, XAML, x:Bind, etc.).
  - Rendering: Skia, from the CodeBrix.GraphicsCore package. On the desktop
    heads it draws on the GPU (Skia's Graphite renderer on a WebGPU device:
    Vulkan on Linux, Direct3D 12 on Windows, Metal on macOS) and falls back to
    the CPU by itself; the frame buffer head draws on the CPU. The same package
    brings the HarfBuzz that shapes the text.
  - Windows, input and clipboard: SDL3, from the CodeBrix.Sdl3 package, on
    every desktop head.
  - Heads: Linux desktop (X11 and Wayland, one head), Linux frame buffer (no
    desktop), Windows, macOS.
  - Runtime identifiers: linux-x64, linux-arm64, linux-riscv64 (glibc-based
    distributions), win-x64, win-arm64, osx-arm64, osx-x64. There are no native
    libraries for 32-bit systems or for musl-based Linux.
  - Out of scope for this framework: WebAssembly/browser. Android is served by
    the separate CodeBrix.Android package family (not part of this package);
    iOS is not a target.

Provenance: CodeBrix.Platform is a fork of an upstream open-source
WinUI-compatible UI framework, re-namespaced and re-packaged under the CodeBrix
name. Framework-specific namespaces are "CodeBrix.Platform.*"; the WinUI/UWP
API surface keeps its standard "Microsoft.UI.*" / "Windows.*" namespaces. Do
NOT use the upstream project's namespaces or package ids - they do not exist
here. Full third-party attribution is in the THIRD-PARTY-NOTICES.txt that ships
in every package.

Source repository:        https://github.com/ellisnet/CodeBrix.Platform
Canonical reference app:  https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/JustBetweenUs

IMPORTANT: Throughout this guide, NuGet package NAMES carry a license suffix
(".ApacheLicenseForever", ".MitLicenseForever", or - for the LibVLC-based media
package - ".LgplLicenseForever") while NAMESPACES do NOT. For example, the
package "CodeBrix.Platform.ApacheLicenseForever" provides the namespaces
"CodeBrix.Platform.UI.*", "Microsoft.UI.Xaml.*", and so on. Do not confuse
package ids with namespaces. The suffix permanently binds that package id to
its license; every package in THIS file is Apache-2.0.

================================================================================

INSTALLATION
============
The packages this file covers. Reference them WITHOUT a version attribute
and let NuGet resolve the latest published version; the whole family is always
published together at one version.

  CodeBrix.Platform.ApacheLicenseForever                          [REQUIRED]
      THE core UI framework: the WinUI / Microsoft.UI.Xaml control set, the
      XAML runtime and source generator, layout, data binding, dispatching,
      windowing, storage/pickers/clipboard APIs, GfxCanvasElement (custom Skia
      drawing), the Toolkit helpers and the logging glue. Self-contained (it
      folds in the Foundation, WinRT, Dispatching, Toolkit and logging-adapter
      assemblies).
      Goes in: the .Core project (see WHICH PACKAGE GOES WHERE).

  CodeBrix.Platform.Runtime.ApacheLicenseForever                  [transitive]
      The shared Skia runtime beneath every head (DesktopHost base class, the
      SDL3 window host of the desktop heads, UseRenderer, FontFamilyHelper).
      Flows in automatically beneath each head package.
      NEVER reference it directly.

  Platform HEAD packages - reference EXACTLY ONE, in each head project:

  CodeBrix.Platform.Runtime.Linux.ApacheLicenseForever              Linux desktop (X11 and Wayland)
  CodeBrix.Platform.Runtime.Windows.ApacheLicenseForever            Windows desktop
  CodeBrix.Platform.Runtime.MacOS.ApacheLicenseForever              macOS (Apple Silicon + Intel)
  CodeBrix.Platform.Runtime.FrameBuffer.ApacheLicenseForever        Linux framebuffer (no desktop; kiosk/embedded)

  CodeBrix.Platform.Runtime.FrameBuffer.Emulated.ApacheLicenseForever
      Used by CodeBrix.Develop when debugging a FrameBuffer app in its
      emulator; NEVER reference it directly. (The IDE swaps it in for the real
      FrameBuffer package at build time; your csproj is never modified.) It
      surfaces the same UseLinuxFrameBuffer() bootstrap and builder API.

    dotnet add package CodeBrix.Platform.ApacheLicenseForever            # in .Core
    dotnet add package CodeBrix.Platform.Runtime.Linux.ApacheLicenseForever   # in ONE head

WHICH ONE DO I REFERENCE: the core package in .Core, exactly one head package
per head project, nothing else from this list. A head package brings the core
and the base runtime in transitively, plus buildTransitive targets that set
CodeBrixRuntimeIdentifier=Skia and the head's compilation constants for you.

License: Apache-2.0 (every package above).

NuGet dependencies (by id, all automatic): the head packages depend on
CodeBrix.Platform.Runtime.ApacheLicenseForever and
CodeBrix.Platform.ApacheLicenseForever. The core package and the Skia runtime
depend on CodeBrix.GraphicsCore.ApacheLicenseForever (the API of Skia, HarfBuzz
and WebGPU, without a native library), and the Skia runtime also on
CodeBrix.Sdl3.ZlibLicenseForever (windows). The native libraries arrive with
the head: each head package depends on the CodeBrix.GraphicsCore platform
packages of its operating system, and CodeBrix.Sdl3 carries its own. So the
head package is all a head project references: do not add GraphicsCore packages
to an application. Standard Microsoft.Extensions.* packages are used as-is.

A project that uses Skia types but has no head - a unit-test project of a
library, for example - gets no native library that way: the first Skia call then
throws a GraphicsCoreNativeLibraryException that names the package to add. Add
the platform packages to it yourself, one per system the tests run on:
CodeBrix.GraphicsCore.LinuxX64.ApacheLicenseForever, .LinuxArm64, .LinuxRiscv64,
.WindowsX64, .WindowsArm64, .MacOSArm64, .MacOSX64.

Requirements per head:
  - Linux:       a desktop session, X11 or Wayland, on a glibc-based
                 distribution (glibc 2.28 or later on x64 and arm64, 2.39 or
                 later on riscv64), and libfontconfig. Drawing on the GPU needs
                 a Vulkan loader and driver (Debian: libvulkan1 and
                 mesa-vulkan-drivers, or the GPU vendor's driver); without one
                 the head draws on the CPU. The file pickers need a session bus
                 and a desktop portal (xdg-desktop-portal with a backend for
                 the desktop). On a Wayland compositor that does not draw title
                 bars itself (GNOME, for one) the title bar comes from the
                 system's libdecor (packages "libdecor-0-0" +
                 "libdecor-0-plugin-1-gtk").
  - Windows:     a Direct3D 12 GPU for drawing on the GPU (every Windows 11 PC
                 has one); without one the head draws on the CPU. No Visual C++
                 redistributable. Main must be synchronous and [STAThread]
                 (see THE BOOTSTRAP).
  - macOS:       macOS 12 or later. Metal draws the windows. The package also
                 contains a small native universal (arm64 + x86_64) dylib.
  - FrameBuffer: Linux with no desktop, with the same glibc and libfontconfig
                 requirement. P/Invokes the distro's libinput and libxkbcommon
                 for input, and draws on the CPU into the framebuffer device
                 (/dev/fb0). No GPU driver is needed, except by a
                 GLCanvasElement (Graphics3DGL add-in). The process must be
                 able to open the framebuffer device and the input devices
                 (/dev/input/*) - on a Debian-family system that typically
                 means membership of the "video" and "input" groups, or running
                 as the console user.

OTHER PACKAGES FROM THIS REPOSITORY (not covered here)
-----------------------------------------------------
Optional add-ins for CodeBrix.Platform apps. Each goes in the .Core project
(see OPTIONAL FEATURE PACKAGES). One line each; read the linked file for the
API, usage and pitfalls.

  CodeBrix.Platform.Graphics3DGL.ApacheLicenseForever      Apache-2.0
      OpenGL 3D surface (GLCanvasElement) composited into the Skia scene.
      see src/AddIns/Platform.UI.Graphics3DGL/AGENT-README.txt
  CodeBrix.Platform.Lottie.ApacheLicenseForever            Apache-2.0
      Lottie / Skottie vector animation playback in XAML.
      see src/AddIns/Platform.UI.Lottie/AGENT-README.txt
  CodeBrix.Platform.Svg.ApacheLicenseForever               Apache-2.0
      SvgImageSource on Skia targets (CodeBrix.GraphicsCore.Svg.
      ApacheLicenseForever comes with it as a package dependency).
      see src/AddIns/Platform.UI.Svg/AGENT-README.txt
  CodeBrix.Platform.SkiaSharp.Views.MitLicenseForever      MIT
      SKXamlCanvas for applications that draw with SkiaSharp itself. The only
      package of the family that uses SkiaSharp; nothing else depends on it.
      Drawing with the framework's own Skia needs no add-in: see CUSTOM SKIA
      DRAWING below.
      see src/AddIns/CodeBrix.Platform.SkiaSharp.Views/AGENT-README.txt
  CodeBrix.Platform.MediaPlayer.LgplLicenseForever         LGPL-2.1-or-later
      MediaPlayerElement audio/video playback via LibVLC on the Linux, Windows
      and FrameBuffer heads (macOS has built-in media support).
      The only copyleft (LGPL) package in the family.
      see src/AddIns/Platform.UI.MediaPlayer/AGENT-README.txt
  CodeBrix.Platform.AdvancedTextEdit.ApacheLicenseForever  Apache-2.0
      Full code/text editor control (syntax highlighting, folding, completion).
      see src/AddIns/Platform.UI.AdvancedTextEdit/AGENT-README.txt
  CodeBrix.Platform.AppSettings.ApacheLicenseForever       Apache-2.0
      Application settings store (JSON values in one portable SQLite file);
      the only add-in that is not a UI control.
      see src/AddIns/Platform.AppSettings/AGENT-README.txt
  CodeBrix.Platform.AudioPlayer.ApacheLicenseForever       Apache-2.0
      AudioPlayer / MidiPlayer / SoundEffect - fully managed audio on all heads.
      see src/AddIns/Platform.UI.AudioPlayer/AGENT-README.txt
  CodeBrix.Platform.CommandBar.ApacheLicenseForever        Apache-2.0
      Tool bar / command bar family (ToolBarTray, ToolBar, ToolButton, ...)
      bound to view-model commands; brings the Svg add-in for SVG icons.
      see src/AddIns/Platform.UI.CommandBar/AGENT-README.txt
  CodeBrix.Platform.FlexPanel.ApacheLicenseForever         Apache-2.0
      CSS flexbox-style XAML layout panel.
      see src/AddIns/Platform.UI.FlexPanel/AGENT-README.txt
  CodeBrix.Platform.PlotterView.ApacheLicenseForever       Apache-2.0
      Chart view hosting a CodeBrix.Plotter PlotModel with full interaction.
      see src/AddIns/Platform.UI.PlotterView/AGENT-README.txt
  CodeBrix.Platform.TerminalView.ApacheLicenseForever      Apache-2.0
      Terminal emulator control (VT100/xterm) on a Skia surface.
      see src/AddIns/Platform.UI.TerminalView/AGENT-README.txt
  CodeBrix.Platform.TextLayout.ApacheLicenseForever        Apache-2.0
      Text shaping/bidi/caret/hit-test/outline API with no XAML required.
      see src/AddIns/Platform.UI.TextLayout/AGENT-README.txt
  CodeBrix.Platform.VideoPlayer.ApacheLicenseForever       Apache-2.0
      VideoPlayer - AV1 video from WebM/Matroska and .cbv files, on all heads,
      on the GPU where the head can give one, off the UI thread unless told
      otherwise (ComposeOffThread). AV1 and Opus decoding arrive as
      separate packages the application registers.
      see src/AddIns/Platform.UI.VideoPlayer/AGENT-README.txt
  CodeBrix.Platform.Graphics.ApacheLicenseForever          Apache-2.0
      3D models and 2D animation: the elements ModelView (a glTF model with one
      line of XAML) and DrawingView (a drawing, with its time and its strokes),
      helpers for 3D scenes, and the libraries for 3D graphics, glTF and 2D
      drawing. The two elements for drawing yourself are in the core package:
      GfxCanvasElement (see CUSTOM SKIA DRAWING) and WebGpuRenderView (see WEBGPU
      RENDERING).
      see src/AddIns/Platform.UI.Graphics/AGENT-README.txt
  CodeBrix.Platform.WebView.ApacheLicenseForever           Apache-2.0
      Makes the WebView2 control work on every head (WPE WebKit on Linux).
      see src/AddIns/Platform.UI.WebView/AGENT-README.txt

Test head for UI tests (in a .PlayTests TEST project only - never in .Core or
in a head project):

  CodeBrix.Platform.PlayTest.ApacheLicenseForever          Apache-2.0
      Test head: runs the application's real XAML, view models and services
      offscreen on a fixed virtual Skia screen, driven through a
      Playwright-style C# locator / action / assertion API.
      see src/Platform.UI.Runtime.PlayTest/AGENT-README.txt
  CodeBrix.Platform.PlayTest.OpenGL.ApacheLicenseForever   Apache-2.0
      Gives the PlayTest head real OpenGL contexts, so Graphics3DGL content
      renders in PlayTests; referenced beside the PlayTest package.
      see src/Platform.UI.Runtime.PlayTest.OpenGL/AGENT-README.txt
  CodeBrix.Platform.PlayTest.Graphics.ApacheLicenseForever Apache-2.0
      Gives the PlayTest head real WebGPU devices, so WebGpuRenderView
      content renders in PlayTests; referenced beside the PlayTest package.
      see src/Platform.UI.Runtime.PlayTest.Graphics/AGENT-README.txt

Toolkits for Microsoft's OWN UI frameworks (NOT for CodeBrix.Platform apps;
they share no build-time code with the framework above):

  CodeBrix.Platform.WinUI.ApacheLicenseForever,
  CodeBrix.Platform.WinUI.Skia.ApacheLicenseForever,
  CodeBrix.Platform.WinUI.Lottie.ApacheLicenseForever      Apache-2.0
      Helper toolkits for native WinUI 3 / Windows App SDK apps (MVVM
      foundation; Skia-rendered image and Lottie controls).
      see src-platforms/Platform.WinUI/AGENT-README.txt
  CodeBrix.Platform.WPF.ApacheLicenseForever               Apache-2.0
      Helper toolkit for native WPF apps.
      see src-platforms/Platform.WPF/AGENT-README.txt
  CodeBrix.Platform.Mobile.ApacheLicenseForever            Apache-2.0
      Helper toolkit for .NET MAUI apps.
      see src-platforms/Platform.Mobile/AGENT-README.txt

Companion packages used by the reference app (NOT produced by this repo):

  Microsoft.Extensions.Hosting              (.Core - generic host / DI)
  Microsoft.Extensions.Logging.Console      (.Core - console logging in DEBUG)
  CodeBrix.Platform.Fonts.OpenSans.ApacheLicenseForever  (.Core - bundled font)

================================================================================

KEY NAMESPACES / USINGS
=======================
Your UI code is written against the WinUI API surface:

    using Microsoft.UI.Xaml;                       // Application, Window, FrameworkElement
    using Microsoft.UI.Xaml.Controls;              // Page, Frame, Button, TextBox, ContentDialog, ...
    using Microsoft.UI.Xaml.Navigation;            // navigation event args
    using Microsoft.UI.Xaml.Data;                  // IValueConverter, binding
    using Microsoft.UI.Xaml.Media;                 // brushes, transforms, FontFamily
    using Microsoft.UI.Dispatching;                // DispatcherQueue
    using Microsoft.UI.Windowing;                  // AppWindow, OverlappedPresenter
    using Windows.UI;                              // Colors, Color
    using Windows.Storage;                         // StorageFile, StorageFolder
    using Windows.Storage.Pickers;                 // FileOpenPicker, FileSavePicker, FolderPicker
    using Windows.ApplicationModel.DataTransfer;   // Clipboard, DataPackage
    using Windows.Graphics.Display;                // DisplayOrientations (FrameBuffer head)

CodeBrix.Platform-specific entry points:

    using CodeBrix.Platform.UI.Hosting;            // CodeBrixPlatformHostBuilder, CodeBrixPlatformHost,
                                                   // .Use...() methods, HostRenderer, LinuxHostBuilder,
                                                   // LinuxVideoDriver, WindowsHostBuilder,
                                                   // DirectGpuRenderingMode
    using CodeBrix.Platform.UI.Graphics;           // GfxCanvasElement (custom Skia drawing)
    using CodeBrix.GraphicsCore.Skia;              // GfxCanvas, GfxPaint, GfxImage, ... (the framework's Skia)
    using CodeBrix.Platform.UI.Runtime;            // MacOSHostBuilder, FramebufferHostBuilder,
                                                   // FilePickerOptions, FolderPickerOptions,
                                                   // SoftwareKeyboardOptions, SoftwareKeyHeight,
                                                   // UserInterfaceScale, DesktopHost
    using CodeBrix.Platform.UI.Runtime.Linux.FrameBuffer;  // FrameBufferHost (FrameBuffer head only)
    // CodeBrix.Platform.UI.FeatureConfiguration            -> framework-wide settings
    // CodeBrix.Platform.UI.Xaml.Media.FontFamilyHelper     -> font preloading
    // CodeBrix.Platform.Extensions.LogExtensionPoint       -> logging bridge
    // CodeBrix.Platform.UI.Adapter.Microsoft.Extensions.Logging.LoggingAdapter
    // CodeBrix.Platform.UI.Toolkit                         -> ElevatedView, StorageFileHelper
    // CodeBrix.Platform.UI.Converters                      -> *ToVisibilityConverter and friends
    // CodeBrix.Platform.Diagnostics.UI                     -> DiagnosticsOverlay
    // CodeBrix.Platform.UI.Markup                          -> FromJsonExtension

XAML namespace URIs (in .xaml files) are the standard WinUI ones:

    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"

Toolkit types in XAML: xmlns:toolkit="using:CodeBrix.Platform.UI.Toolkit",
xmlns:conv="using:CodeBrix.Platform.UI.Converters".

================================================================================

THE BIG PICTURE: PROJECT ARCHITECTURE
=====================================
A CodeBrix.Platform solution is built from three kinds of projects. This is THE
canonical structure; follow it exactly.

  1. THE .Core PROJECT  (a net10.0 class library)
     - Holds your application logic, view models, services, and ALL of your
       NuGet package references for the UI framework and its add-ins.
     - This is where "CodeBrix.Platform.ApacheLicenseForever" (the framework
       itself) and any optional add-in packages are referenced.
     - It does NOT reference any platform "head" package.

  2. THE .UI SHARED PROJECT  (an MSBuild "Shared Project": .shproj + .projitems)
     - Holds the shared XAML: App.xaml, App.xaml.cs, and your Views
       (e.g. Views/MainPage.xaml + MainPage.xaml.cs).
     - A Shared Project is NOT compiled on its own. Its files are compiled INTO
       each head project that imports its .projitems file.

  3. ONE .<Platform> HEAD PROJECT PER TARGET  (a net10.0 executable, OutputType=Exe)
     - One per platform you ship: Linux, Windows, MacOS, LinuxFrameBuffer.
       (The names matter - see "PROJECT & HEAD NAMING" below. The Windows head
       needs one extra line in its project file.)
     - Each head is tiny: it imports the .UI shared project, references the
       .Core project, references EXACTLY ONE platform "head" NuGet package, and
       contains a Program.cs with the startup bootstrap.

Dependency flow (arrows = "references"):

      Head (Exe)  -->  .Core (library)  -->  framework + add-in packages
         |
         +-->  imports .UI shared project (.projitems)  -->  App.xaml + Views
         |
         +-->  references exactly ONE platform head package
                 (e.g. CodeBrix.Platform.Runtime.Linux.ApacheLicenseForever)

Why this split? The framework, your view models, and your XAML are 100% shared.
Only the head project and its single head package change per platform. Adding a
new platform target = adding one more thin head project.

================================================================================

PROJECT & HEAD NAMING
=====================
Name projects so they never collide with an SDK namespace, stay distinct from
each other and from the solution file, and read clearly. The layout below is
canonical - follow it.

THE RULE THAT MATTERS MOST: never let a head project's ROOT NAMESPACE contain a
segment that matches a top-level SDK namespace your code uses unqualified -
above all "Windows" (the root of the WinRT "Windows.*" namespaces), and also
"System". The root namespace defaults to the project's name, and the code
generated for the XAML creates it. A head named "MyApp.Windows" would therefore
get a "MyApp.Windows" namespace, which SHADOWS the global "Windows" namespace:
an inline reference such as "Windows.System.VirtualKey" in shared code then
binds to "MyApp.Windows" and fails to compile with CS0234 - on that ONE head
only, which is baffling to diagnose. (A "using Windows.System;" directive still
resolves globally, so the breakage is inconsistent and easy to miss.)

So the Windows head's project file sets a root namespace of its own:

    <RootNamespace>MyApp.WindowsHead</RootNamespace>

Not "MyApp.Windows", for the reason above, and not plain "MyApp" either: that is
the .Core project's root namespace, both projects generate a class
GlobalStaticResources in it, and the compiler warns with CS0436 (an error under
TreatWarningsAsErrors). The other heads need no RootNamespace line.

Also keep every project name distinct from the solution file's base name (a
"MyApp.Linux.csproj" sitting next to a "MyApp.Linux.slnx" is confusing), and
use the exact casing shown below.

RECOMMENDED LAYOUT (for an app named "MyApp"):

  1) CodeBrix.Platform (Skia-based) projects.
     Put these under a "CodeBrixPlatform" solution folder when the solution also
     contains native or .NET MAUI heads:

       MyApp.Core             shared class library: view models, services, and the
                              framework + add-in package references (NOT a head)
       MyApp.UI               shared PROJECT (.shproj/.projitems, NOT an assembly):
                              App.xaml + the Views/XAML  (see note below)
       MyApp.Linux            Linux desktop head (X11 and Wayland)
       MyApp.LinuxFrameBuffer Linux framebuffer head
       MyApp.MacOS            macOS head
       MyApp.Windows          Windows head (with the RootNamespace line above)

     Why .UI is a shared project and not folded into .Core: the CodeBrix.Platform
     XAML source-generator + build-task wiring does NOT flow across a
     ProjectReference. The XAML must be compiled INTO each head, which is exactly
     what a Shared Project (its .projitems imported by each head) does and a
     referenced .Core assembly cannot. Do not "tidy" the Views into .Core.

  2) .NET MAUI project.
     Put it under a "Mobile" solution folder when the solution also contains
     non-mobile heads:

       MyApp.Mobile           the .NET MAUI head

  3) Native (neither CodeBrix.Platform nor MAUI) heads:

       MyApp.WinUI            native WinUI 3 head
       MyApp.Wpf              native WPF head

OPTIONAL SUGGESTIONS:
  - If a solution has several native heads and you want them grouped, a "Native"
    solution folder for MyApp.WinUI / MyApp.Wpf is one option - but it is not
    required, and keeping them at the solution root is equally fine.
  - If you ever hit another namespace collision you cannot resolve by renaming,
    give the affected head a <RootNamespace> of its own that differs from the
    .Core project's (as the Windows head does). Use this as a targeted fix for a
    specific collision, not as a blanket policy across all heads.

================================================================================

WHICH PACKAGE GOES WHERE  (the single most important rule)
==========================================================
  - The .Core project references the FRAMEWORK package, every ADD-IN package
    you use, and your companion packages. It NEVER references a head package.
  - Each HEAD project references EXACTLY ONE platform head package, plus the
    .Core project, plus the .UI shared project. It adds NOTHING else
    UI-related: no add-in packages, no second head package. Add-ins (including
    the MediaPlayer and WebView add-ins) are referenced ONCE, in .Core; every
    head inherits them and each add-in activates itself on the heads it
    supports.
  - The ONLY non-CodeBrix package a head project may need is one an add-in's
    own AGENT-README tells you to put there (for example a native runtime
    redistributable for Windows). Never decide that on your own.

If you put a head package in .Core, or more than one head package in a single
head project, the build will be wrong. One head project == one head package.

================================================================================

OPTIONAL FEATURE PACKAGES - HOW TO ADD THEM
===========================================
Each optional capability is one (or two) package references in the .Core
project - never in a head project. Every add-in package:

  - is referenced once, in .Core, WITHOUT a version attribute;
  - flows to every head transitively; an add-in that only works on some heads
    is inert on the others (it never breaks a build);
  - brings its own package dependencies in automatically (a sibling CodeBrix
    library, for example CodeBrix.GraphicsCore.Svg.ApacheLicenseForever with
    Svg) - the add-in's AGENT-README says which, and names any companion
    package YOU must add alongside it;
  - ships at the same version as the rest of the family, and needs a core of
    the same generation (several add-ins implement internal framework seams).

Some add-ins need a system-installed engine on Linux (WebView: WPE WebKit;
MediaPlayer: libvlc) - the add-in's AGENT-README gives the exact apt command.
Read the add-in's file before adding it; this file does not repeat that detail.

A bundled font is added the same way (CodeBrix.Platform.Fonts.OpenSans.
ApacheLicenseForever in .Core), then selected with
FeatureConfiguration.Font.DefaultTextFontFamily - see FONTS below.

================================================================================

SETTING UP A NEW APP - STEP BY STEP
===================================
The following creates a JustBetweenUs-style solution. Replace "MyApp" with your
application name.

STEP 1 - Create the solution and the .Core library:

    dotnet new sln -n MyApp
    dotnet new classlib -n MyApp.Core --framework net10.0
    cd MyApp.Core
    dotnet add package CodeBrix.Platform.ApacheLicenseForever
    # add optional add-in packages here as needed (see their AGENT-READMEs)
    cd ..

STEP 2 - Create the .UI Shared Project (App.xaml + Views). A Shared Project is a
".shproj" with a sibling ".projitems". See "THE .UI SHARED PROJECT" below for
the exact file contents to create (App.xaml, App.xaml.cs, Views/MainPage.xaml,
Views/MainPage.xaml.cs, the .projitems, and the .shproj).

STEP 3 - Create one head project per target. For the Linux desktop head:

    dotnet new console -n MyApp.Linux --framework net10.0
    cd MyApp.Linux
    dotnet add package CodeBrix.Platform.Runtime.Linux.ApacheLicenseForever
    dotnet add reference ../MyApp.Core/MyApp.Core.csproj
    cd ..

Then edit the head .csproj (see "THE PLATFORM HEAD PROJECTS") to: set
OutputType=Exe, add the HAS_CODEBRIX defines, declare .xaml as <Page> items, and
import the .UI .projitems. Replace the generated Program.cs with the bootstrap
(see "THE BOOTSTRAP").

STEP 4 - Repeat STEP 3 for each additional platform, changing only the project
name, the head package and the ".Use...()" call in Program.cs - and adding the
RootNamespace line to the Windows head (see "PROJECT & HEAD NAMING").

STEP 5 - Build and run a head:

    dotnet build MyApp.Linux/MyApp.Linux.csproj
    dotnet run --project MyApp.Linux/MyApp.Linux.csproj

================================================================================

THE .Core PROJECT  (class library)
==================================
Holds app logic + ALL framework/add-in package references. Example .csproj:

    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <TargetFramework>net10.0</TargetFramework>
        <RootNamespace>MyApp</RootNamespace>
        <!-- CodeBrix.Platform uses these for internal conditional compilation -->
        <DefineConstants>$(DefineConstants);HAS_CODEBRIX;HAS_CODEBRIX_WINUI</DefineConstants>
      </PropertyGroup>

      <ItemGroup>
        <PackageReference Include="Microsoft.Extensions.Hosting" />
        <PackageReference Include="Microsoft.Extensions.Logging.Console" />

        <!-- The core UI framework (REQUIRED) -->
        <PackageReference Include="CodeBrix.Platform.ApacheLicenseForever" />

        <!-- Optional add-ins - include only what you use, e.g.: -->
        <PackageReference Include="CodeBrix.Platform.WebView.ApacheLicenseForever" />
        <!-- Optional bundled font: -->
        <PackageReference Include="CodeBrix.Platform.Fonts.OpenSans.ApacheLicenseForever" />
      </ItemGroup>
    </Project>

Put your view models, services, and non-UI logic here. In the reference app the
view models are plain C# classes (e.g. MainViewModel) that the XAML binds to.

================================================================================

THE .UI SHARED PROJECT  (.shproj + .projitems)
==============================================
This is a Visual Studio "Shared Project". It is two files plus your XAML. Its
contents are compiled into whichever head imports the .projitems.

(A) MyApp.UI.projitems - lists the shared files. Note that each XAML file is a
<Page> with Generator "MSBuild:Compile", and each code-behind is <Compile> with
<DependentUpon>:

    <?xml version="1.0" encoding="utf-8"?>
    <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
      <PropertyGroup>
        <HasSharedItems>true</HasSharedItems>
        <SharedGUID>PUT-A-NEW-GUID-HERE</SharedGUID>
      </PropertyGroup>
      <PropertyGroup Label="Configuration">
        <Import_RootNamespace>MyApp.UI</Import_RootNamespace>
      </PropertyGroup>
      <ItemGroup>
        <Page Include="$(MSBuildThisFileDirectory)App.xaml">
          <SubType>Designer</SubType>
          <Generator>MSBuild:Compile</Generator>
        </Page>
        <Page Include="$(MSBuildThisFileDirectory)Views\MainPage.xaml">
          <SubType>Designer</SubType>
          <Generator>MSBuild:Compile</Generator>
        </Page>
      </ItemGroup>
      <ItemGroup>
        <Compile Include="$(MSBuildThisFileDirectory)App.xaml.cs">
          <DependentUpon>App.xaml</DependentUpon>
        </Compile>
        <Compile Include="$(MSBuildThisFileDirectory)Views\MainPage.xaml.cs">
          <DependentUpon>MainPage.xaml</DependentUpon>
        </Compile>
      </ItemGroup>
    </Project>

(B) MyApp.UI.shproj - the Visual Studio wrapper (lets the IDE open the shared
project). It imports the .projitems and the CodeSharing targets:

    <?xml version="1.0" encoding="utf-8"?>
    <Project ToolsVersion="15.0" xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
      <PropertyGroup Label="Globals">
        <ProjectGuid>PUT-THE-SAME-GUID-HERE</ProjectGuid>
        <MinimumVisualStudioVersion>14.0</MinimumVisualStudioVersion>
      </PropertyGroup>
      <Import Project="$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props" Condition="Exists('$(MSBuildExtensionsPath)\$(MSBuildToolsVersion)\Microsoft.Common.props')" />
      <Import Project="$(MSBuildExtensionsPath32)\Microsoft\VisualStudio\v$(VisualStudioVersion)\CodeSharing\Microsoft.CodeSharing.Common.Default.props" />
      <Import Project="$(MSBuildExtensionsPath32)\Microsoft\VisualStudio\v$(VisualStudioVersion)\CodeSharing\Microsoft.CodeSharing.Common.props" />
      <PropertyGroup />
      <Import Project="MyApp.UI.projitems" Label="Shared" />
      <Import Project="$(MSBuildExtensionsPath32)\Microsoft\VisualStudio\v$(VisualStudioVersion)\CodeSharing\Microsoft.CodeSharing.CSharp.targets" />
    </Project>

(C) App.xaml - the application's resource dictionary root (WinUI style):

    <Application
        x:Class="MyApp.App"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    </Application>

(D) App.xaml.cs - see "APP.XAML.CS PATTERNS" below for the full, exact pattern.

(E) Views/MainPage.xaml + Views/MainPage.xaml.cs - a normal WinUI Page. Bind to
your view models from .Core.

================================================================================

THE PLATFORM HEAD PROJECTS  (one Exe per target)
================================================
Every head project is nearly identical. The ONLY differences between heads are
(1) the single head package referenced, (2) the ".Use...()" call in Program.cs,
and (3) one extra property on the Windows head. A standard head:

    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <TargetFramework>net10.0</TargetFramework>
        <OutputType>Exe</OutputType>
        <DefineConstants>$(DefineConstants);HAS_CODEBRIX;HAS_CODEBRIX_WINUI</DefineConstants>
      </PropertyGroup>

      <!-- Treat .xaml files as CodeBrix.Platform XAML pages -->
      <ItemGroup>
        <Page Include="**\*.xaml" Exclude="bin\**\*.xaml;obj\**\*.xaml" />
        <None Remove="**\*.xaml" />
      </ItemGroup>

      <!-- Pull in the shared App.xaml + Views -->
      <Import Project="..\MyApp.UI\MyApp.UI.projitems" Label="Shared" />

      <ItemGroup>
        <ProjectReference Include="..\MyApp.Core\MyApp.Core.csproj" />
      </ItemGroup>

      <!-- EXACTLY ONE platform head package (this one = Linux desktop): -->
      <ItemGroup>
        <PackageReference Include="CodeBrix.Platform.Runtime.Linux.ApacheLicenseForever" />
      </ItemGroup>
    </Project>

For the OTHER heads, change the head package line:

    Windows:              CodeBrix.Platform.Runtime.Windows.ApacheLicenseForever
    macOS:                CodeBrix.Platform.Runtime.MacOS.ApacheLicenseForever
    Linux (framebuffer):  CodeBrix.Platform.Runtime.FrameBuffer.ApacheLicenseForever

The WINDOWS head also sets its root namespace. Without the property the default
(MyApp.Windows) would make "Windows.UI..." in the application's code mean that
namespace, and the .Core project's own root namespace (MyApp) would duplicate
generated types:

    <PropertyGroup>
      <TargetFramework>net10.0</TargetFramework>
      <OutputType>Exe</OutputType>
      <RootNamespace>MyApp.WindowsHead</RootNamespace>
      <DefineConstants>$(DefineConstants);HAS_CODEBRIX;HAS_CODEBRIX_WINUI</DefineConstants>
    </PropertyGroup>
    ...
    <PackageReference Include="CodeBrix.Platform.Runtime.Windows.ApacheLicenseForever" />

It is plain net10.0 like the others: no net10.0-windows, no UseWPF, no
UseWindowsForms. An application whose console window is not wanted on Windows
sets OutputType to WinExe in that head.

================================================================================

THE BOOTSTRAP  (Program.cs in each head)
========================================
Every head has the same shape: create the host builder, supply your App, select
the platform with a ".Use...()" call, build, and run. The host builder type is
"CodeBrixPlatformHostBuilder" in namespace "CodeBrix.Platform.UI.Hosting".

Every head, whatever the platform:

    using CodeBrix.Platform.UI.Hosting;
    using System;

    namespace MyApp;

    internal class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            App.InitializeLogging();

            var host = CodeBrixPlatformHostBuilder.Create()
                .App(() => new App())
                .UseLinux()   // <-- platform selector; see table below
                .Build();

            host.Run();
        }
    }

Keep Main synchronous and marked [STAThread], exactly as above. On Windows, web
views and dragging between applications need a UI thread in a single-threaded COM
apartment, and on an "async Task Main" the attribute is ignored. The desktop
heads run the UI on the thread that calls Run(), which must be the process's
main thread; Run() returns when the last window has closed.

--- PLATFORM SELECTOR TABLE (the ".Use...()" method per head) ---

  Platform target        Head package (suffix)                 Bootstrap call
  ---------------------   -----------------------------------   ----------------------
  Linux desktop           ...Runtime.Linux...                   .UseLinux()
  Windows                 ...Runtime.Windows...                 .UseWindows()
  macOS                   ...Runtime.MacOS...                   .UseMacOS()
  Linux (framebuffer)     ...Runtime.FrameBuffer...             .UseLinuxFrameBuffer()

  These ".Use...()" methods are all extension methods in the
  "CodeBrix.Platform.UI.Hosting" namespace, surfaced by the corresponding head
  package. A head sees only the one ".Use...()" method that matches its package.
  Every one also has an overload taking a configuration lambda - see
  PER-HEAD CONFIGURATION in the CORE API REFERENCE.

================================================================================

CORE API REFERENCE
==================

HOST BUILDER (namespace CodeBrix.Platform.UI.Hosting)
-----------------------------------------------------

    public class CodeBrixPlatformHostBuilder : ICodeBrixPlatformHostBuilder
    {
        public static CodeBrixPlatformHostBuilder Create();
        public CodeBrixPlatformHost Build();
    }

    public interface ICodeBrixPlatformHostBuilder
    {
        CodeBrixPlatformHost Build();
    }

    // extension methods (class CodeBrixPlatformHostBuilderExtensions)
    ICodeBrixPlatformHostBuilder App<TApplication>(Func<TApplication> appBuilder)
        where TApplication : Microsoft.UI.Xaml.Application
    ICodeBrixPlatformHostBuilder AfterInit(Action action)
        // runs after the host is initialized and BEFORE the run loop starts
    ICodeBrixPlatformHostBuilder RestrictToEmbeddedFonts()
        // text uses only the fonts the app ships (see below)
    ICodeBrixPlatformHostBuilder UseDirectGpuRenderingMode()    // EXPERIMENTAL

    // extension method (class HostRendererExtensions, in the Skia runtime
    // package, so every head has it)
    ICodeBrixPlatformHostBuilder UseRenderer(HostRenderer renderer)
        // GPU or software (see CHOOSING THE RENDERER)

    public abstract class CodeBrixPlatformHost
    {
        public void Run();
        public Task RunAsync();
    }

Build() returns the host for the selected head. The desktop heads' host types
are internal: everything is configured in the builder chain. The frame buffer
head's host is public (FrameBufferHost, for its DisplayScale); pattern-match on
it between Build() and Run() if you need that.

AfterInit is the place for work that needs the platform up but must precede the
first frame (e.g. wiring diagnostics):

    var host = CodeBrixPlatformHostBuilder.Create()
        .App(() => new App())
        .AfterInit(() => Console.Error.WriteLine("host initialized"))
        .UseLinux()
        .Build();

CHOOSING THE RENDERER: the Linux, Windows and macOS heads have two renderers,
the GPU and the CPU ("software"), and one setting for both choices:

    public enum HostRenderer { Gpu = 0, Software = 1 }

    var host = CodeBrixPlatformHostBuilder.Create()
        .App(() => new App())
        .UseLinux()
        .UseRenderer(HostRenderer.Software)
        .Build();

  - Without the call the environment variable CODEBRIX_RENDERER decides ("gpu"
    or "software"); without that too, the GPU is used. A call in code always
    beats the environment. (On Wayland CODEBRIX_WAYLAND_NO_GPU=1 also means
    software, when nothing else decided.)
  - Gpu is "the GPU if there is one". When no GPU can be used at start-up, the
    head logs ONE Warning naming the step and the reason and draws with the
    software renderer. A software WebGPU adapter (Mesa's lavapipe, WARP) does
    not count as a GPU.
  - When the GPU is lost while the application runs (a driver reset, for
    example), the head makes a new device once and draws every window
    again; a second loss within half a minute changes to the software renderer
    for the rest of the run.
  - The first frame on the GPU takes longer than one on the CPU, because the
    device and its shaders are made then.
  - Which renderer runs is in the log, as one Information line per window that
    starts with "Rendering:". The framework's categories start with
    "CodeBrix.Platform", which the pattern in APP.XAML.CS PATTERNS filters to
    Warning: raise the level to see it.
  - The frame buffer and PlayTest heads always draw on the CPU and ignore the
    setting.

RESTRICTING TEXT TO THE APP'S OWN FONTS: chaining ".RestrictToEmbeddedFonts()"
onto the host builder sets FeatureConfiguration.Font.RestrictToEmbeddedFonts =
true. The host machine's installed fonts are then never consulted: not for a
bare family name (FontFamily="Arial" resolves to the app's default font), and
not for missing-character fallback - a character none of the app's fonts has
(its default font, FallbackFontFamilies) renders as that font's .notdef glyph.
The framework's SymbolsFont stays exempt and is still tried first. Text then
looks on a desktop exactly as on a device that carries only the app's fonts.
The builder call is the recommended front door; setting the property yourself
is its exact equivalent. It is NOT a one-way latch: the property stays
settable, but set it (either way) before the first text is measured - resolved
fonts are cached, so text resolved before a change keeps its fonts. Order
relative to the .Use...() call does not matter. Put the same line in every
head's Program.cs:

    // the Linux head; the other heads are the same chain with .UseWindows(),
    // .UseMacOS() or .UseLinuxFrameBuffer() in place of .UseLinux()
    var host = CodeBrixPlatformHostBuilder.Create()
        .App(() => new App())
        .RestrictToEmbeddedFonts()
        .UseLinux()
        .Build();

EXPERIMENTAL: chaining ".UseDirectGpuRenderingMode()" onto the host builder lets
add-ins that produce GPU content composite it directly on the head's GPU device,
instead of reading frames back to the processor; a head that draws in software
ignores it. It is an app-wide, one-way opt-in (DirectGpuRenderingMode.IsEnabled
reports it) that changes nothing if omitted, and order relative to the
.Use...() call does not matter. It does not choose the head's renderer. It
covers the framework's own WebGpuRenderView too: with the call, the view draws on the
head's own device (RenderPath DirectVulkan, DirectD3D12 or DirectMetal, after
the API that device runs on); without it, or while the head draws in software,
RenderPath is Readback. It may change or be removed.

For drawing of your own on the head's GPU, see CUSTOM SKIA DRAWING: a
GfxCanvasElement is on the GPU whenever its window is, and hands out the Graphite
recorder and context of the frame. The head's WebGPU device itself is not
public; an application that wants to write WebGPU code uses a WebGpuRenderView.

PER-HEAD CONFIGURATION
----------------------
Each head's ".Use...()" method has an overload taking a lambda over that head's
builder. Builder calls are chainable and return the builder.

  LINUX DESKTOP (X11 and Wayland)

    ICodeBrixPlatformHostBuilder UseLinux()
    ICodeBrixPlatformHostBuilder UseLinux(Action<LinuxHostBuilder> configure)

    public sealed class LinuxHostBuilder
    {
        public LinuxHostBuilder RenderFrameRate(int renderFrameRate);
            // the frame rate to aim for while something moves; without the
            // call it is the refresh rate of the window's display
        public LinuxHostBuilder VideoDriver(LinuxVideoDriver driver);
    }
    public enum LinuxVideoDriver
    {
        Auto    = 0,  // Wayland in a Wayland session, with X11 (through
                      // XWayland) as the fallback; X11 otherwise
        X11     = 1,  // X11 only; in a Wayland session through XWayland
        Wayland = 2,  // Wayland only
    }

    Example:
        .UseLinux(linux => linux
            .VideoDriver(LinuxVideoDriver.X11)
            .RenderFrameRate(30))

    One executable serves both windowing systems; which one a run uses is
    decided when it starts. Order: the VideoDriver call; else SDL's environment
    variable SDL_VIDEO_DRIVER ("x11" or "wayland"), with which a user can force
    it; else the session (WAYLAND_DISPLAY, or XDG_SESSION_TYPE=wayland). When an
    automatic choice cannot start on Wayland, the application runs through
    XWayland and one Warning says so. When no display server answers, the
    application prints a short message to stderr and exits with code 1.

    On a bare console, with no sign of a desktop, the head does not start at
    all: Build() throws "No platform host could be selected". That is where the
    frame buffer head belongs.

  WINDOWS

    ICodeBrixPlatformHostBuilder UseWindows()
    ICodeBrixPlatformHostBuilder UseWindows(Action<WindowsHostBuilder> configure)

    WindowsHostBuilder has no options; UseWindows() is all you need. The
    renderer is chosen with UseRenderer, as on the other heads.

  Every head honours CODEBRIX_DISPLAY_SCALE_OVERRIDE in the environment (a
  number such as 1.5): it replaces the display scale the system reports, for
  testing a layout at another scale.

  LINUX / FRAMEBUFFER  (namespace CodeBrix.Platform.UI.Runtime for the
  builder and option types; CodeBrix.Platform.UI.Runtime.Linux.FrameBuffer
  for FrameBufferHost)

    ICodeBrixPlatformHostBuilder UseLinuxFrameBuffer()
    ICodeBrixPlatformHostBuilder UseLinuxFrameBuffer(Action<FramebufferHostBuilder> action)

    public partial class FramebufferHostBuilder
    {
        // no effect, and marked [Obsolete]; see RENDERING below
        public FramebufferHostBuilder UseKMSDRM(string? cardPath = null,
            DRMFourCCColorFormat? gbmSurfaceColorFormat = null,
            DRMConnectorChooserDelegate? connectorChooser = null);
        public FramebufferHostBuilder DisableKMSDRM();

        // size on screen
        public FramebufferHostBuilder ScaleUserInterface(UserInterfaceScale scale);

        // mouse cursor
        public FramebufferHostBuilder EnableMouseCursor(float radius, System.Drawing.Color color);
        public FramebufferHostBuilder DisableMouseCursor();

        // orientation
        public FramebufferHostBuilder Orientation(DisplayOrientations orientation,
            bool isPreferredOrientation = false);
        public FramebufferHostBuilder AutoRotationEnabled(params DisplayOrientations[] orientations);
        public FramebufferHostBuilder AutoRotationEnabled(bool enabled);
        public FramebufferHostBuilder UseOrientationSensor();

        // keyboard
        public FramebufferHostBuilder XkbKeymap(XKBKeymapParams keymapParams);
        public FramebufferHostBuilder EnableSoftwareKeyboard(SoftwareKeyboardOptions? options = null);

        // in-application dialogs and clipboard (all OFF unless enabled)
        public FramebufferHostBuilder EnableFileOpenPicker(FilePickerOptions? options = null);
        public FramebufferHostBuilder EnableFileSavePicker(FilePickerOptions? options = null);
        public FramebufferHostBuilder EnableFolderPicker(FolderPickerOptions? options = null);
        public FramebufferHostBuilder EnableSimpleTextClipboard();

        // process policy
        public FramebufferHostBuilder AllowMultipleApplicationInstances();

        public readonly record struct DRMFourCCColorFormat(char C1, char C2, char C3, char C4);
        public readonly record struct DRMConnector(uint connectorType, uint connectorTypeId,
            uint connectorId, string connectorStringRepresentation);
        public delegate int DRMConnectorChooserDelegate(IReadOnlyList<DRMConnector> connector);
        public readonly record struct XKBKeymapParams(string? model = null, string? rules = null,
            string? layout = null, string? variant = null, string? options = null);
    }

    public class FrameBufferHost : DesktopHost, IDisposable
    {
        public float? DisplayScale { get; set; }
            // overrides the framebuffer's default scale; the
            // CODEBRIX_DISPLAY_SCALE_OVERRIDE environment variable overrides it
    }

    public enum UserInterfaceScale { Percent100 = 100, Percent150 = 150, Percent200 = 200 }

    public class FilePickerOptions
    {
        public bool AllowNewFolderCreate { get; set; }
        public string? RestrictToFolder { get; set; }
        public string? RequiredExtension { get; set; }
        public string? StartFolder { get; set; }
        public bool AllowMultipleFileSelect { get; set; } = true;
        public bool ShowHiddenFiles { get; set; }
        public bool ShowHiddenFolders { get; set; }
    }
    public class FolderPickerOptions
    {
        public bool AllowNewFolderCreate { get; set; }
        public string? RestrictToFolder { get; set; }
        public string? StartFolder { get; set; }
        public bool ShowHiddenFolders { get; set; }
    }
    public class SoftwareKeyboardOptions
    {
        public string? Layout { get; set; }               // null = resolved from the system
        public IList<string>? EnabledLayouts { get; set; }
        public bool ShowDismissKey { get; set; } = true;
        public bool AllowLockOn { get; set; }
        public SoftwareKeyHeight KeyHeight { get; set; } = SoftwareKeyHeight.PortraitFullLandscapeFull;
    }
    public enum SoftwareKeyHeight
    {
        PortraitFullLandscapeFull, PortraitHalfLandscapeHalf,
        PortraitFullLandscapeHalf, PortraitHalfLandscapeFull,
    }

    How the pieces behave:

    - RENDERING is on the CPU, onto the framebuffer device (the FRAMEBUFFER
      environment variable names the device; default /dev/fb0). There is no
      GPU renderer for the frame buffer; UseKMSDRM() and DisableKMSDRM() are
      still there so that older code compiles, do nothing, and give an
      obsolete warning. Remove the calls. Because nothing needs the active
      console's DRM master, the application runs the same way when it is
      started over SSH. GPU content still works off screen: a GLCanvasElement
      renders with the board's OpenGL ES driver and its picture is copied into
      the frame. The application draws into the part of the device's memory that
      the device reports as visible (its x and y offset), and never moves it.

    - NO USABLE DEVICE. A frame buffer that is missing, may not be opened or
      has a pixel format the head cannot draw ends the process before the
      application object is created: one message in the log and on standard
      error (the device, the system's reason, what to check) and exit code 1.
      host.Run() does not return then.

    - THE CONSOLE'S CARET is hidden while the application runs, and shown again
      when it ends: when Main returns, on Application.Exit(),
      Environment.Exit(), SIGTERM and SIGINT, and after an unhandled exception.
      SIGKILL leaves it hidden; "setterm --cursor on" at that console shows it.

    - PICKERS AND KEYBOARD are opt-in. Without EnableFileOpenPicker /
      EnableFileSavePicker / EnableFolderPicker the standard
      Windows.Storage.Pickers APIs THROW NotSupportedException on this head.
      Enabled, they show a modal in-application dialog drawn on top of all
      app content, inside the application frame. EnableSoftwareKeyboard shows
      an on-screen keyboard automatically when a TextBox or PasswordBox gains
      focus (and honors InputPane.TryShow()/TryHide()); while visible, the
      application's layout height is reduced so the focused field is never
      covered. Without EnableSimpleTextClipboard the head has no clipboard at
      all; with it, a text-only, in-process, last-in-only-out clipboard exists
      (nothing reaches a system clipboard - there is none).

    - INPUT comes from libinput (mouse, touch, keyboard). The mouse cursor is
      drawn by the head: by default it appears after the first MOUSE event and
      never appears for touch-only use; EnableMouseCursor forces a small circle
      of the given radius/color, DisableMouseCursor hides it. Keyboard layouts
      come from libxkbcommon: XkbKeymap sets RMLVO parameters; if unset, the
      system default (XKB_DEFAULT_LAYOUT is consulted) is used.

    - ORIENTATION. Orientation(...) with isPreferredOrientation=false (the
      default) is a ROTATION applied relative to the panel's scanout
      (Landscape = no rotation - which leaves a portrait-native panel
      portrait). With isPreferredOrientation=true it states the orientation the
      application WANTS TO BE and the rotation is worked out from the panel's
      native geometry. AutoRotationEnabled(...) lists the device orientations
      honored at run time (sugar over DisplayInformation.AutoRotationPreferences,
      which remains the source of truth); AutoRotationEnabled(false) locks the
      app. UseOrientationSensor() follows the accelerometer through
      iio-sensor-proxy (apt install iio-sensor-proxy); the launcher can
      override the source with CODEBRIX_FRAMEBUFFER_ORIENTATION_SOURCE
      ("develop" = instructions from the CodeBrix.Develop IDE, "sensor",
      "none"; unset honors the builder).

    - SCALE. ScaleUserInterface draws the UI larger for a dense panel: layout
      happens in logical units (pixels / scale) while drawing keeps every real
      pixel, so nothing is upscaled. Honored under the emulator too.

    - SECOND INSTANCE. By default a second instance of the same application
      refuses to start with an informative error (both would share the one
      framebuffer and each would receive every touch). Call
      AllowMultipleApplicationInstances() only when that is wanted.

    Example (a touch kiosk with pickers and an on-screen keyboard):

        using CodeBrix.Platform.UI.Hosting;
        using CodeBrix.Platform.UI.Runtime;
        using Windows.Graphics.Display;

        var host = CodeBrixPlatformHostBuilder.Create()
            .App(() => new App())
            .UseLinuxFrameBuffer(fb => fb
                .Orientation(DisplayOrientations.Landscape, isPreferredOrientation: true)
                .AutoRotationEnabled(DisplayOrientations.Landscape, DisplayOrientations.LandscapeFlipped)
                .DisableMouseCursor()
                .ScaleUserInterface(UserInterfaceScale.Percent150)
                .EnableFileOpenPicker(new FilePickerOptions { RestrictToFolder = "/data", AllowMultipleFileSelect = false })
                .EnableFolderPicker()
                .EnableSoftwareKeyboard(new SoftwareKeyboardOptions { KeyHeight = SoftwareKeyHeight.PortraitFullLandscapeHalf })
                .EnableSimpleTextClipboard())
            .Build();
        host.Run();

    THE EMULATED HEAD (CodeBrix.Platform.Runtime.FrameBuffer.Emulated.
    ApacheLicenseForever) exposes the same UseLinuxFrameBuffer() and
    FramebufferHostBuilder surface and renders offscreen for the CodeBrix.Develop
    emulator; UseOrientationSensor and AllowMultipleApplicationInstances are
    no-ops there. You never reference it - the IDE substitutes it at build time.

  MACOS

    ICodeBrixPlatformHostBuilder UseMacOS()
    ICodeBrixPlatformHostBuilder UseMacOS(Action<MacOSHostBuilder> configure)

    // builder (namespace CodeBrix.Platform.UI.Runtime)
    public class MacOSHostBuilder
    {
        MacOSHostBuilder UseSystemAppName(string name);
        MacOSHostBuilder UseSystemMenuBar(bool enabled = true);
    }

    UseSystemAppName("My App") sets Cocoa's process name and AppKit's application
    name (including the application-menu title). It does not set the name in the
    Dock (see below). It is independent of UseSystemMenuBar: use
    either option alone or both in either order. The name is applied at host
    startup, before the managed App is created, and is process-wide rather than
    per-window. Omitting it preserves the existing naming behavior. Null, blank,
    and embedded-null names are rejected; Unicode names are supported.

        .UseMacOS(mac => mac
            .UseSystemAppName("My App")
            .UseSystemMenuBar())

    This runtime override does not rename assemblies, executable files, folders,
    bundle identifiers, or rewrite Info.plist. The Dock name of a packaged
    application comes from the .app and its Info.plist, so a distributed .app
    should use matching CFBundleName/CFBundleDisplayName metadata, which Finder
    and other displays read too. An unpackaged run may show the executable's name
    in the Dock. macOS has no public API that changes it for a running process,
    and the App Store accepts public APIs only.

    Opt-in native menu example (only in the macOS head's Program.cs):

        .UseMacOS(mac => mac.UseSystemMenuBar())

    The default is the same in-window MenuBar used by every other head. With
    this option, the FIRST VISIBLE MenuBar in each window's visual-tree order
    is presented in the macOS system menu bar. Its in-window layout footprint
    is zero, including its height and margin; an Auto row therefore disappears.
    An explicitly fixed-height parent row remains the application's choice.
    Additional MenuBars keep their normal in-window rendering and behavior.
    Collapsed bars and bars inside collapsed ancestors are skipped. Hiding,
    removing or reordering the selected bar selects the new first visible bar;
    switching windows selects that window's menu. No application properties or
    bindings are overwritten to hide the projected bar.

    Standard items, submenus, separators, toggles/radio items, Click, Command,
    CommandParameter, CanExecute, labels and visibility follow the XAML menu.
    Native menu opening/closing provides the menu items' Loaded/Unloaded
    lifecycle so dynamically populated menus continue to work. KeyboardAccelerators
    supply native shortcuts; declared Control/Alt/Shift/Windows modifiers map
    to Control/Option/Shift/Command, with no implicit Control-to-Command rewrite.
    Existing window-level shortcuts continue to work. Custom menu item templates
    and XAML icon visuals are not rendered inside an AppKit menu.
    The projected bar cannot intercept in-window focus or pointer input.
    An open ContentDialog disables the window's native menu commands until
    the dialog closes.

    The native Help menu contains the application's own items. The host
    suppresses AppKit's automatically inserted Spotlight Help search using
    NSApplication.helpMenu's documented unlisted-menu opt-out; macOS does not
    require that search field. Native menu objects survive refreshes so AppKit
    can retain its menu-tracking state.

    Commands retain their application-defined locations. In particular, a File
    > Quit command keeps its handler and save/cancel logic; the host does not add
    a second Quit command that bypasses them. The application menu supplies the
    standard Services and Hide/Show actions. Closing the last window continues
    to terminate the macOS application.

    This host option has no effect on Windows, Linux or PlayTest.

    WHAT macOS SHOWS WITHOUT UseSystemMenuBar(): the standard menus every
    windowed application gets - an application menu (About, Services, Hide,
    Quit) and a Window menu. Quit, from the menu, with Command+Q or from the
    Dock, asks every window to close through AppWindow.Closing, so a handler
    that cancels keeps the application running. Command+W, Command+M and
    Control+Command+F are left to the application.

    The builder's namespace is CodeBrix.Platform.UI.Runtime; UseMacOS
    itself is in CodeBrix.Platform.UI.Hosting like the other .Use...() calls.

FEATURE CONFIGURATION (static class CodeBrix.Platform.UI.FeatureConfiguration)
-----------------------------------------------------------------------------
Framework-wide switches, set from App's constructor (before
InitializeComponent()) or from Program.Main before Build(). They are static
nested classes; the ones an app author is most likely to need:

  Font
    string DefaultTextFontFamily        default "Segoe UI" (not present on
                                        Linux/macOS - set a bundled font, see FONTS)
    string SymbolsFont                  font for SymbolIcon glyphs; set AFTER
                                        App.InitializeComponent()
    IReadOnlyList<string> FallbackFontFamilies   fonts tried, in order, for a
                                        character the requested font lacks -
                                        BEFORE the host machine's fonts; set
                                        before the first text is measured
    bool RestrictToEmbeddedFonts        confine resolution to fonts the app ships
                                        (default false; set it before the first
                                        text is measured; the PlayTest head
                                        always sets it, and the frame-buffer
                                        emulated head sets it when its launch
                                        contract asks for font isolation)
    bool IgnoreTextScaleFactor
  Rendering
    bool EnableVisualSubtreeSkippingOptimization (+ Visual...CleanFramesThreshold,
         Visual...VisualCountThreshold)   skip re-rendering unchanged subtrees
    (The members named after a renderer or a head - UseOpenGL..., UseVulkan...,
    ForceVulkan..., PreferGLES..., UseMetal... - do nothing and are marked
    [Obsolete], except UseOpenGLOnSkiaAndroid, which is not for these heads.
    The renderer is chosen with UseRenderer.)
  TextBlock
    bool IsMeasureCacheEnabled          default true
  TextBox
    bool HideCaret; bool UseOverlayOnDesktop (native TextBox overlay instead of
    the Skia TextBox)
  ScrollViewer
    ScrollViewerUpdatesMode DefaultUpdatesMode   (default AsynchronousIdle;
         Synchronous for backward compatibility)
    TimeSpan? DefaultAutoHideDelay      scrollbar auto-hide (default 4 s;
                                        TimeSpan.MaxValue disables hiding)
    TimeSpan SnapDelay                  default 250 ms
  Popup
    bool EnableLightDismissByDefault; bool PreventLightDismissOnWindowDeactivated
    bool ConstrainByVisibleBounds
  ToolTip
    bool UseToolTips; int ShowDelay (1000 ms); int ShowDuration (5000 ms)
  Page / Frame
    Page.IsPoolingEnabled              reuse Page instances across navigation
    Frame.UseWinUIBehavior             Skia already uses WinUI behavior
  ListViewBase
    double? DefaultCacheLength (1.0)
  Control
    bool UseLegacyContentAlignment; bool UseLegacyLazyApplyTemplate;
    bool UseDeferredOnApplyTemplate
  UIElement
    bool UseInvalidateMeasurePath (true); bool UseInvalidateArrangePath (true);
    bool AssignDOMXamlProperties (layout debugging aid)
  Xaml / XamlReader
    Xaml.ForceHotReloadDisabled; XamlReader.FailOnUnknownProperties
  ResourceDictionary
    bool IncludeUnreferencedDictionaries
  Cursors
    bool UseHandForInteraction (true)

Other nested classes exist for narrower cases: ApiInformation, AutomationPeer,
ComboBox, CompositionTarget, ContentPresenter, DataTemplateSelector,
DependencyObject, DependencyProperty, FrameworkElement, FrameworkTemplate,
Image, Interop, Binding, BindingExpression, ProgressRing,
ManipulationRoutedEventArgs, SelectorItem, Style, ThemeAnimation, VisualState,
WebView2, Timeline, Shape, AndroidSettings (inert on desktop). Read the XML doc
comments in the source (src/Platform.UI/FeatureConfiguration.cs in the
repository) before flipping one of these - most exist for compatibility
with older behavior and the defaults are right for new apps.

FONTS
-----
Set a bundled font as the default text font in the App constructor. The
"ms-appx:///<PackageId-without-suffix>/Fonts/<file>.ttf" form loads a font
shipped inside a referenced package:

    global::CodeBrix.Platform.UI.FeatureConfiguration.Font.DefaultTextFontFamily =
        "ms-appx:///CodeBrix.Platform.Fonts.OpenSans/Fonts/OpenSans.ttf";

The two-slash form "ms-appx://<LibraryName>/<path>" (the library's folder as
the URI's host) looks for the folder with the casing written in the URI, which
matters on a case-sensitive Linux file system; when that path does not exist,
the all-lower-case folder name is tried.

Fonts your app ships itself are addressed as "ms-appx:///Assets/Fonts/x.ttf"
(a Content item in .Core). To avoid a re-layout when a font arrives late,
preload it (namespace CodeBrix.Platform.UI.Xaml.Media):

    public static partial class FontFamilyHelper
    {
        public static Task<bool> PreloadAsync(FontFamily family, FontWeight weight,
            FontStretch stretch, FontStyle style);
        public static Task<bool> PreloadAsync(string familyName, FontWeight weight,
            FontStretch stretch, FontStyle style);
        public static Task<bool> PreloadAllFontsInManifest(Uri uri);
            // uri of the font (ending with .ttf, without .manifest)
    }

    await FontFamilyHelper.PreloadAsync(
        "ms-appx:///CodeBrix.Platform.Fonts.OpenSans/Fonts/OpenSans.ttf",
        Windows.UI.Text.FontWeights.Normal, Windows.UI.Text.FontStretch.Normal,
        Windows.UI.Text.FontStyle.Normal);

Missing characters. By default a character the requested font has no glyph for
is looked for in the framework's SymbolsFont, then in
FeatureConfiguration.Font.FallbackFontFamilies (the application's own fonts,
in order; empty by default), and then in the host machine's installed fonts.
Calling .RestrictToEmbeddedFonts() on the host builder (or setting
FeatureConfiguration.Font.RestrictToEmbeddedFonts = true) before the first
text is measured confines resolution to the fonts the application ships;
a character none of them has then renders as the font's own .notdef glyph
(blank or a box, depending on the font), and a bare family name such as
"Segoe UI" resolves to DefaultTextFontFamily instead of a host font. The PlayTest
head always turns the restriction on; the frame-buffer emulated head turns it
on when its launch contract asks for font isolation. Recommendation: ship
every font your text needs (a font package plus FallbackFontFamilies for extra
scripts) and do not rely on host fonts - what a desktop happens to have
installed, a device or another machine may not.

LOGGING BRIDGE
--------------
The framework logs through Microsoft.Extensions.Logging abstractions. Enable
the bridge by setting "CodeBrix.Platform.Extensions.LogExtensionPoint.
AmbientLoggerFactory" and calling "CodeBrix.Platform.UI.Adapter.Microsoft.
Extensions.Logging.LoggingAdapter.Initialize()" - see APP.XAML.CS PATTERNS for
the exact code. The LoggingAdapter is folded into the core package; there is no
separate adapter package to install. Framework categories start with
"CodeBrix.Platform"; filter them to Warning in normal use.

THE APP-FACING FRAMEWORK AREAS
------------------------------
Everything below is the standard WinUI API; it is listed so you know it is
implemented on the desktop heads and how the framework expects it to be used.

  WINDOW AND APPWINDOW (Microsoft.UI.Xaml.Window / Microsoft.UI.Windowing)

    Window: Title, Content, Activate(), Close(), ExtendsContentIntoTitleBar,
    AppWindow (public when HAS_CODEBRIX_WINUI is defined - which it is),
    DispatcherQueue, events Activated / SizeChanged / VisibilityChanged.

    AppWindow: Title, Size, ClientSize (SizeInt32), Position (PointInt32),
    IsVisible, Presenter, TitleBar, Show(), Show(bool activateWindow),
    Move(PointInt32), Resize(SizeInt32), ResizeClient(SizeInt32),
    SetPresenter(AppWindowPresenter),
    SetPresenter(AppWindowPresenterKind), SetIcon(string iconPath),
    static GetFromWindowId(WindowId), events Changed / Closing.

    AppWindow.Size is the window in screen coordinates - it includes whatever
    non-client frame the windowing system draws around it - and Resize takes a
    size of that same kind, so Resize(AppWindow.Size) is a no-op. ClientSize is
    the client area only, and Window.Bounds is that same client area in
    effective pixels, which is what the page is laid out into.

    ResizeClient sets the CLIENT area instead, and takes EFFECTIVE pixels -
    the unit Window.Bounds reports - so it is the call that restores a saved
    Window.Bounds: ResizeClient with the Bounds width and height gives the
    same Bounds back. Each head adds its own frame. On the frame-buffer and
    PlayTest heads the window is the whole screen and ResizeClient does
    nothing; on Wayland a floating window takes the size, while a maximized,
    tiled or full-screen one keeps the size the compositor gave it. This is a
    deliberate difference from WinUI, whose AppWindow.ResizeClient takes
    PHYSICAL pixels: on every CodeBrix.Platform head ResizeClient, like the
    OverlappedPresenter PreferredMinimum/Maximum sizes, takes EFFECTIVE pixels,
    so do not multiply by the display scale. AppWindow.Position and Move count
    from the top left corner of the screen on every head.

    A window is opaque. A translucent Window.Background is blended over white;
    the desktop never shows through. Only a SolidColorBrush works there.

        MainWindow.AppWindow.ResizeClient(new Windows.Graphics.SizeInt32(1200, 760));

    OverlappedPresenter: IsAlwaysOnTop, IsMaximizable, IsMinimizable, IsModal,
    IsResizable, HasBorder, HasTitleBar, PreferredMinimumWidth/Height,
    PreferredMaximumWidth/Height, State, Maximize(), Minimize(), Restore(),
    SetBorderAndTitleBar(bool hasBorder, bool hasTitleBar).

        MainWindow.AppWindow.Resize(new Windows.Graphics.SizeInt32(1280, 800));
        if (MainWindow.AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsResizable = false;
            p.Maximize();
        }

    IsModal has no effect on the desktop heads. Several of the others are
    PERMANENT no-ops on Wayland (see WHAT THIS PACKAGE DOES NOT DO).
    Restore() on a minimized window may also activate it on Linux: some X11
    desktops, and Wayland, have no other way to bring a window back.

    window.GetNativeWindow() (an extension method; using
    CodeBrix.Platform.UI.Xaml) returns the system's window: an X11NativeWindow
    on X11 and a Win32NativeWindow on Windows (both in
    CodeBrix.Platform.UI.NativeElementHosting), and an object without public
    members on Wayland and macOS.

  DISPATCHING (Microsoft.UI.Dispatching.DispatcherQueue)

    public bool TryEnqueue(DispatcherQueueHandler callback);
    public bool TryEnqueue(DispatcherQueuePriority priority, DispatcherQueueHandler callback);
    public bool HasThreadAccess { get; }
    public DispatcherQueueTimer CreateTimer();
    public static DispatcherQueue GetForCurrentThread();

    Every DependencyObject exposes a DispatcherQueue property, and so does
    Window. All UI access must happen on the UI thread - marshal from
    background work like this:

        var queue = this.DispatcherQueue;           // captured on the UI thread
        _ = Task.Run(async () =>
        {
            var result = await LoadAsync();
            queue.TryEnqueue(() => StatusText.Text = result);
        });

  DATA BINDING

    Both {Binding} and {x:Bind} work. {x:Bind} is compiled by the XAML source
    generator (faster, type-checked, defaults to Mode=OneTime - say
    Mode=OneWay/TwoWay explicitly). {Binding} is runtime, reflection-free
    through the generated metadata, and needs a DataContext. View models
    implement System.ComponentModel.INotifyPropertyChanged (or derive from a
    helper of your own). ObservableCollection<T> drives ItemsSource updates.
    Converters implement Microsoft.UI.Xaml.Data.IValueConverter (the Toolkit
    ships the common ones - see TOOLKIT TYPES below).

    A {Binding}, {x:Bind} or {TemplateBinding} set on a property the element
    does not have (no dependency property, attached property or CLR property
    of that name - e.g. IsEnabled on a StackPanel, which is not a Control)
    has no target and does nothing at run time. The XAML generator reports it
    as warning CBX0008 ("Property 'X' does not exist on 'T'") - an ERROR under
    TreatWarningsAsErrors. Bind the property on an element that has it (for
    IsEnabled: wrap the content in a ContentControl, or bind each control).

    Binding to a property the generated bindable metadata knows only a getter
    for - a property with a private setter, or one whose DependencyProperty is
    internal - writes too: the engine falls through to its reflection path, the
    way the value getter does.

  CONTENTDIALOG

    public object Title { get; set; }
    public string PrimaryButtonText, SecondaryButtonText, CloseButtonText { get; set; }
    public IAsyncOperation<ContentDialogResult> ShowAsync();
    public IAsyncOperation<ContentDialogResult> ShowAsync(ContentDialogPlacement placement);

        var dialog = new ContentDialog
        {
            Title = "Delete file?",
            Content = "This cannot be undone.",
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            XamlRoot = this.XamlRoot,          // REQUIRED on this framework
        };
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Primary) { ... }

    You MUST set XamlRoot (the framework does not auto-fill it under
    HAS_CODEBRIX_WINUI). Calling ShowAsync on a dialog that is already showing
    throws InvalidOperationException ("A ContentDialog is already opened."), so
    keep one dialog on screen at a time - as on WinUI - and await the result
    before showing the next.

  FLYOUTS, MENUS AND POPUP SURFACES

    A flyout is kept on the window. A flyout or menu with more content than
    the window can show is measured against the window, is placed so that no
    part of it is off the window's edge, and offers the rest of its items by
    scrolling its presenter.

    A flyout presenter is OPAQUE on the desktop heads: the in-app acrylic
    material a flyout, menu, combo-box drop-down, tool tip or command-bar
    overflow paints itself with resolves to its own solid fallback colour
    rather than letting the page behind it show through. That is a deliberate
    divergence from WinUI's acrylic, so that a popup over light content stays
    readable. AcrylicBrush honours AlwaysUseFallback on the desktop heads and the
    framework's in-app acrylic material sets it; a brush that does not ask for
    the fallback is still built as blurred acrylic.

  FRAME NAVIGATION (Microsoft.UI.Xaml.Controls.Frame)

    public bool Navigate(Type sourcePageType);
    public bool Navigate(Type sourcePageType, object parameter);
    public bool Navigate(Type sourcePageType, object parameter, NavigationTransitionInfo infoOverride);
    public void GoBack();  public void GoBack(NavigationTransitionInfo transitionInfoOverride);
    public void GoForward();
    public bool CanGoBack { get; }  public bool CanGoForward { get; }
    public IList<PageStackEntry> BackStack { get; }
    public Type SourcePageType { get; set; }

    Pages receive the parameter in OnNavigatedTo(NavigationEventArgs e) via
    e.Parameter. Frame follows WinUI behavior on Skia (a new Page instance per
    navigation unless FeatureConfiguration.Page.IsPoolingEnabled is set).

  RESOURCES AND THEMING

    Application.RequestedTheme (ApplicationTheme.Light / Dark) may be set ONLY
    before initialization completes - i.e. in the App constructor before
    InitializeComponent(); afterwards the setter throws NotSupportedException.
    Per-element: FrameworkElement.RequestedTheme (ElementTheme.Default / Light
    / Dark) can be set, and changed at run time, on any element, and it themes
    that element AND its whole subtree, as in WinUI: {ThemeResource} references,
    the theme-dependent brushes of the built-in control styles, and the default
    text colour of a TextBlock with no Foreground all resolve for that theme.
    A light app can hold <Border RequestedTheme="Dark"> whose TextBlocks,
    Buttons, CheckBoxes and TextBoxes draw in dark-theme colours.
      - Inheritance: an element's ActualTheme is its own RequestedTheme, else
        that of the nearest ancestor that sets one, else the application's.
        ActualThemeChanged fires on the element and on every descendant whose
        ActualTheme changes.
      - Override: a descendant with its own RequestedTheme keeps it (Dark inside
        Light inside Dark works); a change above does not reach its subtree.
      - Application theme changes: elements under an element-level theme keep
        it; everything else follows the application.
      - Text colour: below an element that sets RequestedTheme, the inherited
        Foreground restarts from that theme's default text colour (a Foreground
        passed down from above it does not cross it). A Foreground set on the
        element itself or below it is kept.
      - Setting it on the element the XamlRoot holds also switches the
        application theme (the way to switch the whole app at run time).
      - Limits: a resource that is NOT inside ThemeDictionaries but contains a
        {ThemeResource} (for example <SolidColorBrush x:Key="X"
        Color="{ThemeResource SomeColor}"/> directly in a ResourceDictionary) is
        one shared object; put such brushes inside ThemeDictionaries (one per
        theme) when subtrees use different themes. A Flyout does not take its
        placement target's theme (set RequestedTheme on the flyout content).
        Resources looked up from C# (Application.Current.Resources[...]) use the
        application's theme.
    In XAML, {ThemeResource Key} and
    {StaticResource Key} resolve against merged ResourceDictionary entries;
    put app-wide dictionaries in App.xaml:

        <Application.Resources>
            <ResourceDictionary>
                <ResourceDictionary.MergedDictionaries>
                    <ResourceDictionary Source="ms-appx:///Styles/Colors.xaml" />
                </ResourceDictionary.MergedDictionaries>
                <x:Double x:Key="BodyFontSize">14</x:Double>
            </ResourceDictionary>
        </Application.Resources>

    The Fluent control styles (theme dictionaries for Light/Dark/HighContrast)
    are built into the core package; nothing extra is referenced.

  PICKERS (Windows.Storage.Pickers)

    FileOpenPicker:  IList<string> FileTypeFilter;
                     IAsyncOperation<StorageFile?> PickSingleFileAsync();
                     IAsyncOperation<IReadOnlyList<StorageFile>> PickMultipleFilesAsync();
    FileSavePicker:  IAsyncOperation<StorageFile?> PickSaveFileAsync();
    FolderPicker:    IAsyncOperation<StorageFolder?> PickSingleFolderAsync();

        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".jpg");
        var file = await picker.PickSingleFileAsync();
        if (file is not null) { using var stream = await file.OpenReadAsync(); ... }

    Every head provides the pickers: the Linux head through the desktop portal,
    Windows and macOS with the system's own dialogs; the FrameBuffer head only
    after EnableFileOpenPicker / EnableFileSavePicker / EnableFolderPicker. The
    application keeps running and drawing behind an open dialog.

  CLIPBOARD (Windows.ApplicationModel.DataTransfer.Clipboard)

    public static void SetContent(DataPackage content);
    public static DataPackageView? GetContent();
    public static void Clear();  public static void Flush();
    public static event EventHandler<object> ContentChanged;

        var package = new DataPackage();
        package.SetText("copied");
        Clipboard.SetContent(package);
        var text = await Clipboard.GetContent()?.GetTextAsync();

    Rich formats (text, HTML, RTF, PNG images, file lists, custom formats) work
    on the desktop heads, in both directions with other applications; the
    FrameBuffer head has only the opt-in text clipboard.

  DRAG AND DROP BETWEEN APPLICATIONS

    An element with AllowDrop="True" gets what another application drops, with
    the ordinary DragEnter / DragOver / DragLeave / Drop events:

      Linux on X11      every format the other application offers (files, text,
                        HTML, pictures, custom formats)
      Linux on Wayland  files and text. The data is there at the drop, not
                        while it hovers: a handler sees an empty DataView
                        first, then DragLeave, then DragEnter / DragOver / Drop
                        with the data. The pointer shows "accepts" over any
                        window of the application, whether it does or not.
      Windows           files (also attachments and files inside an archive
                        window), text, HTML, RTF and pictures
      macOS             files and text, delivered as on Wayland

    Dragging OUT of the application into another one works on Windows. On the
    other heads a drag stays inside the application's own windows. The frame
    buffer head has no other applications to talk to.

  TEXT INPUT

    Dead keys, compose sequences and the text an input method commits arrive in
    text controls on the desktop heads. Text that is still being composed is
    NOT drawn in the control: on Windows, macOS and X11 the input method shows
    it in a window of its own, on Wayland nothing shows it until it is
    committed.

  DEVICE INFORMATION (Windows.System.Profile.AnalyticsInfo)

    AnalyticsInfo.DeviceForm, AnalyticsInfo.VersionInfo.DeviceFamily and
    AnalyticsInfo.VersionInfo.DeviceFamilyVersion. DeviceFamilyVersion is the
    WinUI encoding - one unsigned 64-bit number as a decimal string, major in
    bits 63..48, minor 47..32, build 31..16, revision 15..0 - and it is real on
    every head: the desktop heads report the host operating system's version
    (Environment.OSVersion), and a platform that knows better supplies its own
    (CodeBrix.Android reports the Android release). "0" means the platform
    could not say. Decode it like this:

        var v = ulong.Parse(AnalyticsInfo.VersionInfo.DeviceFamilyVersion);
        var version = new Version((int)(v >> 48), (int)((v >> 32) & 0xFFFF),
            (int)((v >> 16) & 0xFFFF), (int)(v & 0xFFFF));

CUSTOM SKIA DRAWING: GfxCanvasElement
-------------------------------------
GfxCanvasElement is the way to draw with Skia in a page. It is part of the core
package: no add-in, nothing to add to a head, and the Skia types come with it
(CodeBrix.GraphicsCore.ApacheLicenseForever). Derive from it, draw the current
state in RenderOverride, and call Invalidate() when the picture should change.

    // namespace CodeBrix.Platform.UI.Graphics
    public abstract partial class GfxCanvasElement : FrameworkElement
    {
        protected GfxCanvasElement();
        public static bool IsSupportedOnCurrentPlatform();
        public void Invalidate();
        protected abstract void RenderOverride(GfxCanvas canvas, Size area);
        protected GfxGpuRecorder? GraphiteRecorder { get; }
        protected GfxGpuContext? GraphiteContext { get; }
        protected IWebGpuDeviceSource? GraphicsDevice { get; }
        protected virtual void OnGraphiteContextGoingAway(GfxGpuContext context);
    }

The framework hands RenderOverride the canvas of the frame being composed.
There is no bitmap in between, no copy per frame and no extra texture, and the
drawing runs on the GPU whenever the window does. For layout, hit-testing
(pointer events over its whole area), clipping, opacity and transforms it is an
ordinary element.

  RenderOverride(canvas, area)
    - The origin (0,0) is the top-left corner of the element, and area is its
      arranged size. Everything outside (0, 0, area.Width, area.Height) is
      clipped away.
    - Units are device-independent pixels, the same as ActualWidth, layout and
      e.GetCurrentPoint(this).Position. The canvas carries the display scale
      already, so do NOT multiply by a DPI factor; the output is crisp at any
      scale. canvas.TotalMatrix.ScaleX is the scale, if you need a line of
      exactly one physical pixel.
    - The canvas is NOT cleared: whatever is behind the element shows through
      until you draw a background with DrawRect. The canvas is the window's own,
      so a Clear reaches as far as the element's clip and replaces what is
      behind the element with the clear colour.
    - The canvas state is saved before the call and restored after it.
    - It runs on the UI thread and may run at any time the frame is composed
      again, not only after your Invalidate(). Draw the current state from your
      fields, never add to an earlier picture, and never block or await in it.
  Invalidate()
    Repaints with the next frame; several calls before that make one repaint.
    Call it on the UI thread. It returns before anything is drawn.
  IsSupportedOnCurrentPlatform()
    True on every head once the application has started. The constructor throws
    PlatformNotSupportedException where it is false.
  GraphiteRecorder, GraphiteContext, GraphicsDevice
    For keeping images, composing pictures, and showing textures of another
    renderer, on the GPU the window is drawn with; see below. Most elements need
    none of them.
  OnGraphiteContextGoingAway(context)
    Called before the GPU device goes away. Only an element that uses the context
    outside RenderOverride, on a thread of its own for example, overrides it; see
    below.

Complete example. SignalScope.cs, in the .Core project:

    using System;
    using CodeBrix.GraphicsCore.Skia;
    using CodeBrix.Platform.UI.Graphics;
    using Windows.Foundation;

    namespace MyApp.Views;

    public sealed partial class SignalScope : GfxCanvasElement
    {
        // Reused from frame to frame; never allocate paints in RenderOverride.
        private readonly GfxPaint _background = new() { Color = new GfxColor(0x10, 0x14, 0x1C) };
        private readonly GfxPaint _trace = new()
        {
            Color = GfxColors.LimeGreen, StrokeWidth = 2,
            Style = GfxPaintStyle.Stroke, IsAntialias = true
        };
        private readonly GfxPaint _dot = new() { Color = GfxColors.OrangeRed, IsAntialias = true };
        private GfxPath _path = new();
        private float[] _samples = Array.Empty<float>();   // values in -1..1
        private GfxPoint _marker = new(-100, -100);

        public SignalScope()
        {
            PointerPressed += (s, e) =>
            {
                var p = e.GetCurrentPoint(this).Position;   // same units as the drawing
                _marker = new GfxPoint((float)p.X, (float)p.Y);
                Invalidate();
            };
        }

        public void SetSamples(float[] samples)
        {
            _samples = samples;
            Invalidate();
        }

        protected override void RenderOverride(GfxCanvas canvas, Size area)
        {
            var w = (float)area.Width;
            var h = (float)area.Height;
            canvas.DrawRect(0, 0, w, h, _background);

            if (_samples.Length > 1)
            {
                using var builder = new GfxPathBuilder();
                for (var i = 0; i < _samples.Length; i++)
                {
                    var x = i * w / (_samples.Length - 1);
                    var y = h / 2 - _samples[i] * (h / 2 - 4);
                    if (i == 0) builder.MoveTo(x, y); else builder.LineTo(x, y);
                }

                _path.Dispose();
                _path = builder.Detach();
                canvas.DrawPath(_path, _trace);
            }

            canvas.DrawCircle(_marker, 6, _dot);
        }
    }

In XAML the prefix is YOUR namespace, because the element is your class. Give it
a bounded size (a star row, or Height/MinHeight); at 0 x 0 nothing is drawn:

    xmlns:local="using:MyApp.Views"
    <local:SignalScope x:Name="Scope" Height="160" />

For animation, set the new state from a DispatcherQueueTimer
(DispatcherQueue.CreateTimer()) and call Invalidate() once per tick.

IMAGES ON THE GPU: GraphiteRecorder. An ordinary (raster) GfxImage draws
everywhere; when the window is on the GPU the framework uploads it and keeps it
there for a while. An element that keeps many images, or one that changes
often, can keep the GPU copy itself. GraphiteRecorder is the recorder of the
frame being painted: valid inside RenderOverride only, null anywhere else, and
null when the window is drawn by the software renderer. The recorder CAN CHANGE:
after a lost GPU the window has a new one, or none. An image made with one
recorder cannot be drawn with another, so remember which recorder made it:

    private readonly GfxImage _photo;           // the raster image
    private GfxImage _onGpu;                    // its copy on the GPU, or null
    private GfxGpuRecorder _madeWith;

    protected override void RenderOverride(GfxCanvas canvas, Size area)
    {
        var recorder = GraphiteRecorder;
        if (!ReferenceEquals(recorder, _madeWith))
        {
            _onGpu?.Dispose();
            _onGpu = recorder is null ? null : _photo.ToTextureImage(recorder);
            _madeWith = recorder;
        }

        canvas.DrawImage(_onGpu ?? _photo, 0, 0, GfxSamplingOptions.Default);
    }

The framework owns the recorder: never dispose it and never call Snap() on it.

PICTURES OF YOUR OWN ON THE GPU: GraphiteContext. For code that composes a
picture of its own on the window's GPU and then draws it here: a video
presenter, for example, that takes a GfxGpuContext. Such code makes its own
recorder with CreateRecorder, records, and inserts and submits its recording on
this context. The rules are the recorder's: read it inside RenderOverride, it is
null outside and on the software renderer, and it is a different object after a
lost GPU. Compare it in every RenderOverride; when it changed, let go of the old
one without calling it and make recorders and images again. The framework owns it
and draws every window of the application with it: never dispose it, use it only
on the UI thread, and remember that work submitted on it shares the GPU device
with the window's frames, so a submission that waits for the GPU (Sync = true, or
reading pixels back) holds up the user interface for as long as it waits.

TEXTURES OF ANOTHER RENDERER: GraphicsDevice. The WebGPU device the window is
drawn with (IWebGpuDeviceSource, namespace CodeBrix.GraphicsCore.WebGpu.Native:
Instance, Adapter, Device, Queue, Backend). It is for code that brings a WebGPU
texture of its own, and draws it as an image:

    using var texture = GfxGpuBackendTexture.CreateWebGpu(handle);
    using var image = GfxImage.FromTexture(GraphiteRecorder, texture,
        GfxColorType.Rgba8888, GfxAlphaType.Premul);
    canvas.DrawImage(image, 0, 0, GfxSamplingOptions.Default);

  - Read it inside RenderOverride; it is null outside and on the software
    renderer, as the recorder is.
  - After a lost GPU it can be the SAME object with OTHER handles. Compare
    GraphiteContext, or GraphicsDevice.Device, and never the object itself.
  - The framework submits what was drawn after RenderOverride has returned.
    Leave a texture that was drawn as it is until the next RenderOverride, and
    submit WebGPU work that it needs to GraphicsDevice.Queue before returning.
  - The framework owns the device: never release or destroy it. Its handles may
    be used from any thread; code that does so also needs the next paragraph.
  - On the desktop heads the device can import textures and fences that another
    renderer in the process shares, where the GPU offers it: on Linux as opaque
    file descriptors with sync files, on Windows as Direct3D 12 textures and
    fences, on macOS as IOSurfaces with shared events. Ask
    WebGpu.DeviceHasFeature first, and have a way through the processor.

BEFORE THE GPU GOES: OnGraphiteContextGoingAway. Comparing in RenderOverride is
enough for code that uses the context only there. It is too late for code that
goes on using it, or its device, on a thread of its own: by the next paint the
old context has been disposed, and a thread still at work on it can end the
process. Such an element overrides OnGraphiteContextGoingAway, stops that work
and returns when it HAS stopped. This one shows video with a presenter that
composes on its own thread (GraphicsCoreVideoPresenter, from the package
CodeBrix.VideoPlayback.GraphicsCore.MitLicenseForever):

    public sealed partial class VideoCanvas : GfxCanvasElement
    {
        private readonly GraphicsCoreVideoPresenter _presenter =
            new() { ComposeOffThread = true };

        public VideoCanvas()
        {
            _presenter.Invalidated += (s, e) => DispatcherQueue.TryEnqueue(Invalidate);
            Unloaded += (s, e) => _presenter.UseGpu(null);
        }

        public GraphicsCoreVideoPresenter Presenter => _presenter;

        protected override void RenderOverride(GfxCanvas canvas, Size area)
        {
            if (!ReferenceEquals(_presenter.GraphicsContext, GraphiteContext))
            {
                _presenter.UseGpu(GraphiteContext);     // null: the processor
            }

            _presenter.Draw(canvas, new GfxRect(0, 0, (float)area.Width, (float)area.Height));
        }

        protected override void OnGraphiteContextGoingAway(GfxGpuContext context)
        {
            if (ReferenceEquals(_presenter.GraphicsContext, context))
            {
                _presenter.UseGpu(null);                // waits for its thread
            }
        }
    }

  - It is called on the UI thread, between two frames: after the GPU was lost,
    also when the window goes on with the software renderer, and when the
    application ends. After a loss the framework paints the window again by
    itself.
  - The context can still be used during the call, and what was made with it can
    be disposed. Do not draw, do not dispose the context, and wait for nothing
    but your own threads, which must not be waiting for the UI thread.
    GraphiteContext, GraphiteRecorder and GraphicsDevice are null in it.
  - Compare the context, as above: after a loss the element may have been painted
    with the new one already.
  - Only a loaded element is called. After Unloaded nothing comes any more, so
    let go there too.
  - An element whose window is drawn by the software renderer, or that runs on a
    frame buffer head, has no device to lose and is not called.

FOR LIBRARIES that draw with Skia - a chart, an editor, a widget set: offer a
subclass of GfxCanvasElement and draw on the canvas it is handed. The drawing is
then on the GPU when the window is. Drawing into a bitmap of your own and
showing that is always on the CPU and costs a copy per repaint.

Performance and pitfalls:
  - Keep GfxPaint, GfxFont, GfxImage and shaped text (GfxTextBlob) in fields.
  - Invalidate only when the state changed; for high-rate data once per timer
    tick, not once per sample. Calling Invalidate() inside RenderOverride is a
    continuous animation.
  - The clip protects correctness, not cost: skip what lies outside area.
  - Render a large static backdrop into a GfxImage once and draw that.
  - Other surfaces: SKXamlCanvas (SkiaSharp.Views package) is for applications
    that need SkiaSharp itself; GLCanvasElement (Graphics3DGL) is raw OpenGL,
    WebGpuRenderView is WebGPU (see WEBGPU RENDERING). For an image or a file,
    use a GfxSurface or GfxBitmap of your own, or RenderTargetBitmap for a XAML
    snapshot.

WEBGPU RENDERING (WebGpuRenderView)
-----------------------------------
WebGpuRenderView is the way to render with WebGPU in a page. It is part of the
core package: no add-in, nothing to add to a head, and the WebGPU binding comes
with it (CodeBrix.GraphicsCore.ApacheLicenseForever, namespace
CodeBrix.GraphicsCore.WebGpu.Native). Put it in a page, create your pipelines in
DeviceReady, and record commands into the frame that Render hands you:

    <Page xmlns:webGpu="using:CodeBrix.Platform.UI.Graphics">
      <webGpu:WebGpuRenderView DeviceReady="OnDeviceReady" Render="OnRender"
                               DeviceLost="OnDeviceLost" />
    </Page>

It has Continuous, OnDemand and Manual frame drivers, a Skia overlay, and it
shares its device and texture with other WebGPU libraries and with native (Rust,
C, C++) modules. The full guide, with the threading, lifetime and render-path
rules, is AGENT-README-WEBGPU.txt, beside this file in the core package
(src/Platform.UI.Graphics/AGENT-README-WEBGPU.txt in the repository). For 3D models
and scenes in it, use the Graphics add-in.

TOOLKIT TYPES FOLDED INTO THE CORE PACKAGE
------------------------------------------
The Toolkit assembly ships inside CodeBrix.Platform.ApacheLicenseForever; no
extra package is needed.

  namespace CodeBrix.Platform.UI.Toolkit
    public sealed partial class ElevatedView : Control
        double Elevation; Color ShadowColor; object ElevatedContent; Brush Background
        // a drop-shadow container:
        <toolkit:ElevatedView Elevation="12" ShadowColor="#66000000" Background="White">
            <TextBlock Text="Card" Margin="16" />
        </toolkit:ElevatedView>
    public sealed partial class TriPaneView : Control
        UIElement SidePane, UpperPane, LowerPane;   SidePanePlacement {Left, Right}
        double SidePanePercent/StackPercent (width pair), UpperPanePercent/LowerPanePercent (height pair)
            star weights, so only the ratio inside a pair matters; 0 means that pane is minimized
        double SidePaneMinLength/StackMinLength/UpperPaneMinLength/LowerPaneMinLength   // pixel floors
        bool CanUserDragSideDivider, CanUserDragStackDivider, IsDragToMinimizeEnabled
        double DividerThickness;  Brush DividerBrush/DividerPointerOverBrush/DividerPressedBrush
        RestoreGripMode {Auto, Always, Never}   // Auto: a grip only on a pane the USER dragged shut
        bool IsSidePaneMinimized/IsUpperPaneMinimized/IsLowerPaneMinimized   (two-way friendly)
        void MinimizeSidePane/UpperPane/LowerPane(), RestoreSidePane/UpperPane/LowerPane(), RestoreAll()
        <Side|Upper|Lower>PaneVerticalScrollBarVisibility, <Side|Upper|Lower>PaneHorizontalScrollMode
            {Disabled, Enabled, AutoOnPortrait}   // AutoOnPortrait: on while taller than wide
        event EventHandler<TriPaneViewDividerDragCompletedEventArgs> DividerDragCompleted
        // a side pane and a stack of two, with two draggable dividers:
        <toolkit:TriPaneView SidePanePercent="25" StackPercent="75"
                             UpperPaneVerticalScrollBarVisibility="Disabled">
            <toolkit:TriPaneView.SidePane><ListView ItemsSource="{x:Bind Items}" /></toolkit:TriPaneView.SidePane>
            <toolkit:TriPaneView.UpperPane>
                <Grid RowDefinitions="Auto,*"><TextBox Grid.Row="1" /></Grid>
            </toolkit:TriPaneView.UpperPane>
            <toolkit:TriPaneView.LowerPane><TextBlock Text="Output" /></toolkit:TriPaneView.LowerPane>
        </toolkit:TriPaneView>
        Every pane is a ScrollViewer, so its content is measured UNBOUNDED along any axis that
        scrolls: star rows fill the pane only where that pane's VerticalScrollBarVisibility is
        Disabled, as the upper pane above. Dividers are pointer-driven; no keyboard resize.
        A minimized pane is given zero width/height, NEVER detached - the same element instance,
        with its text, scroll position and selection, is what comes back on restore.
    public partial class StorageFileHelper
        public static Task<bool> ExistsInPackage(string fileName)   // "Assets/x.png"

  namespace CodeBrix.Platform.UI.Converters   (all IValueConverter)
    BoolToVisibilityConverter        { bool Invert }
    NullToVisibilityConverter        { bool Invert }
    StringToVisibilityConverter      { bool Invert }   (empty/null -> Collapsed)
    CollectionToVisibilityConverter  { bool Invert }   (empty collection -> Collapsed)
    BoolNegationConverter
    BoolToObjectConverter
    StringFormatConverter
        <Page.Resources>
            <conv:BoolToVisibilityConverter x:Key="BoolToVis" />
            <conv:BoolToVisibilityConverter x:Key="InvBoolToVis" Invert="True" />
        </Page.Resources>
        <ProgressRing Visibility="{x:Bind ViewModel.IsBusy, Mode=OneWay,
                                   Converter={StaticResource BoolToVis}}" />

  namespace CodeBrix.Platform.Diagnostics.UI
    public sealed partial class DiagnosticsOverlay : Control
        public static DiagnosticsOverlay Get(XamlRoot root);
        public void Show(bool? isExpanded = null);
        public void Hide();
        // DiagnosticsOverlay.Get(this.XamlRoot).Show();   -> in-app diagnostics panel

  namespace CodeBrix.Platform.UI.Markup
    public sealed class FromJsonExtension : MarkupExtension   // inline JSON -> object in XAML

================================================================================

APP.XAML.CS PATTERNS
====================
App.xaml.cs lives in the .UI shared project and is compiled into every head. It
derives from Microsoft.UI.Xaml.Application. The reference pattern:

    using Microsoft.Extensions.Logging;
    using Microsoft.UI.Xaml;
    using Microsoft.UI.Xaml.Controls;
    using Microsoft.UI.Xaml.Navigation;
    using System;

    namespace MyApp;

    public partial class App : Application
    {
        public App()
        {
            // (Optional) set a default font, e.g. the bundled Open Sans package.
            // The "ms-appx:///<PackageId-without-suffix>/Fonts/<file>.ttf" form
            // loads a font shipped inside a referenced package:
            global::CodeBrix.Platform.UI.FeatureConfiguration.Font.DefaultTextFontFamily =
                "ms-appx:///CodeBrix.Platform.Fonts.OpenSans/Fonts/OpenSans.ttf";

            // (Optional) RequestedTheme = ApplicationTheme.Dark;  // ONLY here, before InitializeComponent
            // (Optional) register your DI services here, then:
            InitializeComponent();
        }

        protected Window MainWindow { get; private set; }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            MainWindow = new Window { Title = "My App" };

            if (MainWindow.Content is not Frame rootFrame)
            {
                rootFrame = new Frame();
                MainWindow.Content = rootFrame;
                rootFrame.NavigationFailed += OnNavigationFailed;
            }

            if (rootFrame.Content == null)
            {
                rootFrame.Navigate(typeof(Views.MainPage), args.Arguments);
            }

            MainWindow.Activate();
        }

        void OnNavigationFailed(object sender, NavigationFailedEventArgs e) =>
            throw new InvalidOperationException(
                $"Failed to load {e.SourcePageType.FullName}: {e.Exception}");

        // Called from each head's Program.Main BEFORE building the host.
        public static void InitializeLogging()
        {
    #if DEBUG
            var factory = LoggerFactory.Create(builder =>
            {
                builder.AddConsole();
                builder.SetMinimumLevel(LogLevel.Information);
                builder.AddFilter("CodeBrix.Platform", LogLevel.Warning);
                builder.AddFilter("Microsoft", LogLevel.Warning);
            });

            global::CodeBrix.Platform.Extensions.LogExtensionPoint.AmbientLoggerFactory = factory;

    #if HAS_CODEBRIX
            global::CodeBrix.Platform.UI.Adapter.Microsoft.Extensions.Logging.LoggingAdapter.Initialize();
    #endif
    #endif
        }
    }

Notes:
  - The framework's logging bridge is enabled by setting
    "CodeBrix.Platform.Extensions.LogExtensionPoint.AmbientLoggerFactory" and
    then calling "CodeBrix.Platform.UI.Adapter.Microsoft.Extensions.Logging
    .LoggingAdapter.Initialize()". The LoggingAdapter is folded into the core
    framework package (there is no separate adapter package to install).
  - Call App.InitializeLogging() from Program.Main BEFORE CodeBrixPlatformHost
    Builder.Create(), exactly as shown in every head.

================================================================================

COMPILATION CONSTANTS
=====================
Define these in EVERY project that participates in the UI (the .Core library and
every head). The framework uses them for internal conditional compilation, and
some public API (Window.AppWindow, for one) is only public when
HAS_CODEBRIX_WINUI is defined:

    HAS_CODEBRIX
    HAS_CODEBRIX_WINUI

Set them via:

    <DefineConstants>$(DefineConstants);HAS_CODEBRIX;HAS_CODEBRIX_WINUI</DefineConstants>

The core package's build targets also add these constants to projects that
reference it; declaring them yourself is the reference-app convention and is
harmless. The head packages additionally define the head-specific constants for
you - do not define those by hand. Every head defines HAS_CODEBRIX_DESKTOP, and
one of these pairs:

    HAS_CODEBRIX_DESKTOP_LINUX     __CODEBRIX_DESKTOP_LINUX__     Linux desktop
    HAS_CODEBRIX_DESKTOP_WINDOWS   __CODEBRIX_DESKTOP_WINDOWS__   Windows
    HAS_CODEBRIX_DESKTOP_MACOS     __CODEBRIX_DESKTOP_MACOS__     macOS
    HAS_CODEBRIX_DESKTOP_LINUX_FB  __CODEBRIX_DESKTOP_LINUX_FB__  frame buffer

Every head also defines __DESKTOP__. Whether a run of the Linux head
is on X11 or on Wayland is not known when it is compiled, so there is no
constant for that.

================================================================================

WRITING XAML AND VIEWS
======================
Write standard WinUI XAML. A minimal MainPage:

    <Page
        x:Class="MyApp.Views.MainPage"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
        <StackPanel HorizontalAlignment="Center" VerticalAlignment="Center">
            <TextBlock Text="Hello from CodeBrix.Platform" />
            <Button Content="Click me" Click="OnClick" />
        </StackPanel>
    </Page>

Code-behind (MainPage.xaml.cs):

    using Microsoft.UI.Xaml.Controls;

    namespace MyApp.Views;

    public sealed partial class MainPage : Page
    {
        public MainPage() => InitializeComponent();
        void OnClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) { /* ... */ }
    }

CONDITIONAL XAML PREFIXES. An element or attribute with the prefix desktop: is
kept in a page that is compiled into a head, and left out of a page that is
compiled into a class library; not_desktop: is the reverse.

    xmlns:desktop="http://codebrix.platform/desktop"
    xmlns:not_desktop="http://schemas.microsoft.com/winfx/2006/xaml/presentation"

    <desktop:TextBlock Text="Compiled into a head" />

Both prefixes are RESERVED, by their name: never give one to a namespace of your
own. With xmlns:desktop="using:MyApp.Desktop" the elements of a class library's
page are left out without an error.

Bind to view models from your .Core project using standard {Binding} / {x:Bind}
- a full example is in COMPLETE EXAMPLES. Controls, panels, styles, visual
states, animations, ListView/GridView with data templates, NavigationView,
TabView, Flyouts, MenuBar, CommandBar, ScrollViewer, SplitView, Slider,
ToggleSwitch, ComboBox, DatePicker/TimePicker, ProgressRing, Image (with the
Svg add-in for SVG), TextBox/PasswordBox/RichEditBox, and the rest of the
Microsoft.UI.Xaml.Controls surface are written exactly as in WinUI
documentation. A member that is present but not backed by an implementation
throws a "not implemented" exception naming it - see WHAT THIS PACKAGE DOES
NOT DO.

IMAGE SOURCE URIS: Image.Source, ImageBrush.ImageSource, BitmapImage.UriSource,
SvgImageSource.UriSource (with the Svg add-in) and the picture icons (BitmapIcon,
ImageIcon) take

    ms-appx:///Assets/logo.png          a file shipped beside the application
    ms-appdata:///local/logo.png        a file in the application's data folders
    file:///..., http(s)://...          a file on disk, a web address
    embedded://MyApp.Core/MyApp.Assets.logo.png
                                        a file compiled into an assembly
                                        (<EmbeddedResource> in its .csproj)

In an embedded:// URI the host is the assembly's simple name; "." means the
assembly that contains your App class. The rest is the manifest resource name,
normally <RootNamespace>.<folder>.<file>, letter case included; the token
"(assembly)" in it is replaced by the assembly's name, and percent-escapes (%20)
are undone. It names exactly one resource: there is no .scale-200 lookup as for
ms-appx:///. A missing assembly or resource fails the image as a missing file
does (BitmapImage and Image raise ImageFailed), and a warning in the log names
both. LoadedImageSurface.StartLoadFromUri takes the same forms. To open an
embedded:// URI in your own code use EmbeddedResourceScheme
(CodeBrix.Platform.Helpers):

    if (EmbeddedResourceScheme.IsResourceUri(uri))
    {
        using var stream = EmbeddedResourceScheme.OpenRead(uri);
        // FileNotFoundException when the assembly or the resource is missing
    }

PASSWORDBOX MASK CHARACTER: the default PasswordChar is the BULLET, U+2022, on
every head. This is an intentional divergence from WinUI, whose default is the
BLACK CIRCLE, U+25CF. A CodeBrix.Platform application draws its text from the
fonts it ships, and U+25CF is missing from several of the application-font
packages (every Open Sans face and every Roboto Mono face among them; Roboto and
Merriweather carry it), so a black-circle default would be drawn from whatever
font the host happened to have - and a masked line drawn in a borrowed font
takes that font's line height, so a PasswordBox would change height as it
empties and fills. U+2022 is in every face of every application-font package,
so the default mask is always drawn from the application's own font, and a
default-style PasswordBox is exactly as tall as a default-style TextBox of the
same font and size, empty or full, on every head. Set PasswordChar yourself to
get another glyph (PasswordChar="&#x25CF;" for the WinUI look), and then choose
a font that carries it: a glyph the application's font lacks is drawn from a
host font on the desktop heads and renders as the font's missing-glyph shape
where fonts are isolated. Independently of the mask, a line of text is never
laid out shorter than its own font's line height, whatever font supplied its
glyphs.

ACCESS KEYS (Alt+letter) work on the desktop heads. Put an AccessKey on any
element and Alt plus that letter invokes it: the element's AccessKeyInvoked
event is raised, and when nothing handles that event the element is invoked
through its automation peer, so a Button is clicked and a MenuFlyoutItem runs
its Click/Command with no code behind.

    <MenuBar>
        <MenuBarItem Title="File" AccessKey="F">
            <MenuFlyoutItem Text="Exit" AccessKey="X" Click="OnExit" />
        </MenuBarItem>
        <MenuBarItem Title="Edit" AccessKey="E" />
    </MenuBar>

Alt+F opens the File menu; while it is open a bare "X" invokes Exit; Escape
closes the menu. Tapping Alt on its own enters access-key display mode and
raises AccessKeyDisplayRequested on the elements of the active scope (key tips
- the floating letter badges - are not drawn, so nothing appears on screen
unless your own handler draws it); Escape or an unmatched letter leaves display
mode and raises AccessKeyDisplayDismissed. IsAccessKeyScope and
AccessKeyScopeOwner are honoured, and an open popup's content is the active
scope, which is what makes an open menu's items answer their letters.
AccessKeyManager.IsDisplayModeEnabled / EnterDisplayMode(XamlRoot) /
ExitDisplayMode() / IsDisplayModeEnabledChanged are available;
AccessKeyManager.AreKeyTipsEnabled has no visual effect for the same reason.

To open a menu from your own code, call MenuBarItem.Invoke() - it toggles the
item's flyout with the menu bar's own placement and arrow-key wiring.

INJECTED INPUT. InputInjector.TryCreate() (call it on the UI thread) injects
mouse, touch and keyboard input into the application's own window, as in WinUI.
InjectKeyboardInput delivers each key exactly as a key of the real keyboard:
the focused element's PreviewKeyDown/KeyDown/PreviewKeyUp/KeyUp, Tab and arrow
focus moves, access keys, KeyboardAccelerators, and the character the key types
into a TextBox. VirtualKey keys type what a US keyboard types (Shift and Caps
Lock applied; nothing while Control, Alt or a Windows key is held); use
InjectedInputKeyOptions.Unicode (the character in ScanCode) for any other text,
and InjectedInputKeyOptions.ScanCode for set-1 scan codes. A modifier injected
down stays down until it is injected up, and also applies to injected mouse and
touch input. Keys are delivered synchronously on the calling thread.
KnownSimpleHapticsControllerWaveforms returns the HID haptics usage values
(Click 0x1003 ... GalaxyPenContinuous 0x1011), as WinUI does.

LISTBOX. ListBox and ListBoxItem work as in WinUI: SelectionMode Single (the
default), Multiple (each tap or Space toggles an item) and Extended (a tap
selects one item, Shift+tap / Shift+arrow extends from the anchor, Control+tap
toggles, Control+arrow moves only the focus, Control+A selects all);
SingleSelectionFollowsFocus (default true); SelectedItems; SelectAll();
ScrollIntoView(item); the arrow keys, Home, End, PageUp and PageDown. The
default ListBoxItem template has WinUI's visual states (Selected,
SelectedPointerOver, SelectedPressed, ...). The default items panel is a
StackPanel (it stands in for VirtualizingStackPanel, which is not implemented),
so a ListBox realizes every item: use a ListView for long lists.

TITLEBAR. The WinUI 3 TitleBar control works: Title, Subtitle, IconSource,
IsBackButtonVisible, IsBackButtonEnabled, IsPaneToggleButtonVisible,
LeftHeader, Content, RightHeader, BackRequested and PaneToggleRequested, with
WinUI's default template (32 pixels tall, 48 with a header or content). Its
default style comes with XamlControlsResources. It is an ordinary element: it
draws where you put it, and it changes nothing about a window that does not
use it - nothing draws a second title bar. As in WinUI, a TitleBar with a Title
also sets the window's title (AppWindow.Title), and gives the previous title
back when it leaves the visual tree. To put it in the window's title-bar area,
do what WinUI does:

    ExtendsContentIntoTitleBar = true;   // in the Window
    SetTitleBar(AppTitleBar);            // the TitleBar, placed at the top of the content

How far that goes depends on the head. The Windows head removes the native title
bar and draws the caption buttons (minimize, maximize, close) over the top
right; the TitleBar keeps its right end clear of them, and marks its buttons,
headers and interactive content as click-through regions of the draggable
caption. The Linux, macOS and frame-buffer heads do not extend content into a
title bar: there ExtendsContentIntoTitleBar changes nothing about the window -
the native title bar and its window buttons stay (Linux, macOS), and the
TitleBar lays out as a normal element at the top of your content, under the
native title bar. The same code therefore runs everywhere; only Windows gets
the combined title bar.

GROUPED LISTS. A ListView or GridView bound to a grouped collection view
(CollectionViewSource with IsSourceGrouped) shows group headers when it has a
GroupStyle, as in WinUI. Its ItemsStackPanel honours GroupHeaderPlacement
(Left puts each header beside its group, level with the group's first item)
and GroupPadding (space around every group), and AreStickyGroupHeadersEnabled
(with Top placement):

    <ListView.ItemsPanel>
        <ItemsPanelTemplate>
            <ItemsStackPanel GroupHeaderPlacement="Left" GroupPadding="12,8,12,8" />
        </ItemsPanelTemplate>
    </ListView.ItemsPanel>

A GridView's default items panel (a wrap panel standing in for ItemsWrapGrid,
which is not implemented) heads each group with its header above the group and
has no placement or padding options; give the GridView an ItemsStackPanel for
them.

MENU BAR KEYBOARD NAVIGATION follows classic Windows menus. With a menu open,
Up/Down move between its items and Enter invokes one; Right (or Left) on an
item without a submenu closes that menu and opens the next (or previous) one
with its first item highlighted, wrapping at the ends. Escape closes an open
menu and leaves its title highlighted; a second Escape leaves the menu bar -
the highlight goes and keyboard focus returns to whatever had it before the
menus were entered (a game surface, say). An Escape that nothing else uses
(no focused element, no keyboard accelerator) while no menu is open always
clears every menu-title highlight and takes focus off the menu bar. Access-key
mode that Alt+letter carried into an open menu ends when that menu closes,
however it closes, so Alt+letter works again afterwards.
Running a menu command ends the menus too: when a menu closes because one of
its items ran (Enter or a click), keyboard focus goes back to where it was
before the menus were entered, and a menu shortcut pressed while another menu
is open closes that menu before its command runs.

MENU ITEM SHORTCUT TEXT is opt-in. A MenuFlyoutItem always shows an explicitly
set KeyboardAcceleratorTextOverride at its right-hand side. To have items that
carry KeyboardAccelerators show their text automatically ("Ctrl+S", built from
the first accelerator) as WinUI does, set this once at startup, before any
menu is shown:

    global::CodeBrix.Platform.UI.FeatureConfiguration.MenuFlyoutItem
        .ShowKeyboardAcceleratorText = true;

The default is false: an app that does not opt in shows no such text.

MENU ITEM SHORTCUTS WORK APP-WIDE. A KeyboardAccelerator on a MenuFlyoutItem
(or a ToggleMenuFlyoutItem, or an item in a MenuFlyoutSubItem) of a MenuBar
that is on screen fires wherever keyboard focus is, with its menu closed -
Ctrl+S runs File > Save as in WinUI. The focused element still gets the key
first: an accelerator is only tried when the key's KeyDown was not handled, so
a focused control (a game surface, say) that sets e.Handled = true for a key
keeps that key for itself. Disabled or collapsed items, menus and menu bars
never fire, and accelerators with a ScopeOwner are left to their scope.

COMMAND BARS work on the desktop heads, written exactly as in WinUI: CommandBar
with PrimaryCommands and SecondaryCommands, AppBarButton, AppBarToggleButton,
AppBarSeparator and AppBarElementContainer, DefaultLabelPosition
(Bottom / Right / Collapsed), ClosedDisplayMode (Compact / Minimal / Hidden),
IsOpen, IsSticky, IsDynamicOverflowEnabled, a Flyout on an AppBarButton, and a
KeyboardAccelerator whose text a command in the overflow shows for itself.
Pasted WinUI CommandBar XAML needs no prefix changes, because the default XAML
namespace of a page is already Microsoft.UI.Xaml.Controls:

    <CommandBar DefaultLabelPosition="Right">
        <AppBarButton Icon="Save" Label="Save">
            <AppBarButton.KeyboardAccelerators>
                <KeyboardAccelerator Key="S" Modifiers="Control" />
            </AppBarButton.KeyboardAccelerators>
        </AppBarButton>
        <AppBarToggleButton Icon="Highlight" Label="Highlight" />
        <AppBarSeparator />
        <AppBarElementContainer>
            <ComboBox MinWidth="110" VerticalAlignment="Center" />
        </AppBarElementContainer>
        <CommandBar.SecondaryCommands>
            <AppBarButton Icon="Setting" Label="Settings" />
        </CommandBar.SecondaryCommands>
    </CommandBar>

An open bar OVERLAYS the content below it rather than reflowing the page: the
bar keeps its closed display mode's height and reveals the label row by moving
its own clip, which is WinUI's own behaviour.

ICONS ON AN AppBarButton: SymbolIcon, FontIcon, PathIcon, BitmapIcon (a PNG or
any other format the image decoder reads) and IconSourceElement over any
IconSource all work with the core package alone. SVG does NOT: the core package
deliberately has no dependency on an SVG library, so an SVG icon on an
AppBarButton requires the application to reference the Svg add-in
(CodeBrix.Platform.Svg.ApacheLicenseForever), or the CommandBar add-in
(CodeBrix.Platform.CommandBar.ApacheLicenseForever), which brings it and adds
icon types that drop straight into AppBarButton.Icon.

================================================================================

PLATFORM-SPECIFIC NOTES
=======================

WINDOWS:
  - One head, plain net10.0, for x64 and arm64. It draws with Direct3D 12, or
    with the CPU when that is not available.
  - The project file needs the RootNamespace line (see PROJECT & HEAD NAMING),
    and Main must be synchronous and [STAThread] (see THE BOOTSTRAP).
  - Content can be extended into the title bar, with the system's snap layouts;
    data can be dragged out to other applications.

macOS:
  - The macOS head package contains a small native library (a universal
    binary; runs on Apple Silicon and Intel Macs) for the system menu bar, the
    Dock badge, file panels, web views and media. Windows are SDL3's and
    drawing is Metal's, with the software renderer as the fallback.
  - UseMacOS(mac => mac.UseSystemMenuBar()) opts into the system menu bar;
    UseMacOS() keeps the in-window menu. See MACOS in PER-HEAD CONFIGURATION.

LINUX (desktop, X11 and Wayland):
  - One head for both. In a Wayland session it is a native Wayland client; in an
    X11 session it is an X11 client. See LINUX DESKTOP in PER-HEAD CONFIGURATION
    for how it chooses and how to force one.
  - It draws with Vulkan, or with the CPU when no Vulkan driver is found (see
    CHOOSING THE RENDERER).
  - Both have: keyboard, mouse, touch and pen input, multiple windows,
    fractional display scales, a rich clipboard, the desktop's light or dark
    theme, file pickers through the desktop portal, and the native title bar
    (ExtendsContentIntoTitleBar keeps it).
  - Touch reaches the application as touch, not as an emulated mouse.
  - The WebView and MediaPlayer add-ins draw into the page like any other
    content. The head does not host native views of other toolkits in a
    ContentPresenter.
  - On Raspberry Pi OS (labwc) an X11 window may come up borderless; a labwc
    windowRule with serverDecoration="yes" in ~/.config/labwc/rc.xml fixes it.
  - WAYLAND, window decorations: on KDE and wlroots-family compositors the
    server draws them; on GNOME and Cinnamon they come from the system's
    libdecor (packages "libdecor-0-0" + "libdecor-0-plugin-1-gtk";
    preinstalled on most GNOME desktops).
  - WAYLAND, the window and taskbar icon: where the compositor has no protocol
    for window icons, it comes from a .desktop file whose name matches the app
    id (the appxmanifest package name, falling back to the entry assembly
    name), placed in ~/.local/share/applications or /usr/share/applications
    with an Icon= entry.
  - WAYLAND, Window.Activate() is subject to the compositor's focus-stealing
    policy: without a recent user interaction the compositor may only flag the
    window as demanding attention rather than focusing it.
  - WAYLAND, what will never work (window positioning, always-on-top, and
    friends): see WHAT THIS PACKAGE DOES NOT DO.

LINUX (framebuffer):
  - Use the framebuffer head for embedded/kiosk devices with no X11/desktop
    environment. Same app code; different head package and
    ".UseLinuxFrameBuffer()". The application owns the whole panel: there is
    no window manager, no window chrome, and one surface.
  - Rendering is on the CPU, onto the FRAMEBUFFER device (default /dev/fb0),
    at the console and over SSH alike.
    The process needs read/write access to the framebuffer device and the
    input devices - typically the "video" and "input" groups on a
    Debian-family system - and a getty must not be fighting for the console.
    Without a usable framebuffer device the process ends at once, with a
    message on standard error and exit code 1.
  - Input: libinput (touch, mouse, keyboard); libxkbcommon keymaps. Touch
    works with no configuration; a touch-only device wants DisableMouseCursor().
  - Pickers, on-screen keyboard and clipboard are opt-in builder calls (see
    PER-HEAD CONFIGURATION). Without them the picker APIs throw
    NotSupportedException and clipboard use logs "not implemented".
  - Debug it from CodeBrix.Develop: the IDE runs the app against the Emulated
    head package in its emulator window; nothing in your project changes.

================================================================================

THE CANONICAL REFERENCE APPLICATION
===================================
"JustBetweenUs" is THE reference application that demonstrates the entire
structure described in this document. When in doubt, read it.

    Repository:  https://github.com/ellisnet/CodeBrix.Platform
    Branch:      main
    Folder:      samples/CodeBrixPlatform/JustBetweenUs/

(The application also has a repository of its own,
https://github.com/ellisnet/JustBetweenUs. Where its heads differ from the ones
described here, follow this guide.)

Project map (in that folder; the folder names follow the PROJECT & HEAD NAMING
rules above):

    JustBetweenUs.Core/              The .Core library (framework + add-in
                                     references, view models, services).
    JustBetweenUs.UI/                The .UI shared project (.shproj + .projitems):
                                     App.xaml, App.xaml.cs, Views/MainPage.xaml(.cs).
    JustBetweenUs.Linux/             Linux desktop head     -> .UseLinux()
    JustBetweenUs.Windows/           Windows head           -> .UseWindows()
    JustBetweenUs.MacOS/             macOS head             -> .UseMacOS()
    JustBetweenUs.LinuxFrameBuffer/  Linux framebuffer head -> .UseLinuxFrameBuffer()

This copy builds the framework from source, so its project files have
ProjectReference lines, and feature constants, where yours have only the
PackageReference lines shown in this guide. For project files exactly as an
application writes them, read samples/CodeBrixPlatform/KeyPressTester_packages
in the same repository.

To read a file directly, fetch its raw content, e.g.:

    https://raw.githubusercontent.com/ellisnet/CodeBrix.Platform/main/samples/CodeBrixPlatform/JustBetweenUs/JustBetweenUs.Linux/Program.cs

Study these files to scaffold your own app:
  - JustBetweenUs.Core/JustBetweenUs.Core.csproj  (which references go in .Core)
  - JustBetweenUs.UI/JustBetweenUs.UI.projitems   (shared-project file layout)
  - JustBetweenUs.UI/App.xaml.cs                  (font + logging + launch pattern)
  - JustBetweenUs.<Head>/Program.cs               (per-head bootstrap)

================================================================================

COMPLETE EXAMPLES
=================
The project files (csproj, projitems, shproj), App.xaml, App.xaml.cs and every
head's Program.cs are given verbatim in the sections above. What follows is a
complete view + view model that exercises binding, dispatching, a dialog, a
picker and the clipboard, and runs unchanged on every head.

MyApp.Core/ViewModels/MainViewModel.cs:

    using System.Collections.ObjectModel;
    using System.ComponentModel;
    using System.Runtime.CompilerServices;

    namespace MyApp.ViewModels;

    public class MainViewModel : INotifyPropertyChanged
    {
        private string _status = "Ready";
        private bool _isBusy;

        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<string> Files { get; } = new();

        public string Status
        {
            get => _status;
            set { if (_status != value) { _status = value; OnPropertyChanged(); } }
        }

        public bool IsBusy
        {
            get => _isBusy;
            set { if (_isBusy != value) { _isBusy = value; OnPropertyChanged(); } }
        }

        void OnPropertyChanged([CallerMemberName] string name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

MyApp.UI/Views/MainPage.xaml:

    <Page
        x:Class="MyApp.Views.MainPage"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:conv="using:CodeBrix.Platform.UI.Converters"
        xmlns:toolkit="using:CodeBrix.Platform.UI.Toolkit">
        <Page.Resources>
            <conv:BoolToVisibilityConverter x:Key="BoolToVis" />
        </Page.Resources>
        <Grid Padding="16" RowSpacing="8">
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto" />
                <RowDefinition Height="*" />
                <RowDefinition Height="Auto" />
            </Grid.RowDefinitions>

            <StackPanel Orientation="Horizontal" Spacing="8">
                <Button Content="Open file..." Click="OnOpenFile" />
                <Button Content="Copy status" Click="OnCopyStatus" />
                <Button Content="Confirm" Click="OnConfirm" />
                <Button Content="Slow work" Click="OnSlowWork" />
                <ToggleSwitch Header="Dark" Toggled="OnThemeToggled" />
                <ProgressRing IsActive="True"
                              Visibility="{x:Bind ViewModel.IsBusy, Mode=OneWay, Converter={StaticResource BoolToVis}}" />
            </StackPanel>

            <toolkit:ElevatedView Grid.Row="1" Elevation="8" Background="{ThemeResource LayerFillColorDefaultBrush}">
                <ListView ItemsSource="{x:Bind ViewModel.Files}" />
            </toolkit:ElevatedView>

            <TextBlock Grid.Row="2" Text="{x:Bind ViewModel.Status, Mode=OneWay}" />
        </Grid>
    </Page>

MyApp.UI/Views/MainPage.xaml.cs:

    using System;
    using System.Threading.Tasks;
    using Microsoft.UI.Xaml;
    using Microsoft.UI.Xaml.Controls;
    using MyApp.ViewModels;
    using Windows.ApplicationModel.DataTransfer;
    using Windows.Storage.Pickers;

    namespace MyApp.Views;

    public sealed partial class MainPage : Page
    {
        public MainViewModel ViewModel { get; } = new();

        public MainPage() => InitializeComponent();

        async void OnOpenFile(object sender, RoutedEventArgs e)
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add("*");
            var file = await picker.PickSingleFileAsync();
            if (file is not null)
            {
                ViewModel.Files.Add(file.Path);
                ViewModel.Status = $"Opened {file.Name}";
            }
        }

        void OnCopyStatus(object sender, RoutedEventArgs e)
        {
            var package = new DataPackage();
            package.SetText(ViewModel.Status);
            Clipboard.SetContent(package);
        }

        async void OnConfirm(object sender, RoutedEventArgs e)
        {
            var dialog = new ContentDialog
            {
                Title = "Clear the list?",
                Content = $"{ViewModel.Files.Count} entries will be removed.",
                PrimaryButtonText = "Clear",
                CloseButtonText = "Keep",
                XamlRoot = XamlRoot,
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                ViewModel.Files.Clear();
                ViewModel.Status = "Cleared";
            }
        }

        void OnSlowWork(object sender, RoutedEventArgs e)
        {
            ViewModel.IsBusy = true;
            var queue = DispatcherQueue;                    // UI thread's queue
            _ = Task.Run(async () =>
            {
                await Task.Delay(2000);                     // background work
                queue.TryEnqueue(() =>
                {
                    ViewModel.Status = $"Finished at {DateTime.Now:T}";
                    ViewModel.IsBusy = false;
                });
            });
        }

        void OnThemeToggled(object sender, RoutedEventArgs e)
        {
            // per-element theme, applied to the page's whole subtree at run time
            RequestedTheme = ((ToggleSwitch)sender).IsOn ? ElementTheme.Dark : ElementTheme.Light;
        }
    }

Head-specific configuration examples (Program.cs) are in PER-HEAD CONFIGURATION.

================================================================================

MINIMUM VIABLE PROJECT
======================
The smallest runnable app: one .Core library, one .UI shared project, one head
(here Linux). Its files:

    MyApp.Core/MyApp.Core.csproj          THE .Core PROJECT, keeping only the
                                          CodeBrix.Platform.ApacheLicenseForever
                                          reference
    MyApp.UI/MyApp.UI.projitems           THE .UI SHARED PROJECT (A)
    MyApp.UI/MyApp.UI.shproj              THE .UI SHARED PROJECT (B)
    MyApp.UI/App.xaml                     THE .UI SHARED PROJECT (C)
    MyApp.UI/App.xaml.cs                  APP.XAML.CS PATTERNS (drop the font
                                          line if you ship no font package)
    MyApp.UI/Views/MainPage.xaml(.cs)     WRITING XAML AND VIEWS
    MyApp.Linux/MyApp.Linux.csproj        THE PLATFORM HEAD PROJECTS with
                                          CodeBrix.Platform.Runtime.Linux.ApacheLicenseForever
    MyApp.Linux/Program.cs                THE BOOTSTRAP with .UseLinux()

    dotnet run --project MyApp.Linux/MyApp.Linux.csproj

The smallest .Core csproj:

    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup>
        <TargetFramework>net10.0</TargetFramework>
        <RootNamespace>MyApp</RootNamespace>
        <DefineConstants>$(DefineConstants);HAS_CODEBRIX;HAS_CODEBRIX_WINUI</DefineConstants>
      </PropertyGroup>
      <ItemGroup>
        <PackageReference Include="Microsoft.Extensions.Logging.Console" />
        <PackageReference Include="CodeBrix.Platform.ApacheLicenseForever" />
      </ItemGroup>
    </Project>

Adding a second platform = one more head folder with the other head package and
the other .Use...() call (and, on Windows, the RootNamespace line). Nothing else
changes.

================================================================================

PERFORMANCE TIPS
================
  - KNOW WHICH RENDERER RUNS. The desktop heads draw on the GPU and fall back
    to the CPU by themselves; the "Rendering:" line in the log says which it is
    (see CHOOSING THE RENDERER). The GPU wins for large windows and animation;
    the CPU is perfectly adequate for form-style UIs, starts a little faster,
    and is the only option in a virtual machine without a GPU and on the frame
    buffer. Choose it with UseRenderer(HostRenderer.Software) or, for one run,
    CODEBRIX_RENDERER=software.
  - WINDOWS TIMERS: while anything on screen moves, the framework turns Windows'
    1 ms timer on, and off again a second after the last movement, so animation
    and video need nothing from you. When NOTHING on screen moves, Task.Delay,
    Thread.Sleep and System.Threading.Timer wake only about every 15.6 ms. An
    application that needs exact short waits without drawing (audio or MIDI
    sequencing, polling an instrument) asks for the timer itself, before
    host.Run(), with CodeBrix.Sdl3 (it comes with this package):
        SDL3.SDL_SetHint(SDL3.SDL_HINT_TIMER_RESOLUTION, "1");
    It then stays on for the whole run, and costs battery.
  - THROTTLE THE FRAME RATE where it helps: LinuxHostBuilder.RenderFrameRate
    (default: the display's refresh rate). A kiosk dashboard that updates once
    a second, or a battery-powered device, does not need 60 frames per second.
    An application in which nothing moves draws nothing, on every head.
  - CUSTOM SKIA DRAWING: use GfxCanvasElement, which draws straight into the
    frame. Drawing into a bitmap and showing that costs a full copy per paint
    and never uses the GPU.
  - WEBGPU CONTENT: try UseDirectGpuRenderingMode() - WebGpuRenderView, and any
    add-in that supports it, then composites on the head's own
    device instead of reading every frame back to the processor.
    Experimental; measure.
  - LET THE FRAMEWORK SKIP CLEAN SUBTREES:
    FeatureConfiguration.Rendering.EnableVisualSubtreeSkippingOptimization (and
    its two thresholds) avoids re-rendering subtrees that have not changed.
  - TEXT: keep FeatureConfiguration.TextBlock.IsMeasureCacheEnabled at its
    default (true). Preload fonts with FontFamilyHelper.PreloadAsync so the
    first screen does not re-layout when the font arrives.
  - LISTS: ListView/GridView virtualize; FeatureConfiguration.ListViewBase.
    DefaultCacheLength (1.0) trades memory for scroll smoothness. Use
    ObservableCollection<T> rather than resetting ItemsSource.
  - NAVIGATION: FeatureConfiguration.Page.IsPoolingEnabled reuses Page
    instances across Frame navigations in navigation-heavy apps.
  - BINDING: prefer {x:Bind} (compiled) over {Binding} in hot templates.
  - LOGGING: the DEBUG-only logging block in App.InitializeLogging is DEBUG-only
    on purpose; console logging at Information level in Release costs frames.
    Keep "CodeBrix.Platform" filtered to Warning.
  - FRAMEBUFFER: ScaleUserInterface keeps every real pixel (no upscaling), so
    it costs no fill rate; software rendering at very high resolutions does -
    keep the panel's native resolution in mind.

================================================================================

COMMON PITFALLS TO AVOID
========================
 1. DO NOT confuse package ids with namespaces. Package ids carry a license
    suffix (".ApacheLicenseForever" / ".MitLicenseForever" /
    ".LgplLicenseForever"); namespaces do not (they are "CodeBrix.Platform.*",
    "Microsoft.UI.Xaml.*").

 2. DO NOT reference a platform head package in the .Core library, and DO NOT
    put more than one head package in a single head project. One head project ==
    one head package. DO NOT put add-in packages in a head project either -
    they belong in .Core, referenced once.

 3. DO NOT forget the HAS_CODEBRIX and HAS_CODEBRIX_WINUI defines in the .Core
    library AND in every head. Missing them causes incorrect conditional
    compilation.

 4. DO NOT leave the RootNamespace line out of the Windows head, and do not set
    it to MyApp or MyApp.Windows (CS0436 / CS0234 on that head only - see
    PROJECT & HEAD NAMING).

 5. DO NOT make a head's Main asynchronous, and DO NOT drop [STAThread]: on
    Windows web views and drag and drop between applications then fail.

 6. DO NOT set <UseWPF>true</UseWPF> or a net10.0-windows target framework on
    any head. The Windows head is plain net10.0; WPF's build targets would
    misinterpret your XAML pages.

 7. DO NOT forget to declare your .xaml as <Page> items in each head and to
    import the .UI .projitems. The shared XAML is compiled INTO the head; it is
    not a standalone assembly. Do not move the Views into .Core.

 8. DO NOT target a framework below .NET 10. CodeBrix.Platform requires net10.0.

 9. DO NOT call CodeBrixPlatformHostBuilder before App.InitializeLogging(). The
    reference app calls InitializeLogging() first in every head's Main.

10. DO NOT assume X11 on Linux. The Linux head is a native Wayland client in a
    Wayland session. Code that needs an X window id, or window positioning,
    either checks what it got (GetNativeWindow() returns an X11NativeWindow
    only on X11) or forces X11 with VideoDriver(LinuxVideoDriver.X11).

11. DO NOT mix two Skia libraries. The framework's Skia is
    CodeBrix.GraphicsCore.Skia, whose types start with Gfx: GfxCanvas, GfxPaint.
    SkiaSharp's types start with SK (SKCanvas, SKPaint); nothing converts one
    into the other, and only the SkiaSharp.Views package takes them. Nothing in
    the framework needs a SkiaSharp or HarfBuzz package.

12. DO NOT show a ContentDialog without setting XamlRoot, and DO NOT keep two
    on screen at once - re-showing a dialog that is already showing throws
    InvalidOperationException ("A ContentDialog is already opened.").

13. DO NOT set Application.RequestedTheme after InitializeComponent() - it
    throws NotSupportedException. Switch themes at run time with
    FrameworkElement.RequestedTheme on the root element instead.

14. DO NOT touch UI objects from a background thread. Capture DispatcherQueue
    on the UI thread and TryEnqueue back; check HasThreadAccess when unsure.

15. DO NOT expect pickers, an on-screen keyboard or a clipboard on the
    FrameBuffer head unless you enabled them on the FramebufferHostBuilder;
    the picker APIs throw NotSupportedException otherwise.

16. DO NOT reference CodeBrix.Platform.Runtime.ApacheLicenseForever or the
    FrameBuffer.Emulated package directly. The first is transitive; the second
    is the IDE's business.

17. DO NOT rely on window positioning or always-on-top on Wayland - they are
    protocol-level no-ops (see below). Design the UI so it does not need them,
    or accept that they only work on X11, Windows and macOS.

18. DO NOT set FeatureConfiguration.Font.DefaultTextFontFamily after the first
    text has been measured; set it in the App constructor. A bundled font must
    be referenced from .Core so every head ships it.

19. DO NOT expect a "not implemented" member to work by trying harder: the
    message names the member; find an implemented alternative (NOT-IMPLEMENTED.md
    on GitHub explains the policy).

20. DO NOT expect a modifier key the desktop reserved for itself to reach your
    application: Cinnamon takes Alt for its window drag and its window menu, so
    bind Shift and Control for a modifier-aware click. The key state
    (InputKeyboardSource.GetKeyStateForCurrentThread, CoreWindow.GetKeyState)
    follows the modifier mask carried by every routed key and pointer event and
    is cleared when the window loses focus, so a press or a release the desktop
    swallowed cannot leave a modifier reading "held".

================================================================================

WHAT THIS PACKAGE DOES NOT DO
=============================
  - Warnings and errors with a CodeBrix.Platform code, and what they mean:
      CBX0001   the type or member is not implemented (see below)
      CBX0002   Dispose is called on a native view; remove the call
      CBX0003   a native view implements DependencyObject
      CBX0006   a XAML type never calls InitializeComponent()
      CBX0007   a control needs a package that is not referenced (named in
                the message)
      CBX0008   a binding is set on a property the element does not have
      CBX0009   a page uses skia: or not_skia:, the former names of the
                conditional prefixes desktop: and not_desktop:
      CBXB0001  this package and the upstream one it derives from are both
                referenced; remove the upstream one
      CBXB0002  a Windows App SDK project references a CodeBrix.Platform
                project that has no Windows App SDK target framework
      CBXB0003  a .resw file is skipped: its folder name is not a language
                the build recognizes
      CBXX0001  a ProgressRing is shown and the Lottie add-in package is not
                referenced (written to the log and in place of the ring)
  - No WebAssembly/browser target. No iOS target. Android is not a head of this
    framework: the separate CodeBrix.Android package family hosts a CodeBrix.Platform
    application's XAML and code on Android, and an Android head never references
    the packages in this repository.
  - The optional capabilities (OpenGL content, 3D models, Lottie, SVG,
    media/audio playback, web view, editor, terminal, charts, flex layout,
    settings store) are NOT in the packages this file covers; they are separate
    add-in packages (see the catalogue in INSTALLATION).
  - Every WinUI/UWP type and member exists so code and XAML compile unchanged,
    but a subset are not backed by an implementation and throw a "not
    implemented" exception that names the member. See
    https://github.com/ellisnet/CodeBrix.Platform/blob/main/NOT-IMPLEMENTED.md
  - These whole TYPES are not implemented anywhere, and the build tells you:
    code (or XAML) that uses one of them, or any of its members, gets warning
    CBX0001 - an ERROR under TreatWarningsAsErrors. Do not use them (the CBX0001
    text names the type; pick an implemented alternative), or, if the call is
    guarded and deliberate, suppress CBX0001 at that line:
      Microsoft.UI.Xaml.Controls: ItemsWrapGrid (use ItemsStackPanel or
        WrapPanel; GridView's own default panel needs nothing from you)
      Microsoft.UI.Xaml.Controls.Primitives: GridViewItemPresenter,
        ListViewItemPresenter (the item templates use ListViewItem /
        GridViewItem's own ContentPresenter template; do not re-template items
        with these presenters)
      Windows.ApplicationModel.Appointments: AppointmentManager, AppointmentStore
      Windows.ApplicationModel.Background: BackgroundTaskDeferral
      Windows.ApplicationModel.Calls: PhoneCallHistoryEntryReader,
        PhoneCallHistoryManager, PhoneCallHistoryStore, PhoneCallManager
      Windows.ApplicationModel.Chat: ChatMessageManager
      Windows.Data.Pdf: PdfDocument, PdfPage, PdfPageDimensions,
        PdfPageRenderOptions
      Windows.Devices.Geolocation: Geolocator
      Windows.Devices.Midi: IMidiOutPort
      Windows.Devices.Power: Battery, BatteryReport
      Windows.Devices.Radios: Radio
      Windows.Devices.Sensors: HingeAngleReading,
        HingeAngleSensorReadingChangedEventArgs
      Windows.Gaming.Input: IGameController
      Windows.Media.SpeechRecognition: SpeechRecognitionResult, SpeechRecognizer
      Windows.Networking: HostName
      Windows.Networking.Connectivity: ConnectionCost, IPInformation
      Windows.Phone.Devices.Notification: VibrationDevice
      Windows.Services.Maps: MapLocationFinder
      Windows.Storage: KnownFolders
      Windows.System.Display: DisplayRequest
      Windows.UI.StartScreen: JumpListItem
      Windows.UI.ViewManagement: StatusBar
  - ListPickerFlyoutPresenter and PickerFlyoutPresenter stay not implemented,
    deliberately: they are the internal presenters of ListPickerFlyout and
    PickerFlyout, and an application never builds or styles one itself. Use a
    Flyout holding a ListView (or a ComboBox) for a picker.
  - Not implemented on any desktop head: showing text while an input method is
    still composing it (see TEXT INPUT under THE APP-FACING FRAMEWORK AREAS;
    committed text works); access-key KEY TIPS (access keys themselves work -
    see ACCESS KEYS under WRITING XAML AND VIEWS - but the floating letter
    badges are not drawn, and multi-character access keys typed as a sequence
    are not matched); modal windows (OverlappedPresenter.IsModal).
  - Dragging out of the application into another one works on Windows only.
  - No head draws OpenGL or Vulkan itself: GLCanvasElement (Graphics3DGL
    add-in) renders off screen and its picture is copied into the frame.
  - The Linux head hosts no native views in a ContentPresenter (the WebView and
    MediaPlayer add-ins do not need that and are unaffected).
  - The desktop heads need a glibc-based Linux, or 64-bit Windows or macOS:
    there is nothing for musl-based Linux, 32-bit ARM or 32-bit Windows.
  - The FrameBuffer head has no GPU renderer, no system clipboard (only the
    opt-in in-process text clipboard), no window management, and no
    pickers/keyboard unless enabled.

--- PERMANENT WAYLAND DIFFERENCES (protocol-inherent; not bugs, not planned work) ---

  The Wayland protocol deliberately withholds some window control from clients.
  APIs that work when the Linux head runs on X11 but are PERMANENT no-ops when
  it runs on Wayland (the calls log a one-time Warning naming the API):

  - AppWindow.Move / any window positioning. The compositor owns placement;
    clients cannot set global window coordinates, and cannot read them back
    either - AppWindow.Position always reports (0,0) on Wayland.
  - OverlappedPresenter.IsAlwaysOnTop. Core Wayland/xdg-shell has no
    always-on-top for regular application windows.
  - OverlappedPresenter.IsMinimizable / IsMaximizable. xdg-shell cannot remove
    those capabilities; compositor/decoration policy decides.

  Different, but not without effect:

  - AppWindow.Resize, ResizeClient and ApplicationView.TryResizeView set the
    size of the window's content: the size of the decorations around it is not
    known, so AppWindow.Size and ClientSize are equal. The compositor has the
    last word; a maximized, tiled or full-screen window keeps its size.
  - OverlappedPresenter.SetBorderAndTitleBar: decorations are all or nothing.
  - Minimized-state READBACK. A client can request minimize, but Wayland never
    tells it that the window is visible again, so OverlappedPresenter.State may
    report Minimized until the window is activated. (Maximize/restore state
    DOES reflect correctly, including external maximize from the titlebar.)
  - OverlappedPresenter.Restore() on a minimized window asks the compositor to
    ACTIVATE the window, the only way back the protocol has. The compositor
    decides, as with Window.Activate(): it works when another window of the
    application has the focus, and may only flag the window otherwise.
  - Drops from other applications carry files and text only, and the data
    arrives with the drop (see DRAG AND DROP BETWEEN APPLICATIONS).

================================================================================

MIGRATING FROM THE EARLIER HEADS AND SKIASHARP
==============================================
Only for an application written for the earlier packages. The names on the left
exist nowhere else in this guide: they are the old ones.

1. HEAD PACKAGES. Every head package has a new id, without ".Skia", and two of
   them replace four earlier ones. The old ids get no new versions:

    ...Runtime.Skia.X11...  and  ...Runtime.Skia.Wayland...  ->  ...Runtime.Linux...
    ...Runtime.Skia.Win32... and ...Runtime.Skia.Wpf...      ->  ...Runtime.Windows...
    ...Runtime.Skia.MacOS...                                 ->  ...Runtime.MacOS...
    ...Runtime.Skia.FrameBuffer...  (also .Emulated)         ->  ...Runtime.FrameBuffer...

   The head namespaces changed the same way: CodeBrix.Platform.UI.Runtime.Skia
   is now CodeBrix.Platform.UI.Runtime, and a log filter on a category
   CodeBrix.Platform.UI.Runtime.Skia... must be renamed, or it matches nothing.
   All packages of the family move together: do not mix an old head with a new
   core.

2. HEAD PROJECTS. Replace the X11 and Wayland head projects by one
   (MyApp.Linux), and the Win32 and WPF ones by one (MyApp.Windows, with
   <RootNamespace>MyApp.WindowsHead</RootNamespace>; see PROJECT & HEAD
   NAMING). Every head is plain net10.0.

3. START-UP CALLS:

    UseLinuxX11(...), UseLinuxWayland(...)     ->  UseLinux(...)
    UseWindowsWin32(...), UseWindowsWpf(...)   ->  UseWindows()
    RenderFrameRate on the X11 or Wayland builder
                                               ->  LinuxHostBuilder.RenderFrameRate
    RenderingBackend(...) and its two enums; RenderSurfaceType on Win32Host,
    WpfHost or MacSkiaHost                     ->  UseRenderer(HostRenderer.Gpu or .Software)
    PreloadMediaPlayer(...)                    ->  delete (the MediaPlayer add-in has
                                                   DesktopMediaPlayerExtension.PreloadVlc())
    WpfApplication(...), DispatcherScheduling(...)  ->  delete
    UseDirectSkiaCanvasMode()                  ->  delete (see 5)

   The host types X11ApplicationHost, WaylandApplicationHost, Win32Host, WpfHost
   and MacSkiaHost are gone; nothing needs them. The public base class of the
   hosts, SkiaHost, is now DesktopHost. An async Main becomes synchronous (see
   THE BOOTSTRAP). Hosting CodeBrix.Platform content inside a
   WPF application is no longer possible.

   Still there, without effect, and marked [Obsolete] (delete them): in
   FeatureConfiguration.Rendering UseVulkanOnX11, UseOpenGLOnX11,
   PreferGLESOverGLOnX11, UseVulkanOnWayland, ForceVulkanOnWayland,
   UseOpenGLOnWayland, UseOpenGLOnWin32 and UseMetalOnMacOS; on
   FramebufferHostBuilder UseKMSDRM() and DisableKMSDRM(). The environment
   variables CODEBRIX_WAYLAND_USE_EGL and CODEBRIX_FRAMEBUFFER_USE_DRM are no
   longer read.

4. COMPILATION CONSTANTS. An #if on an old name compiles without an error and is
   simply never true, so search for all of them:

    HAS_CODEBRIX_SKIA                        ->  HAS_CODEBRIX_DESKTOP
    HAS_CODEBRIX_SKIA_X11, ..._SKIA_WAYLAND  ->  HAS_CODEBRIX_DESKTOP_LINUX
    HAS_CODEBRIX_SKIA_WIN32, ..._SKIA_WPF    ->  HAS_CODEBRIX_DESKTOP_WINDOWS
    HAS_CODEBRIX_SKIA_MACOS                  ->  HAS_CODEBRIX_DESKTOP_MACOS
    HAS_CODEBRIX_SKIA_LINUX_FB               ->  HAS_CODEBRIX_DESKTOP_LINUX_FB

   The twins of the names for one system change the same way:
   __CODEBRIX_SKIA_MACOS__ becomes __CODEBRIX_DESKTOP_MACOS__, and so on. Code
   that told X11 from Wayland with a constant must ask at run time.
   __CODEBRIX_SKIA__, without a system in its name, is gone and has no twin any
   more: test HAS_CODEBRIX_DESKTOP. (__CODEBRIX_DESKTOP__ is the framework's own
   build symbol; it is never defined for an application.)

   Renamed as well: FeatureConfiguration.TextBox.UseOverlayOnSkia is now
   UseOverlayOnDesktop, and the MSBuild properties of the frame buffer heads,
   CodeBrixIsSkiaLinuxFramebufferHead and ...EmulatedHead, are now
   CodeBrixIsDesktopLinuxFramebufferHead and
   CodeBrixIsDesktopLinuxFramebufferEmulatedHead.

   The conditional XAML prefixes changed too: skia: and not_skia:, with the
   namespace http://codebrix.platform/skia, are now desktop: and not_desktop:,
   with http://codebrix.platform/desktop (see CONDITIONAL XAML PREFIXES). The
   prefix skia on SkiaSharp's own namespace,
   xmlns:skia="using:SkiaSharp.Views.Windows", stays as it is. Any other use of
   the old prefixes is build error CBX0009.

5. SKIA. The framework, and every add-in but one, uses the Skia of
   CodeBrix.GraphicsCore. Members, overloads and enum values are the same;
   namespaces, type names and packages differ. Replace the namespaces, whole
   words only, in this order:

    SkiaSharp.Skottie                    ->  CodeBrix.GraphicsCore.Skottie
    SkiaSharp.HarfBuzz, HarfBuzzSharp    ->  CodeBrix.GraphicsCore.HarfBuzz
    SkiaSharp                            ->  CodeBrix.GraphicsCore.Skia

   then the names, where the first rule that fits wins:

    SKGraphite... types                  ->  GfxGpu...    SKGraphiteRecorder -> GfxGpuRecorder
    SK... types                          ->  Gfx...       SKCanvas -> GfxCanvas
    Skia... types                        ->  GfxSkia...   SkiaExtensions -> GfxSkiaExtensions
    SK inside a method name              ->  Gfx          ToSKColor -> ToGfxColor

   Lottie's Animation and HarfBuzz's Buffer, Face, Font and Blob keep their
   names. Rename type names, not every word that starts with SK: SKSL is not
   one. The complete rules are in CodeBrix.GraphicsCore's AGENT-README (inside
   its package), SWITCHING FROM SKIASHARP. The framework's own conversions
   (Microsoft.UI.Composition.SkiaExtensions) follow the last rule: ToGfxColor,
   ToGfxRect, ToGfxPoint, ToGfxMatrix. In the project files:

    SkiaSharp, SkiaSharp.*, HarfBuzzSharp, HarfBuzzSharp.*, and their
    NativeAssets packages                ->  remove (GraphicsCore comes with the core)
    CodeBrix.SkiaSvg.MitLicenseForever   ->  CodeBrix.GraphicsCore.Svg.ApacheLicenseForever
    CodeBrix.Plotter.MitLicenseForever   ->  CodeBrix.Plotter.GraphicsCore.MitLicenseForever
    CodeBrix.Imaging.Drawing             ->  CodeBrix.Imaging.Drawing.GraphicsCore.ApacheLicenseForever
    CodeBrix.WebGpu.*                    ->  CodeBrix.GraphicsCore (namespace
                                             CodeBrix.GraphicsCore.WebGpu.Native) and
                                             CodeBrix.GraphicsCore.Graphics3D

   Code that must keep using SkiaSharp itself can: the SkiaSharp.Views package
   exists for that. It paints on the CPU with SkiaSharp, always straight into
   the buffer it presents, which is why UseDirectSkiaCanvasMode() is gone; its
   SKSwapChainPanel is gone too. The application then also references
   SkiaSharp's native package for Linux. The build no longer checks SkiaSharp
   or HarfBuzz versions, and CodeBrixAllowSkiaSharpVersionMismatch has no
   effect: delete it.

   A page that used SKXamlCanvas for its own drawing is better moved to
   GfxCanvasElement. The differences: you override RenderOverride instead of
   handling PaintSurface; units are device-independent pixels, as with
   IgnorePixelScaling = true; Invalidate() asks for the next frame instead of
   painting at once; and the canvas is the window's own, so an opening Clear
   becomes a DrawRect of the background, or goes.

6. SKCANVASELEMENT. SKCanvasElement, the element of the old add-in
   CodeBrix.Platform.Graphics2DSK, is now GfxCanvasElement in the core package,
   namespace CodeBrix.Platform.UI.Graphics. Rename it in C# and in XAML, change the
   namespace, and remove the reference to the add-in's package, which is retired.
   New: GraphiteRecorder, GraphiteContext, GraphicsDevice and
   OnGraphiteContextGoingAway.

7. OPENGL (Graphics3DGL add-in; the package id is unchanged). The namespace
   CodeBrix.Platform.WinUI.Graphics3DGL is CodeBrix.Platform.UI.Graphics3DGL.
   Skia on OpenGL is gone: for SkiaGLCanvasElement, SkiaGLPaintSurfaceEventArgs,
   SkiaGpuContext and OffscreenGLContext.CreateGrContext() use GfxCanvasElement,
   which draws on the GPU by itself; where a library took a GRContext, its
   GraphicsCore version takes a GfxGpuContext (GraphiteContext) or a
   GfxGpuRecorder (GraphiteRecorder). GLCanvasElement is unchanged.

8. WEBGPU. WebGpuRenderView is in the core package now: the reference to the
   add-in's package can go. Every WebGPU and Skia type in its API is
   CodeBrix.GraphicsCore's. WebGpuRenderView.DeviceOptions is a
   WebGpuDeviceOptions (was WebGpuSkiaDeviceOptions); validation errors are
   WebGpuValidationException, in the view's namespace (was
   WebGpuSkiaValidationException); WebGpuRenderPath has a new member,
   DirectD3D12. CodeBrix.GraphicsCore has an enum WebGpuRenderPath of its own:
   alias one of them where both namespaces are imported.

   Names: the package CodeBrix.Platform.WebGpu is now CodeBrix.Platform.Graphics,
   its namespace CodeBrix.Platform.UI.WebGpu is now CodeBrix.Platform.UI.Graphics,
   and the namespaces of the audio and video elements,
   CodeBrix.Platform.UI.AudioPlayer.Skia and CodeBrix.Platform.UI.VideoPlayer.Skia,
   are now CodeBrix.Platform.UI.AudioPlay and CodeBrix.Platform.UI.VideoPlay. In
   test projects, the package and namespace CodeBrix.Platform.PlayTest.WebGpu are
   now CodeBrix.Platform.PlayTest.Graphics, and the class CodeBrixPlayTestWebGpu is
   now CodeBrixPlayTestGraphics. A log category is the full name of the type that
   logs, so a log filter on CodeBrix.Platform.UI.WebGpu,
   CodeBrix.Platform.UI.AudioPlayer.Skia, CodeBrix.Platform.UI.VideoPlayer.Skia or
   CodeBrix.Platform.UI.WebView.Skia no longer matches: write
   CodeBrix.Platform.UI.Graphics, CodeBrix.Platform.UI.AudioPlay,
   CodeBrix.Platform.UI.VideoPlay or CodeBrix.Platform.UI.WebView. The two public
   classes of the MediaPlayer add-in, SkiaMediaPlayerExtension and
   SkiaMediaPlayerPresenterExtension in CodeBrix.Platform.UI.MediaPlayer.Skia, are
   now DesktopMediaPlayerExtension and DesktopMediaPlayerPresenterExtension in
   CodeBrix.Platform.UI.MediaPlayer; a log filter on
   CodeBrix.Platform.UI.MediaPlayer.Skia must become
   CodeBrix.Platform.UI.MediaPlayer.

9. GPU SEAM FOR ADD-INS. INativeGpuDeviceProvider is gone. Use GfxCanvasElement
   with GraphiteRecorder, GraphiteContext or GraphicsDevice, or use
   WebGpuRenderView.

10. VIDEO (VideoPlayer add-in; the package id is unchanged). IVideoLayer and
    VideoComposingEventArgs moved from CodeBrix.Platform.UI.VideoPlayer.Skia to
    CodeBrix.VideoPlayback.GraphicsCore.Composition: code that names one of them
    adds that "using"; a lambda on Composing only needs a rebuild. GfxCanvas and
    GfxImage in the API are CodeBrix.GraphicsCore.Skia's (see 5). The package no
    longer brings Graphics3DGL along: an application that also uses
    GLCanvasElement references that add-in itself. New: ComposeOffThread. On the
    graphics path the picture is composed on a thread of the player's own by
    default; false composes it on the UI thread, inside the window's paint. An
    application needs to change nothing for it.

11. TESTS. A test that decodes PlayTest screenshots with GfxBitmap uses
    CodeBrix.GraphicsCore.Skia for it. A test project without a head references
    the GraphicsCore platform packages (see INSTALLATION).

12. DIAGNOSTIC CODES. Every code of the analyzers and build tasks keeps its
    number and now starts with CBX: CBX0001, CBX0002, CBX0003, CBX0006, CBX0007,
    CBX0008, CBXB0001, CBXB0002, CBXB0003 and CBXX0001 (their meanings are at
    the top of WHAT THIS PACKAGE DOES NOT DO). NoWarn entries, #pragma warning
    lines, [SuppressMessage] attributes and .editorconfig entries written with
    the earlier prefix no longer match and must be rewritten; under
    TreatWarningsAsErrors a missed one breaks the build. The switch for CBXB0002
    is the property CodeBrixDisableCBXB0002Validation.

13. BEHAVIOUR that differs from the earlier heads:
      Linux     PrintScreen is VirtualKey.Snapshot and the menu key is
                VirtualKey.Application (were Print and Menu). Windows are
                opaque on X11 too. On Wayland only files and text can be dropped
                in, and touch now works. The LD_PRELOAD line for FreeType on
                ARM64 is not needed any more.
      Windows   Alt, and Alt with another key, arrive as key events. HTML, RTF
                and files are on the clipboard, and data can be dragged out, for
                every application.
      macOS     AppWindow.Position and Move count from the top of the screen
                (was the bottom). The left modifier keys are LeftShift,
                LeftControl and LeftMenu. File panels are sheets. Files and text
                can be dropped on a window with AllowDrop. The standard
                application and Window menus show without UseSystemMenuBar().
      Desktop   Applications draw on the GPU without asking for it. Drawing is
                done by another build of Skia: edges of shapes and text can
                differ by a few pixels from earlier screenshots.

================================================================================

WORKING EXAMPLES ON GITHUB
==========================
Reference application (the canonical structure):
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/JustBetweenUs

Samples in this repository (each is a complete .Core + .UI + heads solution;
most consume the framework from source, so their csproj files use
ProjectReference where yours use PackageReference - copy the structure, not
the reference lines; the exceptions, EmulateFrameBufferDemo and
KeyPressTester_packages, consume the packages from nuget.org exactly as an
application does). Unless a line says otherwise a sample has a Linux, a Windows,
a macOS and a frame buffer head:
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/KeyPressTester_packages
        built from the nuget.org packages alone, one .slnx: the model for the
        project files of an application
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/EmulateFrameBufferDemo
        FrameBuffer head configured with Orientation(..., isPreferredOrientation)
        and AutoRotationEnabled; runs in the CodeBrix.Develop emulator; draws
        with a GfxCanvasElement subclass (Linux and frame buffer heads;
        consumes the framework from NuGet packages)
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/FileFolderDialogDemo
        file/folder pickers on every head
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/ParityDemo
        self-tests of popups, window chrome, drops and injected touch, for
        comparing one windowing system with another (Linux and Windows heads)
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/TriPaneViewDemo
        the Toolkit's TriPaneView driven from a control strip: proportions, minimum
        lengths, minimize and restore, the grip modes and per-pane scrolling
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/EvaluateUIElementsDemo
        evaluation rig for looking at core UI elements by hand, one numbered
        scenario per element
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/KeyPressTester
        key diagnostics: shows which layer notices each key press (native
        source, preview/bubble routing, accelerators, access keys, menus)
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/AdvancedTextEditDemo
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/AudioPlayerDemo
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/CommandBarDemo
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/FlexPanelDemo
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/MediaPlayerDemo
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/PlotterViewDemo
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/SkiaSharpViewsDemo
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/TerminalViewDemo
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/VideoPlayerDemo
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/WebGpuDemo
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/WebViewDemo
        one demo each, of an add-in (WebGpuDemo: of WebGpuRenderView); the
        AGENT-READMEs describe them

Framework tests that double as API examples:
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/samples/CodeBrixPlatform/PlayTestDemo
        dedicated control/picker demo and PlayTest regression cases;
        general-purpose testing UI belongs here rather than in unrelated apps
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/src/Platform.UI.RuntimeTests
        runtime tests for controls, binding, navigation and windowing
    https://github.com/ellisnet/CodeBrix.Platform/tree/main/src/Platform.UI.Toolkit.Tests
        Toolkit converters and helpers

================================================================================

QUICK REFERENCE CARD
====================

Architecture:     .Core (library) + .UI (shared project) + one Exe head per platform
Target:           net10.0, every project and every head
Defines (all):    HAS_CODEBRIX;HAS_CODEBRIX_WINUI
UI API:           WinUI / Microsoft.UI.Xaml.*
Host builder:     CodeBrixPlatformHostBuilder.Create() (namespace CodeBrix.Platform.UI.Hosting)
License:          Apache-2.0 for every package in this file

THIS FILE'S PACKAGES:
    Core framework (in .Core):  CodeBrix.Platform.ApacheLicenseForever
    Base runtime (transitive):  CodeBrix.Platform.Runtime.ApacheLicenseForever
    Head packages (exactly one per head) and bootstrap call:
    Linux desktop  ->  CodeBrix.Platform.Runtime.Linux.ApacheLicenseForever       .UseLinux([Action<LinuxHostBuilder>])
    Windows        ->  CodeBrix.Platform.Runtime.Windows.ApacheLicenseForever     .UseWindows([Action<WindowsHostBuilder>])  (+ RootNamespace MyApp.WindowsHead)
    macOS          ->  CodeBrix.Platform.Runtime.MacOS.ApacheLicenseForever       .UseMacOS([Action<MacOSHostBuilder>])
    Linux/FB       ->  CodeBrix.Platform.Runtime.FrameBuffer.ApacheLicenseForever .UseLinuxFrameBuffer([Action<FramebufferHostBuilder>])
    IDE-only       ->  CodeBrix.Platform.Runtime.FrameBuffer.Emulated.ApacheLicenseForever  (never reference)

ADD-INS (all in .Core; each has its own AGENT-README):
    CodeBrix.Platform.Graphics3DGL.ApacheLicenseForever      src/AddIns/Platform.UI.Graphics3DGL/
    CodeBrix.Platform.Lottie.ApacheLicenseForever            src/AddIns/Platform.UI.Lottie/
    CodeBrix.Platform.Svg.ApacheLicenseForever               src/AddIns/Platform.UI.Svg/             (+ CodeBrix.GraphicsCore.Svg)
    CodeBrix.Platform.SkiaSharp.Views.MitLicenseForever      src/AddIns/CodeBrix.Platform.SkiaSharp.Views/  (+ SkiaSharp)
    CodeBrix.Platform.MediaPlayer.LgplLicenseForever         src/AddIns/Platform.UI.MediaPlayer/
    CodeBrix.Platform.AdvancedTextEdit.ApacheLicenseForever  src/AddIns/Platform.UI.AdvancedTextEdit/
    CodeBrix.Platform.AppSettings.ApacheLicenseForever       src/AddIns/Platform.AppSettings/
    CodeBrix.Platform.AudioPlayer.ApacheLicenseForever       src/AddIns/Platform.UI.AudioPlayer/
    CodeBrix.Platform.CommandBar.ApacheLicenseForever        src/AddIns/Platform.UI.CommandBar/        (+ CodeBrix.Platform.Svg.ApacheLicenseForever)
    CodeBrix.Platform.FlexPanel.ApacheLicenseForever         src/AddIns/Platform.UI.FlexPanel/
    CodeBrix.Platform.PlotterView.ApacheLicenseForever       src/AddIns/Platform.UI.PlotterView/
    CodeBrix.Platform.TerminalView.ApacheLicenseForever      src/AddIns/Platform.UI.TerminalView/
    CodeBrix.Platform.TextLayout.ApacheLicenseForever        src/AddIns/Platform.UI.TextLayout/
    CodeBrix.Platform.VideoPlayer.ApacheLicenseForever       src/AddIns/Platform.UI.VideoPlayer/  (+ CodeBrix.VideoPlayback)
    CodeBrix.Platform.Graphics.ApacheLicenseForever          src/AddIns/Platform.UI.Graphics/  (+ CodeBrix.GraphicsCore.Graphics3D, CodeBrix.Graphics3D.Gltf2, CodeBrix.Imaging.Drawing.GraphicsCore)
    CodeBrix.Platform.WebView.ApacheLicenseForever           src/AddIns/Platform.UI.WebView/

PLAYTEST TEST HEAD (in a .PlayTests test project only; each has its own AGENT-README):
    CodeBrix.Platform.PlayTest.ApacheLicenseForever          src/Platform.UI.Runtime.PlayTest/
    CodeBrix.Platform.PlayTest.OpenGL.ApacheLicenseForever   src/Platform.UI.Runtime.PlayTest.OpenGL/  (beside PlayTest)
    CodeBrix.Platform.PlayTest.Graphics.ApacheLicenseForever src/Platform.UI.Runtime.PlayTest.Graphics/  (beside PlayTest)

TOOLKITS FOR MICROSOFT'S OWN FRAMEWORKS (not for CodeBrix.Platform apps):
    CodeBrix.Platform.WinUI.ApacheLicenseForever, .WinUI.Skia..., .WinUI.Lottie...   src-platforms/Platform.WinUI/
    CodeBrix.Platform.WPF.ApacheLicenseForever                                       src-platforms/Platform.WPF/
    CodeBrix.Platform.Mobile.ApacheLicenseForever                                    src-platforms/Platform.Mobile/

Bootstrap:
    var host = CodeBrixPlatformHostBuilder.Create().App(() => new App()).UseXxx().Build();
    host.Run();   // or: await host.RunAsync();

Per-head knobs:
    Linux:   .RenderFrameRate(int), .VideoDriver(Auto|X11|Wayland); env: SDL_VIDEO_DRIVER
    Windows: none
    FB:      .ScaleUserInterface(Percent100|150|200),
             .EnableMouseCursor(radius, color)/.DisableMouseCursor(),
             .Orientation(DisplayOrientations, isPreferredOrientation), .AutoRotationEnabled(...),
             .UseOrientationSensor(), .XkbKeymap(XKBKeymapParams),
             .EnableFileOpenPicker/.EnableFileSavePicker(FilePickerOptions?), .EnableFolderPicker(FolderPickerOptions?),
             .EnableSoftwareKeyboard(SoftwareKeyboardOptions?), .EnableSimpleTextClipboard(),
             .AllowMultipleApplicationInstances(); FrameBufferHost.DisplayScale
             env: FRAMEBUFFER, CODEBRIX_FRAMEBUFFER_ORIENTATION_SOURCE
    macOS:   .UseSystemAppName(string), .UseSystemMenuBar(bool)
    Desktop: .UseRenderer(HostRenderer.Gpu|Software); env: CODEBRIX_RENDERER=gpu|software (code beats env)
    All:     .AfterInit(Action), .RestrictToEmbeddedFonts(), .UseDirectGpuRenderingMode() (experimental);
             env: CODEBRIX_DISPLAY_SCALE_OVERRIDE

Custom drawing:   class X : GfxCanvasElement { protected override void RenderOverride(GfxCanvas canvas, Size area) }
                  (CodeBrix.Platform.UI.Graphics + CodeBrix.GraphicsCore.Skia); Invalidate() to repaint

Framework-wide:   CodeBrix.Platform.UI.FeatureConfiguration.{Font, Rendering, TextBox, ScrollViewer, Popup, ...}
Fonts:            FeatureConfiguration.Font.DefaultTextFontFamily = "ms-appx:///<Pkg>/Fonts/<file>.ttf";
                  CodeBrix.Platform.UI.Xaml.Media.FontFamilyHelper.PreloadAsync(...)
Logging:          LogExtensionPoint.AmbientLoggerFactory = factory; LoggingAdapter.Initialize();
Toolkit:          ElevatedView, *ToVisibilityConverter (Invert), StorageFileHelper, DiagnosticsOverlay, FromJsonExtension
                  TriPaneView (side pane + upper/lower stack, draggable dividers, minimize/restore)
UI thread:        DispatcherQueue.TryEnqueue(...)  (Microsoft.UI.Dispatching)
Dialog:           new ContentDialog { XamlRoot = XamlRoot, ... }.ShowAsync()

Reference app:    https://github.com/ellisnet/CodeBrix.Platform  (main, samples/CodeBrixPlatform/JustBetweenUs/)

================================================================================

FOCUS TARGETS REMOVED FROM THE VISUAL TREE
========================================
FeatureConfiguration.FocusManager.RestrictFocusToLiveTree is an opt-in
compatibility switch (default false). When true, focus targets and their
visual ancestors must still be live; the element that owns the tree
(RootVisual, XamlIslandRoot) counts as live, since it is never Entered
itself. A removed control or replaced page cannot regain focus through a
saved reference. The target is checked again
after GettingFocus/LosingFocus handlers, because those handlers can remove
it. Existing focus navigation selects another live target on removal;
when no target remains, focus is cleared. Set the switch before building
the application visual tree. It applies to Core and the desktop heads.
