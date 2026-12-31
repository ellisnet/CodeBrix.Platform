#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Core.Tests;

/// <summary>
/// The host-free Core proof over EVERY Core assembly the family produces (plan gate G6, Phase D): the framework's
/// Core assemblies and every add-in's Core assembly are read from their build output (metadata only - nothing is
/// loaded, so the Skia library an R7 Core references stays out of this process) and their assembly references are
/// checked. No Core assembly may reference a Skia assembly of the platform (the framework's Skia twins, the heads,
/// or any add-in's platform assembly). A Core assembly that is not a Skia-canvas Core (plan rule R7: some add-ins'
/// Cores and, of the framework's, only the one that holds GfxCanvasElement and WebGpuRenderView) may not
/// reference a Skia library (CodeBrix.GraphicsCore, SkiaSharp, HarfBuzzSharp) either, directly or through another Core assembly. The list of assemblies
/// comes from this project's csproj (the CoreAssembly assembly metadata).
/// </summary>
public class CoreAssemblyReferenceTests
{
	/// <summary>The framework's Core assembly of the drawing elements (GfxCanvasElement, WebGpuRenderView): the only one of the framework that may use a Skia library.</summary>
	private const string CanvasElementCore = "CodeBrix.Platform.UI.Graphics.Core";

	/// <summary>Every Core assembly of the family: the framework's first, then the add-ins'.</summary>
	private static readonly string[] ExpectedCoreAssemblies =
	{
		"CodeBrix.Platform.UI.Core", "CodeBrix.Platform.UI.Composition.Core", "CodeBrix.Platform.Core",
		"CodeBrix.Platform.UI.Dispatching.Core", "CodeBrix.Platform.UI.Toolkit.Core", "CodeBrix.Platform.Foundation.Core",
		"CodeBrix.Platform.Foundation.Logging.Core", "CodeBrix.Platform.UI.FluentTheme.Core",
		"CodeBrix.Platform.UI.FluentTheme.v1.Core", "CodeBrix.Platform.UI.FluentTheme.v2.Core",
		"CodeBrix.Platform.UI.Adapter.Microsoft.Extensions.Logging.Core", "CodeBrix.Platform.Extensions.Logging.Core",
		CanvasElementCore,
		"CodeBrix.Platform.UI.FlexPanel.Core", "CodeBrix.Platform.UI.CommandBar.Core", "CodeBrix.Platform.AppSettings.Core",
		"CodeBrix.Platform.UI.AudioPlayer.Core", "CodeBrix.Platform.UI.Graphics3DGL.Core", "CodeBrix.Platform.UI.VideoPlayer.Core",
		"CodeBrix.Platform.UI.TextLayout.Core",
		"CodeBrix.Platform.SkiaSharp.Views.Core", "CodeBrix.Platform.UI.Svg.Core",
		"CodeBrix.Platform.UI.Lottie.Core", "CodeBrix.Platform.UI.AdvancedTextEdit.Core",
		"CodeBrix.Platform.UI.TerminalView.Core", "CodeBrix.Platform.UI.PlotterView.Core",
		"CodeBrix.Platform.UI.GraphicsHelper.Core",
	};

