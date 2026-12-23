using Windows.Networking.Connectivity;
using Windows.Win32;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// Whether the machine is connected to a network.
/// </summary>
internal sealed class WindowsConnectionProfileExtension : IConnectionProfileExtension
{
	private WindowsConnectionProfileExtension()
	{
	}

	/// <summary>The one instance.</summary>
	internal static WindowsConnectionProfileExtension Instance { get; } = new();

	/// <inheritdoc />
	public NetworkConnectivityLevel GetNetworkConnectivityLevel()
		=> PInvoke.InternetGetConnectedState(out _) ? NetworkConnectivityLevel.InternetAccess : NetworkConnectivityLevel.None;
}
