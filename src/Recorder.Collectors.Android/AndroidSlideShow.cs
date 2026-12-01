namespace Recorder.Collectors.Android;

/// <summary>One different slide of a slide show, as taken once its area had settled.</summary>
public sealed record AndroidSlide(int Number, string? Text, AndroidLivePreviewFrame? Picture, double SinceArrival)
{
    /// <summary>
    /// True when the item's text is followed by the tree alone and no tree read was taken while this slide was shown,
    /// so its text in the tree is not known.
    /// </summary>
    public bool TextUnavailable { get; init; }
}

/// <summary>
/// The slide show part of an item the quiet watch saw moving (android-screen-understanding-plan.md, stage 1
/// extension). Each line states its evidence: an observation, a declaration or inference.
/// </summary>
public sealed record AndroidSlideShowReport(IReadOnlyList<AndroidSlide> Slides, IReadOnlyList<string> Lines,
    IReadOnlyList<string> Reviews)
{
    /// <summary>The number of slides, once a slide seen before was shown again; null until then.</summary>
    public int? Count { get; init; }
}

/// <summary>A tap on a control whose label suggests it pauses moving content, and what followed it.</summary>
internal sealed record AndroidPauseCheck(int Item, string Target, long Tap, double Waited, double? ChangedAfter)
{
    /// <summary>The phone time of the second tap, sent to start the content moving again.</summary>
    public long? Again { get; init; }
    public long? AgainClick { get; init; }
    public string? AgainProblem { get; init; }
}

internal static class AndroidSlideShow
{
    /// <summary>The longest quiet the end of testing waits for, and the most time an item is followed for.</summary>
    internal const double EndWaitSeconds = 30;
    internal const double FollowSeconds = 60;

    /// <summary>The quiet after which a slide show that has not moved is taken to have stopped: twice its period plus 1 second, at least 5 seconds.</summary>
    internal static double StopAfter(double? period) => Math.Max(5, 2 * (period ?? 2) + 1);

    /// <summary>The period of the slide changes, in seconds: the middle gap between their transitions.</summary>
    internal static double? Period(AndroidSlideTrackState state) =>
        AndroidQuietWatch.Period(state.Changes.Select(change => change.TransitionStart).ToArray());

    /// <summary>
    /// True when following the item has nothing more to give: its cycle closed, it changes all the time, it stopped,
    /// following was lost or capped, or it has been followed for a minute. Its quiet is counted from its last change or
    /// the recorder's last input, <paramref name="lastInput"/>, whichever is later, so content a tap started again is
    /// given time to move.
    /// </summary>
    internal static bool Finished(AndroidSlideTrackState state, long now, double? itemPeriod, long lastInput = 0)
    {
        if (state.Lost || state.Paused || state.Continuous || state.ClosedAt is not null || state.Kept >= AndroidSlideTracker.SlideLimit ||
            (now - state.Registered) / 1e9 >= FollowSeconds)
        {
            return true;
        }
        var last = Math.Max(lastInput, Math.Max(state.LastChange, state.Changes.Count > 0 ? state.Changes[^1].TransitionStart : 0));
        return !state.InTransition && (now - last) / 1e9 >= StopAfter(Period(state) ?? itemPeriod);
    }

