using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

public sealed class AndroidLivePreviewTests
{
    [Fact]
    public void Preview_KeepsOnlyNewestFrame_WithoutConsumingIt()
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        var rgb = new byte[] { 20, 40, 60 };
        preview.Publish(1, 1, 1, 1, [1, 2, 3]);
        preview.Publish(1, 3, 1, 1, rgb);
        var current = preview.Current;
        preview.Publish(1, 2, 1, 1, [10, 20, 30]);
        preview.Publish(1, 3, 1, 1, [11, 21, 31]);

        Assert.Same(current, preview.Current);
        Assert.Equal(AndroidLivePreviewState.ShowingFrames, current.State);
        var frame = Assert.IsType<AndroidLivePreviewFrame>(current.Frame);
        Assert.Equal(3UL, frame.Sequence);
        Assert.True(frame.Rgb.Equals(rgb.AsMemory()), "The preview holds the existing RGB buffer rather than copying it.");
    }

    [Fact]
    public void Preview_NewSessionClearsTheImage_AndRejectsOldWorkers()
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        preview.Publish(1, 1, 1, 2, new byte[6]);
        preview.BeginSession(2);
        preview.Publish(1, 2, 1, 2, new byte[6]);
        preview.BeginSession(1);
        preview.Publish(3, 4, 2, 1, new byte[6]);

        Assert.Equal(new AndroidLivePreviewSnapshot(AndroidLivePreviewState.WaitingForFrame, 2, null), preview.Current);

        preview.Publish(2, 3, 2, 1, new byte[6]);
        preview.Publish(1, 4, 1, 2, new byte[6]);
        var frame = Assert.IsType<AndroidLivePreviewFrame>(preview.Current.Frame);
        Assert.Equal((3UL, 2, 1), (frame.Sequence, frame.Width, frame.Height));
    }

    [Theory]
    [InlineData(AndroidLivePreviewState.FramesUnavailable)]
    [InlineData(AndroidLivePreviewState.StreamUnavailable)]
    [InlineData(AndroidLivePreviewState.Stopped)]
    public void Preview_ClearsAndRejectsLateFramesOnTermination(AndroidLivePreviewState state)
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        preview.Publish(1, 1, 1, 1, [1, 2, 3]);
        switch (state)
        {
            case AndroidLivePreviewState.FramesUnavailable:
                preview.FramesUnavailable();
                break;
            case AndroidLivePreviewState.StreamUnavailable:
                preview.StreamUnavailable();
                preview.FramesUnavailable();
                break;
            default:
                preview.Stop();
                preview.StreamUnavailable();
                preview.FramesUnavailable();
                break;
        }

        preview.BeginSession(2);
        preview.Publish(1, 2, 1, 1, [1, 2, 3]);
        preview.Publish(2, 3, 1, 1, [1, 2, 3]);

        Assert.Equal(new AndroidLivePreviewSnapshot(state, 1, null), preview.Current);
    }

    [Fact]
    public void Preview_LostStreamSupersedesEarlierFrameFailure()
    {
        var preview = new AndroidLivePreview();
        preview.FramesUnavailable();
        preview.StreamUnavailable();
        Assert.Equal(AndroidLivePreviewState.StreamUnavailable, preview.Current.State);
        preview.Stop();
        Assert.Equal(AndroidLivePreviewState.Stopped, preview.Current.State);
    }

    [Theory]
    [InlineData("cut", false)]
    [InlineData("fade", false)]
    [InlineData("repeated", true)]
    public void MotionRequiresRepeatedMeaningfulChangesAndNotJustASinglePresentation(string pattern, bool expected)
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        byte[] levels = pattern switch
        {
            "cut" => [0, 210, 210, 210, 210],
            "fade" => [0, 50, 100, 150, 200],
            _ => [0, 210, 50, 180, 60]
        };
        for (int i = 0; i < levels.Length; i++)
        {
            preview.Publish(1, (ulong)i + 1, 80, 128, Solid(levels[i]), 1_000_000_000 + i * 180_000_000L);
        }
        Assert.Equal(expected, preview.MotionAt(preview.Current)!.AtPixel(40, 60));
    }

    [Fact]
    public void MotionPixelsMaySettleButLaterStaticReplacementIsStillDetected()
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        preview.Publish(1, 1, 80, 128, Solid(0), 1_000_000_000);
        var start = preview.Current.Frame!;
        var guard = new AndroidInvestigationPicture(start);
        var viewport = new AndroidNodeBounds(0, 0, 80, 128);
        for (ulong i = 2; i <= 6; i++)
        {
            preview.Publish(1, i, 80, 128, Solid(i % 2 == 0 ? (byte)200 : (byte)50), 1_000_000_000 + (long)i * 160_000_000);
        }
        Assert.True(guard.Check(preview.MotionAt(preview.Current), viewport, null));
        Assert.True(guard.MotionAllowed);

        preview.Publish(1, 7, 80, 128, Solid(200), 4_500_000_000);
        Assert.False(preview.MotionAt(preview.Current)!.AtPixel(40, 60));
        Assert.True(guard.Check(preview.MotionAt(preview.Current), viewport, null));
        Assert.Equal((byte)0, start.Rgb.Span[0]);

        preview.Publish(1, 8, 80, 128, Solid(0), 4_680_000_000);
        Assert.False(guard.Check(preview.MotionAt(preview.Current), viewport, null));
        preview.BeginSession(2);
        preview.Publish(2, 9, 80, 128, Solid(255), 4_860_000_000);
        Assert.False(preview.MotionAt(preview.Current)!.AtPixel(40, 60));
    }

    [Theory]
    [InlineData("video cuts", true)]
    [InlineData("slow movement", true)]
    [InlineData("one-time replacement", false)]
    [InlineData("short fade", false)]
    [InlineData("changes before the start", false)]
    [InlineData("whole screen", false)]
    public void OngoingChangeSinceTheStartIsMotionButSingleChangesAreNot(string pattern, bool expected)
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        const long interval = 150_000_000;
        long time = 1_000_000_000;
        ulong frame = 0;
        long since = 0;
        if (pattern == "changes before the start")
        {
            for (int i = 0; i < 40; i++)
            {
                PublishLevel(i / 8 % 2 == 0 ? (byte)30 : (byte)220);
            }
        }
        PublishLevel(30);
        since = time - interval;
        for (int i = 1; i <= 40; i++)
        {
            byte level = pattern switch
            {
                // A new scene every 1.2 seconds is never three short-term transitions.
                "video cuts" => (byte)new[] { 30, 140, 230, 90, 200, 60 }[i / 8 % 6],
                // Each step is below the short-term threshold, but the change accumulates.
                "slow movement" => (byte)(30 + i * 5),
                "one-time replacement" => i < 10 ? (byte)30 : (byte)220,
                "short fade" => (byte)Math.Min(220, 30 + Math.Max(0, i - 10) * 64),
                "whole screen" => (byte)new[] { 30, 140, 230, 90, 200, 60 }[i / 8 % 6],
                _ => 30
            };
            PublishLevel(level);
        }

        Assert.False(preview.MotionAt(preview.Current)!.AtPixel(40, 110));
        var motion = preview.MotionAt(preview.Current, since)!;
        Assert.Equal(expected, motion.AtPixel(40, 110));
        Assert.Equal(pattern == "whole screen" && expected, motion.AtPixel(40, 10));
        if (expected)
        {
            // Change observed only after the end of discovery is not learned.
            Assert.False(preview.MotionAt(preview.Current, since, since + interval)!.AtPixel(40, 110));
        }

        void PublishLevel(byte level)
        {
            var rgb = Solid(pattern == "whole screen" ? level : (byte)30);
            // The lower area is a bounded player; the upper area is the static app.
            Array.Fill(rgb, level, 80 * 80 * 3, 80 * 48 * 3);
            preview.Publish(1, ++frame, 80, 128, rgb, time);
            time += interval;
        }
    }

    private static byte[] Solid(byte level)
    {
        var rgb = new byte[80 * 128 * 3];
        Array.Fill(rgb, level);
        return rgb;
    }
}
