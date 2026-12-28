using CodeBrix.GraphicsCore.Skia;

namespace Windows.UI.Text
{
	internal static class FontWeightExtensions
	{
		public static GfxFontStyleWeight ToSkiaWeight(this FontWeight fontWeight)
		{
			// Uno weight values are using the same system,
			// so we can convert directly to Skia system
			// without need for a mapping.
			return (GfxFontStyleWeight)fontWeight.Weight;
		}
	}
}
