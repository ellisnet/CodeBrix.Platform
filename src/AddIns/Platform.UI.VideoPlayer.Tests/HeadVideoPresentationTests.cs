using System;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.TestHeads;
using CodeBrix.VideoPlayback.Color;
using CodeBrix.VideoPlayback.Decoding;
using CodeBrix.VideoPlayback.Effects;
using CodeBrix.VideoPlayback.Frames;
using CodeBrix.VideoPlayback.GraphicsCore;
using CodeBrix.VideoPlayback.Rendering;
using SilverAssertions;
using Xunit;

namespace CodeBrix.Platform.UI.VideoPlayer.Tests;

/// <summary>
/// Holds the playback library's presenter to what this add-in needs of it on a head that draws its windows on a graphics
/// device: the player's paint is RECORDED into the window's picture, which the head draws later through a recorder of its
/// own, and the head may replace its device at any time.
/// </summary>
/// <remarks>
/// What the presenter does by itself - the shader, the effect chain, the processor path, the counters - is tested by the
/// playback library's own suite. The device here is the platform's software adapter; without one these tests skip
/// themselves and say why. Every test runs its whole body on the graphics thread, because a Graphite recorder belongs to
/// one thread and a test runner does not promise which one a test gets.
/// </remarks>
[Collection(GraphicsSerializedCollection.Name)]
public class HeadVideoPresentationTests
{
    private const int Width = 64;
    private const int Height = 32;

    private readonly ITestOutputHelper output;

    /// <summary>Creates the fixture.</summary>
    /// <param name="output">Where the measurements are written.</param>
    public HeadVideoPresentationTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void a_recorded_window_picture_keeps_its_frame_while_the_next_one_is_composed() =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = new GraphicsCoreVideoPresenter(graphics.GraphiteContext);
            using VideoFrame white = TestFrames.CreateFlat(pool, Width, Height, 235, 128, 128, TestFrames.Bt709Limited);
            using VideoFrame black = TestFrames.CreateFlat(pool, Width, Height, 16, 128, 128, TestFrames.Bt709Limited);

            //Act
            // The head draws the first picture only after the second frame was composed.
            presenter.Present(white);
            using SKPicture first = Record(presenter);
            presenter.Present(black);
            using SKPicture second = Record(presenter);

