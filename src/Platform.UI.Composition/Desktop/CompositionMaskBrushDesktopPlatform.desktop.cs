#nullable enable

using Microsoft.UI.Composition;
using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.Composition.Desktop;

/// <summary>
/// The Skia implementation of <see cref="Contracts.ICompositionBrushPlatform"/> for a <see cref="CompositionMaskBrush"/>.
/// </summary>
/// <remarks>This is the painting code that lived in <c>CompositionMaskBrush.skia.cs</c>, moved verbatim.</remarks>
internal class CompositionMaskBrushDesktopPlatform : CompositionBrushDesktopPlatform
{
	private readonly CompositionMaskBrush _owner;

	/// <summary>
	/// Creates the platform state of <paramref name="owner"/>.
	/// </summary>
	/// <param name="owner">The brush this object paints.</param>
	internal CompositionMaskBrushDesktopPlatform(CompositionMaskBrush owner) : base(owner)
	{
		_owner = owner;
	}

	/// <inheritdoc />
	public override bool RequiresRepaintOnEveryFrame => _owner.Source is not null && _owner.Mask is not null && (_owner.Source.RequiresRepaintOnEveryFrame || _owner.Mask.RequiresRepaintOnEveryFrame);

	/// <inheritdoc />
	internal override void Paint(GfxCanvas canvas, float opacity, GfxRect bounds)
	{
		if (_owner.Source is not { } source || _owner.Mask is not { } mask)
		{
			return;
		}
		_spareResultPaint.Reset();
		_spareResultPaint.IsAntialias = true;
		_spareResultPaint.BlendMode = GfxBlendMode.SrcOver;
		_spareResultPaint2.Reset();
		_spareResultPaint2.IsAntialias = true;
		_spareResultPaint2.BlendMode = GfxBlendMode.DstIn;
		// The first SaveLayer call along with DrawColor(Transparent) basically create a clean secondary drawing surface
		// but without having to call GfxSurface.Create and having to deal with all the details like HWA.
		canvas.SaveLayer(new GfxCanvasSaveLayerRec { Paint = _spareResultPaint });
		canvas.ClipRect(bounds, antialias: true);
		canvas.DrawColor(GfxColors.Transparent);
		Of(source).Paint(canvas, opacity, bounds);
		// The second SaveLayer call with GfxBlendMode.DstIn creates the masking effect
		canvas.SaveLayer(new GfxCanvasSaveLayerRec { Paint = _spareResultPaint2 });
		Of(mask).Paint(canvas, opacity, bounds);
		canvas.Restore();
		canvas.Restore();
	}

	/// <inheritdoc />
	public override bool CanPaint() => (_owner.Source?.CanPaint() ?? false) || (_owner.Mask?.CanPaint() ?? false);

	private static readonly GfxPaint _spareResultPaint = new GfxPaint();
	private static readonly GfxPaint _spareResultPaint2 = new GfxPaint();
}
