using Windows.Foundation;
using Windows.UI.ViewManagement;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// <c>ApplicationView.TryResizeView</c>.
/// </summary>
/// <param name="owner">The <see cref="ApplicationView"/>.</param>
/// <param name="host">The host.</param>
internal sealed class SdlApplicationView(object owner, SdlHost host) : IApplicationViewExtension
{
	private readonly ApplicationView _owner = (ApplicationView)owner;

	/// <inheritdoc />
	public bool TryResizeView(Size size) => host.FindWindow(_owner)?.TryResizeClient(size) ?? false;
}
