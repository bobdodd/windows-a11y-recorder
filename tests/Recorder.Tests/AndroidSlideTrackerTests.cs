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
        new(300, 500, Frame(time, shade), [(0, CardTiles(), time - 3 * Second, null)]);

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

    /// <summary>
    /// The known fault of the stage 1 extension: a tap on a previous control stepped back to a slide seen before, which
    /// closed the cycle at once, so a slide show of 4 was counted as 2. A step just after the recorder's input closes
    /// nothing; the cycle closes when the show comes round to a slide seen before by itself, and every slide is counted.
    /// </summary>
    [Fact]
    public void AStepBackByTheRecordersTapDoesNotCloseTheCycleSoEverySlideIsCounted()
    {
        var tracker = Tracker(0, Shades[0]);
        var time = Hold(tracker, 4 * Second, 4, Shades[1]);
        // A tap on Previous at 8 s: slide 1 shows again 200 ms later.
        tracker.Input(time);
        time = Hold(tracker, time + Second / 5, 4, Shades[0]);
        foreach (var slide in new[] { 1, 2, 3, 0 })
        {
            time = Hold(tracker, time, 4, Shades[slide]);
        }
        var state = Assert.Single(tracker.States());
        Assert.Equal([0, 1, 0, 1, 2, 3, 0], state.Captures.Select(capture => capture.Slide));
        Assert.Equal(3, state.ClosedAt);
        Assert.Equal(4, state.Kept);

        var item = Item(0, ("Slide 1 of 4", 0));
        var show = AndroidSlideShow.Describe(item, state, 0, time, [(8 * Second, "Previous slide", 60, 420)], [], []);
        Assert.Equal(4, show.Count);
        Assert.StartsWith("Recognised as a slide show of 4 slides: slide 2 was shown again after 2 slide changes, so the cycle closed " +
            "(observation from the picture). 2 more slides were first seen after that and are counted too", show.Lines[0]);
    }

    /// <summary>
    /// A pause tap is checked against every moving item on the screen, as a label does not say which content a control
    /// pauses. When the tap that did not stop this show stopped another item, the WCAG 2.2.2 item names that item, so
    /// the tap is not taken for this show's own control; a check of the same control at another tap does not count.
    /// </summary>
    [Fact]
    public void APauseTapThatStoppedOtherMovingContentButNotThisShowIsSaidToHaveStoppedTheOther()
    {
        var tracker = Tracker(0, Shades[0]);
        var time = 4 * Second;
        foreach (var slide in new[] { 1, 2, 0, 1 })
        {
            time = Hold(tracker, time, 4, Shades[slide]);
        }
        var state = Assert.Single(tracker.States());
        var item = Item(0, ("Slide 1 of 3", 0), ("Slide 2 of 3", 4), ("Slide 3 of 3", 8), ("Slide 1 of 3", 12), ("Slide 2 of 3", 16));
        AndroidPauseCheck[] checks = [new(0, "\"Pause\"", 9 * Second, 9, 3)];
        const string Other = "Text last read as \"Offer 1 of 3\"";

        var alone = AndroidSlideShow.Describe(item, state, 0, time, [], checks, []);
        Assert.Equal(["it moved by itself for more than 5 seconds, and the tap on \"Pause\" did not stop it; review it against WCAG 2.2.2 " +
            "Pause, Stop, Hide"], alone.Reviews);
        var otherTap = AndroidSlideShow.Describe(item, state, 0, time, [], checks, [], null,
            [(new(1, "\"Pause\"", 2 * Second, 9, null), Other)]);
        Assert.Equal(alone.Reviews, otherTap.Reviews);

        var stoppedOther = AndroidSlideShow.Describe(item, state, 0, time, [], checks, [], null,
            [(new(1, "\"Pause\"", 9 * Second, 9, null), Other)]);
        Assert.Equal(["it moved by itself for more than 5 seconds, and the tap on \"Pause\" stopped other moving content on the screen " +
            $"({Other}) but not this one, and no other control was seen to stop it; review it against WCAG 2.2.2 Pause, Stop, Hide"],
            stoppedOther.Reviews);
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
        Assert.Contains("3 different slides were seen and none was shown again by itself before testing ended, so the number of " +
            "slides is not known (observation from the picture). A slide shown again within 1 s after the recorder's input does " +
            "not count, as the input may have stepped back to it.", show.Lines);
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

    // The Dynamic Fixture's layout on 2026-12-01: the slide card ends just above a row of buttons, inside the same
    // tile row, so the area the quiet watch found takes in the top of Pause slides.
    private static readonly AndroidNodeBounds Slide = new(15, 260, 285, 378);
    private static readonly AndroidNodeBounds Button = new(100, 380, 200, 420);

    private static int[] SlideAreaTiles() => Enumerable.Range(0, AndroidPreviewSample.Columns * AndroidPreviewSample.Rows)
        .Where(tile => AndroidInteractionInventory.Intersection(AndroidQuietWatch.TileBounds(tile, 300, 500), Slide) is not null)
        .ToArray();

    /// <summary>The slide in <paramref name="shade"/>, the button beside it pressed or not, and an optional focus outline across the slide.</summary>
    private static AndroidLivePreviewFrame Beside(long time, byte[] shade, bool pressed, int? outline = null)
    {
        var rgb = new byte[300 * 500 * 3];
        Array.Fill(rgb, (byte)250);
        void Fill(AndroidNodeBounds box, byte r, byte g, byte b)
        {
            for (var row = box.Top; row < box.Bottom; row++)
            {
                for (var col = box.Left; col < box.Right; col++)
                {
                    var at = (row * 300 + col) * 3;
                    (rgb[at], rgb[at + 1], rgb[at + 2]) = (r, g, b);
                }
            }
        }
        Fill(Slide, shade[0], shade[1], shade[2]);
        Fill(Button, pressed ? (byte)150 : (byte)214, pressed ? (byte)150 : (byte)214, pressed ? (byte)150 : (byte)214);
        if (outline is { } y)
        {
            Fill(new(Slide.Left, y, Slide.Right, y + 6), 90, 200, 60);
        }
        return new(++_sequence, 300, 500, rgb) { PhoneNanoseconds = time };
    }

    private static AndroidSlideTracker BesideTracker(bool leaveOut)
    {
        var tiles = SlideAreaTiles();
        var ignored = leaveOut ? AndroidSlideTracker.Ignored(tiles, 300, 500,
            [new(Button.Left - 4, Button.Top - 4, Button.Right + 4, Button.Bottom + 4)]) : null;
        return new(300, 500, Beside(0, Shades[0], false), [(0, tiles, -3 * Second, ignored)]);
    }

    /// <summary>Each slide for 4 s, a picture every 250 ms, with the button beside it pressed and released every half second.</summary>
    private static long Flicker(AndroidSlideTracker tracker, long from, IEnumerable<int> slides)
    {
        var time = from;
        foreach (var slide in slides)
        {
            for (var step = 0; step < 16; step++, time += Second / 4)
            {
                tracker.Frame(Beside(time, Shades[slide], step / 2 % 2 == 1), time);
            }
        }
        return time;
    }

    [Fact]
    public void AButtonBesideTheSlidesThatIsPressedOrFocusedDoesNotStopSlidesBeingTakenSoAllAreCounted()
    {
        var tracker = BesideTracker(leaveOut: true);
        var time = Flicker(tracker, 4 * Second, [1, 2, 3, 0]);
        var state = Assert.Single(tracker.States());
        Assert.Equal([0, 1, 2, 3, 0], state.Captures.Select(capture => capture.Slide));
        Assert.Equal(4, state.Kept);
        Assert.Equal(4, AndroidSlideShow.Describe(new(AndroidSelfChangeKind.Picture, Slide), state, 0, time, [], [], []).Count);

        // Without leaving the button out, its changes in the shared tile row keep the area from staying still.
        var unmasked = BesideTracker(leaveOut: false);
        Flicker(unmasked, 4 * Second, [1, 2, 3, 0]);
        Assert.True(Assert.Single(unmasked.States()).Captures.Count < 5);
    }

    [Fact]
    public void AFocusOutlineInsideASlideIsNotASlideChangeOrANewSlide()
    {
        var tracker = BesideTracker(leaveOut: true);
        long Show(long from, int slide, int? outline)
        {
            var frame = Beside(from, Shades[slide], false, outline);
            tracker.Frame(frame, from);
            for (var at = from + Second / 4; at < from + 4 * Second; at += Second / 4)
            {
                tracker.Repeat(frame, at);
            }
            return from + 4 * Second;
        }
        var time = Show(4 * Second, 1, null);
        // A focus outline across part of the area still looks like the same slide: no slide change is pending, and
        // once the area is still again no slide is taken.
        tracker.Frame(Beside(time, Shades[1], false, outline: 300), time);
        var state = Assert.Single(tracker.States());
        Assert.Null(state.PendingChange);
        time = Show(time, 1, 300);
        state = Assert.Single(tracker.States());
        Assert.False(state.InTransition);
        Assert.Equal(2, state.Captures.Count);
        // A slide shown again with the outline on it is the same slide, so the cycle closes on it.
        time = Show(time, 0, null);
        Show(time, 1, 300);
        state = Assert.Single(tracker.States());
        Assert.Equal(2, state.Kept);
        Assert.Equal([0, 1, 0, 1], state.Captures.Select(capture => capture.Slide));
        Assert.Equal(2, state.ClosedAt);
    }

    // A pager four tile rows tall, as on the Dynamic Fixture, with a text node as wide as the pager inside it. In these
    // 300 by 500 pictures the sampled pixels are about 4 px apart, so a 2 px outline is as thin, for the samples, as
    // TalkBack's outline on the phone, whose sampled pixels are about 19 px apart.
    private static readonly AndroidNodeBounds Pager = new(15, 266, 285, 328);

    private static int[] PagerTiles() => Enumerable.Range(0, AndroidPreviewSample.Columns * AndroidPreviewSample.Rows)
        .Where(tile => AndroidQuietWatch.TileBounds(tile, 300, 500) is var box &&
            (box.Left + box.Right) / 2 is var x && (box.Top + box.Bottom) / 2 is var y &&
            x >= Pager.Left && x < Pager.Right && y >= Pager.Top && y < Pager.Bottom).ToArray();

    /// <summary>The pager in <paramref name="shade"/>, with or without a 2 px focus outline round its full-width text.</summary>
    private static AndroidLivePreviewFrame PagerFrame(long time, byte[] shade, bool outlined)
    {
        var rgb = new byte[300 * 500 * 3];
        Array.Fill(rgb, (byte)250);
        void Fill(int left, int top, int right, int bottom, byte r, byte g, byte b)
        {
            for (var row = top; row < bottom; row++)
            {
                for (var col = left; col < right; col++)
                {
                    var at = (row * 300 + col) * 3;
                    (rgb[at], rgb[at + 1], rgb[at + 2]) = (r, g, b);
                }
            }
        }
        Fill(Pager.Left, Pager.Top, Pager.Right, Pager.Bottom, shade[0], shade[1], shade[2]);
        if (outlined)
        {
            // Its top line falls in the pager's first tile row, its bottom line in its third, and its sides cross the
            // second: together they cross more than half the pager's tiles.
            Fill(15, 271, 285, 273, 90, 200, 60);
            Fill(15, 302, 285, 304, 90, 200, 60);
            Fill(15, 271, 17, 304, 90, 200, 60);
            Fill(283, 271, 285, 304, 90, 200, 60);
        }
        return new(++_sequence, 300, 500, rgb) { PhoneNanoseconds = time };
    }

    [Fact]
    public void AFocusOutlineThatCrossesMostOfAPagersTilesIsNotANewSlide()
    {
        var tiles = PagerTiles();
        Assert.Equal(4 * 18, tiles.Length);
        var tracker = new AndroidSlideTracker(300, 500, PagerFrame(0, Shades[0], false), [(0, tiles, -3 * Second, null)]);
        long Show(long from, int slide, bool outlined)
        {
            var frame = PagerFrame(from, Shades[slide], outlined);
            tracker.Frame(frame, from);
            for (var at = from + Second / 4; at < from + 4 * Second; at += Second / 4)
            {
                tracker.Repeat(frame, at);
            }
            return from + 4 * Second;
        }
        var time = Show(4 * Second, 1, false);
        // TalkBack's focus comes to the text on the page shown: the outline crosses 38 of the 72 tiles, but it is a thin
        // line in each of them, so no transition starts and no slide is taken.
        tracker.Frame(PagerFrame(time, Shades[1], true), time);
        var state = Assert.Single(tracker.States());
        Assert.False(state.InTransition);
        time = Show(time, 1, true);
        Assert.Equal([0, 1], Assert.Single(tracker.States()).Captures.Select(capture => capture.Slide));
        // The page shown again with the outline still on it is the same page, so the cycle closes on it.
        time = Show(time, 0, false);
        Show(time, 1, true);
        state = Assert.Single(tracker.States());
        Assert.Equal(2, state.Kept);
        Assert.Equal([0, 1, 0, 1], state.Captures.Select(capture => capture.Slide));
        Assert.Equal(2, state.ClosedAt);
    }

    /// <summary>
    /// The pager with its page <paramref name="from"/> moved out to the left as far as <paramref name="edge"/> and page
    /// <paramref name="to"/> coming in from the right behind it.
    /// </summary>
    private static AndroidLivePreviewFrame SlidingFrame(long time, byte[] from, byte[] to, int edge)
    {
        var rgb = PagerFrame(time, from, false).Rgb.ToArray();
        for (var row = Pager.Top; row < Pager.Bottom; row++)
        {
            for (var col = edge; col < Pager.Right; col++)
            {
                var at = (row * 300 + col) * 3;
                (rgb[at], rgb[at + 1], rgb[at + 2]) = (to[0], to[1], to[2]);
            }
        }
        return new(++_sequence, 300, 500, rgb) { PhoneNanoseconds = time };
    }

    [Fact]
    public void APageThatSlidesInATileColumnAtATimeIsANewSlideAndItsPageIsKnownAgain()
    {
        var tiles = PagerTiles();
        var tracker = new AndroidSlideTracker(300, 500, PagerFrame(0, Shades[0], false), [(0, tiles, -3 * Second, null)]);
        var time = 0L;
        void Hold(int page)
        {
            var still = PagerFrame(time, Shades[page], false);
            for (var until = time + 4 * Second; time < until; time += Second / 4)
            {
                tracker.Repeat(still, time);
            }
        }
        Hold(0);
        // Three pages, each sliding in from the right one tile column a picture, as a pager turning its page looks in
        // a thin strip of tiles: no one picture repaints more than a tenth of the area, but the slide repaints it all.
        foreach (var (from, to) in new[] { (0, 1), (1, 2), (2, 0), (0, 1), (1, 2), (2, 0) })
        {
            for (var edge = Pager.Right - 15; edge > Pager.Left; edge -= 15)
            {
                tracker.Frame(SlidingFrame(time, Shades[from], Shades[to], edge), time);
                time += Second / 30;
            }
            tracker.Frame(PagerFrame(time, Shades[to], false), time);
            Hold(to);
        }
        var state = Assert.Single(tracker.States());
        Assert.Equal(3, state.Kept);
        Assert.Equal([0, 1, 2, 0, 1, 2, 0], state.Captures.Select(capture => capture.Slide));
        Assert.Equal(3, state.ClosedAt);
    }

    [Fact]
    public void ASlideFirstSeenAfterTheCycleClosedIsCountedToo()
    {
        var tracker = Tracker(0, Shades[0]);
        var time = 4 * Second;
        // Slide 4 is missed the first time round, as a step by a tap or an area that did not stay still can miss it.
        foreach (var slide in new[] { 1, 2, 0, 1, 3, 2 })
        {
            time = Hold(tracker, time, 4, Shades[slide]);
        }
        var state = Assert.Single(tracker.States());
        Assert.Equal(3, state.ClosedAt);
        var show = AndroidSlideShow.Describe(new(AndroidSelfChangeKind.Picture, Card), state, 0, time, [], [], []);
        Assert.Equal(4, show.Count);
        Assert.Equal("Recognised as a slide show of 4 slides: slide 1 was shown again after 3 slide changes, so the cycle closed " +
            "(observation from the picture). 1 more slide was first seen after that and is counted too: the first cycle missed it, " +
            "as it can when a tap steps the slides or the area does not stay still while a slide is shown.", show.Lines[0]);
        Assert.Equal(4, show.Slides.Count);
    }

    private static long At(double seconds) => (long)Math.Round(seconds * Second);

    private static AndroidNavigationControl Control(string label, int left) => new(label, new(left, 440, left + 60, 480))
    {
        ClassName = "android.widget.Button", Text = label
    };

    /// <summary>
    /// A show that moves every 4 s and starts its timing again when stepped, as the Dynamic Fixture's carousel does: a
    /// tap on Next steps it at once, and a tap on a button elsewhere 3.5 s later is followed 0.5 s after by the show's own
    /// move, 4.0 s after the step. Only Next is a step control: the second move came when the show was due to move anyway.
    /// </summary>
    [Fact]
    public void AMoveDueByTheShowsOwnTimingIsNotCreditedToATapJustBeforeIt()
    {
        var tracker = Tracker(0, Shades[0]);
        var time = 4 * Second;
        foreach (var slide in new[] { 1, 2 })
        {
            time = Hold(tracker, time, 4, Shades[slide]);
        }
        // Own moves at 4, 8 and 12 s; the next tap comes at 13 s and the show steps 20 ms later.
        Hold(tracker, time, 1, Shades[3]);
        tracker.Input(At(13));
        Hold(tracker, At(13.02), 3.5, Shades[0]);
        tracker.Input(At(16.52));
        time = Hold(tracker, At(17.02), 3, Shades[1]);
        var next = Control("Next slide", 200);
        var other = Control("See discount", 20);
        var state = Assert.Single(tracker.States());
        var show = AndroidSlideShow.Describe(new(AndroidSelfChangeKind.Picture, Card), state, 0, time, [], [], [],
            [(At(13), next), (At(16.52), other)]);
        Assert.Equal(4.0, show.Rhythm!.Period, 2);
        Assert.Equal(0.5, show.Rhythm.Tolerance, 2);
        Assert.Equal(["Next slide"], show.Steps.Select(step => step.Label));
    }

    /// <summary>
    /// Two page turns 1.2 s apart, Previous then Next, as the Dynamic Fixture's pager showed: the area never stays
    /// still for its settle time between them and ends on the page it started from, so no slide change is taken. Each
    /// turn is still a start of motion of its own, so both taps are credited with stepping the pages.
    /// </summary>
    [Fact]
    public void TwoPageTurnsCloseTogetherAreTwoStartsAndBothTapsStepThePages()
    {
        var tiles = PagerTiles();
        var tracker = new AndroidSlideTracker(300, 500, PagerFrame(0, Shades[0], false), [(0, tiles, -3 * Second, null)]);
        var time = 0L;
        void Still(int page, double seconds)
        {
            var still = PagerFrame(time, Shades[page], false);
            for (var until = time + At(seconds); time < until; time += Second / 4)
            {
                tracker.Repeat(still, time);
            }
        }
        void Turn(int from, int to)
        {
            for (var edge = Pager.Right - 15; edge > Pager.Left; edge -= 15)
            {
                tracker.Frame(SlidingFrame(time, Shades[from], Shades[to], edge), time);
                time += Second / 30;
            }
            tracker.Frame(PagerFrame(time, Shades[to], false), time);
        }
        Still(0, 4);
        Turn(0, 1);
        Still(1, 4);
        Turn(1, 2);
        Still(2, 2.5);
        var previous = time - 20_000_000;
        tracker.Input(previous);
        Turn(2, 1);
        Still(1, 0.7);
        var next = time - 30_000_000;
        tracker.Input(next);
        Turn(1, 2);
        Still(2, 4);
        var state = Assert.Single(tracker.States());
        // The two turns ended on the page they started from, with no slide taken between them.
        Assert.Equal([0, 1, 2], state.Captures.Select(capture => capture.Slide));
        Assert.Equal(4, state.Starts.Count);
        Assert.Equal([previous, next], state.Inputs);
        var show = AndroidSlideShow.Describe(new(AndroidSelfChangeKind.Picture, Pager), state, 0, time, [], [], [],
            [(previous, Control("Previous offer", 20)), (next, Control("Next offer", 200))]);
        Assert.Equal(["Previous offer", "Next offer"], show.Steps.Select(step => step.Label));
    }

    /// <summary>The card in <paramref name="shade"/> with a grey block over about a quarter of it, as a focus highlight on a button in it.</summary>
    private static AndroidLivePreviewFrame Highlighted(long time, byte[] shade)
    {
        var frame = Frame(time, shade);
        var rgb = frame.Rgb.ToArray();
        for (var row = Card.Top; row < Card.Top + 65; row++)
        {
            for (var col = Card.Left; col < Card.Left + 135; col++)
            {
                var at = (row * 300 + col) * 3;
                (rgb[at], rgb[at + 1], rgb[at + 2]) = (128, 128, 128);
            }
        }
        return new(++_sequence, 300, 500, rgb) { PhoneNanoseconds = time };
    }

    /// <summary>
    /// Run 211916: Tab put keyboard focus on a button inside the show, whose highlight repainted a quarter of the show's
    /// area, and a tap on a control elsewhere cleared it 0.13 s after the tap. Both were taken as the show starting to
    /// move, the second soon after the first, so too soon for the show's own move, and the tap was credited with stepping
    /// the show. Neither leaves the slide it was on, so neither is a start, and only the tap that stepped the show is a
    /// step control.
    /// </summary>
    [Fact]
    public void AFocusHighlightInsideTheAreaAndItsClearingByATapAreNotStartsOfMotion()
    {
        var tracker = Tracker(0, Shades[0]);
        var time = 4 * Second;
        foreach (var slide in new[] { 1, 2, 3 })
        {
            time = Hold(tracker, time, 4, Shades[slide]);
        }
        // Own moves at 4, 8 and 12 s. Tab at 13.48 s highlights a button inside the area from 13.67 s; a tap on a control
        // elsewhere at 14.72 s clears it at 14.85 s; the show moves by itself at 16 s, and a tap on Next at 17 s steps it.
        Hold(tracker, time, 1.67, Shades[3]);
        tracker.Input(At(13.48));
        var highlight = Highlighted(At(13.67), Shades[3]);
        tracker.Frame(highlight, At(13.67));
        for (var at = At(13.92); at < At(14.85); at += Second / 4)
        {
            tracker.Repeat(highlight, at);
        }
        tracker.Input(At(14.72));
        Hold(tracker, At(14.85), 1.15, Shades[3]);
        Hold(tracker, At(16), 1, Shades[0]);
        tracker.Input(At(17));
        time = Hold(tracker, At(17.02), 3, Shades[1]);
        var state = Assert.Single(tracker.States());
        Assert.Equal([At(4), At(8), At(12), At(16), At(17.02)], state.Starts);
        var show = AndroidSlideShow.Describe(new(AndroidSelfChangeKind.Picture, Card), state, 0, time, [], [], [],
            [(At(14.72), Control("Show notice", 20)), (At(17), Control("Next slide", 200))]);
        Assert.Equal(4.0, show.Rhythm!.Period, 2);
        Assert.Equal(["Next slide"], show.Steps.Select(step => step.Label));
    }

    [Fact]
    public void TheShowsOwnTimingLeavesOutGapsWithInputNearThemAndAllowsForItsSpread()
    {
        long[] starts = [At(0), At(4), At(8.2), At(12), At(13.02), At(17.02)];
        // The gap from 12 to 13.02 s has an input in it, and so has the one after, which starts just after an input.
        var rhythm = AndroidSlideShow.Rhythm(starts, [At(13), At(16.52)])!;
        Assert.Equal(4.0, rhythm.Period, 3);
        Assert.Equal(0.5, rhythm.Tolerance, 3);
        var wide = AndroidSlideShow.Rhythm([At(0), At(3.5), At(8), At(12), At(15.5)], [])!;
        Assert.Equal(3.75, wide.Period, 3);
        Assert.Equal(0.5, wide.Tolerance, 3);
        var loose = AndroidSlideShow.Rhythm([At(0), At(3), At(8), At(11), At(16)], [])!;
        Assert.Equal(4.0, loose.Period, 3);
        Assert.Equal(2.0, loose.Tolerance, 3);
        Assert.Null(AndroidSlideShow.Rhythm([At(0), At(4)], [At(2)]));
    }

    /// <summary>
    /// The pause check's restart, as the Dynamic Fixture's carousel showed it: tapped again, stepped by a tap on
    /// Next 1.19 s later, then a tap elsewhere 3.53 s after that, and its own move 0.5 s after the tap. The move that says
    /// it moves again is its own, 5.2 s after the restart, not the step.
    /// </summary>
    [Fact]
    public void AShowStartedAgainMovesAgainByItsOwnMoveNotByALaterTapsStep()
    {
        var rhythm = new AndroidSlideRhythm(4.0, 0.5);
        var again = At(100);
        long[] starts = [At(87.8), At(101.203), At(105.221), At(109.229)];
        long[] inputs = [At(88.4), again, At(101.191), At(104.717), At(105.9)];
        var (moved, skipped) = AndroidSlideShow.MovedAgain(again, starts, inputs, [again], rhythm);
        Assert.Equal(At(105.221), moved);
        Assert.True(skipped);
        // A move with no input before it is the show's own.
        Assert.Equal((At(101.203), false), AndroidSlideShow.MovedAgain(again, starts, [again], [again], rhythm));
        // Not known to move again by itself.
        Assert.Equal(((long?)null, true), AndroidSlideShow.MovedAgain(again, [At(101.203)], inputs, [again], rhythm));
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
    [Fact]
    public void AChangeThatComesWithAMoveCausedByInputIsNotASlideButLaterChangesAre()
    {
        // TalkBack's focus outline or the list scrolling over the card, just after the recorder's input.
        var moves = new List<(long Time, AndroidNodeBounds Area)>();
        var tracker = new AndroidSlideTracker(300, 500, Frame(0, Shades[0]), [(0, CardTiles(), -3 * Second, null)], () => moves);
        tracker.Input(4 * Second - Second / 5);
        moves.Add((4 * Second + Second / 10, new(0, 240, 300, 400)));
        var time = Hold(tracker, 4 * Second, 2, Shades[1]);
        var state = Assert.Single(tracker.States());
        Assert.False(state.InTransition);
        Assert.Equal(1, state.Kept);
        Assert.Empty(state.Changes);
        Assert.Empty(state.Starts);
        // The card then changes by itself, with no input before it: a slide change, judged from where the input left it.
        time = Hold(tracker, time + Second, 2, Shades[2]);
        state = Assert.Single(tracker.States());
        Assert.Equal(2, state.Kept);
        var change = Assert.Single(state.Changes);
        Assert.Equal(1, change.Slide);
        Assert.Single(state.Starts);
    }

    [Fact]
    public void AMoveWithNoInputBeforeItLeavesTheChangeTheAreasOwn()
    {
        // A pager that turns its own pages sends scroll events too, with no input before them.
        var moves = new List<(long Time, AndroidNodeBounds Area)> { (4 * Second + Second / 10, Card) };
        var tracker = new AndroidSlideTracker(300, 500, Frame(0, Shades[0]), [(0, CardTiles(), -3 * Second, null)], () => moves);
        tracker.Input(Second);
        Hold(tracker, 4 * Second, 2, Shades[1]);
        var state = Assert.Single(tracker.States());
        Assert.Equal(2, state.Kept);
        Assert.Single(state.Changes);
    }

    [Fact]
    public void AMoveCausedByInputElsewhereLeavesTheChangeTheAreasOwn()
    {
        var moves = new List<(long Time, AndroidNodeBounds Area)> { (4 * Second + Second / 10, new(0, 420, 300, 480)) };
        var tracker = new AndroidSlideTracker(300, 500, Frame(0, Shades[0]), [(0, CardTiles(), -3 * Second, null)], () => moves);
        tracker.Input(4 * Second - Second / 5);
        Hold(tracker, 4 * Second, 2, Shades[1]);
        Assert.Single(Assert.Single(tracker.States()).Changes);
    }

    /// <summary>
    /// Content that slid over the area by the tree, as a sheet does, settles to a picture that is that content, not a
    /// slide; when the area comes back to its slide, that is no slide change. Without the tree's word, the same pictures
    /// would be two slide changes.
    /// </summary>
    [Fact]
    public void APictureSettledWhileOtherContentCoversTheAreaIsNotASlide()
    {
        var covered = false;
        var tracker = new AndroidSlideTracker(300, 500, Frame(0, Shades[0]), [(0, CardTiles(), -3 * Second, null)], covered: _ => covered);
        covered = true;
        var time = Hold(tracker, 4 * Second, 4, Shades[1]);
        covered = false;
        time = Hold(tracker, time, 4, Shades[0]);
        var state = Assert.Single(tracker.States());
        Assert.Equal([0], state.Captures.Select(capture => capture.Slide));
        Assert.Equal(1, state.Covered);
        var show = AndroidSlideShow.Describe(Item(0, ("Map", 0)), state, 0, time, [], [], []);
        Assert.Contains("1 picture of its area settled while other content covered it by the Android tree, as a sheet that slid over it " +
            "does, so it was not taken as a slide (observation from the tree).", show.Lines);

        var plain = Tracker(0, Shades[0]);
        time = Hold(plain, 4 * Second, 4, Shades[1]);
        Hold(plain, time, 4, Shades[0]);
        Assert.Equal([0, 1, 0], Assert.Single(plain.States()).Captures.Select(capture => capture.Slide));
    }
}
