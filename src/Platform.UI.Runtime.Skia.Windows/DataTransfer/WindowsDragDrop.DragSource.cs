using CodeBrix.Platform.Foundation.Logging;
using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.DataTransfer.DragDrop.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Ole;
using Windows.Win32.System.SystemServices;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using IDataObject = Windows.Win32.System.Com.IDataObject;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

internal sealed partial class WindowsDragDrop
{
	private const DataPackageOperation Operations = DataPackageOperation.Copy | DataPackageOperation.Move | DataPackageOperation.Link;

	/// <summary>
	/// Goes on with a drag of the application outside its window. The framework calls this when the pointer leaves.
	/// </summary>
	/// <param name="info">The drag.</param>
	/// <param name="onCompleted">Called with what the other application did.</param>
	public void StartNativeDrag(CoreDragInfo info, Action<DataPackageOperation> onCompleted) => _ = StartNativeDragAsync(info, onCompleted);

	private async Task StartNativeDragAsync(CoreDragInfo info, Action<DataPackageOperation> onCompleted)
	{
		try
		{
			var data = await WindowsDataFormats.WriteAsync(info.Data);
			var operations = info.AllowedOperations & Operations;
			if (data.Count == 0 || operations == DataPackageOperation.None)
			{
				// Nothing another application could take (an item that is moved inside a list, for one). The drag stays the
				// application's own, and goes on when the pointer comes back.
				this.LogDebug()?.Debug("The drag stays inside the application: it has nothing for others.");
				return;
			}

			// DoDragDrop returns when the drag is over. Inside the dispatcher that would stop the application.
			var subclass = WindowsWindowSubclass.For(_window) ?? throw new InvalidOperationException("The window is closed.");
			subclass.RunFromMessageLoop(() =>
			{
				var result = DataPackageOperation.None;
				try
				{
					subclass.KeepRunningDuring(() => result = Drag(data, operations));
				}
				catch (Exception e)
				{
					this.LogError()?.Error("Dragging out of the application failed.", e);
				}

				_window.Host.Post(() => onCompleted(result));
			});
		}
		catch (Exception e)
		{
			this.LogError()?.Error("Dragging out of the application failed.", e);
			onCompleted(DataPackageOperation.None);
		}
	}

	private unsafe DataPackageOperation Drag(IReadOnlyList<(uint Format, byte[] Data)> data, DataPackageOperation operations)
	{
		if (!IsDown(VIRTUAL_KEY.VK_LBUTTON) && !IsDown(VIRTUAL_KEY.VK_RBUTTON))
		{
			// Released meanwhile. DoDragDrop would drop at once, wherever the mouse is.
			return DataPackageOperation.None;
		}

		using ComScope<IDataObject> dataObject = new(null);
		var iid = IDataObject.IID_Guid;
		PInvoke.SHCreateDataObject(null, 0, null, null, &iid, dataObject).ThrowOnFailure();
		foreach (var (format, bytes) in data)
		{
			var formatEtc = new FORMATETC
			{
				cfFormat = (ushort)format,
				dwAspect = (uint)DVASPECT.DVASPECT_CONTENT,
				lindex = -1,
				tymed = (uint)TYMED.TYMED_HGLOBAL,
			};

			STGMEDIUM medium = default;
			medium.tymed = TYMED.TYMED_HGLOBAL;
			medium.u.hGlobal = WindowsHelper.AllocateGlobalMemory(bytes);

			// With fRelease the memory is the data object's from here on.
			var added = dataObject.Value->SetData(&formatEtc, &medium, fRelease: true);
			if (added.Failed)
			{
				this.LogError()?.Error($"{GetFormatName((ushort)format)} is left out of the drag: {WindowsHelper.GetErrorMessage(added)}");
				PInvoke.ReleaseStgMedium(&medium);
			}
		}

		using var source = ComHelpers.GetComScope<IDropSource>(new DropSource());
		var effect = DROPEFFECT.DROPEFFECT_NONE;
		var result = PInvoke.DoDragDrop(dataObject, source, (DROPEFFECT)(uint)operations, &effect);
		if (result.Failed)
		{
			this.LogError()?.Error($"{nameof(PInvoke.DoDragDrop)} failed: {WindowsHelper.GetErrorMessage(result)}");
		}

		// OLE had the mouse and kept its release to itself. This makes SDL look at the real state of the buttons.
		_ = PInvoke.SendMessage(_hwnd, PInvoke.WM_CAPTURECHANGED, default, default);

		return result == HRESULT.DRAGDROP_S_DROP ? (DataPackageOperation)(uint)effect & Operations : DataPackageOperation.None;
	}

	private static bool IsDown(VIRTUAL_KEY key) => PInvoke.GetAsyncKeyState((int)key) < 0;

	/// <summary>Decides when a drag that goes out ends: with the mouse button, or with Escape.</summary>
	private sealed class DropSource : IDropSource.Interface
	{
		/// <inheritdoc />
		HRESULT IDropSource.Interface.QueryContinueDrag(BOOL fEscapePressed, MODIFIERKEYS_FLAGS grfKeyState)
			=> fEscapePressed ? HRESULT.DRAGDROP_S_CANCEL
				: (grfKeyState & (MODIFIERKEYS_FLAGS.MK_LBUTTON | MODIFIERKEYS_FLAGS.MK_RBUTTON)) == 0 ? HRESULT.DRAGDROP_S_DROP
				: HRESULT.S_OK;

		/// <inheritdoc />
		HRESULT IDropSource.Interface.GiveFeedback(DROPEFFECT dwEffect) => HRESULT.DRAGDROP_S_USEDEFAULTCURSORS;
	}
}
