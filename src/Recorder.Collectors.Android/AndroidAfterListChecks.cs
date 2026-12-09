using Recorder.Contracts;
using NodeKey = Recorder.Collectors.Android.AndroidTalkBackExploration.NodeKey;

namespace Recorder.Collectors.Android;

/// <summary>
/// The checks after the swipe and Tab passes for targets outside a mapped list that keeps loading more, or whose content
/// repeats, when the pass ended in that list: the pass ends at the first item past the mapped part, so a target after the
/// list in the pass's order is never reached by it. TalkBack can put its focus on such a target by Explore by Touch, so
/// each one shown on screen is checked as a target on a slide is: Explore by Touch on it, a swipe left to the stop before
/// it, and a swipe right back, which alone can credit it. Android's focus order goes round: Shift+Tab from its first stop
/// goes to its last (FocusFinder's previous focusable), so with the list back at the start, Shift+Tab keys go back through
/// the Tab order, round from its start to its end, and on through what comes after the list, which a target that can take
/// input focus is checked by.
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
            var check = await SwipeCheckAsync(viewport, current, row, opening, token).ConfigureAwait(false);
            current = check.Current;
            row.Swipe.Add(check.Line);
            if (check.Reached)
            {
                reached++;
                row.Swiped();
            }
        }
        var checkedCount = due.Length - unshown;
        var parts = new List<string>();
        if (checkedCount > 0)
        {
            parts.Add($"{checkedCount} checked after the pass by Explore by Touch, a swipe left and a swipe right back, of which {reached} " +
                $"{(reached == 1 ? "was" : "were")} reached by that swipe right");
        }
        if (unshown > 0)
        {
            parts.Add($"{unshown} not shown on screen to be checked, so not tested by swipe");
        }
        return (current, $"Of the {(due.Length == 1 ? "one target" : $"{due.Length} targets")} outside the list that the swipes did " +
            $"not reach, {string.Join(", and ", parts)}; see each target's details.");
    }

    /// <summary>
    /// For the Tab pass that ended in the list: each target outside it that the keys did not reach and that Android
    /// reports can take input focus is checked by Shift+Tab keys sent with the list back at its start. Where Android puts
    /// input focus as the keys begin is not assumed: the keys go back through the Tab order, round from its start to its
    /// end, and back through what comes after the list. They end
    /// when they come back to the stops the Tab pass reached, or into the list, where the sweep is complete; when every
    /// target checked is reached; or, with the sweep not complete, when they move input focus forwards, as Tab does, reach
    /// an item of the list the pass did not, come back to a stop they reached already, or two keys in a row give no stop.
    /// A target the keys did not reach in a complete sweep is not reached; otherwise it is not tested by Tab, with the
    /// reason. Returns a sentence for the pass summary, or null when there are none.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, string? Summary)> TabAfterListAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot current, List<Finding> rows, AndroidLiveTreeItems original, IReadOnlyList<NodeKey> order,
        IAndroidInvestigationModes modes, bool proposalsOnly, IProgress<string>? progress, CancellationToken token)
    {
        var due = rows.Where(row => !row.TabReached && viewport.OutsideList(row) && viewport.Original(row) is { Focusable: true })
            .ToArray();
        if (due.Length == 0)
        {
            return (current, null);
        }
        var gap = $"the Tab keys ended in {viewport.ListGoesOn} before reaching it";
        const string Sweep = "Shift+Tab keys sent with the list back at its start, which go back through the Tab order and round from its " +
            "start to its end";
        var opening = $"Of the {(due.Length == 1 ? "one target" : $"{due.Length} targets")} outside the list that Android reports can " +
            "take input focus and the keys did not reach, ";
        if (await modes.ShiftTabUnsupportedAsync(token).ConfigureAwait(false) is { } unsupported)
        {
            foreach (var row in due)
            {
                row.TabUntested($"{gap}, and {unsupported}");
            }
            return (current, opening + $"{(due.Length == 1 ? "it was" : "they were")} not tested by Tab, as {unsupported}; see each " +
                "target's details.");
        }
        // With the list back at its start, keys going back from the first stops go round to the end of the Tab order, not
        // through items past the mapped part.
        current = await ListBackAsync(viewport, current, "the Shift+Tab check", token).ConfigureAwait(false);
        progress?.Report("Checking targets after the list by Shift+Tab. Leave the phone untouched.");
        var forward = order.ToList();
        var stops = new HashSet<NodeKey>();
        int keys = 0, unverified = 0;
        bool wrapped = false, complete = false;
        int? last = null;
        string? ended = null;
        while (ended is null)
        {
            if (due.All(row => row.TabReached))
            {
                ended = "every target checked was reached";
                break;
            }
            if (await ShiftTabKeyAsync(viewport, current, modes, $"Shift+Tab {keys + 1}", token).ConfigureAwait(false) is not { } sent)
            {
                ended = $"Shift+Tab {keys + 1} could not be sent";
                break;
            }
            keys++;
            current = sent.After;
            var nodes = current.App.Items!.Nodes;
            var events = Events(sent.Before);
            (AndroidTreeNode Node, long Event, long Tree, bool Selection)? stop =
                VerifiedFocus(current, sent.Before, events, sent.Started, explore: false, compareLayer: !proposalsOnly) is { } hit ?
                    (hit.Node, hit.Event, hit.Tree, false) :
                VerifiedSelection(current, sent.Before, events, sent.Started, compareLayer: !proposalsOnly) is { } chosen ?
                    (chosen.Node, chosen.Event, chosen.Tree, true) : null;
            if (stop is not { } at)
            {
                if (++unverified == 2)
                {
                    ended = "two successive keys did not establish a new input-focus or list-selection stop";
                }
                continue;
            }
            unverified = 0;
            var key = viewport.StopKey(at.Node, nodes);
            var label = AndroidTalkBackExploration.ItemLabel(at.Node);
            if (!stops.Add(key))
            {
                complete = wrapped;
                ended = $"Shift+Tab {keys} went back to {label}, a stop these keys had reached already";
                break;
            }
            foreach (var target in FocusTargets(rows, original, at.Node, proposalsOnly, viewport, nodes)
                .Where(row => due.Contains(row) && !row.TabReached))
            {
                target.Tabbed();
                target.Tab.Add($"Checked after the pass, as {gap}: {(proposalsOnly ? "the matched Android node was reached" : "reached")} " +
                    $"on Shift+Tab {keys}, one of the {Sweep}; " +
                    (at.Selection ? $"selected in the list that had input focus (event {at.Event}, tree {at.Tree})." :
                        $"input focus (event {at.Event}, tree {at.Tree})."));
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
            if (complete)
            {
                row.Tab.Add($"Checked after the pass, as {gap}: the {Sweep}, went round and on until {ended}, without reaching it, so " +
                    "it is in neither part of the Tab order outside the list (inference from the keys' stops).");
            }
            else
            {
                row.TabUntested($"{gap}, and the {Sweep}, did not reach it before {ended}");
            }
        }
        var missed = due.Length - reached;
        var outcome = missed == 0 ? "" : complete ?
            $", and {missed} not reached, as the keys went round all of the Tab order outside the list" :
            $", and {missed} not tested by Tab, as the keys ended before going round all of the Tab order outside the list";
        return (current, opening + $"{(due.Length == 1 ? "it was" : "all were")} checked after the pass by " +
            $"{(keys == 1 ? "1 Shift+Tab key" : $"{keys} Shift+Tab keys")} sent with the list back at its start, which go back " +
            $"through the Tab order and round from its start to its end, and the keys ended when {ended}: {reached} reached{outcome}; " +
            "see each target's details.");
    }

    /// <summary>One Shift+Tab key, sent as the Tab pass sends Tab, and the screen read after it; null when it could not be sent.</summary>
    private async Task<(AndroidInteractionSnapshot After, AndroidInteractionSnapshot Before, long Started)?> ShiftTabKeyAsync(
        InvestigationViewport viewport, AndroidInteractionSnapshot current, IAndroidInvestigationModes modes, string action,
        CancellationToken token)
    {
        var before = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
        if (!TryPoint(before, before.App.Window.Bounds, out var point, checkOverlay: false))
        {
            return null;
        }
        var reply = await SendAsync(before, point, AndroidInvestigationInput.Tab, token).ConfigureAwait(false);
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
        var problem = await modes.ShiftTabAsync(CancellationToken.None).ConfigureAwait(false);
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
