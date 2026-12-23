using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.SkiaSharp.Views.Tests;

/// <summary>
/// This add-in, its tests and its sample are the one place in the repository that uses SkiaSharp, and nothing else uses
/// this add-in: it is there for application developers only. Nothing at all uses HarfBuzzSharp or CodeBrix.WebGpu. Read
/// from the build files, and from the package graphs the last restore wrote.
/// </summary>
/// <remarks>
/// The packing side of the same rule is in build/nuget/package-dependency-map.json (restrictedPackages), checked by
/// src/Platform.PackageDependencyValidator over every produced package. The toolkits for other frameworks
/// (src-platforms/ and samples/Platforms/) are not part of this family and are not read.
/// </remarks>
public class SkiaSharpIsolationTests
{
	/// <summary>The folders, relative to the repository, that hold projects of this family.</summary>
	private static readonly string[] FamilyFolders = { "src", "samples/CodeBrixPlatform", "tools", "build" };

	/// <summary>The folders, relative to the repository, that may name SkiaSharp and this add-in.</summary>
	private static readonly string[] BridgeFolders =
	{
		"src/AddIns/CodeBrix.Platform.SkiaSharp.Views",
		"src/AddIns/CodeBrix.Platform.SkiaSharp.Views.Tests",
		"src/UIReqs/Platform.UI.AddIn.SkiaSharpViews",
		"src/UIReqs/Platform.UI.AddIn.SkiaSharpViews.Portrait",
		"samples/CodeBrixPlatform/SkiaSharpViewsDemo",
	};

	[Fact]
	public void only_this_add_in_its_tests_and_its_sample_reference_a_SkiaSharp_package()
	{
		//Act
		var offenders = BuildFiles().Where(f => !IsBridge(f))
			.SelectMany(f => References(f, "PackageReference").Where(r => IsSkiaSharp(r.Id)).Select(r => f + " -> " + r.Id));

		//Assert
		Lines(offenders).Should().BeEmpty();
	}

	[Fact]
	public void no_project_references_a_HarfBuzzSharp_or_a_CodeBrix_WebGpu_package()
	{
		//Act
		var offenders = BuildFiles()
			.SelectMany(f => References(f, "PackageReference").Where(r => IsUsedNowhere(r.Id)).Select(r => f + " -> " + r.Id));

		//Assert
		Lines(offenders).Should().BeEmpty();
	}

	[Fact]
	public void no_restored_project_gets_one_of_these_packages_through_another_package()
	{
		//Act
		//A project that was never restored on this machine has no graph and is not seen; the build files above cover it.
		var offenders = Projects()
			.SelectMany(p => RestoredPackages(p)
				.Where(id => IsUsedNowhere(id) || (IsSkiaSharp(id) && !IsBridge(p)))
				.Select(id => p + " -> " + id));

		//Assert
		Lines(offenders).Should().BeEmpty();
	}

	[Fact]
	public void every_SkiaSharp_reference_names_the_version_this_add_in_ships_against()
	{
		//Act
		var versions = BuildFiles()
			.SelectMany(f => References(f, "PackageReference").Where(r => IsSkiaSharp(r.Id)).Select(r => r.Version))
			.Distinct()
			.ToArray();

		//Assert
		versions.Should().ContainSingle();
		References("src/AddIns/CodeBrix.Platform.SkiaSharp.Views/CodeBrix.Platform.SkiaSharp.Views.Core.csproj", "PackageReference")
			.Single(r => r.Id == "SkiaSharp").Version.Should().Be(versions[0]);
	}

	[Fact]
	public void no_other_project_references_this_add_in()
	{
		//Act
		var offenders = BuildFiles().Where(f => !IsBridge(f))
			//The host-free Core suite builds the add-in's Core only to read its metadata; it takes nothing from it.
			.Where(f => f != "src/Platform.UI.Core.Tests/Platform.UI.Core.Tests.csproj")
			.Where(f => References(f, "ProjectReference").Concat(References(f, "PackageReference"))
				.Any(r => r.Id.Contains("CodeBrix.Platform.SkiaSharp.Views", StringComparison.Ordinal)));

		//Assert
		Lines(offenders).Should().BeEmpty();
	}

