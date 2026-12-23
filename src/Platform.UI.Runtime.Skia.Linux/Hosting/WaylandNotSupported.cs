using CodeBrix.Platform.Foundation.Logging;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// One Warning per API and process for what Wayland cannot do. Loud enough that a developer who tests on X11 learns the
/// difference the first time the code runs on Wayland, without filling the log.
/// </summary>
internal static class WaylandNotSupported
{
	private static readonly Lock _gate = new();
	private static readonly HashSet<string> _warned = new();

	/// <summary>Logs the warning, unless this API's was logged already.</summary>
	/// <param name="api">The public API, for example <c>AppWindow.Move</c>.</param>
	/// <param name="reason">Why it has no effect.</param>
	internal static void WarnOnce(string api, string reason)
	{
		lock (_gate)
		{
			if (!_warned.Add(api))
			{
				return;
			}
		}

		typeof(WaylandNotSupported).LogWarn()?.Warn(
			$"{api} has no effect on Wayland: {reason} " +
			"This is a permanent platform difference, not a bug - see the " +
			"\"Permanent Wayland differences\" section in AGENT-README.txt. " +
			"(This warning is shown once per process.)");
	}
}
