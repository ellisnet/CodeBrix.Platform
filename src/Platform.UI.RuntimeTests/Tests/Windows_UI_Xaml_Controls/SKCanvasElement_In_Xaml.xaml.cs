using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Graphics;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.RuntimeTests.Tests.Windows_UI_Xaml_Controls;

/// <summary>Names a subclass of <see cref="SKCanvasElement"/> in XAML (Given_SKCanvasElement).</summary>
public sealed partial class SKCanvasElement_In_Xaml : UserControl
{
	public SKCanvasElement_In_Xaml()
	{
		InitializeComponent();
	}

	public SolidSKCanvasElement NamedCanvas => Canvas;
}

/// <summary>Fills its area with blue.</summary>
public sealed partial class SolidSKCanvasElement : SKCanvasElement
{
	protected override void RenderOverride(SKCanvas canvas, Size area) => canvas.Clear(SKColors.Blue);
}
