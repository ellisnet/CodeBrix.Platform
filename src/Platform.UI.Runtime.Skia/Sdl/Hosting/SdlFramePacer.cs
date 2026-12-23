namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Decides when a window may be drawn again: at most once per frame period, at an even rhythm while it animates, and
/// at once after a pause. Pure arithmetic on nanoseconds.
/// </summary>
internal struct SdlFramePacer
{
	/// <summary>How much too early a frame may be drawn, so a timer that fires a touch early does not cost a round trip.</summary>
	internal const ulong ToleranceNs = 500_000;

	private ulong _nextDueNs;

	/// <summary>The time from which the next frame may be drawn.</summary>
	internal readonly ulong NextDueNs => _nextDueNs;

	/// <summary>Whether a frame may be drawn now.</summary>
	/// <param name="nowNs">The current time.</param>
	/// <returns>True when a full period has passed since the last frame.</returns>
	internal readonly bool IsDue(ulong nowNs) => nowNs + ToleranceNs >= _nextDueNs;

	/// <summary>Records that a frame was drawn.</summary>
	/// <param name="nowNs">The time at which drawing started.</param>
	/// <param name="periodNs">The frame period.</param>
	internal void MarkDrawn(ulong nowNs, ulong periodNs)
	{
		// Counting from the time the frame was due, not from when it was drawn, keeps the rate exact. After a pause (or
		// a frame that took longer than a period) the rhythm starts again from now.
		var next = _nextDueNs + periodNs;
		_nextDueNs = _nextDueNs != 0 && next > nowNs && next <= nowNs + periodNs + ToleranceNs ? next : nowNs + periodNs;
	}

	/// <summary>The frame period of a window.</summary>
	/// <param name="requestedFrameRate">The rate the application set in the host-builder chain, or null.</param>
	/// <param name="followDisplay"><c>FeatureConfiguration.CompositionTarget.SetFrameRateAsScreenRefreshRate</c>.</param>
	/// <param name="displayRefreshRate">The refresh rate of the window's display, or 0 when unknown.</param>
	/// <param name="defaultFrameRate"><c>FeatureConfiguration.CompositionTarget.FrameRate</c>.</param>
	/// <returns>The period in nanoseconds.</returns>
	internal static ulong GetPeriodNs(int? requestedFrameRate, bool followDisplay, double displayRefreshRate, double defaultFrameRate)
	{
		var rate = requestedFrameRate is > 0
			? requestedFrameRate.Value
			: followDisplay && double.IsFinite(displayRefreshRate) && displayRefreshRate > 0
				? displayRefreshRate
				: defaultFrameRate;

		if (!double.IsFinite(rate) || rate <= 0)
		{
			rate = 60;
		}

		return (ulong)Math.Round(1_000_000_000 / rate);
	}
}
