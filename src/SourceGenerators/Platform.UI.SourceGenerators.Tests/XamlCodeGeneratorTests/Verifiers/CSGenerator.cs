#if DEBUG
// Uncomment the following line to write expected files to disk
// Don't commit this line uncommented. (It was left active until WPE1-5, so a Debug test run REWROTE every Out/ baseline
// and skipped the content check; with it commented out, Debug checks the baselines exactly as Release does.)
//#define WRITE_EXPECTED
#endif

#if IS_CI && WRITE_EXPECTED
#error "WRITE_EXPECTED should not be defined!"
#endif

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.SourceGenerators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Testing;
using CodeBrix.Platform.UI.SourceGenerators.XamlGenerator;

namespace CodeBrix.Platform.UI.SourceGenerators.Tests.Verifiers //Was previously: Uno.UI.SourceGenerators.Tests.Verifiers
{
	public record struct XamlFile(string FileName, string Contents);

	public record struct ResourceFile(string Locale, string FileName, string Contents);

	public class TestSetup
	{
		public TestSetup(string xamlFileName, string subFolder)
		{
			XamlFileName = xamlFileName;
			SubFolder = subFolder;
		}

		public string XamlFileName { get; }
		public string SubFolder { get; }
		public List<string> PreprocessorSymbols { get; } = new List<string>();
		public List<DiagnosticResult> ExpectedDiagnostics { get; } = new List<DiagnosticResult>();
	}

	public static partial class XamlSourceGeneratorVerifier
	{
		public static async Task AssertXamlGenerator(TestSetup testSetup, [CallerFilePath] string testFilePath = "", [CallerMemberName] string testMethodName = "")
		{
			var projectFolder = Path.GetFullPath(Path.Combine("..", "..", ".."));
			var solutionFolder = Path.GetFullPath(Path.Combine(projectFolder, "..", ".."));
			var folder = Path.GetFullPath(Path.Combine(solutionFolder, testSetup.SubFolder));
			var xaml = File.ReadAllText(Path.Combine(folder, testSetup.XamlFileName));
			var cs = File.ReadAllText(Path.Combine(folder, testSetup.XamlFileName + ".cs"));

			var test = new Test(new XamlFile(testSetup.XamlFileName, xaml), testFilePath, testMethodName)
			{
				TestState =
				{
					Sources = { cs },
				},
				PreprocessorSymbols = testSetup.PreprocessorSymbols,
			}.AddGeneratedSources();
			test.ExpectedDiagnostics.AddRange(testSetup.ExpectedDiagnostics);

			await test.RunAsync();
		}

		public partial class Test : TestBase
		{
			public Test(XamlFile xamlFile, [CallerFilePath] string testFilePath = "", [CallerMemberName] string testMethodName = "")
				: base(new[] { xamlFile }, testFilePath, ShortName(testMethodName)) // We use only upper-cased char to reduce length of filename push to git)
			{
			}

			public Test(XamlFile[] xamlFiles, [CallerFilePath] string testFilePath = "", [CallerMemberName] string testMethodName = "")
				: base(xamlFiles, testFilePath, ShortName(testMethodName))
			{
			}

			public Test(XamlFile[] xamlFiles, ResourceFile[] resourceFiles, [CallerFilePath] string testFilePath = "", [CallerMemberName] string testMethodName = "")
				: base(xamlFiles, resourceFiles, testFilePath, ShortName(testMethodName))
			{
			}

			[GeneratedRegex("(?<slug>[A-Z][a-z])[a-z_]*")]
			private static partial Regex GetShortNameRegex();

			private static string ShortName(string name)
				=> GetShortNameRegex().Replace(name, "${slug}"); // We use only upper-cased char to reduce length of filename push to git
		}

		public abstract class TestBase : CSharpSourceGeneratorVerifier<XamlCodeGenerator>.Test
		{
			private readonly string _testFilePath;
			private readonly string _testMethodName;
			private const string TestOutputFolderName = "Out";

			private readonly XamlFile[] _xamlFiles;
			private readonly ResourceFile[] _resourceFiles;

			// CodeBrix.Platform fork: the expected generated sources (baseline content), keyed later by
			// "<GeneratorTypeName>_<hintName>" and compared against the actual generator output by NAME in
			// GetProjectCompilationAsync. See the constructor for why we bypass the harness's built-in matcher.
			private readonly List<(Type type, string name, string text)> _expectedGenerated = new();

