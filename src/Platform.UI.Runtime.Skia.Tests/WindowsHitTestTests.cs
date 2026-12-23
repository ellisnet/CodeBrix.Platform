using System.Collections.Generic;
using CodeBrix.Platform.UI.Runtime.Skia.Windows;
using Microsoft.UI.Input;
using SilverAssertions;
using Windows.Graphics;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences what the Windows head answers to "what is under the mouse" when the application draws the title bar.
/// </summary>
public class WindowsHitTestTests
{
	// A monitor left of and above the primary one: every coordinate is negative.
	private static readonly RectInt32 _window = new(-1000, -900, 800, 600);

	private static readonly Dictionary<NonClientRegionKind, RectInt32[]> _regions = new()
	{
		[NonClientRegionKind.Caption] = [new(0, 0, 800, 32)],
		[NonClientRegionKind.Minimize] = [new(662, 0, 46, 32)],
		[NonClientRegionKind.Maximize] = [new(708, 0, 46, 32)],
		[NonClientRegionKind.Close] = [new(754, 0, 46, 32)],
		[NonClientRegionKind.Passthrough] = [new(100, 0, 200, 32)],
	};

	[Theory]
	[InlineData(400, 20, "Caption")]
	[InlineData(670, 20, "MinimizeButton")]
	[InlineData(720, 20, "MaximizeButton")]
	[InlineData(760, 20, "CloseButton")]
	[InlineData(150, 20, "Client")]
	[InlineData(400, 300, "Nowhere")]
	public void the_applications_regions_are_found(int x, int y, string expected) => Test(x, y, Geometry()).Should().Be(expected);

	[Theory]
	[InlineData(2, 2, "TopLeft")]
	[InlineData(400, 2, "Top")]
	[InlineData(797, 2, "TopRight")]
	[InlineData(2, 300, "Left")]
	[InlineData(797, 300, "Right")]
	[InlineData(2, 597, "BottomLeft")]
	[InlineData(400, 597, "Bottom")]
	[InlineData(797, 597, "BottomRight")]
	public void the_edges_resize_the_window(int x, int y, string expected) => Test(x, y, Geometry()).Should().Be(expected);

	[Theory]
	[InlineData(400, 2, "Caption")]
	[InlineData(760, 2, "CloseButton")]
	[InlineData(2, 300, "Nowhere")]
	[InlineData(400, 597, "Nowhere")]
	public void a_window_of_fixed_size_has_no_edges(int x, int y, string expected)
		=> Test(x, y, Geometry() with { IsResizable = false }).Should().Be(expected);

	[Theory]
	[InlineData(-1, 300)]
	[InlineData(800, 300)]
	[InlineData(400, -1)]
	[InlineData(400, 600)]
	public void outside_the_window_the_system_decides(int x, int y) => Test(x, y, Geometry()).Should().Be("Nowhere");

	[Fact]
	public void regions_count_from_the_client_area()
	{
		//Arrange - maximised: the window is 8 pixels larger than the screen on every side, the client area is not.
		var geometry = Geometry() with { ClientX = _window.X + 8, ClientY = _window.Y + 8 };

		//Act
		var topEdgeOfTheScreen = Test(760, 8, geometry);
		var beforeTheMinimizeButton = Test(669, 20, geometry);

		//Assert
		topEdgeOfTheScreen.Should().Be("MaximizeButton");
		beforeTheMinimizeButton.Should().Be("Caption");
	}

	[Fact]
	public void with_the_systems_title_bar_only_the_regions_are_answered()
	{
		//Arrange
		var geometry = Geometry() with { HasTitleBar = true };

		//Assert
		Test(760, 20, geometry).Should().Be("CloseButton");
		Test(2, 300, geometry).Should().Be("Nowhere");
	}

	[Theory]
	[InlineData((int)WindowsHitTestKind.MinimizeButton, true)]
	[InlineData((int)WindowsHitTestKind.MaximizeButton, true)]
	[InlineData((int)WindowsHitTestKind.CloseButton, true)]
	[InlineData((int)WindowsHitTestKind.SystemMenu, true)]
	[InlineData((int)WindowsHitTestKind.Caption, false)]
	[InlineData((int)WindowsHitTestKind.Client, false)]
	[InlineData((int)WindowsHitTestKind.Top, false)]
	public void the_framework_hears_of_the_mouse_over_buttons_only(int kind, bool expected)
		=> WindowsHitTest.IsButton((WindowsHitTestKind)kind).Should().Be(expected);

	private static WindowsHitTestGeometry Geometry()
		=> new(_window, _window.X, _window.Y, ResizeBorder: 8, HasTitleBar: false, IsResizable: true);

	private static string Test(int x, int y, WindowsHitTestGeometry geometry)
		=> WindowsHitTest.HitTest(_window.X + x, _window.Y + y, geometry, _regions).ToString();
}
