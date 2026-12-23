using System.Text.Json.Serialization;

namespace CodeBrix.Platform.PackageDependencyValidator.Models;

/// <summary>
/// The contents of build/nuget/package-dependency-map.json: which .nuspec packs which
/// project(s), plus the deliberate exceptions.
/// </summary>
public sealed class PackageMap
{
	/// <summary>
	/// Packages and assemblies the family may not use, each with the packages that are the exception. The FIRST entry
	/// whose pattern matches a name decides.
	/// </summary>
	[JsonPropertyName("restrictedPackages")]
	public List<RestrictedPackage> RestrictedPackages { get; set; } = new();

	/// <summary>
	/// Assembly name -&gt; the package that must be declared as a dependency by every package shipping an assembly that
	/// references it.
	/// </summary>
	[JsonPropertyName("assemblyPackages")]
	public Dictionary<string, string> AssemblyPackages { get; set; } = new();

	/// <summary>The nuspec-driven packages that are checked.</summary>
	[JsonPropertyName("packages")]
	public List<MappedPackage> Packages { get; set; } = new();

	/// <summary>
	/// Repo-relative project path -&gt; the package that project ships in. Lets the gate see
	/// dependencies that arrive through a ProjectReference to a SIBLING package rather than
	/// through a PackageReference.
	/// </summary>
	[JsonPropertyName("projectPackages")]
	public Dictionary<string, string> ProjectPackages { get; set; } = new();
}

/// <summary>One name the family may not use as a dependency or as an assembly reference.</summary>
public sealed class RestrictedPackage
{
	/// <summary>
	/// The package id or assembly name. A trailing <c>.*</c> stands for every longer name that starts with what is
	/// before it: <c>SkiaSharp.*</c> matches <c>SkiaSharp.HarfBuzz</c>, not <c>SkiaSharp</c>.
	/// </summary>
	[JsonPropertyName("name")]
	public string Name { get; set; } = "";

	/// <summary>The packages of the family that may use it. Empty: none may.</summary>
	[JsonPropertyName("allowedIn")]
	public List<string> AllowedIn { get; set; } = new();

	/// <summary>Whether <paramref name="name"/> is the restricted name, or one of the names its pattern stands for.</summary>
	public bool Matches(string name)
		=> Name.EndsWith(".*", StringComparison.Ordinal)
			? name.StartsWith(Name[..^1], StringComparison.OrdinalIgnoreCase)
			: string.Equals(name, Name, StringComparison.OrdinalIgnoreCase);
}

/// <summary>One nuspec-driven package and the projects whose output it packs.</summary>
public sealed class MappedPackage
{
	/// <summary>The produced NuGet package id.</summary>
	[JsonPropertyName("packageId")]
	public string PackageId { get; set; } = "";

	/// <summary>File name of the .nuspec, relative to build/nuget.</summary>
	[JsonPropertyName("nuspec")]
	public string Nuspec { get; set; } = "";

	/// <summary>Repo-relative paths of the project(s) this package packs.</summary>
	[JsonPropertyName("projects")]
	public List<string> Projects { get; set; } = new();

	/// <summary>
	/// A package id whose version this package's own version must carry, or null when the package carries the shared
	/// family version.
	/// </summary>
	[JsonPropertyName("versionFollows")]
	public string? VersionFollows { get; set; }

	/// <summary>
	/// Package ids the nuspec declares on purpose even though no packed project has a matching
	/// PackageReference — e.g. dependencies that arrive through a ProjectReference to a sibling
	/// package. Each entry must carry a reason in the map file's comment block.
	/// </summary>
	[JsonPropertyName("allowedExtraDependencies")]
	public List<string> AllowedExtraDependencies { get; set; } = new();

	/// <summary>
	/// Package ids a packed project references but the nuspec deliberately does NOT declare —
	/// e.g. packages guaranteed to arrive via the platform head package.
	/// </summary>
	[JsonPropertyName("allowedMissingDependencies")]
	public List<string> AllowedMissingDependencies { get; set; } = new();
}
