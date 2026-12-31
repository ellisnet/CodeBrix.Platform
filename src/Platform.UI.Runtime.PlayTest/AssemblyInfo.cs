using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("CodeBrix.Platform.UI.Runtime.PlayTest.Tests")]
// The PlayTest.Graphics provider package's suite drives the launch-time WebGPU setup (plan, probe, gate) with the real
// provider and its own registry.
[assembly: InternalsVisibleTo("CodeBrix.Platform.PlayTest.Graphics.Tests")]
