using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>
/// The rule of the helper assembly: another product ships the very same dll, so it may reference the framework's Core
/// assemblies, the neutral CodeBrix.GraphicsCore and the three libraries of the add-in - and nothing else of the family.
/// </summary>
public sealed class HelperAssemblyTests
{
	private static readonly Assembly Helper = typeof(ModelView).Assembly;

	private static readonly string[] AllowedLibraries =
	{
		"CodeBrix.GraphicsCore", "CodeBrix.GraphicsCore.Graphics3D", "CodeBrix.Graphics3D.Gltf2", "CodeBrix.Imaging.Drawing.GraphicsCore",
	};

	[Fact]
	public void it_references_core_assemblies_of_the_framework_only()
	{
		//Arrange
		var references = Helper.GetReferencedAssemblies().Select(name => name.Name!).ToArray();

		//Assert
		Helper.GetName().Name.Should().Be("CodeBrix.Platform.UI.GraphicsHelper.Core");
		references.Should().Contain(new[] { "CodeBrix.Platform.UI.Core", "CodeBrix.Platform.UI.Graphics.Core" });
		references.Where(name => name.StartsWith("CodeBrix.Platform", StringComparison.Ordinal) && !name.EndsWith(".Core", StringComparison.Ordinal))
			.Should().BeEmpty();
	}

	[Fact]
	public void besides_the_framework_it_references_the_neutral_graphics_library_the_three_extras_and_dotnet()
	{
		//Act
		var others = Helper.GetReferencedAssemblies().Select(name => name.Name!)
			.Where(name => !name.StartsWith("CodeBrix.Platform", StringComparison.Ordinal) && !name.StartsWith("System.", StringComparison.Ordinal));

		//Assert
		others.Should().BeEquivalentTo(AllowedLibraries);
	}

	[Fact]
	public void no_assembly_it_references_lets_it_see_internals()
	{
		//Act
		var grants = Helper.GetReferencedAssemblies().Select(Assembly.Load)
			.Where(assembly => assembly.GetCustomAttributes<InternalsVisibleToAttribute>().Any(grant => grant.AssemblyName.Split(',')[0] == "CodeBrix.Platform.UI.GraphicsHelper.Core"));

		//Assert
		grants.Should().BeEmpty();
	}

	[Fact]
	public void its_public_types_are_the_eight_helpers_in_the_namespace_of_the_drawing_elements()
	{
		//Assert
		Helper.GetExportedTypes().Select(type => type.FullName).Should().BeEquivalentTo(new[]
		{
			"CodeBrix.Platform.UI.Graphics.GraphicsSceneRenderer", "CodeBrix.Platform.UI.Graphics.ModelSceneRenderer",
			"CodeBrix.Platform.UI.Graphics.SceneModel", "CodeBrix.Platform.UI.Graphics.SceneModelEventArgs",
			"CodeBrix.Platform.UI.Graphics.ModelView", "CodeBrix.Platform.UI.Graphics.OrbitInput",
			"CodeBrix.Platform.UI.Graphics.DrawingView", "CodeBrix.Platform.UI.Graphics.GraphicsAssets",
		});
		typeof(WebGpuRenderView).Namespace.Should().Be(typeof(ModelView).Namespace);
	}
}