            //Assert
            using SKBitmap pixels = graphics.DrawFrame(Width * 2, Height, canvas =>
            {
                canvas.DrawPicture(first);
                canvas.Translate(Width, 0f);
                canvas.DrawPicture(second);
            });
            pixels.GetPixel(16, 8).Red.Should().BeGreaterThan(250, "the first picture was the white frame");
            pixels.GetPixel(Width + 16, 8).Red.Should().BeLessThan(5, "the second picture is the black frame");
        });

    [Fact]
    public void the_same_picture_can_be_drawn_in_many_window_frames() =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            // A paused video in a window something else animates: recorded once, drawn again and again.
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = new GraphicsCoreVideoPresenter(graphics.GraphiteContext);
            using VideoFrame white = TestFrames.CreateFlat(pool, Width, Height, 235, 128, 128, TestFrames.Bt709Limited);
            presenter.Present(white);
            using SKPicture picture = Record(presenter);

            for (int frame = 0; frame < 5; frame++)
            {
                //Act
                using SKBitmap pixels = graphics.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));

                //Assert
                pixels.GetPixel(16, 8).Red.Should().BeGreaterThan(250);
            }

            presenter.GetStatistics().FramesComposed.Should().Be(1L);
        });

    [Theory]
    [InlineData(10, true)]
    [InlineData(12, true)]
    [InlineData(10, false)]
    [InlineData(12, false)]
    public void deep_video_is_composed_on_the_device_with_or_without_sixteen_bit_textures(int bitDepth, bool sixteenBitTextures) =>
        OnGraphicsThread(_ =>
        {
            // The planes go up as two-channel 8-bit textures (Rg88), which every device has. As 16-bit textures a device
            // that was not asked for them would refuse them, and the picture could not be composed on it at all.
            // Flat chroma, because the software adapter blends 8-bit texels in 8 bits: see the test on a graphics card.
            using TestGraphiteHead head = TestGraphiteHead.TryCreate(out string? _, sixteenBitTextures)!;
            ComposeDeepAndCompare(head, bitDepth, flatChroma: true);
        });

    [Theory]
    [InlineData(10)]
    [InlineData(12)]
    public void deep_video_on_a_graphics_card_is_the_picture_the_processor_path_shows(int bitDepth)
    {
        // Chroma between two samples is blended by the texture filter, one byte of the sample at a time, so this holds only
        // as well as the filter is precise. That is a claim about a graphics card, so a card has to answer it.
        string? missing = HeadlessGraphicsContext.RunOnHardware(card => ComposeDeepAndCompare(card, bitDepth, flatChroma: false));

        Assert.SkipWhen(missing != null, "No graphics card: " + missing);
    }

    [Fact]
    public void the_planes_may_be_reused_as_soon_as_the_frame_is_composed() =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = new GraphicsCoreVideoPresenter(graphics.GraphiteContext);
            using VideoFrame frame = TestFrames.CreateFlat(pool, Width, Height, 235, 128, 128, TestFrames.Bt709Limited);

            //Act
            // The fence is signalled now, so the pool may hand this memory to the decoder - long before the head draws
            // the window. Whatever is written there must not reach the picture.
            presenter.Present(frame);
            using SKPicture picture = Record(presenter);
            frame.Buffer.IsFenceSignaled().Should().BeTrue();
            TestFrames.Overwrite(frame, 16);

            //Assert
            using SKBitmap pixels = graphics.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));
            pixels.GetPixel(16, 8).Red.Should().BeGreaterThan(250, "the frame was white when it was composed");
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void a_replaced_device_gets_the_picture_built_again_from_the_frame_still_held(bool oldDeviceIsGoneAlready) =>
        OnGraphicsThread(_ =>
        {
            //Arrange
            TestGraphiteHead old = TestGraphiteHead.TryCreate(out string? _)!;
            using TestGraphiteHead replacement = TestGraphiteHead.TryCreate(out string? _)!;
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = new GraphicsCoreVideoPresenter(old.GraphiteContext);
            presenter.Effects.Add(new LutEffect(TestLuts.Invert(9), "invert"));
            using VideoFrame frame = TestFrames.CreateFlat(pool, Width, Height, 235, 128, 128, TestFrames.Bt709Limited);
            presenter.Present(frame);
            Record(presenter).Dispose();

            //Act
            // A head lets go of the lost device after every window was recorded again - but a player that is not shown
            // at the time is not recorded, and moves on only later.
            if (oldDeviceIsGoneAlready) old.Dispose();
            presenter.UseGpu(replacement.GraphiteContext);
            using SKPicture picture = Record(presenter);
            old.Dispose();

            //Assert
            presenter.ActiveRenderPath.Should().Be(VideoRenderBackend.Gpu);
            using SKBitmap pixels = replacement.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));
            pixels.GetPixel(4, 4).Red.Should().BeLessThan(5, "the white frame is inverted, on the new device too");
        });

    [Fact]
    public void a_layer_draws_a_raster_image_over_the_video_on_the_device() =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = new GraphicsCoreVideoPresenter(graphics.GraphiteContext);
            using VideoFrame frame = TestFrames.CreateFlat(pool, Width, Height, 16, 128, 128, TestFrames.Bt709Limited);
            using SKBitmap badge = new SKBitmap(new SKImageInfo(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul));
            badge.Erase(SKColors.White);
            using SKImage badgeImage = SKImage.FromBitmap(badge);
            presenter.Composing += (_, args) => args.Canvas.DrawImage(badgeImage, 0f, 0f, SKSamplingOptions.Default);

            //Act
            presenter.Present(frame);
            using SKPicture picture = Record(presenter);

            //Assert
            using SKBitmap pixels = graphics.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));
            pixels.GetPixel(4, 4).Red.Should().Be(255, "the badge covers the corner");
            pixels.GetPixel(20, 12).Red.Should().BeLessThan(5, "the rest is the black frame");
        });

    private void ComposeDeepAndCompare(TestGraphiteHead head, int bitDepth, bool flatChroma)
    {
        //Arrange
        using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
        using GraphicsCoreVideoPresenter presenter = new GraphicsCoreVideoPresenter(head.GraphiteContext)
        {
            RenderPath = VideoRenderPath.GpuNoFallback,
        };
        using VideoFrame frame = TestFrames.CreateDeepPattern(pool, Width, Height, bitDepth, TestFrames.Bt709Limited, flatChroma);
        byte[] expected = new byte[Width * Height * 4];
        VideoFrameConverter.ToBgra32(frame, expected, Width * 4);

        //Act
        presenter.Present(frame);
        using SKPicture picture = Record(presenter);
        using SKBitmap pixels = head.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));

        //Assert
        presenter.ActiveRenderPath.Should().Be(VideoRenderBackend.Gpu);
        int worst = WorstDifference(expected, pixels);
        output.WriteLine($"{bitDepth} bits on {head.Backend}: worst channel difference {worst}.");
        worst.Should().BeLessThanOrEqualTo(3);
    }

    // What the player's paint does: draws into the window's recording, not onto the window.
    private static SKPicture Record(GraphicsCoreVideoPresenter presenter)
    {
        using SKPictureRecorder pictures = new SKPictureRecorder();
        presenter.Draw(pictures.BeginRecording(SKRect.Create(Width, Height)), SKRect.Create(Width, Height), VideoStretch.Fill);
        return pictures.EndRecording();
    }

    private static void OnGraphicsThread(Action<TestGraphiteHead> test)
    {
        Assert.SkipUnless(
            HeadlessGraphicsContext.IsAvailable,
            "No headless graphics device: " + HeadlessGraphicsContext.UnavailableReason);
        HeadlessGraphicsContext.Run(test);
    }

    private static int WorstDifference(byte[] expected, SKBitmap actual)
    {
        int worst = 0;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int index = ((y * Width) + x) * 4;
                SKColor pixel = actual.GetPixel(x, y);
                worst = Math.Max(worst, Math.Abs(expected[index] - pixel.Blue));
                worst = Math.Max(worst, Math.Abs(expected[index + 1] - pixel.Green));
                worst = Math.Max(worst, Math.Abs(expected[index + 2] - pixel.Red));
            }
        }

        return worst;
    }
}
