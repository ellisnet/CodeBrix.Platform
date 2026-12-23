using System.Collections.Concurrent;
using System.Diagnostics;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Sdl3;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// The queue behind the framework's dispatcher, and the SDL event that wakes the main loop. Work can be posted from any
/// thread; it runs on the main thread, in order, inside <c>AppIterate</c>.
/// </summary>
/// <remarks>
/// The framework's dispatcher orders its own priorities and posts one callback at a time, so this queue needs none.
/// </remarks>
internal sealed unsafe class SdlDispatchQueue
{
	private readonly ConcurrentQueue<Action> _queue = new();

	// Guards SDL_PushEvent against SDL_Quit: other threads may still post while the host shuts down.
	private readonly Lock _wakeGate = new();

	private int _wakePending;
	private uint _wakeEventType;

	/// <summary>Starts waking SDL. Work posted earlier is kept and wakes it now.</summary>
	/// <param name="wakeEventType">The event type SDL registered for the wake event.</param>
	internal void Start(uint wakeEventType)
	{
		lock (_wakeGate)
		{
			_wakeEventType = wakeEventType;
		}

		_wakePending = 0;
		Wake();
	}

	/// <summary>Stops waking SDL. Work posted from now on never runs.</summary>
	internal void Stop()
	{
		lock (_wakeGate)
		{
			_wakeEventType = 0;
		}

		_queue.Clear();
	}

	/// <summary>Queues work for the main thread. Can be called from any thread.</summary>
	/// <param name="action">The work.</param>
	internal void Post(Action action)
	{
		_queue.Enqueue(action);
		Wake();
	}

	/// <summary>
	/// Makes SDL call <c>AppIterate</c> soon, also when it sleeps. Can be called from any thread; calls made before the
	/// next iterate starts are one event.
	/// </summary>
	internal void Wake()
	{
		if (Interlocked.Exchange(ref _wakePending, 1) != 0)
		{
			return;
		}

		lock (_wakeGate)
		{
			if (_wakeEventType == 0)
			{
				// Not started yet (Start wakes) or already stopped.
				return;
			}

			SDL_Event wake = default;
			wake.type = _wakeEventType;
			if (!SDL_PushEvent(&wake))
			{
				// SDL's own queue is full: the loop is not asleep then, and a later post must try again.
				Volatile.Write(ref _wakePending, 0);
			}
		}
	}

	/// <summary>Called when an iterate starts: a post or an invalidation from now on needs a new wake event.</summary>
	internal void BeginIterate() => Interlocked.Exchange(ref _wakePending, 0);

	/// <summary>
	/// Runs queued work, including work that is queued meanwhile, until the queue is empty or the time is used up. What
	/// is left then runs in the next iterate, which comes at once.
	/// </summary>
	/// <param name="budget">The time after which no new item is started.</param>
	internal void Drain(TimeSpan budget)
	{
		var start = Stopwatch.GetTimestamp();

		while (_queue.TryDequeue(out var action))
		{
			try
			{
				action();
			}
			catch (Exception e)
			{
				this.LogError()?.Error("An item of the main thread's queue failed.", e);
			}

			if (Stopwatch.GetElapsedTime(start) >= budget)
			{
				break;
			}
		}

		if (!_queue.IsEmpty)
		{
			Wake();
		}
	}
}
