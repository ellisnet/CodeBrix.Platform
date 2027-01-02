#nullable enable

using System.Text;

namespace CodeBrix.Platform.UI.SourceGenerators.XamlGenerator.Utils;

internal static class StringBuilderExtensions
{
	/// <summary>
	/// Appends the text and a LF. Unlike <see cref="StringBuilder.AppendLine(string)"/>, which ends the line with
	/// Environment.NewLine, this gives the same generated code on every OS.
	/// </summary>
	public static StringBuilder AppendLineLf(this StringBuilder builder, string text)
		=> builder.Append(text).Append('\n');
}
