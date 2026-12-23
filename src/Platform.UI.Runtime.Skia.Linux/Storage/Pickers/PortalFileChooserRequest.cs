using System.Globalization;
using System.Text;
using CodeBrix.Platform.Foundation.Logging;
using CodeBrix.Platform.LinuxDBus;

namespace CodeBrix.Platform.UI.Runtime.Skia.Linux;

/// <summary>
/// What a file dialog of the desktop portal is asked for. Pure: it talks to nobody.
/// </summary>
/// <param name="Method">The portal's method.</param>
/// <param name="Title">The dialog's title.</param>
/// <param name="AcceptLabel">The text of the button that accepts.</param>
/// <param name="Filters">The file types to choose from: a name and its patterns each.</param>
/// <param name="CurrentFolder">The folder the dialog starts in, or an empty string.</param>
/// <remarks>https://flatpak.github.io/xdg-desktop-portal/docs/doc-org.freedesktop.portal.FileChooser.html</remarks>
internal sealed record PortalFileChooserRequest(
	string Method,
	string Title,
	string AcceptLabel,
	IReadOnlyList<(string Name, IReadOnlyList<string> Patterns)> Filters,
	string CurrentFolder)
{
	/// <summary>The method that opens files or folders.</summary>
	internal const string OpenFile = "OpenFile";

	/// <summary>The method that names a file to save.</summary>
	internal const string SaveFile = "SaveFile";

	/// <summary>Whether several files can be chosen. For <see cref="OpenFile"/>.</summary>
	internal bool IsMultiple { get; init; }

	/// <summary>Whether folders are chosen instead of files. For <see cref="OpenFile"/>.</summary>
	internal bool IsDirectory { get; init; }

	/// <summary>The file name the dialog suggests, or an empty string. For <see cref="SaveFile"/>.</summary>
	internal string SuggestedName { get; init; } = "";

	/// <summary>The request as the portal's options.</summary>
	/// <param name="handleToken">The last part of the request's object path.</param>
	/// <returns>The options.</returns>
	internal Dictionary<string, VariantValue> ToOptions(string handleToken)
	{
		var filters = new Array<Struct<string, Array<Struct<uint, string>>>>();
		foreach (var (name, patterns) in Filters)
		{
			// 0: a glob pattern, not a MIME type.
			filters.Add(Struct.Create(name, new Array<Struct<uint, string>>(patterns.Select(static pattern => Struct.Create(0u, pattern)))));
		}

		var options = new Dictionary<string, VariantValue>
		{
			["handle_token"] = handleToken,
			["accept_label"] = AcceptLabel,
			["filters"] = filters,
		};

		if (CurrentFolder.Length > 0)
		{
			// A path is bytes with a zero at the end.
			options["current_folder"] = VariantValue.Array(Encoding.UTF8.GetBytes(CurrentFolder + "\0"));
		}

		if (Method == OpenFile)
		{
			options["multiple"] = IsMultiple;
			options["directory"] = IsDirectory;
		}
		else
		{
			options["current_name"] = SuggestedName;
		}

		return options;
	}

	/// <summary>
	/// The filters for a list of file extensions. Each is a choice of its own, because there is no name for all together.
	/// </summary>
	/// <param name="extensions">The extensions, such as <c>.png</c>, or <c>*</c>. A bad one is reported and left out.</param>
	/// <returns>The filters.</returns>
	internal static IReadOnlyList<(string Name, IReadOnlyList<string> Patterns)> ToFilters(IEnumerable<string?> extensions)
	{
		var filters = new List<(string, IReadOnlyList<string>)>();
		foreach (var extension in extensions.Distinct())
		{
			if (extension == "*")
			{
				filters.Add(("All Files", ["*"]));
			}
			else if (IsExtension(extension))
			{
				filters.Add(($"{extension![1..].ToUpperInvariant()} Files", [$"*{extension}"]));
			}
			else if (extension is not null)
			{
				typeof(PortalFileChooserRequest).LogError()?.Error($"Skipping invalid file extension filter: '{extension}'");
			}
		}

		return filters;
	}

	/// <summary>The filters for named groups of file extensions.</summary>
	/// <param name="choices">The groups. A bad extension is reported and left out.</param>
	/// <returns>The filters.</returns>
	internal static IReadOnlyList<(string Name, IReadOnlyList<string> Patterns)> ToFilters(IEnumerable<KeyValuePair<string, IList<string>>> choices)
	{
		var filters = new List<(string, IReadOnlyList<string>)>();
		foreach (var (name, extensions) in choices)
		{
			foreach (var extension in extensions.Where(static extension => !IsExtension(extension)))
			{
				typeof(PortalFileChooserRequest).LogError()?.Error($"Skipping invalid file extension filter: '{extension}'");
			}

			filters.Add((name, [.. extensions.Where(IsExtension).Select(static extension => $"*{extension}")]));
		}

		return filters;
	}

	/// <summary>The portal's name for an X11 window.</summary>
	/// <param name="window">The window's id.</param>
	/// <returns>The parent for the dialog.</returns>
	internal static string X11Parent(ulong window) => string.Create(CultureInfo.InvariantCulture, $"x11:{window:X}");

	/// <summary>The portal's name for a Wayland window.</summary>
	/// <param name="handle">The handle the compositor exported for it, or null when it exports none.</param>
	/// <returns>The parent for the dialog; empty for a dialog without one.</returns>
	internal static string WaylandParent(string? handle) => string.IsNullOrEmpty(handle) ? "" : $"wayland:{handle}";

	/// <summary>
	/// The real file-system paths for the portal's answer: "My Models", not "My%20Models".
	/// </summary>
	/// <param name="uris">The <c>file://</c> URIs.</param>
	/// <returns>The paths.</returns>
	internal static IReadOnlyList<string> ToPaths(IEnumerable<string> uris) => [.. uris.Select(static uri => new Uri(uri).LocalPath)];

	private static bool IsExtension(string? extension)
		=> extension is ['.', _, ..] && extension.Skip(1).All(char.IsLetterOrDigit);
}
