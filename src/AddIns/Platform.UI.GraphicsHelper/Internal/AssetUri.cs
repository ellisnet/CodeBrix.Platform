using System;
using System.IO;
using System.Reflection;
using CodeBrix.Platform.Helpers;
using Microsoft.UI.Xaml;

namespace CodeBrix.Platform.UI.Graphics.Internal;

/// <summary>The two kinds of URI that name an application asset: an embedded resource, and a file of the application package.</summary>
internal static class AssetUri
{
	private const string PackageScheme = "ms-appx";
	private const string AssemblyNameToken = "(assembly)";

	/// <summary>The extension of the JSON file that lists the files of a model.</summary>
	private const string ModelListExtension = ".gltfjson";

	/// <summary>Checks the scheme.</summary>
	/// <param name="source">The URI.</param>
	/// <returns>True for an embedded resource, false for a package file.</returns>
	/// <exception cref="NotSupportedException">It is neither.</exception>
	internal static bool IsEmbedded(Uri source)
	{
		if (EmbeddedResourceScheme.IsResourceUri(source))
		{
			return true;
		}

		if (!source.IsAbsoluteUri)
		{
			throw new NotSupportedException($"The asset URI [{source}] is relative. Name an embedded resource (embedded://AssemblyName/Resource.Name) or a file of the application package (ms-appx:///path).");
		}

		if (!source.Scheme.Equals(PackageScheme, StringComparison.OrdinalIgnoreCase))
		{
			throw new NotSupportedException($"The scheme '{source.Scheme}' of the asset URI [{source}] is not supported. Name an embedded resource (embedded://AssemblyName/Resource.Name) or a file of the application package (ms-appx:///path).");
		}

		return false;
	}

	/// <summary>Whether the URI names a .gltfjson file.</summary>
	/// <param name="source">The URI.</param>
	/// <returns>True when its path ends so.</returns>
	internal static bool IsModelList(Uri source) =>
		source.IsAbsoluteUri && source.AbsolutePath.EndsWith(ModelListExtension, StringComparison.OrdinalIgnoreCase);

	/// <summary>A short name for messages and labels: the file name, or the resource name as it is written.</summary>
	/// <param name="source">The URI.</param>
	/// <returns>The part after the last slash, without percent-escapes.</returns>
	internal static string GetFileName(Uri source)
	{
		var path = source.IsAbsoluteUri ? source.AbsolutePath : source.OriginalString;
		return Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..]);
	}

	/// <summary>
	/// The assembly and the resource name an <c>embedded://</c> URI names, by the rules of
	/// <see cref="EmbeddedResourceScheme"/>. Whether there is such a resource is not checked.
	/// </summary>
	/// <param name="source">The <c>embedded://</c> URI.</param>
	/// <returns>The assembly and the resource name.</returns>
	/// <exception cref="FileNotFoundException">The assembly cannot be loaded.</exception>
	internal static EmbeddedResource GetEmbeddedResource(Uri source)
	{
		var assembly = FindAssembly(GetWrittenHost(source));
		var name = Uri.UnescapeDataString(source.AbsolutePath.TrimStart('/'));
		return new EmbeddedResource(assembly, name.Replace(AssemblyNameToken, assembly.GetName().Name, StringComparison.Ordinal));
	}

	/// <summary>The assembly of a simple name; <c>.</c> is the application's own, the one that holds its Application class.</summary>
	/// <param name="name">The name.</param>
	/// <returns>The assembly.</returns>
	/// <exception cref="FileNotFoundException">There is none.</exception>
	internal static Assembly FindAssembly(string name)
	{
		if (name == ".")
		{
			return Application.Current?.GetType().Assembly
				?? throw new FileNotFoundException("The application's own assembly ('.') is not known: no application was created.");
		}

		try
		{
			return Assembly.Load(name);
		}
		catch (Exception e) when (e is FileNotFoundException or FileLoadException or BadImageFormatException or ArgumentException)
		{
			throw new FileNotFoundException($"The assembly '{name}' cannot be loaded.", e);
		}
	}

	/// <summary>The URI of a package file named by a path that is relative to another package file.</summary>
	/// <param name="source">The <c>ms-appx</c> URI of the other file.</param>
	/// <param name="relativePath">The path, which may go up with <c>..</c>.</param>
	/// <returns>The URI, or null when the path leaves the package.</returns>
	internal static Uri ResolvePackageFile(Uri source, RelativePath relativePath)
	{
		// Not with new Uri(base, relative): that lower-cases the host, which names a library's folder and is a folder on disk.
		var text = source.OriginalString;
		var end = text.IndexOfAny(['?', '#']);
		var folder = end < 0 ? text : text[..end];
		var root = folder.IndexOf("//", StringComparison.Ordinal) + 2;
		folder = folder[..Math.Max(folder.LastIndexOf('/'), root)];
		for (var up = 0; up < relativePath.LevelsUp; up++)
		{
			var slash = folder.LastIndexOf('/');
			if (slash <= root)
			{
				return null;
			}

			folder = folder[..slash];
		}

		return new Uri($"{folder}/{string.Join('/', Array.ConvertAll(relativePath.Segments, Uri.EscapeDataString))}");
	}

	// Uri.Host is lower-cased; the assembly's name is passed on as it is written, as EmbeddedResourceScheme does.
	private static string GetWrittenHost(Uri source)
	{
		var text = source.OriginalString;
		var start = text.IndexOf("//", StringComparison.Ordinal);
		if (start < 0)
		{
			return source.Host;
		}

		var end = text.IndexOfAny(['/', '?', '#'], start + 2);
		return end < 0 ? text[(start + 2)..] : text[(start + 2)..end];
	}
}
