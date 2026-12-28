using System;
using System.Threading;
using CodeBrix.GraphicsCore.Skia;
using CodeBrix.Platform.UI.TestHeads;
using CodeBrix.Platform.UI.VideoPlayer.Skia.Internal;
using CodeBrix.VideoPlayback;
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
/// device: the player's paint is RECORDED into the window's picture, which the head draws later through its recorder, and
/// the head may replace its device at any time. All of it holds for both ways of composing, on a thread of the
/// presenter's own and on the head's own recorder.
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

    // Wider than any device's largest texture today.
    private const int TooWide = 40000;

    private readonly ITestOutputHelper output;

    /// <summary>Creates the fixture.</summary>
    /// <param name="output">Where the measurements are written.</param>
    public HeadVideoPresentationTests(ITestOutputHelper output) => this.output = output;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void a_recorded_window_picture_keeps_its_frame_while_the_next_one_is_composed(bool composeOffThread) =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = OnDeviceOf(graphics, composeOffThread);
            using VideoFrame white = TestFrames.CreateFlat(pool, Width, Height, 235, 128, 128, TestFrames.Bt709Limited);
            using VideoFrame black = TestFrames.CreateFlat(pool, Width, Height, 16, 128, 128, TestFrames.Bt709Limited);

            //Act
            // The head draws the first picture only after the second frame was composed.
            Present(presenter, white);
            using GfxPicture first = Record(presenter);
            Present(presenter, black);
            using GfxPicture second = Record(presenter);

            //Assert
            using GfxBitmap pixels = graphics.DrawFrame(Width * 2, Height, canvas =>
            {
                canvas.DrawPicture(first);
                canvas.Translate(Width, 0f);
                canvas.DrawPicture(second);
            });
            pixels.GetPixel(16, 8).Red.Should().BeGreaterThan(250, "the first picture was the white frame");
            pixels.GetPixel(Width + 16, 8).Red.Should().BeLessThan(5, "the second picture is the black frame");
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void the_same_picture_can_be_drawn_in_many_window_frames(bool composeOffThread) =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            // A paused video in a window something else animates: recorded once, drawn again and again.
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = OnDeviceOf(graphics, composeOffThread);
            using VideoFrame white = TestFrames.CreateFlat(pool, Width, Height, 235, 128, 128, TestFrames.Bt709Limited);
            Present(presenter, white);
            using GfxPicture picture = Record(presenter);

            for (int frame = 0; frame < 5; frame++)
            {
                //Act
                using GfxBitmap pixels = graphics.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));

                //Assert
                pixels.GetPixel(16, 8).Red.Should().BeGreaterThan(250);
            }

            presenter.GetStatistics().FramesComposed.Should().Be(1L);
        });

    [Theory]
    [InlineData(10, true, true)]
    [InlineData(12, true, true)]
    [InlineData(10, false, true)]
    [InlineData(12, false, true)]
    [InlineData(10, true, false)]
    [InlineData(12, true, false)]
    [InlineData(10, false, false)]
    [InlineData(12, false, false)]
    public void deep_video_is_composed_on_the_device_with_or_without_sixteen_bit_textures(int bitDepth, bool sixteenBitTextures, bool composeOffThread) =>
        OnGraphicsThread(_ =>
        {
            // The planes go up as two-channel 8-bit textures (Rg88), which every device has. As 16-bit textures a device
            // that was not asked for them would refuse them, and the picture could not be composed on it at all.
            // Flat chroma, because the software adapter blends 8-bit texels in 8 bits: see the test on a graphics card.
            using TestGraphiteHead head = TestGraphiteHead.TryCreate(out string? _, sixteenBitTextures)!;
            ComposeDeepAndCompare(head, composeOffThread, bitDepth, flatChroma: true);
        });

    [Theory]
    [InlineData(10, true)]
    [InlineData(12, true)]
    [InlineData(10, false)]
    [InlineData(12, false)]
    public void deep_video_on_a_graphics_card_is_the_picture_the_processor_path_shows(int bitDepth, bool composeOffThread)
    {
        // Chroma between two samples is blended by the texture filter, one byte of the sample at a time, so this holds only
        // as well as the filter is precise. That is a claim about a graphics card, so a card has to answer it.
        string? missing = HeadlessGraphicsContext.RunOnHardware(card => ComposeDeepAndCompare(card, composeOffThread, bitDepth, flatChroma: false));

        Assert.SkipWhen(missing != null, "No graphics card: " + missing);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void the_planes_may_be_reused_as_soon_as_the_frame_is_composed(bool composeOffThread) =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = OnDeviceOf(graphics, composeOffThread);
            using VideoFrame frame = TestFrames.CreateFlat(pool, Width, Height, 235, 128, 128, TestFrames.Bt709Limited);

            //Act
            // The fence is signalled now, so the pool may hand this memory to the decoder - long before the head draws
            // the window. Whatever is written there must not reach the picture.
            Present(presenter, frame);
            using GfxPicture picture = Record(presenter);
            frame.Buffer.IsFenceSignaled().Should().BeTrue();
            TestFrames.Overwrite(frame, 16);

            //Assert
            using GfxBitmap pixels = graphics.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));
            pixels.GetPixel(16, 8).Red.Should().BeGreaterThan(250, "the frame was white when it was composed");
        });

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void a_replaced_device_gets_the_picture_built_again_from_the_frame_still_held(bool oldDeviceIsGoneAlready, bool composeOffThread) =>
        OnGraphicsThread(_ =>
        {
            //Arrange
            TestGraphiteHead old = TestGraphiteHead.TryCreate(out string? _)!;
            using TestGraphiteHead replacement = TestGraphiteHead.TryCreate(out string? _)!;
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = OnDeviceOf(old, composeOffThread);
            presenter.Effects.Add(new LutEffect(TestLuts.Invert(9), "invert"));
            using VideoFrame frame = TestFrames.CreateFlat(pool, Width, Height, 235, 128, 128, TestFrames.Bt709Limited);
            Present(presenter, frame);
            Record(presenter).Dispose();

            //Act
            // A head lets go of the lost device after every window was recorded again - but a player that is not shown
            // at the time is not recorded, and moves on only later.
            if (oldDeviceIsGoneAlready) old.Dispose();
            VideoRenderDriver.UseDeviceOf(replacement, presenter, composeOffThread).Should().BeTrue();
            using GfxPicture picture = Record(presenter);
            old.Dispose();

            //Assert
            presenter.ActiveRenderPath.Should().Be(VideoRenderBackend.Gpu);
            using GfxBitmap pixels = replacement.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));
            pixels.GetPixel(4, 4).Red.Should().BeLessThan(5, "the white frame is inverted, on the new device too");
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void a_layer_draws_a_raster_image_over_the_video_on_the_device(bool composeOffThread) =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = OnDeviceOf(graphics, composeOffThread);
            using VideoFrame frame = TestFrames.CreateFlat(pool, Width, Height, 16, 128, 128, TestFrames.Bt709Limited);
            using GfxBitmap badge = new GfxBitmap(new GfxImageInfo(8, 8, GfxColorType.Bgra8888, GfxAlphaType.Premul));
            badge.Erase(GfxColors.White);
            using GfxImage badgeImage = GfxImage.FromBitmap(badge);
            presenter.Composing += (_, args) => args.Canvas.DrawImage(badgeImage, 0f, 0f, GfxSamplingOptions.Default);

            //Act
            Present(presenter, frame);
            using GfxPicture picture = Record(presenter);

            //Assert
            using GfxBitmap pixels = graphics.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));
            pixels.GetPixel(4, 4).Red.Should().Be(255, "the badge covers the corner");
            pixels.GetPixel(20, 12).Red.Should().BeLessThan(5, "the rest is the black frame");
        });

    private void ComposeDeepAndCompare(TestGraphiteHead head, bool composeOffThread, int bitDepth, bool flatChroma)
    {
        //Arrange
        using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
        using GraphicsCoreVideoPresenter presenter = OnDeviceOf(head, composeOffThread);
        presenter.RenderPath = VideoRenderPath.GpuNoFallback;
        using VideoFrame frame = TestFrames.CreateDeepPattern(pool, Width, Height, bitDepth, TestFrames.Bt709Limited, flatChroma);
        byte[] expected = new byte[Width * Height * 4];
        VideoFrameConverter.ToBgra32(frame, expected, Width * 4);

        //Act
        Present(presenter, frame);
        using GfxPicture picture = Record(presenter);
        using GfxBitmap pixels = head.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));

        //Assert
        presenter.ActiveRenderPath.Should().Be(VideoRenderBackend.Gpu);
        int worst = WorstDifference(expected, pixels);
        output.WriteLine($"{bitDepth} bits on {head.Backend}: worst channel difference {worst}.");
        worst.Should().BeLessThanOrEqualTo(3);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void a_device_that_cannot_compose_a_video_hands_it_to_the_processor(bool composeOffThread) =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = OnDeviceOf(graphics, composeOffThread);
            using VideoFrame tooWide = TestFrames.CreateFlat(pool, TooWide, 16, 235, 128, 128, TestFrames.Bt709Limited);
            using VideoFrame ordinary = TestFrames.CreateFlat(pool, Width, Height, 235, 128, 128, TestFrames.Bt709Limited);
            string? announced = null;
            presenter.RenderPathChanged += (_, args) => announced = args.Reason;

            //Act
            Present(presenter, tooWide);
            using GfxPicture picture = Record(presenter);
            VideoRenderBackend refused = presenter.ActiveRenderPath;
            using GfxBitmap pixels = graphics.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));
            Present(presenter, ordinary);
            Record(presenter).Dispose();

            //Assert
            refused.Should().Be(VideoRenderBackend.Cpu);
            pixels.GetPixel(16, 8).Red.Should().BeGreaterThan(250, "the refused frame itself is shown, from the processor");
            presenter.ActiveRenderPath.Should().Be(VideoRenderBackend.Gpu, "the next video is offered to the device again");
            announced.Should().Be("a graphics context is available.");

            using GraphicsCoreVideoPresenter demanding = OnDeviceOf(graphics, composeOffThread);
            demanding.RenderPath = VideoRenderPath.GpuNoFallback;
            Present(demanding, tooWide);
            Action compose = () => demanding.Update();
            compose.Should().Throw<VideoPlaybackException>();
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void a_paused_video_keeps_its_last_frame_when_the_way_of_composing_changes(bool composeOffThread) =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            // The last frame has arrived and was not painted yet. No other one will come.
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = OnDeviceOf(graphics, composeOffThread);
            using VideoFrame black = TestFrames.CreateFlat(pool, Width, Height, 16, 128, 128, TestFrames.Bt709Limited);
            using VideoFrame white = TestFrames.CreateFlat(pool, Width, Height, 235, 128, 128, TestFrames.Bt709Limited);
            Present(presenter, black);
            Record(presenter).Dispose();
            IsComposedAsWanted(presenter, graphics, composeOffThread);
            Present(presenter, white);

            foreach (bool wanted in new[] { !composeOffThread, composeOffThread })
            {
                //Act
                bool changed = VideoRenderDriver.UseDeviceOf(graphics, presenter, wanted);
                using GfxPicture picture = Record(presenter);
                using GfxBitmap pixels = graphics.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));

                //Assert
                changed.Should().BeTrue();
                VideoRenderDriver.UseDeviceOf(graphics, presenter, wanted).Should().BeFalse("nothing changed since");
                IsComposedAsWanted(presenter, graphics, wanted);
                pixels.GetPixel(16, 8).Red.Should().BeGreaterThan(250, "the white frame was the last one");
            }
        });

    [Fact]
    public void the_way_of_composing_may_change_again_and_again_while_frames_arrive() =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            const int Frames = 300;
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = OnDeviceOf(graphics, composeOffThread: true);
            using VideoFrame first = Numbered(pool, 0);
            Present(presenter, first);
            Record(presenter).Dispose();
            Exception? failure = null;
            Thread decoder = new Thread(() =>
            {
                try
                {
                    for (int number = 1; number <= Frames; number++)
                    {
                        using VideoFrame frame = Numbered(pool, number);
                        presenter.Present(frame);
                        Thread.Sleep(1);
                    }
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            });

            //Act & Assert
            bool composeOffThread = true;
            long shown = 0;
            int newWhileOffThread = 0;
            int newWhileOnRecorder = 0;
            decoder.Start();
            try
            {
                long deadline = Environment.TickCount64 + 30_000;
                for (int paint = 0; shown < Frames; paint++)
                {
                    Environment.TickCount64.Should().BeLessThan(deadline, "the last frame has to be shown in the end");

                    // A few paints in one way, then a few in the other.
                    if (paint % 5 == 4) composeOffThread = !composeOffThread;
                    VideoRenderDriver.UseDeviceOf(graphics, presenter, composeOffThread);
                    using GfxPicture picture = Record(presenter);
                    IsComposedAsWanted(presenter, graphics, composeOffThread);
                    using GfxBitmap pixels = graphics.DrawFrame(Width, Height, canvas => canvas.DrawPicture(picture));

                    long number = presenter.CurrentFrameNumber;
                    number.Should().BeGreaterThanOrEqualTo(shown, "a video does not go back");
                    byte red = pixels.GetPixel(16, 8).Red;
                    (red > 128).Should().Be(number % 2 == 0, "the picture is that of frame " + number);
                    if (number > shown && composeOffThread) newWhileOffThread++;
                    if (number > shown && !composeOffThread) newWhileOnRecorder++;
                    shown = number;
                }
            }
            finally
            {
                decoder.Join();
            }

            (failure is null).Should().BeTrue(failure?.ToString() ?? string.Empty);
            newWhileOffThread.Should().BeGreaterThan(0);
            newWhileOnRecorder.Should().BeGreaterThan(0);
            presenter.ActiveRenderPath.Should().Be(VideoRenderBackend.Gpu);
            output.WriteLine($"{newWhileOffThread} new pictures off the thread, {newWhileOnRecorder} on the recorder.");
        });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void a_device_that_is_about_to_go_is_let_go_of_while_frames_arrive(bool composeOffThread) =>
        OnGraphicsThread(graphics =>
        {
            //Arrange
            // Large frames, so that a thread that composes is likely to be at it when the device goes.
            TestGraphiteHead head = TestGraphiteHead.TryCreate(out string? _)!;
            using PinnedFrameBufferPool pool = new PinnedFrameBufferPool();
            using GraphicsCoreVideoPresenter presenter = OnDeviceOf(head, composeOffThread);
            using VideoFrame white = TestFrames.CreateFlat(pool, 1920, 1080, 235, 128, 128, TestFrames.Bt709Limited);
            bool letGo = false;
            head.DeviceGoingAway += context => letGo = VideoRenderDriver.LetGoOf(context, presenter);
            Present(presenter, white);
            Record(presenter).Dispose();
            bool stop = false;
            Thread decoder = new Thread(() =>
            {
                while (!Volatile.Read(ref stop)) presenter.Present(white);
            });
            decoder.Start();
            try
            {
                for (int paint = 0; paint < 5; paint++, Thread.Sleep(3)) Record(presenter).Dispose();
                bool otherDevice = VideoRenderDriver.LetGoOf(graphics.GraphiteContext!, presenter);

                //Act
                head.DestroyDevice();

                //Assert
                otherDevice.Should().BeFalse("the presenter does not use that one");
                letGo.Should().BeTrue();
                (presenter.GraphicsContext is null).Should().BeTrue();
                (presenter.GraphicsRecorder is null).Should().BeTrue();
                VideoRenderDriver.UseDeviceOf(head, presenter, composeOffThread).Should().BeFalse("the head has none now");
                presenter.Update();
                presenter.ActiveRenderPath.Should().Be(VideoRenderBackend.Cpu);
                using GfxImage captured = presenter.CaptureComposedFrame()!;
                using GfxBitmap pixels = GfxBitmap.FromImage(captured);
                pixels.GetPixel(16, 8).Red.Should().BeGreaterThan(250, "the video goes on, on the processor");
            }
            finally
            {
                Volatile.Write(ref stop, true);
                decoder.Join();
            }

            head.Dispose();
        });

    // What the render driver does with the head's device, for either way of composing.
    private static GraphicsCoreVideoPresenter OnDeviceOf(TestGraphiteHead head, bool composeOffThread)
    {
        GraphicsCoreVideoPresenter presenter = new GraphicsCoreVideoPresenter();
        VideoRenderDriver.UseDeviceOf(head, presenter, composeOffThread).Should().BeTrue();
        return presenter;
    }

    private static void IsComposedAsWanted(GraphicsCoreVideoPresenter presenter, TestGraphiteHead head, bool composeOffThread)
    {
        presenter.ActiveRenderPath.Should().Be(VideoRenderBackend.Gpu);
        presenter.ComposeOffThread.Should().Be(composeOffThread);
        ReferenceEquals(presenter.GraphicsRecorder, composeOffThread ? null : head.Recorder).Should().BeTrue();
    }

    // Even numbers are white, odd ones black.
    private static VideoFrame Numbered(PinnedFrameBufferPool pool, int number) =>
        TestFrames.CreateFlat(pool, Width, Height, number % 2 == 0 ? (byte)235 : (byte)16, 128, 128, TestFrames.Bt709Limited, number);

    // Hands the presenter a frame and waits until it asks for a paint, as the render driver does.
    private static void Present(GraphicsCoreVideoPresenter presenter, VideoFrame frame)
    {
        using ManualResetEventSlim asked = new ManualResetEventSlim();
        EventHandler invalidated = (_, _) => asked.Set();
        presenter.Invalidated += invalidated;
        presenter.Present(frame);
        asked.Wait(5000).Should().BeTrue("a presented frame has to lead to a paint");
        presenter.Invalidated -= invalidated;
    }

    // What the player's paint does: draws into the window's recording, not onto the window.
    private static GfxPicture Record(GraphicsCoreVideoPresenter presenter)
    {
        using GfxPictureRecorder pictures = new GfxPictureRecorder();
        presenter.Draw(pictures.BeginRecording(GfxRect.Create(Width, Height)), GfxRect.Create(Width, Height), VideoStretch.Fill);
        return pictures.EndRecording();
    }

    private static void OnGraphicsThread(Action<TestGraphiteHead> test)
    {
        Assert.SkipUnless(
            HeadlessGraphicsContext.IsAvailable,
            "No headless graphics device: " + HeadlessGraphicsContext.UnavailableReason);
        HeadlessGraphicsContext.Run(test);
    }

    private static int WorstDifference(byte[] expected, GfxBitmap actual)
    {
        int worst = 0;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int index = ((y * Width) + x) * 4;
                GfxColor pixel = actual.GetPixel(x, y);
                worst = Math.Max(worst, Math.Abs(expected[index] - pixel.Blue));
                worst = Math.Max(worst, Math.Abs(expected[index + 1] - pixel.Green));
                worst = Math.Max(worst, Math.Abs(expected[index + 2] - pixel.Red));
            }
        }

        return worst;
    }
}