	/// <summary>The platform's Skia-side assemblies: the framework's Skia twins and every add-in's platform assembly.</summary>
	private static readonly string[] PlatformDesktopAssemblies =
	{
		"CodeBrix.Platform.UI", "CodeBrix.Platform.UI.Composition", "CodeBrix.Platform", "CodeBrix.Platform.UI.Dispatching",
		"CodeBrix.Platform.UI.Toolkit",
		"CodeBrix.Platform.UI.CommandBar", "CodeBrix.Platform.AppSettings", "CodeBrix.Platform.UI.AudioPlayer",
		"CodeBrix.Platform.SkiaSharp.Views", "CodeBrix.Platform.UI.Svg", "CodeBrix.Platform.UI.Lottie",
		"CodeBrix.Platform.UI.TextLayout", "CodeBrix.Platform.UI.AdvancedTextEdit", "CodeBrix.Platform.UI.TerminalView",
		"CodeBrix.Platform.UI.PlotterView", "CodeBrix.Platform.UI.Graphics3DGL", "CodeBrix.Platform.UI.VideoPlayer",
		"CodeBrix.Platform.UI.WebView", "CodeBrix.Platform.UI.MediaPlayer", "CodeBrix.Platform.UI.Graphics",
		// Pre-split names of the Core-by-whole libraries: they must not come back as references either.
		"CodeBrix.Platform.Foundation", "CodeBrix.Platform.Foundation.Logging", "CodeBrix.Platform.UI.FluentTheme",
		"CodeBrix.Platform.UI.FluentTheme.v1", "CodeBrix.Platform.UI.FluentTheme.v2",
		"CodeBrix.Platform.UI.Adapter.Microsoft.Extensions.Logging", "CodeBrix.Platform.Extensions.Logging",
		"CodeBrix.Platform.UI.FlexPanel",
	};

	/// <summary>Non-Core family assemblies a Core may reference: build-time tooling kept whole (P14) and the managed GL binding.</summary>
	private static readonly string[] AllowedNonCoreFamilyAssemblies = { "CodeBrix.Platform.Xaml", "CodeBrix.Platform.OpenGL" };

