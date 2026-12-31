using System;

namespace CodeBrix.Platform.UI.Graphics;

/// <summary>
/// The commands recorded into a <see cref="WebGpuFrame"/> failed WebGPU validation: nothing of the frame was executed
/// and the previous picture stays. Thrown by <see cref="WebGpuRenderView.EndFrame"/> (and <see cref="WebGpuFrame.Dispose"/>);
/// the view is still usable.
/// </summary>
public sealed class WebGpuValidationException : Exception
{
	/// <summary>Creates the exception.</summary>
	/// <param name="message">What was rejected and why.</param>
	/// <param name="webGpuMessage">WebGPU's own message.</param>
	public WebGpuValidationException(string message, string webGpuMessage)
		: base(message)
	{
		WebGpuMessage = webGpuMessage;
	}

	/// <summary>WebGPU's own message: which command, and what was wrong with it.</summary>
	public string WebGpuMessage { get; }
}
