using Recorder.Contracts;
using NodeKey = Recorder.Collectors.Android.AndroidTalkBackExploration.NodeKey;

namespace Recorder.Collectors.Android;

/// <summary>
/// The checks after the swipe and Tab passes for targets outside a mapped list that keeps loading more, or whose content
/// repeats, when the pass ended in that list: the pass ends at the first item past the mapped part, so a target after the
/// list in the pass's order is never reached by it. TalkBack can put its focus on such a target by Explore by Touch, so
/// each one shown on screen is checked as a target on a slide is: Explore by Touch on it, a swipe left to the stop before
/// it, and a swipe right back, which alone can credit it. Where Android's own focus search moves input focus, Shift+Tab
/// from the first stop goes round to the last (FocusFinder's previous focusable), so with the list back at the start,
/// Shift+Tab keys are sent to go back through the Tab order and, where it goes round, on through what comes after the list,
/// which a target that can take input focus is checked by. A view can handle the key itself, as a ListView does by moving
/// its selection, so going round is not assumed: it is judged from the stops the keys reach, each of which is reported.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private async Task<(AndroidInteractionSnapshot Current, string? Summary)> SwipeAfterListAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot current, IReadOnlyList<Finding> rows, IProgress<string>? progress, CancellationToken token)
    {
        var due = rows.Where(row => !row.SwipeReached && row.Candidate.Item.Boxes.Count > 0 && viewport.OutsideList(row)).ToArray();
        if (due.Length == 0)
        {
            return (current, null);
        }
        var opening = $"Checked after the pass, as the right swipes ended in {viewport.ListGoesOn} before reaching it: ";
        var gap = $"the right swipes ended in {viewport.ListGoesOn} before reaching it, and it was not shown on screen after the " +
            "pass to be checked";
        int reached = 0, unshown = 0;
        foreach (var row in due)
        {
            current = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
            if (viewport.Shown(row) is null)
            {
                row.SwipeUntested(gap);
                unshown++;
                continue;
            }
            progress?.Report($"Checking {TargetName(row)} by swipe after the pass. Leave the phone untouched.");
            var check = await SwipeCheckAsync(viewport, current, row, opening, AndroidExplorerRules.SwipeAfterList,
                "to reach content after the list", token).ConfigureAwait(false);
            current = check.Current;
            row.Swipe.Add(check.Line);
            if (check.Reached)
            {
                reached++;
                row.Swiped();
            }
        }
        var checkedCount = due.Length - unshown;
        const string How = "checked after the pass by Explore by Touch, a swipe left and a swipe right back";
        if (due.Length == 1)
        {
            return (current, "The one target outside the list that the swipes did not reach was " + (checkedCount == 1 ?
                $"{How}, and {(reached == 1 ? "was" : "was not")} reached by that swipe right" :
                "not shown on screen to be checked, so it was not tested by swipe") + "; see its details.");
        }
        var parts = new List<string>();
        if (checkedCount > 0)
        {
            parts.Add($"{checkedCount} {(checkedCount == 1 ? "was" : "were")} {How}, of which {reached} " +
                $"{(reached == 1 ? "was" : "were")} reached by that swipe right");
        }
        if (unshown > 0)
        {
            parts.Add($"{unshown} {(unshown == 1 ? "was" : "were")} not shown on screen to be checked, so not tested by swipe");
        }
        return (current, $"Of the {due.Length} targets outside the list that the swipes did not reach, {string.Join(", and ", parts)}; " +
            "see each target's details.");
    }

    /// <summary>
    /// For the Tab pass that ended in the list: each target outside it that the keys did not reach and that Android
    /// reports can take input focus is checked by Shift+Tab keys sent with the list back at its start. Where Android puts
    /// input focus as the keys begin, and whether they go round from the start of the Tab order to its end, are not
    /// assumed: both are judged from the keys' stops, each of which the summary lists. The keys end when they come back
    /// to the stops the Tab pass reached, or into the list, after going round, where the sweep is complete; when two keys
    /// in a row each leave input focus where it was before them, as a list that takes focus and hands it back to its first
    /// item does, so Shift+Tab cannot go back past that stop; when every target checked is reached; or, with the sweep not
    /// complete, when they move input focus forwards, as Tab does, reach an item of the list the pass did not, come back to
    /// a stop they reached already, or two keys in a row give no stop. A target the keys did not reach in a complete
    /// sweep, or before they were held at one stop, is not reached; otherwise it is not tested by Tab, with the reason.
    /// Returns a sentence for the pass summary, or null when there are none.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, string? Summary)> TabAfterListAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot current, List<Finding> rows, AndroidLiveTreeItems original, IReadOnlyList<NodeKey> order,
        IAndroidExplorerInputs modes, bool proposalsOnly, IProgress<string>? progress, CancellationToken token)
    {
        var shiftTab = Decide(AndroidExplorerRecords.TestingByTab, AndroidExplorerRules.TabShiftAfterEndless,
            "to reach content after the list");
        var due = rows.Where(row => !row.TabReached && viewport.OutsideList(row) && viewport.Original(row) is { Focusable: true })
            .ToArray();
        if (due.Length == 0)
        {
            return (current, null);
        }
        var gap = $"the Tab keys ended in {viewport.ListGoesOn} before reaching it";
        const string Sweep = "Shift+Tab keys sent with the list back at its start, to go back through the Tab order";
        var opening = $"The {(due.Length == 1 ? "one target" : $"{due.Length} targets")} outside the list that Android reports can " +
            $"take input focus, and that the keys did not reach, {(due.Length == 1 ? "was" : "were")} ";
        if (await modes.ShiftTabUnsupportedAsync(token).ConfigureAwait(false) is { } unsupported)
        {
            foreach (var row in due)
            {
                row.TabUntested($"{gap}, and {unsupported}");
            }
            return (current, opening + $"not tested by Tab, as {unsupported}; see each target's details.");
        }
        // With the list back at its start, keys going back from the first stops go round to the end of the Tab order, not
        // through items past the mapped part.
        current = await ListBackAsync(viewport, current, "the Shift+Tab check", token).ConfigureAwait(false);
        progress?.Report("Checking targets after the list by Shift+Tab. Leave the phone untouched.");
        var forward = order.ToList();
        var stops = new HashSet<NodeKey>();
        // What each key did, for the summary, as the keys' stops are the evidence for whether they went round.
        var steps = new List<string>();
        int keys = 0, unverified = 0, stayed = 0;
        bool wrapped = false, complete = false;
        int? last = null;
        string? ended = null, held = null;
        while (ended is null)
        {
            if (due.All(row => row.TabReached))
            {
                ended = "every target checked was reached";
                break;
            }
            if (await ShiftTabKeyAsync(viewport, current, modes, $"Shift+Tab {keys + 1}", shiftTab, token).ConfigureAwait(false) is not { } sent)
            {
                ended = $"Shift+Tab {keys + 1} could not be sent";
                break;
            }
            keys++;
            current = sent.After;
            var nodes = current.App.Items!.Nodes;
            var events = Events(sent.Before);
            if (Stayed(viewport, sent.Before, current, !proposalsOnly) is { } kept)
            {
                // Input focus is where it was before the key: the key did not move it back, whatever focus events came
                // between, such as a list taking focus and handing it straight back to its first item.
                var keptLabel = AndroidTalkBackExploration.StopLabel(kept, nodes);
                var moves = events.Where(entry => Timed(entry, sent.Started) && entry.WindowId == sent.Before.App.Window.Id &&
                    entry.EventTypeName == InputFocus && entry.Source is not null).ToArray();
                steps.Add($"Shift+Tab {keys} left input focus on {keptLabel}, where it was before the key (tree " +
                    $"{current.App.Items.SnapshotIndex})" + (moves.Length == 0 ? "" : ", after Android's input-focus events on " +
                        string.Join(" and ", moves.Select(entry => $"{AndroidTalkBackExploration.EventLabel(entry.Source!, nodes)} (event {entry.Index})"))));
                unverified = 0;
                if (++stayed == 2)
                {
                    // Held only once a key has given a stop: keys that never gave one may not have reached Android's focus
                    // handling at all, which says nothing of the app.
                    held = stops.Count > 0 ? keptLabel : null;
                    ended = $"Shift+Tab {keys - 1} and Shift+Tab {keys} each left input focus on {keptLabel}, where it was before them, " +
                        (held is not null ? "so the keys could not go back past it" :
                            "and no key had yet given a stop, so whether the keys were acted on is not known");
                }
                continue;
            }
            stayed = 0;
            (AndroidTreeNode Node, long Event, long Tree, bool Selection)? stop =
                VerifiedFocus(current, sent.Before, events, sent.Started, explore: false, compareLayer: !proposalsOnly) is { } hit ?
                    (hit.Node, hit.Event, hit.Tree, false) :
                VerifiedSelection(current, sent.Before, events, sent.Started, compareLayer: !proposalsOnly) is { } chosen ?
                    (chosen.Node, chosen.Event, chosen.Tree, true) : null;
            if (stop is not { } at)
            {
                steps.Add($"Shift+Tab {keys} established no input-focus or list-selection stop (tree {current.App.Items.SnapshotIndex})");
                if (++unverified == 2)
                {
                    ended = "two successive keys did not establish a new input-focus or list-selection stop";
                }
                continue;
            }
            unverified = 0;
            var key = viewport.StopKey(at.Node, nodes);
            var label = AndroidTalkBackExploration.StopLabel(at.Node, nodes);
            steps.Add($"Shift+Tab {keys} {(at.Selection ? "selected" : "moved input focus to")} {label} (event {at.Event}, tree {at.Tree})");
            if (!stops.Add(key))
            {
                complete = wrapped;
                ended = $"Shift+Tab {keys} went back to {label}, a stop these keys had reached already";
                break;
            }
            var heldBy = new HashSet<Finding>();
            foreach (var target in FocusTargets(rows, original, at.Node, proposalsOnly, viewport, nodes, heldBy)
                .Where(row => due.Contains(row) && !row.TabReached))
            {
                target.Tabbed();
                target.Tab.Add($"Checked after the pass, as {gap}: {(proposalsOnly ? "the matched Android node was reached" : "reached")} " +
                    $"on Shift+Tab {keys}, one of the {Sweep}; " +
                    (at.Selection ? $"selected in the list that had input focus (event {at.Event}, tree {at.Tree})." :
                        $"input focus (event {at.Event}, tree {at.Tree}).") + HeldNote(heldBy.Contains(target), at.Node));
            }
            var inList = viewport.InMappedList(at.Node, nodes);
            var index = forward.IndexOf(key);
            if (index < 0)
            {
                if (!inList)
                {
                    // A stop the Tab pass never reached, outside the list: the keys went round to what comes after it.
                    wrapped = true;
                    continue;
                }
                complete = wrapped;
                ended = wrapped ? $"Shift+Tab {keys} went back into the list, to {label}" :
                    $"Shift+Tab {keys} moved input focus to {label}, an item of the list the Tab pass had not reached, so the keys were " +
                        "going through the list, not round the Tab order";
                break;
            }
            if (wrapped || last is { } jumped && index > jumped + 1)
            {
                complete = true;
                ended = $"Shift+Tab {keys} went back to {label}, a stop the Tab pass had reached" + (inList ? ", in the list" : "");
                break;
            }
            if (last is { } before && index == before + 1)
            {
                ended = $"Shift+Tab {keys} moved input focus forwards, to {label}, the stop after the one before it in the order the " +
                    "Tab pass found, as Tab does";
                break;
            }
            last = index;
        }
        var reached = due.Count(row => row.TabReached);
        foreach (var row in due.Where(row => !row.TabReached))
        {
            if (held is not null)
            {
                row.Tab.Add($"Checked after the pass, as {gap}: the {Sweep}, did not reach it before {ended} (observation from the trees). " +
                    "With the Tab keys going on through the list and Shift+Tab held there, keys from the list reached it in neither " +
                    "direction, so it may not be reachable by keyboard (inference from the keys' stops).");
            }
            else if (complete)
            {
                row.Tab.Add($"Checked after the pass, as {gap}: the {Sweep}, went round, from the start of the Tab order to its end " +
                    $"(inference from the keys' stops), and on until {ended}, without reaching it, so it is in neither part of the Tab " +
                    "order outside the list (inference from the keys' stops).");
            }
            else
            {
                row.TabUntested($"{gap}, and the {Sweep}, did not reach it before {ended}");
            }
        }
        var missed = due.Length - reached;
        var outcome = missed == 0 ? "" : held is not null ?
            $", and {missed} not reached, as Shift+Tab could not go back past {held}" : complete ?
            $", and {missed} not reached, as the keys went round all of the Tab order outside the list (inference from the keys' stops)" :
            $", and {missed} not tested by Tab, as the keys ended before going round all of the Tab order outside the list";
        return (current, opening + "checked after the pass by " +
            $"{(keys == 1 ? "1 Shift+Tab key" : $"{keys} Shift+Tab keys")} sent with the list back at its start, to go back through " +
            "the Tab order. Where Android's own focus search moves input focus, Shift+Tab from the first stop goes round to the last " +
            "(from Android's source), but a view can handle the key itself, as a list does by moving its selection, so whether the " +
            $"keys went round is judged from their stops: {string.Join("; ", steps)} (observation from the events and trees). " +
            $"The keys ended when {ended}: {reached} reached{outcome}; see each target's details.");
    }

    /// <summary>
    /// The node with input focus after a key when it is the one that had it before the key, in the same window, as the
    /// trees read before and after show; null when focus moved, or either tree shows no single focused node of the app.
    /// </summary>
    private static AndroidTreeNode? Stayed(InvestigationViewport viewport, AndroidInteractionSnapshot before,
        AndroidInteractionSnapshot after, bool compareLayer)
    {
        if (after.App.Items is not { } items || items.SnapshotIndex <= before.App.Items!.SnapshotIndex ||
            !SameWindow(before, after.App, compareLayer) || InputFocused(before) is not { } was || InputFocused(after) is not { } now)
        {
            return null;
        }
        return viewport.StopKey(was, before.App.Items.Nodes) == viewport.StopKey(now, items.Nodes) ? now : null;
    }

    private static AndroidTreeNode? InputFocused(AndroidInteractionSnapshot snapshot) =>
        snapshot.App.Window.Focused && snapshot.App.Items?.Nodes.Where(node => node.Focused).Take(2).ToArray() is [var only] &&
        only.PackageName == snapshot.PackageName && only.VisibleToUser ? only : null;

    /// <summary>One Shift+Tab key, sent as the Tab pass sends Tab, and the screen read after it; null when it could not be sent.</summary>
    private async Task<(AndroidInteractionSnapshot After, AndroidInteractionSnapshot Before, long Started)?> ShiftTabKeyAsync(
        InvestigationViewport viewport, AndroidInteractionSnapshot current, IAndroidExplorerInputs modes, string action,
        AndroidInputDecision decision, CancellationToken token)
    {
        var before = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
        if (!TryPoint(before, before.App.Window.Bounds, out var point, checkOverlay: false))
        {
            return null;
        }
        var reply = await TabReadyAsync(before, point, token).ConfigureAwait(false);
        if (reply.Status != "ready" || reply.Started <= 0)
        {
            if (UnsafeReply(reply))
            {
                throw new InvestigationStop(InputProblem(reply.Status));
            }
            return null;
        }
        before = await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
        _lastAction = action;
        _lastWay = (action, -1);
        var problem = await modes.ShiftTabAsync(decision, CancellationToken.None).ConfigureAwait(false);
        Sent();
        token.ThrowIfCancellationRequested();
        if (problem is not null)
        {
            throw new InvestigationStop(problem + " No further input was sent.");
        }
        await _settle(token).ConfigureAwait(false);
        return (await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false), before, reply.Started);
    }
}
