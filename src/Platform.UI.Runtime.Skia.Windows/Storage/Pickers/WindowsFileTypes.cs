using CodeBrix.Platform.Foundation.Logging;

namespace CodeBrix.Platform.UI.Runtime.Skia.Windows;

/// <summary>
/// Turns the file types of the framework's pickers into the lines of Windows' file dialogs. Pure, apart from the log.
/// </summary>
internal static class WindowsFileTypes
{
	/// <summary>The lines for an open dialog: one for each type, and one for all of them.</summary>
	/// <param name="extensions">What the application asked for: extensions with their dot, or "*".</param>
	/// <returns>The lines. The first one is selected when the dialog opens.</returns>
	internal static IReadOnlyList<WindowsFileTypeFilter> ForOpening(IEnumerable<string?> extensions)
	{
		var filters = new List<WindowsFileTypeFilter>();
		var hasAny = false;
		foreach (var extension in extensions.Distinct())
		{
			if (extension is null)
			{
				continue;
			}

			if (extension == "*")
			{
				hasAny = true;
			}
			else if (IsExtension(extension))
			{
				filters.Add(new($"{extension[1..].ToUpperInvariant()} files", $"*{extension}"));
			}
			else
			{
				typeof(WindowsFileTypes).LogError()?.Error($"Skipping invalid file extension filter: '{extension}'");
			}
		}

		if (hasAny || filters.Count == 0)
		{
			filters.Insert(0, new("All files", "*"));
		}
		else if (filters.Count > 1)
		{
			filters.Insert(0, new("All files", string.Join(';', filters.Select(filter => filter.Patterns))));
		}

		return filters;
	}

	/// <summary>The lines for a save dialog.</summary>
	/// <param name="choices">What the application offers: a name and its extensions, with their dots.</param>
	/// <returns>The lines, in the application's order.</returns>
	internal static IReadOnlyList<WindowsFileTypeFilter> ForSaving(IEnumerable<KeyValuePair<string, IList<string>>> choices)
	{
		var filters = new List<WindowsFileTypeFilter>();
		foreach (var (name, extensions) in choices)
		{
			var patterns = new List<string>();
			foreach (var extension in extensions)
			{
				if (IsExtension(extension))
				{
					patterns.Add($"*{extension}");
				}
				else
				{
					typeof(WindowsFileTypes).LogError()?.Error($"Skipping invalid file extension pattern '{extension}' for '{name}'");
				}
			}

			filters.Add(new(name, string.Join(';', patterns)));
		}

		return filters;
	}

	/// <summary>The extension a saved file gets when the user types none.</summary>
	/// <param name="defaultExtension">The application's own choice, or null.</param>
	/// <param name="choices">What the application offers.</param>
	/// <returns>The extension without its dot, or null.</returns>
	internal static string? GetDefaultExtension(string? defaultExtension, IEnumerable<KeyValuePair<string, IList<string>>> choices)
	{
		var extension = !string.IsNullOrEmpty(defaultExtension) ? defaultExtension : choices.FirstOrDefault().Value?.FirstOrDefault();
		return extension is { Length: > 1 } && extension[0] == '.' ? extension[1..] : null;
	}

	private static bool IsExtension(string text) => text.Length > 0 && text[0] == '.' && text.Skip(1).All(char.IsLetterOrDigit);
}
