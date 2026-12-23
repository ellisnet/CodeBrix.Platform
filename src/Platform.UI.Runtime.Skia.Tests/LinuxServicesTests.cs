using CodeBrix.Platform.UI.Runtime.Skia.Linux;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences two small rules of the Linux head: which dropped formats are read, and when desktop OpenGL is too old.
/// </summary>
public class LinuxServicesTests
{
	[Fact]
	public void files_and_text_are_read_first_and_protocol_names_not_at_all()
	{
		//Act
		var formats = X11DropTarget.SortFormats(["application/x-own", "image/png", "text/html", "XdndDirectSave0", "UTF8_STRING", "text/uri-list", "TARGETS"]);

		//Assert
		formats.Should().Equal("text/uri-list", "text/html", "UTF8_STRING", "image/png", "application/x-own");
	}

	[Theory]
	[InlineData("1.40", 1.40)]
	[InlineData("3.30 NVIDIA via Cg compiler", 3.30)]
	[InlineData("3.3", 3.30)]
	[InlineData("4.60", 4.60)]
	[InlineData("", null)]
	[InlineData("OpenGL ES GLSL ES 3.20", null)]
	[InlineData(null, null)]
	public void the_shading_languages_version_is_the_number_in_front(string? text, double? expected)
	{
		//Act
		var version = GlxOpenGLWrapper.ParseGlslVersion(text);

		//Assert
		if (expected is null)
		{
			version.Should().BeNull();
		}
		else
		{
			version!.Value.Should().BeApproximately(expected.Value, 0.0001);
		}
	}
}
