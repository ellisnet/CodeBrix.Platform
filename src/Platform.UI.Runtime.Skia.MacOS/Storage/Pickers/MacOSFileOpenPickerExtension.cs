using Windows.Storage;
using Windows.Storage.Pickers;

using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.Extensions.Storage.Pickers;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS; //Was previously: Uno.UI.Runtime.Skia.MacOS

internal class MacOSFileOpenPickerExtension : IFileOpenPickerExtension
{
	private static readonly MacOSFileOpenPickerExtension _instance = new();

	private static readonly string[] _asteriskArray = new string[] { "*" };

	private MacOSFileOpenPickerExtension()
	{
		_filters = Array.Empty<string>();
	}

	public static void Register() => ApiExtensibility.Register<FileOpenPicker>(typeof(IFileOpenPickerExtension), _ => _instance);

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
	public void Customize(FileOpenPicker picker)
	{
		_prompt = picker.CommitButtonText.Length == 0 ? null : picker.CommitButtonText;
		_filters = picker.FileTypeFilter.Except(_asteriskArray).Select(ext => ext.TrimStart('.')).ToArray();
		_identifier = picker.SettingsIdentifier.Length == 0 ? null : picker.SettingsIdentifier;
		_suggestedStartLocation = picker.SuggestedStartLocation;
	}

	private string? _prompt;
	private string[] _filters;
	private string? _identifier;
	private PickerLocationId _suggestedStartLocation;

	public async Task<IReadOnlyList<StorageFile>> PickMultipleFilesAsync(CancellationToken token)
	{
		var paths = await MacOSPickerPanel.ShowAsync((window, context) =>
			NativeCodeBrix.codebrix_pick_multiple_files(window, context, _prompt, _identifier, (int)_suggestedStartLocation, _filters, _filters.Length));
		var files = new List<StorageFile>();
		foreach (var path in paths)
		{
			files.Add(await StorageFile.GetFileFromPathAsync(path));
		}
		return files.ToArray();
	}

	public async Task<StorageFile?> PickSingleFileAsync(CancellationToken token)
	{
		var paths = await MacOSPickerPanel.ShowAsync((window, context) =>
			NativeCodeBrix.codebrix_pick_single_file(window, context, _prompt, _identifier, (int)_suggestedStartLocation, _filters, _filters.Length));
		return paths.Length == 0 ? null : await StorageFile.GetFileFromPathAsync(paths[0]);
	}
}
