#nullable enable

using System;
using System.Reflection;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Core.Tests;

/// <summary>
/// The renderer flags of the removed heads: still there, so an application that sets one compiles, but obsolete, and
/// the message names what replaced them.
/// </summary>
public class RetiredRendererFlagTests
{
	[Theory]
	[InlineData("UseVulkanOnX11")]
	[InlineData("UseOpenGLOnX11")]
	[InlineData("PreferGLESOverGLOnX11")]
	[InlineData("UseVulkanOnWayland")]
	[InlineData("ForceVulkanOnWayland")]
	[InlineData("UseOpenGLOnWayland")]
	[InlineData("UseOpenGLOnWin32")]
	[InlineData("UseMetalOnMacOS")]
	public void a_retired_flag_can_still_be_set_and_says_what_replaced_it(string name)
	{
		//Arrange
		var flag = typeof(FeatureConfiguration.Rendering).GetProperty(name, BindingFlags.Public | BindingFlags.Static)!;
		var before = flag.GetValue(null);

		try
		{
			//Act
			flag.SetValue(null, true);

			//Assert
			flag.GetValue(null).Should().Be(true);
			var obsolete = flag.GetCustomAttribute<ObsoleteAttribute>();
			obsolete.Should().NotBeNull();
			obsolete!.IsError.Should().BeFalse();
			obsolete.Message.Should().Contain("UseRenderer");
		}
		finally
		{
			flag.SetValue(null, before);
		}
	}
}
