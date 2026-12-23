using CodeBrix.Platform.UI.Hosting;
using CodeBrix.Platform.UI.Runtime.Skia.Sdl;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences which renderer an SDL head tries first: the application's call, then the environment, then the GPU.
/// </summary>
public class HostRendererSelectionTests
{
	[Fact]
	public void the_default_is_the_gpu()
	{
		//Act
		var (renderer, _) = RendererSelection.Choose(null, null, null, isWayland: false);

		//Assert
		renderer.Should().Be(HostRenderer.Gpu);
	}

	[Theory]
	[InlineData(HostRenderer.Gpu, "software")]
	[InlineData(HostRenderer.Software, "gpu")]
	public void a_call_in_code_beats_the_environment(HostRenderer requested, string variable)
	{
		//Act
		var (renderer, reason) = RendererSelection.Choose(requested, variable, "1", isWayland: true);

		//Assert
		renderer.Should().Be(requested);
		reason.Should().Be("UseRenderer");
	}

	[Theory]
	[InlineData("software", HostRenderer.Software)]
	[InlineData(" SOFTWARE ", HostRenderer.Software)]
	[InlineData("Gpu", HostRenderer.Gpu)]
	[InlineData("vulkan", HostRenderer.Gpu)]
	[InlineData("", HostRenderer.Gpu)]
	public void the_environment_decides_when_the_application_does_not(string variable, HostRenderer expected)
	{
		//Act
		var (renderer, _) = RendererSelection.Choose(null, variable, null, isWayland: false);

		//Assert
		renderer.Should().Be(expected);
	}

	[Theory]
	[InlineData("1", true, HostRenderer.Software)]
	[InlineData("1", false, HostRenderer.Gpu)]
	[InlineData("0", true, HostRenderer.Gpu)]
	public void the_older_variable_counts_on_wayland_only(string variable, bool isWayland, HostRenderer expected)
	{
		//Act
		var (renderer, _) = RendererSelection.Choose(null, null, variable, isWayland);

		//Assert
		renderer.Should().Be(expected);
	}

	[Fact]
	public void the_values_never_renumber()
	{
		//Assert
		((int)HostRenderer.Gpu).Should().Be(0);
		((int)HostRenderer.Software).Should().Be(1);
	}
}
