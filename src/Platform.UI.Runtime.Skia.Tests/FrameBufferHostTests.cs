using System;
using System.IO;
using CodeBrix.Platform.UI.Runtime.Skia.Linux.FrameBuffer;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences how the frame buffer head ends: with one message and exit code 1 when it gets no frame buffer, and with the
/// console's caret shown again when the application exits. Neither run gets as far as a device.
/// </summary>
public class FrameBufferHostTests
{
	[Fact]
	public void without_a_usable_device_the_process_ends_with_a_message_and_exit_code_1()
	{
		//Arrange
		var path = Path.Combine(Path.GetTempPath(), $"no-such-frame-buffer-{Guid.NewGuid():N}");
		using var host = new FrameBufferHost(
			() => throw new InvalidOperationException("The application must not start."),
			new FramebufferHostBuilder().AllowMultipleApplicationInstances(),
			() => FrameBufferDevice.Open(path),
			code => throw new ProcessEndedException(code));
		var (output, error) = (Console.Out, Console.Error);
		var (newOutput, newError) = (new StringWriter(), new StringWriter());

		//Act
		var act = () =>
		{
			Console.SetOut(newOutput);
			Console.SetError(newError);
			try
			{
				host.Run();
			}
			finally
			{
				Console.SetOut(output);
				Console.SetError(error);
			}
		};

		//Assert
		act.Should().Throw<ProcessEndedException>().Which.ExitCode.Should().Be(1);
		newError.ToString().Should().Contain(path);
		newError.ToString().Should().Contain("No such file or directory");
		newOutput.ToString().Should().NotContain("\u001b[?25");
	}

	[Fact]
	public void the_caret_is_shown_again_when_the_application_exits()
	{
		//Arrange
		var output = new StringWriter();
		using var host = new ExitingHost(output);

		//Act
		host.Run();

		//Assert
		output.ToString().Should().EndWith("\u001b[?25h");
	}

	// Stands in for Environment.Exit, which does not return either.
	private sealed class ProcessEndedException(int exitCode) : Exception
	{
		public int ExitCode { get; } = exitCode;
	}

	// Starts nothing: no device, no input, no application. It hides the caret and exits as Application.Exit() does.
	private sealed class ExitingHost(TextWriter output) : FrameBufferHost(() => throw new InvalidOperationException())
	{
		protected override void Initialize()
		{
			Caret.Hide(output);
			CoreApplicationExtension.Exit();
		}
	}
}
