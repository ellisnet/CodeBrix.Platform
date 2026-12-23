using CodeBrix.Platform.PackageDependencyValidator.Models;

namespace CodeBrix.Platform.PackageDependencyValidator.Validation;

/// <summary>
/// Compares what a .nuspec DECLARES against what the project(s) it packs actually REFERENCE.
/// </summary>
/// <remarks>
/// No package feed is contacted, and no opinion is formed about whether a version is the newest
/// available. Choosing versions is the maintainer's job, done in Visual Studio; this gate only
/// guarantees that nothing downstream silently states a DIFFERENT version than the one that was
/// chosen, that no package uses a name the package map restricts, and that a package declares
/// what its own assemblies reference.
/// </remarks>
public sealed class DependencyValidator
{
	private readonly PackageMap _map;

	/// <summary>Creates a validator over the supplied package map.</summary>
	public DependencyValidator(PackageMap map) => _map = map;

	/// <summary>
	/// Validates one package. <paramref name="declared"/> is the nuspec's dependency set,
	/// <paramref name="referenced"/> the union of the packed projects' PackageReferences.
	/// </summary>
	public IReadOnlyList<Finding> Validate(
		MappedPackage package,
		IReadOnlyDictionary<string, string> declared,
		IReadOnlyDictionary<string, string> referenced,
		IReadOnlyCollection<string> requiredFromProjectReferences)
	{
		var findings = new List<Finding>();

		foreach (var (id, declaredVersion) in declared)
		{
			if (!referenced.TryGetValue(id, out var referencedVersion))
			{
				if (!package.AllowedExtraDependencies.Contains(id, StringComparer.OrdinalIgnoreCase)
					&& !requiredFromProjectReferences.Contains(id, StringComparer.OrdinalIgnoreCase))
				{
					findings.Add(new Finding(
						FindingSeverity.Warning,
						package.PackageId,
						id,
						$"nuspec declares a dependency on '{id}' ({Describe(declaredVersion)}), but no project "
						+ "packed by this package has a PackageReference to it. Either it is stale and should be "
						+ "removed, or it should be listed in allowedExtraDependencies with a reason."));
				}

				continue;
			}

			if (NuspecReader.IsToken(declaredVersion))
			{
				// A pack-time token is substituted by the driver from this same PackageReference
				// value, so there is nothing to disagree about.
				continue;
			}

			if (!string.Equals(declaredVersion, referencedVersion, StringComparison.OrdinalIgnoreCase))
			{
				findings.Add(new Finding(
					FindingSeverity.Error,
					package.PackageId,
					id,
					$"VERSION MISMATCH on '{id}': the nuspec declares {declaredVersion} but the packed "
					+ $"project(s) reference {referencedVersion}. The .csproj is authoritative — the nuspec "
					+ "must not state a different version."));
			}
		}

		foreach (var (id, referencedVersion) in referenced)
		{
			if (declared.ContainsKey(id)
				|| package.AllowedMissingDependencies.Contains(id, StringComparer.OrdinalIgnoreCase))
			{
				continue;
			}

			findings.Add(new Finding(
				FindingSeverity.Error,
				package.PackageId,
				id,
				$"MISSING DEPENDENCY '{id}' {referencedVersion}: a project packed by this package "
				+ "references it, but the nuspec does not declare it, so consumers will not receive it. "
				+ "Add the dependency, or list it in allowedMissingDependencies with a reason."));
		}

		return findings;
	}

