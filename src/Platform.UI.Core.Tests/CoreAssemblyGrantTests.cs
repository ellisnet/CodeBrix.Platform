#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Core.Tests;

/// <summary>
/// The InternalsVisibleTo grants that let the platform assemblies of CodeBrix.Android and CodeBrix.Mobile provide the
/// framework's drawing elements: the one that hosts GfxCanvasElement (Canvas) and the one that holds the WebGPU view
/// (Graphics), each with its tests. A published package fixes these names, so every Core assembly they reach into must
/// carry all of them. Read from each assembly's metadata, like the references in CoreAssemblyReferenceTests.
/// </summary>
public class CoreAssemblyGrantTests
{
	/// <summary>The platform assemblies of the drawing elements, and their tests.</summary>
	private static readonly string[] DrawingElementGrants =
	{
		"CodeBrix.Android.UI.Graphics", "CodeBrix.Android.UI.Graphics.Tests",
		"CodeBrix.Mobile.UI.Graphics", "CodeBrix.Mobile.UI.Graphics.Tests",
		"CodeBrix.Android.UI.Canvas", "CodeBrix.Android.UI.Canvas.Tests",
		"CodeBrix.Mobile.UI.Canvas", "CodeBrix.Mobile.UI.Canvas.Tests",
	};

	[Theory]
	[InlineData("CodeBrix.Platform.UI.Graphics.Core")]
	[InlineData("CodeBrix.Platform.UI.Core")]
	[InlineData("CodeBrix.Platform.UI.Composition.Core")]
	[InlineData("CodeBrix.Platform.UI.Dispatching.Core")]
	[InlineData("CodeBrix.Platform.UI.Toolkit.Core")]
	[InlineData("CodeBrix.Platform.Core")]
	public void When_A_Core_Assembly_Is_Read_Then_It_Grants_Every_Platform_Assembly_Of_The_Drawing_Elements(string coreAssembly)
	{
		//Arrange
		var path = CoreAssemblyReferenceTests.CoreAssemblyEntries()[coreAssembly].Path;

		//Act
		var granted = ReadGrants(path);

		//Assert
		//Equivalent, not only contained: the names these replaced (a WebGpu assembly per platform) must not come back.
		granted.Where(n => Regex.IsMatch(n, @"^CodeBrix\.(Android|Mobile)\.UI\.(Graphics|Canvas|WebGpu)(\.Tests)?$"))
			.Should().BeEquivalentTo(DrawingElementGrants);
	}

	private static string[] ReadGrants(string path)
	{
		using var stream = File.OpenRead(path);
		using var pe = new PEReader(stream);
		var metadata = pe.GetMetadataReader();
		var grants = new List<string>();
		foreach (var handle in metadata.GetAssemblyDefinition().GetCustomAttributes())
		{
			var attribute = metadata.GetCustomAttribute(handle);
			if (attribute.Constructor.Kind != HandleKind.MemberReference
				|| metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent is not { Kind: HandleKind.TypeReference } type
				|| metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)type).Name) != "InternalsVisibleToAttribute")
			{
				continue;
			}

			//The attribute's value: a two-byte prolog, then the one constructor argument.
			var value = metadata.GetBlobReader(attribute.Value);
			value.ReadUInt16();
			grants.Add(value.ReadSerializedString() ?? "");
		}

		return grants.ToArray();
	}
}
