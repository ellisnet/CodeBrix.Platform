using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CodeBrix.GraphicsCore.Skia;

namespace Windows.Graphics.Effects.Interop;

/// <summary>
/// The Skia equivalents of the Direct2D effect enumerations used by the composition effect brush.
/// </summary>
internal static class EffectSkiaExtensions
{
	public static GfxBlendMode ToSkia(this D2D1BlendEffectMode blendMode)
	{
		switch (blendMode)
		{
			case D2D1BlendEffectMode.Multiply:
				return GfxBlendMode.Multiply;

			case D2D1BlendEffectMode.Screen:
				return GfxBlendMode.Screen;

			case D2D1BlendEffectMode.Darken:
				return GfxBlendMode.Darken;

			case D2D1BlendEffectMode.Lighten:
				return GfxBlendMode.Lighten;

			case D2D1BlendEffectMode.ColorBurn:
				return GfxBlendMode.ColorBurn;

			case D2D1BlendEffectMode.ColorDodge:
				return GfxBlendMode.ColorDodge;

			case D2D1BlendEffectMode.Overlay:
				return GfxBlendMode.Overlay;

			case D2D1BlendEffectMode.SoftLight:
				return GfxBlendMode.SoftLight;

			case D2D1BlendEffectMode.HardLight:
				return GfxBlendMode.HardLight;

			case D2D1BlendEffectMode.Difference:
				return GfxBlendMode.Difference;

			case D2D1BlendEffectMode.Exclusion:
				return GfxBlendMode.Exclusion;

			case D2D1BlendEffectMode.Hue:
				return GfxBlendMode.Hue;

			case D2D1BlendEffectMode.Saturation:
				return GfxBlendMode.Saturation;

			case D2D1BlendEffectMode.Color:
				return GfxBlendMode.Color;

			case D2D1BlendEffectMode.Luminosity:
				return GfxBlendMode.Luminosity;

			// Unsupported modes
			case D2D1BlendEffectMode.LinearBurn:
			case D2D1BlendEffectMode.DarkerColor:
			case D2D1BlendEffectMode.LighterColor:
			case D2D1BlendEffectMode.LinearDodge:
			case D2D1BlendEffectMode.VividLight:
			case D2D1BlendEffectMode.LinearLight:
			case D2D1BlendEffectMode.PinLight:
			case D2D1BlendEffectMode.HardMix:
			case D2D1BlendEffectMode.Subtract:
			case D2D1BlendEffectMode.Division:
			default:
				return (GfxBlendMode)0xFF;
		}
	}

	public static GfxBlendMode ToSkia(this D2D1CompositeMode compositeMode)
	{
		switch (compositeMode)
		{
			case D2D1CompositeMode.SourceOver:
				return GfxBlendMode.SrcOver;

			case D2D1CompositeMode.DestinationOver:
				return GfxBlendMode.DstOver;

			case D2D1CompositeMode.SourceIn:
				return GfxBlendMode.SrcIn;

			case D2D1CompositeMode.DestinationIn:
				return GfxBlendMode.DstIn;

			case D2D1CompositeMode.SourceOut:
				return GfxBlendMode.SrcOut;

			case D2D1CompositeMode.DestinationOut:
				return GfxBlendMode.DstOut;

			case D2D1CompositeMode.SourceAtop:
				return GfxBlendMode.SrcATop;

			case D2D1CompositeMode.DestinationAtop:
				return GfxBlendMode.DstATop;

			case D2D1CompositeMode.Xor:
			case D2D1CompositeMode.MaskInvert: // As of 10.0.25941.1000, this is the same as Xor
				return GfxBlendMode.Xor;

			case D2D1CompositeMode.Add:
				return GfxBlendMode.Plus;

			case D2D1CompositeMode.Copy:
				return GfxBlendMode.Src;

			default:
				return (GfxBlendMode)0xFF;
		}
	}

	public static GfxShaderTileMode ToSkia(this D2D1BorderEdgeMode mode)
	{
		switch (mode)
		{
			case D2D1BorderEdgeMode.Clamp:
				return GfxShaderTileMode.Clamp;

			case D2D1BorderEdgeMode.Wrap:
				return GfxShaderTileMode.Repeat;

			case D2D1BorderEdgeMode.Mirror:
				return GfxShaderTileMode.Mirror;

			default:
				return GfxShaderTileMode.Clamp;
		}
	}
}