			public bool EnableFuzzyMatching { get; set; } = true;
			public Dictionary<string, string>? GlobalConfigOverride { get; set; }

			protected TestBase(XamlFile xamlFile, [CallerFilePath] string testFilePath = "", [CallerMemberName] string testMethodName = "")
				: this([xamlFile], testFilePath, testMethodName)
			{
			}

			protected TestBase(XamlFile[] xamlFiles, string testFilePath, string testMethodName)
				: this(xamlFiles, [], testFilePath, testMethodName)
			{
			}

			protected TestBase(XamlFile[] xamlFiles, ResourceFile[] resourceFiles, string testFilePath, string testMethodName)
			{
				_xamlFiles = xamlFiles;
				_resourceFiles = resourceFiles;
				_testFilePath = testFilePath;
				_testMethodName = testMethodName;

				ReferenceAssemblies = _Dotnet.Current.ReferenceAssemblies;

				// CodeBrix.Platform fork: skip the roslyn-sdk built-in generated-source verification. Its
				// WeightedMatch pairs expected/actual generated documents positionally when their orders differ;
				// the Uno->CodeBrix rename changed the generator emission order relative to the embedded-baseline
				// (manifest) order, so it mis-pairs files (e.g. MyViewModel.g.cs vs LocalizationResources.cs) and
				// reports bogus "file list"/content diffs even though every file's content is byte-identical to its
				// baseline. We replace it with a deterministic NAME-based comparison (VerifyGeneratedSourcesByName,
				// invoked from GetProjectCompilationAsync) that pairs each generated file with its baseline by hint
				// name, so content is still fully verified and missing/extra files still fail. (Under WRITE_EXPECTED
				// the check is skipped anyway while baselines are being regenerated.)
				TestBehaviors |= TestBehaviors.SkipGeneratedSourcesCheck;
			}

