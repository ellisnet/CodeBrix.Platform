using System.Runtime.CompilerServices;
using Microsoft.UI.Composition;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.Foundation.Extensibility;
using CodeBrix.Platform.UI.Composition.Contracts;

namespace CodeBrix.Platform.UI.Composition.Desktop;

/// <summary>
/// Registers this assembly's Skia implementations of its platform contracts with
/// <see cref="ApiExtensibility"/>, and fills the per-type factories of the composition objects' platform state.
/// Runs as a module initializer, so the registrations exist before any code of this assembly runs.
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

			// Binds the compositor's direct native calls to the Skia library the drawing API loads.
			CodeBrixSkiaApi.Initialize();

			var composition = new CompositionDesktopPlatform();

			composition.Visuals.Register<Visual>(static visual => new VisualDesktopPlatform(visual));
			composition.Visuals.Register<ContainerVisual>(static visual => new ContainerVisualDesktopPlatform(visual));
			composition.Visuals.Register<ShapeVisual>(static visual => new ShapeVisualDesktopPlatform(visual));
			composition.Visuals.Register<SpriteVisual>(static visual => new SpriteVisualDesktopPlatform(visual));
			composition.Visuals.Register<RedirectVisual>(static visual => new RedirectVisualDesktopPlatform(visual));
			composition.Visuals.Register<BorderVisual>(static visual => new BorderVisualDesktopPlatform(visual));

			composition.Brushes.Register<CompositionBrush>(static brush => new CompositionBrushDesktopPlatform(brush));
			composition.Brushes.Register<CompositionColorBrush>(static brush => new CompositionColorBrushDesktopPlatform(brush));
			composition.Brushes.Register<CompositionLinearGradientBrush>(static brush => new CompositionLinearGradientBrushDesktopPlatform(brush));
			composition.Brushes.Register<CompositionRadialGradientBrush>(static brush => new CompositionRadialGradientBrushDesktopPlatform(brush));
			composition.Brushes.Register<CompositionGradientBrush>(static brush => new CompositionGradientBrushDesktopPlatform(brush));
			composition.Brushes.Register<CompositionMaskBrush>(static brush => new CompositionMaskBrushDesktopPlatform(brush));
			composition.Brushes.Register<CompositionNineGridBrush>(static brush => new CompositionNineGridBrushDesktopPlatform(brush));
			composition.Brushes.Register<CompositionSurfaceBrush>(static brush => new CompositionSurfaceBrushDesktopPlatform(brush));
			composition.Brushes.Register<CompositionEffectBrush>(static brush => new CompositionEffectBrushDesktopPlatform(brush));
			composition.Brushes.Register<CompositionBrushWrapper>(static brush => new CompositionBrushWrapperDesktopPlatform(brush));

			composition.Clips.Register<CompositionClip>(static clip => new CompositionClipDesktopPlatform(clip));
			composition.Clips.Register<InsetClip>(static clip => new InsetClipDesktopPlatform(clip));
			composition.Clips.Register<RectangleClip>(static clip => new RectangleClipDesktopPlatform(clip));
			composition.Clips.Register<CompositionGeometricClip>(static clip => new CompositionGeometricClipDesktopPlatform(clip));

			composition.Shapes.Register<CompositionShape>(static shape => new CompositionShapeDesktopPlatform(shape));
			composition.Shapes.Register<CompositionSpriteShape>(static shape => new CompositionSpriteShapeDesktopPlatform(shape));

			ApiExtensibility.Register(typeof(ICompositionPlatform), _ => composition);

			var geometry = new CompositionGeometryDesktopPlatform();
			ApiExtensibility.Register(typeof(ICompositionGeometryPlatform), _ => geometry);

			_registered = true;
		}
	}
}
