namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Which video driver SDL is asked to start, and the words that explain the choice when it cannot.
/// </summary>
/// <param name="Hint">
/// The value for SDL's video-driver hint (one driver, or several in the order to try), or <see langword="null"/> when
/// the user named one in the environment and SDL reads it itself.
/// </param>
/// <param name="Reason">Why this driver, as the end of the sentence "It was chosen because ...".</param>
/// <param name="Advice">What the user can do when the driver does not start.</param>
internal readonly record struct SdlVideoDriverChoice(string? Hint, string Reason, string Advice);
