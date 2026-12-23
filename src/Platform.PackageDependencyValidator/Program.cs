using System.Text.Json;

using CodeBrix.ArgumentParser;

using CodeBrix.Platform.PackageDependencyValidator.Models;
using CodeBrix.Platform.PackageDependencyValidator.Validation;

// CodeBrix.Platform package dependency gate.
//
// Guarantees that a .nuspec can never state a dependency version that differs from the
// PackageReference version of the project(s) it packs. Version SELECTION is the maintainer's job
// (done in Visual Studio's Solution NuGet package view); this tool only enforces that every other
// file agrees with what was selected there. It never contacts a package feed and never forms an
// opinion about whether a version is up to date.
//
// Two more rules, both written down in the package map:
//   - restrictedPackages: names the family may not use at all, or only in the packages the map lists. Checked against
//     every nuspec, every packed project and, after packing, EVERY produced package and the assemblies inside it;
//   - assemblyPackages: a package that ships an assembly referencing one of these must declare the matching package.

string? mapPath = null;
string? repoRoot = null;
string? nuspecDir = null;
string? packageDir = null;
string? emitPropertiesDir = null;
var targetFramework = "net10.0";
var noFail = false;

var options = new OptionSet();
options.Add("map=", "path to package-dependency-map.json", s => mapPath = s);
options.Add("repo-root=", "path to the repository root", s => repoRoot = s);
options.Add("nuspec-dir=", "directory holding the source .nuspec files", s => nuspecDir = s);
options.Add("package-dir=", "directory holding produced .nupkg files (post-pack mode)", s => packageDir = s);
options.Add("emit-properties=", "directory to write per-nuspec pack-time token .props files into", s => emitPropertiesDir = s);
options.Add("target-framework=", "target framework to evaluate (default net10.0)", s => targetFramework = s);
options.Add("no-fail", "report findings but always exit 0", _ => noFail = true);

try
{
	options.Parse(args);
}
catch (OptionException e)
{
	Console.WriteLine(e.Message);

	return -1;
}

if (mapPath is null || !File.Exists(mapPath))
{
	Console.WriteLine("A valid --map path is required.");

	return -1;
}

if (repoRoot is null || !Directory.Exists(repoRoot))
{
	Console.WriteLine("A valid --repo-root path is required.");

	return -1;
}

nuspecDir ??= Path.GetDirectoryName(Path.GetFullPath(mapPath))!;

var map = JsonSerializer.Deserialize<PackageMap>(
	File.ReadAllText(mapPath),
	new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })
	?? throw new InvalidOperationException($"Could not read the package map at '{mapPath}'.");

var validator = new DependencyValidator(map);
var findings = new List<Finding>();

Console.WriteLine($"CodeBrix.Platform package dependency gate — {map.Packages.Count} package(s) mapped.");

