#nullable enable

using CodeBrix.Platform.UI.Composition.Desktop;
using Microsoft.UI.Composition;

namespace CodeBrix.Platform.UI.Desktop;

/// <summary>
/// The Skia platform state of a <see cref="TextVisual"/>: a container visual that paints the text of its
/// <see cref="Microsoft.UI.Xaml.Controls.TextBlock"/>. Registered for <see cref="TextVisual"/> in the composition
/// platform's visual factories by <see cref="DesktopPlatformBootstrap"/>.
/// </summary>
/// <remarks>This is the painting code that lived in <c>TextVisual.skia.cs</c>, moved verbatim.</remarks>
internal sealed class TextVisualDesktopPlatform : ContainerVisualDesktopPlatform
{
	private readonly TextVisual _owner;

	/// <summary>
	/// Creates the platform state of <paramref name="owner"/>.
	/// </summary>
	/// <param name="owner">The text visual.</param>
	internal TextVisualDesktopPlatform(TextVisual owner) : base(owner)
	{
		_owner = owner;
	}

	/// <inheritdoc />
	public override bool CanPaint() => true;

	internal override void Paint(in PaintingSession session)
	{
		if (_owner.TryGetOwner(out var owner))
		{
			TextDesktopPlatform.Draw(owner, in session);
		}
	}
}
