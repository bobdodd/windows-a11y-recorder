using Recorder.Contracts;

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
    /// <summary>The show's area on the screen.</summary>
    public AndroidNodeBounds? Region { get; init; }
    /// <summary>True when the area went on changing without settling, as video or animation does.</summary>
    public bool Continuous { get; init; }
    /// <summary>The control whose tap stopped the show, and whose second tap was sent to start it again; null when none did.</summary>
    public AndroidNavigationControl? Pause { get; init; }
    /// <summary>
    /// Controls outside the show's area whose direct tap was followed within 1 s by a slide change (observation), so
    /// they are taken to step the slides (inference).
    /// </summary>
    public IReadOnlyList<AndroidNavigationControl> Steps { get; init; } = [];
    /// <summary>The show's own timing, from its motion with no input near it; null when it was not seen.</summary>
    public AndroidSlideRhythm? Rhythm { get; init; }

    /// <summary>
    /// A sentence when the area is a drawing inside one view with no child nodes, such as content drawn on a map (see
    /// <see cref="AndroidMovingContent.Drawing"/>); null otherwise.
    /// </summary>
    public string? Drawing { get; init; }

    /// <summary>What the model judged the moving area to be, when it was asked and its answer was usable; null otherwise.</summary>
    public AndroidMovingAnswer? Judgement { get; internal set; }

    /// <summary>
    /// True when the area is named a slide show: the model judged it one, or, with no usable answer from the model, the
    /// tree does not show it to be a drawing inside one view. Only a named slide show has its slides investigated as child
    /// screens and is reported as a slide show; the rest is moving content.
    /// </summary>
    public bool Named => Judgement is { } judged ? judged.Kind == "slide_show" : Drawing is null;

    /// <summary>The model's judgement in words, as inference, or null when it was not asked or gave no usable answer.</summary>
    public string? Judged => Judgement is { } judged ?
        $"The model judged it {AndroidMovingAnswer.Words(judged.Kind)} ({judged.Confidence} confidence): {judged.Evidence.TrimEnd('.')} " +
        "(inference from the model)." : null;

    /// <summary>Why the area is reported as moving content, not a slide show; null when it is named a slide show.</summary>
    public string? NotNamed => Named ? null : Judged is { } judged ? judged + " So it is reported as moving content, not a slide show." :
        Drawing + " The model gave no usable answer on what it is, so it is reported as moving content, not a slide show.";

    /// <summary>The review for an area that is moving content, not a slide show.</summary>
    public const string MovingReview = "it changed by itself in the picture; it is moving content, not a slide show, and whether it " +
        "moves for more than 5 seconds with no way to pause, stop or hide it is for review against WCAG 2.2.2";
}

/// <summary>
/// A slide show's own timing: <see cref="Period"/>, the middle gap in seconds between starts of its motion with no
/// recorder input near them, and <see cref="Tolerance"/>, how far its own moves were seen to stray from that, at least
/// 0.5 s. A move that starts sooner after the show's previous move than the period less the tolerance came too soon to
/// be the show's own.
/// </summary>
public sealed record AndroidSlideRhythm(double Period, double Tolerance)
{
    /// <summary>Gaps shorter than this, in seconds, are too soon for the show's own move.</summary>
    public double TooSoon => Period - Tolerance;
}