foreach (var package in map.Packages)
{
	var referenced = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	var requiredFromProjectReferences = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

	foreach (var project in package.Projects)
	{
		var projectPath = Path.Combine(repoRoot, project);

		if (!File.Exists(projectPath))
		{
			Console.WriteLine($"  ERROR {package.PackageId}: mapped project '{project}' does not exist.");

			findings.Add(new Finding(
				FindingSeverity.Error,
				package.PackageId,
				"(project map)",
				$"Mapped project '{project}' does not exist. The package map is out of date."));

			continue;
		}

		foreach (var (id, version) in ProjectEvaluator.GetPackageReferences(projectPath, targetFramework))
		{
			referenced[id] = version;
		}

		foreach (var referencedProject in ProjectEvaluator.GetFlowingProjectReferences(projectPath, targetFramework))
		{
			var relative = Path
				.GetRelativePath(repoRoot, referencedProject)
				.Replace('\\', '/');

			if (!map.ProjectPackages.TryGetValue(relative, out var owningPackageId))
			{
				findings.Add(new Finding(
					FindingSeverity.Warning,
					package.PackageId,
					relative,
					$"'{project}' has a ProjectReference to '{relative}', which is not listed in "
					+ "projectPackages. If that project ships in a package, add it there so this gate can "
					+ "see the dependency; the map is otherwise silently incomplete."));

				continue;
			}

			// A reference to a project folded into THIS same package is not a dependency.
			if (!string.Equals(owningPackageId, package.PackageId, StringComparison.OrdinalIgnoreCase))
			{
				requiredFromProjectReferences.Add(owningPackageId);
			}
		}
	}

	if (emitPropertiesDir is not null)
	{
		NuspecPropertyWriter.Write(emitPropertiesDir, package, referenced);
	}

	Dictionary<string, string> declared;
	string packageVersion;

	if (packageDir is not null)
	{
		// Case-insensitive on purpose: packing happens on Windows and macOS as well as Linux, and
		// the produced file name casing must never decide whether the gate runs.
		var nupkg = Directory
			.EnumerateFiles(
				packageDir,
				$"{package.PackageId}.*.nupkg",
				new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive })
			// "<id>.<version>.nupkg" only — never a longer package id that merely starts the same.
			.Where(f => char.IsDigit(Path.GetFileName(f)[(package.PackageId.Length + 1)]))
			.OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
			.LastOrDefault();

		if (nupkg is null)
		{
			Console.WriteLine($"  ERROR {package.PackageId}: no .nupkg found in '{packageDir}'.");

			findings.Add(new Finding(
				FindingSeverity.Error,
				package.PackageId,
				"(package)",
				$"No produced .nupkg found in '{packageDir}'."));

			continue;
		}

		declared = NuspecReader.ReadFromPackage(nupkg);
		packageVersion = NuspecReader.ReadIdentityFromPackage(nupkg).Version;
	}
	else
	{
		var nuspecPath = Path.Combine(nuspecDir, package.Nuspec);
		declared = NuspecReader.ReadFromNuspec(nuspecPath);
		packageVersion = NuspecReader.ReadIdentity(nuspecPath).Version;
	}

	var packageFindings = validator
		.Validate(package, declared, referenced, requiredFromProjectReferences)
		.Concat(validator.ValidateProjectReferenceDependencies(package, declared, requiredFromProjectReferences))
		.Concat(validator.ValidateRestrictions(package.PackageId, declared.Keys, "declared by the nuspec"))
		.Concat(validator.ValidateRestrictions(package.PackageId, referenced.Keys, "referenced by a packed project"))
		.Concat(validator.ValidateVersionFollows(package, packageVersion, referenced))
		.ToList();

	findings.AddRange(packageFindings);

	Console.WriteLine(packageFindings.Count == 0
		? $"  OK    {package.PackageId}"
		: $"  FAIL  {package.PackageId} ({packageFindings.Count} finding(s))");
}

if (packageDir is not null)
{
	// Every produced package, not only the nuspec-driven ones: what the SDK packer generated from a project's
	// references has to obey the same two rules.
	var produced = Directory
		.EnumerateFiles(packageDir, "*.nupkg")
		.Order(StringComparer.OrdinalIgnoreCase)
		.ToList();

	Console.WriteLine();
	Console.WriteLine($"Contents of the {produced.Count} produced package(s):");

	foreach (var nupkg in produced)
	{
		var packageId = NuspecReader.ReadIdentityFromPackage(nupkg).Id;
		var declared = NuspecReader.ReadFromPackage(nupkg);
		var assemblyReferences = PackageAssemblyReader.ReadReferences(nupkg);

		var packageFindings = validator
			.ValidateRestrictions(packageId, declared.Keys, "declared by the produced package")
			.Concat(validator.ValidateRestrictions(
				packageId,
				assemblyReferences.Values.SelectMany(r => r),
				"referenced by an assembly in the produced package"))
			.Concat(validator.ValidateAssemblyReferences(packageId, declared, assemblyReferences))
			.ToList();

		findings.AddRange(packageFindings);

		Console.WriteLine(packageFindings.Count == 0
			? $"  OK    {Path.GetFileName(nupkg)} ({assemblyReferences.Count} assemblies)"
			: $"  FAIL  {Path.GetFileName(nupkg)} ({packageFindings.Count} finding(s))");
	}
}

var errors = findings.Count(f => f.Severity == FindingSeverity.Error);
var warnings = findings.Count(f => f.Severity == FindingSeverity.Warning);

if (findings.Count > 0)
{
	Console.WriteLine();

	foreach (var finding in findings.OrderByDescending(f => f.Severity == FindingSeverity.Error))
	{
		var label = finding.Severity == FindingSeverity.Error ? "error" : "warning";

		Console.WriteLine($"{label} : [{finding.PackageId}] {finding.Message}");
	}
}

Console.WriteLine();
Console.WriteLine($"Package dependency gate: {errors} error(s), {warnings} warning(s).");

return errors > 0 && !noFail ? 1 : 0;
