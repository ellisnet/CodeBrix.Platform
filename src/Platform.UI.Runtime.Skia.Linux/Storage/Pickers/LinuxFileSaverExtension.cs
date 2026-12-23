using CodeBrix.Platform.Extensions.Storage.Pickers;
using CodeBrix.Platform.UI.Helpers;
using CodeBrix.Platform.UI.Helpers.WinUI;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// The picker that names a file to save.
/// </summary>
/// <param name="picker">The application's picker.</param>
/// <param name="getParentWindow">Names the window the dialog belongs to, for the portal.</param>
internal sealed class LinuxFileSaverExtension(FileSavePicker picker, Func<string> getParentWindow) : IFileSavePickerExtension
{
	/// <inheritdoc />
	public async Task<StorageFile?> PickSaveFileAsync(CancellationToken token)
		=> (await PortalFileChooser.ShowAsync(CreateRequest(picker), getParentWindow(), token)).Select(StorageFile.GetFileFromPath).FirstOrDefault();

	/// <summary>Makes the portal's request for a picker.</summary>
	/// <param name="picker">The picker.</param>
	/// <returns>The request.</returns>
	internal static PortalFileChooserRequest CreateRequest(FileSavePicker picker)
		=> new(
			PortalFileChooserRequest.SaveFile,
			ResourceAccessor.GetLocalizedStringResource("FILE_PICKER_TITLE"),
			string.IsNullOrEmpty(picker.CommitButtonText)
				? ResourceAccessor.GetLocalizedStringResource("FILE_SAVER_ACCEPT_LABEL")
				: picker.CommitButtonText,
			PortalFileChooserRequest.ToFilters(picker.FileTypeChoices),
			PickerHelpers.GetInitialDirectory(picker.SuggestedStartLocation))
		{
			SuggestedName = picker.SuggestedFileName ?? "",
		};
}
