using CodeBrix.Platform.UI.Xaml.Controls;
using Microsoft.UI.Xaml;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Creates the native window of each framework window.
/// </summary>
/// <param name="host">The host.</param>
internal sealed class SdlWindowFactory(SdlHost host) : INativeWindowFactoryExtension
{
	/// <inheritdoc />
	public bool SupportsMultipleWindows => true;

	/// <inheritdoc />
	public bool SupportsClosingCancellation => true;

	/// <inheritdoc />
	public INativeWindowWrapper CreateWindow(Microsoft.UI.Xaml.Window window, XamlRoot xamlRoot) => new SdlWindow(host, window, xamlRoot);
}
