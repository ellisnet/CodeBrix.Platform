#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Xml;

namespace CodeBrix.Platform.UI.SourceGenerators.XamlGenerator; //Was previously: Uno.UI.SourceGenerators.XamlGenerator

internal class XamlFileParserContext(string file)
{
	private readonly List<XamlParsingException> _errors = new();

	private readonly HashSet<string> _formerConditionalPrefixes = new();

	public void ReportError(string message, int lineNumber, int linePosition, Exception? inner = null)
		=> _errors.Add(new XamlParsingException(message, inner, lineNumber, linePosition, file));

	/// <summary>
	/// Reports CBX0009 for the first use of a former conditional prefix in the file.
	/// </summary>
	public void ReportFormerConditionalPrefix(string prefix, string newPrefix, IXmlLineInfo? position)
	{
		if (_formerConditionalPrefixes.Add(prefix))
		{
			_errors.Add(new XamlParsingException(
				$"'{Path.GetFileName(file)}' uses the XAML prefix '{prefix}:', which was a conditional prefix and is now '{newPrefix}:'. "
				+ $"Write '{newPrefix}:', with xmlns:desktop=\"http://codebrix.platform/desktop\" for 'desktop:', or give a namespace of your own another prefix.",
				null,
				position?.LineNumber ?? 1,
				position?.LinePosition ?? 1,
				file,
				XamlCodeGenerationDiagnostics.FormerConditionalPrefixRule));
		}
	}

	public ImmutableArray<XamlParsingException> GetErrors()
		=> _errors.ToImmutableArray();
}
