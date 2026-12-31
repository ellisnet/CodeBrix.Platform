#nullable enable

using Windows.UI;
using Microsoft.UI.Composition;
using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.Composition.Desktop;

/// <summary>
/// The Skia implementation of <see cref="Contracts.ICompositionBrushPlatform"/> for a <see cref="CompositionColorBrush"/>.
/// </summary>
/// <remarks>This is the painting code that lived in <c>CompositionColorBrush.skia.cs</c>, moved verbatim.</remarks>
internal class CompositionColorBrushDesktopPlatform : CompositionBrushDesktopPlatform
{
	// We don't call GfxPaint.Reset() after usage, so make sure
	// that only GfxPaint.Color is being set
	private static readonly GfxPaint _tempPaint = new();

	private readonly CompositionColorBrush _owner;

	/// <summary>
	/// Creates the platform state of <paramref name="owner"/>.
	/// </summary>
	/// <param name="owner">The brush this object paints.</param>
	internal CompositionColorBrushDesktopPlatform(CompositionColorBrush owner) : base(owner)
	{
		_owner = owner;
	}

	/// <inheritdoc />
	internal override void Paint(GfxCanvas canvas, float opacity, GfxRect bounds)
	{
		_tempPaint.Color = _owner.Color.ToGfxColor(opacity);
		canvas.DrawRect(bounds, _tempPaint);
	}

	/// <inheritdoc />
	public override bool CanPaint() => _owner.Color != Colors.Transparent;
}
