using System.Globalization;
using System.Runtime.InteropServices;
using CodeBrix.Platform.Extensions.Disposables;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.Graphics;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// An off-screen desktop OpenGL context on X11, through GLX. It draws into framebuffer objects, never into a window.
/// </summary>
internal sealed unsafe class GlxOpenGLWrapper : INativeOpenGLWrapper
{
	// What "#version 330 core" shaders need. The version of the shading language decides, not GL_VERSION: Mesa's driver for
	// the Raspberry Pi says OpenGL 3.1, which looks good enough, and then compiles no such shader.
	private const double RequiredGlslVersion = 3.30;

	private const int GlShadingLanguageVersion = 0x8B8C;

	private IntPtr _display;
	private IntPtr _context;
	private IntPtr _pbuffer;

	/// <summary>Creates the context.</summary>
	/// <param name="display">SDL's X display.</param>
	internal GlxOpenGLWrapper(IntPtr display)
	{
		_display = display;

		var config = ChooseConfig(display);
		_context = CreateContext(display, config, out var isLegacy);
		if (_context == IntPtr.Zero)
		{
			throw new InvalidOperationException("GLX could not create an OpenGL context.");
		}

		_pbuffer = Glx.glXCreatePbuffer(display, config, [0]);
		if (_pbuffer == IntPtr.Zero)
		{
			Dispose();
			throw new InvalidOperationException("glXCreatePbuffer failed.");
		}

		// A driver that gave the version asked for needs no question.
		if (isLegacy && QueryGlslVersion() is { } version && version < RequiredGlslVersion)
		{
			LacksModernShaders = true;
			this.LogInfo()?.Info(string.Create(CultureInfo.InvariantCulture, $"The GLX context has version {version:0.00} of the shading language, too old for shaders that ask for {RequiredGlslVersion:0.00}."));
		}
	}

	/// <summary>
	/// Whether the driver is known to compile no modern desktop shader. The Raspberry Pi's driver is like that, and has a
	/// good OpenGL ES.
	/// </summary>
	internal bool LacksModernShaders { get; }

	/// <inheritdoc />
	public bool? UsesGles => false;

	/// <inheritdoc />
	public IntPtr GetProcAddress(string proc)
		// glXGetProcAddress never says no. It returns a stub for any name, also for EGL functions a GLX context cannot do;
		// calling one crashes the process.
		=> proc.StartsWith("egl", StringComparison.Ordinal) ? IntPtr.Zero : Glx.glXGetProcAddress(proc);

	/// <inheritdoc />
	public bool TryGetProcAddress(string proc, out IntPtr addr)
	{
		addr = GetProcAddress(proc);
		return addr != IntPtr.Zero;
	}

	/// <inheritdoc />
	public IDisposable MakeCurrent()
	{
		var display = _display;
		var context = Glx.glXGetCurrentContext();
		var drawable = Glx.glXGetCurrentDrawable();
		if (Glx.glXMakeCurrent(display, _pbuffer, _context) == 0)
		{
			this.LogError()?.Error("glXMakeCurrent failed.");
		}

		return Disposable.Create(() => _ = Glx.glXMakeCurrent(display, drawable, context));
	}

	/// <inheritdoc />
	public void Dispose()
	{
		if (_display == IntPtr.Zero)
		{
			return;
		}

		if (_pbuffer != IntPtr.Zero)
		{
			Glx.glXDestroyPbuffer(_display, _pbuffer);
		}

		if (_context != IntPtr.Zero)
		{
			Glx.glXDestroyContext(_display, _context);
		}

		_display = _pbuffer = _context = IntPtr.Zero;
	}

	/// <summary>Reads the number in front of <c>GL_SHADING_LANGUAGE_VERSION</c>, "3.30 NVIDIA via Cg compiler" for one.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The version, 3.3 and 3.30 alike as 3.30; null when there is no number.</returns>
	internal static double? ParseGlslVersion(string? text)
	{
		var parts = text?.Trim().Split(' ')[0].Split('.');
		return parts is { Length: >= 2 }
			&& int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
			&& int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
				? major + (minor < 10 ? minor / 10.0 : minor / 100.0)
				: null;
	}

	private static IntPtr ChooseConfig(IntPtr display)
	{
		ReadOnlySpan<int> attributes =
		[
			Glx.DrawableType, Glx.PbufferBit,
			Glx.RedSize, 8,
			Glx.GreenSize, 8,
			Glx.BlueSize, 8,
			Glx.AlphaSize, 8,
			Glx.DepthSize, 8,
			Glx.StencilSize, 8,
			0,
		];

		var configs = Glx.glXChooseFBConfig(display, Xlib.XDefaultScreen(display), attributes, out var count);
		if (configs is null)
		{
			throw new InvalidOperationException("GLX has no frame buffer configuration for an off-screen context.");
		}

		try
		{
			for (var i = 0; i < count; i++)
			{
				var visual = Glx.glXGetVisualFromFBConfig(display, configs[i]);
				var depth = visual is null ? 0 : visual->Depth;
				_ = visual is null ? 0 : Xlib.XFree(visual);
				if (depth == 32)
				{
					return configs[i];
				}
			}
		}
		finally
		{
			_ = Xlib.XFree(configs);
		}

		throw new InvalidOperationException("GLX has no 32-bit frame buffer configuration.");
	}

	// Without a version drivers give what they like: Mesa's software driver as little as OpenGL 1.4. So ask for 3.3, with
	// the old functions still there (compatibility), as good drivers do anyway.
	private static IntPtr CreateContext(IntPtr display, IntPtr config, out bool isLegacy)
	{
		ReadOnlySpan<int> attributes =
		[
			Glx.ContextMajorVersion, 3,
			Glx.ContextMinorVersion, 3,
			Glx.ContextProfileMask, Glx.ContextCompatibilityProfileBit,
			0,
		];

		isLegacy = false;
		using (var trap = new X11ErrorTrap(display))
		{
			try
			{
				var context = Glx.glXCreateContextAttribsARB(display, config, IntPtr.Zero, 1, attributes);
				if (!trap.Check())
				{
					if (context != IntPtr.Zero)
					{
						return context;
					}
				}
				else if (context != IntPtr.Zero)
				{
					Glx.glXDestroyContext(display, context);
				}
			}
			catch (EntryPointNotFoundException)
			{
				// This GLX is older than that function.
			}
		}

		isLegacy = true;
		return Glx.glXCreateNewContext(display, config, Glx.RgbaType, IntPtr.Zero, 1);
	}

	// Null when it cannot be told: then the context is taken as good.
	private double? QueryGlslVersion()
	{
		using var current = MakeCurrent();
		var getString = (delegate* unmanaged[Cdecl]<int, byte*>)Glx.glXGetProcAddress("glGetString");
		return getString is null ? null : ParseGlslVersion(Marshal.PtrToStringUTF8((nint)getString(GlShadingLanguageVersion)));
	}
}
