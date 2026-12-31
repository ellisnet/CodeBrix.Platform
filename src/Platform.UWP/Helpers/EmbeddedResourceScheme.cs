#nullable enable

using System;
using System.IO;
using System.Reflection;
using Windows.ApplicationModel;

namespace CodeBrix.Platform.Helpers;

/// <summary>
/// The <c>embedded://</c> URI scheme: names a file compiled into an assembly (a manifest resource) as
/// <c>embedded://AssemblyName/Manifest.Resource.Name</c>. The framework's image sources open their data through it.
/// </summary>
/// <remarks>
/// The host is the assembly's simple name; a <c>.</c> as the host is the application's own assembly (the one that
/// holds its Application class). The token <c>(assembly)</c> in the resource name is replaced by the name of the
/// assembly, and percent-escapes in the resource name are undone. The rest of the resource name is matched exactly,
/// with its letter case.
/// </remarks>
public static class EmbeddedResourceScheme
{
	private const string Scheme = "embedded";
	private const string ApplicationAssemblyHost = ".";
	private const string AssemblyNameToken = "(assembly)";

	/// <summary>
	/// Returns whether <paramref name="uri"/> is an <c>embedded://</c> URI. Whether the resource exists is not checked.
	/// </summary>
	/// <param name="uri">The URI to test; <see langword="null"/> and a relative URI are not.</param>
	/// <returns><see langword="true"/> when the URI has the scheme <c>embedded</c>.</returns>
	public static bool IsResourceUri(Uri? uri)
		=> uri is { IsAbsoluteUri: true } && uri.Scheme.Equals(Scheme, StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Opens the resource an <c>embedded://</c> URI names.
	/// </summary>
	/// <param name="uri">The <c>embedded://</c> URI.</param>
	/// <returns>A readable stream over the resource, which the caller disposes.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="uri"/> is not an <c>embedded://</c> URI.</exception>
	/// <exception cref="FileNotFoundException">The assembly cannot be loaded, or it has no such resource. The message
	/// names both.</exception>
	public static Stream OpenRead(Uri uri)
		=> OpenRead(uri, Package.EntryAssembly);

	/// <summary>
	/// <see cref="OpenRead(Uri)"/>, with the application's own assembly given.
	/// </summary>
	/// <param name="uri">The <c>embedded://</c> URI.</param>
	/// <param name="applicationAssembly">The assembly a <c>.</c> host names, or <see langword="null"/> when no
	/// application was created.</param>
	/// <returns>A readable stream over the resource.</returns>
	internal static Stream OpenRead(Uri uri, Assembly? applicationAssembly)
	{
		ArgumentNullException.ThrowIfNull(uri);

		if (!IsResourceUri(uri))
		{
			throw new ArgumentException($"[{uri}] is not an {Scheme}:// URI.", nameof(uri));
		}

		var path = uri.AbsolutePath;
		var resourceName = path.Length > 0 ? Uri.UnescapeDataString(path.AsSpan(1)) : path;

		var assembly = GetAssembly(uri, resourceName, applicationAssembly);
		var assemblyName = assembly.GetName().Name;
		resourceName = resourceName.Replace(AssemblyNameToken, assemblyName, StringComparison.Ordinal);

		var stream = resourceName.Length > 0 ? assembly.GetManifestResourceStream(resourceName) : null;
		return stream
			?? throw new FileNotFoundException($"Unable to find an embedded resource named '{resourceName}' in the assembly '{assemblyName}'.", resourceName);
	}

	private static Assembly GetAssembly(Uri uri, string resourceName, Assembly? applicationAssembly)
	{
		// Uri.Host is lower-cased. The loader of the desktop runtime ignores the letter case of a simple name; the name is
		// passed on as written for a loader that does not.
		var name = InstalledPackagePath.GetWrittenHost(uri);

		if (name == ApplicationAssemblyHost)
		{
			return applicationAssembly
				?? throw new FileNotFoundException($"Unable to find the embedded resource '{resourceName}' in the application's own assembly ('{name}'): no application was created.", resourceName);
		}

		if (name.Length == 0)
		{
			throw new FileNotFoundException($"Unable to find the embedded resource '{resourceName}': the URI [{uri}] names no assembly.", resourceName);
		}

		try
		{
			return Assembly.Load(name);
		}
		catch (Exception e) when (e is FileNotFoundException or FileLoadException or BadImageFormatException)
		{
			throw new FileNotFoundException($"Unable to find the embedded resource '{resourceName}': the assembly '{name}' cannot be loaded.", resourceName, e);
		}
	}
}
