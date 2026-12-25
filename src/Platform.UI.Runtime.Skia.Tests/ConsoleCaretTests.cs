using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using CodeBrix.Platform.UI.Runtime.Skia.Linux.FrameBuffer;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences that the frame buffer head shows the console's caret again, once, where it hid it, and nowhere else.
/// </summary>
public class ConsoleCaretTests
{
	private const string Hidden = "\u001b[?25l";
	private const string Shown = "\u001b[?25h";

	[Fact]
	public void the_caret_is_shown_again_where_it_was_hidden()
	{
		//Arrange
		var output = new StringWriter();
		var caret = new ConsoleCaret();

		//Act
		caret.Hide(output);
		caret.Show();
		caret.Show();

		//Assert
		output.ToString().Should().Be(Hidden + Environment.NewLine + Shown);
	}

	[Fact]
	public void a_console_that_is_gone_does_not_disturb_the_end()
	{
		//Arrange
		var output = new StringWriter();
		var caret = new ConsoleCaret();
		caret.Hide(output);
		output.Dispose();

		//Act
		var act = caret.Show;

		//Assert
		act.Should().NotThrow();
	}

	[Fact]
	public void a_signal_that_ends_the_process_shows_the_caret()
	{
		//Arrange
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The frame buffer head runs on Linux.");
		var output = new StringWriter();
		using var handled = new ManualResetEventSlim();

		// Handlers run in reverse order: this one keeps the test process alive after the caret's own has run.
		using var registration = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
		{
			context.Cancel = true;
			handled.Set();
		});
		new ConsoleCaret().Hide(output);

		//Act
		var result = Kill(Environment.ProcessId, SIGTERM);
		var wasHandled = handled.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

		//Assert
		result.Should().Be(0);
		wasHandled.Should().BeTrue();
		output.ToString().Should().EndWith(Shown);
	}

	private const int SIGTERM = 15;

	[DllImport("libc", EntryPoint = "kill")]
	private static extern int Kill(int processId, int signal);
}
