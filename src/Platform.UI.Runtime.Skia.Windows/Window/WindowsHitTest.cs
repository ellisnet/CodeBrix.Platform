using Microsoft.UI.Input;
using Windows.Graphics;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// Windows' names for the parts of a window (the HT values). Only those the head answers or asks about.
/// </summary>
internal enum WindowsHitTestKind
{
	/// <summary>No answer: the system decides.</summary>
	Nowhere = 0,

	/// <summary>The client area.</summary>
	Client = 1,

	/// <summary>The title bar, which moves the window.</summary>
	Caption = 2,

	/// <summary>The window menu's icon.</summary>
	SystemMenu = 3,

	/// <summary>A menu.</summary>
	Menu = 5,

	/// <summary>The minimise button.</summary>
	MinimizeButton = 8,

	/// <summary>The maximise button.</summary>
	MaximizeButton = 9,

	/// <summary>The left border.</summary>
	Left = 10,

	/// <summary>The right border.</summary>
	Right = 11,

	/// <summary>The top border.</summary>
	Top = 12,

	/// <summary>The top left corner.</summary>
	TopLeft = 13,

	/// <summary>The top right corner.</summary>
	TopRight = 14,

	/// <summary>The bottom border.</summary>
	Bottom = 15,

	/// <summary>The bottom left corner.</summary>
	BottomLeft = 16,

	/// <summary>The bottom right corner.</summary>
	BottomRight = 17,

	/// <summary>The close button.</summary>
	CloseButton = 20,

	/// <summary>The help button.</summary>
	HelpButton = 21,
}

/// <summary>
/// The measures of a window a hit test needs, in raw pixels of the screen.
/// </summary>
/// <param name="Window">The window's rectangle.</param>
/// <param name="ClientX">The left edge of the client area.</param>
/// <param name="ClientY">The top edge of the client area.</param>
/// <param name="ResizeBorder">The thickness of the border the user can drag.</param>
/// <param name="HasTitleBar">Whether the system draws the title bar.</param>
/// <param name="IsResizable">Whether the user can change the window's size.</param>
internal readonly record struct WindowsHitTestGeometry(
	RectInt32 Window,
	int ClientX,
	int ClientY,
	int ResizeBorder,
	bool HasTitleBar,
	bool IsResizable);

/// <summary>
/// Which part of a window a point belongs to when the application draws the title bar. Pure.
/// </summary>
internal static class WindowsHitTest
{
	/// <summary>Decides what is at a point.</summary>
	/// <param name="x">The point's horizontal position on the screen.</param>
	/// <param name="y">The point's vertical position on the screen.</param>
	/// <param name="geometry">The window.</param>
	/// <param name="regions">The regions the application gave to <c>InputNonClientPointerSource</c>, in raw pixels of the client area.</param>
	/// <returns>The part, or <see cref="WindowsHitTestKind.Nowhere"/> when the system should decide.</returns>
	internal static WindowsHitTestKind HitTest(int x, int y, in WindowsHitTestGeometry geometry, IReadOnlyDictionary<NonClientRegionKind, RectInt32[]> regions)
	{
		var window = geometry.Window;
		var right = window.X + window.Width;
		var bottom = window.Y + window.Height;

		// The top border wins over everything the application put there, or a window could not be made higher.
		var isTopBorder = geometry.IsResizable && y >= window.Y && y < window.Y + geometry.ResizeBorder;
		if (!isTopBorder)
		{
			// The caption last: buttons, and controls that want the pointer for themselves, lie on it.
			var isCaption = false;
			foreach (var (kind, rectangles) in regions)
			{
				foreach (var rectangle in rectangles)
				{
					if (!Contains(rectangle, x - geometry.ClientX, y - geometry.ClientY))
					{
						continue;
					}

					if (kind != NonClientRegionKind.Caption)
					{
						return OfRegion(kind);
					}

					isCaption = true;
				}
			}

			if (isCaption)
			{
				return WindowsHitTestKind.Caption;
			}
		}

		if (geometry.HasTitleBar || !geometry.IsResizable)
		{
			// The system knows its own frame best, and a window of fixed size has no borders to drag.
			return WindowsHitTestKind.Nowhere;
		}

		var isLeft = x >= window.X && x < window.X + geometry.ResizeBorder;
		var isRight = x < right && x >= right - geometry.ResizeBorder;
		if (isTopBorder)
		{
			return isLeft ? WindowsHitTestKind.TopLeft : isRight ? WindowsHitTestKind.TopRight : WindowsHitTestKind.Top;
		}

		if (y < bottom && y >= bottom - geometry.ResizeBorder)
		{
			return isLeft ? WindowsHitTestKind.BottomLeft : isRight ? WindowsHitTestKind.BottomRight : WindowsHitTestKind.Bottom;
		}

		return isLeft ? WindowsHitTestKind.Left : isRight ? WindowsHitTestKind.Right : WindowsHitTestKind.Nowhere;
	}

	/// <summary>Whether the application draws this part and must hear of the pointer over it.</summary>
	/// <param name="kind">The part.</param>
	/// <returns>True for the buttons and the icon.</returns>
	internal static bool IsButton(WindowsHitTestKind kind)
		=> kind is WindowsHitTestKind.MinimizeButton
			or WindowsHitTestKind.MaximizeButton
			or WindowsHitTestKind.CloseButton
			or WindowsHitTestKind.HelpButton
			or WindowsHitTestKind.Menu
			or WindowsHitTestKind.SystemMenu;

	private static bool Contains(RectInt32 rectangle, int x, int y)
		=> x >= rectangle.X && x < rectangle.X + rectangle.Width && y >= rectangle.Y && y < rectangle.Y + rectangle.Height;

	private static WindowsHitTestKind OfRegion(NonClientRegionKind kind) => kind switch
	{
		NonClientRegionKind.Close => WindowsHitTestKind.CloseButton,
		NonClientRegionKind.Maximize => WindowsHitTestKind.MaximizeButton,
		NonClientRegionKind.Minimize => WindowsHitTestKind.MinimizeButton,
		NonClientRegionKind.Icon => WindowsHitTestKind.SystemMenu,
		NonClientRegionKind.TopBorder => WindowsHitTestKind.Top,
		NonClientRegionKind.LeftBorder => WindowsHitTestKind.Left,
		NonClientRegionKind.BottomBorder => WindowsHitTestKind.Bottom,
		NonClientRegionKind.RightBorder => WindowsHitTestKind.Right,
		_ => WindowsHitTestKind.Client,
	};
}
