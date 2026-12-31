using System;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;

namespace CodeBrix.Platform.UI.CommandBar.Tests;

/// <summary>
/// Puts the application data folders of this host-free test process under a per-process temporary folder.
/// </summary>
/// <remarks>
/// The desktop derives their usual place from the application's package identity, which a head sets up; without one it
/// refuses. The override has to be in place before anything touches <c>ApplicationData</c>, hence a module initializer.
/// A folder is created when a test first asks for it, and the root is removed when the process ends.
/// A copy of src/Platform.UI.Headless.Tests/ApplicationDataInitializer.cs, names changed.
/// </remarks>
internal static class ApplicationDataInitializer
{
	private static readonly string Root = Path.Combine(
		Path.GetTempPath(),
		"CodeBrix.Platform.UI.CommandBar.Tests",
		Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

	[ModuleInitializer]
	internal static void Initialize()
	{
		WinRTFeatureConfiguration.ApplicationData.ApplicationDataPathOverride = Path.Combine(Root, "Data");
		WinRTFeatureConfiguration.ApplicationData.TemporaryFolderPathOverride = Path.Combine(Root, "Temporary");
		WinRTFeatureConfiguration.ApplicationData.LocalCacheFolderPathOverride = Path.Combine(Root, "Cache");

		AppDomain.CurrentDomain.ProcessExit += static (_, _) =>
		{
			if (Directory.Exists(Root))
			{
				Directory.Delete(Root, recursive: true);
			}
		};
	}
}
