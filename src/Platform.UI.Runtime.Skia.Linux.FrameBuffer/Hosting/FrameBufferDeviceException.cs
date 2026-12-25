using System;

namespace CodeBrix.Platform.UI.Runtime.Skia;

/// <summary>
/// Thrown when the frame buffer device is missing or cannot be used. The message is complete as it is: which device, the
/// system's reason, and what to check.
/// </summary>
internal sealed class FrameBufferDeviceException : Exception
{
	private const int EPERM = 1;
	private const int EACCES = 13;

	/// <summary>Creates the exception.</summary>
	/// <param name="device">The path of the device.</param>
	/// <param name="reason">Why it cannot be used, without a full stop at the end.</param>
	/// <param name="errno">The system's error number, or 0 when the system gave none.</param>
	public FrameBufferDeviceException(string device, string reason, int errno = 0)
		: base($"This application could not use the frame buffer device '{device}': {reason}{(errno == 0 ? "" : $" (error {errno})")}. {GetAdvice(errno)}")
	{
	}

	private static string GetAdvice(int errno)
		=> errno is EACCES or EPERM
			? "The process needs read and write access to the device. Check that the user is a member of the device's group, which is usually 'video'."
			: "Check that the path is right and is a frame buffer. The FRAMEBUFFER environment variable names the device; without it, /dev/fb0 is used.";
}
