using System;
using Windows.Foundation;
using Microsoft.UI.Composition;

namespace CodeBrix.Platform.UI.Graphics; //Was previously: Uno.UI.Graphics

internal interface GfxCanvasVisualBaseFactory
{
	GfxCanvasVisualBase CreateInstance(Action<object, Size> renderCallback, Compositor compositor);
}
