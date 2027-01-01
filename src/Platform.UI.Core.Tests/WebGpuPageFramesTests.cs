using CodeBrix.Platform.UI.Extensions;
using CodeBrix.Platform.UI.Graphics.Internal;
using CodeBrix.Platform.UI.Xaml.Core;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Core.Tests;

/// <summary>
/// What the PagePaced driver of the WebGPU view follows on a platform that records no frames of the window (this test
/// platform, and every one whose native views draw themselves): <c>CompositionTarget.Rendering</c>, from the start until
/// the stop.
/// </summary>
public class WebGpuPageFramesTests
{
	[Fact]
	public void When_The_Platform_Records_No_Frames_Then_The_Rendering_Event_Is_Followed_Until_The_Stop()
	{
		//Arrange
		var page = new Grid();
		var root = new ContentRoot(ContentRootType.CoreWindow, Colors.Transparent, page, new CoreServices());
		page.SetVisualTree(root.VisualTree);
		root.VisualTree.GetOrCreateXamlRoot();
		var frames = 0;
		var pageFrames = new WebGpuPageFrames(page);

		//Act
		CompositionTarget.InvokeRendering();
		var before = frames;
		pageFrames.Start(() => frames++);
		pageFrames.Request();
		pageFrames.Record();
		var whenAsked = frames;
		CompositionTarget.InvokeRendering();
		CompositionTarget.InvokeRendering();
		var followed = frames;
		pageFrames.Stop();
		CompositionTarget.InvokeRendering();

		//Assert
		before.Should().Be(0);
		whenAsked.Should().Be(0);
		followed.Should().Be(2);
		frames.Should().Be(2);
	}

	[Fact]
	public void When_The_Element_Is_In_No_Window_Then_Nothing_Is_Followed()
	{
		//Arrange
		var frames = 0;
		var pageFrames = new WebGpuPageFrames(new Grid());

		//Act
		pageFrames.Start(() => frames++);
		pageFrames.Request();
		pageFrames.Record();
		CompositionTarget.InvokeRendering();
		pageFrames.Stop();

		//Assert
		frames.Should().Be(0);
	}
}
