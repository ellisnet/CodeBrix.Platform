using System.Runtime.InteropServices;
using CodeBrix.Platform.UI.Runtime.Linux;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.Runtime.Tests;

/// <summary>
/// Fences the request that brings a minimised window back where the window manager keeps it mapped.
/// </summary>
public class X11WindowActivationTests
{
	[Fact]
	public void the_request_is_made_on_behalf_of_the_user()
	{
		//Act
		var message = X11WindowActivation.CreateMessage(0x1234, 77);

		//Assert - a request of the application itself (1) is refused when the user has worked in another window since.
		message.Type.Should().Be(X11Event.ClientMessage);
		message.Window.Should().Be((nuint)0x1234);
		message.MessageType.Should().Be((nuint)77);
		message.Format.Should().Be(32);
		message.GetData(0).Should().Be(2);
		message.GetData(1).Should().Be(0);
		message.GetData(2).Should().Be(0);
	}

	[Fact]
	public void the_window_attributes_have_the_size_and_offset_of_xlib()
	{
		//Act
		var size = Marshal.SizeOf<X11WindowAttributes>();
		var offset = Marshal.OffsetOf<X11WindowAttributes>(nameof(X11WindowAttributes.MapState));

		//Assert - Xlib writes the whole structure, so a smaller one would be overrun.
		size.Should().Be(136);
		offset.Should().Be((nint)92);
	}
}
