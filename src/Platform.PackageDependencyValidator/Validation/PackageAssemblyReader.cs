using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace CodeBrix.Platform.PackageDependencyValidator.Validation;

/// <summary>Reads which assemblies the managed assemblies inside a produced .nupkg reference.</summary>
public static class PackageAssemblyReader
{
	/// <summary>
	/// Returns path in the package -&gt; the names of the assemblies it references, for every managed .dll in the
	/// package. The metadata is only read; no assembly is loaded.
	/// </summary>
	public static Dictionary<string, SortedSet<string>> ReadReferences(string nupkgPath)
	{
		var result = new Dictionary<string, SortedSet<string>>(StringComparer.OrdinalIgnoreCase);

		using var archive = ZipFile.OpenRead(nupkgPath);

		foreach (var entry in archive.Entries.Where(e => e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
		{
			using var content = new MemoryStream();

			using (var stream = entry.Open())
			{
				stream.CopyTo(content);
			}

			content.Position = 0;

			using var peReader = new PEReader(content);

			if (!peReader.HasMetadata)
			{
				continue; // a native library
			}

			var metadata = peReader.GetMetadataReader();

			result[entry.FullName] = new SortedSet<string>(
				metadata.AssemblyReferences.Select(h => metadata.GetString(metadata.GetAssemblyReference(h).Name)),
				StringComparer.OrdinalIgnoreCase);
		}

		return result;
	}
}
