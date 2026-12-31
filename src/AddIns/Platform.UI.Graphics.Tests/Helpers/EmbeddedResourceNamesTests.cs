using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using CodeBrix.Platform.UI.Graphics.Internal;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>
/// How the build names an embedded file, and the helper's own version of that rule. The files under Assets/names are compiled
/// into this assembly without a name of their own, so the names are the build's; the content of each file is its file name.
/// </summary>
public sealed class EmbeddedResourceNamesTests
{
	/// <summary>The path of a file below Assets/names, and the name the build gave it.</summary>
	public static TheoryData<string, string> Names => new()
	{
		{ "plain/a.txt", "plain.a.txt" },
		// Folders: a character that is not valid in an identifier becomes "_"; a valid one that cannot begin it gets one in front.
		{ "with-hyphen/b-b.txt", "with_hyphen.b-b.txt" },
		{ "with space/c c.txt", "with_space.c c.txt" },
		{ "1st/2.txt", "_1st.2.txt" },
		{ "-lead/l.txt", "_lead.l.txt" },
		{ "under_score/m.txt", "under_score.m.txt" },
		// Each part between the dots of a folder's name is treated so.
		{ "v1.0-x/d.v2.txt", "v1._0_x.d.v2.txt" },
		{ "v1.2.x/j.txt", "v1._2.x.j.txt" },
		// A folder that is nothing but "_" is doubled.
		{ "_/e.txt", "__.e.txt" },
		// The file name is kept as it is.
		{ "a+b (c)/h+(i).txt", "a_b__c_.h+(i).txt" },
	};

	[Theory]
	[MemberData(nameof(Names))]
	public void the_build_names_an_embedded_file_so(string path, string name)
	{
		//Act
		using var stream = TestAssets.Assembly.GetManifestResourceStream(TestAssets.Root + "names." + name);

		//Assert
		stream.Should().NotBeNull($"the build names Assets/names/{path} so");
		using var reader = new StreamReader(stream!);
		reader.ReadToEnd().Should().Be(path.Split('/')[^1]);
	}

	[Theory]
	[MemberData(nameof(Names))]
	public void a_relative_path_becomes_the_end_of_the_name_the_build_gives(string path, string name)
	{
		//Assert
		RelativePath.Parse(path)!.ToResourceNameEnd().Should().Be(name);
	}

	[Fact]
	public void every_file_of_the_names_folder_is_covered_by_the_rule()
	{
		//Act
		var names = TestAssets.Assembly.GetManifestResourceNames().Where(name => name.StartsWith(TestAssets.Root + "names.", StringComparison.Ordinal));

		//Assert
		names.Should().BeEquivalentTo(Names.Select(row => TestAssets.Root + "names." + row.Data.Item2));
	}

	[Theory]
	[InlineData("a.bin", 0, "a.bin")]
	[InlineData("./a.bin", 0, "a.bin")]
	[InlineData("b/./c/../a.bin", 0, "b/a.bin")]
	[InlineData("b\\a.bin", 0, "b/a.bin")]
	[InlineData("../b/a.bin", 1, "b/a.bin")]
	[InlineData("../../a.bin", 2, "a.bin")]
	public void a_path_is_read_with_its_dots_and_backslashes(string path, int levelsUp, string rest)
	{
		//Act
		var parsed = RelativePath.Parse(path)!;

		//Assert
		parsed.LevelsUp.Should().Be(levelsUp);
		string.Join('/', parsed.Segments).Should().Be(rest);
	}

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("/a.bin")]
	[InlineData("a/")]
	[InlineData("..")]
	[InlineData("a/..")]
	[InlineData("https://example.com/a.bin")]
	public void what_is_not_a_relative_path_to_a_file_is_refused(string path)
	{
		//Assert
		RelativePath.Parse(path).Should().BeNull();
	}

	[Fact]
	public void the_names_of_an_assembly_are_read_once()
	{
		//Assert
		EmbeddedResource.GetNames(TestAssets.Assembly).Should().BeSameAs(EmbeddedResource.GetNames(TestAssets.Assembly));
	}

	[Fact]
	public void keeping_the_names_does_not_keep_an_unloadable_assembly()
	{
		//Act
		var context = ReadNamesInAContextOfItsOwn();
		for (var i = 0; i < 20 && context.IsAlive; i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}

		//Assert
		context.IsAlive.Should().BeFalse();
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference ReadNamesInAContextOfItsOwn()
	{
		var context = new AssemblyLoadContext("unloadable", isCollectible: true);
		var assembly = context.LoadFromAssemblyPath(TestAssets.Assembly.Location);
		assembly.Should().NotBeSameAs(TestAssets.Assembly);
		EmbeddedResource.GetNames(assembly).Should().NotBeEmpty();
		context.Unload();
		return new WeakReference(context);
	}
}
