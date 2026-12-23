using CodeBrix.Platform.Extensions.Storage.Pickers;
using CodeBrix.Platform.UI.Helpers.WinUI;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Win32.UI.Shell;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// The pickers for existing files and for a folder.
/// </summary>
/// <param name="picker">The application's picker.</param>
internal sealed class WindowsFileOpenPickerExtension(IFilePicker picker) : IFileOpenPickerExtension, IFolderPickerExtension
{
	/// <inheritdoc />
	public async Task<StorageFile?> PickSingleFileAsync(CancellationToken token)
		=> (await PickAsync(0)).Select(StorageFile.GetFileFromPath).FirstOrDefault();

	/// <inheritdoc />
	public async Task<IReadOnlyList<StorageFile>> PickMultipleFilesAsync(CancellationToken token)
		=> (await PickAsync(FILEOPENDIALOGOPTIONS.FOS_ALLOWMULTISELECT)).Select(StorageFile.GetFileFromPath).ToArray();

	/// <inheritdoc />
	public async Task<StorageFolder?> PickSingleFolderAsync(CancellationToken token)
		=> await PickAsync(FILEOPENDIALOGOPTIONS.FOS_PICKFOLDERS) is [var path, ..] ? await StorageFolder.GetFolderFromPathAsync(path) : null;

	private Task<IReadOnlyList<string>> PickAsync(FILEOPENDIALOGOPTIONS options)
		=> WindowsFileDialog.OpenAsync(new WindowsFileDialogRequest(
			options
				| FILEOPENDIALOGOPTIONS.FOS_NOCHANGEDIR
				| FILEOPENDIALOGOPTIONS.FOS_FORCEFILESYSTEM
				| FILEOPENDIALOGOPTIONS.FOS_FILEMUSTEXIST
				| FILEOPENDIALOGOPTIONS.FOS_PATHMUSTEXIST,
			string.IsNullOrEmpty(picker.CommitButtonTextInternal) ? ResourceAccessor.GetLocalizedStringResource("FILE_PICKER_ACCEPT_LABEL") : picker.CommitButtonTextInternal,
			picker.SuggestedStartLocationInternal,
			(options & FILEOPENDIALOGOPTIONS.FOS_PICKFOLDERS) != 0 ? [] : WindowsFileTypes.ForOpening(picker.FileTypeFilterInternal)));
}
