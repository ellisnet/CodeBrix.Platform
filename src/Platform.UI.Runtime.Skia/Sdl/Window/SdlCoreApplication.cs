using CodeBrix.Platform.ApplicationModel.Core;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.Dispatching;

namespace CodeBrix.Platform.UI.Runtime.Skia.Sdl;

/// <summary>
/// <c>Application.Exit()</c>: closes every window without asking, which ends the run.
/// </summary>
/// <param name="host">The host.</param>
internal sealed class SdlCoreApplication(SdlHost host) : ICoreApplicationExtension
{
	/// <inheritdoc />
	public bool CanExit => true;

	/// <inheritdoc />
	public void Exit()
	{
		this.LogDebug()?.Debug("The application asked to exit.");

		// Windows can only be closed on the main thread.
		if (NativeDispatcher.Main.HasThreadAccess)
		{
			host.Exit();
		}
		else
		{
			NativeDispatcher.Main.Enqueue(host.Exit, NativeDispatcherPriority.High);
		}
	}
}
