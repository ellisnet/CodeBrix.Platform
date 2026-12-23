using System.Runtime.InteropServices;
using CodeBrix.Platform.Extensions;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;
using Windows.ApplicationModel.DataTransfer.DragDrop;
using Windows.ApplicationModel.DataTransfer.DragDrop.Core;
using Windows.Foundation;
using Windows.Storage;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.Ole;
using Windows.Win32.System.SystemServices;
using Windows.Win32.UI.Shell;
using IDataObject = Windows.Win32.System.Com.IDataObject;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <remarks>
/// OLE calls from Windows' message loop, not from the framework's dispatcher. So each call applies the dispatcher's
/// synchronisation context, which the framework's asynchronous drag code needs.
/// </remarks>
internal sealed partial class WindowsDragDrop
{
	private AsyncFiles? _asyncFiles;

	/// <inheritdoc />
	unsafe HRESULT IDropTarget.Interface.DragEnter(IDataObject* dataObject, MODIFIERKEYS_FLAGS keys, POINTL point, DROPEFFECT* effect)
	{
		using var context = NativeDispatcher.Main.SynchronizationContext.Apply();
		try
		{
			var formats = GetFormats(dataObject);
			if (formats is null)
			{
				return HRESULT.E_UNEXPECTED;
			}

			this.LogTrace()?.Trace($"Drag enters with the formats {string.Join(", ", formats.Select(format => GetFormatName(format.cfFormat)))}.");

			// The data is read now, so that the application can look at it before it accepts. Files the source produces
			// only on demand come with the drop.
			var package = new DataPackage();
			var hasAsyncFiles = TryOfferAsyncFiles(dataObject, formats, package);
			foreach (var format in formats)
			{
				if (!WindowsDataFormats.CanRead(format.cfFormat) || (hasAsyncFiles && format.cfFormat == (ushort)CLIPBOARD_FORMAT.CF_HDROP))
				{
					continue;
				}

				if ((format.tymed & (uint)TYMED.TYMED_HGLOBAL) == 0)
				{
					this.LogWarn()?.Warn($"{GetFormatName(format.cfFormat)} is offered, but not in global memory, which is not supported.");
					continue;
				}

				var data = GetData(dataObject, format);
				if (data is not null)
				{
					WindowsDataFormats.Read(package, format.cfFormat, () => data);
				}
			}

			// DROPEFFECT and DataPackageOperation have the same values.
			var source = new DragEventSource(ToWindow(point), keys);
			_coreManager.DragStarted(new CoreDragInfo(source, package.GetView(), (DataPackageOperation)(uint)*effect, CreateDragUI(dataObject, formats)));
			*effect = (DROPEFFECT)(uint)_manager.ProcessMoved(source);
			return HRESULT.S_OK;
		}
		catch (Exception e)
		{
			return Fail(e, effect);
		}
	}

	/// <inheritdoc />
	unsafe HRESULT IDropTarget.Interface.DragOver(MODIFIERKEYS_FLAGS keys, POINTL point, DROPEFFECT* effect)
	{
		using var context = NativeDispatcher.Main.SynchronizationContext.Apply();
		try
		{
			*effect = (DROPEFFECT)(uint)_manager.ProcessMoved(new DragEventSource(ToWindow(point), keys));
			return HRESULT.S_OK;
		}
		catch (Exception e)
		{
			return Fail(e, effect);
		}
	}

	/// <inheritdoc />
	unsafe HRESULT IDropTarget.Interface.DragLeave()
	{
		using var context = NativeDispatcher.Main.SynchronizationContext.Apply();
		_asyncFiles = null;
		try
		{
			_ = _manager.ProcessAborted(_pointerId);
			return HRESULT.S_OK;
		}
		catch (Exception e)
		{
			return Fail(e, null);
		}
	}

