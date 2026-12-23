using Windows.Foundation;
using Windows.UI.Input;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>Which of the pointer source's events to raise.</summary>
internal enum SdlPointerAction
{
	/// <summary><c>PointerEntered</c>.</summary>
	Entered,

	/// <summary><c>PointerPressed</c>.</summary>
	Pressed,

	/// <summary><c>PointerMoved</c>.</summary>
	Moved,

	/// <summary><c>PointerReleased</c>.</summary>
	Released,

	/// <summary><c>PointerExited</c>.</summary>
	Exited,

	/// <summary><c>PointerCancelled</c>.</summary>
	Cancelled,
}

/// <summary>
/// One framework pointer event made from an event of a finger or a pen.
/// </summary>
/// <param name="Action">The event.</param>
/// <param name="PointerId">The pointer.</param>
/// <param name="Position">Where it is, in effective pixels.</param>
/// <param name="IsInContact">Whether it touches the screen.</param>
/// <param name="Properties">Its other properties.</param>
internal readonly record struct SdlPointerStep(SdlPointerAction Action, uint PointerId, Point Position, bool IsInContact, PointerPointProperties Properties);
