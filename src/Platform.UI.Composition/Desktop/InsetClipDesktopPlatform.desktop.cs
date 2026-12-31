using Microsoft.UI.Composition;
using CodeBrix.GraphicsCore.Skia;
using Windows.Foundation;

namespace CodeBrix.Platform.UI.Composition.Desktop;

/// <summary>
/// The Skia implementation of <see cref="Contracts.ICompositionClipPlatform"/> for an <see cref="InsetClip"/>.
/// </summary>
/// <remarks>This is the clipping code that lived in <c>InsetClip.skia.cs</c>, moved verbatim.</remarks>
internal class InsetClipDesktopPlatform : CompositionClipDesktopPlatform
{
	private (Rect? bounds, GfxPath path)? _clipPath;

	private readonly InsetClip _owner;

	/// <summary>
	/// Creates the platform state of <paramref name="owner"/>.
	/// </summary>
	/// <param name="owner">The clip this object applies.</param>
	internal InsetClipDesktopPlatform(InsetClip owner) : base(owner)
	{
		_owner = owner;
	}

	internal override GfxPath GetClipPath(Visual visual)
	{
		if (_owner.GetBounds(visual) is not { } bounds)
		{
			return null;
		}
		if (_clipPath is null || _clipPath.Value.bounds != bounds)
		{
			using var pathBuilder = new GfxPathBuilder();
			var rect = bounds.ToGfxRect();
			pathBuilder.AddRect(rect);
			_clipPath = (bounds, pathBuilder.Snapshot());
		}
		return _clipPath.Value.path;
	}

	private protected override GfxRect? GetClipRect(Visual visual)
	{
		return _owner.GetBounds(visual)?.ToGfxRect();
	}
}
