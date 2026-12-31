#nullable enable

using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.UI.Contracts;
using CodeBrix.Platform.UI.Graphics;

namespace CodeBrix.Platform.UI.Desktop;

/// <summary>
/// The Skia implementation of <see cref="IApplicationPlatform"/>.
/// </summary>
internal sealed class ApplicationDesktopPlatform : IApplicationPlatform
{
	/// <inheritdoc />
	public void RegisterExtensions()
	{
		ApiExtensibility.Register(typeof(GfxCanvasVisualBaseFactory), _ => new GfxCanvasVisualFactory());
	}
}
