extern alias emulated;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using CodeBrix.Platform.UI.Graphics3DGL;
using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.Runtime.Linux.FrameBuffer;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Tests;

/// <summary>
/// Ties the names of the head assemblies that stand in string literals to the assemblies themselves: renaming a head
/// does not break those literals at compile time, the code around them only stops recognizing the head.
/// </summary>
public class HeadAssemblyNamesTests
{
	private static readonly Assembly BaseRuntime = typeof(DesktopHost).Assembly;

	private static readonly Dictionary<string, Assembly> Heads = new()
	{
		["Linux"] = typeof(LinuxHostBuilder).Assembly,
		["Windows"] = typeof(WindowsHostBuilder).Assembly,
		["MacOS"] = typeof(MacOSHostBuilder).Assembly,
		["Linux.FrameBuffer"] = typeof(FrameBufferHost).Assembly,
		["Linux.FrameBuffer.Emulated"] = typeof(emulated::CodeBrix.Platform.UI.Runtime.Linux.FrameBuffer.Emulated.TestTarget.LinuxTestTarget).Assembly,
	};

	// The runtime test helpers also ask for a head that is not in this repository.
	private const string BrowserHead = "CodeBrix.Platform.UI.Runtime.WebAssembly.Browser";

	[Theory]
	[InlineData("Linux", false)]
	[InlineData("Windows", false)]
	[InlineData("MacOS", true)]
	[InlineData("Linux.FrameBuffer", true)]
	[InlineData("Linux.FrameBuffer.Emulated", true)]
	public void the_opengl_add_in_recognizes_the_head_by_its_assembly_name(string head, bool expectedGles)
	{
		//Act - the add-in's own source file, compiled into this project
		var recognized = Graphics3DGLHeadDetection.TryClassifyUsesGles(Heads[head].GetName().Name, out var usesGles);

		//Assert
		recognized.Should().BeTrue();
		usesGles.Should().Be(expectedGles);
	}

	[Fact]
	public void the_opengl_add_in_takes_no_other_assembly_for_a_head()
	{
		//Act
		var recognized = Graphics3DGLHeadDetection.TryClassifyUsesGles(BaseRuntime.GetName().Name, out _);

		//Assert
		recognized.Should().BeFalse();
	}

	[Theory]
	[InlineData("src/Platform.UI.RuntimeTests/Helpers/ConditionalTestHelper.cs")]
	[InlineData("src/Platform.UI.RuntimeTests/Helpers/RuntimeTestsPlatformHelper.cs")]
	[InlineData("src/Platform.UI.Core.Tests/AddInCoreTests.cs")]
	[InlineData("src/Platform.UI.Core.Tests/CoreAssemblyReferenceTests.cs")]
	[InlineData("src/Platform.UI.Engine.Tests/EngineIsolationTests.cs")]
	[InlineData("src/Platform.UI.Runtime/Sdl/Hosting/SdlDebugLog.cs")]
	[InlineData("samples/CodeBrixPlatform/ParityDemo/ParityDemo.UI/App.xaml.cs")]
	public void a_head_named_in_a_string_literal_exists(string sourceFile)
	{
		//Arrange
		var directory = new DirectoryInfo(AppContext.BaseDirectory);
		while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "README-INDEX.txt")))
		{
			directory = directory.Parent;
		}
		directory.Should().NotBeNull("the tests run from inside the repository");
		var baseName = BaseRuntime.GetName().Name!;
		var known = Heads.Values.Select(static head => head.GetName().Name!).Append(baseName).Append(baseName + ".").Append(BrowserHead);

		//Act
		var source = File.ReadAllText(Path.Combine(directory!.FullName, sourceFile));
		var named = Regex.Matches(source, "\"(CodeBrix\\.Platform\\.UI\\.Runtime(?:\\.[^\"]*)?)\"").Select(static match => match.Groups[1].Value).ToArray();

		//Assert
		named.Should().NotBeEmpty("the file names a head, or the base runtime, by its assembly name");
		named.Should().OnlyContain(name => known.Contains(name));
	}
}
