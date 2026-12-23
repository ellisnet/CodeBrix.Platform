using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Sdl3;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// Wakes the main loop when the next frame is due. SDL's callback rate stays at "waitevent" all the time: the loop
/// sleeps until there is input, posted work or a due frame.
/// </summary>
/// <remarks>
/// SDL's other mode, a fixed callback rate while animating, sleeps between two frames without listening: everything the
/// application posts from another thread (each step of an <c>await</c>) then waits for the next frame. The old heads ran
/// posted work at once, and so does this.
/// </remarks>
internal static unsafe class SdlFrameTimer
{
	private static SdlDispatchQueue? _queue;

	// The time the armed timer fires at, or 0 when none is armed.
	private static ulong _armedForNs;

	/// <summary>Sets the queue the timer wakes.</summary>
	/// <param name="queue">The queue, or null to stop.</param>
	internal static void SetQueue(SdlDispatchQueue? queue)
	{
		Volatile.Write(ref _queue, queue);
		Volatile.Write(ref _armedForNs, 0);
	}

	/// <summary>Makes sure the main loop wakes at the given time.</summary>
	/// <param name="dueNs">When, on SDL's clock.</param>
	/// <param name="nowNs">The current time on SDL's clock.</param>
	internal static void WakeAt(ulong dueNs, ulong nowNs)
	{
		var armedFor = Volatile.Read(ref _armedForNs);
		if (armedFor != 0 && armedFor <= dueNs)
		{
			// An earlier wake is coming; that iterate arms the timer again if it is still needed.
			return;
		}

		Volatile.Write(ref _armedForNs, dueNs);
		var delay = dueNs > nowNs ? dueNs - nowNs : 1;
		if (SDL_AddTimerNS(delay, &OnTimer, IntPtr.Zero) == 0)
		{
			Volatile.Write(ref _armedForNs, 0);
			typeof(SdlFrameTimer).LogError()?.Error($"SDL_AddTimerNS failed: {SDL_GetError()}");
			Volatile.Read(ref _queue)?.Wake();
		}
	}

	// Runs on SDL's timer thread.
	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static ulong OnTimer(IntPtr userdata, SDL_TimerID id, ulong interval)
	{
		Volatile.Write(ref _armedForNs, 0);
		Volatile.Read(ref _queue)?.Wake();
		return 0; // once
	}
}