/// <summary>A tap on a control whose label suggests it pauses moving content, and what followed it.</summary>
internal sealed record AndroidPauseCheck(int Item, string Target, long Tap, double Waited, double? ChangedAfter)
{
    /// <summary>The control tapped, to tap it again when its slides are investigated.</summary>
    public AndroidNavigationControl? Control { get; init; }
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
        IReadOnlyList<(long From, long Until)> focus, IReadOnlyList<(long Time, AndroidNavigationControl Control)>? controls = null,
        IReadOnlyList<(AndroidPauseCheck Check, string Name)>? others = null)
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
            // Every different slide seen before then is one of the show's: the recorder's taps may have stepped to some
            // of them in another order, so none is taken for a lead-in before the cycle.
            var cycle = state.Captures.Take(closed).Select(capture => capture.Slide).Distinct().Count();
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
            lines.Add($"{state.Kept} different slides were seen and none was shown again by itself before testing ended, so the " +
                "number of slides is not known (observation from the picture). A slide shown again within 1 s after the recorder's " +
                "input does not count, as the input may have stepped back to it." +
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
        if (state.Covered > 0)
        {
            lines.Add($"{Plural(state.Covered, "picture")} of its area settled while other content covered it by the Android tree, " +
                $"as a sheet that slid over it does, so {(state.Covered == 1 ? "it was not taken as a slide" : "they were not taken as slides")} " +
                "(observation from the tree).");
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
        // Every start of motion, with the quiet watch's changes from before any input, and the show's own timing from them.
        var starts = MotionStarts(item.Times.Where(time => state.Inputs.Count == 0 || time < state.Inputs[0]), state);
        var rhythm = Rhythm(starts, state.Inputs);
        var restarts = checks.Select(check => check.Again).OfType<long>().ToArray();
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
                // Only a move of its own says it moves again: one that may be a later input's doing, as a tap on a step
                // control is, does not.
                var (moved, skipped) = MovedAgain(again, starts.Concat(state.PendingChange is { } pending ? [pending] : []).ToArray(),
                    state.Inputs, restarts, rhythm);
                long[] moving = moved is { } first ? [first] : [];
                lines.Add($"The recorder tapped {check.Target} again to start it moving again" +
                    (check.AgainClick is { } click ? $"; Android reported a click (event {click})" : "; no Android click was matched") +
                    (moving.Length > 0 ? $", and it moved again {AndroidWindowAppearance.Seconds((moving[0] - again) / 1e9)} later (observation)." :
                        $", and it had not moved again by itself {AndroidWindowAppearance.Seconds(Math.Max(0, now - again) / 1e9)} later, when testing ended (observation).") +
                    (skipped ? " A change that followed a later input of the recorder's sooner than the show's own timing allows is not counted, " +
                        "as that input may have caused it (inference from the timing)." : ""));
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
            // A pause check's tap is checked against every moving item on the screen, as a label does not say which
            // content a control pauses: when the same tap stopped other moving content, the item says so, so the tap is
            // not taken for a control of this item's own.
            var notStopped = checks.Where(check => check.ChangedAfter is not null).Select(check => (Check: check,
                    Stopped: (others ?? []).Where(other => other.Check.ChangedAfter is null &&
                        other.Check.Tap == check.Tap && other.Check.Target == check.Target).Select(other => other.Name).Distinct().ToArray()))
                .OrderByDescending(entry => entry.Stopped.Length > 0).FirstOrDefault();
            reviews.Add("it moved by itself for more than 5 seconds" + (notStopped.Check is not { } tapped ? ", and no control was seen to stop it" :
                notStopped.Stopped.Length > 0 ? $", and the tap on {tapped.Target} stopped other moving content on the screen " +
                    $"({string.Join(" and ", notStopped.Stopped)}) but not this one, and no other control was seen to stop it" :
                $", and the tap on {tapped.Target} did not stop it") + "; review it against WCAG 2.2.2 Pause, Stop, Hide");
        }
        var pause = checks.FirstOrDefault(check => check.ChangedAfter is null && check.Again is not null && check.AgainProblem is null)?.Control;
        return new(slides, lines, reviews)
        {
            Count = count,
            Region = state.Region,
            Continuous = state.Continuous,
            Pause = pause,
            Steps = StepControls(state, checks, controls ?? [], starts, rhythm),
            Rhythm = rhythm
        };

        static string Slides(int[] numbers) => numbers.Length == 1 ? $"slide {numbers[0]}" :
            "slides " + string.Join(", ", numbers[..^1]) + $" and {numbers[^1]}";
    }

    /// <summary>The least tolerance of a show's own timing, in seconds.</summary>
    internal const double LeastTolerance = 0.5;

    /// <summary>
    /// Every start of motion seen in the show's area, oldest first: the quiet watch's changes before any input, the
    /// tracker's starts of motion and its slide changes. Starts less than <see cref="AndroidSlideTracker.MotionStill"/>
    /// apart are one.
    /// </summary>
    internal static IReadOnlyList<long> MotionStarts(IEnumerable<long> watched, AndroidSlideTrackState state)
    {
        var starts = new List<long>();
        foreach (var time in watched.Concat(state.Starts).Concat(state.Changes.Select(change => change.TransitionStart)).Where(time => time > 0).Order())
        {
            if (starts.Count == 0 || time - starts[^1] >= AndroidSlideTracker.MotionStill)
            {
                starts.Add(time);
            }
        }
        return starts;
    }

    /// <summary>
    /// The show's own timing from <paramref name="starts"/>: the gaps between starts next to each other with no
    /// input from just before the first (within <see cref="AndroidInvestigationPicture.InputLead"/>) to the second, so
    /// neither may be an input's doing. The period is their middle gap; the tolerance is twice the middle distance of the
    /// gaps from it, at least 0.5 s. Null when no such gap was seen.
    /// </summary>
    internal static AndroidSlideRhythm? Rhythm(IReadOnlyList<long> starts, IReadOnlyList<long> inputs)
    {
        var gaps = new List<double>();
        for (var at = 1; at < starts.Count; at++)
        {
            var (from, to) = (starts[at - 1], starts[at]);
            if (!inputs.Any(input => input >= from - AndroidInvestigationPicture.InputLead && input <= to))
            {
                gaps.Add((to - from) / 1e9);
            }
        }
        if (gaps.Count == 0)
        {
            return null;
        }
        var period = Middle(gaps);
        var spread = Middle(gaps.Select(gap => Math.Abs(gap - period)).ToArray());
        return new(period, Math.Max(LeastTolerance, 2 * spread));

        static double Middle(IReadOnlyList<double> values)
        {
            var ordered = values.Order().ToArray();
            return ordered.Length % 2 == 1 ? ordered[ordered.Length / 2] : (ordered[ordered.Length / 2 - 1] + ordered[ordered.Length / 2]) / 2;
        }
    }

    /// <summary>
    /// Whether the motion that started at <paramref name="change"/> may be the doing of the input at
    /// <paramref name="input"/>: it started within <see cref="AndroidInvestigationPicture.InputLead"/> after it, and,
    /// when the show's own timing is known, sooner than <see cref="AndroidSlideRhythm.TooSoon"/> after the show last
    /// moved or was started again (<paramref name="restarts"/>), so too soon to be the show's own move. A move due by
    /// the show's own timing that happens to follow an input is not the input's. When the timing or an earlier move is
    /// not known, nearness alone decides.
    /// </summary>
    internal static bool InputCaused(long input, long change, IReadOnlyList<long> starts, IReadOnlyList<long> restarts,
        AndroidSlideRhythm? rhythm)
    {
        if (change <= input || change - input > AndroidInvestigationPicture.InputLead)
        {
            return false;
        }
        if (rhythm is null)
        {
            return true;
        }
        var earlier = starts.Where(time => time <= change - AndroidSlideTracker.MotionStill).Concat(restarts.Where(time => time < change))
            .Select(time => (long?)time).Max();
        return earlier is not { } last || (change - last) / 1e9 < rhythm.TooSoon;
    }

    /// <summary>
    /// The first start of motion after the tap at <paramref name="again"/> that started the show again and that no later
    /// input of the recorder's may have caused (see <see cref="InputCaused"/>), so a move of the show's own; and whether
    /// an earlier start was passed over as a later input's doing.
    /// </summary>
    internal static (long? Moved, bool Skipped) MovedAgain(long again, IReadOnlyList<long> starts, IReadOnlyList<long> inputs,
        IReadOnlyList<long> restarts, AndroidSlideRhythm? rhythm)
    {
        var later = inputs.Where(input => input > again && Math.Abs(input - again) > SameInput).ToArray();
        var following = starts.Where(time => time > again).Order().ToArray();
        var own = following.Where(time => !later.Any(input => InputCaused(input, time, starts, restarts, rhythm))).Select(time => (long?)time)
            .FirstOrDefault();
        return (own, following.Length > 0 && (own is null || following[0] < own));
    }

    /// <summary>
    /// The controls outside the show's area whose direct tap was followed by a start of motion in its area that may be
    /// the tap's doing (see <see cref="InputCaused"/>), other than a pause check's control. One distinct control per
    /// label and box.
    /// </summary>
    internal static IReadOnlyList<AndroidNavigationControl> StepControls(AndroidSlideTrackState state,
        IReadOnlyList<AndroidPauseCheck> checks, IReadOnlyList<(long Time, AndroidNavigationControl Control)> controls,
        IReadOnlyList<long>? starts = null, AndroidSlideRhythm? rhythm = null)
    {
        starts ??= MotionStarts([], state);
        var restarts = checks.Select(check => check.Again).OfType<long>().ToArray();
        var region = state.Region;
        // A pause check's taps are known by its control where it has one, as two taps can carry the same phone time.
        bool PauseTap(long time, AndroidNavigationControl control) => checks.Any(check => check.Control is { } pause ?
            pause.Box == control.Box && pause.Label == control.Label : check.Tap == time || check.Again == time);
        var steps = new List<AndroidNavigationControl>();
        foreach (var (time, control) in controls)
        {
            var x = (control.Box.Left + control.Box.Right) / 2;
            var y = (control.Box.Top + control.Box.Bottom) / 2;
            if (PauseTap(time, control) || (x >= region.Left && x < region.Right && y >= region.Top && y < region.Bottom) ||
                !starts.Any(change => InputCaused(time, change, starts, restarts, rhythm)))
            {
                continue;
            }
            if (!steps.Any(step => step.Label == control.Label && step.Box == control.Box))
            {
                steps.Add(control);
            }
        }
        return steps;
    }

    /// <summary>
    /// Which of a show's slides <paramref name="frame"/> shows in <paramref name="region"/>: the kept slide picture
    /// its crop looks most like, sampling every second pixel, when at most a fifth of the samples differ and the next
    /// best match differs clearly more. Null when no slide matches, as during a transition or on a slide not kept.
    /// </summary>
    internal static int? ShownSlide(AndroidLivePreviewFrame frame, AndroidNodeBounds region, IReadOnlyList<AndroidLivePreviewFrame?> pictures)
    {
        if (region.Left < 0 || region.Top < 0 || region.Right > frame.Width || region.Bottom > frame.Height ||
            region.Right <= region.Left || region.Bottom <= region.Top || frame.Rgb.Length < frame.Width * frame.Height * 3)
        {
            return null;
        }
        var crop = AndroidInvestigationPictures.Pixels(frame, region);
        var scores = new List<(int Slide, double Differs)>();
        for (var slide = 0; slide < pictures.Count; slide++)
        {
            if (pictures[slide] is { } picture && Differs(crop, picture) is { } differs)
            {
                scores.Add((slide, differs));
            }
        }
        var ranked = scores.OrderBy(score => score.Differs).ToArray();
        if (ranked.Length == 0 || ranked[0].Differs > SameSlide)
        {
            return null;
        }
        return ranked.Length == 1 || ranked[1].Differs - ranked[0].Differs >= ClearlyBetter ? ranked[0].Slide : null;
    }

    /// <summary>The fraction of sampled points that differ between two crops of the same size, or null when the sizes differ.</summary>
    internal static double? Differs(AndroidLivePreviewFrame a, AndroidLivePreviewFrame b)
    {
        if (a.Width != b.Width || a.Height != b.Height || a.Rgb.Length < a.Width * a.Height * 3 || b.Rgb.Length < b.Width * b.Height * 3)
        {
            return null;
        }
        var first = a.Rgb.Span;
        var second = b.Rgb.Span;
        int samples = 0, differ = 0;
        for (var y = 0; y < a.Height; y += 2)
        {
            for (var x = 0; x < a.Width; x += 2)
            {
                var at = (y * a.Width + x) * 3;
                var sum = Math.Abs(first[at] - second[at]) + Math.Abs(first[at + 1] - second[at + 1]) + Math.Abs(first[at + 2] - second[at + 2]);
                samples++;
                if (sum >= 30)
                {
                    differ++;
                }
            }
        }
        return samples == 0 ? null : (double)differ / samples;
    }

    /// <summary>Inputs this close together are one, as the tap that started the show again is also among the inputs.</summary>
    private const long SameInput = 50_000_000;

    private const double SameSlide = 0.2;
    private const double ClearlyBetter = 0.1;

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
