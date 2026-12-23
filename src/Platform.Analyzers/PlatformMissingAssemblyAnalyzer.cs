#nullable enable

using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

//CodeBrix warning-cleanup 2026-07-10: analyzer-authoring metadata suggestions intentionally suppressed (English-only descriptors; no customTags; project does not opt into EnforceExtendedAnalyzerRules). Descriptors kept as-is rather than restructured.
#pragma warning disable RS1007, RS1028, RS1036
namespace CodeBrix.Platform.Analyzers; //Was previously: Uno.Analyzers

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public class CodeBrixMissingAssemblyAnalyzer : DiagnosticAnalyzer
{
	internal const string Title = "An assembly required for a component is missing";
	internal const string MessageFormat = "Using '{0}' requires '{1}' NuGet package to be referenced";
	internal const string Category = "Correctness";

	internal static DiagnosticDescriptor Rule = new DiagnosticDescriptor(
#pragma warning disable RS2008 // Enable analyzer release tracking
		"CBX0007",
#pragma warning restore RS2008 // Enable analyzer release tracking
		Title,
		MessageFormat,
		Category,
		DiagnosticSeverity.Warning,
		isEnabledByDefault: true,
		helpLinkUri: "https://github.com/ellisnet/CodeBrix.Platform/blob/main/AGENT-README.txt"
	);

	public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(Rule);

	public override void Initialize(AnalysisContext context)
	{
		context.EnableConcurrentExecution();
		context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);

		context.RegisterCompilationStartAction(context =>
		{
			var assemblies = context.Compilation.ReferencedAssemblyNames.Select(a => a.Name).ToImmutableHashSet();
			var progressRing = context.Compilation.GetTypeByMetadataName("Microsoft.UI.Xaml.Controls.ProgressRing");
			_ = context.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue("build_property.IsCodeBrixHead", out var isCodeBrixHead);
			if (isCodeBrixHead is null || !isCodeBrixHead.Equals("true", StringComparison.OrdinalIgnoreCase))
			{
				return;
			}

			// An Android head renders ProgressRing natively (its Lottie add-in has another assembly name), so the Skia
			// Lottie package this rule asks for is meaningless there.
			if (IsAndroidBuild(context.Options.AnalyzerConfigOptionsProvider.GlobalOptions))
			{
				return;
			}

			context.RegisterOperationAction(context =>
			{
				var objectCreation = (IObjectCreationOperation)context.Operation;
				if (objectCreation.Type is not INamedTypeSymbol type)
				{
					return;
				}

				if (type.DerivesFrom(progressRing) && !assemblies.Contains("CodeBrix.Platform.UI.Lottie"))
				{
					const string lottieNuGetPackageName = "CodeBrix.Platform.Lottie.ApacheLicenseForever";

					context.ReportDiagnostic(Diagnostic.Create(Rule, objectCreation.Syntax.GetLocation(), "ProgressRing", lottieNuGetPackageName));
				}
			}, OperationKind.ObjectCreation);
		});
	}

	/// <summary>
	/// True when the compilation targets Android: the MSBuild property TargetPlatformIdentifier is "android", or (when
	/// that property is not visible to the compiler) the TargetFramework carries the "-android" platform suffix.
	/// </summary>
	internal static bool IsAndroidBuild(AnalyzerConfigOptions globalOptions)
	{
		if (globalOptions.TryGetValue("build_property.TargetPlatformIdentifier", out var platform)
			&& platform.Equals("android", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		return globalOptions.TryGetValue("build_property.TargetFramework", out var targetFramework)
			&& targetFramework.IndexOf("-android", StringComparison.OrdinalIgnoreCase) >= 0;
	}
}
