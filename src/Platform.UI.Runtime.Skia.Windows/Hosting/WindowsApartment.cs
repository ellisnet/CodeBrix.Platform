namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// Parts of Windows work only on a thread in a single-threaded COM apartment (STA). For the application's main thread
/// that is up to its <c>Main</c>, and getting it wrong fails far away from the cause, so this class has the words that
/// name it.
/// </summary>
internal static class WindowsApartment
{
	/// <summary>Whether the calling thread is in a single-threaded apartment.</summary>
	internal static bool IsSta => OperatingSystem.IsWindows() && Thread.CurrentThread.GetApartmentState() == ApartmentState.STA;

	/// <summary>Explains what does not work without a single-threaded apartment, and what to do about it.</summary>
	/// <param name="consequence">What does not work, as a sentence.</param>
	/// <returns>The explanation.</returns>
	internal static string Explain(string consequence) =>
		$"{consequence} The application's main thread is not a single-threaded COM apartment (STA). A console " +
		"application's Main runs as MTA by default, so BOTH of the following are required in the application's entry point:" + Environment.NewLine +
		"  1. Decorate Main with the [STAThread] attribute (this alone is easy to miss - without it the thread is MTA " +
		"even for a synchronous Main)." + Environment.NewLine +
		"  2. Use a synchronous 'static void Main' that calls 'host.Run()' - NOT an 'async Task Main' with " +
		"'await host.RunAsync()', because [STAThread] is silently ignored on an async Main and the thread reverts to MTA." + Environment.NewLine +
		"Example:" + Environment.NewLine +
		"    [STAThread]" + Environment.NewLine +
		"    public static void Main(string[] args)" + Environment.NewLine +
		"    {" + Environment.NewLine +
		"        var host = CodeBrixPlatformHostBuilder.Create().App(() => new App()).UseWindows().Build();" + Environment.NewLine +
		"        host.Run();" + Environment.NewLine +
		"    }";
}