    internal static AndroidSlideShowReport Describe(AndroidQuietWatch.Item item, AndroidSlideTrackState state, long arrival,
        long now, IReadOnlyList<(long Time, string Target, int X, int Y)> taps, IReadOnlyList<AndroidPauseCheck> checks,
        IReadOnlyList<(long From, long Until)> focus)
    {
        now = Math.Max(now, state.LastSeen);
        var lines = new List<string>();
        var reviews = new List<string>();
        var changes = state.Changes;
        var period = Period(state) ?? AndroidQuietWatch.Period(item.Times);
        var text = item.Kind == AndroidSelfChangeKind.Text;
        var slides = new List<AndroidSlide>();
        for (var slide = 0; slide < state.Kept; slide++)
        {
            var first = state.Captures.First(capture => capture.Slide == slide);
            if (!text)
            {
                slides.Add(new(slide + 1, null, state.Pictures[slide], (first.Settled - arrival) / 1e9));
            }
            else if (item.Changes.Count > 0)
            {
                slides.Add(new(slide + 1, TextAt(item, first.Settled), state.Pictures[slide], (first.Settled - arrival) / 1e9));
            }
            else
            {
                // No change event for it: its text when the slide was shown is only known from a tree read taken then.
                var read = TreeTextFor(item, state, slide);
                slides.Add(new(slide + 1, read, state.Pictures[slide], (first.Settled - arrival) / 1e9) { TextUnavailable = read is null });
            }
        }
        int? count = null;
        if (state.ClosedAt is { } closed)
        {
            var again = state.Captures[closed].Slide;
            var cycle = state.Captures.Take(closed).Select(capture => capture.Slide).Distinct().Count() - again;
            // A slide first seen after the cycle closed was missed in the first cycle: stepped past by a tap, or shown
            // while its area did not stay still for its settle time. It still counts.
            var later = state.Captures.Skip(closed).Select(capture => capture.Slide)
                .Where(slide => state.Captures.Take(closed).All(capture => capture.Slide != slide)).Distinct().Count();
            count = cycle + later;
            lines.Add($"Recognised as a slide show of {count} slides: slide {again + 1} was shown again after " +
                $"{Plural(closed - again, "slide change")}, so the cycle closed (observation from the picture)." +
                (later > 0 ? $" {Plural(later, "more slide")} {(later == 1 ? "was" : "were")} first seen after that and " +
                    $"{(later == 1 ? "is" : "are")} counted too: the first cycle missed {(later == 1 ? "it" : "them")}, as it can " +
                    "when a tap steps the slides or the area does not stay still while a slide is shown." : ""));
        }
        else if (state.Continuous)
        {
            lines.Add("It went on changing for more than 10 s without settling, so it is moving content such as a video or an " +
                "animation, at least at times, not only a slide show (observation from the picture).");
        }
        else if (state.Kept >= 2)
        {
            lines.Add($"{state.Kept} different slides were seen and none was shown again before testing ended, so the number of " +
                "slides is not known (observation from the picture)." +
                (state.Kept >= AndroidSlideTracker.SlideLimit || state.Unkept > 0 ? $" The recorder keeps at most {AndroidSlideTracker.SlideLimit} slides." : ""));
        }
        else
        {
            lines.Add(state.Kept == 1 ? "Only one slide was taken, so it was not recognised as a slide show (observation from the picture)." :
                "No slide was taken: its area did not stay still for its settle time while it was followed (observation from the picture).");
        }
        if (state.Captures.Count > 1)
        {
            var order = state.Captures.Take(Math.Min(state.Captures.Count, 13)).Select(capture => (capture.Slide + 1).ToString());
            lines.Add("Slides in the order shown: " + string.Join(", ", order) + (state.Captures.Count > 13 ? ", and so on" : "") +
                (period is { } every ? $"; a slide change about every {AndroidWindowAppearance.Seconds(every)}." : "."));
        }
        if (state.Captures.Count > 0)
        {
            var transition = state.Captures.Max(capture => capture.TransitionSeconds);
            lines.Add("Each slide was taken once its area had stayed still for its settle time: at least 1 s, or twice the longest " +
                $"gap between changes during its transition, up to 3 s. The longest transition took {AndroidWindowAppearance.Seconds(transition)}, " +
                $"and the longest settle time used was {AndroidWindowAppearance.Seconds(state.LongestSettle)}.");
        }
        if (state.Lost)
        {
            lines.Add("Following its slides stopped when the phone video stream or picture size changed.");
        }

        if (text && slides.Count > 0)
        {
            var known = slides.Where(slide => !slide.TextUnavailable).ToArray();
            lines.Add("Its text in the Android tree when each slide was taken: " + string.Join("; ", slides.Select(slide =>
                $"slide {slide.Number} " + (slide.TextUnavailable ? "unavailable (no tree read while it was shown)" :
                    string.IsNullOrWhiteSpace(slide.Text) ? "none" : $"\"{slide.Text}\""))) +
                (item.Changes.Count > 0 ? " (observation)." :
                    " (observation from the tree reads taken while each slide was shown; Android sent no change event for it).") +
                (known.Length < slides.Count ? " Where it is unavailable, check the slide's text by hand." : ""));
            var empty = known.Where(slide => string.IsNullOrWhiteSpace(slide.Text)).Select(slide => slide.Number).ToArray();
            if (empty.Length > 0)
            {
                reviews.Add($"{Slides(empty)} {(empty.Length == 1 ? "has" : "have")} no text in the Android tree, so what " +
                    $"{(empty.Length == 1 ? "it shows" : "they show")} is not in the tree for TalkBack");
            }
            foreach (var group in known.Where(slide => !string.IsNullOrWhiteSpace(slide.Text)).GroupBy(slide => slide.Text).Where(group => group.Count() > 1))
            {
                reviews.Add($"{Slides(group.Select(slide => slide.Number).ToArray())} look different but have the same text in the " +
                    $"Android tree, \"{group.Key}\", so what each shows is not all in the tree for TalkBack");
            }
        }
        else if (!text && slides.Count >= 2)
        {
            lines.Add("No node's text, description or state description changed with its slides (observation).");
            reviews.Add("its slides changed in the picture with no change to any node's text in the Android tree, so what each " +
                "slide shows may not be in the tree for TalkBack");
        }

        var slideChanges = changes.Select(change => change.TransitionStart).ToArray();
        if (focus.Count == 0)
        {
            lines.Add("TalkBack's focus was not seen on it, so whether it stops moving while TalkBack's focus is on it is not known.");
        }
        else
        {
            var moved = slideChanges.Count(time => focus.Any(span => time > span.From + 300_000_000 && time < span.Until));
            var held = focus.Max(span => span.Until - span.From) / 1e9;
            if (moved > 0)
            {
                lines.Add($"It moved on to another slide {Plural(moved, "time")} while TalkBack's focus was on it " +
                    "(observation from Android's focus events and the picture).");
                reviews.Add("it moved on to another slide while TalkBack's focus was on it");
            }
            else if (period is { } every && held >= every + 0.5)
            {
                lines.Add($"TalkBack's focus stayed on it for {AndroidWindowAppearance.Seconds(held)}, longer than its period, and it did " +
                    "not move on (observation), so it appears to stop while TalkBack's focus is on it (inference).");
            }
            else
            {
                lines.Add($"TalkBack's focus stayed on it for at most {AndroidWindowAppearance.Seconds(held)}, not clearly longer than its " +
                    "period, and it did not move on then, so whether it stops while TalkBack's focus is on it is not known.");
            }
        }

        var stoppedByControl = false;
        foreach (var check in checks)
        {
            if (check.ChangedAfter is { } after)
            {
                lines.Add($"After the direct tap on {check.Target}, it changed again {AndroidWindowAppearance.Seconds(after)} later " +
                    "(observation): the tap did not stop it.");
                continue;
            }
            stoppedByControl = true;
            lines.Add($"After the direct tap on {check.Target}, it did not change for {AndroidWindowAppearance.Seconds(check.Waited)}, " +
                "twice its period plus 1 s (observation): the control stopped it.");
            if (check.AgainProblem is { } problem)
            {
                lines.Add($"The recorder did not tap {check.Target} again to start it moving again: {problem}.");
            }
            else if (check.Again is { } again)
            {
                var moving = slideChanges.Concat(state.PendingChange is { } pending ? [pending] : []).Where(time => time > again).ToArray();
                lines.Add($"The recorder tapped {check.Target} again to start it moving again" +
                    (check.AgainClick is { } click ? $"; Android reported a click (event {click})" : "; no Android click was matched") +
                    (moving.Length > 0 ? $", and it moved again {AndroidWindowAppearance.Seconds((moving.Min() - again) / 1e9)} later (observation)." :
                        $", and it had not moved again {AndroidWindowAppearance.Seconds(Math.Max(0, now - again) / 1e9)} later, when testing ended (observation)."));
            }
        }

        var lastSlide = slideChanges.Length > 0 ? slideChanges[^1] : (long?)null;
        if (lastSlide is { } last && !state.InTransition && checks.Count == 0 && !taps.Any(tap => tap.Time > last))
        {
            var quiet = (now - last) / 1e9;
            var limit = StopAfter(period);
            if (quiet >= limit)
            {
                lines.Add($"It has not moved for {AndroidWindowAppearance.Seconds(quiet)}, at least {AndroidWindowAppearance.Seconds(limit)}, " +
                    $"with no input since its last slide change: it stopped by itself after {Plural(slideChanges.Length, "slide change")} (observation).");
            }
        }

        var times = item.Times.Concat(slideChanges).Order().ToArray();
        if (times.Length >= 2 && (times[^1] - times[0]) / 1e9 > 5 && !stoppedByControl)
        {
            var notStopped = checks.FirstOrDefault(check => check.ChangedAfter is not null);
            reviews.Add("it moved by itself for more than 5 seconds" + (notStopped is not null ? $", and the tap on {notStopped.Target} did not stop it" :
                ", and no control was seen to stop it") + "; review it against WCAG 2.2.2 Pause, Stop, Hide");
        }
        return new(slides, lines, reviews) { Count = count };

        static string Slides(int[] numbers) => numbers.Length == 1 ? $"slide {numbers[0]}" :
            "slides " + string.Join(", ", numbers[..^1]) + $" and {numbers[^1]}";
    }

