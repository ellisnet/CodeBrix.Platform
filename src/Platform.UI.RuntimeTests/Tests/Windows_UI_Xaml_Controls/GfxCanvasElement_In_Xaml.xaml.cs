using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Graphics;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.RuntimeTests.Tests.Windows_UI_Xaml_Controls;

/// <summary>Names a subclass of <see cref="GfxCanvasElement"/> in XAML (Given_GfxCanvasElement).</summary>
public sealed partial class GfxCanvasElement_In_Xaml : UserControl
{
	public GfxCanvasElement_In_Xaml()
	{
		InitializeComponent();
	}

	public SolidGfxCanvasElement NamedCanvas => Canvas;
}

/// <summary>Fills its area with blue.</summary>
public sealed partial class SolidGfxCanvasElement : GfxCanvasElement
{
	protected override void RenderOverride(GfxCanvas canvas, Size area) => canvas.Clear(GfxColors.Blue);
}
