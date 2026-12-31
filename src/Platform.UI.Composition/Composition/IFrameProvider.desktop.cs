#nullable enable

using System;
using CodeBrix.GraphicsCore.Skia;

namespace Microsoft.UI.Composition;

internal interface IFrameProvider : IDisposable
{
	GfxImage? CurrentImage { get; }
}
