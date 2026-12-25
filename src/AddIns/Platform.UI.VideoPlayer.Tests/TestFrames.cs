// Ported from CodeBrix.VideoPlayback.Skia.Tests (commit a3f3051, MIT, same author) on 2026-08-30;
// adapted to this add-in's internal presenter and to CodeBrix.GraphicsCore.

using System;
using CodeBrix.VideoPlayback.Decoding;
using CodeBrix.VideoPlayback.Frames;

namespace CodeBrix.Platform.UI.VideoPlayer.Tests; //was previously: CodeBrix.VideoPlayback.Skia.Tests;

/// <summary>
/// Builds frames in code, so a rendering test can state exactly what went in and check exactly what came out
/// without a container or a codec anywhere near it.
/// </summary>
/// <remarks>
/// Upstream this class also finds the engine's golden ".cbv" corpus on disk. That corpus lives in another
/// repository and this one adds no media of its own, so the corpus helper did not come across: every test
/// here works on frames built right here.
/// </remarks>
public static class TestFrames
{
    /// <summary>
    /// The colour description these frames carry when a test does not care: the one essentially all video in
    /// these containers uses.
    /// </summary>
    public static VideoColorInfo Bt709Limited { get; } = new VideoColorInfo(
        VideoColorPrimaries.Bt709,
        VideoTransferCharacteristics.Bt709,
        VideoMatrixCoefficients.Bt709,
        VideoColorRange.Limited,
        VideoChromaSiting.Vertical);

    /// <summary>Creates a frame filled with a pattern that varies in all three planes.</summary>
    /// <param name="pool">The pool the frame's buffer comes from.</param>
    /// <param name="width">The frame's width in luma samples.</param>
    /// <param name="height">The frame's height in luma samples.</param>
    /// <param name="layout">The plane layout.</param>
    /// <param name="color">The colour description to record on the frame.</param>
    /// <param name="seed">A number that shifts the pattern, so two frames differ.</param>
    /// <param name="timestamp">The frame's timestamp.</param>
    /// <param name="frameNumber">The frame's number.</param>
    /// <returns>A frame the caller owns and must dispose.</returns>
    public static unsafe VideoFrame CreatePattern(
        PinnedFrameBufferPool pool,
        int width,
        int height,
        VideoPixelLayout layout,
        VideoColorInfo color,
        int seed = 0,
        TimeSpan timestamp = default,
        long frameNumber = 0)
    {
        VideoFrameBufferDescriptor descriptor = new VideoFrameBufferDescriptor(width, height, layout, 8);
        VideoFrameBuffer buffer = pool.Rent(descriptor);

        Fill(buffer.Y, (x, y) => (byte)(16 + ((seed * 7) + (x * 3) + (y * 5)) % 220));

        if (!buffer.U.IsEmpty)
        {
            Fill(buffer.U, (x, y) => (byte)(16 + ((seed * 3) + (x * 11) + (y * 2)) % 224));
            Fill(buffer.V, (x, y) => (byte)(16 + ((seed * 5) + (x * 2) + (y * 13)) % 224));
        }

        return VideoFrame.Create(
            buffer,
            new VideoFrameInfo(
                width,
                height,
                width,
                height,
                layout,
                8,
                timestamp,
                timestamp.Ticks,
                frameNumber,
                true,
                color,
                null),
            pool);
    }

