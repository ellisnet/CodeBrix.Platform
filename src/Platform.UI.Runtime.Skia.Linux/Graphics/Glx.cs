using System.Runtime.InteropServices;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// The GLX calls <see cref="GlxOpenGLWrapper"/> needs.
/// </summary>
internal static unsafe partial class Glx
{
	internal const int DrawableType = 0x8010;
	internal const int PbufferBit = 0x0004;
	internal const int RedSize = 8;
	internal const int GreenSize = 9;
	internal const int BlueSize = 10;
	internal const int AlphaSize = 11;
	internal const int DepthSize = 12;
	internal const int StencilSize = 13;
	internal const int RgbaType = 0x8014;
	internal const int ContextMajorVersion = 0x2091;
	internal const int ContextMinorVersion = 0x2092;
	internal const int ContextProfileMask = 0x9126;
	internal const int ContextCompatibilityProfileBit = 0x0002;

	private const string LibraryName = "libGL.so.1";

	/// <summary>The part of <c>XVisualInfo</c> up to the depth.</summary>
	[StructLayout(LayoutKind.Sequential)]
	internal struct VisualInfo
	{
		internal nint Visual;
		internal nuint VisualId;
		internal int Screen;
		internal int Depth;
	}

	[LibraryImport(LibraryName)]
	internal static partial IntPtr* glXChooseFBConfig(IntPtr display, int screen, ReadOnlySpan<int> attributes, out int count);

	[LibraryImport(LibraryName)]
	internal static partial VisualInfo* glXGetVisualFromFBConfig(IntPtr display, IntPtr config);

	[LibraryImport(LibraryName)]
	internal static partial IntPtr glXCreateContextAttribsARB(IntPtr display, IntPtr config, IntPtr shareList, int direct, ReadOnlySpan<int> attributes);

	[LibraryImport(LibraryName)]
	internal static partial IntPtr glXCreateNewContext(IntPtr display, IntPtr config, int renderType, IntPtr shareList, int direct);

	[LibraryImport(LibraryName)]
	internal static partial void glXDestroyContext(IntPtr display, IntPtr context);

	[LibraryImport(LibraryName)]
	internal static partial IntPtr glXCreatePbuffer(IntPtr display, IntPtr config, ReadOnlySpan<int> attributes);

	[LibraryImport(LibraryName)]
	internal static partial void glXDestroyPbuffer(IntPtr display, IntPtr pbuffer);

	[LibraryImport(LibraryName)]
	internal static partial int glXMakeCurrent(IntPtr display, IntPtr drawable, IntPtr context);

	[LibraryImport(LibraryName)]
	internal static partial IntPtr glXGetCurrentContext();

	[LibraryImport(LibraryName)]
	internal static partial IntPtr glXGetCurrentDrawable();

	[LibraryImport(LibraryName, StringMarshalling = StringMarshalling.Utf8)]
	internal static partial IntPtr glXGetProcAddress(string name);
}
