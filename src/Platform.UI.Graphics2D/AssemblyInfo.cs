using System.Runtime.CompilerServices;

// The shared SDL3 host registers the GPU device of its windows (IHeadGraphiteDevice.cs), and its test suite stands in for it.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Runtime.Skia")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Runtime.Skia.Tests")]

// GfxCanvasElement against a stand-in GPU device, with no head.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Headless.Tests")]

// The WebGpu add-in draws on the head's GPU device; its test suite and its UIReqs pair stand in for such a head.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.WebGpu.Skia")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.WebGpu.Skia.Tests")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.WebGpu.UIReqs")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.WebGpu.UIReqs.Portrait")]

// The VideoPlayer add-in composes on the head's GPU device; its test suite and its UIReqs pair stand in for such a head.
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.VideoPlayer.Skia")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.VideoPlayer.Tests")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.VideoPlayer.UIReqs")]
[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.AddIn.VideoPlayer.UIReqs.Portrait")]

// By rule (decision P4), the CodeBrix.Android and CodeBrix.Mobile assemblies (and their tests) for the same library.
[assembly: InternalsVisibleTo("CodeBrix.Android.UI.Graphics2D")]
[assembly: InternalsVisibleTo("CodeBrix.Android.UI.Graphics2D.Tests")]
[assembly: InternalsVisibleTo("CodeBrix.Mobile.UI.Graphics2D")]
[assembly: InternalsVisibleTo("CodeBrix.Mobile.UI.Graphics2D.Tests")]
