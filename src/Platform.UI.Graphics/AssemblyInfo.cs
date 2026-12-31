using System.Runtime.CompilerServices;

// The shared SDL3 host registers the GPU device of its windows (IHeadGraphiteDevice.cs), and its test suite stands in for it.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Runtime")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Runtime.Tests")]

// The framework's desktop half registers the provider of WebGpuRenderView (its DesktopPlatformBootstrap).
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI")]

// GfxCanvasElement against a stand-in GPU device and WebGpuRenderView against a stand-in provider, with no head.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Headless.Tests")]

// The desktop's code behind WebGpuRenderView: the provider (Contracts/WebGpuRenderViewProvider.cs), which can draw on the
// head's GPU device; its test suite and the view's UIReqs pair stand in for such a head.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Graphics")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Graphics.Tests")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.Graphics.WebGpu.UIReqs")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.Graphics.WebGpu.UIReqs.Portrait")]

// The VideoPlayer add-in composes on the head's GPU device; its test suite and its UIReqs pair stand in for such a head.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.VideoPlayer")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.VideoPlayer.Tests")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.VideoPlayer.UIReqs")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.VideoPlayer.UIReqs.Portrait")]

// By rule (decision P4), the CodeBrix.Android and CodeBrix.Mobile assemblies (and their tests) for the same library: there,
// Canvas hosts GfxCanvasElement and Graphics holds the provider of WebGpuRenderView. CoreAssemblyGrantTests keeps the
// eight names here and in the framework's Core assemblies.
[assembly: InternalsVisibleTo("CodeBrix.Android.UI.Graphics")]
[assembly: InternalsVisibleTo("CodeBrix.Android.UI.Graphics.Tests")]
[assembly: InternalsVisibleTo("CodeBrix.Mobile.UI.Graphics")]
[assembly: InternalsVisibleTo("CodeBrix.Mobile.UI.Graphics.Tests")]
[assembly: InternalsVisibleTo("CodeBrix.Android.UI.Canvas")]
[assembly: InternalsVisibleTo("CodeBrix.Android.UI.Canvas.Tests")]
[assembly: InternalsVisibleTo("CodeBrix.Mobile.UI.Canvas")]
[assembly: InternalsVisibleTo("CodeBrix.Mobile.UI.Canvas.Tests")]

// The host-free Core suite (src/Platform.UI.Core.Tests) exercises the rules and the frame scheduler with no XAML.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Core.Tests")]

// The host-free engine proof: the frame scheduler and the timing rules with no XAML loaded.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Engine.Tests")]

// The PlayTest.Graphics provider package's suite: the view's gate evaluation against the PlayTest head's real gate.
[assembly: InternalsVisibleTo("CodeBrix.Platform.PlayTest.Graphics.Tests")]
