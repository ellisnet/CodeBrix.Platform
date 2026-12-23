using System.Collections.Concurrent;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// Waits on the UI thread for asynchronous work that itself needs the UI thread, by running Windows' message loop
/// meanwhile. The one user is the web view, whose constructor must return a finished control.
/// </summary>
/// <remarks>
/// The framework's dispatcher does not run during the wait: it runs inside SDL's iterate callback, which is what waits.
/// So the work gets a synchronisation context of its own, and must not depend on anything posted to the dispatcher.
/// Input that arrives during the wait stays queued in SDL and is handled afterwards.
/// </remarks>
internal static unsafe class WindowsModalPump
{
	private const uint Infinite = 0xFFFFFFFF;

	/// <summary>Runs asynchronous work to its end.</summary>
	/// <typeparam name="T">The type of its result.</typeparam>
	/// <param name="work">The work. It starts, and continues, on the calling thread.</param>
	/// <returns>Its result. An exception of the work is thrown as it is.</returns>
	internal static T Run<T>(Func<Task<T>> work)
	{
		var outerContext = SynchronizationContext.Current;
		using var context = new PumpContext();
		SynchronizationContext.SetSynchronizationContext(context);
		try
		{
			var task = work();
			_ = task.ContinueWith(_ => context.Wake(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

			while (true)
			{
				context.RunPosted();
				if (task.IsCompleted)
				{
					return task.GetAwaiter().GetResult();
				}

				var wakeHandle = (HANDLE)context.WakeHandle;
				_ = PInvoke.MsgWaitForMultipleObjectsEx(
					1,
					&wakeHandle,
					Infinite,
					QUEUE_STATUS_FLAGS.QS_ALLINPUT,
					MSG_WAIT_FOR_MULTIPLE_OBJECTS_EX_FLAGS.MWMO_INPUTAVAILABLE);

				while (!task.IsCompleted && PInvoke.PeekMessage(out var message, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
				{
					_ = PInvoke.TranslateMessage(message);
					_ = PInvoke.DispatchMessage(message);
				}
			}
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(outerContext);
		}
	}

	private sealed class PumpContext : SynchronizationContext, IDisposable
	{
		private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posted = new();
		private readonly AutoResetEvent _wake = new(false);

		internal nint WakeHandle => _wake.SafeWaitHandle.DangerousGetHandle();

		public void Dispose() => _wake.Dispose();

		public override SynchronizationContext CreateCopy() => this;

		public override void Post(SendOrPostCallback d, object? state)
		{
			_posted.Enqueue((d, state));
			Wake();
		}

		internal void Wake()
		{
			try
			{
				_wake.Set();
			}
			catch (ObjectDisposedException)
			{
				// The wait is over already.
			}
		}

		internal void RunPosted()
		{
			while (_posted.TryDequeue(out var item))
			{
				item.Callback(item.State);
			}
		}
	}
}
