using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer.DragDrop.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Ole;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// Drag and drop between one window and other applications, through OLE. The window's drop target; <c>.DropTarget</c> has
/// its calls, <c>.DragUI</c> the picture of a drag that comes in, <c>.DragSource</c> a drag that goes out.
/// </summary>
/// <remarks>
/// SDL has a drop target too, for files and text only. The host switches SDL's drop events off, so SDL registers none.
/// </remarks>
internal sealed partial class WindowsDragDrop : IDragDropExtension, IDropTarget.Interface
{
	// OLE has one drag at a time, and it comes with no pointer.
	private static readonly long _pointerId = Pointer.CreateUniqueIdForUnknownPointer();

	private readonly DragDropManager _manager;
	private readonly CoreDragDropManager _coreManager;
	private readonly SdlWindow _window;
	private readonly HWND _hwnd;

	/// <summary>Makes a window accept drops. Called when the framework sets up the window's input.</summary>
	/// <param name="manager">The window's manager.</param>
	internal unsafe WindowsDragDrop(DragDropManager manager)
	{
		_window = XamlRootMap.GetHostForRoot(manager.ContentRoot.GetOrCreateXamlRoot()) as SdlWindow
			?? throw new InvalidOperationException($"No {nameof(SdlWindow)} belongs to this {nameof(XamlRoot)}.");
		_manager = manager;
		_coreManager = XamlRoot.GetCoreDragDropManager(((IXamlRootHost)_window).RootElement!.XamlRoot);
		_hwnd = (HWND)WindowsPlatform.GetHandle(_window);

		using var dropTarget = ComHelpers.TryGetComScope<IDropTarget>(this, out var result);
		if (result.Succeeded)
		{
			// OLE holds a reference until RevokeDragDrop, which comes when the window closes.
			result = PInvoke.RegisterDragDrop(_hwnd, dropTarget);
		}

		if (result.Failed)
		{
			this.LogError()?.Error($"Nothing can be dropped on the window: {WindowsHelper.GetErrorMessage(result)}");
		}
	}
}
