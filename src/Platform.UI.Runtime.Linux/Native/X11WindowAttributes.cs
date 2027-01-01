using System.Runtime.InteropServices;

namespace CodeBrix.Platform.UI.Runtime.Linux;

/// <summary>
/// The member of <c>XWindowAttributes</c> the head reads.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 17 * 8)]
internal struct X11WindowAttributes
{
	/// <summary><c>IsUnmapped</c>.</summary>
	internal const int IsUnmapped = 0;

	/// <summary><see cref="IsUnmapped"/>, or one of two values for a mapped window: seen or not seen on the screen.</summary>
	[FieldOffset(92)]
	internal int MapState;
}
