using CodeBrix.Platform.UI.Hosting;
using System;

// ReSharper disable CheckNamespace

namespace EvaluateUIElementsDemo;

internal class Program
{
    // Synchronous and [STAThread]: web views, and dragging between applications, need a UI thread in a single-threaded
    // COM apartment. On an 'async Task Main' the attribute is ignored.
    [STAThread]
    public static void Main(string[] args)
    {
        App.InitializeLogging();

        var host = CodeBrixPlatformHostBuilder.Create()
            .App(() => new App())
            .UseWindows()
            .Build();

        host.Run();
    }
}
