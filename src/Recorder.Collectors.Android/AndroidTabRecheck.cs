using Recorder.Contracts;
using NodeKey = Recorder.Collectors.Android.AndroidTalkBackExploration.NodeKey;

namespace Recorder.Collectors.Android;

/// <summary>
/// The check after the Tab pass for targets on a slide or page: the pass may reach such a target while its slide or page
/// is not shown, as a pager keeps its pages off the screen in the tree, or not at all while it is shown, when the keys
/// that lead to it take longer than the slide stays. Tab cannot be sent backwards, so the check uses the order the pass
/// found: it moves input focus to the stop just before the target, waits with no input for the target's slide or page to
/// be shown, then sends the one Tab that should reach it there.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    /// <summary>How many times the check after the Tab pass tries a target whose slide or page moves on.</summary>
    private const int TabCheckTries = 2;

    private async Task<(AndroidInteractionSnapshot Current, string? Summary)> TabToShownAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot current, List<Finding> rows, AndroidLiveTreeItems original, IReadOnlyList<NodeKey> order,
        IAndroidExplorerInputs modes, IProgress<string>? progress, CancellationToken token)
    {
        var tab = Decide(AndroidExplorerRecords.TestingByTab, AndroidExplorerRules.TabToShown,
            "to reach a control the Tab pass had not shown");
        var due = rows.Where(row => !row.TabReached && row.Candidate.Item.NodeIndex is not null && row.Candidate.Item.Boxes.Count > 0 &&
                SlideUnder(viewport, row.Candidate.Item.Boxes[0]) is not null)
            .Select(row => (Row: row, Key: original.Nodes.FirstOrDefault(node => node.Index == row.Candidate.Item.NodeIndex) is { } node ?
                viewport.StopKey(node, original.Nodes) : (NodeKey?)null))
            .Where(entry => entry.Key is { } key && order.Contains(key)).ToArray();
        if (due.Length == 0)
        {
            return (current, null);
        }
        var reached = 0;
        foreach (var (row, targetKey) in due)
        {
            var key = targetKey!;
            var box = row.Candidate.Item.Boxes[0];
            var target = order.ToList().IndexOf(key);
            var before = order[(target - 1 + order.Count) % order.Count];
            for (var attempt = 0; attempt < TabCheckTries; attempt++)
            {
                var opening = attempt == 0 ? "Checked again by Tab after the pass: " : "Tried once more: ";
                current = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
                // Tab keys, one at a time, until input focus is on the stop just before the target, which may be on a slide or
                // page that is not shown. Focus is read after each key, so a stop the pass did not find, as a button on other
                // content that changes by itself, is passed by, and focus that moves with no key, as when the focused button's
                // slide goes away, is followed from where it lands. Two full rounds of the pass's order is the most sent.
                progress?.Report($"Checking {TargetName(row)} again by Tab once its slide or page is shown. Leave the phone untouched.");
                var lost = false;
                int keys = 0, unknown = 0;
                var most = 2 * order.Count;
                while (!lost && Focused(viewport, current) != before && keys < most)
                {
                    var sent = await TabKeyAsync(viewport, current, modes, $"Tab to the stop before {TargetName(row)}", tab, token)
                        .ConfigureAwait(false);
                    lost = sent is null;
                    if (sent is { } done)
                    {
                        keys++;
                        current = done.After;
                        unknown += Focused(viewport, current) is { } stop && !order.Contains(stop) ? 1 : 0;
                    }
                }
                var way = unknown == 0 ? "" : $"{Plural(unknown, "Tab key")} on the way reached {(unknown == 1 ? "a stop" : "stops")} the pass " +
                    $"had not found, as on content that changes by itself, and the recorder went on past {(unknown == 1 ? "it" : "them")}; ";
                if (lost || Focused(viewport, current) != before)
                {
                    row.Tab.Add(opening + way + (lost ? "a Tab key could not be sent, so it was not tabbed to again (observation from the tree)." :
                        $"{Plural(keys, "Tab key")}, two full rounds of the order the pass found, did not lead to the stop before it, so it " +
                            "was not tabbed to again (observation from the tree)."));
                    break;
                }
                var (back, seconds, _) = await SlideBackAsync(viewport, current, box, [row], progress, token).ConfigureAwait(false);
                current = await VerifyAsync(viewport, back.Cursor, token).ConfigureAwait(false);
                var waited = way + (seconds is { } wait ? $"the recorder waited {wait:0.0} s, with no input, for the slide or page that holds it; " : "");
                if (viewport.Shown(row) is null)
                {
                    row.Tab.Add(opening + $"{waited}it was not shown on screen, so it was not tabbed to (observation from the tree).");
                    break;
                }
                if (Focused(viewport, current) != before)
                {
                    row.Tab.Add(opening + $"{waited}input focus left the stop before it while the recorder waited, so it was not tabbed " +
                        "to (observation from the tree).");
                    break;
                }
                if (await TabKeyAsync(viewport, current, modes, $"Tab to {TargetName(row)}", tab, token).ConfigureAwait(false) is not
                    { } last)
                {
                    row.Tab.Add(opening + "the Tab key could not be sent.");
                    break;
                }
                current = last.After;
                if (VerifiedFocus(current, last.Before, Events(last.Before), last.Started, explore: false, compareLayer: false) is { } hit &&
                    viewport.StopKey(hit.Node, current.App.Items!.Nodes) == key)
                {
                    reached++;
                    row.Tabbed();
                    row.Tab.Add(opening + $"{waited}with input focus on the stop before it, a Tab moved input focus to the matched " +
                        $"Android node while it was shown; input focus (event {hit.Event}, tree {hit.Tree}). The keys before it are " +
                        "not counted as reaching it (observation from the events and trees).");
                    break;
                }
                var moved = viewport.Shown(row) is null;
                row.Tab.Add(opening + $"{waited}a Tab from the stop before it did not verifiably move input focus to it while it was " +
                    "shown (observation from the events and tree)." + (moved ? " Its slide or page moved on during the check." : ""));
                if (!moved)
                {
                    break;
                }
            }
        }
        return (current, $"After the pass, {due.Length} {(due.Length == 1 ? "target" : "targets")} on a slide or page that Tab did not " +
            $"reach while shown {(due.Length == 1 ? "was" : "were")} checked again once shown: {reached} reached by Tab; see each " +
            "target's details.");
    }

    /// <summary>The stop that has input focus in the app's tree, or null when not exactly one node has it.</summary>
    private static NodeKey? Focused(InvestigationViewport viewport, AndroidInteractionSnapshot current)
    {
        var nodes = current.App.Items!.Nodes;
        var focused = nodes.Where(node => node.Focused).Take(2).ToArray();
        return focused.Length == 1 ? viewport.StopKey(focused[0], nodes) : null;
    }

    /// <summary>One Tab key, as the Tab pass sends it, and the screen read after it; null when it could not be sent.</summary>
    private async Task<(AndroidInteractionSnapshot After, AndroidInteractionSnapshot Before, long Started)?> TabKeyAsync(InvestigationViewport viewport, AndroidInteractionSnapshot current,
        IAndroidExplorerInputs modes, string action, AndroidInputDecision decision, CancellationToken token)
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
        var problem = await modes.TabAsync(decision, CancellationToken.None).ConfigureAwait(false);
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
