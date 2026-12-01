using NodeKey = Recorder.Collectors.Android.AndroidTalkBackExploration.NodeKey;

namespace Recorder.Collectors.Android;

public sealed partial class AndroidInteractionExploration
{
    private const int SwipeLimit = 24;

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
        // The starting focus is reached by a swipe only when another swipe returns to it, so if the right sweep could
        // not move off it (it was the last stop), a final right sweep after the left one returns to it.
        var startReached = false;
        var returning = false;
        var matched = 0;
        var observed = 0;
        int hiddenStops = 0, hiddenRun = 0;
        string Hidden() => hiddenStops == 0 ? "" : $" {hiddenStops} of them {(hiddenStops == 1 ? "was" : "were")} on content Android " +
            "reported as not visible on screen; see Reached but not shown on screen.";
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
                moved = seen.Add(stop);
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
                moved = seen.Add(viewport.StopKey(offScreen.Node, after.App.Items!.Nodes));
                if (moved)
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
                if (after.App.Items!.Nodes.Where(node => node.AccessibilityFocused).Take(2).ToArray()
                    is [var last])
                {
                    seen.Add(viewport.StopKey(last, after.App.Items!.Nodes));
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
                var focused = after.App.Items!.Nodes.Where(node => node.AccessibilityFocused).Take(2).ToArray();
                if (focused.Length == 1)
                {
                    seen.Add(viewport.StopKey(focused[0], after.App.Items!.Nodes));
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