	/// <inheritdoc />
	unsafe HRESULT IDropTarget.Interface.Drop(IDataObject* dataObject, MODIFIERKEYS_FLAGS keys, POINTL point, DROPEFFECT* effect)
	{
		using var context = NativeDispatcher.Main.SynchronizationContext.Apply();
		var asyncFiles = _asyncFiles;
		_asyncFiles = null;
		try
		{
			asyncFiles?.Start(dataObject);
			*effect = (DROPEFFECT)(uint)_manager.ProcessReleased(new DragEventSource(ToWindow(point), keys));
			return HRESULT.S_OK;
		}
		catch (Exception e)
		{
			return Fail(e, effect);
		}
		finally
		{
			asyncFiles?.End(*effect);
		}
	}

	private static unsafe HRESULT Fail(Exception exception, DROPEFFECT* effect)
	{
		typeof(WindowsDragDrop).LogError()?.Error("A drag over the window failed.", exception);
		if (effect is not null)
		{
			*effect = DROPEFFECT.DROPEFFECT_NONE;
		}

		return HRESULT.E_UNEXPECTED;
	}

	private Point ToWindow(POINTL point)
	{
		var client = new System.Drawing.Point(point.x, point.y);
		if (!PInvoke.ScreenToClient(_hwnd, ref client))
		{
			this.LogError()?.Error($"{nameof(PInvoke.ScreenToClient)} failed.");
		}

		return _window.Units.WindowToEffective(client.X, client.Y);
	}

	private unsafe FORMATETC[]? GetFormats(IDataObject* dataObject)
	{
		using ComScope<IEnumFORMATETC> enumerator = new(null);
		var result = dataObject->EnumFormatEtc((uint)DATADIR.DATADIR_GET, enumerator);
		if (result.Failed)
		{
			this.LogError()?.Error($"{nameof(IDataObject.EnumFormatEtc)} failed: {WindowsHelper.GetErrorMessage(result)}");
			return null;
		}

		const int capacity = 100;
		var buffer = stackalloc FORMATETC[capacity];
		var count = 0u;
		result = enumerator.Value->Next(capacity, buffer, &count);
		if (result.Failed)
		{
			this.LogError()?.Error($"{nameof(IEnumFORMATETC.Next)} failed: {WindowsHelper.GetErrorMessage(result)}");
			return null;
		}

		return new ReadOnlySpan<FORMATETC>(buffer, (int)count).ToArray();
	}

	private static unsafe byte[]? GetData(IDataObject* dataObject, FORMATETC format)
	{
		format.tymed = (uint)TYMED.TYMED_HGLOBAL;
		STGMEDIUM medium = default;
		if (dataObject->GetData(&format, &medium).Failed)
		{
			return null;
		}

		try
		{
			return medium.tymed == TYMED.TYMED_HGLOBAL && !medium.u.hGlobal.IsNull ? WindowsHelper.ReadGlobalMemory(medium.u.hGlobal) : null;
		}
		finally
		{
			PInvoke.ReleaseStgMedium(&medium);
		}
	}

	private unsafe bool TryOfferAsyncFiles(IDataObject* dataObject, FORMATETC[] formats, DataPackage package)
	{
		_asyncFiles = null;
		var index = Array.FindIndex(formats, format => format.cfFormat == (ushort)CLIPBOARD_FORMAT.CF_HDROP);
		if (index < 0)
		{
			return false;
		}

		using var capability = ComScope<IDataObjectAsyncCapability>.TryQueryFrom(dataObject, out var result);
		BOOL isAsync = false;
		if (result.Failed || capability.Value->GetAsyncMode(&isAsync).Failed || !isAsync)
		{
			return false;
		}

		var files = new AsyncFiles(formats[index]);
		_asyncFiles = files;
		package.SetDataProvider(StandardDataFormats.StorageItems, _ => files.GetAsync());
		return true;
	}

	private static unsafe string GetFormatName(ushort format)
	{
		if (Enum.IsDefined((CLIPBOARD_FORMAT)format))
		{
			return ((CLIPBOARD_FORMAT)format).ToString();
		}

		Span<char> name = stackalloc char[256];
		fixed (char* pointer = name)
		{
			var length = PInvoke.GetClipboardFormatName(format, pointer, name.Length);
			return length > 0 ? new string(name[..length]) : $"0x{format:X4}";
		}
	}

