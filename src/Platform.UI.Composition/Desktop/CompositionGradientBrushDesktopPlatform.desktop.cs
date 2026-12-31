#nullable enable

using System.Numerics;
using Microsoft.UI.Composition;
using CodeBrix.GraphicsCore.Skia;

namespace CodeBrix.Platform.UI.Composition.Desktop;

/// <summary>
/// The Skia implementation of <see cref="Contracts.ICompositionBrushPlatform"/> shared by the gradient brushes: it
/// keeps the color stops as Skia arrays and paints the shader that the per-type subclass creates.
/// </summary>
/// <remarks>This is the painting code that lived in <c>CompositionGradientBrush.skia.cs</c>, moved verbatim.</remarks>
internal class CompositionGradientBrushDesktopPlatform : CompositionBrushDesktopPlatform
{
	private static readonly GfxPaint _tempPaint = new();
	private bool _isColorStopsValid;

	private GfxColor[]? _colors;
	private float[]? _colorPositions;
	private GfxShaderTileMode _tileMode;

	private readonly CompositionGradientBrush _owner;

	/// <summary>
	/// Creates the platform state of <paramref name="owner"/>.
	/// </summary>
	/// <param name="owner">The brush this object paints.</param>
	internal CompositionGradientBrushDesktopPlatform(CompositionGradientBrush owner) : base(owner)
	{
		_owner = owner;
	}

	private protected GfxColor[]? Colors => _colors;
	private protected float[]? ColorPositions => _colorPositions;
	private protected GfxShaderTileMode TileMode => _tileMode;

	/// <inheritdoc />
	public override bool CanPaint() => true;

	/// <inheritdoc />
	internal override void Paint(GfxCanvas canvas, float opacity, GfxRect bounds)
	{
		if (!_isColorStopsValid)
		{
			UpdateColorStops(_owner.ColorStops);
		}
		var (shader, color) = GetPaintingParameters(bounds);
		_tempPaint.Reset();
		_tempPaint.IsAntialias = true;
		_tempPaint.Shader = shader;
		_tempPaint.Color = color;
		_tempPaint.ColorFilter = opacity.ToColorFilter();
		canvas.DrawRect(bounds, _tempPaint);
	}

	private protected virtual (GfxShader? shader, GfxColor color) GetPaintingParameters(GfxRect bounds) => (null, GfxColors.Transparent);

	private protected GfxMatrix CreateTransformMatrix(GfxRect bounds)
	{
		var CenterPoint = _owner.CenterPoint;
		var Scale = _owner.Scale;
		var RotationAngle = _owner.RotationAngle;
		var Offset = _owner.Offset;
		var TransformMatrix = _owner.TransformMatrix;
		var RelativeTransformMatrix = _owner.RelativeTransformMatrix;

		var transform = GfxMatrix.Identity;

		// Translate to origin
		if (CenterPoint != Vector2.Zero)
		{
			transform = GfxMatrix.CreateTranslation(-CenterPoint.X, -CenterPoint.Y);
		}

		// Scaling
		if (Scale != Vector2.One)
		{
			transform = transform.PostConcat(GfxMatrix.CreateScale(Scale.X, Scale.Y));
		}

		// Rotating
		if (RotationAngle != 0)
		{
			transform = transform.PostConcat(GfxMatrix.CreateRotation(RotationAngle));
		}

		// Translating
		if (Offset != Vector2.Zero)
		{
			transform = transform.PostConcat(GfxMatrix.CreateTranslation(Offset.X, Offset.Y));
		}

		// Translate back
		if (CenterPoint != Vector2.Zero)
		{
			transform = transform.PostConcat(GfxMatrix.CreateTranslation(CenterPoint.X, CenterPoint.Y));
		}

		if (!TransformMatrix.IsIdentity)
		{
			transform = transform.PostConcat(TransformMatrix.ToGfxMatrix());
		}

		var relativeTransform = RelativeTransformMatrix.IsIdentity ? GfxMatrix.Identity : RelativeTransformMatrix.ToGfxMatrix();
		if (!relativeTransform.IsIdentity)
		{
			relativeTransform.TransX *= bounds.Width;
			relativeTransform.TransY *= bounds.Height;

			transform = transform.PostConcat(relativeTransform);
		}

		return transform;
	}

	private void UpdateColorStops(CompositionColorGradientStopCollection colorStops)
	{
		var stopCount = colorStops.Count;
		var colors = _colors;
		var colorPositions = _colorPositions;

		if (colors == null || colors.Length != stopCount)
		{
			colors = new GfxColor[stopCount];
			colorPositions = new float[stopCount];
		}

		for (int i = 0; i < colorStops.Count; i++)
		{
			var gradientStop = colorStops[i];

			colors[i] = gradientStop.Color.ToGfxColor();
			colorPositions![i] = gradientStop.Offset;
		}

		_colors = colors;
		_colorPositions = colorPositions;
		_isColorStopsValid = true;
	}

	/// <inheritdoc />
	public override void OnPropertyChanged(string? propertyName)
	{
		switch (propertyName)
		{
			case nameof(CompositionGradientBrush.ColorStops):
				_isColorStopsValid = false;
				break;
			case nameof(CompositionGradientBrush.ExtendMode):
				OnExtendModeChanged(_owner.ExtendMode);
				break;
		}
	}

	private void OnExtendModeChanged(CompositionGradientExtendMode extendMode)
	{
		GfxShaderTileMode tileMode;
		switch (extendMode)
		{
			default:
			case CompositionGradientExtendMode.Clamp:
				tileMode = GfxShaderTileMode.Clamp;
				break;
			case CompositionGradientExtendMode.Mirror:
				tileMode = GfxShaderTileMode.Mirror;
				break;
			case CompositionGradientExtendMode.Wrap:
				tileMode = GfxShaderTileMode.Repeat;
				break;
		}

		_tileMode = tileMode;
	}
}
