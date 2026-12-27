using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Sdl3;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Asks Windows for its 1 ms timer while something moves, and gives it back soon after. Pure, apart from the action it is
/// given: times come from the caller.
/// </summary>
/// <remarks>
/// CodeBrix.Sdl3 leaves that timer off, to save battery. Without it Windows wakes a waiting thread only about every
/// 15.6 ms: too coarse for <see cref="SdlFrameTimer"/>, and for the .NET timers that drive an application's own animations.
/// "Something moves" means that frames follow each other quickly, whatever asks for them; a blinking caret does not count.
/// </remarks>
/// <param name="setFine">Turns the 1 ms timer on or off, or null when it is not this class's to change.</param>
internal sealed class SdlTimerResolution(Action<bool>? setFine)
{
	/// <summary>Two frames at most this far apart belong to one motion.</summary>
	internal const ulong MotionNs = 100_000_000;

	/// <summary>The timer is given back when nothing has moved for this long.</summary>
	internal const ulong IdleNs = 1_000_000_000;

	private ulong? _lastFrameNs;
	private ulong _lastMotionNs;

	/// <summary>Whether the 1 ms timer is on because of this class.</summary>
	internal bool IsFine { get; private set; }

	/// <summary>Creates the one for this process.</summary>
	/// <returns>One that does nothing on other systems, and when the application asked for the timer itself.</returns>
	internal static SdlTimerResolution Create()
		=> new(OperatingSystem.IsWindows() && SDL_GetHint(SDL_HINT_TIMER_RESOLUTION) == "0" ? SetHint : null);

	/// <summary>Records that a window showed a frame.</summary>
	/// <param name="nowNs">The current time.</param>
	internal void OnFrame(ulong nowNs)
	{
		if (setFine is null)
		{
			return;
		}

		if (_lastFrameNs is { } last && nowNs <= last + MotionNs)
		{
			_lastMotionNs = nowNs;
			if (!IsFine)
			{
				IsFine = true;
				setFine(true);
			}
		}

		_lastFrameNs = nowNs;
	}

	/// <summary>Gives the timer back when it is time to.</summary>
	/// <param name="nowNs">The current time.</param>
	/// <returns>When to come back, or null for "not until the next frame".</returns>
	internal ulong? Relax(ulong nowNs)
	{
		if (!IsFine)
		{
			return null;
		}

		var dueNs = _lastMotionNs + IdleNs;
		if (nowNs < dueNs)
		{
			return dueNs;
		}

		IsFine = false;
		setFine!(false);
		return null;
	}

	private static void SetHint(bool isFine)
	{
		if (!SDL_SetHint(SDL_HINT_TIMER_RESOLUTION, isFine ? "1"u8 : "0"u8))
		{
			typeof(SdlTimerResolution).LogDebug()?.Debug($"The timer resolution stays as it is: {SDL_GetError()}");
		}
	}
}
