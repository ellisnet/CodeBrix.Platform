using System.Runtime.CompilerServices;

// The framework's desktop half registers the engine as the provider of WebGpuRenderView (its DesktopPlatformBootstrap).
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI")]

// The engine, its presenters and the hand-off: their own test suite.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Graphics.Tests")]

// The PlayTest.Graphics provider package (and its suite): its launch check creates and reads back exactly what a view does.
[assembly: InternalsVisibleTo("CodeBrix.Platform.PlayTest.Graphics")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.PlayTest.Graphics.Tests")]

// Its UIReqs pair: the direct-path scenarios read the view's picture through its surface's capture (a software head
// cannot composite the GPU image those scenarios produce).
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.Graphics.WebGpu.UIReqs")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.Graphics.WebGpu.UIReqs.Portrait")]
