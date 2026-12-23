using System.Runtime.InteropServices;
using CodeBrix.Platform.Extensions.Disposables;
using CodeBrix.Platform.Foundation.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Diagnostics.Debug;
using Windows.Win32.System.Memory;
using Windows.Win32.UI.WindowsAndMessaging;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// Small things every part of the head needs from Windows.
/// </summary>
internal static unsafe class WindowsHelper
{
	// CsWin32 generates neither function for a project that is not bound to one kind of processor.
	[DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
	private static extern nint SetWindowLongPtrW(HWND hWnd, int nIndex, nint dwNewLong);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern nint GetWindowLongPtrW(HWND hWnd, int nIndex);

	[DllImport("user32.dll", ExactSpelling = true)]
	private static extern LRESULT CallWindowProcW(nint lpPrevWndFunc, HWND hWnd, uint msg, WPARAM wParam, LPARAM lParam);

	/// <summary>The module window classes are registered for.</summary>
	/// <returns>The instance handle.</returns>
	internal static HINSTANCE GetInstance() => new(PInvoke.GetModuleHandle((PCWSTR)null).Value);

	/// <summary>The text of the last error of the calling thread.</summary>
	/// <returns>The text.</returns>
	internal static string GetErrorMessage() => GetErrorMessage((uint)Marshal.GetLastWin32Error());

	/// <summary>The text of an error.</summary>
	/// <param name="errorCode">The error code or HRESULT.</param>
	/// <returns>The system's text, with the number.</returns>
	internal static string GetErrorMessage(uint errorCode)
	{
		char* message = null;
		var length = PInvoke.FormatMessage(
			FORMAT_MESSAGE_OPTIONS.FORMAT_MESSAGE_ALLOCATE_BUFFER | FORMAT_MESSAGE_OPTIONS.FORMAT_MESSAGE_FROM_SYSTEM | FORMAT_MESSAGE_OPTIONS.FORMAT_MESSAGE_IGNORE_INSERTS,
			default,
			errorCode,
			0,
			new PWSTR((char*)&message),
			0);
		try
		{
			var text = length == 0 ? "unknown error" : new string(message, 0, (int)length).TrimEnd();
			return $"{text} (0x{errorCode:X8})";
		}
		finally
		{
			_ = PInvoke.LocalFree(new HLOCAL(message));
		}
	}

	/// <summary>The text of a failed HRESULT.</summary>
	/// <param name="result">The result.</param>
	/// <returns>The system's text, with the number.</returns>
	internal static string GetErrorMessage(HRESULT result) => GetErrorMessage((uint)result.Value);

	/// <summary>The window procedure of a window.</summary>
	/// <param name="hwnd">The window.</param>
	/// <returns>The procedure's address.</returns>
	internal static nint GetWindowProcedure(HWND hwnd) => GetWindowLongPtrW(hwnd, (int)WINDOW_LONG_PTR_INDEX.GWLP_WNDPROC);

	/// <summary>Replaces the window procedure of a window.</summary>
	/// <param name="hwnd">The window.</param>
	/// <param name="procedure">The new procedure.</param>
	/// <returns>The old one, or zero when it failed.</returns>
	internal static nint SetWindowProcedure(HWND hwnd, nint procedure) => SetWindowLongPtrW(hwnd, (int)WINDOW_LONG_PTR_INDEX.GWLP_WNDPROC, procedure);

	/// <summary>Calls a window procedure that was replaced.</summary>
	/// <param name="procedure">The procedure.</param>
	/// <param name="hwnd">The window.</param>
	/// <param name="msg">The message.</param>
	/// <param name="wParam">Its first parameter.</param>
	/// <param name="lParam">Its second parameter.</param>
	/// <returns>The procedure's result.</returns>
	internal static LRESULT CallWindowProcedure(nint procedure, HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
		=> CallWindowProcW(procedure, hwnd, msg, wParam, lParam);

	/// <summary>Registers a window class.</summary>
	/// <param name="name">Its name.</param>
	/// <param name="procedure">Its window procedure.</param>
	/// <param name="style">Its style.</param>
	/// <returns>The class's atom, which stays for the life of the process.</returns>
	internal static ushort RegisterWindowClass(string name, delegate* unmanaged[Stdcall]<HWND, uint, WPARAM, LPARAM, LRESULT> procedure, WNDCLASS_STYLES style = 0)
	{
		fixed (char* namePointer = name)
		{
			var windowClass = new WNDCLASSEXW
			{
				cbSize = (uint)sizeof(WNDCLASSEXW),
				lpfnWndProc = procedure,
				hInstance = GetInstance(),
				lpszClassName = namePointer,
				style = style,
			};

			var atom = PInvoke.RegisterClassEx(windowClass);
			return atom != 0
				? atom
				: throw new InvalidOperationException($"{nameof(PInvoke.RegisterClassEx)} failed for '{name}': {GetErrorMessage()}");
		}
	}

	/// <summary>Creates a window that nobody sees.</summary>
	/// <param name="classAtom">Its class.</param>
	/// <param name="parent">Its parent: none, or <c>HWND_MESSAGE</c> for a window that only gets messages.</param>
	/// <param name="size">Its width and height.</param>
	/// <returns>The window.</returns>
	internal static HWND CreateHiddenWindow(ushort classAtom, HWND parent, int size)
	{
		var hwnd = PInvoke.CreateWindowEx(
			0,
			(PCWSTR)(char*)classAtom,
			default,
			WINDOW_STYLE.WS_OVERLAPPED,
			0,
			0,
			size,
			size,
			parent,
			HMENU.Null,
			GetInstance(),
			null);

		return hwnd != HWND.Null
			? hwnd
			: throw new InvalidOperationException($"{nameof(PInvoke.CreateWindowEx)} failed: {GetErrorMessage()}");
	}

	/// <summary>Copies a block of global memory.</summary>
	/// <param name="handle">The block.</param>
	/// <returns>Its bytes, or null (and an error in the log) when it cannot be read.</returns>
	internal static byte[]? ReadGlobalMemory(HGLOBAL handle)
	{
		using var lockDisposable = LockGlobalMemory(handle, out var bytes);
		return lockDisposable is null ? null : new ReadOnlySpan<byte>(bytes, checked((int)(nuint)PInvoke.GlobalSize(handle))).ToArray();
	}

	/// <summary>Allocates a movable block of global memory, the kind the clipboard and OLE take.</summary>
	/// <param name="bytes">Its content.</param>
	/// <returns>The block. The caller owns it until it has given it away.</returns>
	internal static HGLOBAL AllocateGlobalMemory(ReadOnlySpan<byte> bytes)
	{
		var handle = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, (nuint)Math.Max(1, bytes.Length));
		if (handle.IsNull)
		{
			throw new InvalidOperationException($"{nameof(PInvoke.GlobalAlloc)} failed: {GetErrorMessage()}");
		}

		using var lockDisposable = LockGlobalMemory(handle, out var destination);
		if (lockDisposable is null)
		{
			_ = PInvoke.GlobalFree(handle);
			throw new InvalidOperationException("Global memory could not be locked.");
		}

		bytes.CopyTo(new Span<byte>(destination, bytes.Length));
		return handle;
	}

	/// <summary>Locks a block of global memory.</summary>
	/// <param name="handle">The block.</param>
	/// <param name="firstByte">Its first byte while it is locked.</param>
	/// <returns>What unlocks it, or null (and an error in the log) when it cannot be locked.</returns>
	internal static IDisposable? LockGlobalMemory(HGLOBAL handle, out void* firstByte)
	{
		firstByte = PInvoke.GlobalLock(handle);
		if (firstByte is null)
		{
			typeof(WindowsHelper).LogError()?.Error($"{nameof(PInvoke.GlobalLock)} failed: {GetErrorMessage()}");
			return null;
		}

		return Disposable.Create(() =>
		{
			if (!PInvoke.GlobalUnlock(handle) && Marshal.GetLastWin32Error() is var error and not (int)WIN32_ERROR.NO_ERROR)
			{
				typeof(WindowsHelper).LogError()?.Error($"{nameof(PInvoke.GlobalUnlock)} failed: {GetErrorMessage((uint)error)}");
			}
		});
	}
}
