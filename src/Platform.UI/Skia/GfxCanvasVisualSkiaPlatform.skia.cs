#nullable enable

using CodeBrix.Platform.UI.Composition.Skia;
using CodeBrix.Platform.UI.Graphics;
using Microsoft.UI.Composition;

namespace CodeBrix.Platform.UI.Skia;

/// <summary>
/// The Skia platform state of a <see cref="GfxCanvasVisual"/>: a container visual that paints its render callback's
/// content. Registered for <see cref="GfxCanvasVisual"/> in the composition platform's visual factories by
/// <see cref="SkiaPlatformBootstrap"/>.
/// </summary>
/// <remarks>This replaces the <c>Paint</c>/<c>CanPaint</c> overrides that <c>GfxCanvasVisual.skia.cs</c> had on
/// <see cref="Visual"/>; the drawing code itself stays in <see cref="GfxCanvasVisual.PaintContent"/>.</remarks>
internal sealed class GfxCanvasVisualSkiaPlatform : ContainerVisualSkiaPlatform
{
	private readonly GfxCanvasVisual _owner;

	/// <summary>
	/// Creates the platform state of <paramref name="owner"/>.
	/// </summary>
	/// <param name="owner">The canvas visual.</param>
	internal GfxCanvasVisualSkiaPlatform(GfxCanvasVisual owner) : base(owner)
	{
		_owner = owner;
	}

	/// <inheritdoc />
	public override bool CanPaint() => true;

	internal override void Paint(in PaintingSession session) => _owner.PaintContent(in session);
}
