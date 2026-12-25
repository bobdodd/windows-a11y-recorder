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
    public void Preview_ARepeatThatArrivesBeforeItsFrameIsKeptForIt()
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        preview.Publish(1, 1, 1, 1, [1, 2, 3], 1_000);
        preview.Repeated(1, 2, 3_000);
        preview.Repeated(1, 2, 2_000);
        Assert.Null(preview.Current.Frame!.RepeatedPhoneNanoseconds);

        preview.Publish(1, 2, 1, 1, [4, 5, 6], 1_500);
        var frame = preview.Current.Frame!;
        Assert.Equal((1_500L, 3_000L), (frame.PhoneNanoseconds!.Value, frame.ShownPhoneNanoseconds!.Value));

        preview.Publish(1, 3, 1, 1, [7, 8, 9], 4_000);
        Assert.Equal(4_000, preview.Current.Frame!.ShownPhoneNanoseconds);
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

    [Theory]
    [InlineData(500_000_000L, true)]
    [InlineData(1_000_000_000L, false)]
    public void MovementThatEndsInAStillPictureThePhoneSendsAgainIsNotOngoingMotion(long stillFor, bool expected)
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        byte[] levels = [0, 210, 50, 180, 60];
        for (int i = 0; i < levels.Length; i++)
        {
            preview.Publish(1, (ulong)i + 1, 80, 128, Solid(levels[i]), 1_000_000_000 + i * 180_000_000L);
        }
        Assert.True(preview.MotionAt(preview.Current)!.AtPixel(40, 60));
        preview.Repeated(1, (ulong)levels.Length, 1_720_000_000 + stillFor);
        Assert.Equal(expected, preview.MotionAt(preview.Current)!.AtPixel(40, 60));
    }

    [Fact]
    public void PicturesFromBeforeAReturnAreNotUsedForShortTermMotion()
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        byte[] levels = [0, 210, 50, 180, 60];
        for (int i = 0; i < levels.Length; i++)
        {
            preview.Publish(1, (ulong)i + 1, 80, 128, Solid(levels[i]), 1_000_000_000 + i * 180_000_000L);
        }
        Assert.True(preview.MotionAt(preview.Current)!.AtPixel(40, 60));
        Assert.False(preview.MotionAt(preview.Current, historySince: 1_720_000_000)!.AtPixel(40, 60));
        for (int i = 0; i < levels.Length; i++)
        {
            preview.Publish(1, (ulong)(i + 6), 80, 128, Solid(levels[(i + 1) % levels.Length]), 1_900_000_000 + i * 180_000_000L);
        }
        Assert.True(preview.MotionAt(preview.Current, historySince: 1_720_000_000)!.AtPixel(40, 60));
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

    [Fact]
    public void MotionInAnAreaLeftOutOfTheCheckDoesNotChangeTheReferenceThatAreaIsComparedWithLater()
    {
        // A mapped list the recorder's input scrolled is left out of the check, and its content moves meanwhile. Once
        // the list is back at the start, the area is compared with how it looked at the start.
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        preview.Publish(1, 1, 80, 128, Solid(0), 1_000_000_000);
        var guard = new AndroidInvestigationPicture(preview.Current.Frame!);
        var viewport = new AndroidNodeBounds(0, 0, 80, 128);
        var list = new AndroidNodeBounds(0, 0, 80, 64);
        AndroidPictureExclusion[] scrolled = [new(list)];
        for (ulong i = 2; i <= 6; i++)
        {
            var moving = Solid(0);
            Paint(moving, 80, list, i % 2 == 0 ? (byte)200 : (byte)50);
            preview.Publish(1, i, 80, 128, moving, 1_000_000_000 + (long)i * 160_000_000);
        }
        Assert.True(preview.MotionAt(preview.Current)!.AtPixel(40, 30));
        Assert.True(guard.Check(preview.MotionAt(preview.Current), viewport, null, scrolled));

        preview.Publish(1, 7, 80, 128, Solid(0), 4_500_000_000);
        Assert.False(preview.MotionAt(preview.Current)!.AtPixel(40, 30));
        Assert.True(guard.Check(preview.MotionAt(preview.Current), viewport, null));

        // A real change in the area is still seen.
        var replaced = Solid(0);
        Paint(replaced, 80, list, 200);
        preview.Publish(1, 8, 80, 128, replaced, 4_680_000_000);
        Assert.False(guard.Check(preview.MotionAt(preview.Current), viewport, null));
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

    [Theory]
    [InlineData("discovery only", false)]
    [InlineData("later, untouched", true)]
    [InlineData("later, touched by input", false)]
    [InlineData("later, too large", false)]
    public void OngoingChangeAfterDiscoveryIsLearnedOnlyOutsideInputTiles(string pattern, bool expected)
    {
        // A player whose scenes cut every 1.2 seconds: discovery lasted under
        // two cuts, so only change after the first input can complete the pattern.
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        const long interval = 150_000_000;
        long time = 1_000_000_000;
        ulong frame = 0;
        var whole = pattern == "later, too large";
        Publish(30, 30);
        var since = time - interval;
        for (int i = 1; i <= 8; i++)
        {
            Publish(30, 30);
        }
        var until = time - interval;
        for (int i = 9; i <= 40; i++)
        {
            var level = (byte)new[] { 30, 140, 230, 90, 200, 60 }[i / 8 % 6];
            Publish(level, whole && i > 8 ? level : (byte)30);
        }
        var excluded = new bool[AndroidPreviewSample.Columns * AndroidPreviewSample.Rows];
        if (pattern == "later, touched by input")
        {
            new AndroidPictureExclusion(new(0, 80, 80, 128)).Mark(excluded, 80, 128);
        }
        var motion = preview.MotionAt(preview.Current, since, until, pattern == "discovery only" ? null : excluded)!;
        // Later change across the whole screen is not a bounded player, so only
        // the discovery area counts, and nothing moved during discovery.
        Assert.Equal(expected, motion.AtPixel(40, 110));
        Assert.False(motion.AtPixel(40, 10));

        void Publish(byte lower, byte upper)
        {
            var rgb = Solid(upper);
            Array.Fill(rgb, lower, 80 * 80 * 3, 80 * 48 * 3);
            preview.Publish(1, ++frame, 80, 128, rgb, time);
            time += interval;
        }
    }

    [Fact]
    public void LargerLaterAreaFallsBackToTheDiscoveryArea()
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        const long interval = 150_000_000;
        long time = 1_000_000_000;
        ulong frame = 0;
        Publish(30, 30);
        var since = time - interval;
        for (int i = 1; i <= 40; i++)
        {
            var level = (byte)new[] { 30, 140, 230, 90, 200, 60 }[i / 8 % 6];
            // The lower player moves throughout; the upper area only after discovery.
            Publish(level, i > 24 ? level : (byte)30);
        }
        var until = 1_000_000_000 + 24 * interval;
        var excluded = new bool[AndroidPreviewSample.Columns * AndroidPreviewSample.Rows];
        var motion = preview.MotionAt(preview.Current, since, until, excluded)!;
        Assert.True(motion.AtPixel(40, 110));
        Assert.False(motion.AtPixel(40, 10));

        void Publish(byte lower, byte upper)
        {
            var rgb = Solid(upper);
            Array.Fill(rgb, lower, 80 * 80 * 3, 80 * 48 * 3);
            preview.Publish(1, ++frame, 80, 128, rgb, time);
            time += interval;
        }
    }

    [Fact]
    public void FocusBandsAndSystemWindowsAreLeftOutOfTheScreenChangeCheck()
    {
        const int width = 400, height = 640;
        var start = new AndroidLivePreviewFrame(1, width, height, Solid(width, height, 30)) { PhoneNanoseconds = 1_000_000_000 };
        var window = new AndroidNodeBounds(0, 0, width, height);
        var button = new AndroidNodeBounds(40, 200, 360, 300);
        var band = AndroidPictureExclusion.Band(button, width, height);
        Assert.Equal(new AndroidNodeBounds(24, 184, 376, 316), band.Outer);
        Assert.Equal(new AndroidNodeBounds(56, 216, 344, 284), band.Inner);
        var bar = new AndroidPictureExclusion(new(0, 560, width, height));

        // A focus outline drawn around the button and a caption over the navigation bar.
        var outlined = Solid(width, height, 30);
        Paint(outlined, width, new(24, 184, 376, 200), 220);
        Paint(outlined, width, new(24, 300, 376, 316), 220);
        Paint(outlined, width, new(24, 184, 40, 316), 220);
        Paint(outlined, width, new(360, 184, 376, 316), 220);
        Paint(outlined, width, new(0, 560, width, height), 220);
        Assert.False(Check(outlined, []));
        Assert.True(Check(outlined, [band, bar]));

        // The inside of the band is still checked.
        var replaced = Solid(width, height, 30);
        Paint(replaced, width, new(56, 216, 344, 284), 220);
        Assert.False(Check(replaced, [band, bar]));

        var tiles = new bool[AndroidPreviewSample.Columns * AndroidPreviewSample.Rows];
        band.Mark(tiles, width, height);
        Assert.True(tiles[9 * AndroidPreviewSample.Columns + 1]);
        Assert.False(tiles[12 * AndroidPreviewSample.Columns + 10]);

        bool Check(byte[] rgb, IReadOnlyList<AndroidPictureExclusion> excluded)
        {
            var frame = new AndroidLivePreviewFrame(2, width, height, rgb) { PhoneNanoseconds = 1_200_000_000 };
            var motion = AndroidPreviewMotion.Detect(AndroidPreviewSample.Read(frame)!, []);
            return new AndroidInvestigationPicture(start).Check(motion, window, null, excluded);
        }
    }

    [Theory]
    [InlineData("each change after speech", true)]
    [InlineData("one change long after speech", false)]
    [InlineData("speech not collected", false)]
    public void MotionThatChangesJustAfterTalkBackSpeaksIsToldFromOtherMotion(string pattern, bool withSpeech)
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        preview.Publish(1, 1, 80, 128, Solid(0), 1_000_000_000);
        var guard = new AndroidInvestigationPicture(preview.Current.Frame!);
        var band = new AndroidNodeBounds(8, 108, 72, 120);
        var times = new List<long>();
        for (ulong i = 2; i <= 6; i++)
        {
            var rgb = Solid(0);
            Paint(rgb, 80, band, i % 2 == 0 ? (byte)200 : (byte)50);
            var time = 1_000_000_000 + (long)i * 160_000_000;
            preview.Publish(1, i, 80, 128, rgb, time);
            times.Add(time);
        }
        long[]? spoken = pattern switch
        {
            "each change after speech" => times.Select(time => time - 100_000_000).ToArray(),
            "one change long after speech" => times.Select((time, i) => time - (i == 2 ? 1_000_000_000 : 100_000_000)).ToArray(),
            _ => null
        };

        Assert.True(guard.Check(preview.MotionAt(preview.Current), new AndroidNodeBounds(0, 0, 80, 128), null, spoken: spoken));
        Assert.Equal(withSpeech, guard.SpeechChangeAllowed);
        Assert.Equal(!withSpeech, guard.MotionAllowed);
        Assert.Equal(withSpeech, guard.SpeechPercent > 0);
        Assert.Equal(!withSpeech, guard.MotionPercent > 0);
    }

    [Theory]
    [InlineData("box at the bottom as speech begins", true)]
    [InlineData("box seen again without new speech", true)]
    [InlineData("speech began before the last check", false)]
    [InlineData("a check passed between speech and the box", true)]
    [InlineData("box later than the lead after speech", false)]
    [InlineData("speech began after the picture", false)]
    [InlineData("box grows for new speech", true)]
    [InlineData("box in the top half", false)]
    [InlineData("box that does not reach the bottom quarter", false)]
    [InlineData("speech not collected", false)]
    public void AStillChangeLowOnTheScreenAsTalkBackBeginsSpeakingIsTakenAsItsSpeechBox(string pattern, bool asSpeech)
    {
        var window = new AndroidNodeBounds(0, 0, 80, 128);
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        preview.Publish(1, 1, 80, 128, Solid(0), 1_000_000_000);
        var guard = new AndroidInvestigationPicture(preview.Current.Frame!);
        preview.Publish(1, 2, 80, 128, Solid(0), 1_200_000_000);
        Assert.True(guard.Check(preview.MotionAt(preview.Current), window, null, spoken: []));

        // TalkBack's speech output box drawn once, not in motion.
        var box = pattern switch
        {
            "box in the top half" => new AndroidNodeBounds(8, 4, 72, 32),
            "box that does not reach the bottom quarter" => new AndroidNodeBounds(8, 66, 72, 90),
            _ => new AndroidNodeBounds(8, 96, 72, 124)
        };
        long[]? spoken = pattern switch
        {
            "speech began before the last check" => [1_100_000_000],
            "box later than the lead after speech" => [1_300_000_000],
            "speech began after the picture" => [2_100_000_000],
            "box grows for new speech" => [1_700_000_000, 3_800_000_000],
            "speech not collected" => null,
            _ => [1_700_000_000]
        };
        if (pattern == "a check passed between speech and the box")
        {
            // TalkBack began speaking at 1.7 s; a picture at 1.75 s, before its box is drawn, passes the check.
            preview.Publish(1, 3, 80, 128, Solid(0), 1_750_000_000);
            Assert.True(guard.Check(preview.MotionAt(preview.Current), window, null, spoken: spoken));
        }
        var rgb = Solid(0);
        Paint(rgb, 80, box, 220);
        preview.Publish(1, 4, 80, 128, rgb, 2_000_000_000);
        var first = guard.Check(preview.MotionAt(preview.Current), window, null, spoken: spoken);
        if (pattern == "box grows for new speech")
        {
            // A second line spoken at 3.8 s grows the box upward into samples it never covered.
            Assert.True(first);
            var taller = Solid(0);
            Paint(taller, 80, new AndroidNodeBounds(8, 70, 72, 124), 220);
            preview.Publish(1, 5, 80, 128, taller, 4_000_000_000);
            first = guard.Check(preview.MotionAt(preview.Current), window, null, spoken: spoken);
        }
        if (pattern == "box seen again without new speech")
        {
            Assert.True(first);
            var taller = Solid(0);
            Paint(taller, 80, new AndroidNodeBounds(8, 100, 72, 124), 220);
            Paint(taller, 80, new AndroidNodeBounds(8, 96, 72, 100), 90);
            preview.Publish(1, 5, 80, 128, taller, 4_000_000_000);
            first = guard.Check(preview.MotionAt(preview.Current), window, null, spoken: spoken);
        }
        Assert.Equal(asSpeech, first);
        Assert.Equal(asSpeech, guard.SpeechChangeAllowed);
        Assert.False(guard.MotionAllowed);
    }

    [Fact]
    public void AChangeCountsAsAfterSpeechOnlyWithinTheLeadAfterTheLatestEarlierSpeech()
    {
        long[] spoken = [1_000_000_000, 3_000_000_000];
        Assert.False(AndroidInvestigationPicture.AfterSpeech(spoken, 900_000_000));
        Assert.True(AndroidInvestigationPicture.AfterSpeech(spoken, 1_000_000_000));
        Assert.True(AndroidInvestigationPicture.AfterSpeech(spoken, 1_000_000_000 + AndroidInvestigationPicture.SpeechLead));
        Assert.False(AndroidInvestigationPicture.AfterSpeech(spoken, 1_000_000_001 + AndroidInvestigationPicture.SpeechLead));
        Assert.True(AndroidInvestigationPicture.AfterSpeech(spoken, 3_200_000_000));
        Assert.False(AndroidInvestigationPicture.AfterSpeech([], 3_200_000_000));
    }

    [Theory]
    [InlineData("each change after input", true)]
    [InlineData("one change long after input", false)]
    [InlineData("input not given", false)]
    [InlineData("changes run on though input is frequent", false)]
    public void MotionThatChangesJustAfterTheRecordersInputIsToldFromOtherMotion(string pattern, bool inResponse)
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        preview.Publish(1, 1, 80, 128, Solid(0), 1_000_000_000);
        var guard = new AndroidInvestigationPicture(preview.Current.Frame!);
        var band = new AndroidNodeBounds(8, 40, 72, 60);
        var times = new List<long>();
        var last = pattern == "changes run on though input is frequent" ? 10UL : 6UL;
        for (ulong i = 2; i <= last; i++)
        {
            var rgb = Solid(0);
            Paint(rgb, 80, band, i % 2 == 0 ? (byte)200 : (byte)50);
            var time = 1_000_000_000 + (long)i * 160_000_000;
            preview.Publish(1, i, 80, 128, rgb, time);
            times.Add(time);
        }
        long[]? inputs = pattern switch
        {
            "each change after input" => [times[0] - 100_000_000],
            "one change long after input" => [times[0] - 400_000_000],
            "changes run on though input is frequent" => times.Where((_, i) => i % 3 == 0).Select(time => time - 50_000_000).ToArray(),
            _ => null
        };

        Assert.True(guard.Check(preview.MotionAt(preview.Current), new AndroidNodeBounds(0, 0, 80, 128), null, inputs: inputs));
        Assert.Equal(inResponse, guard.InputChangeAllowed);
        Assert.Equal(!inResponse, guard.MotionAllowed);
        Assert.Equal(inResponse, guard.InputPercent > 0);
        Assert.False(guard.SpeechChangeAllowed);
    }

    [Fact]
    public void MotionThatChangesJustAfterBothSpeechAndInputIsTakenAsSpeech()
    {
        var preview = new AndroidLivePreview();
        preview.BeginSession(1);
        preview.Publish(1, 1, 80, 128, Solid(0), 1_000_000_000);
        var guard = new AndroidInvestigationPicture(preview.Current.Frame!);
        var band = new AndroidNodeBounds(8, 108, 72, 120);
        var times = new List<long>();
        for (ulong i = 2; i <= 6; i++)
        {
            var rgb = Solid(0);
            Paint(rgb, 80, band, i % 2 == 0 ? (byte)200 : (byte)50);
            var time = 1_000_000_000 + (long)i * 160_000_000;
            preview.Publish(1, i, 80, 128, rgb, time);
            times.Add(time);
        }

        Assert.True(guard.Check(preview.MotionAt(preview.Current), new AndroidNodeBounds(0, 0, 80, 128), null,
            spoken: times.Select(time => time - 100_000_000).ToArray(), inputs: [times[0] - 200_000_000]));
        Assert.True(guard.SpeechChangeAllowed);
        Assert.False(guard.InputChangeAllowed);
        Assert.False(guard.MotionAllowed);
    }

    [Fact]
    public void ChangesCountAsInResponseOnlyWithinTheLeadAfterAnInputAndWithoutRunningOnPastIt()
    {
        const long lead = AndroidInvestigationPicture.InputLead, step = AndroidPreviewSample.Interval;
        long[] inputs = [1_000_000_000, 4_000_000_000];
        Assert.True(AndroidInvestigationPicture.InResponse(inputs, [1_000_000_000, 1_000_000_000 + lead]));
        Assert.False(AndroidInvestigationPicture.InResponse(inputs, [1_000_000_000 + lead + 1]));
        Assert.False(AndroidInvestigationPicture.InResponse(inputs, [900_000_000]));
        Assert.True(AndroidInvestigationPicture.InResponse(inputs, [1_100_000_000, 4_100_000_000]));
        Assert.False(AndroidInvestigationPicture.InResponse([], [1_100_000_000]));
        Assert.False(AndroidInvestigationPicture.InResponse(inputs, []));
        Assert.False(AndroidInvestigationPicture.InResponse(inputs, null));
        // Input every 0.9 s: each change is within the lead of one, but changes that never pause are not a response.
        long[] often = Enumerable.Range(0, 4).Select(i => 1_000_000_000 + i * 900_000_000L).ToArray();
        var steady = Enumerable.Range(0, 18).Select(i => 1_000_000_000 + i * step).ToArray();
        Assert.False(AndroidInvestigationPicture.InResponse(often, steady));
        // The same changes with a pause after each input are a response to each.
        var paused = steady.Where(time => (time - 1_000_000_000) % 900_000_000 < 500_000_000).ToArray();
        Assert.True(AndroidInvestigationPicture.InResponse(often, paused));
    }

    private static byte[] Solid(int width, int height, byte level)
    {
        var rgb = new byte[width * height * 3];
        Array.Fill(rgb, level);
        return rgb;
    }

    private static void Paint(byte[] rgb, int width, AndroidNodeBounds box, byte level)
    {
        for (int y = box.Top; y < box.Bottom; y++)
        {
            Array.Fill(rgb, level, (y * width + box.Left) * 3, (box.Right - box.Left) * 3);
        }
    }

    private static byte[] Solid(byte level)
    {
        var rgb = new byte[80 * 128 * 3];
        Array.Fill(rgb, level);
        return rgb;
    }
}
