#nullable enable

using System.Runtime.InteropServices;
using CodeBrix.GraphicsCore.HarfBuzz;
using CodeBrix.GraphicsCore.Skia;

namespace Microsoft.UI.Xaml.Documents.TextFormatting;

internal record FontDetails(GfxFont GfxFont, float GfxFontSize, float GfxFontScaleX, GfxFontMetrics GfxFontMetrics, Font Font)
{
	private (float textScaleX, float textScaleY)? _textScale;
	// TODO: Investigate best value to use here. GfxShaper uses a constant 512 scale, Avalonia uses default font scale. Not 100% sure how much difference it
	// makes here but it affects subpixel rendering accuracy. Performance does not seem to be affected by changing this value.
	private const int FontScale = 512;

	internal float LineHeight => GfxFontMetrics.Descent - GfxFontMetrics.Ascent;

	internal GfxFont GfxFont { get; } = GfxFont;
	internal float GfxFontScaleX { get; } = GfxFontScaleX;
	internal GfxFontMetrics GfxFontMetrics { get; } = GfxFontMetrics;

	internal (float textScaleX, float textScaleY) TextScale
	{
		get
		{
			if (_textScale is null)
			{
				Font.GetScale(out var fontScaleX, out var fontScaleY);
				var textSizeY = GfxFontSize / fontScaleY;
				var textSizeX = GfxFontSize * GfxFontScaleX / fontScaleX;
				_textScale = (textSizeX, textSizeY);
			}
			return _textScale.Value;
		}
	}

	internal Font Font { get; } = Font;

	internal static Blob? GetTable(Tag tag, GfxTypeface skTypeFace)
	{
		var size = skTypeFace.GetTableSize(tag);

		if (size == 0)
		{
			return null;
		}

		var data = Marshal.AllocHGlobal(size);

		var releaseDelegate = new ReleaseDelegate(() => Marshal.FreeHGlobal(data));

		var value = skTypeFace.TryGetTableData(tag, 0, size, data) ?
			new Blob(data, size, MemoryMode.Writeable, releaseDelegate) : null;

		return value;
	}

	internal static FontDetails Create(GfxTypeface skTypeFace, float fontSize)
	{
		var skFont = CreateGfxFont(skTypeFace, fontSize);
		var hbFont = CreateHarfBuzzFont(skTypeFace);

		return new(skFont, skFont.Size, skFont.ScaleX, skFont.Metrics, hbFont);
	}

	private static GfxFont CreateGfxFont(GfxTypeface skTypeFace, float fontSize)
	{
		var skFont = new GfxFont(skTypeFace, fontSize);
		skFont.Edging = GfxFontEdging.SubpixelAntialias;
		skFont.Subpixel = true;
		return skFont;
	}

	private static Font CreateHarfBuzzFont(GfxTypeface skTypeFace)
	{
		var hbFace = new Face((_, tag) => GetTable(tag, skTypeFace));
		hbFace.UnitsPerEm = skTypeFace.UnitsPerEm;

		var hbFont = new Font(hbFace);
		hbFont.SetScale(FontScale, FontScale);
		hbFont.SetFunctionsOpenType();

		return hbFont;
	}
}
