using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Microsoft.CodeAnalysis.Text;
using CodeBrix.Platform.UI.SourceGenerators.Tests.Verifiers;
using CodeBrix.Platform.UI.SourceGenerators.XamlGenerator;

namespace CodeBrix.Platform.UI.SourceGenerators.Tests.XamlCodeGeneratorTests;

/// <summary>
/// The conditional XAML prefixes <c>desktop</c> and <c>not_desktop</c>, with the include and exclude lists that
/// Platform.UI.SourceGenerators.props gives a desktop head and a project without a head. And the prefix <c>skia</c> on
/// a SkiaSharp namespace: it is an ordinary prefix, except that a desktop head keeps its elements even when
/// <c>mc:Ignorable</c> names it. <c>skia</c> on anything else, and <c>not_skia</c>, are error CBX0009.
/// </summary>
[TestClass]
public class Given_DesktopConditionalXaml
{
	private const string CodeBehind = """
		using Microsoft.UI.Xaml.Controls;

		namespace ConditionalConsumer
		{
			public sealed partial class MainPage : Page
			{
				public MainPage()
				{
					this.InitializeComponent();
				}
			}
		}

		namespace SkiaSharp.Views.Windows
		{
			public partial class SKXamlCanvas : Canvas
			{
			}
		}
		""";

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task When_Desktop_Prefixes_Used_Then_Only_The_Matching_Elements_Are_Generated(bool desktopHead)
	{
		var generated = await GenerateAsync(
			"""
			xmlns:desktop="http://codebrix.platform/desktop"
			xmlns:not_desktop="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
			mc:Ignorable="desktop"
			""",
			"""
			<desktop:TextBlock Text="on-the-desktop" />
			<not_desktop:TextBlock Text="elsewhere" />
			""",
			desktopHead);

		generated.Contains("on-the-desktop").Should().Be(desktopHead);
		generated.Contains("elsewhere").Should().Be(!desktopHead);
	}

	[TestMethod]
	[DataRow(true, false)]
	[DataRow(true, true)]
	[DataRow(false, false)]
	[DataRow(false, true)]
	public async Task When_Skia_Prefix_Is_A_SkiaSharp_Namespace_Then_A_Desktop_Head_Always_Generates_The_Element(bool desktopHead, bool ignorable)
	{
		var generated = await GenerateAsync(
			$"""
			xmlns:skia="using:SkiaSharp.Views.Windows"
			{(ignorable ? "mc:Ignorable=\"skia\"" : "")}
			""",
			"""
			<skia:SKXamlCanvas Tag="the-canvas" />
			""",
			desktopHead);

		generated.Contains("the-canvas").Should().Be(desktopHead || !ignorable);
	}

	[TestMethod]
	[DataRow(true, false)]
	[DataRow(true, true)]
	[DataRow(false, false)]
	public async Task When_Skia_Prefix_Is_A_SkiaSharp_Clr_Namespace_Then_The_Element_Is_Generated(bool desktopHead, bool ignorable)
	{
		var generated = await GenerateAsync(
			$"""
			xmlns:skia="clr-namespace:SkiaSharp.Views.Windows;assembly=ConditionalConsumer"
			{(ignorable ? "mc:Ignorable=\"skia\"" : "")}
			""",
			"""
			<skia:SKXamlCanvas Tag="the-canvas" />
			""",
			desktopHead);

		generated.Should().Contain("the-canvas");
	}

	[TestMethod]
	[DataRow("skia", "http://codebrix.platform/skia", true, false)]
	[DataRow("skia", "http://codebrix.platform/skia", true, true)]
	[DataRow("skia", "http://codebrix.platform/skia", false, false)]
	[DataRow("skia", "http://codebrix.platform/skia", false, true)]
	[DataRow("skia", "using:ConditionalConsumer", true, false)]
	[DataRow("not_skia", "http://schemas.microsoft.com/winfx/2006/xaml/presentation", true, false)]
	[DataRow("not_skia", "http://schemas.microsoft.com/winfx/2006/xaml/presentation", true, true)]
	[DataRow("not_skia", "http://schemas.microsoft.com/winfx/2006/xaml/presentation", false, false)]
	public async Task When_A_Former_Conditional_Prefix_Is_Used_Then_The_Build_Fails(string prefix, string xmlNamespace, bool desktopHead, bool ignorable)
	{
		var (_, errors) = await RunAsync(
			$"""
			xmlns:{prefix}="{xmlNamespace}"
			{(ignorable ? $"mc:Ignorable=\"{prefix}\"" : "")}
			""",
			$"""
			<{prefix}:TextBlock Text="old markup" />
			<TextBlock {prefix}:Text="old markup" />
			""",
			desktopHead);

		// One error for the file, at the first use, and none about a type that is not found.
		var error = errors.Should().ContainSingle().Subject;
		error.Id.Should().Be("CBX0009");
		error.GetMessage().Should().StartWith($"'MainPage.xaml' uses the XAML prefix '{prefix}:'").And.Contain($"Write '{prefix.Replace("skia", "desktop")}:'").And.Contain("http://codebrix.platform/desktop");
		error.Location.GetLineSpan().Path.Should().EndWith("MainPage.xaml");
		error.Location.GetLineSpan().StartLinePosition.Line.Should().Be(7);
	}

