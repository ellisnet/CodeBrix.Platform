using System;
using System.Reflection;
using CodeBrix.Platform.UI.Extensions;
using CodeBrix.Platform.UI.Graphics.Internal;
using CodeBrix.Platform.UI.Xaml.Core;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Headless.Tests;

/// <summary>
/// What the PagePaced driver of the WebGPU view follows on the desktop: the frames of the element's own window, and never
/// <c>CompositionTarget.Rendering</c>, which would keep every window drawing.
/// </summary>
public class WebGpuPageFramesTests
{
	[Fact]
	public void only_the_frames_of_the_elements_own_window_are_followed()
	{
		//Arrange
		var page = new Grid();
		var target = PutInWindow(page);
		var other = PutInWindow(new Grid());
		var frames = 0;
		var pageFrames = new WebGpuPageFrames(page);

		//Act
		pageFrames.Start(() => frames++);
		CompositionTarget.InvokeRendering();
		Turn(other);
		var ofOthers = frames;
		Turn(target);
		Turn(target);
		var ofItsOwn = frames;
		pageFrames.Stop();
		Turn(target);

		//Assert
		ofOthers.Should().Be(0);
		ofItsOwn.Should().Be(2);
		frames.Should().Be(2);
	}

	private static CompositionTarget PutInWindow(Grid page)
	{
		var root = new ContentRoot(ContentRootType.CoreWindow, Colors.Transparent, page, new CoreServices());
		page.SetVisualTree(root.VisualTree);
		root.VisualTree.GetOrCreateXamlRoot();
		return root.CompositionTarget;
	}

	// The user-interface thread's turn after a frame, which the dispatcher runs when a head has drawn one.
	private static void Turn(CompositionTarget target)
	{
		var turn = typeof(CompositionTarget).GetMethod("EnqueueRenderCallback", BindingFlags.NonPublic | BindingFlags.Instance)
			?? throw new InvalidOperationException("CompositionTarget no longer has an EnqueueRenderCallback.");
		turn.Invoke(target, null);
	}
}
