using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Dispatching;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using static CodeBrix.Sdl3.SDL3;

namespace CodeBrix.Platform.UI.Runtime.Skia.MacOS;

/// <summary>
/// Shows the system's file panels as sheets on the application's window. A panel that ran its own modal loop would stop
/// the host's main loop, and with it everything the application draws and does.
/// </summary>
internal static class MacOSPickerPanel
{
	private static readonly Dictionary<long, TaskCompletionSource<string[]>> _pending = new();
	private static SdlHost _host = null!;
	private static long _lastContext;

	/// <summary>Gives the native code the function that takes the results.</summary>
	/// <param name="host">The host.</param>
	internal static unsafe void Register(SdlHost host)
	{
		_host = host;
		NativeCodeBrix.codebrix_set_picker_callback(&OnCompleted);
	}

	/// <summary>Shows a panel and waits for the user. Can be called from any thread.</summary>
	/// <param name="show">Shows the panel on the window it is given (or on none, for zero), with the context it is given.</param>
	/// <returns>The chosen paths; none when the user cancelled.</returns>
	internal static Task<string[]> ShowAsync(Action<nint, long> show)
	{
		// The caller goes on through its own context, never inside AppKit's callback.
		var completion = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
		if (NativeDispatcher.Main.HasThreadAccess)
		{
			Show();
		}
		else
		{
			_host.Post(Show);
		}

		return completion.Task;

		void Show()
		{
			var context = ++_lastContext;
			_pending.Add(context, completion);
			try
			{
				show(GetOwnerWindow(), context);
			}
			catch (Exception e)
			{
				_pending.Remove(context);
				completion.TrySetException(e);
			}
		}
	}

	// A picker does not say which window it belongs to, so the one with the keyboard gets the sheet, else a visible one.
	private static unsafe nint GetOwnerWindow()
	{
		var focused = SDL_GetKeyboardFocus();
		var owner = _host.Windows.FirstOrDefault(window => focused is not null && window.Handle == focused)
			?? _host.Windows.FirstOrDefault(window => window.IsVisible);
		return owner is null ? 0 : MacOSNativeWindow.HandleOf(owner);
	}

	// Called on the main thread.
	[UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
	private static unsafe void OnCompleted(long context, sbyte** paths, int count)
	{
		try
		{
			if (!_pending.Remove(context, out var completion))
			{
				return;
			}

			// The strings are the native code's, and are gone after this call.
			var result = new List<string>(count);
			for (var i = 0; i < count; i++)
			{
				if (Marshal.PtrToStringUTF8((nint)paths[i]) is { Length: > 0 } path)
				{
					result.Add(path);
				}
			}

			completion.TrySetResult([.. result]);
		}
		catch (Exception e)
		{
			typeof(MacOSPickerPanel).LogError()?.Error("The result of a file panel was lost.", e);
		}
	}
}
