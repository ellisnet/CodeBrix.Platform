using CodeBrix.Platform.Extensions.Disposables;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Graphics;
using CodeBrix.Platform.UI.Helpers;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// An off-screen OpenGL ES context, through EGL. It draws into framebuffer objects, never into a window. Always used on
/// Wayland, and on X11 where the desktop OpenGL is too old.
/// </summary>
internal sealed class EglOpenGLWrapper : INativeOpenGLWrapper
{
	private const int EglPlatformWayland = 0x31D8;

	private IntPtr _display;
	private IntPtr _context;
	private IntPtr _surface;

	private EglOpenGLWrapper(IntPtr eglDisplay, bool preferSurfaceless)
	{
		if (eglDisplay == IntPtr.Zero)
		{
			throw new InvalidOperationException($"EGL has no display for this window: {EglHelper.EglGetError()}");
		}

		_display = eglDisplay;
		(_surface, _context, var major, var minor, _, _) = EglHelper.InitializeGles2Context(eglDisplay, preferSurfaceless: preferSurfaceless);
		this.LogInfo()?.Info($"Created an OpenGL ES context with EGL {major}.{minor}.");
	}

	/// <summary>Creates a context for a window on Wayland.</summary>
	/// <param name="display">SDL's <c>wl_display</c>.</param>
	/// <returns>The context.</returns>
	internal static EglOpenGLWrapper CreateForWayland(IntPtr display)
		=> new(EglHelper.EglGetPlatformDisplay(EglPlatformWayland, display, null), preferSurfaceless: false);

	/// <summary>Creates a context for a window on X11.</summary>
	/// <param name="display">SDL's X display.</param>
	/// <returns>The context.</returns>
	internal static EglOpenGLWrapper CreateForX11(IntPtr display)
	{
		using var trap = new X11ErrorTrap(display);

		// Without a surface: Mesa turns the pbuffer it would need into a pixmap of size 0, an X protocol error.
		var wrapper = new EglOpenGLWrapper(EglHelper.EglGetDisplay(display), preferSurfaceless: true);
		if (trap.Check())
		{
			wrapper.Dispose();
			throw new InvalidOperationException("EGL caused an X protocol error.");
		}

		return wrapper;
	}

	/// <inheritdoc />
	public bool? UsesGles => true;

	/// <inheritdoc />
	public IntPtr GetProcAddress(string proc)
		=> TryGetProcAddress(proc, out var address)
			? address
			: throw new InvalidOperationException($"EGL has no function '{proc}'.");

	/// <inheritdoc />
	public bool TryGetProcAddress(string proc, out IntPtr addr)
	{
		addr = EglHelper.EglGetProcAddress(proc);
		return addr != IntPtr.Zero;
	}

	/// <inheritdoc />
	public IDisposable MakeCurrent()
	{
		// Copies, because the context may be gone when the previous one comes back.
		var ownDisplay = _display;
		var context = EglHelper.EglGetCurrentContext();
		var display = EglHelper.EglGetCurrentDisplay();
		var readSurface = EglHelper.EglGetCurrentSurface(EglHelper.EGL_READ);
		var drawSurface = EglHelper.EglGetCurrentSurface(EglHelper.EGL_DRAW);
		Check(EglHelper.EglMakeCurrent(ownDisplay, _surface, _surface, _context));

		// "No display" cannot be made current again; what is meant is to let go of ours.
		return Disposable.Create(() => Check(display == IntPtr.Zero
			? EglHelper.EglMakeCurrent(ownDisplay, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)
			: EglHelper.EglMakeCurrent(display, drawSurface, readSurface, context)));
	}

	// The display stays initialised: everybody in the process who uses EGL on it shares it.
	/// <inheritdoc />
	public void Dispose()
	{
		if (_display != IntPtr.Zero && _surface != IntPtr.Zero)
		{
			_ = EglHelper.EglDestroySurface(_display, _surface);
		}

		if (_display != IntPtr.Zero && _context != IntPtr.Zero)
		{
			_ = EglHelper.EglDestroyContext(_display, _context);
		}

		_display = _surface = _context = IntPtr.Zero;
	}

	private void Check(bool succeeded)
	{
		if (!succeeded)
		{
			this.LogError()?.Error($"eglMakeCurrent failed: {EglHelper.EglGetError()}");
		}
	}
}
