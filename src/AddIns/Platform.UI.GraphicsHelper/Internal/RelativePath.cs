using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>
/// A relative path to a file, as a .gltf or a .gltfjson writes it, and the name the build gives the file as an embedded
/// resource.
/// </summary>
internal sealed class RelativePath : IEquatable<RelativePath>
{
	private RelativePath(int levelsUp, string[] segments)
	{
		LevelsUp = levelsUp;
		Segments = segments;
	}

	/// <summary>How many folders the path goes up first.</summary>
	internal int LevelsUp { get; }

	/// <summary>The folders and, last, the file name; never empty.</summary>
	internal string[] Segments { get; }

	/// <summary>Reads a path. A backslash counts as a slash; <c>.</c> and <c>..</c> are resolved.</summary>
	/// <param name="path">The path, without percent-escapes.</param>
	/// <returns>The path, or null when it is not a relative path to a file.</returns>
	internal static RelativePath Parse(string path)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return null;
		}

		path = path.Replace('\\', '/');
		if (path[0] == '/' || path[^1] == '/' || path.Contains("://", StringComparison.Ordinal))
		{
			return null;
		}

		var levelsUp = 0;
		var segments = new List<string>();
		foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
		{
			if (segment == "..")
			{
				if (segments.Count > 0)
				{
					segments.RemoveAt(segments.Count - 1);
				}
				else
				{
					levelsUp++;
				}
			}
			else if (segment != ".")
			{
				segments.Add(segment);
			}
		}

		return segments.Count == 0 || path.EndsWith("/..", StringComparison.Ordinal) || path.EndsWith("/.", StringComparison.Ordinal)
			? null
			: new RelativePath(levelsUp, segments.ToArray());
	}

	/// <summary>
	/// The end of the resource name the build gives a file at this path: the folders by the build's rule and the file name as it
	/// is, joined with dots. (<c>two parts/1st/a-b.bin</c> is <c>two_parts._1st.a-b.bin</c>.)
	/// </summary>
	/// <returns>The end of the name.</returns>
	internal string ToResourceNameEnd() => string.Join('.', Segments[..^1].Select(ToResourceFolderName).Append(Segments[^1]));

	/// <inheritdoc/>
	public bool Equals(RelativePath other) => other is not null && LevelsUp == other.LevelsUp && Segments.AsSpan().SequenceEqual(other.Segments);

	/// <inheritdoc/>
	public override bool Equals(object obj) => Equals(obj as RelativePath);

	/// <inheritdoc/>
	public override int GetHashCode() => HashCode.Combine(LevelsUp, string.Join('/', Segments));

	/// <inheritdoc/>
	public override string ToString() => string.Concat(Enumerable.Repeat("../", LevelsUp)) + string.Join('/', Segments);

	// What the build does with a folder's name (MSBuild's CreateManifestResourceName task, for a file that is not a .resx): each
	// part between dots becomes an identifier, and a name that is nothing but "_" is doubled. EmbeddedResourceNamesTests holds
	// this against the names the build really gives.
	private static string ToResourceFolderName(string folder)
	{
		var name = string.Join('.', folder.Split('.').Select(ToIdentifier));
		return name == "_" ? "__" : name;
	}

	private static string ToIdentifier(string part)
	{
		if (part.Length == 0)
		{
			return part;
		}

		var identifier = new StringBuilder(part.Length + 1);
		if (!char.IsLetter(part[0]) && char.GetUnicodeCategory(part[0]) != UnicodeCategory.ConnectorPunctuation)
		{
			// A character that may stand in an identifier but not begin one keeps its place behind the underscore.
			identifier.Append('_');
			if (IsIdentifierPart(part[0]))
			{
				identifier.Append(part[0]);
			}
		}
		else
		{
			identifier.Append(part[0]);
		}

		foreach (var character in part.AsSpan(1))
		{
			identifier.Append(IsIdentifierPart(character) ? character : '_');
		}

		return identifier.ToString();
	}

	private static bool IsIdentifierPart(char character) =>
		char.IsLetterOrDigit(character) || char.GetUnicodeCategory(character) is UnicodeCategory.ConnectorPunctuation
			or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
}