    /// <summary>The item's value in the tree at phone time <paramref name="time"/>, from its starting value and its changes.</summary>
    internal static string? TextAt(AndroidQuietWatch.Item item, long time)
    {
        var value = item.Values.FirstOrDefault();
        foreach (var change in item.Changes.Where(change => change.Time <= time))
        {
            value = change.Value;
        }
        return value;
    }

    /// <summary>
    /// The item's text from the last tree read that found its node while <paramref name="slide"/> was shown: from the
    /// start of the transition to it until shortly before the next transition started, so a read of the next slide's
    /// text taken as its picture began to change is not used. Null when no such read was taken.
    /// </summary>
    internal static string? TreeTextFor(AndroidQuietWatch.Item item, AndroidSlideTrackState state, int slide)
    {
        for (var at = 0; at < state.Captures.Count; at++)
        {
            var capture = state.Captures[at];
            if (capture.Slide != slide)
            {
                continue;
            }
            var until = (at + 1 < state.Captures.Count ? state.Captures[at + 1].TransitionStart :
                state.PendingChange ?? long.MaxValue / 2) - NextSlideMargin;
            var reads = item.TreeReads.Where(read => read.Found && read.Time >= capture.TransitionStart && read.Time < until).ToArray();
            if (reads.Length > 0)
            {
                return reads[^1].Value ?? "";
            }
        }
        return null;
    }

    /// <summary>How long before the next transition a tree read is still taken for the slide shown before it.</summary>
    private const long NextSlideMargin = 300_000_000;

    private static string Plural(int count, string word) => count == 1 ? $"1 {word}" : $"{count} {word}s";
}