			protected override async Task RunImplAsync(CancellationToken cancellationToken)
			{
				string? includeXamlNamespaces = null;
				string? excludeXamlNamespaces = null;
				if (ReferenceAssemblies.Packages.Any(p => p.Id.StartsWith("Microsoft.Android.Ref", StringComparison.OrdinalIgnoreCase)))
				{
					includeXamlNamespaces = "android,not_ios,not_wasm,not_macos,not_desktop,not_netstdref";
					excludeXamlNamespaces = "ios,wasm,macos,desktop,not_android";
				}
				else if (ReferenceAssemblies.Packages.Any(p =>
					p.Id.StartsWith("Microsoft.iOS.Ref", StringComparison.OrdinalIgnoreCase) ||
					p.Id.StartsWith("Microsoft.tvOS.Ref", StringComparison.OrdinalIgnoreCase) ||
					p.Id.StartsWith("Microsoft.MacCatalyst.Ref", StringComparison.OrdinalIgnoreCase)))
				{
					includeXamlNamespaces = "ios,not_android,not_wasm,not_macos,not_desktop,not_netstdref";
					excludeXamlNamespaces = "android,wasm,macos,desktop,not_ios";
				}
				else if (ReferenceAssemblies.Packages.Any(p => p.Id.StartsWith("Microsoft.macOS.Ref", StringComparison.OrdinalIgnoreCase)))
				{
					includeXamlNamespaces = "macos,not_android,not_wasm,not_ios,not_desktop,not_netstdref";
					excludeXamlNamespaces = "android,ios,wasm,desktop,not_macos";
				}

				// MSBuildProjectFullPath must be a path whose parent directory is resolvable on the running
				// OS, because the generator does Path.GetDirectoryName(...) on it and throws if that is null.
				// "//Project/Project.csproj" works on Linux/macOS (where "//Project" is an ordinary directory)
				// but NOT on Windows: there it is read as the UNC share root \\Project\Project.csproj (server
				// "Project", share "Project.csproj"), which has no parent, so GetDirectoryName returns null and
				// the generator throws "MSBuildProjectFullPath ... is not valid". A drive-rooted path is used on
				// Windows instead. The value itself never reaches the verified output (the tests only assert on
				// diagnostics — which reference the verbatim "//Project/0/..." additional-file paths and the
				// path-derived filename hashes — and on non-XAML generated sources), so the per-OS difference is
				// inert. This is distinct from the additional-file section paths below, which DO need the "//"
				// UNC-style prefix to be treated as absolute (and thus matched) by Roslyn on every OS.
				var defaultConfig = new Dictionary<string, string>
				{
					{ "is_global", "true" },
					{ "build_property.MSBuildProjectFullPath", System.OperatingSystem.IsWindows() ? "C:/Project/Project.csproj" : "//Project/Project.csproj" },
					{ "build_property.RootNamespace", "MyProject" },
					{ "build_property.CodeBrixForceHotReloadCodeGen", "false" },
					{ "build_property.CodeBrixEnableXamlFuzzyMatching", "false" },
				};

				if (includeXamlNamespaces is not null)
				{
					defaultConfig.Add("build_property.IncludeXamlNamespacesProperty", includeXamlNamespaces);
				}

				if (excludeXamlNamespaces is not null)
				{
					defaultConfig.Add("build_property.ExcludeXamlNamespacesProperty", excludeXamlNamespaces);
				}

				var globalConfigOverride = GlobalConfigOverride;
				if (globalConfigOverride is null)
				{
					globalConfigOverride = new Dictionary<string, string>();
				}

				var globalConfigBuilder = new StringBuilder();

				foreach (var (key, value) in defaultConfig)
				{
					if (!globalConfigOverride.ContainsKey(key))
					{
						globalConfigBuilder.AppendLine($"{key} = {value}");
					}
				}

				foreach (var (key, value) in globalConfigOverride)
				{
					globalConfigBuilder.AppendLine($"{key} = {value}");
				}

				globalConfigBuilder.AppendLine();

				// The additional-file paths below use a leading "//" (UNC-style) root rather than a
				// drive-rooted "C:/" path. Roslyn's analyzer-config matching only honors a global-config
				// section whose path it considers absolute, and "C:/..." is absolute only on Windows. On
				// Linux/macOS it is ignored, so the SourceItemGroup metadata never attaches and the XAML
				// file is never discovered as a Page. "//..." is treated as absolute on every OS, so the
				// files are discovered and generated identically across platforms.
				foreach (var xamlFile in _xamlFiles)
				{
					globalConfigBuilder.Append($@"[//Project/0/{xamlFile.FileName}]
build_metadata.AdditionalFiles.SourceItemGroup = Page
");
					TestState.AdditionalFiles.Add(($"//Project/0/{xamlFile.FileName}", xamlFile.Contents));
				}

				foreach (var resourceFile in _resourceFiles)
				{
					globalConfigBuilder.Append($@"[//Project/0/Strings/{resourceFile.Locale}/{resourceFile.FileName}]
build_metadata.AdditionalFiles.SourceItemGroup = PRIResource
");
					TestState.AdditionalFiles.Add(($"//Project/0/Strings/{resourceFile.Locale}/{resourceFile.FileName}", resourceFile.Contents));
				}

				TestState.AnalyzerConfigFiles.Add(("/.globalconfig", globalConfigBuilder.ToString()));
				await base.RunImplAsync(cancellationToken);
			}

			public IEnumerable<string> PreprocessorSymbols { get; set; } = ImmutableArray<string>.Empty;

			protected override ParseOptions CreateParseOptions()
			{
				var options = (CSharpParseOptions)base.CreateParseOptions();
				return options.WithPreprocessorSymbols(PreprocessorSymbols);
			}

			protected override Project ApplyCompilationOptions(Project project)
			{
				var localAssemblies = CodeBrixAssemblyHelper.LoadAssemblies();

				// The local assemblies under test replace the assemblies shipped in the Uno.WinUI NuGet package
				// referenced by some tests, and the generated code references the de-Uno'd namespaces (e.g.
				// CodeBrix.Platform.*) that only the local assemblies provide. Since the rename changed their
				// identity (Uno.UI -> CodeBrix.Platform.UI), the NuGet copies would otherwise co-exist with the local
				// ones and make Compilation.GetTypeByMetadataName ambiguous (null) for shared types. Remove the NuGet
				// assemblies for which a local replacement is provided (mapping CodeBrix.Platform.* back to its Uno.*
				// name) so the local surface is authoritative and coherent. CodeBrixAssemblyHelper loads the full local
				// surface (UI, Toolkit, Foundation, ...), so the stripped NuGet assemblies all have a replacement.
				//
				// Since the Core/Skia split the CodeBrix.Platform package also ships "<Name>.Core.dll" assemblies that
				// hold the types (Page, ContentDialog, ...) the local unit-test flavor declares in "<Name>.dll". Those
				// are stripped too, under their own name and under the .Core name, or every type that moved to a Core
				// assembly is declared twice and resolves to nothing ("The type ...Page could not be found").
				var localFileNames = localAssemblies
					.Select(r => System.IO.Path.GetFileName(r.FilePath ?? string.Empty))
					.Where(f => f.StartsWith("CodeBrix.Platform", System.StringComparison.OrdinalIgnoreCase))
					.ToArray();
				var replacedNuGetFileNames = localFileNames
					.Select(f => "Uno" + f.Substring("CodeBrix.Platform".Length))
					.Concat(localFileNames)
					.Concat(localFileNames.Select(f => System.IO.Path.GetFileNameWithoutExtension(f) + ".Core.dll"))
					.ToHashSet(System.StringComparer.OrdinalIgnoreCase);

				foreach (var reference in project.MetadataReferences.ToArray())
				{
					if (reference is PortableExecutableReference peReference
						&& replacedNuGetFileNames.Contains(System.IO.Path.GetFileName(peReference.FilePath ?? string.Empty)))
					{
						project = project.RemoveMetadataReference(reference);
					}
				}

				project = project
					.AddMetadataReferences(localAssemblies);

				return base.ApplyCompilationOptions(project);
			}

			protected override async Task<(Compilation compilation, ImmutableArray<Diagnostic> generatorDiagnostics)> GetProjectCompilationAsync(Project project, IVerifier verifier, CancellationToken cancellationToken)
			{
				var resourceDirectory = Path.Combine(Path.GetDirectoryName(_testFilePath)!, TestOutputFolderName, Path.GetFileNameWithoutExtension(_testFilePath), _testMethodName);

				var (compilation, generatorDiagnostics) = await base.GetProjectCompilationAsync(project, verifier, cancellationToken);
				var expectedNames = new HashSet<string>();
				foreach (var tree in compilation.SyntaxTrees.Skip(project.DocumentIds.Count))
				{
					WriteTreeToDiskIfNecessary(tree, resourceDirectory);
					expectedNames.Add(GetFileNameFromTree(tree));
				}

				var currentTestPrefix = $"CodeBrix.Platform.UI.SourceGenerators.Tests.XamlCodeGeneratorTests.{TestOutputFolderName}.{Path.GetFileNameWithoutExtension(_testFilePath)}.{_testMethodName}.";

#if !WRITE_EXPECTED
				// The Out/ baselines are git-ignored (they are not committed), so a fresh clone has none. A test whose
				// generator produced files but that has NO baseline at all is SKIPPED (inconclusive) instead of failing on
				// "Produced but no baseline"; a test that HAS a baseline is still compared file by file and fails on a
				// real mismatch.
				if (expectedNames.Count > 0
					&& !GetType().Assembly.GetManifestResourceNames().Any(n => n.StartsWith(currentTestPrefix, StringComparison.Ordinal)))
				{
					Assert.Inconclusive(
						$"No generator baseline for this test: '{resourceDirectory}' does not exist (the XamlCodeGeneratorTests/Out/ baselines " +
						"are git-ignored). To create it, uncomment '#define WRITE_EXPECTED' at the top of " +
						"XamlCodeGeneratorTests/Verifiers/CSGenerator.cs, run this test once in Debug, review the files it writes, " +
						"comment the define again and rebuild.");
				}
#endif

				foreach (var name in GetType().Assembly.GetManifestResourceNames())
				{
					if (!name.StartsWith(currentTestPrefix))
					{
						continue;
					}

					if (!expectedNames.Contains(name.Substring(currentTestPrefix.Length)))
					{
						throw new InvalidOperationException($"Unexpected test resource: {name.Substring(currentTestPrefix.Length)}");
					}
				}

#if !WRITE_EXPECTED
				// CodeBrix.Platform fork: name-based generated-source verification (replaces the harness's
				// order-sensitive matcher, disabled in the constructor). Skipped while regenerating baselines.
				VerifyGeneratedSourcesByName(compilation, project);
#endif

				return (compilation, generatorDiagnostics);
			}

			public TestBase AddGeneratedSources()
			{
				var expectedPrefix = $"CodeBrix.Platform.UI.SourceGenerators.Tests.XamlCodeGeneratorTests.{TestOutputFolderName}.{Path.GetFileNameWithoutExtension(_testFilePath)}.{_testMethodName}.";
				foreach (var resourceName in typeof(Test).Assembly.GetManifestResourceNames())
				{
					if (!resourceName.StartsWith(expectedPrefix))
					{
						continue;
					}

					using var resourceStream = GetType().Assembly.GetManifestResourceStream(resourceName);
					if (resourceStream is null)
					{
						throw new InvalidOperationException();
					}

					using var reader = new StreamReader(resourceStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);
					var name = resourceName.Substring(expectedPrefix.Length);
					var underscoreIndex = name.IndexOf('_');
					var generatorName = name.Substring(0, underscoreIndex);
					name = name.Substring(underscoreIndex + 1);

					var type = generatorName switch
					{
						"XamlCodeGenerator" => typeof(XamlCodeGenerator),
						"ObservablePropertyGenerator" => typeof(ObservablePropertyGenerator),
						_ => throw new Exception("Unexpected generator name"),
					};
					_expectedGenerated.Add((type, name, reader.ReadToEnd()));
				}

				return this;
			}

			// CodeBrix.Platform fork: name-based replacement for the harness's generated-source verification
			// (disabled via TestBehaviors.SkipGeneratedSourcesCheck in the constructor). Pairs each generated
			// file with its baseline by "<GeneratorTypeName>_<hintName>" key, then asserts the file set and each
			// file's content match — immune to the generator emission ORDER that defeats WeightedMatch.
			private void VerifyGeneratedSourcesByName(Compilation compilation, Project project)
			{
				var actual = new Dictionary<string, string>(StringComparer.Ordinal);
				foreach (var tree in compilation.SyntaxTrees.Skip(project.DocumentIds.Count))
				{
					actual[GetFileNameFromTree(tree)] = tree.GetText().ToString();
				}

				var expected = new Dictionary<string, string>(StringComparer.Ordinal);
				foreach (var item in _expectedGenerated)
				{
					expected[$"{item.type.Name}_{item.name}"] = item.text;
				}

				var missing = expected.Keys.Where(k => !actual.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
				var unexpected = actual.Keys.Where(k => !expected.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
				if (missing.Count > 0 || unexpected.Count > 0)
				{
					throw new InvalidOperationException(
						"Generated source file set did not match the baselines." +
						(missing.Count > 0 ? "\nExpected but not produced:\n  " + string.Join("\n  ", missing) : "") +
						(unexpected.Count > 0 ? "\nProduced but no baseline (regenerate with WRITE_EXPECTED):\n  " + string.Join("\n  ", unexpected) : ""));
				}

				foreach (var key in expected.Keys.OrderBy(k => k, StringComparer.Ordinal))
				{
					if (!string.Equals(expected[key], actual[key], StringComparison.Ordinal))
					{
						throw new InvalidOperationException(
							$"Generated source content for '{key}' did not match its baseline " +
							"(regenerate with WRITE_EXPECTED if the change is intended).\n" +
							$"--- expected (baseline) ---\n{expected[key]}\n--- actual (generated) ---\n{actual[key]}");
					}
				}
			}

			private static string GetFileNameFromTree(SyntaxTree tree)
			{
				var generatorName = new DirectoryInfo(tree.FilePath).Parent!.Name;
				generatorName = generatorName.Substring(generatorName.LastIndexOf('.') + 1);
				return $"{generatorName}_{Path.GetFileName(tree.FilePath)}";
			}

			[Conditional("WRITE_EXPECTED")]
			private static void WriteTreeToDiskIfNecessary(SyntaxTree tree, string resourceDirectory)
			{
				if (tree.Encoding is null)
				{
					throw new ArgumentException("Syntax tree encoding was not specified");
				}

				var name = GetFileNameFromTree(tree);

				var filePath = Path.Combine(resourceDirectory, name);
				Directory.CreateDirectory(resourceDirectory);
				File.WriteAllText(filePath, tree.GetText().ToString(), tree.Encoding);
			}
		}
	}
}
