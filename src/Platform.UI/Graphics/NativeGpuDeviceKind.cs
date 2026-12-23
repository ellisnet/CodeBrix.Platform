#nullable enable

namespace CodeBrix.Platform.Graphics;

/// <summary>
/// The graphics API of a native GPU device a head exposes to add-ins.
/// </summary>
/// <remarks>
/// This lives in a platform-agnostic (non-<c>.skia</c>) source file and names no Skia type, so it is
/// present in the Core assembly every consumer compiles against (the same split as <see cref="SkiaGpuBackend"/>).
/// </remarks>
public enum NativeGpuDeviceKind
{
	/// <summary>A Vulkan device.</summary>
	Vulkan,

	/// <summary>An Apple Metal device.</summary>
	Metal,
}
