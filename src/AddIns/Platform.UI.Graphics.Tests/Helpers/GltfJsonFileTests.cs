using System;
using System.IO;
using System.Text;
using CodeBrix.Platform.UI.Graphics.Internal;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>
/// The rules of a .gltfjson file, over the resources of this assembly. The text is given to the reader as if it were the
/// resource Assets/models/panel/panel.gltfjson, so relative entries are beside that.
/// </summary>
public sealed class GltfJsonFileTests
{
	private const string Assembly = TestAssets.AssemblyName;
	private const string Models = TestAssets.Root + "models.";
	private static readonly Uri BesideThePanel = TestAssets.Embedded("models.panel.panel.gltfjson");

	private static GltfJsonFile Read(string json, Uri? source = null) => new(Encoding.UTF8.GetBytes(json), source ?? BesideThePanel);

	private static string? Find(GltfJsonFile file, string path) => file.FindSideFile(RelativePath.Parse(path)!).Name;

	private static string Refusal(Action read)
	{
		var exception = Record.Exception(read);
		exception.Should().BeOfType<InvalidDataException>();
		return exception!.Message;
	}

	// ------------------------------------------------------------ the four forms

	[Fact]
	public void form_one_names_the_model_and_the_files_by_full_name()
	{
		//Act
		var file = Read($$"""
			{ "model": "embedded://{{Assembly}}/{{Models}}panel.panel.gltf",
			  "files": { "panel.bin": "embedded://{{Assembly}}/{{Models}}panel.panel.bin",
			             "pictures/colour.png": "embedded://{{Assembly}}/{{Models}}elsewhere.blue.pictures.colour.png" } }
			""", new Uri("ms-appx:///anywhere/panel.gltfjson"));

		//Assert
		file.Model.Name.Should().Be(Models + "panel.panel.gltf");
		Find(file, "panel.bin").Should().Be(Models + "panel.panel.bin");
		Find(file, "pictures/colour.png").Should().Be(Models + "elsewhere.blue.pictures.colour.png");
	}

	[Fact]
	public void form_two_names_the_assembly_and_gives_relative_paths()
	{
		//Act
		var file = Read($$"""
			{ "assembly": "{{Assembly}}", "model": "panel.gltf",
			  "files": { "panel.bin": "panel.bin", "pictures/colour.png": "red/pictures/colour.png" } }
			""", new Uri("ms-appx:///anywhere/panel.gltfjson"));

		//Assert
		file.Model.Name.Should().Be(Models + "panel.panel.gltf");
		Find(file, "panel.bin").Should().Be(Models + "panel.panel.bin");
		Find(file, "pictures/colour.png").Should().Be(Models + "elsewhere.red.pictures.colour.png");
	}

	[Fact]
	public void form_three_lists_the_files_by_full_name()
	{
		//Act
		var file = Read($$"""
			{ "model": "embedded://{{Assembly}}/{{Models}}panel.panel.gltf",
			  "fileList": [ "embedded://{{Assembly}}/{{Models}}elsewhere.geometry.bin", "embedded://{{Assembly}}/{{Models}}elsewhere.blue.pictures.colour.png" ] }
			""");

		//Assert: a path of the model finds its entry by the end of the name.
		Find(file, "geometry.bin").Should().Be(Models + "elsewhere.geometry.bin");
		Find(file, "pictures/colour.png").Should().Be(Models + "elsewhere.blue.pictures.colour.png");
	}

	[Fact]
	public void form_four_names_the_assembly_and_lists_relative_paths()
	{
		//Act
		var file = Read($$"""
			{ "assembly": "{{Assembly}}", "model": "panel.gltf",
			  "fileList": [ "panel.bin", "two-part folder/1st/clips.bin", "two-part folder/colour map.png" ] }
			""");

		//Assert
		Find(file, "panel.bin").Should().Be(Models + "panel.panel.bin");
		Find(file, "./two-part folder/1st/clips.bin").Should().Be(Models + "panel.two_part_folder._1st.clips.bin");
		Find(file, "two-part folder/colour map.png").Should().Be(Models + "panel.two_part_folder.colour map.png");
	}

	// ------------------------------------------------------------ which assembly is searched

