using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeBrix.Platform.Extensions.Disposables;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Graphics.OpenGL;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// An OpenGL context for elements that draw off-screen and copy the result (<c>GLCanvasElement</c>).
/// </summary>
/// <remarks>
/// Each context has a window of its own that nobody sees. A context needs a window with a pixel format, and the
/// application's window cannot be it: it belongs to the head's renderer, and some OpenGL implementations (the one Windows
/// on ARM maps to Direct3D 12) refuse a window whose format is not theirs to set.
/// </remarks>
internal sealed unsafe class WindowsNativeOpenGLWrapper : INativeOpenGLWrapper
{
	private static readonly Lazy<ushort> _windowClass = new(() => WindowsHelper.RegisterWindowClass("CodeBrixPlatformOffscreenGLWindow", &WindowProcedure));

	private static readonly Lazy<nint> _openGL = new(() =>
	{
		if (NativeLibrary.TryLoad("opengl32.dll", typeof(WindowsNativeOpenGLWrapper).Assembly, DllImportSearchPath.System32, out var handle))
		{
			return handle;
		}

		typeof(WindowsNativeOpenGLWrapper).LogError()?.Error("opengl32.dll was not loaded successfully.");
		return 0;
	});

	private readonly HWND _hwnd;
	private readonly HDC _hdc;
	private readonly HGLRC _context;

	/// <summary>Creates the context. On the UI thread, which must also dispose it.</summary>
	/// <exception cref="InvalidOperationException">OpenGL is not available. The caller falls back to drawing without it.</exception>
	internal WindowsNativeOpenGLWrapper()
	{
		// A real top-level window: a message-only window has no device context OpenGL accepts.
		_hwnd = WindowsHelper.CreateHiddenWindow(_windowClass.Value, HWND.Null, 8);
		try
		{
			_hdc = PInvoke.GetDC(_hwnd);
			if (_hdc.IsNull)
			{
				throw new InvalidOperationException($"{nameof(PInvoke.GetDC)} failed: {WindowsHelper.GetErrorMessage()}");
			}

			_context = CreateContext(_hdc);
		}
		catch
		{
			if (!_hdc.IsNull)
			{
				_ = PInvoke.ReleaseDC(_hwnd, _hdc);
			}

			_ = PInvoke.DestroyWindow(_hwnd);
			throw;
		}
	}

	/// <inheritdoc />
	public bool? UsesGles => false;

	/// <inheritdoc />
	public bool TryGetProcAddress(string proc, out nint addr)
	{
		// The functions of OpenGL 1.1 are exports of the library; the driver knows the others.
		if (_openGL.Value != 0 && NativeLibrary.TryGetExport(_openGL.Value, proc, out addr))
		{
			return true;
		}

		addr = PInvoke.wglGetProcAddress(proc);
		return addr != 0;
	}

	/// <inheritdoc />
	public nint GetProcAddress(string proc)
		=> TryGetProcAddress(proc, out var address) ? address : throw new InvalidOperationException($"No function was found with the name {proc}.");

	/// <inheritdoc />
	public IDisposable MakeCurrent()
	{
		var previousContext = PInvoke.wglGetCurrentContext();
		var previousDc = PInvoke.wglGetCurrentDC();
		MakeCurrent(_hdc, _context);

		return Disposable.Create(() =>
		{
			if (!previousDc.IsNull && !previousContext.IsNull)
			{
				MakeCurrent(previousDc, previousContext);
			}
		});
	}

	/// <inheritdoc />
	public void Dispose()
	{
		if (!PInvoke.wglDeleteContext(_context))
		{
			this.LogError()?.Error($"{nameof(PInvoke.wglDeleteContext)} failed: {WindowsHelper.GetErrorMessage()}");
		}

		if (PInvoke.ReleaseDC(_hwnd, _hdc) != 1)
		{
			this.LogError()?.Error($"{nameof(PInvoke.ReleaseDC)} failed: {WindowsHelper.GetErrorMessage()}");
		}

		if (!PInvoke.DestroyWindow(_hwnd))
		{
			this.LogError()?.Error($"{nameof(PInvoke.DestroyWindow)} failed for the OpenGL window: {WindowsHelper.GetErrorMessage()}");
		}
	}

	private static HGLRC CreateContext(HDC hdc)
	{
		var format = new PIXELFORMATDESCRIPTOR
		{
			nSize = (ushort)sizeof(PIXELFORMATDESCRIPTOR),
			nVersion = 1,
			dwFlags = PFD_FLAGS.PFD_DRAW_TO_WINDOW | PFD_FLAGS.PFD_SUPPORT_OPENGL | PFD_FLAGS.PFD_DOUBLEBUFFER,
			iPixelType = PFD_PIXEL_TYPE.PFD_TYPE_RGBA,
			cColorBits = 32,
			cRedBits = 8,
			cGreenBits = 8,
			cBlueBits = 8,
			cAlphaBits = 8,
			cDepthBits = 16,
			cStencilBits = 1, // Anything above 0 gives what there is, which is 8.
			iLayerType = PFD_LAYER_TYPE.PFD_MAIN_PLANE,
		};

		var index = PInvoke.ChoosePixelFormat(hdc, in format);
		if (index == 0)
		{
			throw new InvalidOperationException($"{nameof(PInvoke.ChoosePixelFormat)} failed: {WindowsHelper.GetErrorMessage()}");
		}

		if (!PInvoke.SetPixelFormat(hdc, index, in format))
		{
			throw new InvalidOperationException($"{nameof(PInvoke.SetPixelFormat)} failed: {WindowsHelper.GetErrorMessage()}");
		}

		var context = PInvoke.wglCreateContext(hdc);
		return !context.IsNull
			? context
			: throw new InvalidOperationException($"{nameof(PInvoke.wglCreateContext)} failed: {WindowsHelper.GetErrorMessage()}");
	}

	private static void MakeCurrent(HDC hdc, HGLRC context)
	{
		if (!PInvoke.wglMakeCurrent(hdc, context))
		{
			typeof(WindowsNativeOpenGLWrapper).LogError()?.Error($"{nameof(PInvoke.wglMakeCurrent)} failed: {WindowsHelper.GetErrorMessage()}");
		}
	}

	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
	private static LRESULT WindowProcedure(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
		=> PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
}
