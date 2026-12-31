using CodeBrix.Platform.UI.AudioPlay.Contracts;

namespace CodeBrix.Platform.UI.AudioPlay.Internal;

/// <summary>
/// The add-in's shared audio output service (<see cref="IAudioOutputPlatform"/>), resolved once for the process on
/// first use.
/// </summary>
internal static class AudioPlatform
{
	private static IAudioOutputPlatform? _output;

	/// <summary>The platform's shared audio output.</summary>
	internal static IAudioOutputPlatform Output => _output ??= PlatformContract.Resolve<IAudioOutputPlatform>();
}