	[Theory]
	[InlineData("")]
	[InlineData("\"assembly\": \"\",")]
	[InlineData("\"assembly\": \"  \",")]
	[InlineData("\"assembly\": null,")]
	public void without_an_assembly_a_relative_path_is_beside_the_file(string assembly)
	{
		//Act: scattered.gltf is in the assembly, but not beside this file.
		var file = Read($$"""{ {{assembly}} "model": "panel.gltf", "files": { "a.bin": "../elsewhere/geometry.bin" } }""");
		var refusal = Refusal(() => Read($$"""{ {{assembly}} "model": "scattered.gltf" }"""));

		//Assert
		file.Model.Name.Should().Be(Models + "panel.panel.gltf");
		Find(file, "a.bin").Should().Be(Models + "elsewhere.geometry.bin");
		refusal.Should().Contain("scattered.gltf").And.Contain($"'{Assembly}'").And.Contain(Models + "scattered.scattered.gltf");
	}

	[Fact]
	public void with_an_assembly_the_whole_of_it_is_searched()
	{
		//Assert
		Read($$"""{ "assembly": "{{Assembly}}", "model": "scattered.gltf" }""").Model.Name.Should().Be(Models + "scattered.scattered.gltf");
	}

	[Fact]
	public void nothing_is_taken_from_an_assembly_the_file_does_not_name()
	{
		//Act: the model is in this assembly, and the file is too, but it names another one.
		var refusal = Refusal(() => Read("""{ "assembly": "CodeBrix.Platform.UI.Core", "model": "panel.gltf" }"""));

		//Assert
		refusal.Should().Contain("'CodeBrix.Platform.UI.Core'").And.NotContain(Assembly + "'");
	}

	[Fact]
	public void the_application_assembly_is_a_dot_and_is_missing_without_an_application()
	{
		//Assert: no application is created in this test process. The UIReqs scenarios load a model through a dot.
		Refusal(() => Read("""{ "assembly": ".", "model": "panel.gltf" }""")).Should().Contain("no application was created");
	}

	[Fact]
	public void an_assembly_that_is_not_there_is_named()
	{
		//Assert
		Refusal(() => Read("""{ "assembly": "No.Such.Assembly", "model": "panel.gltf" }""")).Should().Contain("'No.Such.Assembly'");
		Refusal(() => Read("""{ "model": "embedded://No.Such.Assembly/panel.gltf" }""")).Should().Contain("'No.Such.Assembly'");
	}

	[Fact]
	public void a_file_that_is_no_resource_needs_the_assembly_for_a_relative_path()
	{
		//Assert
		Refusal(() => Read("""{ "model": "panel.gltf" }""", new Uri("ms-appx:///a/panel.gltfjson"))).Should().Contain("'assembly'");
	}

	// ------------------------------------------------------------ an entry

	[Fact]
	public void a_bare_full_resource_name_is_a_relative_path_and_nothing_else()
	{
		//Act: beside the file there is no such name, though the assembly has exactly this one.
		var refusal = Refusal(() => Read($$"""{ "model": "{{Models}}panel.panel.gltf" }"""));

		//Assert
		refusal.Should().Contain($"'{Models}panel.panel.gltf'").And.Contain("matches no embedded resource beside the file");
	}

	[Fact]
	public void an_entry_that_matches_several_resources_is_an_error_that_names_them()
	{
		//Act
		var refusal = Refusal(() => Read($$"""{ "assembly": "{{Assembly}}", "model": "panel.gltf", "files": { "x.png": "pictures/colour.png" } }"""));

		//Assert
		refusal.Should().Contain("'x.png'").And.Contain("matches 2 embedded resources").And.Contain($"'{Assembly}'")
			.And.Contain(Models + "elsewhere.red.pictures.colour.png").And.Contain(Models + "elsewhere.blue.pictures.colour.png");
	}

	[Fact]
	public void an_entry_that_matches_nothing_is_an_error_even_when_the_model_does_not_use_it()
	{
		//Act
		var refusal = Refusal(() => Read("""{ "model": "panel.gltf", "fileList": [ "missing/panel.bin" ] }"""));

		//Assert
		refusal.Should().Contain("'missing/panel.bin'").And.Contain($"'{Assembly}'").And.Contain(Models + "panel.panel.bin");
	}

	[Fact]
	public void an_embedded_uri_must_name_a_resource_exactly()
	{
		//Assert
		Refusal(() => Read($$"""{ "model": "embedded://{{Assembly}}/panel.gltf" }""")).Should().Contain(Models + "panel.panel.gltf");
	}

	[Fact]
	public void another_kind_of_uri_is_no_entry()
	{
		//Assert
		Refusal(() => Read("""{ "model": "ms-appx:///Assets/models/panel/panel.gltf" }""")).Should().Contain("neither an embedded:// URI nor a relative path");
	}

	// ------------------------------------------------------------ files and fileList

