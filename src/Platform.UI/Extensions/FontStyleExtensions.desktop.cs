using CodeBrix.GraphicsCore.Skia;

namespace Windows.UI.Text
{
	internal static class FontStyleExtensions
	{
		public static GfxFontStyleSlant ToSkiaSlant(this FontStyle style) =>
			style switch
			{
				FontStyle.Italic => GfxFontStyleSlant.Italic,
				FontStyle.Normal => GfxFontStyleSlant.Upright,
				FontStyle.Oblique => GfxFontStyleSlant.Oblique,
				_ => GfxFontStyleSlant.Upright
			};

		public static GfxFontStyleWidth ToSkiaWidth(this FontStretch stretch) =>
			stretch switch
			{
				FontStretch.Undefined => GfxFontStyleWidth.Normal,
				FontStretch.UltraCondensed => GfxFontStyleWidth.UltraCondensed,
				FontStretch.ExtraCondensed => GfxFontStyleWidth.ExtraCondensed,
				FontStretch.Condensed => GfxFontStyleWidth.Condensed,
				FontStretch.SemiCondensed => GfxFontStyleWidth.SemiCondensed,
				FontStretch.Normal => GfxFontStyleWidth.Normal,
				FontStretch.SemiExpanded => GfxFontStyleWidth.SemiExpanded,
				FontStretch.Expanded => GfxFontStyleWidth.Expanded,
				FontStretch.ExtraExpanded => GfxFontStyleWidth.ExtraExpanded,
				FontStretch.UltraExpanded => GfxFontStyleWidth.UltraExpanded,
				_ => GfxFontStyleWidth.Normal,
			};
	}
}
