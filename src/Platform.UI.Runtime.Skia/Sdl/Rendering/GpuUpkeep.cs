namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// When the GPU's memory is tidied up: once a second while frames are drawn and for a few seconds after the last one,
/// then never, so an idle application sleeps. Also when nothing has been visible for a while. Pure: times come from the
/// caller.
/// </summary>
internal sealed class GpuUpkeep
{
	/// <summary>The time between two clean-ups.</summary>
	internal const ulong PeriodNs = 1_000_000_000;

	/// <summary>What was not used for this long is given back.</summary>
	internal const ulong UnusedNs = 5_000_000_000;

	/// <summary>The uploaded images are dropped when no window has shown anything for this long.</summary>
	internal const ulong HiddenNs = 30_000_000_000;

	private ulong _lastFrameNs;
	private ulong _lastCleanupNs;
	private ulong? _hiddenSinceNs;
	private bool _hasFrame;

	/// <summary>When the next piece of work is due, or null when there is none.</summary>
	internal ulong? NextDueNs
	{
		get
		{
			// One period more, so the clean-up that finds the last frame's memory unused does happen.
			ulong? cleanup = _hasFrame && _lastCleanupNs < _lastFrameNs + UnusedNs + PeriodNs ? _lastCleanupNs + PeriodNs : null;
			ulong? flush = _hiddenSinceNs + HiddenNs;
			return cleanup is { } first && flush is { } second ? Math.Min(first, second) : cleanup ?? flush;
		}
	}

	/// <summary>Records that a frame was submitted to the GPU.</summary>
	/// <param name="nowNs">The current time.</param>
	internal void OnFrame(ulong nowNs)
	{
		if (NextDueNs is null)
		{
			_lastCleanupNs = nowNs;
		}

		_hasFrame = true;
		_lastFrameNs = nowNs;
		_hiddenSinceNs = null;
	}

	/// <summary>Records that no window shows anything (any more).</summary>
	/// <param name="nowNs">The current time.</param>
	internal void OnAllHidden(ulong nowNs) => _hiddenSinceNs ??= _hasFrame ? nowNs : null;

	/// <summary>Records that a window shows something.</summary>
	internal void OnVisible() => _hiddenSinceNs = null;

	/// <summary>Takes the work that is due.</summary>
	/// <param name="nowNs">The current time.</param>
	/// <returns>Whether to clean up, and whether to drop the uploaded images first.</returns>
	internal (bool CleanUp, bool DropImages) TakeDue(ulong nowNs)
	{
		if (NextDueNs is not { } due || nowNs < due)
		{
			return default;
		}

		var dropImages = _hiddenSinceNs + HiddenNs <= nowNs;
		if (dropImages)
		{
			// Once. The next frame starts it all again.
			_hiddenSinceNs = null;
			_hasFrame = false;
		}

		_lastCleanupNs = nowNs;
		return (true, dropImages);
	}
}
