using System.Reflection;
using CodeBrix.Platform.UI.AudioPlay.Contracts;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel;

namespace CodeBrix.Platform.UI.AudioPlay;

/// <summary>
/// The CodeBrix.Platform implementation of <see cref="IAssetLocation"/> (WPE1 C10): the WinRT package folder and the
/// running XAML application's assembly, read on each request as the source resolver always read them.
/// </summary>
internal sealed class AssetLocationDesktopPlatform : IAssetLocation
{
	/// <inheritdoc/>
	public string InstalledPath => Package.Current.InstalledPath;

	/// <inheritdoc/>
	public Assembly ApplicationAssembly => Application.Current.GetType().Assembly;
}
