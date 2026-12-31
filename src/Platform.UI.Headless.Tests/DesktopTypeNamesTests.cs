#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CodeBrix.Platform.UI.Desktop;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Headless.Tests;

/// <summary>
/// Ties the names of the desktop half's internal types that stand in strings to the types themselves: renaming a type
/// does not break those strings at compile time.
/// </summary>
public class DesktopTypeNamesTests
{
	private static string ReadSource(string sourceFile)
	{
		var directory = new DirectoryInfo(AppContext.BaseDirectory);
		while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "README-INDEX.txt")))
		{
			directory = directory.Parent;
		}
		directory.Should().NotBeNull("the tests run from inside the repository");
		return File.ReadAllText(Path.Combine(directory!.FullName, sourceFile));
	}

	[Theory]
	[InlineData("src/Platform.UI.Headless.Tests/DispatcherInitializer.cs")]
	[InlineData("src/AddIns/CodeBrix.Platform.SkiaSharp.Views.Tests/DispatcherInitializer.cs")]
	[InlineData("src/AddIns/CodeBrix.Platform.SkiaSharp.Views.Tests/GraphicsImagingInstallPixelsTests.cs")]
	[InlineData("src/AddIns/Platform.UI.AdvancedTextEdit.Tests/DispatcherInitializer.cs")]
	[InlineData("src/AddIns/Platform.UI.CommandBar.Tests/DispatcherInitializer.cs")]
	[InlineData("src/AddIns/Platform.UI.FlexPanel.Tests/DispatcherInitializer.cs")]
	[InlineData("src/AddIns/Platform.UI.Graphics.Tests/DispatcherInitializer.cs")]
	public void When_A_Test_Project_Names_A_Framework_Type_In_A_String_Then_The_Type_Exists(string sourceFile)
	{
		//Act
		var source = ReadSource(sourceFile);
		var named = Regex.Matches(source, "\"(CodeBrix\\.Platform[A-Za-z0-9_.+]*, CodeBrix\\.Platform[A-Za-z0-9_.]*)\"").Select(static match => match.Groups[1].Value).ToArray();

		//Assert
		named.Should().NotBeEmpty("the file finds a framework type by its name");
		named.Should().OnlyContain(static name => Type.GetType(name) != null);
	}

	[Fact]
	public void When_The_TextLayout_Trimming_Roots_Are_Read_Then_They_Are_The_Bootstrap_And_The_Font_Source()
	{
		//Act
		var descriptor = XDocument.Parse(ReadSource("src/AddIns/Platform.UI.TextLayout/ILLink.Descriptors.xml"));
		var roots = descriptor.Descendants("type")
			.Select(static type => Assembly.Load((string)type.Parent!.Attribute("fullname")!).GetType((string)type.Attribute("fullname")!))
			.ToArray();

		//Assert
		roots.Should().Equal(typeof(DesktopPlatformBootstrap), typeof(FontSourceDesktopPlatform));
	}
}
