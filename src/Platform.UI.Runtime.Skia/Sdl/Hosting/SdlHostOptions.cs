namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// What the application's host-builder chain asked of an SDL head. Filled by the head's builder, read by
/// <see cref="SdlHost"/>.
/// </summary>
internal sealed class SdlHostOptions
{
	/// <summary>
	/// The frame rate the application asked for (the builder's <c>RenderFrameRate</c>), or <see langword="null"/> to
	/// follow the display.
	/// </summary>
	internal int? RenderFrameRate { get; set; }
}
