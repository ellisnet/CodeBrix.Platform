namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>What the host does after it lost the GPU device.</summary>
internal enum GpuLossDecision
{
	/// <summary>Make a new device and go on drawing with the GPU.</summary>
	NewDevice,

	/// <summary>Use the software renderer for the rest of the run.</summary>
	Software,
}

/// <summary>
/// When the GPU counts as lost, and whether it gets another chance. Pure: times come from the caller.
/// </summary>
internal sealed class GpuLossPolicy
{
	/// <summary>How many frames in a row may fail before the device is treated as lost.</summary>
	internal const int FailedFramesLimit = 3;

	/// <summary>A device lost this soon after the last loss is not replaced again.</summary>
	internal const ulong RecoveryNs = 30_000_000_000;

	private int _failedFrames;
	private ulong? _lastLossNs;

	/// <summary>Records that a frame was drawn.</summary>
	internal void OnFrameDrawn() => _failedFrames = 0;

	/// <summary>Records that a frame failed.</summary>
	/// <returns>True when that was one too many: the device is to be treated as lost.</returns>
	internal bool OnFrameFailed() => ++_failedFrames >= FailedFramesLimit;

	/// <summary>Decides what follows a loss.</summary>
	/// <param name="nowNs">The current time.</param>
	/// <param name="wasDestroyed">
	/// Whether something in the process destroyed the device on purpose. It would do so again, so that device is not
	/// replaced.
	/// </param>
	/// <returns>The decision.</returns>
	internal GpuLossDecision OnLost(ulong nowNs, bool wasDestroyed)
	{
		var isTooSoon = _lastLossNs is { } last && nowNs - last < RecoveryNs;
		_lastLossNs = nowNs;
		_failedFrames = 0;
		return wasDestroyed || isTooSoon ? GpuLossDecision.Software : GpuLossDecision.NewDevice;
	}
}
