using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeBrix.Platform.ApplicationModel.DataTransfer;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using Windows.ApplicationModel.DataTransfer;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// The clipboard. SDL's knows text and pictures only on Windows; this one also exchanges files, HTML and RTF, and hears of
/// a change at once instead of when a window gets the focus.
/// </summary>
internal sealed class WindowsClipboard : IClipboardExtension
{
	private static WindowsClipboard? _instance;

	private readonly SdlHost _host;

	// A window nobody sees: it owns the clipboard and is told when its content changes.
	private readonly HWND _hwnd;

	private bool _raisesContentChanged;
	private DataPackageView? _content;

	/// <summary>Creates the one clipboard. On the UI thread.</summary>
	/// <param name="host">The host.</param>
	internal unsafe WindowsClipboard(SdlHost host)
	{
		_host = host;
		_instance = this;
		_hwnd = WindowsHelper.CreateHiddenWindow(WindowsHelper.RegisterWindowClass("CodeBrixPlatformClipboardWindow", &WindowProcedure), HWND.HWND_MESSAGE, 0);

		// Never undone: the clipboard lasts as long as the application.
		if (!PInvoke.AddClipboardFormatListener(_hwnd))
		{
			this.LogError()?.Error($"{nameof(PInvoke.AddClipboardFormatListener)} failed: {WindowsHelper.GetErrorMessage()}");
		}
	}

	/// <inheritdoc />
	public event EventHandler<object>? ContentChanged;

	/// <inheritdoc />
	public void StartContentChanged() => _raisesContentChanged = true;

	/// <inheritdoc />
	public void StopContentChanged() => _raisesContentChanged = false;

	/// <inheritdoc />
	public void Clear() => Write([]);

	// Nothing to do: Windows owns the data from the start, so it outlives the application.
	/// <inheritdoc />
	public void Flush()
	{
	}

	/// <inheritdoc />
	public DataPackageView GetContent()
	{
		if (_content is { } content)
		{
			return content;
		}

		var package = new DataPackage();
		if (Open())
		{
			try
			{
				var format = 0u;
				while ((format = PInvoke.EnumClipboardFormats(format)) != 0)
				{
					if (format == (uint)global::Windows.Win32.System.Ole.CLIPBOARD_FORMAT.CF_DIB)
					{
						// Read when the application asks for it, when the clipboard is closed again.
						var dib = format;
						WindowsDataFormats.Read(package, dib, () => ReadLater(dib));
					}
					else if (WindowsDataFormats.CanRead(format))
					{
						WindowsDataFormats.Read(package, format, () => Read(format));
					}
				}

				if (Marshal.GetLastWin32Error() is var error and not 0)
				{
					this.LogError()?.Error($"{nameof(PInvoke.EnumClipboardFormats)} failed: {WindowsHelper.GetErrorMessage((uint)error)}");
				}
			}
			finally
			{
				Close();
			}

			_content = package.GetView();
		}

		return _content ?? package.GetView();
	}

	/// <inheritdoc />
	public void SetContent(DataPackage content)
	{
		ArgumentNullException.ThrowIfNull(content);

		// Complete on return, unless the application made a part of the data available only later.
		_ = SetContentAsync(content.GetView());
	}

	private async Task SetContentAsync(DataPackageView content)
	{
		try
		{
			Write(await WindowsDataFormats.WriteAsync(content));
		}
		catch (Exception e)
		{
			this.LogError()?.Error("The data could not be put on the clipboard.", e);
		}
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
	private static LRESULT WindowProcedure(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
	{
		if (msg == PInvoke.WM_CLIPBOARDUPDATE && _instance is { } clipboard)
		{
			clipboard._content = null;
			clipboard._host.Post(clipboard.RaiseContentChanged);
			return new LRESULT(0);
		}

		return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
	}

	private void RaiseContentChanged()
	{
		if (_raisesContentChanged)
		{
			ContentChanged?.Invoke(this, EventArgs.Empty);
		}
	}

	private void Write(IReadOnlyList<(uint Format, byte[] Data)> content)
	{
		if (!Open())
		{
			return;
		}

		try
		{
			_content = null;
			if (!PInvoke.EmptyClipboard())
			{
				this.LogError()?.Error($"{nameof(PInvoke.EmptyClipboard)} failed: {WindowsHelper.GetErrorMessage()}");
				return;
			}

			foreach (var (format, data) in content)
			{
				// The system owns the memory once it is on the clipboard.
				var memory = WindowsHelper.AllocateGlobalMemory(data);
				if (PInvoke.SetClipboardData(format, new HANDLE((nint)memory)).IsNull)
				{
					this.LogError()?.Error($"{nameof(PInvoke.SetClipboardData)} failed: {WindowsHelper.GetErrorMessage()}");
					_ = PInvoke.GlobalFree(memory);
				}
			}
		}
		finally
		{
			Close();
		}
	}

	private byte[]? ReadLater(uint format)
	{
		if (!Open())
		{
			return null;
		}

		try
		{
			return Read(format);
		}
		finally
		{
			Close();
		}
	}

	private byte[]? Read(uint format)
	{
		var memory = PInvoke.GetClipboardData(format);
		if (memory.IsNull)
		{
			this.LogError()?.Error($"{nameof(PInvoke.GetClipboardData)} failed: {WindowsHelper.GetErrorMessage()}");
			return null;
		}

		return WindowsHelper.ReadGlobalMemory(new HGLOBAL((nint)memory));
	}

	private bool Open()
	{
		// Another application may have it open for a moment.
		for (var attempt = 0; attempt < 3; attempt++)
		{
			if (PInvoke.OpenClipboard(_hwnd))
			{
				return true;
			}

			Thread.Sleep(10);
		}

		this.LogError()?.Error($"{nameof(PInvoke.OpenClipboard)} failed: {WindowsHelper.GetErrorMessage()}");
		return false;
	}

	private void Close()
	{
		if (!PInvoke.CloseClipboard())
		{
			this.LogError()?.Error($"{nameof(PInvoke.CloseClipboard)} failed: {WindowsHelper.GetErrorMessage()}");
		}
	}
}
