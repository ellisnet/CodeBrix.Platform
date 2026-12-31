using System;
using Windows.Foundation;
using Microsoft.UI.Composition;

namespace CodeBrix.Platform.UI.Graphics; //Was previously: Uno.UI.Graphics

internal class GfxCanvasVisualFactory : GfxCanvasVisualBaseFactory
{
	public GfxCanvasVisualFactory() { }

	public GfxCanvasVisualBase CreateInstance(Action<object, Size> renderCallback, Compositor compositor) => new GfxCanvasVisual(renderCallback, compositor);
}
