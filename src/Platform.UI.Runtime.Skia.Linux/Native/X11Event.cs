using System.Runtime.InteropServices;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// The members of <c>XEvent</c> the head reads or writes. The union is 24 longs.
/// </summary>
[StructLayout(LayoutKind.Explicit, Size = 24 * 8)]
internal unsafe struct X11Event
{
	/// <summary><c>PropertyNotify</c>.</summary>
	internal const int PropertyNotify = 28;

	/// <summary><c>SelectionNotify</c>.</summary>
	internal const int SelectionNotify = 31;

	/// <summary><c>ClientMessage</c>.</summary>
	internal const int ClientMessage = 33;

	/// <summary>The kind of event.</summary>
	[FieldOffset(0)]
	internal int Type;

	/// <summary>The display.</summary>
	[FieldOffset(24)]
	internal IntPtr Display;

	/// <summary>The window; the requestor of a <see cref="SelectionNotify"/>.</summary>
	[FieldOffset(32)]
	internal nuint Window;

	/// <summary>The message of a <see cref="ClientMessage"/>.</summary>
	[FieldOffset(40)]
	internal nuint MessageType;

	/// <summary>The size of the items of a <see cref="ClientMessage"/>'s data, in bits.</summary>
	[FieldOffset(48)]
	internal int Format;

	/// <summary>The five items of a <see cref="ClientMessage"/>'s data.</summary>
	[FieldOffset(56)]
	internal fixed long Data[5];

	/// <summary>Reads an item of a <see cref="ClientMessage"/>'s data.</summary>
	/// <param name="index">Which: 0 to 4.</param>
	/// <returns>The item.</returns>
	internal readonly long GetData(int index) => Data[index];

	/// <summary>The property of a <see cref="PropertyNotify"/>.</summary>
	[FieldOffset(40)]
	internal nuint PropertyAtom;

	/// <summary>0 when the property of a <see cref="PropertyNotify"/> has a new value, 1 when it was deleted.</summary>
	[FieldOffset(56)]
	internal int PropertyState;

	/// <summary>The property a <see cref="SelectionNotify"/> put the data in; 0 when there is none.</summary>
	[FieldOffset(56)]
	internal nuint SelectionProperty;
}
