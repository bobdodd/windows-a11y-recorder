using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

public sealed class AndroidSlideTrackerTests
{
    private const long Second = 1_000_000_000;
    private static readonly AndroidNodeBounds Card = new(15, 260, 285, 390);
    private static readonly byte[][] Shades = [[30, 90, 170], [40, 125, 50], [105, 30, 155], [200, 120, 20]];

    private static int[] CardTiles() => Enumerable.Range(0, AndroidPreviewSample.Columns * AndroidPreviewSample.Rows)
        .Where(tile => AndroidQuietWatch.TileBounds(tile, 300, 500) is var box &&
            (box.Left + box.Right) / 2 is var x && (box.Top + box.Bottom) / 2 is var y &&
            x >= Card.Left && x < Card.Right && y >= Card.Top && y < Card.Bottom).ToArray();

    private static ulong _sequence;

    private static AndroidLivePreviewFrame Frame(long time, params byte[] shade)
    {
        var rgb = new byte[300 * 500 * 3];
        Array.Fill(rgb, (byte)255);
        for (var row = Card.Top; row < Card.Bottom; row++)
        {
            for (var col = Card.Left; col < Card.Right; col++)
            {
                var at = (row * 300 + col) * 3;
                (rgb[at], rgb[at + 1], rgb[at + 2]) = (shade[0], shade[1], shade[2]);
            }
        }
        return new(++_sequence, 300, 500, rgb) { PhoneNanoseconds = time };
    }

    private static AndroidSlideTracker Tracker(long time, byte[] shade) =>
        new(300, 500, Frame(time, shade), [(0, CardTiles(), time - 3 * Second)]);

    /// <summary>Shows <paramref name="shade"/> from <paramref name="from"/> for <paramref name="seconds"/>, a picture every 250 ms.</summary>
    private static long Hold(AndroidSlideTracker tracker, long from, double seconds, byte[] shade)
    {
        var frame = Frame(from, shade);
        tracker.Frame(frame, from);
        var until = from + (long)(seconds * Second);
        for (var time = from + Second / 4; time < until; time += Second / 4)
        {
            tracker.Repeat(frame, time);
        }
        return until;
    }

    [Fact]
    public void ASlideIsTakenOnlyOnceATransitionWithAPauseInItHasSettledForTwiceItsLongestGap()
    {
        var tracker = Tracker(0, Shades[0]);
        Assert.Equal(0, Assert.Single(Assert.Single(tracker.States()).Captures).Slide);
        // The old slide moves out, the area stays blank for 0.8 s, then the new slide arrives.
        var time = Hold(tracker, 4 * Second, 0.8, [255, 255, 255]);
        tracker.Frame(Frame(time, Shades[1]), time);
        var arrived = time;
        // Still for 1.2 s: more than the 1 s minimum, less than twice the 0.8 s gap.
        tracker.Repeat(Frame(time, Shades[1]), arrived + 1_200_000_000);
        var state = Assert.Single(tracker.States());
        Assert.True(state.InTransition);
        Assert.Single(state.Captures);
        tracker.Repeat(Frame(time, Shades[1]), arrived + 1_700_000_000);
        state = Assert.Single(tracker.States());
        Assert.False(state.InTransition);
        Assert.Equal(2, state.Kept);
        var change = Assert.Single(state.Changes);
        Assert.Equal((4 * Second, 1, 0.8), (change.TransitionStart, change.Slide, change.TransitionSeconds));
        Assert.Equal(1.6, state.LongestSettle, 3);
        Assert.Equal(Second, AndroidSlideTracker.SettleTime(100_000_000));
        Assert.Equal(3 * Second, AndroidSlideTracker.SettleTime(5 * Second));
    }

    [Fact]
    public void ASlideSeenBeforeClosesTheCycleAndCountsTheSlides()
    {
        var tracker = Tracker(0, Shades[0]);
        var time = 4 * Second;
        foreach (var slide in new[] { 1, 2, 0, 1 })
        {
            time = Hold(tracker, time, 4, Shades[slide]);
        }
        var state = Assert.Single(tracker.States());
        Assert.Equal([0, 1, 2, 0, 1], state.Captures.Select(capture => capture.Slide));
        Assert.Equal(3, state.ClosedAt);
        Assert.Equal(3, state.Kept);
        Assert.Equal(4.0, AndroidSlideShow.Period(state)!.Value, 3);
        Assert.True(AndroidSlideShow.Finished(state, time, null));

        var item = Item(0, ("Slide 1 of 3", 0), ("Slide 2 of 3", 4), ("Slide 3 of 3", 8), ("Slide 1 of 3", 12), ("Slide 2 of 3", 16));
        var show = AndroidSlideShow.Describe(item, state, 0, time, [], [], []);
        Assert.Equal(3, show.Count);
        Assert.Equal("Recognised as a slide show of 3 slides: slide 1 was shown again after 3 slide changes, so the cycle closed " +
            "(observation from the picture).", show.Lines[0]);
        Assert.Equal("Slides in the order shown: 1, 2, 3, 1, 2; a slide change about every 4.0 s.", show.Lines[1]);
        Assert.Contains("Its text in the Android tree when each slide was taken: slide 1 \"Slide 1 of 3\"; slide 2 \"Slide 2 of 3\"; " +
            "slide 3 \"Slide 3 of 3\" (observation).", show.Lines);
        Assert.Equal(["it moved by itself for more than 5 seconds, and no control was seen to stop it; review it against WCAG 2.2.2 " +
            "Pause, Stop, Hide"], show.Reviews);
        Assert.Equal([1, 2, 3], show.Slides.Select(slide => slide.Number));
        Assert.All(show.Slides, slide => Assert.Equal((270, 125), (slide.Picture!.Width, slide.Picture.Height)));
    }

