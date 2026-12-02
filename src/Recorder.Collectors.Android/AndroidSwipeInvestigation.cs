using Recorder.Contracts;
using NodeKey = Recorder.Collectors.Android.AndroidTalkBackExploration.NodeKey;

namespace Recorder.Collectors.Android;

public sealed partial class AndroidInteractionExploration
{
    private const int SwipeLimit = 24;
    /// <summary>The most times one swipe pass puts TalkBack's focus back on screen after moving content took it off.</summary>
    private const int FocusRecoveryLimit = 2;

    private async Task<AndroidInteractionSnapshot> InvestigateSwipesAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot phase, AndroidLiveTreeItems original, List<Finding> findings, bool proposalsOnly,
        Action<string> summary, Action completed, List<string> hidden, IProgress<string>? progress, CancellationToken token)
    {
        var before = await VerifyAsync(viewport, phase.Cursor, token).ConfigureAwait(false);
        if (!before.App.Window.AccessibilityFocused ||
            before.App.Items!.Nodes.Count(node => node.VisibleToUser && node.AccessibilityFocused) != 1)
        {
            summary("Unavailable. There was no single starting TalkBack focus in the app.");
            return before;
        }

        progress?.Report("Testing TalkBack reachability with right and left swipes. Leave the phone untouched.");
        var right = true;
        var starting = before.App.Items.Nodes.Single(node => node.VisibleToUser && node.AccessibilityFocused);
        var startKey = viewport.StopKey(starting, before.App.Items.Nodes);
        var seen = new HashSet<NodeKey> { startKey };
        // The stops of the current direction in the order they were first reached, and those a swipe may reach again
        // without ending the pass after TalkBack's focus was put back on an earlier stop.
        var order = new List<NodeKey> { startKey };
        var passing = new HashSet<NodeKey>();
        var recoveries = 0;
        var recovered = new List<string>();
        // The starting focus is reached by a swipe only when another swipe returns to it, so if the right sweep could
        // not move off it (it was the last stop), a final right sweep after the left one returns to it.
        var startReached = false;
        var returning = false;
        var matched = 0;
        var observed = 0;
        int hiddenStops = 0, hiddenRun = 0;
        string Hidden() => (hiddenStops == 0 ? "" : $" {hiddenStops} of them {(hiddenStops == 1 ? "was" : "were")} on content Android " +
            "reported as not visible on screen; see Reached but not shown on screen.") +
            string.Concat(recovered.Select(note => " " + note));
        bool Reached(NodeKey stop)
        {
            if (seen.Add(stop))
            {
                order.Add(stop);
                passing.Clear();
                return true;
            }
            return passing.Remove(stop);
        }
        for (var step = 1; step <= SwipeLimit; step++)
        {
            before = await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
            var useRight = right;
            if (step == 1 || step % 5 == 0)
            {
                progress?.Report($"TalkBack swipe: {step - 1} completed, {observed} verified focus stops. Leave the phone untouched.");
            }
            var reply = await SendSwipeAsync(before, useRight, token).ConfigureAwait(false);
            if (reply.Status != "dispatched" || reply.Started <= 0)
            {
                var problem = reply.Status == "talkback-unavailable" ?
                    "Android did not verify TalkBack and touch exploration for a navigation swipe." : InputProblem(reply.Status);
                summary($"{step - 1} completed swipes; {observed} focus stops observed. {problem}");
                if (UnsafeReply(reply))
                {
                    throw new InvestigationStop(problem + " Remaining input was not sent.");
                }
                return before;
            }
            _lastAction = $"TalkBack swipe {step} ({(useRight ? "right" : "left")})";
            summary($"{step} swipes completed; {observed} focus stops observed before interruption.");
            await _settle(token).ConfigureAwait(false);
            var after = await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
            var events = Events(before);
            var hit = VerifiedFocus(after, before, events, reply.Started, explore: true, allowHover: false,
                compareLayer: !proposalsOnly);
            var previous = before.App.Items!.Nodes.Where(node => node.VisibleToUser && node.AccessibilityFocused).Take(2).ToArray();
            if (hit is { } same && previous.Length == 1 && viewport.StopKey(same.Node, after.App.Items!.Nodes) == viewport.StopKey(previous[0], before.App.Items!.Nodes))
            {
                hit = null;
            }
            var moved = false;
            var hiddenHit = false;
            if (hit is { } focus)
            {
                observed++;
                var targets = FocusTargets(findings, original, focus.Node, proposalsOnly, viewport);
                if (targets.Count > 0)
                {
                    matched++;
                    foreach (var target in targets)
                    {
                        target.Swiped();
                        target.Swipe.Add($"{(proposalsOnly ? "Matched Android node reached" : "Reached")} " +
                            $"on swipe {step} ({(useRight ? "right" : "left")}); " +
                            $"accessibility focus (event {focus.Event}, tree {focus.Tree}).{MovedNote(focus.Moved)}");
                    }
                }
                var stop = viewport.StopKey(focus.Node, after.App.Items!.Nodes);
                moved = Reached(stop);
                startReached |= stop == startKey;
                hiddenRun = 0;
            }
            else if (HiddenFocus(after, before, events, reply.Started, explore: true, compareLayer: !proposalsOnly) is { } offScreen &&
                !(before.App.Items!.Nodes.Where(node => node.AccessibilityFocused).Take(2).ToArray() is [var was] &&
                    viewport.StopKey(was, before.App.Items!.Nodes) == viewport.StopKey(offScreen.Node, after.App.Items!.Nodes)))
            {
                // TalkBack's focus went to content not shown on screen, such as an off-screen page of a pager: a stop all
                // the same, so the swipes go on past it rather than ending as if the traversal had.
                observed++;
                hiddenHit = true;
                var key = viewport.StopKey(offScreen.Node, after.App.Items!.Nodes);
                var fresh = !seen.Contains(key);
                moved = Reached(key);
                if (fresh)
                {
                    hiddenStops++;
                    hidden.Add(HiddenStop($"Swipe {step} ({(useRight ? "right" : "left")})", offScreen.Node, offScreen.Event, offScreen.Tree));
                }
                if (++hiddenRun >= HiddenRunLimit)
                {
                    summary($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()} " +
                        $"{HiddenRunLimit} successive swipes went to content not shown on screen, so the pass ended there.");
                    completed();
                    return after;
                }
            }

            if (!moved && hit is null && !hiddenHit && recoveries < FocusRecoveryLimit && step < SwipeLimit && LostFocus(after) is { } lost)
            {
                // Moving content, such as a pager turning its page, carried TalkBack's focus off the screen and the swipe
                // found nothing to move to from there. Focus is put back on the latest stop still shown, by touch, and
                // the swipes go on in the same direction.
                recoveries++;
                var back = await RecoverFocusAsync(viewport, after, order, proposalsOnly, token).ConfigureAwait(false);
                var how = $"After swipe {step} ({(useRight ? "right" : "left")}), TalkBack's focus was " +
                    (lost.Node is { } gone ? $"on {AndroidTalkBackExploration.ItemLabel(gone)}, which Android reported as not visible on screen" :
                        "on no item of the app") +
                    $", and the swipe moved it nowhere: no focus event followed (observation from the events and tree " +
                    $"{after.App.Items!.SnapshotIndex}). Content that moves by itself took the focused item off the screen, so a " +
                    "swipe could not go on from it (inference).";
                if (back is { } got && got.Landed && got.Target is { } target)
                {
                    var key = viewport.StopKey(got.Node!, got.Current.App.Items!.Nodes);
                    var at = order.IndexOf(key);
                    passing = at < 0 ? [] : order.Skip(at + 1).ToHashSet();
                    recovered.Add($"{how} Explore by Touch at ({got.Point.X}, {got.Point.Y}) put the focus back on " +
                        $"{AndroidTalkBackExploration.ItemLabel(target)}, a stop already reached, and the swipes went on from " +
                        "there; that touch is not counted as reaching any item by swipe.");
                    summary($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()}");
                    before = got.Current;
                    continue;
                }
                recovered.Add(back is { } miss && miss.Target is { } missed ?
                    $"{how} Explore by Touch at ({miss.Point.X}, {miss.Point.Y}) on {AndroidTalkBackExploration.ItemLabel(missed)}, a " +
                        "stop already reached, did not verifiably put the focus there, so the pass ended." :
                    $"{how} No stop already reached was shown on screen to put the focus back on, so the pass ended.");
                summary($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()}");
                completed();
                return back?.Current ?? after;
            }

            summary($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()}" +
                (step == SwipeLimit ? $" Stopped at the {SwipeLimit}-swipe limit." : ""));
            if (returning && (startReached || !moved))
            {
                summary($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()} " +
                    (startReached ? "The left swipes ended without reaching the starting TalkBack focus, so right swipes " +
                        "returned to it." : "The left swipes ended without reaching the starting TalkBack focus, and right " +
                        "swipes did not return to it. This is not proof of a traversal boundary."));
                completed();
                return after;
            }
            if (!moved && !right && !startReached && observed > 0)
            {
                right = returning = true;
                seen = [];
                order = [];
                passing = [];
                if (after.App.Items!.Nodes.Where(node => node.AccessibilityFocused).Take(2).ToArray()
                    is [var last])
                {
                    Reached(viewport.StopKey(last, after.App.Items!.Nodes));
                }
            }
            else if (!moved)
            {
                if (!right)
                {
                    summary($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()} " +
                        "No new verified stop on the last left swipe. This is not proof of a traversal boundary.");
                    completed();
                    return after;
                }
                right = false;
                seen = [];
                order = [];
                passing = [];
                var focused = after.App.Items!.Nodes.Where(node => node.AccessibilityFocused).Take(2).ToArray();
                if (focused.Length == 1)
                {
                    Reached(viewport.StopKey(focused[0], after.App.Items!.Nodes));
                }
                else
                {
                    summary($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()} " +
                        "No single current TalkBack focus was available for left swipes.");
                    completed();
                    return after;
                }
            }
            before = after;
        }
        completed();
        return before;
    }

    /// <summary>
    /// TalkBack's focus in <paramref name="current"/> when no item of the app shown on screen has it: on one item Android
    /// reports as not visible, or on none. Null while a shown item has it.
    /// </summary>
    private static (AndroidTreeNode? Node, bool None)? LostFocus(AndroidInteractionSnapshot current)
    {
        var focused = current.App.Items?.Nodes.Where(node => node.AccessibilityFocused).Take(2).ToArray() ?? [];
        return focused switch
        {
            [] => (null, true),
            [var only] when !only.VisibleToUser => (only, false),
            _ => null
        };
    }

    /// <summary>
    /// Puts TalkBack's focus back on the latest stop of <paramref name="order"/> shown on screen in
    /// <paramref name="current"/>, by Explore by Touch at its centre, preferring stops outside the areas the quiet watch
    /// saw changing by themselves. <c>Landed</c> is true when a focus event and the next tree show it there. Null when no
    /// such stop could be touched.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, AndroidTreeNode? Target, AndroidTreeNode? Node, AndroidInteractionPoint Point, bool Landed)?>
        RecoverFocusAsync(InvestigationViewport viewport, AndroidInteractionSnapshot current, IReadOnlyList<NodeKey> order,
            bool proposalsOnly, CancellationToken token)
    {
        var nodes = current.App.Items!.Nodes;
        var shown = Enumerable.Range(0, order.Count).Reverse().Select(index => order[index])
            .Select(key => nodes.Where(node => node.VisibleToUser && viewport.StopKey(node, nodes) == key).Take(2).ToArray())
            .Where(found => found.Length == 1).Select(found => found[0])
            .Where(node => TryPoint(current, node.Bounds, out _)).ToArray();
        var target = shown.FirstOrDefault(node => !viewport.WatchedAreas.Any(area =>
                AndroidInteractionInventory.Intersection(area, node.Bounds) is not null)) ?? shown.FirstOrDefault();
        if (target is null || !TryPoint(current, target.Bounds, out var point))
        {
            return null;
        }
        var key = viewport.StopKey(target, nodes);
        var reply = await SendAsync(current, point, AndroidInvestigationInput.Explore, token).ConfigureAwait(false);
        if (reply.Status != "dispatched" || reply.Started <= 0)
        {
            if (UnsafeReply(reply))
            {
                throw new InvestigationStop(InputProblem(reply.Status) + " Remaining input was not sent.");
            }
            return (current, target, null, point, false);
        }
        _lastAction = $"Explore by Touch at ({point.X}, {point.Y}) to put TalkBack's focus back on screen";
        await _settle(token).ConfigureAwait(false);
        var landed = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
        var events = Events(current);
        var focus = ExploreGesture(events, reply.Started, current.App.Window.Id) ?
            VerifiedFocus(landed, current, events, reply.Started, explore: true, compareLayer: !proposalsOnly) : null;
        return focus is { } hit && viewport.StopKey(hit.Node, landed.App.Items!.Nodes) == key ?
            (landed, target, hit.Node, point, true) : (landed, target, null, point, false);
    }

    /// <summary>The most targets checked again by <see cref="SwipeToShownAsync"/> after one swipe pass.</summary>
    private const int SwipeAgainLimit = 3;

    /// <summary>
    /// After a swipe pass that ran to its end, each matched target the swipes did not reach that is inside a followed
    /// slide show or pager is checked once more, as its slide or page may not have been shown when the swipes went by.
    /// The recorder waits for its slide or page, with no input, puts TalkBack's focus on it by Explore by Touch, swipes
    /// left once and then right once: the target is reached by swipe when the right swipe brings the focus back to it
    /// from the item before it. The touch and the left swipe credit nothing. Returns a sentence for the pass summary.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, string? Summary)> SwipeToShownAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot current, IReadOnlyList<Finding> rows, long begunAt, IProgress<string>? progress, CancellationToken token)
    {
        var due = rows.Where(row => !row.SwipeReached && row.Candidate.Item.NodeIndex is not null && row.Candidate.Item.Boxes.Count > 0 &&
            SlideUnder(viewport, row.Candidate.Item.Boxes[0]) is not null).Take(SwipeAgainLimit).ToArray();
        if (due.Length == 0)
        {
            return (current, null);
        }
        var reached = 0;
        foreach (var row in due)
        {
            current = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
            var (back, seconds, _) = await SlideBackAsync(viewport, current, row.Candidate.Item.Boxes[0], [row], begunAt, progress, token)
                .ConfigureAwait(false);
            current = await VerifyAsync(viewport, back.Cursor, token).ConfigureAwait(false);
            var waited = seconds is { } wait ? $"the recorder waited {wait:0.0} s, with no input, for the slide or page that holds it" : null;
            if (viewport.Shown(row) is not { } shown)
            {
                row.Swipe.Add("Checked again by swipe after the pass: " + (waited is null ? "it was not shown on screen" :
                    $"{waited}, and it was not shown again") + ", so it was not swiped to (observation from the tree).");
                continue;
            }
            var key = viewport.StopKey(shown, current.App.Items!.Nodes);
            var touched = await RecoverFocusAsync(viewport, current, [key], true, token).ConfigureAwait(false);
            var how = "Checked again by swipe after the pass: " + (waited is null ? "" : waited + "; ");
            if (touched is not { Landed: true, Point: var point } landed)
            {
                current = touched?.Current ?? current;
                row.Swipe.Add(how + "Explore by Touch on it did not verifiably put TalkBack's focus there, so it was not swiped to " +
                    "(observation from the events and tree).");
                continue;
            }
            how += $"Explore by Touch at ({point.X}, {point.Y}) put TalkBack's focus on it";
            var left = await SwipeOnceAsync(viewport, landed.Current, false, "to the item before it", token).ConfigureAwait(false);
            current = left.Current;
            if (left.Hit is not { } from || viewport.StopKey(from.Node, current.App.Items!.Nodes) == key)
            {
                row.Swipe.Add(how + ", and a swipe left moved the focus to no other item, so it was not swiped to (observation " +
                    "from the events and tree).");
                continue;
            }
            how += $" and a swipe left moved it to {AndroidTalkBackExploration.ItemLabel(from.Node)} (event {from.Event})";
            var right = await SwipeOnceAsync(viewport, current, true, "back to it", token).ConfigureAwait(false);
            current = right.Current;
            if (right.Hit is { } to && viewport.StopKey(to.Node, current.App.Items!.Nodes) == key)
            {
                reached++;
                row.Swiped();
                row.Swipe.Add($"Matched Android node reached by a swipe right from {AndroidTalkBackExploration.ItemLabel(from.Node)}; " +
                    $"accessibility focus (event {to.Event}, tree {to.Tree}). {how}; that touch and the left swipe are not counted as " +
                    "reaching it (observation from the events and trees).");
                continue;
            }
            row.Swipe.Add(how + ", and the swipe right from there moved the focus " + (right.Hit is { } other ?
                $"to {AndroidTalkBackExploration.ItemLabel(other.Node)} (event {other.Event}), not to it" : "nowhere verifiable") +
                " (observation from the events and trees).");
        }
        return (current, $"After the pass, {due.Length} {(due.Length == 1 ? "target" : "targets")} on a slide or page the swipes did not " +
            $"reach {(due.Length == 1 ? "was" : "were")} checked again once shown: {reached} reached by swipe; see each target's details.");
    }

    /// <summary>One TalkBack swipe and the new TalkBack focus it verifiably moved to, if any.</summary>
    private async Task<(AndroidInteractionSnapshot Current, (AndroidTreeNode Node, long Event, long Tree, FocusMatch Moved)? Hit)>
        SwipeOnceAsync(InvestigationViewport viewport, AndroidInteractionSnapshot current, bool right, string purpose, CancellationToken token)
    {
        var before = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
        var reply = await SendSwipeAsync(before, right, token).ConfigureAwait(false);
        if (reply.Status != "dispatched" || reply.Started <= 0)
        {
            if (UnsafeReply(reply))
            {
                throw new InvestigationStop(InputProblem(reply.Status) + " Remaining input was not sent.");
            }
            return (before, null);
        }
        _lastAction = $"TalkBack swipe {(right ? "right" : "left")} {purpose}";
        await _settle(token).ConfigureAwait(false);
        var after = await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
        var hit = VerifiedFocus(after, before, Events(before), reply.Started, explore: true, allowHover: false, compareLayer: false);
        var previous = before.App.Items!.Nodes.Where(node => node.VisibleToUser && node.AccessibilityFocused).Take(2).ToArray();
        return hit is { } same && previous.Length == 1 &&
            viewport.StopKey(same.Node, after.App.Items!.Nodes) == viewport.StopKey(previous[0], before.App.Items!.Nodes) ?
            (after, null) : (after, hit);
    }

    private async Task<CompanionNavigationReply> SendSwipeAsync(AndroidInteractionSnapshot start, bool right, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            var physical = _input();
            if (!_ready() || physical.Version != start.Input.Version || physical.TouchDown)
            {
                throw new InvestigationStop("Live monitoring or sole control of the phone was lost before sending a swipe.");
            }
            token.ThrowIfCancellationRequested();
            var reply = await _investigationSwipe!(right, start.Scope, timeout.Token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return reply;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InvestigationStop("The swipe timed out and might have delivered input. No further input was requested.");
        }
    }
}
