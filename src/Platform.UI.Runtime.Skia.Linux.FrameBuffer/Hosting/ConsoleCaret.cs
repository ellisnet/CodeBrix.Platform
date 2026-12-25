using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux.FrameBuffer;

/// <summary>
/// Hides the console's blinking caret, which would otherwise show through the application's picture, and shows it again
/// when the application ends. A console keeps the caret hidden until someone shows it.
/// </summary>
internal sealed class ConsoleCaret
{
	// ANSI escape sequences.
	private const string HideSequence = "\u001b[?25l";
	private const string ShowSequence = "\u001b[?25h";

	// Where the caret was hidden; null while it is not.
	private TextWriter? _output;
	private PosixSignalRegistration? _terminateRegistration;
	private PosixSignalRegistration? _interruptRegistration;

	/// <summary>Hides the caret, and arranges for it to be shown again however the process ends.</summary>
	/// <param name="output">Where to write; the caret is shown again through the same writer.</param>
	public void Hide(TextWriter output)
	{
		if (Interlocked.CompareExchange(ref _output, output, null) is not null)
		{
			return;
		}

		// ProcessExit covers a return from Main and Environment.Exit, UnhandledException a crash. Neither is raised when a
		// signal ends the process.
		AppDomain.CurrentDomain.ProcessExit += (_, _) => Show();
		AppDomain.CurrentDomain.UnhandledException += (_, _) => Show();
		_terminateRegistration ??= PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSignal);
		_interruptRegistration ??= PosixSignalRegistration.Create(PosixSignal.SIGINT, OnSignal);

		output.WriteLine(HideSequence);
	}

	/// <summary>Shows the caret again. Does nothing when it is not hidden.</summary>
	public void Show()
	{
		var output = Interlocked.Exchange(ref _output, null);
		try
		{
			output?.Write(ShowSequence);
			output?.Flush();
		}
		catch (Exception e) when (e is IOException or ObjectDisposedException)
		{
			// The console is gone, and its caret with it. This must not disturb the end of the process.
		}
	}

	// Does not cancel the signal, so it ends the process exactly as it would without this handler. The application's own
	// handlers were asked first when they were registered later; one that cancelled the signal keeps the process running.
	private void OnSignal(PosixSignalContext context)
	{
		if (!context.Cancel)
		{
			Show();
		}
	}
}
