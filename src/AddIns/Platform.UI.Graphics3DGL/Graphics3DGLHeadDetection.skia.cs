using System;
#if !WINAPPSDK
using CodeBrix.Platform.Graphics;
#endif

namespace CodeBrix.Platform.UI.Graphics3DGL; //Was previously: Uno.WinUI.Graphics3DGL

/// <summary>
/// Decides whether the <b>off-screen</b> OpenGL context a CodeBrix.Platform head hands out is OpenGL ES (EGL) or
/// desktop OpenGL. This is the single place that decision lives.
/// </summary>
/// <remarks>
/// <para>
/// A native wrapper that declares its flavor (<see cref="INativeOpenGLWrapper.UsesGles"/>) is taken at its word. Only
/// when it does not is the head recognized, by scanning the loaded <c>CodeBrix.Platform.UI.Runtime.Skia.*</c>
/// head-runtime assembly, so this add-in never has to reference the head runtimes.
/// </para>
/// <para>
/// The mapping by head name:
/// <list type="bullet">
/// <item><description><c>Windows</c> (WGL) and <c>Linux</c> (GLX on X11): desktop OpenGL.</description></item>
/// <item><description><c>MacOS</c> (ANGLE), <c>Linux.FrameBuffer</c> and <c>Linux.FrameBuffer.Emulated</c> (EGL):
/// OpenGL ES.</description></item>
/// </list>
/// The name cannot settle two cases, so their wrappers must declare the flavor: the <c>Linux</c> head on Wayland, and
/// on X11 when it switches to EGL (both are OpenGL ES in the head whose assembly name says desktop OpenGL), and the
/// <c>PlayTest</c> head, whose context comes from a provider the test registered. An unrecognized host (a unit-test
/// host) is treated as desktop OpenGL.
/// </para>
/// </remarks>
internal static class Graphics3DGLHeadDetection
{
	// Every head's Program.cs loads exactly one of these runtime assemblies, so scanning the loaded
	// assemblies identifies the head without referencing any of them.
	private const string HeadAssemblyPrefix = "CodeBrix.Platform.UI.Runtime.Skia.";

	/// <summary>
	/// Whether the context <paramref name="wrapper"/> hands out is OpenGL ES (rather than desktop OpenGL): what the
	/// wrapper declares, or else what the running head implies.
	/// </summary>
	/// <param name="wrapper">The native wrapper of the context.</param>
	/// <returns><see langword="true"/> for an OpenGL ES context; otherwise <see langword="false"/>.</returns>
	public static bool UsesGles(INativeOpenGLWrapper wrapper) => wrapper.UsesGles ?? CurrentHeadUsesGles();

	/// <summary>Whether the running head, recognized by its runtime assembly, hands out OpenGL ES contexts.</summary>
	/// <returns><see langword="true"/> for the OpenGL ES heads; otherwise <see langword="false"/>.</returns>
	public static bool CurrentHeadUsesGles()
	{
		foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
		{
			if (TryClassifyUsesGles(assembly.GetName().Name, out var usesGles))
			{
				return usesGles;
			}
		}

		// No head runtime found (for example a unit-test host): desktop GL.
		return false;
	}

	/// <summary>
	/// Classifies a single assembly name. Returns <see langword="true"/> from the method when
	/// <paramref name="assemblyName"/> is a head runtime whose name settles the flavor, with
	/// <paramref name="usesGles"/> set to it; returns <see langword="false"/> otherwise.
	/// </summary>
	/// <param name="assemblyName">The assembly simple name to classify.</param>
	/// <param name="usesGles">On a recognized head, whether that head uses GLES.</param>
	/// <returns><see langword="true"/> when the name is a recognized head runtime; otherwise <see langword="false"/>.</returns>
	internal static bool TryClassifyUsesGles(string? assemblyName, out bool usesGles)
	{
		usesGles = false;
		if (assemblyName is null || !assemblyName.StartsWith(HeadAssemblyPrefix, StringComparison.Ordinal))
		{
			return false;
		}

		// Exact matches, NOT prefixes: "Linux" must not claim the frame buffer heads, and any future sibling
		// has to decide its flavor here deliberately.
		switch (assemblyName[HeadAssemblyPrefix.Length..])
		{
			// The Emulated frame buffer serves the same offscreen EGL/GLES context as the real one.
			case "MacOS":
			case "Linux.FrameBuffer":
			case "Linux.FrameBuffer.Emulated":
				usesGles = true;
				return true;

			case "Linux":
			case "Windows":
				return true;

			default:
				return false;
		}
	}
}
