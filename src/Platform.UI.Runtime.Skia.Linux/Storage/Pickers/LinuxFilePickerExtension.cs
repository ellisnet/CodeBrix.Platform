using CodeBrix.Platform.Extensions.Storage.Pickers;
using CodeBrix.Platform.UI.Helpers;
using CodeBrix.Platform.UI.Helpers.WinUI;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// The pickers that open files and folders.
/// </summary>
/// <param name="picker">The application's picker.</param>
/// <param name="getParentWindow">Names the window the dialog belongs to, for the portal.</param>
internal sealed class LinuxFilePickerExtension(IFilePicker picker, Func<string> getParentWindow) : IFileOpenPickerExtension, IFolderPickerExtension
{
	/// <inheritdoc />
	public async Task<StorageFile?> PickSingleFileAsync(CancellationToken token)
		=> (await PickAsync(isMultiple: false, isDirectory: false, token)).Select(StorageFile.GetFileFromPath).FirstOrDefault();

	/// <inheritdoc />
	public async Task<IReadOnlyList<StorageFile>> PickMultipleFilesAsync(CancellationToken token)
		=> [.. (await PickAsync(isMultiple: true, isDirectory: false, token)).Select(StorageFile.GetFileFromPath)];

	/// <inheritdoc />
	public async Task<StorageFolder?> PickSingleFolderAsync(CancellationToken token)
		=> await PickAsync(isMultiple: false, isDirectory: true, token) is [var path, ..]
			? await StorageFolder.GetFolderFromPathAsync(path)
			: null;

	private Task<IReadOnlyList<string>> PickAsync(bool isMultiple, bool isDirectory, CancellationToken token)
		=> PortalFileChooser.ShowAsync(CreateRequest(picker, isMultiple, isDirectory), getParentWindow(), token);

	/// <summary>Makes the portal's request for a picker.</summary>
	/// <param name="picker">The picker.</param>
	/// <param name="isMultiple">Whether several files can be chosen.</param>
	/// <param name="isDirectory">Whether a folder is chosen.</param>
	/// <returns>The request.</returns>
	internal static PortalFileChooserRequest CreateRequest(IFilePicker picker, bool isMultiple, bool isDirectory)
		=> new(
			PortalFileChooserRequest.OpenFile,
			ResourceAccessor.GetLocalizedStringResource((isMultiple, isDirectory) switch
			{
				(true, true) => "FILE_PICKER_TITLE_DIRECTORY_MULTIPLE",
				(true, false) => "FILE_PICKER_TITLE_FILE_MULTIPLE",
				(false, true) => "FILE_PICKER_TITLE_DIRECTORY_SINGLE",
				(false, false) => "FILE_PICKER_TITLE_FILE_SINGLE",
			}),
			string.IsNullOrEmpty(picker.CommitButtonTextInternal)
				? ResourceAccessor.GetLocalizedStringResource("FILE_PICKER_ACCEPT_LABEL")
				: picker.CommitButtonTextInternal,
			PortalFileChooserRequest.ToFilters(picker.FileTypeFilterInternal),
			PickerHelpers.GetInitialDirectory(picker.SuggestedStartLocationInternal))
		{
			IsMultiple = isMultiple,
			IsDirectory = isDirectory,
		};
}
