using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Sdl3;
using Windows.UI.Core;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

internal sealed unsafe partial class SdlPointer
{
	// SDL has one cursor for the whole process. The system cursors live until SDL quits.
	private static readonly Dictionary<SDL_SystemCursor, nint> _systemCursors = new();

	private CoreCursor? _pointerCursor = new(CoreCursorType.Arrow, 0);

	/// <summary>The shape of the mouse pointer over this window. Null hides it.</summary>
	public CoreCursor PointerCursor
	{
		get => _pointerCursor!;
		set
		{
			_pointerCursor = value;

			// While the mouse is over another window its cursor counts; this one is applied when the mouse comes in.
			if (!_window.IsClosed && SDL_GetMouseFocus() == _window.Handle)
			{
				ApplyCursor();
			}
		}
	}

	/// <summary>The system cursor for a cursor type.</summary>
	/// <param name="type">The type.</param>
	/// <returns>The system cursor; the arrow for a type no system has.</returns>
	internal static SDL_SystemCursor ToSystemCursor(CoreCursorType type) => type switch
	{
		CoreCursorType.Cross => SDL_SystemCursor.SDL_SYSTEM_CURSOR_CROSSHAIR,
		CoreCursorType.Hand => SDL_SystemCursor.SDL_SYSTEM_CURSOR_POINTER,
		CoreCursorType.Help => SDL_SystemCursor.SDL_SYSTEM_CURSOR_HELP,
		CoreCursorType.IBeam => SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT,
		CoreCursorType.SizeAll => SDL_SystemCursor.SDL_SYSTEM_CURSOR_MOVE,
		CoreCursorType.SizeNortheastSouthwest => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NESW_RESIZE,
		CoreCursorType.SizeNorthSouth => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NS_RESIZE,
		CoreCursorType.SizeNorthwestSoutheast => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NWSE_RESIZE,
		CoreCursorType.SizeWestEast => SDL_SystemCursor.SDL_SYSTEM_CURSOR_EW_RESIZE,
		CoreCursorType.UniversalNo => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NOT_ALLOWED,
		CoreCursorType.UpArrow => SDL_SystemCursor.SDL_SYSTEM_CURSOR_N_RESIZE,
		CoreCursorType.Wait => SDL_SystemCursor.SDL_SYSTEM_CURSOR_WAIT,
		_ => SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT,
	};

	/// <summary>Forgets the cursors. Called when SDL is about to quit, which frees them.</summary>
	internal static void ReleaseCursors()
	{
		foreach (var cursor in _systemCursors.Values)
		{
			SDL_DestroyCursor((SDL_Cursor*)cursor);
		}

		_systemCursors.Clear();
	}

	private void ApplyCursor()
	{
		if (_pointerCursor is not { } cursor)
		{
			_ = SDL_HideCursor();
			return;
		}

		var shape = ToSystemCursor(cursor.Type);
		if (!_systemCursors.TryGetValue(shape, out var handle))
		{
			handle = (nint)SDL_CreateSystemCursor(shape);
			if (handle == 0)
			{
				this.LogWarn()?.Warn($"The system cursor {shape} is not available: {SDL_GetError()}");
				return;
			}

			_systemCursors[shape] = handle;
		}

		_ = SDL_SetCursor((SDL_Cursor*)handle);
		_ = SDL_ShowCursor();
	}
}
