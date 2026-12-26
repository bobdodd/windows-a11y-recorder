using Recorder.Contracts;
using NodeKey = Recorder.Collectors.Android.AndroidTalkBackExploration.NodeKey;

namespace Recorder.Collectors.Android;

public sealed partial class AndroidInteractionExploration
{
    /// <summary>The most times one swipe pass puts TalkBack's focus back on screen after moving content took it off.</summary>
    private const int FocusRecoveryLimit = 2;
    /// <summary>Why a target the swipes did not reach was not tested by swipe, when moving content kept them from covering the screen.</summary>
    internal const string SwipeGapReason = "content that moves by itself stopped the swipes before they covered the whole screen";

    /// <summary>
    /// Why a target the swipes did not reach was not tested by swipe, when content that swipe <paramref name="step"/> of
    /// the pass itself scrolled, with no scroll event and no move of TalkBack's focus, kept them from covering the screen.
    /// </summary>
    internal static string SwipeScrollGapReason(int step) =>
        $"content that swipe {step} scrolled took TalkBack's focus off the screen, which stopped the swipes before they covered the whole screen";

    private async Task<AndroidInteractionSnapshot> InvestigateSwipesAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot phase, AndroidLiveTreeItems original, List<Finding> findings, bool proposalsOnly,
        Action<string> summary, Action completed, List<string> hidden, IProgress<string>? progress, CancellationToken token)
    {
        var before = await VerifyAsync(viewport, phase.Cursor, token).ConfigureAwait(false);
        string? startNote = null;
        if (!SingleFocus(before))
        {
            (before, startNote) = await StartFocusAsync(viewport, before, original, findings, proposalsOnly, progress, token).ConfigureAwait(false);
        }
        if (!SingleFocus(before))
        {
            summary("Unavailable. There was no single starting TalkBack focus in the app" + (startNote is null ? "." :
                $", and {startNote}."));
            return before;
        }

        progress?.Report("Testing TalkBack reachability with right and left swipes. Leave the phone untouched.");
        var right = true;
        var starting = before.App.Items!.Nodes.Single(node => node.VisibleToUser && node.AccessibilityFocused);
        var startKey = viewport.StopKey(starting, before.App.Items.Nodes);
        var startLabel = AndroidTalkBackExploration.StopLabel(starting, before.App.Items.Nodes);
        viewport.NoteOrder(AndroidInvestigationPasses.Swipe, starting, before.App.Items.Nodes, startKey, forward: true);
        // The recoveries before the latest new stop, so the first stop after a recovery is marked as reached after one.
        var orderRecoveries = 0;
        var seen = new HashSet<NodeKey> { startKey };
        // The stops of the current direction in the order they were first reached, and those a swipe may reach again
        // without ending the pass after TalkBack's focus was put back on an earlier stop.
        var order = new List<NodeKey> { startKey };
        var passing = new HashSet<NodeKey>();
        var recoveries = 0;
        var recovered = new List<string>();
        if (startNote is not null)
        {
            recovered.Add(startNote);
        }
        // Every stop the pass reached, the directions in which moving content took TalkBack's focus off the screen, the
        // stops a touch has put the focus back on, and whether left swipes ran at all.
        var reachedAll = new HashSet<NodeKey> { startKey };
        var blocked = new List<bool>();
        var recoveredTo = new List<NodeKey>();
        var leftRan = false;
        // The first swipe of this pass after which TalkBack scrolled content with no scroll event and moved no focus, and,
        // for each direction moving content stopped, whether that scroll rather than content that moves by itself is
        // taken as what took the focus off the screen: so when the quiet watch saw nothing changing by itself there, or
        // the focused item lies outside what it saw (inference).
        int? ownScroll = null;
        var stoppedByScroll = new Dictionary<bool, bool>();
        var said = "";
        void Say(string text) => summary(said = text);
        // The starting focus is reached by a swipe only when another swipe returns to it, so if the right sweep could
        // not move off it (it was the last stop), a final right sweep after the left one returns to it.
        var startReached = false;
        // True when the right swipes ended past the mapped part of a list, not for want of a stop.
        var endedInList = false;
        // Why the pass, though it ran to its end, did not cover the whole screen, for check B and the model's question.
        string? incomplete = null;
        var returning = false;
        // The first new stop the left swipes reached from the starting focus, and its label as read then: when the right
        // swipes do not come back to the starting focus, the check after the pass swipes right once from it.
        NodeKey? leftFirst = null;
        string? leftFirstLabel = null;
        var matched = 0;
        var observed = 0;
        int hiddenStops = 0, hiddenRun = 0;
        string Hidden() => (hiddenStops == 0 ? "" : $" {hiddenStops} of them {(hiddenStops == 1 ? "was" : "were")} on content Android " +
            "reported as not visible on screen; see Reached but not shown on screen.") +
            string.Concat(recovered.Select(note => " " + note));
        bool Reached(NodeKey stop)
        {
            reachedAll.Add(stop);
            if (seen.Add(stop))
            {
                order.Add(stop);
                passing.Clear();
                return true;
            }
            return passing.Remove(stop);
        }
        for (var step = 1; ; step++)
        {
            before = await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
            var useRight = right;
            if (step == 1 || step % 5 == 0)
            {
                progress?.Report($"TalkBack swipe: {step - 1} completed, {observed} verified focus stops. Leave the phone untouched.");
            }
            var unfocusedBefore = viewport.UnfocusedScrolls.Count;
            var reply = await SendSwipeAsync(before, useRight, Decide(AndroidExplorerRecords.TestingBySwipe, AndroidExplorerRules.SwipePass),
                token).ConfigureAwait(false);
            if (reply.Status != "dispatched" || reply.Started <= 0)
            {
                var problem = reply.Status == "talkback-unavailable" ?
                    "Android did not verify TalkBack and touch exploration for a navigation swipe." : InputProblem(reply.Status);
                Say($"{step - 1} completed swipes; {observed} focus stops observed. {problem}");
                if (UnsafeReply(reply))
                {
                    throw new InvestigationStop(problem + " Remaining input was not sent.");
                }
                return before;
            }
            _lastAction = $"TalkBack swipe {step} ({(useRight ? "right" : "left")})";
            _lastWay = (_lastAction, useRight ? 1 : -1);
            Say($"{step} swipes completed; {observed} focus stops observed before interruption.");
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
            // A swipe whose move the app undid, as a list can when it loads more items and lays them out: the stop the swipe
            // reached is counted when it is new, and the swipes go on from where the app put the focus back, passing again
            // the stops after it. When the stop was reached already, the swipe brought no progress, so the swipes in this
            // direction end, as they do after any swipe that reaches no new stop, and cannot go round the same undone move.
            int? undoneNote = null;
            NodeKey? undoneFrom = null;
            if (hit is null && previous.Length == 1 &&
                Undone(viewport, after, before, events, reply.Started, !proposalsOnly, _signals.ContentChangesAfter) is { } undone)
            {
                var nodes = after.App.Items!.Nodes;
                var way = useRight ? "right" : "left";
                var note = $"Swipe {step} ({way}) moved TalkBack's focus to {AndroidTalkBackExploration.StopLabel(undone.Went, nodes)} " +
                    $"(event {undone.WentEvent}), and after the screen's content changed (event {undone.Changed}), Android's next focus " +
                    $"event put it back on {AndroidTalkBackExploration.StopLabel(undone.Back, nodes)}, where it was before the swipe " +
                    $"(event {undone.BackEvent}, tree {undone.Tree}) (observation from the events and the tree). The app moved the focus " +
                    "back as it laid out its content again, as a list can when it loads more items (inference).";
                if (!seen.Contains(viewport.StopKey(undone.Went, nodes)))
                {
                    hit = (undone.Went, undone.WentEvent, undone.Tree, FocusMatch.Undone);
                    undoneFrom = viewport.StopKey(previous[0], before.App.Items!.Nodes);
                    undoneNote = recovered.Count;
                    recovered.Add(note);
                }
                else
                {
                    recovered.Add(note + $" That was a stop these swipes had reached already, so the swipe brought no new stop and the " +
                        $"{way} swipes ended there.");
                }
            }
            if (hit is null && viewport.UnfocusedScrolls.Count > unfocusedBefore)
            {
                // TalkBack scrolled a container that reported no scroll, and its focus went nowhere: the swipe's result.
                recovered.Add($"Swipe {step} ({(useRight ? "right" : "left")}) scrolled content but moved TalkBack's focus nowhere, so it " +
                    $"reached no new stop; see {AndroidInvestigationSummary.UnfocusedScrollGroup}.");
                ownScroll ??= step;
            }
            var moved = false;
            var hiddenHit = false;
            if (hit is { } focus)
            {
                observed++;
                viewport.NoteBehind("TalkBack swipe", $"Swipe {step} ({(useRight ? "right" : "left")})", focus.Node, focus.Event, focus.Tree);
                var heldBy = new HashSet<Finding>();
                var targets = FocusTargets(findings, original, focus.Node, proposalsOnly, viewport, after.App.Items!.Nodes, heldBy);
                if (targets.Count > 0)
                {
                    matched++;
                    foreach (var target in targets)
                    {
                        target.Swiped();
                        target.Swipe.Add($"{(proposalsOnly ? "Matched Android node reached" : "Reached")} " +
                            $"on swipe {step} ({(useRight ? "right" : "left")}); " +
                            $"accessibility focus (event {focus.Event}, tree {focus.Tree}).{MovedNote(focus.Moved)}" +
                            HeldNote(heldBy.Contains(target), focus.Node));
                    }
                }
                var stop = viewport.StopKey(focus.Node, after.App.Items!.Nodes);
                moved = Reached(stop);
                if (moved)
                {
                    viewport.NoteOrder(AndroidInvestigationPasses.Swipe, focus.Node, after.App.Items!.Nodes, stop, useRight,
                        recovered: focus.Moved == FocusMatch.Undone || recoveries != orderRecoveries);
                    orderRecoveries = recoveries;
                }
                if (moved && !useRight && !returning && leftFirst is null)
                {
                    leftFirst = stop;
                    leftFirstLabel = AndroidTalkBackExploration.ItemLabel(focus.Node);
                }
                startReached |= stop == startKey;
                hiddenRun = 0;
                var pastMapped = moved && useRight ? viewport.PastMapped(focus.Node, after.App.Items!.Nodes) : null;
                if (pastMapped is null)
                {
                    // A stop past the mapped part of the list is on an item mapping never saw, so no segment's target is there.
                    viewport.NoteStop(AndroidInvestigationPasses.Swipe, focus.Node, after.App.Items!.Nodes,
                        $"swipe {step} ({(useRight ? "right" : "left")})", focus.Event, focus.Tree, shown: true);
                }
                if (pastMapped is { } past)
                {
                    // Past the mapped part of a list judged to keep loading more, right swipes would reach only more items of
                    // the kinds tested already, for as long as the list goes on, and past it on a list whose content repeats,
                    // only items with the words tested already: the right sweep ends here, as at its end.
                    moved = false;
                    var reached = $"Swipe {step} (right) reached {AndroidTalkBackExploration.StopLabel(focus.Node, after.App.Items!.Nodes)} " +
                        $"(tree {focus.Tree}), ";
                    recovered.Add(past.Place is { } at ?
                        reached + $"{AndroidPastMapped.Repeating(at, viewport.List!.Repeats!)} Right swipes on from there would reach only " +
                            "items with the words mapped already, for as long as the list goes on, so they ended there, and anything after " +
                            "the list in TalkBack's order was not reached by these swipes (inference from the map and Android's item positions)." :
                        reached + "in an item of the mapped list that mapping never saw, on a list mapping judged to keep loading more items " +
                            "of the same kinds. Right swipes on from there would reach only more items of the kinds mapped already, for as long as the list " +
                            "goes on, so they ended there, and anything after the list in TalkBack's order was not reached by these swipes (inference from the map).");
                    viewport.SwipesEndedInList = true;
                    endedInList = true;
                    incomplete = "the right swipes ended in a list that keeps loading items of the kinds already mapped, so anything " +
                        "after the list in TalkBack's order was not reached by the pass";
                }
                if (moved && undoneFrom is { } from && undoneNote is { } noteAt)
                {
                    var back = order.IndexOf(from);
                    passing = back < 0 ? [] : order.Skip(back + 1).ToHashSet();
                    recovered[noteAt] += " The swipes went on from there, passing again the stops after it.";
                }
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
                CreditHidden(findings, original, proposalsOnly, viewport, offScreen, true, $"swipe {step} ({(useRight ? "right" : "left")})",
                    after.App.Items!.Nodes);
                if (fresh)
                {
                    hiddenStops++;
                    hidden.Add(HiddenStop($"Swipe {step} ({(useRight ? "right" : "left")})", offScreen.Node, offScreen.Event, offScreen.Tree));
                }
                if (++hiddenRun >= HiddenRunLimit)
                {
                    Say($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()} " +
                        $"{HiddenRunLimit} successive swipes went to content not shown on screen, so the pass ended there.");
                    incomplete = $"{HiddenRunLimit} successive swipes went to content not shown on screen, so the pass ended there";
                    return await FinishAsync(after).ConfigureAwait(false);
                }
            }

            var lostNow = !moved && hit is null && !hiddenHit ? LostFocus(after) : null;
            var byScroll = lostNow is { } dropped && ownScroll is not null &&
                (viewport.WatchedAreas.Count == 0 || dropped.Node is { } off && !viewport.MostlyMoving(off.Bounds));
            if (lostNow is not null && !blocked.Contains(useRight))
            {
                blocked.Add(useRight);
                stoppedByScroll[useRight] = byScroll;
            }
            if (lostNow is { } lost && recoveries < FocusRecoveryLimit)
            {
                // Moving content, such as a pager turning its page, carried TalkBack's focus off the screen and the swipe
                // found nothing to move to from there. Focus is put back on the latest stop still shown, by touch, and
                // the swipes go on in the same direction, unless that would only start them again from where this run
                // began or from where an earlier touch put the focus: then they end here, and a sweep from the other end
                // of the screen covers what they could not reach.
                recoveries++;
                var back = await RecoverFocusAsync(viewport, after, order, proposalsOnly, AndroidExplorerRules.SwipeFocusRecovery, token,
                    avoid: [order[0], .. recoveredTo]).ConfigureAwait(false);
                var how = $"After swipe {step} ({(useRight ? "right" : "left")}), TalkBack's focus was " +
                    (lost.Node is { } gone ? $"on {AndroidTalkBackExploration.ItemLabel(gone)}, which Android reported as not visible on screen" :
                        "on no item of the app") +
                    $", and the swipe moved it nowhere: no focus event followed (observation from the events and tree " +
                    $"{after.App.Items!.SnapshotIndex}). " + (byScroll ?
                        $"The content swipe {ownScroll} scrolled with no scroll event (see {AndroidInvestigationSummary.UnfocusedScrollGroup}) " +
                        "had taken the focused item off the screen, so a swipe could not go on from it; the quiet watch saw " +
                        (viewport.WatchedAreas.Count == 0 ? "nothing on this screen changing by itself" : "no change by itself where the focused item was") +
                        " (inference from the events, the trees and the quiet watch)." :
                        "Content that moves by itself took the focused item off the screen, so a swipe could not go on from it (inference).");
                if (back is { Repeat: true, Target: { } again })
                {
                    recovered.Add($"{how} Putting the focus back by touch on {AndroidTalkBackExploration.ItemLabel(again)} would " +
                        $"only have started the {(useRight ? "right" : "left")} swipes again from where they began or where an " +
                        "earlier touch put it, so they ended there.");
                    if (useRight && await LeftFromStartAsync(after).ConfigureAwait(false) is { } fromStart)
                    {
                        Say($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()}");
                        before = fromStart;
                        continue;
                    }
                    Say($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()}");
                    return await FinishAsync(after).ConfigureAwait(false);
                }
                if (back is { } got && got.Landed && got.Target is { } target)
                {
                    var key = viewport.StopKey(got.Node!, got.Current.App.Items!.Nodes);
                    recoveredTo.Add(key);
                    var at = order.IndexOf(key);
                    passing = at < 0 ? [] : order.Skip(at + 1).ToHashSet();
                    recovered.Add($"{how} Explore by Touch at ({got.Point.X}, {got.Point.Y}) put the focus back on " +
                        $"{AndroidTalkBackExploration.ItemLabel(target)}, a stop already reached, and the swipes went on from " +
                        "there; that touch is not counted as reaching any item by swipe.");
                    Say($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()}");
                    before = got.Current;
                    continue;
                }
                recovered.Add(back is { } miss && miss.Target is { } missed ?
                    $"{how} Explore by Touch at ({miss.Point.X}, {miss.Point.Y}) on {AndroidTalkBackExploration.ItemLabel(missed)}, a " +
                        $"stop already reached, did not verifiably put the focus there, so the {(useRight ? "right" : "left")} swipes " +
                        "ended there." :
                    $"{how} No stop already reached was shown on screen to put the focus back on, so the " +
                    $"{(useRight ? "right" : "left")} swipes ended there.");
                if (useRight && await LeftFromStartAsync(back?.Current ?? after).ConfigureAwait(false) is { } restart)
                {
                    Say($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()}");
                    before = restart;
                    continue;
                }
                Say($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()}");
                return await FinishAsync(back?.Current ?? after).ConfigureAwait(false);
            }

            Say($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()}");
            if (returning && (startReached || !moved))
            {
                (AndroidInteractionSnapshot Current, string Note, int Swipes)? fromLeft = !startReached && !endedInList && leftFirst is { } first ?
                    await RightFromLeftFirstAsync(after, first, leftFirstLabel!).ConfigureAwait(false) : null;
                if (fromLeft is { } tried)
                {
                    after = tried.Current;
                    Say($"{step + tried.Swipes} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()} " +
                        $"The left swipes ended without reaching the starting TalkBack focus, {startLabel}, and right swipes did not " +
                        "return to it. This is not proof of a traversal boundary. " + tried.Note);
                    return await FinishAsync(after).ConfigureAwait(false);
                }
                Say($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()} " +
                    (startReached ? $"The left swipes ended without reaching the starting TalkBack focus, {startLabel}, so right " +
                        "swipes returned to it." :
                    endedInList ? $"The left swipes ended without reaching the starting TalkBack focus, {startLabel}, and the right " +
                        "swipes ended in the list, as said, before they could come back to it." :
                    $"The left swipes ended without reaching the starting TalkBack focus, {startLabel}, and right swipes did not " +
                        "return to it. This is not proof of a traversal boundary."));
                return await FinishAsync(after).ConfigureAwait(false);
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
                    Say($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()} " +
                        "No new verified stop on the last left swipe. This is not proof of a traversal boundary.");
                    return await FinishAsync(after).ConfigureAwait(false);
                }
                right = false;
                leftRan = true;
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
                    Say($"{step} swipes completed; {observed} focus stops observed; {matched} matched to reported items.{Hidden()} " +
                        "No single current TalkBack focus was available for left swipes.");
                    return await FinishAsync(after).ConfigureAwait(false);
                }
            }
            before = after;
        }

        // The right swipes did not come back to the starting focus: TalkBack's order going right need not be the left
        // swipes' order reversed, as when it goes from a list's last item to a bar drawn over the list and on round the
        // list again. The first stop the left swipes reached comes before the starting focus going left, so TalkBack's
        // focus is put on it by touch and one swipe right is sent from there: the starting focus is reached by swipe when
        // that swipe goes to it. The touch credits nothing. The note says what was seen, for the pass summary.
        // Swipes is 1 when the swipe right was sent, so the pass's total counts it.
        async Task<(AndroidInteractionSnapshot Current, string Note, int Swipes)> RightFromLeftFirstAsync(AndroidInteractionSnapshot current,
            NodeKey first, string firstLabel)
        {
            var opening = $"After the pass, the recorder put TalkBack's focus on {firstLabel}, the first stop the left swipes reached, " +
                "to swipe right once from there to the starting focus";
            var touched = await RecoverFocusAsync(viewport, current, [first], proposalsOnly, AndroidExplorerRules.SwipeRightFromLeftFirst, token).ConfigureAwait(false);
            if (touched is not { Landed: true, Point: var point } landed)
            {
                return (touched?.Current ?? current, opening + (touched is null ?
                    ", but it was not shown on screen to touch, so no swipe was sent (observation from the tree)." :
                    $", but Explore by Touch at ({touched.Value.Point.X}, {touched.Value.Point.Y}) did not verifiably put the focus there, " +
                        "so no swipe was sent (observation from the events and tree)."), 0);
            }
            var how = $"After the pass, Explore by Touch at ({point.X}, {point.Y}) put TalkBack's focus on {firstLabel}, the first stop " +
                "the left swipes reached,";
            var step = await SwipeStepAsync(viewport, landed.Current, true, !proposalsOnly, "to the starting focus", AndroidExplorerRules.SwipeRightFromLeftFirst, token).ConfigureAwait(false);
            var nodes = step.Current.App.Items!.Nodes;
            if (step.Hit is { } hit && viewport.StopKey(hit.Node, nodes) == startKey)
            {
                startReached = true;
                observed++;
                var where = $"the swipe right after the pass from {firstLabel}, the first stop the left swipes reached";
                viewport.NoteBehind("TalkBack swipe", char.ToUpperInvariant(where[0]) + where[1..], hit.Node, hit.Event, hit.Tree);
                viewport.NoteStop(AndroidInvestigationPasses.Swipe, hit.Node, nodes, where, hit.Event, hit.Tree, shown: true);
                var heldBy = new HashSet<Finding>();
                var targets = FocusTargets(findings, original, hit.Node, proposalsOnly, viewport, nodes, heldBy);
                matched += targets.Count > 0 ? 1 : 0;
                foreach (var target in targets)
                {
                    target.Swiped();
                    target.Swipe.Add($"{(proposalsOnly ? "Matched Android node reached" : "Reached")} on {where}; accessibility " +
                        $"focus (event {hit.Event}, tree {hit.Tree}). The touch that put the focus there is not counted as reaching " +
                        $"any item by swipe.{MovedNote(hit.Moved)}{HeldNote(heldBy.Contains(target), hit.Node)}");
                }
                return (step.Current, $"{how} and a swipe right from there moved it to {startLabel}, the starting focus (event {hit.Event}, " +
                    $"tree {hit.Tree}), so a swipe reached it; the touch is not counted as reaching any item by swipe (observation from " +
                    "the events and trees).", 1);
            }
            observed += step.Hit is not null || step.Hidden is not null ? 1 : 0;
            return (step.Current, how + (!step.Sent ? " but the swipe right was not sent." :
                step.Hit is { } other ? $" and a swipe right from there moved it to {AndroidTalkBackExploration.ItemLabel(other.Node)} " +
                    $"(event {other.Event}, tree {other.Tree}), not to the starting focus (observation from the events and trees)." :
                step.Hidden is { } off ? $" and a swipe right from there moved it to {AndroidTalkBackExploration.ItemLabel(off.Node)} " +
                    $"(event {off.Event}), which Android reported as not visible on screen (tree {off.Tree}), not to the starting focus " +
                    "(observation from the events and trees)." :
                " and a swipe right from there moved the focus to no other item (observation from the events and trees)."),
                step.Sent ? 1 : 0);
        }

        // Moving content ended the right swipes: the left swipes begin from the starting TalkBack focus, put back on it by
        // touch, so the part of the screen before it is still swiped. Null when the touch did not verifiably land there.
        async Task<AndroidInteractionSnapshot?> LeftFromStartAsync(AndroidInteractionSnapshot current)
        {
            if (await RecoverFocusAsync(viewport, current, [startKey], proposalsOnly, AndroidExplorerRules.SwipePass, token).ConfigureAwait(false) is not
                { Landed: true, Target: { } target } got)
            {
                return null;
            }
            right = false;
            leftRan = true;
            seen = [];
            order = [];
            passing = [];
            Reached(startKey);
            recovered.Add($"The left swipes began from {AndroidTalkBackExploration.ItemLabel(target)}, the starting TalkBack focus, " +
                $"put back there by Explore by Touch at ({got.Point.X}, {got.Point.Y}); that touch is not counted as reaching any " +
                "item by swipe.");
            return got.Current;
        }

        // The pass has run to its end. Where moving content took TalkBack's focus off the screen and the swipes could
        // not go on past it, the part of the screen beyond it is swiped from the other end; when that sweep does not
        // meet a stop the pass reached, or the left swipes never ran, the swipes did not cover the whole screen, and a
        // target they did not reach is reported as not tested by swipe rather than as not reached.
        async Task<AndroidInteractionSnapshot> FinishAsync(AndroidInteractionSnapshot current)
        {
            if (blocked.Count == 0)
            {
                viewport.SwipeIncomplete = incomplete;
                completed();
                return current;
            }
            var covered = leftRan;
            var notes = new List<string>();
            var excluded = new HashSet<NodeKey>(reachedAll);
            foreach (var direction in blocked)
            {
                var sweep = await SweepFromOtherEndAsync(viewport, current, direction, reachedAll, excluded,
                    startReached ? null : startKey, findings, original, proposalsOnly, hidden, progress, token,
                    stoppedByScroll.GetValueOrDefault(direction) ? ownScroll : null).ConfigureAwait(false);
                current = sweep.Current;
                startReached |= sweep.ReachedStart;
                covered &= sweep.Met;
                notes.Add(sweep.Note);
            }
            if (!leftRan)
            {
                notes.Add("The left swipes never ran, so the part of the screen before the starting TalkBack focus was not swiped.");
            }
            // Content this pass's own swipe scrolled is named as the reason only when it is what stopped every direction.
            var gap = ownScroll is { } scrolled && blocked.All(direction => stoppedByScroll.GetValueOrDefault(direction)) ?
                SwipeScrollGapReason(scrolled) : SwipeGapReason;
            if (!covered)
            {
                foreach (var row in findings.Where(row => !row.SwipeReached))
                {
                    row.SwipeUntested(gap);
                }
                notes.Add("Targets the swipes did not reach are listed as not tested by swipe, not as not reached.");
            }
            summary(said + string.Concat(notes.Select(note => " " + note)));
            viewport.SwipeIncomplete = !covered ? gap : incomplete;
            completed();
            return current;
        }
    }

    /// <summary>
    /// After moving content took TalkBack's focus off the screen during the swipes in direction
    /// <paramref name="blockedRight"/>, sweeps toward it from the other end of the screen: puts TalkBack's focus by
    /// Explore by Touch on the first item of the tree (the last, for a sweep left) that the pass did not reach, that is
    /// not mostly inside an area the quiet watch saw changing by itself and that holds no other such item; swipes away
    /// from the moving content until the focus moves no further, to start at the end of TalkBack's order, or until it
    /// reaches a stop already reached, as when TalkBack goes on from one end of its order to the other, and then puts the
    /// focus back on the item touched the same way; then swipes
    /// toward it until the focus reaches a stop of <paramref name="met"/>, when the swipes have covered the screen from
    /// both sides, and then on until it reaches <paramref name="origin"/>, the starting TalkBack focus, when no swipe
    /// has reached it yet. The touch credits nothing; when the focus it gave was already at the end, one swipe back to
    /// it after the first swipe on credits it. <c>Met</c> is false when the sweep did not meet such a stop. When
    /// <paramref name="scrolledBy"/> is set, the content that swipe of the pass scrolled, not content that moves by
    /// itself, is named as what stopped the swipes.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, bool Met, bool ReachedStart, string Note)> SweepFromOtherEndAsync(
        InvestigationViewport viewport, AndroidInteractionSnapshot current, bool blockedRight, IReadOnlySet<NodeKey> met,
        HashSet<NodeKey> excluded, NodeKey? beginning, List<Finding> findings, AndroidLiveTreeItems original, bool proposalsOnly,
        List<string> hidden, IProgress<string>? progress, CancellationToken token, int? scrolledBy = null)
    {
        static string Way(bool right) => right ? "right" : "left";
        var toward = !blockedRight;
        var end = toward ? "start" : "end";
        var stopper = scrolledBy is { } by ? $"content that swipe {by} scrolled" : "content that moves by itself";
        var stopperStart = char.ToUpperInvariant(stopper[0]) + stopper[1..];
        var stopped = $"{stopperStart} stopped the {Way(blockedRight)} swipes, so the recorder swiped {Way(toward)} " +
            $"toward it from the {end} of the screen:";
        current = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
        var nodes = current.App.Items!.Nodes;
        var byIndex = nodes.ToDictionary(node => node.Index);
        IEnumerable<AndroidTreeNode> Ancestors(AndroidTreeNode node)
        {
            for (var at = node.Parent; at is { } index && byIndex.TryGetValue(index, out var parent); at = parent.Parent)
            {
                yield return parent;
            }
        }
        var candidates = nodes.Where(AndroidTalkBackExploration.IsCandidate).ToArray();
        var holders = candidates.SelectMany(Ancestors).Select(node => node.Index).ToHashSet();
        var start = (toward ? candidates : candidates.Reverse()).FirstOrDefault(node => !holders.Contains(node.Index) &&
            !viewport.MostlyMoving(node.Bounds) && TryPoint(current, node.Bounds, out _) &&
            !excluded.Contains(viewport.StopKey(node, nodes)) &&
            !Ancestors(node).Any(parent => excluded.Contains(viewport.StopKey(parent, nodes))));
        if (start is null)
        {
            return (current, true, false, $"{stopperStart} stopped the {Way(blockedRight)} swipes, and every item Android " +
                "reported shown outside it had already been reached by swipe or is inside an item that was, so no sweep from the " +
                $"{end} of the screen was needed (inference from the tree).");
        }
        progress?.Report($"TalkBack swipe: sweeping {Way(toward)} from the {end} of the screen past moving content. Leave the phone untouched.");
        TryPoint(current, start.Bounds, out var point);
        var touched = await TouchFocusAsync(viewport, current, point, start, AndroidExplorerRules.SwipeSweep, proposalsOnly,
            $"to sweep {Way(toward)} from the {end} of the screen", token).ConfigureAwait(false);
        current = touched.Current;
        if (touched.Hit is not { } first)
        {
            return (current, false, false, $"{stopped} Explore by Touch at ({point.X}, {point.Y}) on {AndroidTalkBackExploration.ItemLabel(start)} " +
                "did not verifiably put TalkBack's focus there (observation from the events and tree), so the swipes did not cover " +
                "the whole screen.");
        }
        var origin = viewport.StopKey(first.Node, current.App.Items!.Nodes);
        // The stops the sweep has reached by swipe; the touch reaches none.
        var swept = new HashSet<NodeKey>();
        int swipes = 0, stops = 0, matched = 0;
        void Credit((AndroidTreeNode Node, long Event, long Tree, FocusMatch Moved) focus, string how, IReadOnlyList<AndroidTreeNode> tree)
        {
            viewport.NoteBehind("TalkBack swipe", char.ToUpperInvariant(how[0]) + how[1..], focus.Node, focus.Event, focus.Tree);
            viewport.NoteStop(AndroidInvestigationPasses.Swipe, focus.Node, tree, how, focus.Event, focus.Tree, shown: true);
            viewport.NoteOrder(AndroidInvestigationPasses.Swipe, focus.Node, tree, viewport.StopKey(focus.Node, tree), forward: true,
                notCompared: "reached by a sweep from the other end of the screen after " +
                    (scrolledBy is null ? "content that changes by itself" : stopper) + " stopped the swipes");
            var heldBy = new HashSet<Finding>();
            var targets = FocusTargets(findings, original, focus.Node, proposalsOnly, viewport, tree, heldBy);
            matched += targets.Count > 0 ? 1 : 0;
            foreach (var target in targets)
            {
                target.Swiped();
                target.Swipe.Add($"{(proposalsOnly ? "Matched Android node reached" : "Reached")} on {how}; " +
                    $"accessibility focus (event {focus.Event}, tree {focus.Tree}).{MovedNote(focus.Moved)}" +
                    HeldNote(heldBy.Contains(target), focus.Node));
            }
        }
        string Totals() => $"{swipes} {(swipes == 1 ? "swipe" : "swipes")}, {stops} focus {(stops == 1 ? "stop" : "stops")}, " +
            $"{matched} matched to reported items";
        var opening = $"{stopped} it put TalkBack's focus on {AndroidTalkBackExploration.ItemLabel(first.Node)} by Explore by Touch " +
            $"at ({point.X}, {point.Y})";
        void NoteHidden(SwipeStep step)
        {
            if (step.Hidden is { } off && viewport.StopKey(off.Node, step.Current.App.Items!.Nodes) is var key &&
                !excluded.Contains(key) && swept.Add(key))
            {
                hidden.Add(HiddenStop($"A swipe {Way(step.Right)} of the sweep from the {end} of the screen", off.Node, off.Event, off.Tree));
                CreditHidden(findings, original, proposalsOnly, viewport, off, true, $"a swipe {Way(step.Right)} of the sweep from the {end} of the screen",
                    step.Current.App.Items!.Nodes);
            }
        }

        // Away from the moving content first, to the end of TalkBack's order. A swipe that reaches a stop the swipes had
        // already reached ends this: TalkBack goes on from one end of its order to the other when swiped on past an end
        // it has just reported, and otherwise the items beyond are covered already.
        var last = origin;
        string? covered = null;
        while (true)
        {
            var step = await SwipeStepAsync(viewport, current, blockedRight, !proposalsOnly, $"to the {end} of the screen", AndroidExplorerRules.SwipeSweep, token)
                .ConfigureAwait(false);
            current = step.Current;
            if (!step.Sent)
            {
                return (current, false, false, $"{opening}, and a swipe could not be sent ({Totals()}), so the swipes did not cover the whole screen.");
            }
            swipes++;
            if (step.Hit is { } focus)
            {
                var key = viewport.StopKey(focus.Node, current.App.Items!.Nodes);
                if (excluded.Contains(key))
                {
                    covered = AndroidTalkBackExploration.ItemLabel(focus.Node);
                    break;
                }
                if (!swept.Add(key))
                {
                    break;
                }
                stops++;
                last = key;
                Credit(focus, $"a swipe {Way(blockedRight)} of the sweep from the {end} of the screen", current.App.Items!.Nodes);
                continue;
            }
            if (step.Hidden is { } away)
            {
                var key = viewport.StopKey(away.Node, current.App.Items!.Nodes);
                if (excluded.Contains(key))
                {
                    covered = AndroidTalkBackExploration.ItemLabel(away.Node);
                    break;
                }
                if (swept.Contains(key))
                {
                    // Back on content not shown that these swipes had reached: they are going round, so they end here.
                    break;
                }
                stops++;
                NoteHidden(step);
                continue;
            }
            if (LostFocus(current) is not null)
            {
                return (current, false, false, $"{opening}, and a swipe {Way(blockedRight)} toward the {end} of the screen lost the focus to " +
                    $"content not shown on screen ({Totals()}; observation from the events and tree), so the swipes did not cover the " +
                    "whole screen.");
            }
            break;
        }

        if (covered is not null)
        {
            // The focus is now among stops already reached, perhaps at the other end of the screen, so the swipes toward
            // the moving content start again from the item touched.
            var again = await TouchFocusAsync(viewport, current, point, start, AndroidExplorerRules.SwipeSweep, proposalsOnly,
                $"to start the {Way(toward)} swipes of the sweep again", token).ConfigureAwait(false);
            current = again.Current;
            var turned = $"{opening}, swiped {Way(blockedRight)} until the focus reached {covered}, a stop the earlier swipes had " +
                "reached, as when TalkBack goes on from one end of its order to the other";
            if (again.Hit is not { } back || viewport.StopKey(back.Node, current.App.Items!.Nodes) != origin)
            {
                return (current, false, false, $"{turned}, and Explore by Touch at ({point.X}, {point.Y}) again did not verifiably put " +
                    $"TalkBack's focus back on {AndroidTalkBackExploration.ItemLabel(first.Node)} ({Totals()}; observation from the " +
                    "events and tree), so the swipes did not cover the whole screen.");
            }
            opening = $"{turned}, put the focus back on {AndroidTalkBackExploration.ItemLabel(first.Node)} the same way";
            last = origin;
        }
        // The item touched is reached by swipe when a swipe went to it, or when the swipes toward the moving content will
        // pass over it from beyond it.
        var reachedOrigin = swept.Contains(origin) || last != origin;
        // The swipes toward the moving content pass back over the stops just reached on the way to the end; only a
        // stop they reach a second time themselves ends them as a loop.
        var forward = new HashSet<NodeKey>();
        string? ended = null;
        (AndroidTreeNode Node, long Event, long Tree, FocusMatch Moved)? meeting = null;
        var atStart = beginning is null;
        while (ended is null && (meeting is null || !atStart))
        {
            var step = await SwipeStepAsync(viewport, current, toward, !proposalsOnly, "past the moving content", AndroidExplorerRules.SwipeSweep, token).ConfigureAwait(false);
            current = step.Current;
            if (!step.Sent)
            {
                ended = "a swipe could not be sent";
                break;
            }
            swipes++;
            if (step.Hit is { } focus)
            {
                var key = viewport.StopKey(focus.Node, current.App.Items!.Nodes);
                if (!forward.Add(key))
                {
                    ended = $"the swipes came back to {AndroidTalkBackExploration.ItemLabel(focus.Node)}, which they had already reached";
                    break;
                }
                if (swept.Add(key))
                {
                    stops++;
                    Credit(focus, $"a swipe {Way(toward)} of the sweep from the {end} of the screen", current.App.Items!.Nodes);
                }
                atStart |= key == beginning;
                meeting ??= met.Contains(key) ? focus : null;
                if (!reachedOrigin)
                {
                    // The touch gave the focus at the end of TalkBack's order, so one swipe back reaches it by swipe.
                    reachedOrigin = true;
                    var back = await SwipeStepAsync(viewport, current, blockedRight, !proposalsOnly, "back to the item touched", AndroidExplorerRules.SwipeSweep, token)
                        .ConfigureAwait(false);
                    current = back.Current;
                    swipes += back.Sent ? 1 : 0;
                    if (back.Hit is { } returned && viewport.StopKey(returned.Node, current.App.Items!.Nodes) == origin)
                    {
                        stops += swept.Add(origin) ? 1 : 0;
                        atStart |= origin == beginning;
                        Credit(returned, $"a swipe {Way(blockedRight)} back from {AndroidTalkBackExploration.ItemLabel(focus.Node)} " +
                            $"during the sweep from the {end} of the screen", current.App.Items!.Nodes);
                        var on = await SwipeStepAsync(viewport, current, toward, !proposalsOnly, "on again", AndroidExplorerRules.SwipeSweep, token).ConfigureAwait(false);
                        current = on.Current;
                        swipes += on.Sent ? 1 : 0;
                        if (on.Hit is not { } again || viewport.StopKey(again.Node, current.App.Items!.Nodes) != key)
                        {
                            ended = "a swipe on again after the swipe back did not return to the same item";
                            break;
                        }
                    }
                    else
                    {
                        ended = "a swipe back to the item touched did not verifiably reach it";
                        break;
                    }
                }
                continue;
            }
            if (step.Hidden is { } off)
            {
                var key = viewport.StopKey(off.Node, current.App.Items!.Nodes);
                if (!forward.Add(key))
                {
                    ended = "the swipes came back to content not shown on screen that they had already reached";
                    break;
                }
                stops += swept.Contains(key) ? 0 : 1;
                NoteHidden(step);
                atStart |= key == beginning;
                meeting ??= met.Contains(key) ? off : null;
                continue;
            }
            ended = LostFocus(current) is not null ? (scrolledBy is null ? "moving content took TalkBack's focus off the screen again" :
                    "TalkBack's focus went off the screen again") :
                "a swipe moved TalkBack's focus to no new item";
        }
        excluded.UnionWith(swept);
        var reachedStart = beginning is not null && atStart;
        if (meeting is { } joined)
        {
            var further = beginning is null ? "" : reachedStart ? " The swipes went on from there to the starting TalkBack focus." :
                $" The swipes went on from there toward the starting TalkBack focus, but {ended}.";
            return (current, true, reachedStart, $"{opening} and swiped {Way(toward)} from there until the focus reached " +
                $"{AndroidTalkBackExploration.ItemLabel(joined.Node)}, a stop the earlier swipes had reached ({Totals()}). Between them " +
                "the swipes covered the screen from both sides (observation from the events and trees); the touch is not counted as " +
                "reaching any item by swipe." + further);
        }
        return (current, false, reachedStart, $"{opening} and swiped {Way(toward)} from there, but {ended} " +
            $"({Totals()}; observation from the events and trees), so the swipes did not cover the whole screen.");
    }

    /// <summary>
    /// TalkBack's focus in <paramref name="current"/> when no item of the app shown on screen has it: on one item Android
    /// reports as not visible, or on none. Null while a shown item has it.
    /// </summary>
    /// <summary>
    /// A swipe whose move the app undid. TalkBack's timed focus events in the app's window after the swipe are two: the
    /// first went to an item shown, by its key, in the tree read after them, a stop other than the one focused before the
    /// swipe; then the window's content changed or scrolled; then the second put the focus back on the stop focused before
    /// the swipe, where the tree read finds it. The swipe did move the focus, as a screen reader user would hear it, and
    /// the app's relayout moved it back, as a list can when it loads more items. Null otherwise, and when the events
    /// leave which stop the swipe reached open.
    /// </summary>
    private static (AndroidTreeNode Went, long WentEvent, long Changed, AndroidTreeNode Back, long BackEvent, long Tree)? Undone(
        InvestigationViewport viewport, AndroidInteractionSnapshot after, AndroidInteractionSnapshot before,
        IReadOnlyList<AndroidAccessibilityEvent> events, long started, bool compareLayer,
        Func<long, (AndroidAccessibilityEvent[] Events, bool Complete)> contentChangesAfter)
    {
        if (after.App.Items is not { } items || items.SnapshotIndex <= before.App.Items!.SnapshotIndex ||
            !SameWindow(before, after.App, compareLayer) || !after.App.Window.AccessibilityFocused ||
            before.App.Items.Nodes.Where(node => node.VisibleToUser && node.AccessibilityFocused).Take(2).ToArray() is not [var was] ||
            items.Nodes.Where(node => node.AccessibilityFocused).Take(2).ToArray() is not [var now] || !now.VisibleToUser ||
            now.PackageName != before.PackageName ||
            viewport.StopKey(now, items.Nodes) != viewport.StopKey(was, before.App.Items.Nodes))
        {
            return null;
        }
        var focus = events.Where(entry => Timed(entry, started) && entry.WindowId == before.App.Window.Id &&
            entry.PackageName == before.PackageName && entry.Source is not null && entry.EventTypeName == AndroidTalkBackSignals.Focus &&
            entry.ReceivedPhoneNanoseconds <= items.StartedPhoneNanoseconds).OrderBy(entry => entry.Index).ToArray();
        if (focus is not [var went, var back] || Shown(went.Source!) is not { } node || Shown(back.Source!)?.Index != now.Index ||
            viewport.StopKey(node, items.Nodes) == viewport.StopKey(now, items.Nodes) ||
            contentChangesAfter(went.Index) is not { Complete: true } contentChanges ||
            contentChanges.Events.Concat(events.Where(entry => entry.EventTypeName == AndroidTalkBackSignals.Scrolled))
                .Where(entry => entry.Index > went.Index && entry.Index < back.Index && entry.WindowId == before.App.Window.Id)
                .MinBy(entry => entry.Index) is not { } changed)
        {
            return null;
        }
        return (node, went.Index, changed.Index, now, back.Index, items.SnapshotIndex);

        // The one node shown in the tree read with the event source's key, or failing that, with its key but for its place.
        AndroidTreeNode? Shown(AndroidAccessibilityNode source)
        {
            var shown = items.Nodes.Where(each => each.VisibleToUser).ToArray();
            var key = NodeKey.Of(source);
            if (shown.Where(each => NodeKey.Of(each) == key).Take(2).ToArray() is [var exact])
            {
                return exact;
            }
            var unplaced = Unplaced(source);
            return shown.Where(each => Unplaced(each) == unplaced).Take(2).ToArray() is [var only] ? only : null;
        }
    }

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

    private static bool SingleFocus(AndroidInteractionSnapshot current) => current.App.Window.AccessibilityFocused &&
        current.App.Items!.Nodes.Count(node => node.VisibleToUser && node.AccessibilityFocused) == 1;

    /// <summary>How many targets the swipe pass touches, at most, to give TalkBack a starting focus.</summary>
    private const int StartFocusTries = 3;

    /// <summary>
    /// When TalkBack's focus is not on exactly one shown node of the app, as after moving content took the focused node
    /// off the screen or out of the tree, puts it on a target by Explore by Touch at the target's centre, as a tester
    /// would before swiping: a target with an Android node shown once in the current tree, outside the areas that change
    /// by themselves first, then from the top. Up to <see cref="StartFocusTries"/> targets are touched until a focus
    /// event and the next tree show TalkBack's focus on the touched one. When no target is shown, as when every target is
    /// on a slide or page that moved on, the recorder waits with no input for the first such target's slide or page to be
    /// shown again, as before a touch or a tap. Returns the screen as last read and a sentence saying what was done.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, string? Note)> StartFocusAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot current, AndroidLiveTreeItems original, List<Finding> findings, bool proposalsOnly,
        IProgress<string>? progress, CancellationToken token)
    {
        var keys = findings.Select(finding => finding.Candidate.Item.NodeIndex).OfType<int>().Distinct()
            .Select(index => original.Nodes.FirstOrDefault(node => node.Index == index)).OfType<AndroidTreeNode>()
            .Select(node => viewport.StopKey(node, original.Nodes)).Distinct().ToArray();
        (NodeKey Key, AndroidTreeNode[] Found)[] Choices(AndroidInteractionSnapshot snapshot)
        {
            var nodes = snapshot.App.Items!.Nodes;
            return keys.Select(key => (Key: key, Found: nodes.Where(node => node.VisibleToUser && viewport.StopKey(node, nodes) == key)
                    .Take(2).ToArray()))
                .Where(entry => entry.Found.Length == 1 && TryPoint(snapshot, entry.Found[0].Bounds, out _))
                .OrderBy(entry => viewport.MostlyMoving(entry.Found[0].Bounds))
                .ThenBy(entry => entry.Found[0].Bounds.Top).ThenBy(entry => entry.Found[0].Bounds.Left)
                .Take(StartFocusTries).ToArray();
        }
        var choices = Choices(current);
        var waited = "";
        if (choices.Length == 0)
        {
            // Every target may be on a slide or page that moved on while the model looked at the screen: wait for one.
            var away = findings.FirstOrDefault(finding => finding.Candidate.Item.NodeIndex is not null &&
                finding.Candidate.Item.Boxes.Count > 0 && SlideUnder(viewport, finding.Candidate.Item.Boxes[0]) is not null);
            if (away is null)
            {
                return (current, "no target was shown on screen to touch for a start (observation from the tree)");
            }
            var (back, seconds, shown) = await SlideBackAsync(viewport, current, away.Candidate.Item.Boxes[0], [away], progress, token)
                .ConfigureAwait(false);
            current = await VerifyAsync(viewport, back.Cursor, token).ConfigureAwait(false);
            choices = shown ? Choices(current) : [];
            if (choices.Length == 0)
            {
                return (current, "no target was shown on screen to touch for a start" + (seconds is { } wait ?
                    $", and the slide or page that holds {TargetName(away)} was not shown again in {AndroidWindowAppearance.Seconds(wait)} " +
                        "of waiting with no input (observation from the tree and the picture)" : " (observation from the tree)"));
            }
            waited = $" once the recorder had waited {AndroidWindowAppearance.Seconds(seconds ?? 0)}, with no input, for the slide or page " +
                $"that holds {TargetName(away)} to be shown again";
        }
        var tried = 0;
        foreach (var (key, _) in choices)
        {
            var touched = await RecoverFocusAsync(viewport, current, [key], proposalsOnly, AndroidExplorerRules.SwipeStartFocus, token).ConfigureAwait(false);
            if (touched is not { } result)
            {
                continue;
            }
            tried++;
            current = result.Current;
            if (result.Landed && SingleFocus(current))
            {
                return (current, $"There was no single starting TalkBack focus in the app, so the recorder put it on " +
                    $"{(AndroidQuietWatch.Value(result.Target) is { Length: > 0 } text ? $"\"{text}\"" : "a node with no text")} by Explore by Touch at ({result.Point.X}, {result.Point.Y}) before the first swipe" +
                    $"{waited} (observation from the focus event and the tree).");
            }
        }
        return (current, tried == 0 ? null : $"Explore by Touch on {Plural(tried, "target")} did not give a single TalkBack focus " +
            "to start from (observation from the focus events and the tree)");
    }

    /// <summary>
    /// Puts TalkBack's focus back on the latest stop of <paramref name="order"/> shown on screen in
    /// <paramref name="current"/>, by Explore by Touch at its centre, preferring stops outside the areas the quiet watch
    /// saw changing by themselves. <c>Landed</c> is true when a focus event and the next tree show it there. Null when no
    /// such stop could be touched. <c>Repeat</c> is true, with nothing sent, when the stop chosen is one of
    /// <paramref name="avoid"/>, so touching it would gain nothing new.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, AndroidTreeNode? Target, AndroidTreeNode? Node, AndroidInteractionPoint Point, bool Landed, bool Repeat)?>
        RecoverFocusAsync(InvestigationViewport viewport, AndroidInteractionSnapshot current, IReadOnlyList<NodeKey> order,
            bool proposalsOnly, string rule, CancellationToken token, IReadOnlyCollection<NodeKey>? avoid = null, bool quick = false)
    {
        var nodes = current.App.Items!.Nodes;
        var shown = Enumerable.Range(0, order.Count).Reverse().Select(index => order[index])
            .Select(key => nodes.Where(node => node.VisibleToUser && viewport.StopKey(node, nodes) == key).Take(2).ToArray())
            .Where(found => found.Length == 1).Select(found => found[0])
            .Where(node => TryPoint(current, node.Bounds, out _)).ToArray();
        var target = shown.FirstOrDefault(node => !viewport.MostlyMoving(node.Bounds)) ?? shown.FirstOrDefault();
        if (target is null || !TryPoint(current, target.Bounds, out var point))
        {
            return null;
        }
        var key = viewport.StopKey(target, nodes);
        if (avoid?.Contains(key) == true)
        {
            return (current, target, null, point, false, true);
        }
        var touched = await TouchFocusAsync(viewport, current, point, target, rule, proposalsOnly, "to put TalkBack's focus back on screen", token,
            quick).ConfigureAwait(false);
        return touched.Hit is { } hit && viewport.StopKey(hit.Node, touched.Current.App.Items!.Nodes) == key ?
            (touched.Current, target, hit.Node, point, true, false) : (touched.Current, target, null, point, false, false);
    }

    /// <summary>
    /// Explore by Touch at <paramref name="point"/> and the TalkBack focus a focus event and the next tree verifiably show
    /// it gave, if any. When <paramref name="quick"/> is set, the result is read as soon as it is shown; see
    /// <see cref="QuickSettleAsync"/>.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, (AndroidTreeNode Node, long Event, long Tree, FocusMatch Moved)? Hit)>
        TouchFocusAsync(InvestigationViewport viewport, AndroidInteractionSnapshot current, AndroidInteractionPoint point,
            AndroidTreeNode target, string rule, bool proposalsOnly, string purpose, CancellationToken token, bool quick = false)
    {
        // TalkBack's focus is placed on a stop shown on screen, to swipe from it; the touch is not a test of the stop.
        var decision = new AndroidInputDecision(AndroidExplorerRecords.TestingBySwipe, purpose, rule,
            AndroidPlannedTarget.Of(target, "the tree's stop shown on screen, chosen to place TalkBack's focus"));
        var reply = await SendAsync(current, point, AndroidInvestigationInput.Explore, decision, token).ConfigureAwait(false);
        if (reply.Status != "dispatched" || reply.Started <= 0)
        {
            if (UnsafeReply(reply))
            {
                throw new InvestigationStop(InputProblem(reply.Status) + " Remaining input was not sent.");
            }
            return (current, null);
        }
        _lastAction = $"Explore by Touch at ({point.X}, {point.Y}) {purpose}";
        var landed = quick ? await QuickSettleAsync(viewport, current, (after, seen) => ExploreGesture(seen, reply.Started,
                current.App.Window.Id) && VerifiedFocus(after, current, seen, reply.Started, explore: true,
                compareLayer: !proposalsOnly) is not null, token).ConfigureAwait(false) :
            await SettledAsync(viewport, current, token).ConfigureAwait(false);
        var events = Events(current);
        var focus = ExploreGesture(events, reply.Started, current.App.Window.Id) ?
            VerifiedFocus(landed, current, events, reply.Started, explore: true, compareLayer: !proposalsOnly) : null;
        return (landed, focus);
    }


    /// <summary>
    /// The seconds one input of the check after the swipe pass is taken to need, until the check has measured its own:
    /// the input, its focus event and a tree read after it, which <see cref="QuickSettleAsync"/> waits for.
    /// </summary>
    private const double QuickStepSeconds = 0.5;

    /// <summary>The short waits <see cref="QuickSettleAsync"/> reads the screen after before it waits the usual settle time.</summary>
    private const int QuickRounds = 4;

    /// <summary>A target's swipe result when its page moved on during the check after the pass both times it was tried.</summary>
    internal const string PageMovedOnReason = "its slide or page moved on during the check after the pass both times it was tried, " +
        "so it could not be swiped to while shown";

    /// <summary>A target's swipe result when its page does not stay still for as long as the check after the pass takes.</summary>
    internal static string PageTooShortReason(double still, double need) =>
        $"its slide or page stays still for about {still:0.0} s, less than the about {need:0.0} s the check after the pass takes, " +
        "so it could not be swiped to while shown";

    /// <summary>Waits the usual settle time after an input and reads the screen.</summary>
    private async Task<AndroidInteractionSnapshot> SettledAsync(InvestigationViewport viewport, AndroidInteractionSnapshot before,
        CancellationToken token)
    {
        await _settle(token).ConfigureAwait(false);
        return await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
    }

    /// <summary>
    /// After one input of the check after the swipe pass, reads the screen after each short wait with no input, and stops
    /// as soon as <paramref name="done"/> finds the input's result in a tree read after its focus event, so a slide or
    /// page that is shown for a few seconds is still shown when the check ends. When no result is found in
    /// <see cref="QuickRounds"/> waits, it waits the usual settle time and reads the screen once more.
    /// </summary>
    private async Task<AndroidInteractionSnapshot> QuickSettleAsync(InvestigationViewport viewport, AndroidInteractionSnapshot before,
        Func<AndroidInteractionSnapshot, IReadOnlyList<AndroidAccessibilityEvent>, bool> done, CancellationToken token)
    {
        for (var round = 0; round < QuickRounds; round++)
        {
            await _watchWait(token).ConfigureAwait(false);
            var read = await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
            if (done(read, Events(before)))
            {
                return read;
            }
        }
        return await SettledAsync(viewport, before, token).ConfigureAwait(false);
    }

    /// <summary>
    /// For a target inside a followed slide show or pager whose slide or page is shown and still: the seconds until the
    /// next slide change is due, from its period, and the seconds the slide or page stays still once the recorder has
    /// seen it settle. Null when its period or the start of its slide's change is not known.
    /// </summary>
    private (double Left, double Still)? PageTime(InvestigationViewport viewport, AndroidNodeBounds box)
    {
        if (SlideUnder(viewport, box) is not { Period: { } period } slide ||
            _preview.Slides().FirstOrDefault(state => state.Item == slide.Index) is not { InTransition: false, PendingChange: null } state ||
            state.Captures.Count == 0 || state.Captures[^1] is not { Resumed: false } shown || shown.Settled < state.LastChange ||
            _preview.Current.Frame?.ShownPhoneNanoseconds is not (> 0 and var now))
        {
            return null;
        }
        var next = shown.TransitionStart + (long)(period * 1e9);
        return ((next - now) / 1e9, (next - shown.Settled) / 1e9);
    }

    /// <summary>The last change seen in the area of the followed item under <paramref name="box"/>, or null.</summary>
    private long? SlideChange(InvestigationViewport viewport, AndroidNodeBounds box) =>
        SlideUnder(viewport, box) is { } slide && _preview.Slides().FirstOrDefault(state => state.Item == slide.Index) is { } state ?
            state.LastChange : null;

    /// <summary>True when the followed item under <paramref name="box"/> has changed since <paramref name="since"/>, or is changing.</summary>
    private bool SlideMoved(InvestigationViewport viewport, AndroidNodeBounds box, long? since) =>
        since is { } change && SlideUnder(viewport, box) is { } slide &&
        _preview.Slides().FirstOrDefault(state => state.Item == slide.Index) is { } state &&
        (state.InTransition || state.PendingChange is not null || state.LastChange != change);

    /// <summary>One try of the check after the swipe pass for one target.</summary>
    private readonly record struct SwipeCheck(AndroidInteractionSnapshot Current, bool Reached, string Line, bool MovedOn,
        int Inputs, double Seconds);

    /// <summary>
    /// After a swipe pass that ran to its end, each matched target the swipes did not reach that is inside a followed
    /// slide show or pager is checked once more, as its slide or page may not have been shown when the swipes went by.
    /// The recorder waits for its slide or page, with no input, puts TalkBack's focus on it by Explore by Touch, swipes
    /// left once and then right once: the target is reached by swipe when the right swipe brings the focus back to it
    /// from the item before it. The touch and the left swipe credit nothing. Each input's result is read as soon as it is
    /// shown, and the check starts only when the slide or page has time left for it, waiting for it to come round again
    /// otherwise. When the slide or page moves on during the check, it is tried once more; when it moves on again, or
    /// does not stay still for as long as the check takes, the target is not tested by swipe, with the reason, rather
    /// than not reached. Returns a sentence for the pass summary.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, string? Summary)> SwipeToShownAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot current, IReadOnlyList<Finding> rows, IProgress<string>? progress, CancellationToken token)
    {
        var due = rows.Where(row => !row.SwipeReached && row.Candidate.Item.NodeIndex is not null && row.Candidate.Item.Boxes.Count > 0 &&
            SlideUnder(viewport, row.Candidate.Item.Boxes[0]) is not null).ToArray();
        if (due.Length == 0)
        {
            return (current, null);
        }
        int reached = 0, untested = 0;
        foreach (var row in due)
        {
            var box = row.Candidate.Item.Boxes[0];
            double? perInput = null;
            var earlier = "";
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var opening = attempt == 0 ? "Checked again by swipe after the pass: " : earlier + " Tried once more: ";
                current = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
                var (back, seconds, _) = await SlideBackAsync(viewport, current, box, [row], progress, token).ConfigureAwait(false);
                current = await VerifyAsync(viewport, back.Cursor, token).ConfigureAwait(false);
                var need = 3 * (perInput ?? QuickStepSeconds);
                if (viewport.Shown(row) is not null && PageTime(viewport, box) is { } time && time.Left < need)
                {
                    if (perInput is not null && time.Still < need)
                    {
                        var reason = PageTooShortReason(time.Still, need);
                        row.SwipeUntested(reason);
                        row.Swipe.Add($"{opening}{char.ToUpperInvariant(reason[0])}{reason[1..]} (observation from the picture and timing).");
                        untested++;
                        break;
                    }
                    if (time.Still >= need)
                    {
                        // Too little of its time is left: wait, with no input, for it to move on and come round again.
                        var change = SlideChange(viewport, box);
                        await QuietAsync(viewport, current.Cursor, time.Left + 1, () => SlideMoved(viewport, box, change), token)
                            .ConfigureAwait(false);
                        current = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
                        var (again, more, _) = await SlideBackAsync(viewport, current, box, [row], progress, token).ConfigureAwait(false);
                        current = await VerifyAsync(viewport, again.Cursor, token).ConfigureAwait(false);
                        seconds = (seconds ?? 0) + time.Left + (more ?? 0);
                    }
                }
                var waited = seconds is { } wait ? $"the recorder waited {wait:0.0} s, with no input, for the slide or page that holds it" : null;
                if (viewport.Shown(row) is null)
                {
                    row.Swipe.Add(opening + (waited is null ? "it was not shown on screen" : $"{waited}, and it was not shown again") +
                        ", so it was not swiped to (observation from the tree).");
                    break;
                }
                var check = await SwipeCheckAsync(viewport, current, row, opening + (waited is null ? "" : waited + "; "),
                    AndroidExplorerRules.SwipeToShown, "to reach a slide the swipes had not reached", token)
                    .ConfigureAwait(false);
                current = check.Current;
                if (check.Reached)
                {
                    reached++;
                    row.Swiped();
                    row.Swipe.Add(check.Line);
                    break;
                }
                if (!check.MovedOn)
                {
                    row.Swipe.Add(check.Line);
                    break;
                }
                perInput = check.Inputs > 0 ? Math.Max(perInput ?? 0, check.Seconds / check.Inputs) : perInput;
                if (attempt == 1)
                {
                    row.SwipeUntested(PageMovedOnReason);
                    row.Swipe.Add(check.Line);
                    untested++;
                }
                earlier = check.Line;
            }
        }
        return (current, $"After the pass, {due.Length} {(due.Length == 1 ? "target" : "targets")} on a slide or page the swipes did not " +
            $"reach {(due.Length == 1 ? "was" : "were")} checked again once shown: {reached} reached by swipe" +
            (untested == 0 ? "" : $", and {untested} not tested by swipe, as {(untested == 1 ? "its" : "their")} slide or page did not " +
                "stay shown for as long as the check takes") + "; see each target's details.");
    }

    /// <summary>
    /// One try of the check after the swipe pass for <paramref name="row"/>, whose slide or page is shown: Explore by
    /// Touch on it, a swipe left and a swipe right, each read as soon as its result is shown. <c>MovedOn</c> is true when
    /// the check failed after its slide or page moved on, by the picture or by the tree; <c>Line</c> says what was seen.
    /// </summary>
    private async Task<SwipeCheck> SwipeCheckAsync(InvestigationViewport viewport, AndroidInteractionSnapshot current, Finding row,
        string how, string rule, string reason, CancellationToken token)
    {
        var box = row.Candidate.Item.Boxes[0];
        var change = SlideChange(viewport, box);
        // The time the inputs that gave a result took, for the next try's estimate: an input that gave none waited longer.
        var from0 = _preview.Current.Frame?.ShownPhoneNanoseconds ?? 0;
        var inputs = 0;
        long timed = from0;
        void Answered()
        {
            inputs++;
            timed = _preview.Current.Frame?.ShownPhoneNanoseconds ?? timed;
        }
        bool Moved(AndroidInteractionSnapshot now) => SlideMoved(viewport, box, change) || viewport.Shown(row) is null;
        SwipeCheck Done(AndroidInteractionSnapshot now, bool hit, string line, bool moved) =>
            new(now, hit, line, moved, inputs, Math.Max(0, timed - from0) / 1e9);
        const string MovedOnNote = " Its slide or page moved on during the check (observation from the picture and tree).";

        var shown = viewport.Shown(row)!;
        var key = viewport.StopKey(shown, current.App.Items!.Nodes);
        var touched = await RecoverFocusAsync(viewport, current, [key], true, rule, token, quick: true).ConfigureAwait(false);
        if (touched is not { Landed: true, Point: var point } landed)
        {
            var now = touched?.Current ?? current;
            var moved = Moved(now);
            return Done(now, false, how + "Explore by Touch on it did not verifiably put TalkBack's focus there, so it was not swiped to " +
                "(observation from the events and tree)." + (moved ? MovedOnNote : ""), moved);
        }
        Answered();
        how += $"Explore by Touch at ({point.X}, {point.Y}) put TalkBack's focus on it";
        var left = await SwipeStepAsync(viewport, landed.Current, false, false, $"to the item before it, {reason}", rule, token, quick: true).ConfigureAwait(false);
        current = left.Current;
        var nodes = current.App.Items!.Nodes;
        if (left.Hit is not null || left.Hidden is not null)
        {
            Answered();
        }
        if (left.Hit is not { } from || viewport.StopKey(from.Node, nodes) == key)
        {
            if (left.Hidden is { } off && viewport.StopKey(off.Node, nodes) != key)
            {
                return Done(current, false, $"{how}, and a swipe left moved it to {AndroidTalkBackExploration.ItemLabel(off.Node)} " +
                    $"(event {off.Event}), which Android reported as not visible on screen in the tree read after it (tree {off.Tree}), " +
                    "so it was not swiped to (observation from the events and tree)." + MovedOnNote, true);
            }
            var moved = Moved(current);
            return Done(current, false, how + (left.Sent ? ", and a swipe left moved the focus to no other item" : ", and the swipe left was not sent") +
                ", so it was not swiped to (observation from the events and tree)." + (moved ? MovedOnNote : ""), moved);
        }
        how += $" and a swipe left moved it to {AndroidTalkBackExploration.ItemLabel(from.Node)} (event {from.Event})";
        var right = await SwipeStepAsync(viewport, current, true, false, $"back to it, {reason}", rule, token, quick: true).ConfigureAwait(false);
        current = right.Current;
        if (right.Hit is not null || right.Hidden is not null)
        {
            Answered();
        }
        nodes = current.App.Items!.Nodes;
        if (right.Hit is { } to && viewport.StopKey(to.Node, nodes) == key)
        {
            // The check is told first, then the swipe of it that reached the target, so the line does not read as the pass's.
            return Done(current, true, $"{how}, and a swipe right moved it back to the matched Android node, so the check's " +
                $"swipe right reached it; accessibility focus (event {to.Event}, tree {to.Tree}). The touch and the left swipe are " +
                "not counted as reaching it (observation from the events and trees).", false);
        }
        if (right.Hidden is { } gone && viewport.StopKey(gone.Node, nodes) == key)
        {
            var where = "the swipe right of the check after the pass";
            if (row.SwipedHidden(where))
            {
                row.Swipe.Add($"Reached on {where} only while Android reported it as not visible on screen; accessibility focus " +
                    $"(event {gone.Event}, tree {gone.Tree}). A user can reach it there but not see it, so it is not counted as reached " +
                    "(observation from the event and tree).");
            }
            return Done(current, false, $"{how}, and the swipe right from there brought the focus back to it (event {gone.Event}) only " +
                $"once Android reported it as not visible on screen (tree {gone.Tree}) (observation from the events and trees)." + MovedOnNote, true);
        }
        var away = Moved(current);
        return Done(current, false, how + ", and the swipe right from there moved the focus " + (right.Hit is { } other ?
            $"to {AndroidTalkBackExploration.ItemLabel(other.Node)} (event {other.Event}), not to it" : "nowhere verifiable") +
            " (observation from the events and trees)." + (away ? MovedOnNote : ""), away);
    }

    /// <summary>
    /// One TalkBack swipe: whether it was sent, and the new TalkBack focus it verifiably moved to, on an item shown on
    /// screen (<c>Hit</c>) or on one Android reports as not visible (<c>Hidden</c>), if any.
    /// </summary>
    private readonly record struct SwipeStep(AndroidInteractionSnapshot Current, bool Right, bool Sent,
        (AndroidTreeNode Node, long Event, long Tree, FocusMatch Moved)? Hit,
        (AndroidTreeNode Node, long Event, long Tree, FocusMatch Moved)? Hidden);

    private async Task<SwipeStep> SwipeStepAsync(InvestigationViewport viewport, AndroidInteractionSnapshot current, bool right,
        bool compareLayer, string purpose, string rule, CancellationToken token, bool quick = false)
    {
        var before = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
        var reply = await SendSwipeAsync(before, right, Decide(AndroidExplorerRecords.TestingBySwipe, rule, purpose), token).ConfigureAwait(false);
        if (reply.Status != "dispatched" || reply.Started <= 0)
        {
            if (UnsafeReply(reply))
            {
                throw new InvestigationStop(InputProblem(reply.Status) + " Remaining input was not sent.");
            }
            return new(before, right, false, null, null);
        }
        _lastAction = $"TalkBack swipe {(right ? "right" : "left")} {purpose}";
        _lastWay = (_lastAction, right ? 1 : -1);
        var after = quick ? await QuickSettleAsync(viewport, before, (read, seen) =>
                VerifiedFocus(read, before, seen, reply.Started, explore: true, allowHover: false, compareLayer: compareLayer) is not null ||
                HiddenFocus(read, before, seen, reply.Started, explore: true, compareLayer: compareLayer) is not null, token).ConfigureAwait(false) :
            await SettledAsync(viewport, before, token).ConfigureAwait(false);
        var events = Events(before);
        var hit = VerifiedFocus(after, before, events, reply.Started, explore: true, allowHover: false, compareLayer: compareLayer);
        var previous = before.App.Items!.Nodes.Where(node => node.AccessibilityFocused).Take(2).ToArray();
        bool Same(AndroidTreeNode node) => previous.Length == 1 &&
            viewport.StopKey(node, after.App.Items!.Nodes) == viewport.StopKey(previous[0], before.App.Items!.Nodes);
        if (hit is { } stop)
        {
            return new(after, right, true, Same(stop.Node) ? null : hit, null);
        }
        var offScreen = HiddenFocus(after, before, events, reply.Started, explore: true, compareLayer: compareLayer);
        return new(after, right, true, null, offScreen is { } off && !Same(off.Node) ? offScreen : null);
    }

    private async Task<CompanionNavigationReply> SendSwipeAsync(AndroidInteractionSnapshot start, bool right, AndroidInputDecision decision,
        CancellationToken token)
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
            var reply = await StepAsync(right ? AndroidExplorerRecords.SwipeNext : AndroidExplorerRecords.SwipePrevious, null, null,
                null, null, decision, () => _investigationSwipe!(right, start.Scope, timeout.Token)).ConfigureAwait(false);
            Sending(reply.Started);
            token.ThrowIfCancellationRequested();
            return reply;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InvestigationStop("The swipe timed out and might have delivered input. No further input was requested.");
        }
    }
}
