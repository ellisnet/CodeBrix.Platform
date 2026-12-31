using System.Runtime.CompilerServices;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.UI.Contracts;
using CodeBrix.Platform.UI.Graphics.Contracts;
using CodeBrix.Platform.UI.Graphics.Internal;

namespace CodeBrix.Platform.UI.Desktop;

/// <summary>
/// Registers this assembly's Skia implementations of its platform contracts with <see cref="ApiExtensibility"/>, after
/// those of the other Skia assemblies of the framework (Dispatching, the WinRT surface, Composition, Toolkit), and
/// applies the Skia renderer's defaults to <see cref="FeatureConfiguration"/>. Since the Core/Skia split the Core
/// assemblies run before any Skia assembly is touched, so the Skia host (<c>DesktopHost</c>) and the host-free test
/// processes call <see cref="EnsureRegistered"/> explicitly, first thing; the module initializer stays as a fallback.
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
	/// Registers every Skia contract implementation of this assembly and applies the Skia defaults. Safe to call more
	/// than once.
	/// </summary>
	internal static void EnsureRegistered()
	{
		lock (_gate)
		{
			if (_registered)
			{
				return;
			}

			// The contracts of the assemblies this one builds on come first: this bootstrap extends the composition
			// platform's visual factories below, and the framework needs all of them from its first object on.
			// Each call is idempotent; each of those assemblies also registers from its own module initializer.
			CodeBrix.Platform.UI.Dispatching.Desktop.DesktopPlatformBootstrap.EnsureRegistered();
			CodeBrix.Platform.Desktop.DesktopPlatformBootstrap.EnsureRegistered();
			CodeBrix.Platform.UI.Composition.Desktop.DesktopPlatformBootstrap.EnsureRegistered();
			CodeBrix.Platform.UI.Toolkit.Desktop.DesktopPlatformBootstrap.EnsureRegistered();

			// Platform defaults of FeatureConfiguration: an application's own setting always wins over these.
			FeatureConfiguration.Popup.ConstrainByVisibleBoundsPlatformDefault = false;
			FeatureConfiguration.Frame.UseWinUIBehaviorPlatformDefault = true;
			FeatureConfiguration.ToolTip.UseToolTipsPlatformDefault = true;

			var application = new ApplicationDesktopPlatform();
			ApiExtensibility.Register(typeof(IApplicationPlatform), _ => application);

			var fonts = new FontDesktopPlatform();
			ApiExtensibility.Register(typeof(IFontPlatform), _ => fonts);

			var focus = new FocusDesktopPlatform();
			ApiExtensibility.Register(typeof(IFocusPlatform), _ => focus);

			var rendering = new RenderingDesktopPlatform();
			ApiExtensibility.Register(typeof(IRenderingPlatform), _ => rendering);

			var geometry = new GeometryDesktopPlatform();
			ApiExtensibility.Register(typeof(IGeometryPlatform), _ => geometry);

			var imaging = new ImagingDesktopPlatform();
			ApiExtensibility.Register(typeof(IImagingPlatform), _ => imaging);

			var text = new TextDesktopPlatform();
			ApiExtensibility.Register(typeof(ITextPlatform), _ => text);

			// The shared text engine's font source (WPE1 C5): the engine copy in this assembly uses it directly; the copy in
			// CodeBrix.Platform.UI.TextLayout.Core resolves it from here, so both share one typeface cache.
			ApiExtensibility.Register(typeof(CodeBrix.Platform.Foundation.Contracts.IFontSourcePlatform<CodeBrix.GraphicsCore.Skia.GfxTypeface>), _ => FontSourceDesktopPlatform.Instance);

			// A text block's visual paints its text, and a GfxCanvasVisual paints its render callback: register their
			// platform states with the composition platform, whose visual factories this assembly's own visual types extend.
			var composition = (CodeBrix.Platform.UI.Composition.Desktop.CompositionDesktopPlatform)CodeBrix.Platform.UI.Composition.Contracts.CompositionPlatformServices.Composition;
			composition.Visuals.Register<Microsoft.UI.Composition.TextVisual>(static visual => new TextVisualDesktopPlatform(visual));
			composition.Visuals.Register<CodeBrix.Platform.UI.Graphics.GfxCanvasVisual>(static visual => new GfxCanvasVisualDesktopPlatform(visual));

			// The engine behind WebGpuRenderView is in an assembly of its own, CodeBrix.Platform.UI.Graphics. Only the builder
			// names it, so it is loaded when the first view is created: an application without one does not pay for it.
			ApiExtensibility.Register<IWebGpuRenderEngineHost>(typeof(WebGpuRenderViewProvider), static view => new WebGpuRenderEngine(view));

			_registered = true;
		}
	}
}