	public static IEnumerable<object[]> CoreAssemblies() =>
		CoreAssemblyEntries().Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => new object[] { k });

	[Fact]
	public void When_The_Core_Assembly_List_Is_Read_Then_It_Names_Every_Core_Assembly_Of_The_Family_And_Each_Is_Built()
	{
		//Arrange
		var entries = CoreAssemblyEntries();

		//Act
		var missingFiles = entries.Where(e => !File.Exists(e.Value.Path)).Select(e => e.Value.Path).ToArray();

		//Assert
		entries.Keys.Should().BeEquivalentTo(ExpectedCoreAssemblies);
		entries.Values.Count(v => v.IsR7).Should().Be(9);
		missingFiles.Should().BeEmpty();
	}

	[Theory]
	[MemberData(nameof(CoreAssemblies))]
	public void When_A_Core_Assembly_Is_Read_Then_It_References_No_Skia_Assembly_Of_The_Platform(string coreAssembly)
	{
		//Arrange
		var entries = CoreAssemblyEntries();
		var entry = entries[coreAssembly];

		//Act
		var (name, references) = ReadReferences(entry.Path);
		var closure = CoreClosure(coreAssembly, entries);

		//Assert
		name.Should().Be(coreAssembly);
		references.Should().NotContain(PlatformDesktopAssemblies);
		references.Should().NotContain(n => n.StartsWith("CodeBrix.Platform.UI.Runtime", StringComparison.Ordinal));
		references.Where(n => n.StartsWith("CodeBrix.Platform", StringComparison.Ordinal))
			.Where(n => !entries.ContainsKey(n) && !AllowedNonCoreFamilyAssemblies.Contains(n))
			.Should().BeEmpty();
		if (!entry.IsR7)
		{
			references.Should().NotContain(n => n.StartsWith("SkiaSharp", StringComparison.Ordinal) || n.StartsWith("HarfBuzzSharp", StringComparison.Ordinal) || n.StartsWith("CodeBrix.GraphicsCore", StringComparison.Ordinal));
			closure.Should().NotContain(n => entries[n].IsR7);
		}
	}

	[Fact]
	public void When_The_Drawing_Elements_Core_Is_Read_Then_It_Holds_Both_Public_Elements_And_The_Internal_Contracts()
	{
		//Arrange
		var entries = CoreAssemblyEntries();
		//The two elements and the public types of WebGpuRenderView's API.
		var publicTypes = new[]
		{
			"GfxCanvasElement", "WebGpuRenderView", "IWebGpuRenderer", "WebGpuFrame", "WebGpuDeviceInfo", "WebGpuFrameDriver", "WebGpuRenderPath",
			"WebGpuRenderViewHandoff", "WebGpuValidationException", "WebGpuDeviceReadyEventArgs", "WebGpuRenderEventArgs", "WebGpuOverlayEventArgs",
			"WebGpuDeviceLostEventArgs", "WebGpuRenderPathChangedEventArgs",
		}.Select(n => "CodeBrix.Platform.UI.Graphics." + n).ToArray();
		//What a platform implements or registers: reached through the friend grants only.
		var contracts = new[]
		{
			"CodeBrix.Platform.Graphics.IHeadGraphiteDevice", "CodeBrix.Platform.UI.Graphics.Contracts.WebGpuRenderViewProvider",
			"CodeBrix.Platform.UI.Graphics.Contracts.IWebGpuRenderEngineHost", "CodeBrix.Platform.UI.Graphics.Contracts.IWebGpuDirectFrameSource",
			"CodeBrix.Platform.UI.Graphics.Contracts.IWebGpuFrameTimer",
		};

		//Act
		var (_, references) = ReadReferences(entries[CanvasElementCore].Path);
		var types = ReadTypes(entries[CanvasElementCore].Path);
		var otherHolders = entries.Where(e => e.Key != CanvasElementCore)
			.Where(e => ReadTypes(e.Value.Path) is var held && publicTypes.Concat(contracts).Any(held.ContainsKey))
			.Select(e => e.Key).ToArray();

		//Assert
		types.Where(t => t.Value).Select(t => t.Key).Should().BeEquivalentTo(publicTypes);
		contracts.Select(c => types[c]).Should().AllBeEquivalentTo(false);
		references.Should().Contain(new[] { "CodeBrix.GraphicsCore", "CodeBrix.Platform.UI.Core" });
		references.Should().NotContain("SkiaSharp");
		otherHolders.Should().BeEmpty();
	}

	/// <summary>Every Core assembly reachable from <paramref name="root"/> through Core-to-Core references (root excluded).</summary>
	private static HashSet<string> CoreClosure(string root, IReadOnlyDictionary<string, (bool IsR7, string Path)> entries)
	{
		var seen = new HashSet<string>(StringComparer.Ordinal);
		var pending = new Stack<string>();
		pending.Push(root);
		while (pending.Count > 0)
		{
			var current = pending.Pop();
			foreach (var reference in ReadReferences(entries[current].Path).References.Where(entries.ContainsKey))
			{
				if (reference != root && seen.Add(reference))
				{
					pending.Push(reference);
				}
			}
		}
		return seen;
	}

	private static (string Name, string[] References) ReadReferences(string path)
	{
		using var stream = File.OpenRead(path);
		using var pe = new PEReader(stream);
		var metadata = pe.GetMetadataReader();
		var name = metadata.GetString(metadata.GetAssemblyDefinition().Name);
		var references = metadata.AssemblyReferences
			.Select(h => metadata.GetString(metadata.GetAssemblyReference(h).Name))
			.ToArray();
		return (name, references);
	}

	/// <summary>The assembly's own top-level types by full name, and whether each is public.</summary>
	private static Dictionary<string, bool> ReadTypes(string path)
	{
		using var stream = File.OpenRead(path);
		using var pe = new PEReader(stream);
		var metadata = pe.GetMetadataReader();
		return metadata.TypeDefinitions
			.Select(metadata.GetTypeDefinition)
			.Where(t => t.GetDeclaringType().IsNil)
			.ToDictionary(
				t => $"{metadata.GetString(t.Namespace)}.{metadata.GetString(t.Name)}",
				t => (t.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public,
				StringComparer.Ordinal);
	}

	internal static Dictionary<string, (bool IsR7, string Path)> CoreAssemblyEntries() =>
		typeof(CoreAssemblyReferenceTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
			.Where(a => a.Key.StartsWith("CoreAssembly:", StringComparison.Ordinal))
			.ToDictionary(
				a => a.Key.Substring("CoreAssembly:".Length),
				a =>
				{
					var parts = a.Value!.Split('|', 2);
					return (parts[0] == "R7", Path.GetFullPath(parts[1]));
				},
				StringComparer.Ordinal);
}
