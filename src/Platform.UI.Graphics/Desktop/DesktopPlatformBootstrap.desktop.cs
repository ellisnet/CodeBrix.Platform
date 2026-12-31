using System.Runtime.CompilerServices;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.UI.Graphics.Contracts;
using Microsoft.UI.Xaml;

namespace CodeBrix.Platform.UI.Graphics.Desktop;

/// <summary>
/// Registers the frame timer the Core's scheduler runs on (<see cref="IWebGpuFrameTimer"/>) with
/// <see cref="ApiExtensibility"/>. Runs as a module initializer, so the registration exists before any code of this
/// assembly runs: a view creates its provider, which is in this assembly, before its timer. The provider itself
/// (<see cref="WebGpuRenderViewProvider"/>) is registered at the application's start by the framework's desktop half
/// (CodeBrix.Platform.UI, its own <c>DesktopPlatformBootstrap</c>), so that this assembly is loaded only when a view is
/// created.
/// </summary>
internal static class DesktopPlatformBootstrap
{
	private static readonly object _gate = new();
	private static bool _registered;

	//A module initializer is the one place that runs before the first use of any type in this assembly,
	//which is exactly when the contracts must be in place (CA2255 is aimed at application-level code).
#pragma warning disable CA2255
	[ModuleInitializer]
#pragma warning restore CA2255
	internal static void Initialize() => EnsureRegistered();

	/// <summary>
	/// Registers every Skia contract implementation of this assembly. Safe to call more than once.
	/// </summary>
	internal static void EnsureRegistered()
	{
		lock (_gate)
		{
			if (_registered)
			{
				return;
			}

			//The frame timer, one per view (the owner is the view).
			if (!ApiExtensibility.IsRegistered<IWebGpuFrameTimer>())
			{
				ApiExtensibility.Register<FrameworkElement>(typeof(IWebGpuFrameTimer), owner => new WebGpuFrameTimerDesktopPlatform(owner));
			}

			_registered = true;
		}
	}
}
