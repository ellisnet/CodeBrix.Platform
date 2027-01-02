using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace XamlGenerationTests.Tests;

/// <summary>
/// Compiles the XamlGenerationTests project in memory, with the arguments its real build gives to the compiler, and with
/// the XAML generator of this repository.
/// </summary>
internal sealed class XamlProjectCompilation
{
	private const string GeneratorAssembly = "CodeBrix.Platform.UI.SourceGenerators.dll";

	private static readonly Lazy<CSharpCommandLineArguments> _arguments = new(ReadArguments);
	private static readonly Lazy<XamlProjectCompilation> _instance = new(Compile);

	private XamlProjectCompilation(ImmutableArray<Diagnostic> errors, ImmutableArray<string> generatedFiles)
	{
		Errors = errors;
		GeneratedFiles = generatedFiles;
	}

	public static XamlProjectCompilation Instance => _instance.Value;

	public static string ProjectDirectory { get; } = typeof(XamlProjectCompilation).Assembly
		.GetCustomAttributes<AssemblyMetadataAttribute>()
		.Single(a => a.Key == "XamlProjectDirectory").Value!;

	/// <summary>Full paths of the XAML files of the project.</summary>
	public static IEnumerable<string> XamlFiles => _arguments.Value.AdditionalFiles
		.Select(f => Path.GetFullPath(f.Path, ProjectDirectory))
		.Where(f => f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
		.Distinct();

	/// <summary>The errors of the generator and of the compiler.</summary>
	public ImmutableArray<Diagnostic> Errors { get; }

	/// <summary>Names of the generated C# files.</summary>
	public ImmutableArray<string> GeneratedFiles { get; }

	/// <summary>
	/// Whether the generated file comes from the XAML file: the generator names it "My_Page_[hash].cs" for "My.Page.xaml".
	/// </summary>
	public static bool IsGeneratedFrom(string generatedFile, string xamlFile)
	{
		var generatedName = Path.GetFileNameWithoutExtension(generatedFile);
		var hashIndex = generatedName.LastIndexOf('_');
		var xamlName = Path.GetFileNameWithoutExtension(xamlFile);

		return hashIndex == xamlName.Length
			&& xamlName.Select(c => char.IsLetterOrDigit(c) ? c : '_').SequenceEqual(generatedName[..hashIndex]);
	}

	private static CSharpCommandLineArguments ReadArguments()
	{
		var file = Path.Combine(AppContext.BaseDirectory, "XamlGenerationTests.arguments.txt");
		var arguments = File.ReadAllLines(file).SelectMany(l => CommandLineParser.SplitCommandLineIntoArguments(l, removeHashComments: false));

		return CSharpCommandLineParser.Default.Parse(arguments, ProjectDirectory, sdkDirectory: null);
	}

	private static XamlProjectCompilation Compile()
	{
		var arguments = _arguments.Value;
		if (arguments.Errors.Any(e => e.Severity == DiagnosticSeverity.Error))
		{
			throw new InvalidOperationException("The compiler arguments are not valid: " + string.Join(Environment.NewLine, arguments.Errors));
		}

		var configs = AnalyzerConfigSet.Create(arguments.AnalyzerConfigPaths
			.Select(p => AnalyzerConfig.Parse(SourceText.From(File.ReadAllText(p)), p))
			.ToList());

		var compilation = CSharpCompilation.Create(
			arguments.CompilationName ?? "XamlGenerationTests",
			arguments.SourceFiles.Select(f => CSharpSyntaxTree.ParseText(ReadText(f.Path), arguments.ParseOptions, f.Path)),
			arguments.MetadataReferences.Select(r => MetadataReference.CreateFromFile(Path.GetFullPath(r.Reference, ProjectDirectory), r.Properties)),
			arguments.CompilationOptions.WithSyntaxTreeOptionsProvider(new TreeOptions(configs)));

		var driver = CSharpGeneratorDriver.Create(
				LoadGenerators(arguments),
				arguments.AdditionalFiles.Select(f => new FileText(Path.GetFullPath(f.Path, ProjectDirectory))),
				arguments.ParseOptions,
				new ConfigOptionsProvider(configs))
			.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);

		var crashes = driver.GetRunResult().Results.Where(r => r.Exception is not null).Select(r => r.Exception!).ToList();
		if (crashes.Count > 0)
		{
			throw new AggregateException("A generator crashed.", crashes);
		}

		return new XamlProjectCompilation(
			[.. generatorDiagnostics.Concat(output.Emit(Stream.Null).Diagnostics).Where(d => d.Severity == DiagnosticSeverity.Error)],
			[.. driver.GetRunResult().GeneratedTrees.Select(t => t.FilePath)]);
	}

