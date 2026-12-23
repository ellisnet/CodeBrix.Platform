using System.Runtime.InteropServices;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Helpers;
using Windows.Storage.Pickers;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>A line in a file dialog's list of file types.</summary>
/// <param name="Name">What the user reads.</param>
/// <param name="Patterns">The patterns, separated by semicolons.</param>
internal readonly record struct WindowsFileTypeFilter(string Name, string Patterns);

/// <summary>
/// What an application asked of a picker, in the terms of Windows' file dialogs.
/// </summary>
/// <param name="Options">The options that go on top of the dialog's defaults.</param>
/// <param name="CommitButtonText">The text of the button that ends the dialog.</param>
/// <param name="StartLocation">Where the dialog starts the first time.</param>
/// <param name="Filters">The file types. Empty for a folder dialog.</param>
/// <param name="FileName">The suggested name of a file to save.</param>
/// <param name="DefaultExtension">The extension a name gets when the user types none, without its dot.</param>
internal sealed record WindowsFileDialogRequest(
	FILEOPENDIALOGOPTIONS Options,
	string CommitButtonText,
	PickerLocationId StartLocation,
	IReadOnlyList<WindowsFileTypeFilter> Filters,
	string? FileName = null,
	string? DefaultExtension = null);

/// <summary>
/// Shows Windows' file dialogs, each on a thread of its own.
/// </summary>
/// <remarks>
/// A dialog returns when the user is done, and needs a thread in a single-threaded apartment. On the UI thread it would
/// stop the application; there it would also depend on how the application's <c>Main</c> is written.
/// </remarks>
internal static unsafe class WindowsFileDialog
{
	/// <summary>ERROR_CANCELLED, as an HRESULT.</summary>
	private static readonly HRESULT Cancelled = new(unchecked((int)0x800704C7));

	/// <summary>Lets the user choose existing files, or a folder.</summary>
	/// <param name="request">What the application asked.</param>
	/// <returns>The paths. Empty when the user cancelled or, with an error in the log, when the dialog failed.</returns>
	internal static Task<IReadOnlyList<string>> OpenAsync(WindowsFileDialogRequest request)
	{
		var owner = WindowsWindowSubclass.GetDialogOwner();
		return RunAsync(() => Open(request, owner));
	}

	/// <summary>Lets the user name a file to save.</summary>
	/// <param name="request">What the application asked.</param>
	/// <returns>The path. Empty when the user cancelled or, with an error in the log, when the dialog failed.</returns>
	internal static Task<IReadOnlyList<string>> SaveAsync(WindowsFileDialogRequest request)
	{
		var owner = WindowsWindowSubclass.GetDialogOwner();
		return RunAsync(() => Save(request, owner));
	}

	private static Task<IReadOnlyList<string>> RunAsync(Func<IReadOnlyList<string>> dialog)
	{
		var completion = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
		var thread = new Thread(() =>
		{
			try
			{
				completion.SetResult(dialog());
			}
			catch (Exception e)
			{
				typeof(WindowsFileDialog).LogError()?.Error("The file dialog failed.", e);
				completion.SetResult([]);
			}
		})
		{
			Name = "CodeBrix file dialog",
			IsBackground = true,
		};

		if (OperatingSystem.IsWindows())
		{
			thread.SetApartmentState(ApartmentState.STA);
		}

		thread.Start();
		return completion.Task;
	}

	private static IReadOnlyList<string> Open(WindowsFileDialogRequest request, HWND owner)
	{
		using ComScope<IFileOpenDialog> dialog = new(null);
		var classId = CLSID.FileOpenDialog;
		var iid = IFileOpenDialog.IID_Guid;
		PInvoke.CoCreateInstance(&classId, null, CLSCTX.CLSCTX_ALL, &iid, dialog).ThrowOnFailure();

		if (!Show((IFileDialog*)dialog.Value, request, owner))
		{
			return [];
		}

		using ComScope<IShellItemArray> items = new(null);
		dialog.Value->GetResults(items).ThrowOnFailure();
		uint count;
		items.Value->GetCount(&count).ThrowOnFailure();

		var paths = new List<string>((int)count);
		for (var i = 0u; i < count; i++)
		{
			using ComScope<IShellItem> item = new(null);
			items.Value->GetItemAt(i, item).ThrowOnFailure();
			if (GetPath(item) is { } path)
			{
				paths.Add(path);
			}
		}

		return paths;
	}

