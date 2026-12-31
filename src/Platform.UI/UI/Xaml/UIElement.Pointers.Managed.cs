#if CODEBRIX_HAS_MANAGED_POINTERS
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;

using CodeBrix.Platform.Extensions.Disposables;
using CodeBrix.Platform.Extensions;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.UI.DataBinding;
using CodeBrix.Platform.UI.Extensions;
using Windows.UI.Core;
using Windows.Foundation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using CodeBrix.Platform.UI;
using CodeBrix.Platform.UI.Xaml;
using CodeBrix.Platform.UI.Xaml.Core;
using CodeBrix.Platform.UI.Xaml.Islands;

#if HAS_CODEBRIX_WINUI
using Microsoft.UI.Input;
#else
using Windows.Devices.Input;
using Windows.UI.Input;
#endif

namespace Microsoft.UI.Xaml
{
	partial class UIElement
	{
		internal void UpdateHitTest()
		{
			this.CoerceValue(HitTestVisibilityProperty);
		}

		/// <summary>
		/// Represents the final calculated hit-test visibility of the element.
		/// </summary>
		/// <remarks>
		/// This property should never be directly set, and its value should always be calculated through coercion (see <see cref="CoerceHitTestVisibility(DependencyObject, object, bool)"/>.
		/// </remarks>
		[GeneratedDependencyProperty(DefaultValue = HitTestability.Collapsed, CoerceCallback = true, Options = FrameworkPropertyMetadataOptions.Inherits)]
		internal static DependencyProperty HitTestVisibilityProperty { get; } = CreateHitTestVisibilityProperty();

		internal HitTestability HitTestVisibility
		{
			get => GetHitTestVisibilityValue();
			set => SetHitTestVisibilityValue(value);
		}

		/// <summary>
		/// This calculates the final hit-test visibility of an element.
		/// </summary>
		/// <returns></returns>
		private object CoerceHitTestVisibility(object baseValue)
		{
			if (this is RootVisual or XamlIslandRoot)
			{
				return HitTestability.Visible;
			}

			// The HitTestVisibilityProperty is never set directly. This means that baseValue is always the result of the parent's CoerceHitTestVisibility.
			var parentValue = baseValue == DependencyProperty.UnsetValue
				? HitTestability.Collapsed
				: (HitTestability)baseValue;

			// If the parent is collapsed, we should be collapsed as well. This takes priority over everything else, even if we would be visible otherwise.
			if (parentValue == HitTestability.Collapsed)
			{
				return HitTestability.Collapsed;
			}

			// If we're not locally hit-test visible, visible, or enabled, we should be collapsed. Our children will be collapsed as well.
			if (
#if __CODEBRIX_DESKTOP__
				IsVisualPresentationSuppressed ||
#endif
#if false
				!(IsLoaded || HtmlTagIsSvg) ||
#else
				!IsLoaded ||
#endif
				!IsHitTestVisible || Visibility != Visibility.Visible || !IsEnabledOverride())
			{
				return HitTestability.Collapsed;
			}

#if false
			// Special case for external html element, we are always considering them as hit testable.
			if (HtmlTagIsExternallyDefined && !FeatureConfiguration.FrameworkElement.UseLegacyHitTest)
			{
				return HitTestability.Visible;
			}
#endif

			// If we're not hit (usually means we don't have a Background/Fill), we're invisible. Our children will be visible or not, depending on their state.
			// Element handler seam: an element whose handler owns the visuals has no painted background of its own (its
			// template is suppressed), so it is hit-testable and UIElement.HitTest asks the handler (hook H8).
			if (!IsViewHit() && !(AreHandlersActive && HasHandlerCapability(CodeBrix.Platform.UI.Contracts.ElementHandlerCapabilities.OwnsVisuals)))
			{
				return HitTestability.Invisible;
			}

			// If we're not collapsed or invisible, we can be targeted by hit-testing. This means that we can be the source of pointer events.
			return HitTestability.Visible;
		}
	}
}
#endif
