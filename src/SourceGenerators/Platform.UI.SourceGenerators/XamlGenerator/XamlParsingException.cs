#nullable enable

using System;
using System.Runtime.Serialization;
using Microsoft.CodeAnalysis;

namespace CodeBrix.Platform.UI.SourceGenerators.XamlGenerator //Was previously: Uno.UI.SourceGenerators.XamlGenerator
{
	/// <summary>
	/// Defines a XAML parsing exception to be raised from the generator
	/// </summary>
	[Serializable]
	internal class XamlParsingException : Exception, IXamlLocation
	{
		public XamlParsingException(string message, Exception? innerException, int lineNumber, int linePosition, string filePath, DiagnosticDescriptor? descriptor = null) : base(message, innerException)
		{
			LineNumber = lineNumber;
			LinePosition = linePosition;
			FilePath = filePath;
			Descriptor = descriptor ?? XamlCodeGenerationDiagnostics.GenericXamlErrorRule;
		}

		public int LineNumber { get; }
		public int LinePosition { get; }
		public string FilePath { get; }

		/// <summary>
		/// The diagnostic the error is reported as.
		/// </summary>
		public DiagnosticDescriptor Descriptor { get; }
	}
}