	private static async Task<string> GenerateAsync(string namespaces, string content, bool desktopHead)
	{
		var (generated, errors) = await RunAsync(namespaces, content, desktopHead);

		errors.Should().BeEmpty();
		return generated;
	}

	private static async Task<(string Generated, Diagnostic[] Errors)> RunAsync(string namespaces, string content, bool desktopHead)
	{
		var page = $"""
			<Page x:Class="ConditionalConsumer.MainPage"
				xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
				xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
				xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
				{namespaces}>
				<StackPanel>
					{content}
				</StackPanel>
			</Page>
			""";
		var projectRoot = OperatingSystem.IsWindows() ? "C:/Project" : "//Project";
		var references = (await ReferenceAssemblies.Net.Net100.ResolveAsync(LanguageNames.CSharp, CancellationToken.None))
			.AddRange(CodeBrixAssemblyHelper.LoadAssemblies());
		var compilation = CSharpCompilation.Create(
			"ConditionalConsumer",
			[CSharpSyntaxTree.ParseText(CodeBehind, path: $"{projectRoot}/MainPage.xaml.cs")],
			references,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		var xaml = new InMemoryAdditionalText("//Project/0/MainPage.xaml", page);
		var options = new InMemoryOptionsProvider(
			new Dictionary<string, string>
			{
				{ "build_property.MSBuildProjectFullPath", $"{projectRoot}/ConditionalConsumer.csproj" },
				{ "build_property.RootNamespace", "ConditionalConsumer" },
				{ "build_property.Configuration", "Debug" },
				{ "build_property.CodeBrixForceHotReloadCodeGen", "false" },
				{ "build_property.CodeBrixEnableXamlFuzzyMatching", "false" },
				{ "build_property.IncludeXamlNamespacesProperty", desktopHead ? "not_wasm,desktop" : "not_wasm,not_desktop" },
				{ "build_property.ExcludeXamlNamespacesProperty", desktopHead ? "wasm,not_desktop" : "wasm,desktop" },
			},
			xaml.Path,
			new Dictionary<string, string> { { "build_metadata.AdditionalFiles.SourceItemGroup", "Page" } });

		ISourceGenerator generator = new XamlCodeGenerator();
		GeneratorDriver driver = CSharpGeneratorDriver.Create([generator], [xaml], optionsProvider: options);
		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);

		var errors = diagnostics.Concat(output.GetDiagnostics()).Where(static d => d.Severity == DiagnosticSeverity.Error).ToArray();
		return (string.Join("\n", output.SyntaxTrees.Skip(1).Select(static tree => tree.ToString())), errors);
	}

	private sealed class InMemoryAdditionalText(string path, string text) : AdditionalText
	{
		private readonly SourceText _text = SourceText.From(text);

		public override string Path { get; } = path;

		public override SourceText GetText(CancellationToken cancellationToken = default) => _text;
	}

	// Nullable annotations are off for this override, as in Given_AndroidDefinedConsumer.
#nullable disable
	private sealed class InMemoryOptions(IReadOnlyDictionary<string, string> values) : AnalyzerConfigOptions
	{
		public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value);
	}
#nullable restore

	private sealed class InMemoryOptionsProvider(
		IReadOnlyDictionary<string, string> globalOptions,
		string filePath,
		IReadOnlyDictionary<string, string> fileOptions) : AnalyzerConfigOptionsProvider
	{
		private static readonly InMemoryOptions Empty = new(new Dictionary<string, string>());

		public override AnalyzerConfigOptions GlobalOptions { get; } = new InMemoryOptions(globalOptions);

		public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Empty;

		public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
			=> textFile.Path == filePath ? new InMemoryOptions(fileOptions) : Empty;
	}
}
