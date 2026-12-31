#nullable enable

using System;
using System.Numerics;
using Microsoft.UI.Composition;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Extensions;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.Composition.Desktop;

/// <summary>
/// The Skia implementation of <see cref="Contracts.ICompositionClipPlatform"/> for a <see cref="RectangleClip"/>: a
/// rectangle when no corner is rounded, a rounded rectangle otherwise.
/// </summary>
/// <remarks>This is the clipping code that lived in <c>RectangleClip.skia.cs</c>, moved verbatim.</remarks>
internal class RectangleClipDesktopPlatform : CompositionClipDesktopPlatform
{
	private GfxRoundRect? _skRoundRect;
	private static readonly GfxPathBuilder _spareClipPath = new();

	private readonly RectangleClip _owner;

	/// <summary>
	/// Creates the platform state of <paramref name="owner"/>.
	/// </summary>
	/// <param name="owner">The clip this object applies.</param>
	internal RectangleClipDesktopPlatform(RectangleClip owner) : base(owner)
	{
		_owner = owner;
	}

	// The path returned here is reused, do not cache
	internal override GfxPath GetClipPath(Visual visual)
	{
		var path = _spareClipPath;
		path.AddRoundRect(GetClipRoundedRect(visual));

		return path.Detach();
	}

	private protected override GfxRect? GetClipRect(Visual visual)
	{
		var _topLeftRadius = _owner.TopLeftRadius;
		var _topRightRadius = _owner.TopRightRadius;
		var _bottomLeftRadius = _owner.BottomLeftRadius;
		var _bottomRightRadius = _owner.BottomRightRadius;

		if (_topLeftRadius.X is 0 && _topLeftRadius.Y is 0 &&
			_topRightRadius.X is 0 && _topRightRadius.Y is 0 &&
			_bottomLeftRadius.X is 0 && _bottomLeftRadius.Y is 0 &&
			_bottomRightRadius.X is 0 && _bottomRightRadius.Y is 0)
		{
			return _owner.GetBounds(visual)?.ToGfxRect();
		}
		else
		{
			return null;
		}
	}

	private protected override GfxRoundRect? GetClipRoundedRect(Visual visual)
	{
		if (_owner.GetBounds(visual) is { } bounds)
		{
			_skRoundRect ??= new GfxRoundRect();

			var _topLeftRadius = _owner.TopLeftRadius;
			var _topRightRadius = _owner.TopRightRadius;
			var _bottomLeftRadius = _owner.BottomLeftRadius;
			var _bottomRightRadius = _owner.BottomRightRadius;

			Span<GfxPoint> radii = stackalloc GfxPoint[]
			{
				new GfxPoint(_topLeftRadius.X, _topLeftRadius.Y),
				new GfxPoint(_topRightRadius.X, _topRightRadius.Y),
				new GfxPoint(_bottomRightRadius.X, _bottomRightRadius.Y),
				new GfxPoint(_bottomLeftRadius.X, _bottomLeftRadius.Y),
			};

			_skRoundRect.SetRectRadii(bounds.ToGfxRect(), radii);

			return _skRoundRect;
		}
		else
		{
			return null;
		}
	}
}
