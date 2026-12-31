using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using CodeBrix.Graphics3D.Gltf2.Schema2;
using CodeBrix.GraphicsCore.Graphics3D;
using CodeBrix.GraphicsCore.WebGpu.Native;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Graphics.Tests.Helpers;

/// <summary>Assets from both places an application keeps them, one-file and multi-file models, and what is said when something is
/// missing.</summary>
public sealed class GraphicsAssetsTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>The same model from both places.</summary>
	public static TheoryData<string> Panels => new() { TestAssets.EmbeddedPanel.OriginalString, TestAssets.PackagePanel.OriginalString };

	private static GraphicsContext CreateGraphics()
	{
		TestGpu.RequireAdapter();
		return GraphicsContext.Create(CodeBrix.GraphicsCore.WebGpu.Native.WebGpuRenderPath.Cpu);
	}

	private static async Task<T> FailureOf<T>(Task task)
		where T : Exception
	{
		var exception = await Record.ExceptionAsync(() => task);
		exception.Should().BeOfType<T>();
		return (T)exception!;
	}

	// ------------------------------------------------------------ opening

	[Theory]
	[InlineData("embedded://CodeBrix.Platform.UI.Graphics.Tests/(assembly).Assets.models.not-a-model.gltf")]
	[InlineData("ms-appx:///Assets/models/not-a-model.gltf")]
	public async Task an_asset_is_opened_from_both_places(string source)
	{
		//Act
		using var stream = await GraphicsAssets.OpenAsync(new Uri(source), Token);
		var bytes = await GraphicsAssets.ReadAllBytesAsync(new Uri(source), Token);

		//Assert
		stream.CanSeek.Should().BeTrue();
		stream.Position.Should().Be(0);
		new StreamReader(stream).ReadToEnd().Should().Be("{ \"asset\": ");
		bytes.Should().Equal("{ \"asset\": "u8.ToArray());
	}

	[Theory]
	[InlineData("https://example.com/a.glb", "'https'")]
	[InlineData("ms-appdata:///local/a.glb", "'ms-appdata'")]
	[InlineData("file:///a.glb", "'file'")]
	public async Task another_scheme_is_refused_by_name(string source, string named)
	{
		//Arrange
		var uri = new Uri(source);

		//Assert
		(await FailureOf<NotSupportedException>(GraphicsAssets.OpenAsync(uri, Token))).Message.Should().Contain(named);
		(await FailureOf<NotSupportedException>(GraphicsAssets.ReadAllBytesAsync(uri, Token))).Message.Should().Contain(named);
		(await FailureOf<NotSupportedException>(GraphicsAssets.OpenModelAsGlbAsync(uri, Token))).Message.Should().Contain(named);
	}

	[Fact]
	public async Task a_relative_uri_is_refused()
	{
		//Assert
		(await FailureOf<NotSupportedException>(GraphicsAssets.OpenAsync(new Uri("Assets/a.glb", UriKind.Relative), Token))).Message.Should().Contain("relative");
	}

	[Fact]
	public async Task null_is_refused()
	{
		//Assert
		await FailureOf<ArgumentNullException>(GraphicsAssets.OpenAsync(null!, Token));
		await FailureOf<ArgumentNullException>(GraphicsAssets.LoadModelAsync(null!, TestAssets.EmbeddedPanel, null, Token));
	}

	// ------------------------------------------------------------ missing

	[Fact]
	public async Task a_missing_resource_names_the_assembly_and_the_candidates()
	{
		//Act: the same file name, in another folder.
		var failure = await FailureOf<FileNotFoundException>(GraphicsAssets.OpenAsync(TestAssets.Embedded("models.wrong.panel.gltf"), Token));

		//Assert
		failure.Message.Should().Contain($"{TestAssets.Root}models.wrong.panel.gltf").And.Contain($"'{TestAssets.AssemblyName}'")
			.And.Contain($"{TestAssets.Root}models.panel.panel.gltf").And.NotContain("scattered");
	}

	[Fact]
	public async Task a_missing_resource_whose_file_name_is_nowhere_names_those_of_its_kind()
	{
		//Act
		var failure = await FailureOf<FileNotFoundException>(GraphicsAssets.OpenAsync(TestAssets.Embedded("models.chest.gltf"), Token));

		//Assert
		failure.Message.Should().Contain("scattered.gltf").And.Contain("panel.gltf").And.NotContain(".png");
	}

	[Fact]
	public async Task a_missing_assembly_is_named()
	{
		//Assert
		(await FailureOf<FileNotFoundException>(GraphicsAssets.OpenAsync(new Uri("embedded://No.Such.Assembly/a.glb"), Token))).Message.Should().Contain("No.Such.Assembly");
	}

	[Theory]
	[InlineData("ms-appx:///Assets/models/missing.glb")]
	[InlineData("ms-appx:///No/Such/Folder/missing.glb")]
	public async Task a_missing_package_file_is_named(string source)
	{
		//Assert: and nothing was made where the file would be.
		(await FailureOf<FileNotFoundException>(GraphicsAssets.OpenAsync(new Uri(source), Token))).Message.Should().Contain(source);
		File.Exists(Path.Combine(AppContext.BaseDirectory, new Uri(source).AbsolutePath.TrimStart('/'))).Should().BeFalse();
	}

	[Fact]
	public async Task a_missing_side_file_of_an_embedded_model_names_the_path_the_assembly_and_the_candidates()
	{
		//Act
		var failure = await FailureOf<FileNotFoundException>(GraphicsAssets.OpenModelAsGlbAsync(TestAssets.Embedded("models.scattered.scattered.gltf"), Token));

		//Assert
		failure.Message.Should().Contain("'geometry.bin'").And.Contain($"'{TestAssets.AssemblyName}'").And.Contain($"{TestAssets.Root}models.elsewhere.geometry.bin").And.Contain(".gltfjson");
	}

	[Fact]
	public async Task a_missing_side_file_of_a_package_model_names_the_path()
	{
		//Act
		var failure = await FailureOf<FileNotFoundException>(GraphicsAssets.OpenModelAsGlbAsync(new Uri("ms-appx:///Assets/models/scattered/scattered.gltf"), Token));

		//Assert
		failure.Message.Should().Contain("'geometry.bin'").And.Contain("ms-appx:///Assets/models/scattered/geometry.bin");
	}

	// ------------------------------------------------------------ models of several files

	[Theory]
	[MemberData(nameof(Panels))]
	public async Task a_model_of_several_files_is_packed_into_one(string source)
	{
		//Act
		using var stream = await GraphicsAssets.OpenModelAsGlbAsync(new Uri(source), Token);

		//Assert: everything is inside, and the content is what the files hold.
		TestAssets.IsGlb(stream).Should().BeTrue();
		var model = ModelRoot.ReadGLB(stream);
		model.LogicalMeshes.Single().Primitives.Single().GetVertexAccessor("POSITION").AsVector3Array().Count.Should().Be(4);
		model.LogicalAnimations.Select(clip => clip.Name).Should().Equal("show", "hide");
		var picture = await GraphicsAssets.ReadAllBytesAsync(TestAssets.Embedded("models.panel.two_part_folder.colour map.png"), Token);
		model.LogicalImages.Single().Content.Content.ToArray().Should().Equal(picture);
	}

	[Fact]
	public async Task a_glb_is_opened_as_it_is()
	{
		//Arrange
		using var packed = await GraphicsAssets.OpenModelAsGlbAsync(TestAssets.EmbeddedPanel, Token);
		var bytes = new MemoryStream();
		packed.CopyTo(bytes);
		var path = Path.Combine(AppContext.BaseDirectory, "Assets", $"packed-{Guid.NewGuid():N}.glb");
		File.WriteAllBytes(path, bytes.ToArray());

		try
		{
			//Act
			using var stream = await GraphicsAssets.OpenModelAsGlbAsync(new Uri("ms-appx:///Assets/" + Path.GetFileName(path)), Token);

			//Assert
			var again = new MemoryStream();
			stream.CopyTo(again);
			again.ToArray().Should().Equal(bytes.ToArray());
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Theory]
	[InlineData("embedded://CodeBrix.Platform.UI.Graphics.Tests/(assembly).Assets.models.kit.sign.glb")]
	[InlineData("ms-appx:///Assets/models/kit/sign.glb")]
	public async Task a_glb_whose_picture_is_a_file_beside_it_gets_it(string source)
	{
		//Act
		using var stream = await GraphicsAssets.OpenModelAsGlbAsync(new Uri(source), Token);

		//Assert: the buffer that was inside is still there, and the picture has come in.
		var picture = await GraphicsAssets.ReadAllBytesAsync(TestAssets.Embedded("models.kit.Textures.colour.png"), Token);
		var model = ModelRoot.ReadGLB(stream);
		model.LogicalImages.Single().Content.Content.ToArray().Should().Equal(picture);
		model.LogicalMeshes.Single().Primitives.Single().GetVertexAccessor("POSITION").AsVector3Array().Count.Should().Be(4);
		model.LogicalAnimations.Should().HaveCount(2);
	}

	[Theory]
	[InlineData(3)]
	[InlineData(16)]
	[InlineData(100)]
	public async Task a_glb_that_is_cut_short_is_refused(int length)
	{
		//Arrange
		using var packed = await GraphicsAssets.OpenModelAsGlbAsync(TestAssets.EmbeddedPanel, Token);
		var start = new byte[length];
		packed.ReadExactly(start);
		var before = GraphicsAssets.PackageFileOpener;
		GraphicsAssets.PackageFileOpener = (_, _) => Task.FromResult<Stream>(new MemoryStream(start));
		try
		{
			//Assert
			(await FailureOf<InvalidDataException>(GraphicsAssets.OpenModelAsGlbAsync(new Uri("ms-appx:///cut.glb"), Token))).Message.Should().Contain("'cut.glb'");
		}
		finally
		{
			GraphicsAssets.PackageFileOpener = before;
		}
	}

	[Fact]
	public async Task a_gltfjson_finds_the_files_that_are_not_beside_the_model()
	{
		//Act
		using var stream = await GraphicsAssets.OpenModelAsGlbAsync(TestAssets.EmbeddedScatteredList, Token);

		//Assert: the list says which of the two pictures of the same name it is.
		var picture = await GraphicsAssets.ReadAllBytesAsync(TestAssets.Embedded("models.elsewhere.blue.pictures.colour.png"), Token);
		ModelRoot.ReadGLB(stream).LogicalImages.Single().Content.Content.ToArray().Should().Equal(picture);
	}

	[Theory]
	[InlineData("embedded://CodeBrix.Platform.UI.Graphics.Tests/(assembly).Assets.models.not-a-model.gltf", "'(assembly).Assets.models.not-a-model.gltf'")]
	[InlineData("ms-appx:///Assets/models/not-a-model.gltf", "'not-a-model.gltf'")]
	[InlineData("ms-appx:///Assets/pictures/green%20sky.png", "'green sky.png'")]
	public async Task what_is_not_a_model_is_refused_with_its_name(string source, string name)
	{
		//Assert
		(await FailureOf<InvalidDataException>(GraphicsAssets.OpenModelAsGlbAsync(new Uri(source), Token))).Message.Should().Contain(name);
	}

	// ------------------------------------------------------------ onto the GPU

	[Theory]
	[MemberData(nameof(Panels))]
	public async Task a_model_and_a_picture_are_loaded(string source)
	{
		//Arrange
		using var graphics = CreateGraphics();
		var picture = new Uri(source.Replace("panel.panel.gltf", "panel.two_part_folder.colour map.png", StringComparison.Ordinal)
			.Replace("panel/panel.gltf", "panel/two-part%20folder/colour%20map.png", StringComparison.Ordinal));

		//Act
		using var model = await GraphicsAssets.LoadModelAsync(graphics, new Uri(source), null, Token);
		using var texture = await GraphicsAssets.LoadTextureAsync(graphics, picture, null, Token);

		//Assert
		model.AnimationNames.Should().Equal("show", "hide");
		model.Materials.Single().BaseColorTexture.Texture!.Width.Should().Be(2);
		model.Name.Should().Be(source.Split('/')[^1]);
		(texture.Width, texture.Height).Should().Be((2, 2));
		texture.ReadRgba().Take(4).Should().Equal((byte)255, (byte)0, (byte)0, (byte)255);
	}

	// ------------------------------------------------------------ a package whose files cannot seek

	[Fact]
	public async Task every_call_works_with_package_files_that_cannot_seek()
	{
		//Arrange
		using var graphics = CreateGraphics();
		using var _ = TestAssets.ServePackageFilesWithoutSeeking();
		var picture = new Uri("ms-appx:///Assets/pictures/green%20sky.png");

		//Act
		using var opened = await GraphicsAssets.OpenAsync(picture, Token);
		var bytes = await GraphicsAssets.ReadAllBytesAsync(picture, Token);
		using var glb = await GraphicsAssets.OpenModelAsGlbAsync(TestAssets.PackagePanel, Token);
		using var model = await GraphicsAssets.LoadModelAsync(graphics, TestAssets.PackagePanel, null, Token);
		using var texture = await GraphicsAssets.LoadTextureAsync(graphics, picture, null, Token);

		//Assert
		opened.CanSeek.Should().BeTrue();
		opened.Length.Should().Be(bytes.Length);
		bytes.Should().Equal(await GraphicsAssets.ReadAllBytesAsync(TestAssets.EmbeddedGreenSky, Token));
		TestAssets.IsGlb(glb).Should().BeTrue();
		model.AnimationNames.Should().Equal("show", "hide");
		(texture.Width, texture.Height).Should().Be((16, 8));
	}

	[Fact]
	public async Task a_glb_from_a_package_file_that_cannot_seek_is_opened_so_that_it_can()
	{
		//Arrange
		using var packed = await GraphicsAssets.OpenModelAsGlbAsync(TestAssets.EmbeddedPanel, Token);
		var before = GraphicsAssets.PackageFileOpener;
		var served = new ForwardOnlyStream(packed);
		GraphicsAssets.PackageFileOpener = (_, _) => Task.FromResult<Stream>(served);
		try
		{
			//Act
			using var glb = await GraphicsAssets.OpenModelAsGlbAsync(new Uri("ms-appx:///any.glb"), Token);

			//Assert
			glb.CanSeek.Should().BeTrue();
			TestAssets.IsGlb(glb).Should().BeTrue();
			served.IsDisposed.Should().BeTrue();
		}
		finally
		{
			GraphicsAssets.PackageFileOpener = before;
		}
	}
}
