#nullable enable

using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace CodeBrix.Platform.UI.CommandBar.Tests;

//An application head normally installs the dispatcher overrides at startup; a host-free test
//process has no head, so this installs inert ones. Copied from the SkiaSharp.Views add-in's suite
//(src/AddIns/CodeBrix.Platform.SkiaSharp.Views.Tests/DispatcherInitializer.cs), namespace changed.
//Reflection is used deliberately: a test-only concern should not widen the framework's internal
//surface with another InternalsVisibleTo grant.

/// <summary>
/// Installs host-free dispatcher overrides so the add-in's XAML controls (ToolBar, ToolButton and
/// the rest, all dependency objects) can be constructed in a test process with no application
/// head.
/// </summary>
/// <remarks>
/// <para>
/// Every thread reports that it has dispatcher access, and dispatched work runs inline. That is
/// the right semantic for unit tests, which are synchronous and assert on immediate effects - a
/// property set in a test is seen by the control's changed handler before the setter returns,
/// rather than on some later dispatcher turn that never comes.
/// </para>
/// <para>
/// It says nothing about where AWAITED work continues: that needs a synchronization context, which
/// the parallelization settings in AssemblyInfo.cs give every test.
/// </para>
/// </remarks>
internal static class DispatcherInitializer
{
	[ModuleInitializer]
	internal static void Initialize()
	{
		// The Skia assemblies register their implementations of the framework's platform contracts from a
		// bootstrap. A head's host runs it before anything else; a host-free test process has no head, so it
		// runs it here, first thing (the Skia assemblies' module initializers stay as a fallback).
		var bootstrapType = Type.GetType("CodeBrix.Platform.UI.Desktop.DesktopPlatformBootstrap, CodeBrix.Platform.UI");
		var ensureRegistered = bootstrapType?.GetMethod("EnsureRegistered", BindingFlags.NonPublic | BindingFlags.Static);
		if (ensureRegistered is null)
		{
			throw new InvalidOperationException(
				"Could not find DesktopPlatformBootstrap.EnsureRegistered in CodeBrix.Platform.UI. The test "
				+ "project's platform bootstrap needs updating to match the framework.");
		}

		ensureRegistered.Invoke(null, null);

		var dispatcherType = Type.GetType(
			"CodeBrix.Platform.UI.Dispatching.Desktop.DispatcherPumpDesktopPlatform, CodeBrix.Platform.UI.Dispatching");
		if (dispatcherType is null)
		{
			throw new InvalidOperationException(
				"Could not find DispatcherPumpDesktopPlatform in CodeBrix.Platform.UI.Dispatching. The test "
				+ "project's dispatcher bootstrap needs updating to match the framework.");
		}

		var hasAccessField = dispatcherType.GetField(
			"HasThreadAccessOverride", BindingFlags.NonPublic | BindingFlags.Static);
		var dispatchField = dispatcherType.GetField(
			"DispatchOverride", BindingFlags.NonPublic | BindingFlags.Static);
		if (hasAccessField is null || dispatchField is null)
		{
			throw new InvalidOperationException(
				"DispatcherPumpDesktopPlatform no longer exposes HasThreadAccessOverride/DispatchOverride. "
				+ "The test project's dispatcher bootstrap needs updating to match the framework.");
		}

		if (hasAccessField.GetValue(null) is null)
		{
			hasAccessField.SetValue(null, (Func<bool>)(static () => true));
		}

		if (dispatchField.GetValue(null) is null)
		{
			// DispatchOverride is Action<Action, NativeDispatcherPriority>; the enum is internal,
			// so the delegate is bound through a generic method instantiated with it.
			var priorityType = dispatchField.FieldType.GetGenericArguments()[1];
			var dispatchMethod = typeof(DispatcherInitializer)
				.GetMethod(nameof(DispatchInline), BindingFlags.NonPublic | BindingFlags.Static)!
				.MakeGenericMethod(priorityType);
			dispatchField.SetValue(null, Delegate.CreateDelegate(dispatchField.FieldType, dispatchMethod));
		}
	}

	private static void DispatchInline<TPriority>(Action action, TPriority priority) => action();
}