    /// <summary>Creates a frame in which every sample of every plane holds one constant.</summary>
    /// <param name="pool">The pool the frame's buffer comes from.</param>
    /// <param name="width">The frame's width in luma samples.</param>
    /// <param name="height">The frame's height in luma samples.</param>
    /// <param name="luma">The value every luma sample takes.</param>
    /// <param name="blueChroma">The value every first-chroma sample takes.</param>
    /// <param name="redChroma">The value every second-chroma sample takes.</param>
    /// <param name="color">The colour description to record on the frame.</param>
    /// <param name="frameNumber">The frame's number.</param>
    /// <returns>A frame the caller owns and must dispose.</returns>
    public static VideoFrame CreateFlat(
        PinnedFrameBufferPool pool,
        int width,
        int height,
        byte luma,
        byte blueChroma,
        byte redChroma,
        VideoColorInfo color,
        long frameNumber = 0)
    {
        VideoFrameBufferDescriptor descriptor =
            new VideoFrameBufferDescriptor(width, height, VideoPixelLayout.I420, 8);

        VideoFrameBuffer buffer = pool.Rent(descriptor);

        Fill(buffer.Y, (x, y) => luma);
        Fill(buffer.U, (x, y) => blueChroma);
        Fill(buffer.V, (x, y) => redChroma);

        return VideoFrame.Create(
            buffer,
            new VideoFrameInfo(
                width,
                height,
                width,
                height,
                VideoPixelLayout.I420,
                8,
                TimeSpan.Zero,
                0,
                frameNumber,
                true,
                color,
                null),
            pool);
    }

    /// <summary>Writes one value over every luma sample of a frame, as a decoder reusing its buffer would.</summary>
    /// <param name="frame">The frame, whose memory is overwritten in place.</param>
    /// <param name="luma">The value.</param>
    public static void Overwrite(VideoFrame frame, byte luma) => Fill(frame.Y, (x, y) => luma);

    /// <summary>Creates a frame with more than eight bits a sample, whose low byte changes with every sample.</summary>
    /// <param name="pool">The pool the frame's buffer comes from.</param>
    /// <param name="width">The frame's width in luma samples.</param>
    /// <param name="height">The frame's height in luma samples.</param>
    /// <param name="bitDepth">The bits a sample: 10 or 12.</param>
    /// <param name="color">The colour description to record on the frame.</param>
    /// <param name="flatChroma">Whether the chroma planes hold one value each instead of a pattern.</param>
    /// <returns>A frame the caller owns and must dispose.</returns>
    public static VideoFrame CreateDeepPattern(
        PinnedFrameBufferPool pool,
        int width,
        int height,
        int bitDepth,
        VideoColorInfo color,
        bool flatChroma = false)
    {
        VideoFrameBuffer buffer = pool.Rent(new VideoFrameBufferDescriptor(width, height, VideoPixelLayout.I420, bitDepth));
        int scale = 1 << (bitDepth - 8);
        FillDeep(buffer.Y, (x, y) => (16 * scale) + (((x * 37) + (y * 53)) % (219 * scale)));
        FillDeep(buffer.U, (x, y) => flatChroma ? (100 * scale) + 3 : (16 * scale) + (((x * 29) + (y * 17)) % (224 * scale)));
        FillDeep(buffer.V, (x, y) => flatChroma ? (160 * scale) + 1 : (16 * scale) + (((x * 13) + (y * 41)) % (224 * scale)));

        return VideoFrame.Create(
            buffer,
            new VideoFrameInfo(width, height, width, height, VideoPixelLayout.I420, bitDepth, TimeSpan.Zero, 0, 0, true, color, null),
            pool);
    }

    private static unsafe void FillDeep(VideoFramePlane plane, Func<int, int, int> sample)
    {
        for (int y = 0; y < plane.Height; y++)
        {
            ushort* row = (ushort*)((byte*)plane.Data + ((long)y * plane.Stride));
            for (int x = 0; x < plane.Width; x++) row[x] = (ushort)sample(x, y);
        }
    }

    private static unsafe void Fill(VideoFramePlane plane, Func<int, int, byte> sample)
    {
        if (plane.IsEmpty) return;

        byte* data = (byte*)plane.Data;
        for (int y = 0; y < plane.Height; y++)
        {
            byte* row = data + ((long)y * plane.Stride);
            for (int x = 0; x < plane.Width; x++) row[x] = sample(x, y);
        }
    }
}