	[Fact]
	public void files_decides_where_both_name_a_path()
	{
		//Act
		var file = Read("""
			{ "model": "panel.gltf", "files": { "pictures/colour.png": "../elsewhere/red/pictures/colour.png" },
			  "fileList": [ "../elsewhere/blue/pictures/colour.png", "panel.bin" ] }
			""");

		//Assert
		Find(file, "pictures/colour.png").Should().Be(Models + "elsewhere.red.pictures.colour.png");
		Find(file, "panel.bin").Should().Be(Models + "panel.panel.bin");
	}

	[Fact]
	public void a_path_that_several_entries_of_the_list_end_with_is_an_error()
	{
		//Arrange
		var file = Read("""{ "model": "panel.gltf", "fileList": [ "../elsewhere/red/pictures/colour.png", "../elsewhere/blue/pictures/colour.png" ] }""");

		//Assert
		Find(file, "red/pictures/colour.png").Should().Be(Models + "elsewhere.red.pictures.colour.png");
		Refusal(() => Find(file, "pictures/colour.png")).Should().Contain("'pictures/colour.png'").And.Contain("2 entries")
			.And.Contain(Models + "elsewhere.red.pictures.colour.png").And.Contain(Models + "elsewhere.blue.pictures.colour.png");
	}

	[Fact]
	public void a_path_nobody_names_is_an_error_although_the_file_is_beside_the_model()
	{
		//Arrange
		var file = Read("""{ "model": "panel.gltf", "fileList": [ "../elsewhere/geometry.bin" ] }""");

		//Assert
		Refusal(() => Find(file, "panel.bin")).Should().Contain("'panel.bin'").And.Contain(Models + "elsewhere.geometry.bin");
	}

	[Fact]
	public void the_end_of_a_name_begins_after_a_dot()
	{
		//Arrange
		var file = Read("""{ "model": "panel.gltf", "fileList": [ "../elsewhere/geometry.bin" ] }""");

		//Assert: "geometry.bin" ends with "metry.bin", which is another file name.
		Refusal(() => Find(file, "metry.bin")).Should().Contain("'metry.bin'");
	}

	[Fact]
	public void a_list_that_names_only_the_model_takes_the_files_beside_it()
	{
		//Arrange
		var file = Read("""{ "model": "../panel/panel.gltf" }""", TestAssets.EmbeddedScatteredList);

		//Assert
		Find(file, "panel.bin").Should().Be(Models + "panel.panel.bin");
		Refusal(() => Find(file, "geometry.bin")).Should().Contain("'geometry.bin'").And.Contain(Models + "elsewhere.geometry.bin");
	}

	[Fact]
	public void the_paths_of_files_may_be_written_as_the_model_writes_them()
	{
		//Act
		var file = Read("""{ "model": "panel.gltf", "files": { "./a%20b/c.bin": "panel.bin" } }""");

		//Assert
		Find(file, "a b/c.bin").Should().Be(Models + "panel.panel.bin");
	}

	// ------------------------------------------------------------ the JSON

	[Theory]
	[InlineData("", "could not be read")]
	[InlineData("{ \"model\": ", "could not be read")]
	[InlineData("[]", "not a JSON object")]
	[InlineData("{}", "no 'model'")]
	[InlineData("{ \"model\": 3 }", "'model' must be a JSON string")]
	[InlineData("{ \"model\": \"panel.gltf\", \"files\": [] }", "'files' must be a JSON object")]
	[InlineData("{ \"model\": \"panel.gltf\", \"files\": { \"a.bin\": 1 } }", "'a.bin'")]
	[InlineData("{ \"model\": \"panel.gltf\", \"files\": { \"a.bin\": \"panel.bin\", \"./a.bin\": \"panel.bin\" } }", "more than once")]
	[InlineData("{ \"model\": \"panel.gltf\", \"fileList\": {} }", "'fileList' must be a JSON array")]
	[InlineData("{ \"model\": \"panel.gltf\", \"fileList\": [ null ] }", "'fileList'")]
	public void what_cannot_be_read_is_refused_with_the_reason(string json, string reason)
	{
		//Assert
		Refusal(() => Read(json)).Should().Contain(reason).And.Contain("panel.gltfjson");
	}

	[Fact]
	public void a_byte_order_mark_comments_and_trailing_commas_are_accepted()
	{
		//Assert
		Read("\uFEFF{ /* the chest */ \"model\": \"panel.gltf\", }").Model.Name.Should().Be(Models + "panel.panel.gltf");
	}
}
