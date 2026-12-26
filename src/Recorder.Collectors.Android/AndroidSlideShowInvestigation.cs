using System.Diagnostics;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The screen investigation's part in following slide shows (android-screen-understanding-plan.md, stage 1 extension):
/// holding TalkBack's focus on one, checking a pause control, and waiting at the end of testing for the cycle to close.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private static bool PauseLabel(string? label) => label is { Length: > 0 } && PauseWords.Any(word =>
        label.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(part => part.Trim('.', ',', '"').Equals(word, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// Waits with no input for <paramref name="seconds"/> of phone time, or until <paramref name="done"/>, checking the
    /// scope as it goes, as the quiet watch does. The number of waits is capped too, so a still screen whose picture
    /// time does not move on cannot hold it for longer.
    /// </summary>
    private async Task QuietAsync(InvestigationViewport viewport, long since, double seconds, Func<bool> done, CancellationToken token)
    {
        var from = _preview.Current.Frame?.ShownPhoneNanoseconds ?? 0;
        var rounds = (int)Math.Ceiling(seconds / 0.25) + 4;
        for (var round = 0; round < rounds && !done(); round++)
        {
            await _watchWait(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            VerifyScope(viewport, since, false, null, null);
            if (from > 0 && (_preview.Current.Frame?.ShownPhoneNanoseconds ?? 0) - from >= (long)(seconds * 1e9))
            {
                break;
            }
        }
    }

    /// <summary>The followed slide show whose bounds hold the centre of <paramref name="box"/>, with its period, or null.</summary>
    private (int Index, double? Period)? SlideUnder(InvestigationViewport viewport, AndroidNodeBounds box)
    {
        if (viewport.Watch is not { } watch)
        {
            return null;
        }
        var (x, y) = ((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
        foreach (var state in _preview.Slides())
        {
            var item = watch.Items[state.Item];
            if (!state.Continuous && x >= item.Bounds.Left && x < item.Bounds.Right && y >= item.Bounds.Top && y < item.Bounds.Bottom)
            {
                return (state.Item, AndroidSlideShow.Period(state) ?? AndroidQuietWatch.Period(item.Times));
            }
        }
        return null;
    }

    /// <summary>
    /// Before Explore by Touch or a direct tap at <paramref name="box"/>, when its target could not be found at its place
    /// because it is inside a followed slide show or pager that has moved on to another slide or page: waits, with no
    /// input, for the slide or page that holds it to be shown again and to stay still, for up to one cycle of the moving
    /// content once its cycle has closed, or up to 30 seconds before then. A target found on one slide of the model's screenshot is on the screen only while that slide is shown, so
    /// testing it when another slide is shown says nothing about it. Content that has stopped is not waited for. Returns the screen as last
    /// checked, the seconds waited and whether the target is back; seconds is null when there was nothing to wait for.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, double? Seconds, bool Back)> SlideBackAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot current, AndroidNodeBounds box, IReadOnlyList<Finding> targets,
        IProgress<string>? progress, CancellationToken token)
    {
        bool Away(AndroidInteractionSnapshot snapshot) =>
            viewport.PointProblem(snapshot, box, targets) == InvestigationViewport.NotReverified || PictureAway(viewport, snapshot, box, targets);
        if (!Away(current) || SlideUnder(viewport, box) is not { } slide ||
            _preview.Slides().FirstOrDefault(state => state.Item == slide.Index) is not { Lost: false, Paused: false } state)
        {
            return (current, null, false);
        }
        var now = _preview.Current.Frame?.ShownPhoneNanoseconds ?? 0;
        var area = viewport.Watch!.Items[slide.Index].Bounds;
        if (!state.InTransition && now - viewport.QuietSince(area, state.LastChange) > (long)(AndroidSlideShow.StopAfter(slide.Period) * 1e9))
        {
            return (current, null, false);
        }
        // The slides seen so far make a whole cycle only once a slide was shown again; until then more may follow.
        var cycle = slide.Period is { } period && state.ClosedAt is not null ?
            period * Math.Max(state.Kept, 2) + AndroidSlideTracker.MaximumSettle / 1e9 : AndroidSlideShow.EndWaitSeconds;
        var seconds = Math.Min(cycle, AndroidSlideShow.EndWaitSeconds);
        if (seconds < 1)
        {
            return (current, null, false);
        }
        progress?.Report($"Waiting up to {seconds:0} seconds for the slide or page that holds {TargetName(targets[0])} to be shown again. " +
            "Leave the phone untouched.");
        var from = now;
        var rounds = (int)Math.Ceiling(seconds / 0.25) + 4;
        for (var round = 0; round < rounds; round++)
        {
            await _watchWait(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            current = VerifyScope(viewport, current.Cursor, false, null, null)!;
            var shown = _preview.Current.Frame?.ShownPhoneNanoseconds ?? 0;
            var followed = _preview.Slides().FirstOrDefault(entry => entry.Item == slide.Index);
            if (!Away(current) && followed is { InTransition: false })
            {
                return (current, Math.Max(0, shown - from) / 1e9, true);
            }
            // Content seen still for as long as a stopped show is has stopped: it is not waited for any longer.
            if (followed is { InTransition: false } still && shown - viewport.QuietSince(area, still.LastChange) > (long)(AndroidSlideShow.StopAfter(slide.Period) * 1e9))
            {
                return (current, Math.Max(0, shown - from) / 1e9, false);
            }
            if (from > 0 && shown - from >= (long)(seconds * 1e9))
            {
                break;
            }
        }
        return (current, seconds, false);
    }

    /// <summary>
    /// True when no target at <paramref name="box"/> has an Android node, so only the picture shows it, the box is inside a
    /// followed slide show or pager, and the picture in the box no longer looks as it did in the model's screenshot: the
    /// slide the model saw the target on is not the one shown, so a test there would be a test of another slide.
    /// </summary>
    private bool PictureAway(InvestigationViewport viewport, AndroidInteractionSnapshot current, AndroidNodeBounds box,
        IReadOnlyList<Finding> targets) =>
        targets.Count > 0 && targets.All(target => target.Candidate.Item.NodeIndex is null) &&
        viewport.ProposalFrame is { } seen && current.Frame is { } now && SlideUnder(viewport, box) is not null &&
        PixelsChanged(seen, now, box);

    /// <summary>The reason a target only the picture shows was not tested, when the slide it is on was not shown again.</summary>
    private const string OtherSlide = "another slide was shown where the model saw it, and testing it there would say nothing about it";

    /// <summary>The sentence for a target's result after <see cref="SlideBackAsync"/> waited.</summary>
    private static string SlideBackNote(double seconds, bool back) => back ?
        $"The recorder waited {AndroidWindowAppearance.Seconds(seconds)}, with no input, for the slide or page that holds it to be " +
            "shown again before testing it (observation from the tree and the picture)." :
        $"The slide or page that holds it was not shown again in {AndroidWindowAppearance.Seconds(seconds)} of waiting with no input " +
            "(observation from the tree and the picture)";

    /// <summary>
    /// After a direct tap on a control whose label suggests it pauses moving content, waits twice the content's period
    /// plus 1 second, up to 12 seconds, to see whether the content moves again. When it does not, the control stopped
    /// it, and the recorder taps the same point again to start it moving again, checking that tap as it checks any other.
    /// Each followed item is checked once per investigation. The control is described from <paramref name="original"/>,
    /// the tree the model's proposals were matched against, since a node's index in a later tree may be another node's.
    /// </summary>
    private async Task<AndroidInteractionSnapshot> PauseCheckAsync(InvestigationViewport viewport, AndroidQuietWatch watch,
        HashSet<int> checkedItems, AndroidInteractionSnapshot phase, AndroidLiveTreeItems original, Finding pauseTarget, long tapped,
        AndroidInteractionPoint point, AndroidNodeBounds box, IProgress<string>? progress, CancellationToken token)
    {
        var moving = _preview.Slides().Where(state => !state.Continuous && !state.Lost && !state.Paused && !checkedItems.Contains(state.Item) &&
            (state.Changes.Count > 0 || AndroidQuietWatch.Period(watch.Items[state.Item].Times) is not null)).ToArray();
        if (moving.Length == 0)
        {
            return phase;
        }
        var name = TargetName(pauseTarget);
        var control = ControlOf(pauseTarget, original, box);
        var period = moving.Select(state => AndroidSlideShow.Period(state) ?? AndroidQuietWatch.Period(watch.Items[state.Item].Times) ?? 4).Max();
        var wait = Math.Min(2 * period + 1, 12);
        progress?.Report($"Checking whether {name} stopped the moving content ({wait:0.#} seconds). Leave the phone untouched.");
        var changedAt = new Dictionary<int, long>();
        // Only a slide change that starts after the tap counts: a transition already under way when the tap came, such as
        // a fade, may finish after it, and a change that leaves the same slide, such as a focus outline, is not one.
        var after = tapped + 300_000_000;
        bool Note()
        {
            foreach (var state in _preview.Slides().Where(state => moving.Any(entry => entry.Item == state.Item)))
            {
                var started = state.Changes.Where(change => change.TransitionStart > after).Select(change => (long?)change.TransitionStart)
                    .FirstOrDefault() ?? (state.PendingChange is { } pending && pending > after ? pending : null);
                if (started is { } at)
                {
                    changedAt.TryAdd(state.Item, at);
                }
            }
            return changedAt.Count == moving.Length;
        }
        await QuietAsync(viewport, phase.Cursor, wait, Note, token).ConfigureAwait(false);
        Note();
        var stopped = moving.Where(state => !changedAt.ContainsKey(state.Item)).Select(state => state.Item).ToArray();
        foreach (var state in moving)
        {
            checkedItems.Add(state.Item);
            if (changedAt.TryGetValue(state.Item, out var at))
            {
                watch.PauseChecks.Add(new(state.Item, name, tapped, wait, (at - tapped) / 1e9) { Control = control });
            }
        }
        if (stopped.Length == 0)
        {
            pauseTarget.Touch.Add("Its label suggests it pauses moving content; the moving content changed again after the tap, " +
                "so the tap did not stop it (observation from the picture).");
            return phase;
        }
        long? again = null, againClick = null;
        string? problem = null;
        var before = phase;
        var restart = new AndroidInputDecision(AndroidExplorerRecords.PuttingContentBack, "to start the moving content again",
            AndroidExplorerRules.SlideShowRestarted, Planned([pauseTarget], box));
        var reply = await SendAsync(before, point, AndroidInvestigationInput.Tap, restart, token).ConfigureAwait(false);
        if (reply.Status != "dispatched" || reply.Started <= 0)
        {
            problem = InputProblem(reply.Status).TrimEnd('.');
            if (UnsafeReply(reply))
            {
                Record();
                throw new InvestigationStop(InputProblem(reply.Status));
            }
        }
        else
        {
            again = reply.Started;
            _lastAction = $"the second direct tap at ({point.X}, {point.Y}), to start the moving content again";
            _activating = true;
            _taps.Add((reply.Started, name, point.X, point.Y));
            await _settle(token).ConfigureAwait(false);
            againClick = Events(before).FirstOrDefault(entry => entry.EventTypeName == "TYPE_VIEW_CLICKED" &&
                entry.ReceivedPhoneNanoseconds >= reply.Started)?.Index;
            if (LeftScreen(before, Capture()) is { } left)
            {
                Record();
                throw new InvestigationStop($"The second tap on {name}, sent to start the moving content again, left the screen: {left}.");
            }
            phase = await VerifyAsync(viewport, before.Cursor, token, afterTap: true, expectedClick: againClick,
                pictureBaseline: before.Frame, tappedBox: box).ConfigureAwait(false);
        }
        Record();
        pauseTarget.Touch.Add($"Its label suggests it pauses moving content, and the moving content did not change for " +
            $"{AndroidWindowAppearance.Seconds(wait)} after the tap (observation from the picture). " +
            (problem is null ? $"The recorder tapped it again at ({point.X}, {point.Y}) to start the content moving again" +
                (againClick is { } click ? $"; Android reported a click (event {click})." : "; no Android click was matched.") :
                $"The recorder did not tap it again: {problem}."));
        return phase;

        void Record()
        {
            foreach (var item in stopped)
            {
                watch.PauseChecks.Add(new(item, name, tapped, wait, null)
                {
                    Again = again, AgainClick = againClick, AgainProblem = problem, Control = control
                });
            }
        }
    }

    /// <summary>
    /// At the end of testing, waits up to 30 seconds with no input while a followed slide show could still close its
    /// cycle or show that it stopped.
    /// </summary>
    private async Task SlidesEndAsync(InvestigationViewport viewport, AndroidQuietWatch watch, AndroidInteractionSnapshot phase,
        IProgress<string>? progress, CancellationToken token)
    {
        bool Pending()
        {
            var now = _preview.Current.Frame?.ShownPhoneNanoseconds ?? 0;
            var input = _taps.Count > 0 ? _taps.Max(tap => tap.Time) : 0;
            return _preview.Slides().Any(state => !AndroidSlideShow.Finished(state, now, AndroidQuietWatch.Period(watch.Items[state.Item].Times), input));
        }
        var seconds = AndroidSlideShow.EndWaitSeconds;
        if (seconds < 1 || !Pending())
        {
            return;
        }
        progress?.Report($"Watching moving content for up to {seconds:0} more seconds, to count its slides. Leave the phone untouched.");
        _pass = "the wait for moving content";
        await QuietAsync(viewport, phase.Cursor, seconds, () => !Pending(), token).ConfigureAwait(false);
    }
}
