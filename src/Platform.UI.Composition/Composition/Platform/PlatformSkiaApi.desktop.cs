using System;
using System.Reflection;
using System.Runtime.InteropServices;
using CodeBrix.GraphicsCore.WebGpu.Native;

namespace CodeBrix.GraphicsCore.Skia;

/// <summary>
/// The few Skia C functions the compositor calls directly, on raw handles, once per visual and frame: going through
/// the managed wrappers would create (and finalize) an object for each recorded picture. They are exports of the same
/// native library the managed drawing API uses, where every C function carries the <c>codebrix_</c> prefix.
/// </summary>
internal static class CodeBrixSkiaApi
{
	private const string SKIA = GraphicsCoreNativeLibraries.SkiaLibraryName;

	internal static void Initialize()
	{
		NativeLibrary.SetDllImportResolver(typeof(CodeBrixSkiaApi).Assembly, DllImportResolver);
	}

	private static IntPtr DllImportResolver(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
		=> libraryName == SKIA ? ResolveSkiaLibrary() : IntPtr.Zero; // zero: the runtime's own search

	/// <summary>
	/// Returns the handle of the native library the managed drawing API uses, so that there is never a second copy in the
	/// process. The drawing library also finds its natives in folders the runtime does not search by itself
	/// (runtimes/&lt;rid&gt;/native beside the application).
	/// </summary>
	/// <returns>The handle, or zero when the library cannot be found.</returns>
	internal static IntPtr ResolveSkiaLibrary()
	{
		// One loader serves drawing and WebGPU, and this makes it run if nothing has used either yet. The answer itself
		// is not used: it is also false when only the text-shaping library is missing.
		_ = GraphicsCoreNativeLibraries.IsAvailable;

		if (CodeBrixWebGpuNative.LoadedPath is { Length: > 0 } loadedPath && NativeLibrary.TryLoad(loadedPath, out var handle))
		{
			return handle;
		}

		// The loader found the library through the operating system's search, and LoadedPath is then a description, not a
		// file: the same search gives the same library.
		return NativeLibrary.TryLoad(SKIA, typeof(GraphicsCoreNativeLibraries).Assembly, null, out handle) ? handle : IntPtr.Zero;
	}

	[DllImport(SKIA, EntryPoint = "codebrix_sk_canvas_draw_picture", CallingConvention = CallingConvention.Cdecl)]
	internal static extern unsafe void sk_canvas_draw_picture(IntPtr canvas, IntPtr picture, GfxMatrix* matrix, IntPtr paint);

	[DllImport(SKIA, EntryPoint = "codebrix_sk_canvas_draw_text_blob", CallingConvention = CallingConvention.Cdecl)]
	internal static extern void sk_canvas_draw_text_blob(IntPtr canvas, IntPtr textBlob, float x, float y, IntPtr paint);

	[DllImport(SKIA, EntryPoint = "codebrix_sk_canvas_set_matrix", CallingConvention = CallingConvention.Cdecl)]
	internal static extern unsafe void sk_canvas_set_matrix(IntPtr canvas, GfxMatrix44* matrix);

	[DllImport(SKIA, EntryPoint = "codebrix_sk_picture_recorder_end_recording", CallingConvention = CallingConvention.Cdecl)]
	internal static extern IntPtr sk_picture_recorder_end_recording(IntPtr recorder);

	[DllImport(SKIA, EntryPoint = "codebrix_sk_refcnt_safe_unref", CallingConvention = CallingConvention.Cdecl)]
	internal static extern void sk_refcnt_safe_unref(IntPtr refcnt);

	[DllImport(SKIA, EntryPoint = "codebrix_sk_rrect_set_rect_radii", CallingConvention = CallingConvention.Cdecl)]
	internal static extern unsafe void sk_rrect_set_rect_radii(IntPtr rrect, GfxRect* rect, GfxPoint* radii);

	[DllImport(SKIA, EntryPoint = "codebrix_sk_textblob_builder_alloc_run_pos", CallingConvention = CallingConvention.Cdecl)]
	internal static extern unsafe void sk_textblob_builder_alloc_run_pos(IntPtr builder, IntPtr font, int count, GfxRect* bounds, CodeBrixGfxRunBufferInternal* runbuffer);

	[DllImport(SKIA, EntryPoint = "codebrix_sk_textblob_builder_make", CallingConvention = CallingConvention.Cdecl)]
	internal static extern IntPtr sk_textblob_builder_make(IntPtr builder);

	[DllImport(SKIA, EntryPoint = "codebrix_sk_textblob_unref", CallingConvention = CallingConvention.Cdecl)]
	internal static extern void sk_textblob_unref(IntPtr textBlob);
}
