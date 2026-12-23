using System.Collections.Generic;
using CodeBrix.Platform.UI.Runtime.Skia.Windows;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences the file type lists of the Windows head's file dialogs.
/// </summary>
public class WindowsFileTypesTests
{
	[Fact]
	public void several_types_get_a_line_for_all_of_them_first()
	{
		//Act
		var result = WindowsFileTypes.ForOpening([".png", ".jpg", ".png", null]);

		//Assert
		result.Should().Equal([new("All files", "*.png;*.jpg"), new("PNG files", "*.png"), new("JPG files", "*.jpg")]);
	}

	[Fact]
	public void one_type_is_the_only_line()
	{
		//Act
		var result = WindowsFileTypes.ForOpening([".txt"]);

		//Assert
		result.Should().Equal([new("TXT files", "*.txt")]);
	}

	[Fact]
	public void a_star_and_an_empty_list_mean_every_file()
	{
		//Assert
		WindowsFileTypes.ForOpening([".txt", "*"]).Should().Equal([new("All files", "*"), new("TXT files", "*.txt")]);
		WindowsFileTypes.ForOpening([]).Should().Equal([new("All files", "*")]);
	}

	[Fact]
	public void what_is_not_an_extension_is_skipped()
	{
		//Act
		var result = WindowsFileTypes.ForOpening(["txt", "*.png", ".tar.gz", ".md"]);

		//Assert
		result.Should().Equal([new("MD files", "*.md")]);
	}

	[Fact]
	public void the_choices_of_a_save_picker_keep_their_names_and_order()
	{
		//Act
		var result = WindowsFileTypes.ForSaving(Choices(("Text", [".txt", ".md"]), ("Picture", [".png", "bad"])));

		//Assert
		result.Should().Equal([new("Text", "*.txt;*.md"), new("Picture", "*.png")]);
	}

	[Theory]
	[InlineData(null, "txt")]
	[InlineData("", "txt")]
	[InlineData(".log", "log")]
	[InlineData("log", null)]
	public void the_default_extension_is_the_applications_or_the_first_offered(string? own, string? expected)
	{
		//Act
		var result = WindowsFileTypes.GetDefaultExtension(own, Choices(("Text", [".txt", ".md"])));

		//Assert
		result.Should().Be(expected);
	}

	private static Dictionary<string, IList<string>> Choices(params (string Name, string[] Extensions)[] choices)
	{
		var result = new Dictionary<string, IList<string>>();
		foreach (var (name, extensions) in choices)
		{
			result.Add(name, extensions);
		}

		return result;
	}
}