	/// <summary>
	/// Verifies dependencies that arrive through a ProjectReference to a sibling package.
	/// </summary>
	/// <remarks>
	/// Only EXISTENCE is checked, never the version: these are family packages whose version is
	/// stamped at pack time from the shared $codebrixversion$ token, so there is no independently
	/// authored version that could disagree.
	/// </remarks>
	public IReadOnlyList<Finding> ValidateProjectReferenceDependencies(
		MappedPackage package,
		IReadOnlyDictionary<string, string> declared,
		IReadOnlyCollection<string> requiredFromProjectReferences)
	{
		var findings = new List<Finding>();

		foreach (var id in requiredFromProjectReferences)
		{
			if (declared.ContainsKey(id)
				|| package.AllowedMissingDependencies.Contains(id, StringComparer.OrdinalIgnoreCase))
			{
				continue;
			}

			findings.Add(new Finding(
				FindingSeverity.Error,
				package.PackageId,
				id,
				$"MISSING DEPENDENCY '{id}': a project packed by this package has a ProjectReference to "
				+ "a project that ships in that package, so the assemblies here bind against it, but the "
				+ "nuspec does not declare it. Consumers who do not happen to reference it some other way "
				+ "will fail at runtime. Add the dependency, or list it in allowedMissingDependencies."));
		}

		return findings;
	}

	/// <summary>
	/// Verifies that <paramref name="packageId"/> uses none of the names the package map restricts.
	/// </summary>
	/// <param name="packageId">The package being checked.</param>
	/// <param name="names">Dependency ids, PackageReference ids or assembly names.</param>
	/// <param name="where">What the names are, for the message.</param>
	public IReadOnlyList<Finding> ValidateRestrictions(string packageId, IEnumerable<string> names, string where)
	{
		var findings = new List<Finding>();

		foreach (var name in names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
		{
			var restriction = _map.RestrictedPackages.FirstOrDefault(r => r.Matches(name));

			if (restriction is null
				|| restriction.AllowedIn.Contains(packageId, StringComparer.OrdinalIgnoreCase))
			{
				continue;
			}

			var exception = restriction.AllowedIn.Count == 0
				? "no package of the family may"
				: $"only {string.Join(", ", restriction.AllowedIn)} may";

			findings.Add(new Finding(
				FindingSeverity.Error,
				packageId,
				name,
				$"RESTRICTED '{name}' ({where}): {exception} use it (restrictedPackages in the package map)."));
		}

		return findings;
	}

	/// <summary>
	/// Verifies that a produced package declares the packages its own assemblies need: for every assembly name listed
	/// in the map's assemblyPackages, a package that ships an assembly referencing it must declare the package itself.
	/// Arriving through another package is not enough.
	/// </summary>
	public IReadOnlyList<Finding> ValidateAssemblyReferences(
		string packageId,
		IReadOnlyDictionary<string, string> declared,
		IReadOnlyDictionary<string, SortedSet<string>> assemblyReferences)
	{
		var findings = new List<Finding>();

		foreach (var (assemblyName, requiredPackage) in _map.AssemblyPackages)
		{
			var users = assemblyReferences
				.Where(a => a.Value.Contains(assemblyName))
				.Select(a => a.Key)
				.ToList();

			if (users.Count == 0 || declared.ContainsKey(requiredPackage))
			{
				continue;
			}

			findings.Add(new Finding(
				FindingSeverity.Error,
				packageId,
				requiredPackage,
				$"MISSING DEPENDENCY '{requiredPackage}': {string.Join(", ", users)} in this package reference(s) "
				+ $"the assembly '{assemblyName}', but the package does not declare it."));
		}

		return findings;
	}

	/// <summary>
	/// Verifies that a package named after the version of a package it wraps really carries that version. A further
	/// version segment is allowed: it is for fixes to the package itself between two versions of what it wraps.
	/// </summary>
	public IReadOnlyList<Finding> ValidateVersionFollows(
		MappedPackage package,
		string packageVersion,
		IReadOnlyDictionary<string, string> referenced)
	{
		if (package.VersionFollows is not { Length: > 0 } followed)
		{
			return [];
		}

		var expected = referenced.GetValueOrDefault(followed, "");

		return expected.Length > 0
			&& (packageVersion == expected || packageVersion.StartsWith(expected + ".", StringComparison.Ordinal))
			? []
			: [new Finding(
				FindingSeverity.Error,
				package.PackageId,
				followed,
				$"VERSION MISMATCH: this package carries the version of the '{followed}' it wraps, which its project(s) "
				+ $"reference at {Describe(expected)}, but its own version is {Describe(packageVersion)}.")];
	}

	private static string Describe(string version)
		=> string.IsNullOrWhiteSpace(version) ? "no version" : version;
}