	/// <summary>Files that their source produces only when they are dropped (a download, a file inside an archive).</summary>
	private sealed unsafe class AsyncFiles(FORMATETC format)
	{
		private const int Attempts = 100;

		private readonly TaskCompletionSource<List<IStorageItem>> _items = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private IDataObjectAsyncCapability* _operation;

		/// <summary>The files. Ends only after the drop.</summary>
		internal Task<List<IStorageItem>> Task => _items.Task;

		/// <summary>The files, for a data provider.</summary>
		/// <returns>The files.</returns>
		internal Task<object> GetAsync() => Task.ContinueWith<object>(task => task.GetAwaiter().GetResult(), TaskScheduler.Default);

		/// <summary>Tells the source to go on, and gets the names.</summary>
		/// <param name="dataObject">The dropped data.</param>
		internal void Start(IDataObject* dataObject)
		{
			IDataObjectAsyncCapability* capability = null;
			var iid = IDataObjectAsyncCapability.IID_Guid;
			var result = dataObject->QueryInterface(&iid, (void**)&capability);
			if (result.Succeeded)
			{
				result = capability->StartOperation(null);
				if (result.Failed)
				{
					_ = capability->Release();
				}
			}

			if (result.Failed)
			{
				_items.SetException(Marshal.GetExceptionForHR(result.Value) ?? new InvalidOperationException("The dropped files could not be read."));
				return;
			}

			_operation = capability;
			for (var attempt = 0; attempt < Attempts; attempt++)
			{
				if (GetData(dataObject, format) is { } data)
				{
					// Looking at every file can take a while, on a network drive for one.
					var paths = WindowsDataFormats.ParseDropFiles(data);
					_ = System.Threading.Tasks.Task.Run(() =>
					{
						try
						{
							_items.SetResult(WindowsDataFormats.ToStorageItems(paths));
						}
						catch (Exception e)
						{
							_items.SetException(e);
						}
					});
					return;
				}

				Thread.Sleep(10);
			}

			_items.SetException(new InvalidOperationException("The source did not deliver the dropped files."));
		}

		/// <summary>Tells the source what became of its data.</summary>
		/// <param name="effect">What the application did with it.</param>
		internal void End(DROPEFFECT effect)
		{
			if (_operation is not null)
			{
				_ = _operation->EndOperation(HRESULT.S_OK, null, (uint)effect);
				_ = _operation->Release();
				_operation = null;
			}
		}
	}

	private readonly struct DragEventSource(Point position, MODIFIERKEYS_FLAGS keys) : IDragEventSource
	{
		private static long _nextFrameId;

		/// <inheritdoc />
		public long Id => _pointerId;

		/// <inheritdoc />
		public uint FrameId { get; } = (uint)Interlocked.Increment(ref _nextFrameId);

		/// <inheritdoc />
		public (Point location, DragDropModifiers modifier) GetState()
		{
			var modifiers = When(MODIFIERKEYS_FLAGS.MK_SHIFT, DragDropModifiers.Shift)
				| When(MODIFIERKEYS_FLAGS.MK_CONTROL, DragDropModifiers.Control)
				| When(MODIFIERKEYS_FLAGS.MK_LBUTTON, DragDropModifiers.LeftButton)
				| When(MODIFIERKEYS_FLAGS.MK_RBUTTON, DragDropModifiers.RightButton)
				| When(MODIFIERKEYS_FLAGS.MK_MBUTTON, DragDropModifiers.MiddleButton);
			return (position, modifiers);
		}

		/// <inheritdoc />
		public Point GetPosition(object? relativeTo) => relativeTo switch
		{
			null => position,
			UIElement element => UIElement.GetTransform(element, null).Inverse().Transform(position),
			_ => throw new InvalidOperationException("The relative to must be a UIElement."),
		};

		private DragDropModifiers When(MODIFIERKEYS_FLAGS key, DragDropModifiers modifier) => (keys & key) != 0 ? modifier : DragDropModifiers.None;
	}
}
