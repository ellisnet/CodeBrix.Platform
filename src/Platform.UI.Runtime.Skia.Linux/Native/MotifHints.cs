namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// The <c>_MOTIF_WM_HINTS</c> property of an X11 window: which functions (resize, minimise, maximise) and decorations
/// the window manager offers. No standard describes it, but every window manager reads it. Pure arithmetic; the property
/// itself is read and written by <see cref="X11WindowHints"/>.
/// </summary>
/// <param name="Flags">Which of the other members count.</param>
/// <param name="Functions">The functions.</param>
/// <param name="Decorations">The decorations.</param>
/// <param name="InputMode">Not used here; kept as it is.</param>
/// <param name="Status">Not used here; kept as it is.</param>
internal readonly record struct MotifHints(nint Flags, nint Functions, nint Decorations, nint InputMode, nint Status)
{
	/// <summary>The number of members of the property.</summary>
	internal const int Length = 5;

	/// <summary>The function "minimise".</summary>
	internal const nint FunctionMinimize = 1 << 3;

	/// <summary>The function "maximise".</summary>
	internal const nint FunctionMaximize = 1 << 4;

	/// <summary>The decoration "title bar".</summary>
	internal const nint DecorationTitle = 1 << 3;

	private const nint FlagFunctions = 1 << 0;
	private const nint FlagDecorations = 1 << 1;

	// In both members the first bit means "all": with it set, the other bits take things away instead of adding them.
	private const nint All = 1 << 0;
	private const nint EveryFunction = (1 << 1) | (1 << 2) | FunctionMinimize | FunctionMaximize | (1 << 5);

	// Without "border": it only makes window managers show the title bar although "title" is off.
	private const nint EveryDecoration = (1 << 2) | DecorationTitle | (1 << 4) | (1 << 5) | (1 << 6);

	/// <summary>Switches one function on or off and leaves the others as they are.</summary>
	/// <param name="function">The function.</param>
	/// <param name="enabled">Whether the window manager offers it.</param>
	/// <returns>The new hints; equal to the old ones when nothing has to change.</returns>
	internal MotifHints WithFunction(nint function, bool enabled)
	{
		// A property that says nothing about functions, or a missing one, means all of them.
		var isRestricted = (Flags & FlagFunctions) != 0 && (Functions & All) == 0;
		if (!isRestricted && enabled)
		{
			return this;
		}

		var functions = isRestricted ? Functions : EveryFunction;
		return this with
		{
			Flags = Flags | FlagFunctions,
			Functions = enabled ? functions | function : functions & ~function,
		};
	}

	/// <summary>Switches one decoration on or off and leaves the others as they are.</summary>
	/// <param name="decoration">The decoration.</param>
	/// <param name="shown">Whether the window manager draws it.</param>
	/// <returns>The new hints; equal to the old ones when nothing has to change.</returns>
	internal MotifHints WithDecoration(nint decoration, bool shown)
	{
		var isRestricted = (Flags & FlagDecorations) != 0 && (Decorations & All) == 0;
		if (!isRestricted && shown)
		{
			return this;
		}

		var decorations = isRestricted ? Decorations : EveryDecoration;
		return this with
		{
			Flags = Flags | FlagDecorations,
			Decorations = shown ? decorations | decoration : decorations & ~decoration,
		};
	}
}
