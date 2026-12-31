#nullable enable

using System.Numerics;
using Microsoft.UI.Composition;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.Composition;

namespace CodeBrix.Platform.UI.Composition.Desktop;

/// <summary>
/// The Skia implementation of <see cref="Contracts.ICompositionBrushPlatform"/> for a
/// <see cref="CompositionNineGridBrush"/>: it paints the source brush into a bitmap and draws it as a nine-patch.
/// </summary>
/// <remarks>This is the painting code that lived in <c>CompositionNineGridBrush.skia.cs</c>, moved verbatim.</remarks>
internal class CompositionNineGridBrushDesktopPlatform : CompositionBrushDesktopPlatform
{
	private static readonly GfxPaint _tempPaint = new();
	private GfxBitmap? _bitmap;
	private GfxCanvas? _bitmapCanvas;
	private GfxRectI _insetRect;

	private readonly CompositionNineGridBrush _owner;

	/// <summary>
	/// Creates the platform state of <paramref name="owner"/>.
	/// </summary>
	/// <param name="owner">The brush this object paints.</param>
	internal CompositionNineGridBrushDesktopPlatform(CompositionNineGridBrush owner) : base(owner)
	{
		_owner = owner;
	}

	/// <inheritdoc />
	public override bool RequiresRepaintOnEveryFrame => _owner.Source?.RequiresRepaintOnEveryFrame ?? false;

	/// <inheritdoc />
	internal override void Paint(GfxCanvas canvas, float opacity, GfxRect bounds)
	{
		var owner = _owner;
		if (owner.Source is not { } Source)
		{
			return;
		}

		GfxRect sourceBounds;
		if (Source is ISizedBrush sizedBrush && sizedBrush.Size is Vector2 sourceSize)
		{
			sourceBounds = new(0, 0, sourceSize.X, sourceSize.Y);
		}
		else
		{
			sourceBounds = bounds;
		}

		var newSize = new GfxSizeI((int)sourceBounds.Width, (int)sourceBounds.Height);
		var info = new GfxImageInfo(newSize.Width, newSize.Height, GfxImageInfo.PlatformColorType, GfxAlphaType.Premul);
		if (_bitmap is null || _bitmapCanvas is null || _bitmap.Info.Size != newSize)
		{
			_bitmap?.Dispose();
			_bitmapCanvas?.Dispose();
			_bitmap = new GfxBitmap(info);
			_bitmapCanvas = new GfxCanvas(_bitmap);
		}
		else
		{
			_bitmapCanvas.Clear(GfxColors.Transparent);
		}

		Of(Source).Paint(_bitmapCanvas, opacity, sourceBounds);
		_bitmapCanvas.Flush();
		var image = GfxImage.FromPixels(info, _bitmap.GetPixels());

		_insetRect.Top = (int)(owner.TopInset * owner.TopInsetScale);
		_insetRect.Bottom = (int)(sourceBounds.Height - (owner.BottomInset * owner.BottomInsetScale));
		_insetRect.Right = (int)(sourceBounds.Width - (owner.RightInset * owner.RightInsetScale));
		_insetRect.Left = (int)(owner.LeftInset * owner.LeftInsetScale);

		_tempPaint.Reset();
		_tempPaint.IsAntialias = true;
		_tempPaint.IsDither = true;
		if (owner.IsCenterHollow)
		{
			canvas.Save();
			canvas.ClipRect(_insetRect, GfxClipOperation.Difference, antialias: true);
			canvas.DrawImageNinePatch(image, _insetRect, bounds, _tempPaint);
			canvas.Restore();
		}
		else
		{
			canvas.DrawBitmapNinePatch(_bitmap, _insetRect, bounds, _tempPaint);
		}
	}

	/// <inheritdoc />
	public override bool CanPaint() => _owner.Source?.CanPaint() ?? false;
}
