namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// A window's size limits in SDL window coordinates; 0 means "no limit".
/// </summary>
/// <param name="MinWidth">The smallest width.</param>
/// <param name="MinHeight">The smallest height.</param>
/// <param name="MaxWidth">The largest width.</param>
/// <param name="MaxHeight">The largest height.</param>
internal readonly record struct SdlSizeLimits(int MinWidth, int MinHeight, int MaxWidth, int MaxHeight)
{
	/// <summary>
	/// Makes the limits valid for every windowing system: no negative value, and a maximum that is set is never below the
	/// minimum on the same axis (SDL refuses such a pair, and Wayland ends the connection over it).
	/// </summary>
	/// <returns>The limits to send.</returns>
	internal SdlSizeLimits Normalize()
	{
		var minWidth = Math.Max(0, MinWidth);
		var minHeight = Math.Max(0, MinHeight);
		var maxWidth = Math.Max(0, MaxWidth);
		var maxHeight = Math.Max(0, MaxHeight);

		return new(
			minWidth,
			minHeight,
			maxWidth > 0 ? Math.Max(maxWidth, minWidth) : 0,
			maxHeight > 0 ? Math.Max(maxHeight, minHeight) : 0);
	}
}
