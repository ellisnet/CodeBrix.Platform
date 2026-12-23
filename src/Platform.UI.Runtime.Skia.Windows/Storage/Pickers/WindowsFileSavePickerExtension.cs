using CodeBrix.Platform.Extensions.Storage.Pickers;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Helpers.WinUI;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Win32.UI.Shell;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// The picker for a file to save.
/// </summary>
/// <param name="picker">The application's picker.</param>
internal sealed class WindowsFileSavePickerExtension(FileSavePicker picker) : IFileSavePickerExtension
{
	/// <inheritdoc />
	public async Task<StorageFile?> PickSaveFileAsync(CancellationToken token)
	{
		var filters = WindowsFileTypes.ForSaving(picker.FileTypeChoices);
		var paths = await WindowsFileDialog.SaveAsync(new WindowsFileDialogRequest(
			FILEOPENDIALOGOPTIONS.FOS_NOCHANGEDIR
				| FILEOPENDIALOGOPTIONS.FOS_FORCEFILESYSTEM
				| FILEOPENDIALOGOPTIONS.FOS_FILEMUSTEXIST
				| FILEOPENDIALOGOPTIONS.FOS_PATHMUSTEXIST
				| FILEOPENDIALOGOPTIONS.FOS_STRICTFILETYPES,
			string.IsNullOrEmpty(picker.CommitButtonText) ? ResourceAccessor.GetLocalizedStringResource("FILE_SAVER_ACCEPT_LABEL") : picker.CommitButtonText,
			picker.SuggestedStartLocation,
			filters,
			picker.SuggestedFileName,
			filters.Count > 0 ? WindowsFileTypes.GetDefaultExtension(picker.DefaultFileExtension, picker.FileTypeChoices) : null));

		if (paths.Count == 0)
		{
			return null;
		}

		var path = paths[0];
		try
		{
			// A picked file exists.
			if (!File.Exists(path))
			{
				await File.WriteAllBytesAsync(path, [], token);
			}
		}
		catch (Exception e)
		{
			this.LogError()?.Error($"Could not create file at '{path}'", e);
		}

		return StorageFile.GetFileFromPath(path);
	}
}
