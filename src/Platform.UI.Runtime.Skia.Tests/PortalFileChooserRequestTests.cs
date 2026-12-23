using System.Collections.Generic;
using System.Linq;
using System.Text;
using CodeBrix.Platform.UI.Runtime.Skia.Linux;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Skia.Tests;

/// <summary>
/// Fences what the desktop portal is asked for by the file pickers, and how its answer is read.
/// </summary>
public class PortalFileChooserRequestTests
{
	[Fact]
	public void every_extension_is_a_filter_and_a_bad_one_is_left_out()
	{
		//Act
		var filters = PortalFileChooserRequest.ToFilters([".png", "*", ".png", "txt", ".tar.gz", ".", null]);

		//Assert
		filters.Select(filter => (filter.Name, string.Join('|', filter.Patterns))).Should().Equal(
			("PNG Files", "*.png"), ("All Files", "*"));
	}

	[Fact]
	public void the_choices_of_a_save_picker_keep_their_names()
	{
		//Act
		var filters = PortalFileChooserRequest.ToFilters(new Dictionary<string, IList<string>>
		{
			["Text"] = [".txt", ".md"],
			["Picture"] = [".png", "bad"],
		});

		//Assert
		filters.Select(filter => (filter.Name, string.Join('|', filter.Patterns))).Should().Equal(
			("Text", "*.txt|*.md"), ("Picture", "*.png"));
	}

	[Fact]
	public void an_open_request_has_the_portals_options()
	{
		//Arrange
		var request = new PortalFileChooserRequest(PortalFileChooserRequest.OpenFile, "Title", "Take it", [("PNG Files", ["*.png"])], "/home/ö")
		{
			IsMultiple = true,
		};

		//Act
		var options = request.ToOptions("token");

		//Assert
		options.Keys.Should().BeEquivalentTo(["handle_token", "accept_label", "filters", "current_folder", "multiple", "directory"]);
		options["handle_token"].GetString().Should().Be("token");
		options["accept_label"].GetString().Should().Be("Take it");
		options["multiple"].GetBool().Should().BeTrue();
		options["directory"].GetBool().Should().BeFalse();
		options["current_folder"].GetArray<byte>().Should().Equal(Encoding.UTF8.GetBytes("/home/ö\0"));

		// a(sa(us)): a name, and patterns marked 0 for "glob".
		var filter = options["filters"].GetItem(0);
		filter.GetItem(0).GetString().Should().Be("PNG Files");
		filter.GetItem(1).GetItem(0).GetItem(0).GetUInt32().Should().Be(0);
		filter.GetItem(1).GetItem(0).GetItem(1).GetString().Should().Be("*.png");
	}

	[Fact]
	public void a_save_request_suggests_a_name()
	{
		//Arrange
		var request = new PortalFileChooserRequest(PortalFileChooserRequest.SaveFile, "Title", "Keep it", [], "") { SuggestedName = "My Document" };

		//Act
		var options = request.ToOptions("token");

		//Assert
		options.Keys.Should().BeEquivalentTo(["handle_token", "accept_label", "filters", "current_name"]);
		options["current_name"].GetString().Should().Be("My Document");
	}

	[Fact]
	public void the_dialog_belongs_to_the_window()
	{
		//Act
		var x11 = PortalFileChooserRequest.X11Parent(0x2A00007);
		var wayland = PortalFileChooserRequest.WaylandParent("abc");
		var none = PortalFileChooserRequest.WaylandParent(null);

		//Assert
		x11.Should().Be("x11:2A00007");
		wayland.Should().Be("wayland:abc");
		none.Should().BeEmpty();
	}

	[Fact]
	public void picked_paths_are_real_paths()
	{
		//Act
		var paths = PortalFileChooserRequest.ToPaths(["file:///home/a/My%20Models", "file:///home/a/%C3%96lberg.pdf"]);

		//Assert
		paths.Should().Equal("/home/a/My Models", "/home/a/Ölberg.pdf");
	}
}
