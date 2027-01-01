#if !__NETSTD_REFERENCE__
using System;
using System.Numerics;
using Microsoft.UI.Composition;

namespace Microsoft.UI.Xaml.Media;

partial class ImageBrush
{
	internal override CompositionBrush GetOrCreateCompositionBrush(Compositor compositor)
	{
		if (_compositionBrush is null)
		{
			_compositionBrush = compositor.CreateSurfaceBrush();
			SynchronizeCompositionBrush();
		}

		return _compositionBrush;
	}

	internal override void SynchronizeCompositionBrush()
	{
		if (_compositionBrush is not CompositionSurfaceBrush surfaceBrush)
		{
			return;
		}

		surfaceBrush.Stretch = (CompositionStretch)Stretch;
		surfaceBrush.HorizontalAlignmentRatio = GetHorizontalAlignmentRatio(AlignmentX);
		surfaceBrush.VerticalAlignmentRatio = GetVerticalAlignmentRatio(AlignmentY);
		surfaceBrush.RelativeTransform = RelativeTransform?.MatrixCore ?? Matrix3x2.Identity;
		surfaceBrush.TransformMatrix = Transform?.MatrixCore ?? Matrix3x2.Identity;
		surfaceBrush.Opacity = (float)Math.Clamp(Opacity, 0d, 1d);

		if (ImageSource is null)
		{
			surfaceBrush.Surface = null;
		}
		else if (ImageDataCache is { } data)
		{
			surfaceBrush.Surface = data.CompositionSurface;
		}

		// Otherwise the source is still loading: the picture before it stays until the new one is there.
	}

	private static float GetHorizontalAlignmentRatio(AlignmentX alignmentX)
	{
		return alignmentX switch
		{
			AlignmentX.Left => 0.0f,
			AlignmentX.Center => 0.5f,
			AlignmentX.Right => 1.0f,
			_ => 0.5f, // this should never happen.
		};
	}

	private static float GetVerticalAlignmentRatio(AlignmentY alignmentY)
	{
		return alignmentY switch
		{
			AlignmentY.Top => 0.0f,
			AlignmentY.Center => 0.5f,
			AlignmentY.Bottom => 1.0f,
			_ => 0.5f, // this should never happen.
		};
	}
}
#endif
