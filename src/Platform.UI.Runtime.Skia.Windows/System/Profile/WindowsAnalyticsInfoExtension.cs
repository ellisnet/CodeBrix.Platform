using Windows.System.Profile.Internal;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// The kind of device: a Windows machine with this head is a desktop.
/// </summary>
internal sealed class WindowsAnalyticsInfoExtension : IAnalyticsInfoExtension
{
	private WindowsAnalyticsInfoExtension()
	{
	}

	/// <summary>The one instance.</summary>
	internal static WindowsAnalyticsInfoExtension Instance { get; } = new();

	/// <inheritdoc />
	public CodeBrixDeviceForm GetDeviceForm() => CodeBrixDeviceForm.Desktop;
}
