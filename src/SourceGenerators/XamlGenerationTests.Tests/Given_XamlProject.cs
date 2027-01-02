using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: Parallelize(Workers = 1, Scope = ExecutionScope.ClassLevel)]

namespace XamlGenerationTests.Tests;

/// <summary>
/// One result for each XAML file of the XamlGenerationTests project: it passes when the generator accepts the file and the
/// C# it generates for it compiles.
/// </summary>
[TestClass]
public class Given_XamlProject
{
	public static IEnumerable<object[]> XamlFiles => XamlProjectCompilation.XamlFiles
		.Select(f => new object[] { Path.GetRelativePath(XamlProjectCompilation.ProjectDirectory, f).Replace('\\', '/') })
		.OrderBy(f => (string)f[0], StringComparer.OrdinalIgnoreCase);

	public static string GetDisplayName(MethodInfo _, object?[] data) => (string)data[0]!;

	[TestMethod]
	[DynamicData(nameof(XamlFiles), DynamicDataDisplayName = nameof(GetDisplayName))]
	public void When_XamlFile_Then_Compiles(string xamlFile)
	{
		var project = XamlProjectCompilation.Instance;
		var path = Path.GetFullPath(xamlFile, XamlProjectCompilation.ProjectDirectory);
		var errors = project.Errors.Where(e => IsAbout(e, path)).ToList();

		if (errors.Count == 0)
		{
			AssertGeneratorDidNotStop();
		}
		else if (FilesThatStoppedTheGenerator().Any())
		{
			// The reason why a file cannot be parsed is an error of its own, without a file.
			errors.AddRange(project.Errors.Where(e => e.Location == Location.None));
		}

		AssertNoErrors(errors);
		Assert.IsTrue(
			project.GeneratedFiles.Any(f => XamlProjectCompilation.IsGeneratedFrom(f, path)),
			$"The generator produced no code for {xamlFile}.");
	}

	[TestMethod]
	public void When_Everything_Else_Then_Compiles()
	{
		AssertGeneratorDidNotStop();

		var files = XamlProjectCompilation.XamlFiles.ToList();
		AssertNoErrors(XamlProjectCompilation.Instance.Errors.Where(e => !files.Any(f => IsAbout(e, f))));
	}

	/// <summary>
	/// A XAML file that cannot be parsed at all makes the generator produce nothing for the whole project. That file fails;
	/// nothing is known about the others, so they are skipped and do not hide it.
	/// </summary>
	private static void AssertGeneratorDidNotStop()
	{
		var files = FilesThatStoppedTheGenerator().Select(Path.GetFileName).ToList();
		if (files.Count > 0)
		{
			Assert.Inconclusive($"Not checked: the generator stopped because it cannot parse {string.Join(", ", files)}.");
		}
	}

	private static IEnumerable<string> FilesThatStoppedTheGenerator()
	{
		var project = XamlProjectCompilation.Instance;
		var files = XamlProjectCompilation.XamlFiles.ToList();

		return files.Any(f => project.GeneratedFiles.Any(g => XamlProjectCompilation.IsGeneratedFrom(g, f)))
			? []
			: files.Where(f => project.Errors.Any(e => IsAbout(e, f)));
	}

	private static bool IsAbout(Diagnostic error, string xamlFile)
		=> error.Location.GetLineSpan().Path is { Length: > 0 } path
			&& (string.Equals(path, xamlFile, StringComparison.OrdinalIgnoreCase) || XamlProjectCompilation.IsGeneratedFrom(path, xamlFile));

	private static void AssertNoErrors(IEnumerable<Diagnostic> errors)
	{
		var messages = errors.Select(e => e.ToString()).Distinct().ToList();
		if (messages.Count > 0)
		{
			Assert.Fail(string.Join(Environment.NewLine, messages));
		}
	}
}