	[Fact]
	public void the_project_files_of_this_add_in_are_among_those_read()
	{
		//The tests above pass trivially if the source tree is not found; this says it was.
		Projects().Should().Contain("src/AddIns/CodeBrix.Platform.SkiaSharp.Views/CodeBrix.Platform.SkiaSharp.Views.Core.csproj");
		Projects().Count(p => !IsBridge(p)).Should().BeGreaterThan(50);
		BridgeFolders.Should().OnlyContain(f => Directory.Exists(Path.Combine(RepositoryRoot, f)));
		RestoredPackages("src/AddIns/CodeBrix.Platform.SkiaSharp.Views/CodeBrix.Platform.SkiaSharp.Views.Core.csproj")
			.Should().Contain("SkiaSharp");
	}

	private static string RepositoryRoot => Path.GetFullPath(Path.Combine(
		typeof(SkiaSharpIsolationTests).Assembly
			.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "CodeBrix.SourceRoot").Value!,
		".."));

	private static bool IsSkiaSharp(string id) => IsOrStartsWith(id, "SkiaSharp");

	private static bool IsUsedNowhere(string id) =>
		IsOrStartsWith(id, "HarfBuzzSharp") || IsOrStartsWith(id, "CodeBrix.WebGpu") || IsOrStartsWith(id, "CodeBrix.SkiaSvg");

	private static bool IsOrStartsWith(string id, string name) =>
		id.Equals(name, StringComparison.OrdinalIgnoreCase) || id.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase);

	private static bool IsBridge(string file) => BridgeFolders.Any(f => file.StartsWith(f + "/", StringComparison.Ordinal));

	private static IEnumerable<string> Projects() => BuildFiles().Where(f => f.EndsWith(".csproj", StringComparison.Ordinal));

	/// <summary>The project files, and the shared build files they import, relative to the repository.</summary>
	private static IEnumerable<string> BuildFiles() =>
		FamilyFolders
			.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(RepositoryRoot, folder), "*.*", SearchOption.AllDirectories))
			.Where(path => Path.GetExtension(path) is ".csproj" or ".props" or ".targets" or ".projitems")
			.Select(path => Path.GetRelativePath(RepositoryRoot, path).Replace('\\', '/'))
			.Where(file => !file.Split('/').Any(part => part is "bin" or "obj"));

	private static IEnumerable<(string Id, string? Version)> References(string file, string kind) =>
		XDocument.Load(Path.Combine(RepositoryRoot, file)).Descendants()
			.Where(e => e.Name.LocalName == kind)
			.Select(e => (
				(string?)e.Attribute("Include") ?? (string?)e.Attribute("Update") ?? "",
				(string?)e.Attribute("Version") ?? e.Elements().FirstOrDefault(c => c.Name.LocalName == "Version")?.Value));

	/// <summary>The ids of all packages the last restore of the project resolved, direct and transitive.</summary>
	private static IEnumerable<string> RestoredPackages(string project)
	{
		//A folder with several projects keeps one obj folder for each (src/Directory.Build.props).
		var obj = Path.Combine(RepositoryRoot, Path.GetDirectoryName(project)!, "obj");
		var graph = new[] { Path.Combine(obj, Path.GetFileNameWithoutExtension(project), "project.assets.json"), Path.Combine(obj, "project.assets.json") }
			.FirstOrDefault(File.Exists);
		if (graph is null)
		{
			return [];
		}

		using var document = JsonDocument.Parse(File.ReadAllBytes(graph));
		return document.RootElement.GetProperty("libraries").EnumerateObject()
			.Where(l => l.Value.GetProperty("type").GetString() == "package")
			.Select(l => l.Name.Split('/')[0])
			.ToArray();
	}

	private static string Lines(IEnumerable<string> offenders) => string.Join(Environment.NewLine, offenders);
}