	private static IReadOnlyList<string> Save(WindowsFileDialogRequest request, HWND owner)
	{
		using ComScope<IFileSaveDialog> dialog = new(null);
		var classId = CLSID.FileSaveDialog;
		var iid = IFileSaveDialog.IID_Guid;
		PInvoke.CoCreateInstance(&classId, null, CLSCTX.CLSCTX_ALL, &iid, dialog).ThrowOnFailure();

		if (!Show((IFileDialog*)dialog.Value, request, owner))
		{
			return [];
		}

		using ComScope<IShellItem> item = new(null);
		dialog.Value->GetResult(item).ThrowOnFailure();
		return GetPath(item) is { } path ? [path] : [];
	}

	private static bool Show(IFileDialog* dialog, WindowsFileDialogRequest request, HWND owner)
	{
		FILEOPENDIALOGOPTIONS options;
		dialog->GetOptions(&options).ThrowOnFailure();
		dialog->SetOptions(options | request.Options).ThrowOnFailure();

		if (request.Filters.Count > 0)
		{
			SetFilters(dialog, request.Filters);
		}

		using var startLocation = GetStartLocation(request.StartLocation);
		if (!startLocation.IsNull)
		{
			_ = dialog->SetDefaultFolder(startLocation);
		}

		fixed (char* commitButtonText = request.CommitButtonText)
		fixed (char* fileName = request.FileName)
		fixed (char* defaultExtension = request.DefaultExtension)
		{
			dialog->SetOkButtonLabel(commitButtonText).ThrowOnFailure();
			if (!string.IsNullOrWhiteSpace(request.FileName))
			{
				_ = dialog->SetFileName(fileName);
			}

			if (!string.IsNullOrEmpty(request.DefaultExtension))
			{
				dialog->SetDefaultExtension(defaultExtension).ThrowOnFailure();
			}
		}

		var result = dialog->Show(owner);
		if (result == Cancelled)
		{
			return false;
		}

		result.ThrowOnFailure();
		return true;
	}

	private static void SetFilters(IFileDialog* dialog, IReadOnlyList<WindowsFileTypeFilter> filters)
	{
		// The dialog copies the strings.
		var specifications = new COMDLG_FILTERSPEC[filters.Count];
		try
		{
			for (var i = 0; i < specifications.Length; i++)
			{
				specifications[i].pszName = (char*)Marshal.StringToHGlobalUni(filters[i].Name);
				specifications[i].pszSpec = (char*)Marshal.StringToHGlobalUni(filters[i].Patterns);
			}

			fixed (COMDLG_FILTERSPEC* pointer = specifications)
			{
				dialog->SetFileTypes((uint)specifications.Length, pointer).ThrowOnFailure();
			}
		}
		finally
		{
			foreach (var specification in specifications)
			{
				Marshal.FreeHGlobal((nint)specification.pszName.Value);
				Marshal.FreeHGlobal((nint)specification.pszSpec.Value);
			}
		}
	}

	private static ComScope<IShellItem> GetStartLocation(PickerLocationId location)
	{
		if (location == PickerLocationId.Unspecified)
		{
			return new(null);
		}

		void* item = null;
		var iid = IShellItem.IID_Guid;
		HRESULT result;
		if (location == PickerLocationId.ComputerFolder)
		{
			var folderId = PickerHelpers.WindowsComputerFolderGUID;
			result = PInvoke.SHCreateItemInKnownFolder(&folderId, KNOWN_FOLDER_FLAG.KF_FLAG_DEFAULT, null, &iid, &item);
		}
		else if (PickerHelpers.GetInitialDirectory(location) is { Length: > 0 } path)
		{
			fixed (char* pathPointer = path)
			{
				result = PInvoke.SHCreateItemFromParsingName(pathPointer, null, &iid, &item);
			}
		}
		else
		{
			return new(null);
		}

		if (result.Failed)
		{
			typeof(WindowsFileDialog).LogError()?.Error($"The start location {location} is not available: {WindowsHelper.GetErrorMessage(result)}");
			return new(null);
		}

		return new((IShellItem*)item);
	}

	private static string? GetPath(IShellItem* item)
	{
		PWSTR path;
		var result = item->GetDisplayName(SIGDN.SIGDN_FILESYSPATH, &path);
		if (result.Failed)
		{
			typeof(WindowsFileDialog).LogError()?.Error($"A chosen item has no path: {WindowsHelper.GetErrorMessage(result)}");
			return null;
		}

		var text = path.ToString();
		PInvoke.CoTaskMemFree(path.Value);
		return text;
	}
}
