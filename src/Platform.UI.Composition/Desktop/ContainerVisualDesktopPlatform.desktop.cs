#nullable enable

using System.Numerics;
using Microsoft.UI.Composition;
using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.Composition.Desktop;

/// <summary>
/// The Skia implementation of <see cref="Contracts.IVisualPlatform"/> for a <see cref="ContainerVisual"/>: it adds
/// the layout clip to the clipping that <see cref="VisualDesktopPlatform"/> applies before painting.
/// </summary>
/// <remarks>This is the rendering code that lived in <c>ContainerVisual.skia.cs</c>, moved verbatim.</remarks>
internal class ContainerVisualDesktopPlatform : VisualDesktopPlatform
{
	private static GfxPath _sparePrePaintingClippingPath = new GfxPath();

	private readonly ContainerVisual _owner;

	/// <summary>
	/// Creates the platform state of <paramref name="owner"/>.
	/// </summary>
	/// <param name="owner">The visual this object renders.</param>
	internal ContainerVisualDesktopPlatform(ContainerVisual owner) : base(owner)
	{
		_owner = owner;
	}

	/// <returns>true if a ViewBox exists</returns>
	internal bool GetArrangeClipPathInElementCoordinateSpace(GfxPath dst) // TODO: Do not use GfxPath here, bad for perf and prevents usage for IDirectManipulationHandler.IsInBoundsForResume
	{
		if (_owner.LayoutClip is not { isAncestorClip: var isAncestorClip, rect: var rect })
		{
			return false;
		}

		var clipRect = rect.ToGfxRect();
		using var clipRectBuilder = new GfxPathBuilder();
		clipRectBuilder.AddRect(clipRect);
		using var clipRectPath = clipRectBuilder.Snapshot();
		dst.Op(clipRectPath, GfxPathOp.Union, dst);
		if (isAncestorClip)
		{
			Matrix4x4.Invert(_owner.TotalMatrix, out var totalMatrixInverted);
			var childToParentTransform = _owner.Parent!.TotalMatrix * totalMatrixInverted;
			if (!childToParentTransform.IsIdentity)
			{
				dst.Transform(childToParentTransform.ToGfxMatrix());
			}
		}

		return true;
	}

	internal override bool GetPrePaintingClipping(GfxPath dst) // TODO: Do not use GfxPath here, bad for perf and prevents usage for IDirectManipulationHandler.IsInBoundsForResume
	{
		var prePaintingClipPath = _sparePrePaintingClippingPath;

		prePaintingClipPath.Reset();

		if (base.GetPrePaintingClipping(dst))
		{
			// TODO: GfxPath-less
			//if (GetArrangeClipPathInElementCoordinateSpace() is {} clipping)
			//{
			//	dst.AddRect(clipping.ToGfxRect());
			//}

			if (GetArrangeClipPathInElementCoordinateSpace(prePaintingClipPath))
			{
				dst.Op(prePaintingClipPath, GfxPathOp.Intersect, dst);
			}

			return true;
		}
		else
		{
			// TODO: GfxPath-less
			//if (GetArrangeClipPathInElementCoordinateSpace() is {} clipping)
			//{
			//	dst.Reset();
			//	dst.AddRect(clipping.ToGfxRect());

			//	return true;
			//}

			if (GetArrangeClipPathInElementCoordinateSpace(prePaintingClipPath))
			{
				dst.Reset();
				dst.Op(prePaintingClipPath, GfxPathOp.Union, dst);

				return true;
			}
			else
			{
				return false;
			}
		}
	}
}
