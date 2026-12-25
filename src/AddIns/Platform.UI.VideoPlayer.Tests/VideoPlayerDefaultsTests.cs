#nullable enable

using SilverAssertions;
using Xunit;
using VideoPlayerElement = CodeBrix.Platform.UI.VideoPlayer.Skia.VideoPlayer;

namespace CodeBrix.Platform.UI.VideoPlayer.Tests;

/// <summary>Holds the defaults of the element's properties that the guide promises.</summary>
public class VideoPlayerDefaultsTests
{
    [Fact]
    public void a_player_composes_off_the_ui_thread_by_default()
    {
        //Act
        object value = VideoPlayerElement.ComposeOffThreadProperty.GetMetadata(typeof(VideoPlayerElement)).DefaultValue;

        //Assert
        value.Should().Be(true);
    }
}