	private static SourceText ReadText(string path)
	{
		using var stream = File.OpenRead(path);
		return SourceText.From(stream);
	}

	private static IEnumerable<ISourceGenerator> LoadGenerators(CSharpCommandLineArguments arguments)
	{
		var path = arguments.AnalyzerReferences
			.Select(r => Path.GetFullPath(r.FilePath, ProjectDirectory))
			.Single(p => Path.GetFileName(p) == GeneratorAssembly);

		return new GeneratorLoadContext(Path.GetDirectoryName(path)!)
			.LoadUnlocked(path)
			.GetTypes()
			.Where(t => !t.IsAbstract && t.GetCustomAttribute<GeneratorAttribute>() is not null)
			.Select(t => Activator.CreateInstance(t) switch
			{
				IIncrementalGenerator incremental => incremental.AsSourceGenerator(),
				var generator => (ISourceGenerator)generator!,
			})
			.ToList();
	}

	/// <summary>Loads the generator from memory, so that a test run never locks the file a build has to write.</summary>
	private sealed class GeneratorLoadContext(string directory) : AssemblyLoadContext("XAML generator")
	{
		public Assembly LoadUnlocked(string path) => LoadFromStream(new MemoryStream(File.ReadAllBytes(path)));

		protected override Assembly? Load(AssemblyName name)
		{
			// The compiler has to be the one of the tests, or the generator would implement another ISourceGenerator.
			var path = Path.Combine(directory, name.Name + ".dll");
			return name.Name!.StartsWith("CodeBrix.", StringComparison.Ordinal) && File.Exists(path) ? LoadUnlocked(path) : null;
		}
	}

	private sealed class FileText(string path) : AdditionalText
	{
		public override string Path => path;

		public override SourceText GetText(CancellationToken cancellationToken = default) => ReadText(path);
	}

	private sealed class TreeOptions(AnalyzerConfigSet configs) : SyntaxTreeOptionsProvider
	{
		public override GeneratedKind IsGenerated(SyntaxTree tree, CancellationToken cancellationToken) => GeneratedKind.Unknown;

		public override bool TryGetDiagnosticValue(SyntaxTree tree, string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
			=> configs.GetOptionsForSourcePath(tree.FilePath).TreeOptions.TryGetValue(diagnosticId, out severity);

		public override bool TryGetGlobalDiagnosticValue(string diagnosticId, CancellationToken cancellationToken, out ReportDiagnostic severity)
			=> configs.GlobalConfigOptions.TreeOptions.TryGetValue(diagnosticId, out severity);
	}

	private sealed class ConfigOptionsProvider(AnalyzerConfigSet configs) : AnalyzerConfigOptionsProvider
	{
		public override AnalyzerConfigOptions GlobalOptions { get; } = new ConfigOptions(configs.GlobalConfigOptions.AnalyzerOptions);

		public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GetOptions(tree.FilePath);

		public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GetOptions(textFile.Path);

		private ConfigOptions GetOptions(string path) => new(configs.GetOptionsForSourcePath(path).AnalyzerOptions);
	}

	private sealed class ConfigOptions(ImmutableDictionary<string, string> options) : AnalyzerConfigOptions
	{
		public override bool TryGetValue(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value)
			=> options.TryGetValue(key, out value);
	}
}
