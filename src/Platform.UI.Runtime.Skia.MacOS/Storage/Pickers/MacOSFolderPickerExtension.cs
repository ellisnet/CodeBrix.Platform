using Windows.Storage;
using Windows.Storage.Pickers;

using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Extensions.Storage.Pickers;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS; //Was previously: Uno.UI.Runtime.Skia.MacOS

internal class MacOSFolderPickerExtension : IFolderPickerExtension
{
	private static readonly MacOSFolderPickerExtension _instance = new();

	private MacOSFolderPickerExtension()
	{
	}

	public static void Register() => ApiExtensibility.Register<FolderPicker>(typeof(IFolderPickerExtension), _ => _instance);

	// Mapping
	// WinUI                            AppKit (NSOpenPanel)
	// --------------------------------------------------------------
	// CommitButtonText (string)        prompt (NSString)
	// ContinuationData (ValueSet)      n/a
	// FileTypeFilter                   allowedFileTypes (NSArray)
	// SettingsIdentifier (string)      identifier (NSString)
	// SuggestedStartLocation (enum)    directoryURL (NSURL)
	// User (User)                      n/a
	// ViewMode (enum)                  n/a
	public void Customize(FolderPicker picker)
	{
		_prompt = picker.CommitButtonText.Length == 0 ? null : picker.CommitButtonText;
		// FileTypeFilter can be set but they are not doing anything with the native picker
		_identifier = picker.SettingsIdentifier.Length == 0 ? null : picker.SettingsIdentifier;
		_suggestedStartLocation = picker.SuggestedStartLocation;
	}

	private string? _prompt;
	private string? _identifier;
	private PickerLocationId _suggestedStartLocation;

	public async Task<StorageFolder?> PickSingleFolderAsync(CancellationToken token)
	{
		var paths = await MacOSPickerPanel.ShowAsync((window, context) =>
			NativeCodeBrix.codebrix_pick_single_folder(window, context, _prompt, _identifier, (int)_suggestedStartLocation));
		return paths.Length == 0 ? null : await StorageFolder.GetFolderFromPathAsync(paths[0]);
	}
}