    [Fact]
    public void ASlideWithNoTextAndSlidesThatShareTextAreListedAsNotInTheTree()
    {
        var tracker = Tracker(0, Shades[0]);
        var time = 4 * Second;
        foreach (var slide in new[] { 1, 2, 3, 0 })
        {
            time = Hold(tracker, time, 4, Shades[slide]);
        }
        var state = Assert.Single(tracker.States());
        var item = Item(0, ("Slide 1 of 4", 0), ("Offers", 4), ("Offers", 8), ("", 12), ("Slide 1 of 4", 16));
        var show = AndroidSlideShow.Describe(item, state, 0, time, [], [], []);
        Assert.Equal(4, show.Count);
        Assert.Contains("slide 4 has no text in the Android tree, so what it shows is not in the tree for TalkBack", show.Reviews);
        Assert.Contains("slides 2 and 3 look different but have the same text in the Android tree, \"Offers\", so what each shows " +
            "is not all in the tree for TalkBack", show.Reviews);

        var picture = new AndroidQuietWatch.Item(AndroidSelfChangeKind.Picture, Card);
        show = AndroidSlideShow.Describe(picture, state, 0, time, [], [], []);
        Assert.Contains("No node's text, description or state description changed with its slides (observation).", show.Lines);
        Assert.Contains("its slides changed in the picture with no change to any node's text in the Android tree, so what each " +
            "slide shows may not be in the tree for TalkBack", show.Reviews);
    }

    [Fact]
    public void MovingOnWhileTalkBackFocusIsOnItIsListedAndAStopBySelfIsSaid()
    {
        var tracker = Tracker(0, Shades[0]);
        var time = 4 * Second;
        foreach (var slide in new[] { 1, 2 })
        {
            time = Hold(tracker, time, 4, Shades[slide]);
        }
        time = Hold(tracker, time, 12, Shades[2]);
        var state = Assert.Single(tracker.States());
        Assert.Null(state.ClosedAt);
        var item = Item(0, ("Slide 1 of 3", 0), ("Slide 2 of 3", 4), ("Slide 3 of 3", 8));
        IReadOnlyList<(long, AndroidNodeBounds?)> events = [(3 * Second, new AndroidNodeBounds(20, 270, 280, 380)), (6 * Second, null)];
        var focus = AndroidQuietWatch.FocusSpans(item, events, [], time);
        Assert.Equal((3 * Second, 6 * Second), Assert.Single(focus));
        var show = AndroidSlideShow.Describe(item, state, 0, time, [], [], focus);
        Assert.Contains("It moved on to another slide 1 time while TalkBack's focus was on it (observation from Android's focus " +
            "events and the picture).", show.Lines);
        Assert.Contains("it moved on to another slide while TalkBack's focus was on it", show.Reviews);
        Assert.Contains("3 different slides were seen and none was shown again before testing ended, so the number of slides is " +
            "not known (observation from the picture).", show.Lines);
        Assert.Contains("It has not moved for 16 s, at least 9.0 s, with no input since its last slide change: it stopped by itself " +
            "after 2 slide changes (observation).", show.Lines);
        Assert.True(AndroidSlideShow.Finished(state, time, null));
        Assert.False(AndroidSlideShow.Finished(state, time, null, lastInput: time - Second));
    }

    [Fact]
    public void AnAreaThatNeverSettlesIsContinuousMotionNotASlideShow()
    {
        var tracker = Tracker(0, Shades[0]);
        for (var step = 0; step < 50; step++)
        {
            var time = 4 * Second + step * Second / 4;
            tracker.Frame(Frame(time, Shades[step % 4]), time);
        }
        var state = Assert.Single(tracker.States());
        Assert.True(state.Continuous);
        var show = AndroidSlideShow.Describe(Item(0, ("Video", 0)), state, 0, 17 * Second, [], [], []);
        Assert.StartsWith("It went on changing for more than 10 s without settling", show.Lines[0], StringComparison.Ordinal);
        Assert.Null(show.Count);
    }

    [Fact]
    public void ADifferentPictureSizeStopsFollowing()
    {
        var tracker = Tracker(0, Shades[0]);
        tracker.Frame(new AndroidLivePreviewFrame(++_sequence, 500, 300, new byte[500 * 300 * 3]) { PhoneNanoseconds = Second }, Second);
        var state = Assert.Single(tracker.States());
        Assert.True(state.Lost);
        Assert.Contains("Following its slides stopped when the phone video stream or picture size changed.",
            AndroidSlideShow.Describe(Item(0, ("Slide 1", 0)), state, 0, Second, [], [], []).Lines);
    }

    private static AndroidQuietWatch.Item Item(long at, params (string Value, double Seconds)[] values)
    {
        var item = new AndroidQuietWatch.Item(AndroidSelfChangeKind.Text, Card);
        item.Note(values[0].Value);
        foreach (var (value, seconds) in values.Skip(1))
        {
            item.Note(value);
            item.Changes.Add((at + (long)(seconds * Second), 0, 0, value));
        }
        return item;
    }
}
