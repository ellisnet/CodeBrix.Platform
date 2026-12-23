#nullable enable

namespace CodeBrix.Platform.Graphics; //Was previously: Uno.Graphics

/// <summary>
/// The graphics API behind a Skia GPU context that an add-in hands to an application; informational only.
/// </summary>
/// <remarks>
/// This lives in a platform-agnostic (non-<c>.skia</c>) source file and names no Skia type, so it is
/// present in the Core assembly every consumer compiles against.
/// </remarks>
public enum SkiaGpuBackend
{
	/// <summary>OpenGL / OpenGL ES, via an off-screen native GL context.</summary>
	OpenGL,

	/// <summary>Apple Metal (macOS).</summary>
	Metal,
}
