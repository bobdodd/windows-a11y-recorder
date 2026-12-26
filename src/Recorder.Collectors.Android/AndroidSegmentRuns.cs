using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// One mapped segment of a long screen past the first, tested on its own (stage 3, steps 5 and 6 of
/// docs/architecture/android-screen-understanding-plan.md): what the model saw on the picture mapping took there, which of
/// its proposals are tested here and which are the same as one seen more whole on another segment, the proposals matched
/// to the tree once the list was scrolled back there, and the results of Explore by Touch and direct touch there.
/// </summary>
public sealed record AndroidSegmentVisit(int Number, AndroidScreenDiscovery Discovery)
{
    /// <summary>The proposals tested on this segment, by their place in the model's list.</summary>
    public IReadOnlySet<int> Kept { get; init; } = new HashSet<int>();

    /// <summary>
    /// The proposals that are the same as one seen more whole on another segment, by their place in the model's list,
    /// with that segment in words, such as "segment 3": they are tested there.
    /// </summary>
    public IReadOnlyDictionary<int, string> Elsewhere { get; init; } = new Dictionary<int, string>();

    /// <summary>The proposals matched to the tree read once the list was scrolled back to this segment; null before.</summary>
    public AndroidProposalTreeReport? Rematch { get; init; }

    /// <summary>The results of testing on this segment, with later visits' merged in; null when it was not tested.</summary>
    public AndroidInvestigationReport? Input { get; init; }

    /// <summary>Why this segment's targets were not tested, or not all of them, when they were not.</summary>
    public string? InputUnavailable { get; init; }

    /// <summary>How the recorder scrolled the list to this segment on each visit, in words. This input is setup.</summary>
    public IReadOnlyList<string> Placing { get; init; } = [];

    /// <summary>True once nothing is left to test on this segment.</summary>
    public bool Done { get; init; }

    /// <summary>The taps planned here but not sent, as when a tap went to a screen Back cannot return from.</summary>
    internal IReadOnlySet<int> Pending { get; init; } = new HashSet<int>();

    /// <summary>The methods that had not begun here when a check that the screen was still under test stopped testing.</summary>
    internal AndroidInvestigationPasses PendingPasses { get; init; }

    /// <summary>The snapshot mapping read the segment from, which the list is scrolled back to.</summary>
    internal AndroidInteractionSnapshot? Shot { get; init; }
}

public static class AndroidSegmentRuns
{
    /// <summary>
    /// The methods left for a later visit once testing stopped early, given the methods <paramref name="pending"/> for
    /// this visit and the methods <paramref name="reported"/> as not begun when it stopped. None when nothing can be run
    /// later (<paramref name="dropped"/>), and on a <paramref name="resumed"/> visit that made no progress: one that ran
    /// methods left and began none of them, or one that only sent the taps left, which runs no method of its own. Those
    /// taps are kept as pending taps; were its direct touch pass kept as a method left, the next visit would send all of
    /// the taps again, and a tap that leaves the screen would keep it going back and forth between the two kinds of
    /// visit without end. There is no limit on visits: each later visit either begins a method left or ends them.
    /// </summary>
    internal static AndroidInvestigationPasses MethodsLeft(bool resumed, AndroidInvestigationPasses pending,
        AndroidInvestigationPasses reported, bool dropped) =>
        dropped || resumed && (pending == AndroidInvestigationPasses.None || reported == pending) ? AndroidInvestigationPasses.None : reported;

    /// <summary>
    /// What a manual stop leaves for a later visit, which is made in this run or, when the run ended there, in the next
    /// recording of the exploration: the stop keeps every result the visit got, and only what it did not reach is left.
    /// A visit that only sends taps left leaves the ones of <paramref name="wanted"/> it did not send. Any other leaves
    /// the methods it was asked to run, <paramref name="requested"/>, that had not begun; the method that was running is
    /// not run again. When direct touch had begun, the taps it had not sent are left; when it had not, it is among the
    /// methods left, and the later visit sends every tap. There is no limit here: each stop is the tester's.
    /// </summary>
    internal static (HashSet<int> Taps, AndroidInvestigationPasses Passes) LeftAtStop(bool tapsOnly, AndroidInvestigationPasses requested,
        AndroidInvestigationPasses begun, IEnumerable<int> wanted, IEnumerable<int> sent)
    {
        var untried = wanted.Except(sent).ToHashSet();
        if (tapsOnly)
        {
            return (untried, AndroidInvestigationPasses.None);
        }
        var notBegun = requested & ~begun;
        return notBegun.HasFlag(AndroidInvestigationPasses.DirectTouch) ? ([], notBegun) : (untried, notBegun);
    }

    /// <summary>The place a segment's testing begins at, in the words of the setup steps that scroll the list there.</summary>
    internal static string Place(int segment) => $"where mapping read segment {segment}";

    /// <summary>
    /// Which way to scroll to segment <paramref name="segment"/>, counted from 1, from the words of the items in view: the
    /// mapped segment that shares the most of them, alone, is where the list is, so the way is forward when that segment
    /// is before the goal and back when after it. Null when no single segment shares the most, or it is the goal.
    /// </summary>
    internal static bool? Way(IReadOnlyList<HashSet<(string?, string?, string?, string?)>> segments, int segment,
        HashSet<(string?, string?, string?, string?)> words)
    {
        var shared = segments.Select(seen => seen.Count(words.Contains)).ToArray();
        if (shared.Length < segment || shared.Max() is var most && most == 0 || shared.Count(count => count == most) != 1)
        {
            return null;
        }
        var at = Array.IndexOf(shared, most) + 1;
        return at == segment ? null : at < segment;
    }

    /// <summary>
    /// For a later segment's summary when nothing was tested on the first segment, as when the model saw no targets there:
    /// TalkBack swipe and Tab, which run from the start of the screen with that testing, did not run.
    /// </summary>
    public const string SwipeAndTabNotRun = "not run: they run once for the whole screen, from its start, with the testing of the " +
        "first segment, and nothing was tested on the first segment.";

    /// <summary>
    /// For a later segment's summary: TalkBack swipe and Tab run once for the whole screen, from its start, as they move
    /// into content off screen and the list scrolls with them, and how their stops are tied to this segment's targets.
    /// When nothing was tested on the first segment they did not run, and <see cref="SwipeAndTabNotRun"/> says so.
    /// </summary>
    public const string SwipeAndTab = "run once for the whole screen, from its start, as far as they scrolled the list; see the " +
        "first segment's results for the passes. A stop is tied to a target here by its item's row in the list, where Android " +
        "gave it and mapping trusted it, or by words and kind that no other item of the mapped screen has.";

    /// <summary>
    /// A later segment with the swipe and Tab results of the passes run from the start of the screen,
    /// <paramref name="first"/>, given to its targets: a stop is on a target when they have the same identity apart from
    /// where they are on screen and either the same row of the mapped list, where Android gave both one that mapping
    /// trusted, or an identity that only one node of <paramref name="stitched"/>, the stitched screen, has. A list reuses
    /// its rows as it scrolls, so the same words in another item are another target. A target that cannot be told apart
    /// that way is unclear for the method; one that can, which a pass that ran to its end did not reach, is not reached.
    /// </summary>
    internal static AndroidSegmentVisit Credit(AndroidSegmentVisit segment, AndroidInvestigationReport first,
        IReadOnlyList<AndroidStitchedNode> stitched)
    {
        if (segment.Input is not { } input)
        {
            return segment;
        }
        var counts = stitched.GroupBy(node => AndroidListPlace.Identity(node.Node)).ToDictionary(group => group.Key, group => group.Count());
        var findings = input.Findings.Select(finding =>
        {
            if (finding.ProposalIndex is not { } index || !segment.Kept.Contains(index))
            {
                return finding;
            }
            input.ListPlaces.TryGetValue(index, out var place);
            var swipe = Outcome(AndroidInvestigationPasses.Swipe, "swipe", "accessibility", place);
            var tab = Outcome(AndroidInvestigationPasses.Tab, "Tab", "input", place);
            return finding with
            {
                Swipe = [swipe.Line], SwipeOutcome = swipe.Outcome, SwipeReason = swipe.Reason,
                Tab = [tab.Line], TabOutcome = tab.Outcome, TabReason = tab.Reason
            };
        }).ToArray();
        return segment with { Input = input with { Findings = findings } };

        (AndroidReachOutcome Outcome, string? Reason, string Line) Outcome(AndroidInvestigationPasses method, string pass, string focus,
            AndroidListPlace? place)
        {
            (AndroidReachOutcome, string?, string) Unreached(AndroidReachOutcome outcome, string reason) =>
                (outcome, reason, $"{AndroidInvestigationSummary.Word(outcome)}: {reason}.");
            if (!first.PassesBegun.HasFlag(method))
            {
                return Unreached(AndroidReachOutcome.NotRun, $"the {pass} pass from the start of the screen did not run");
            }
            if (place is null)
            {
                return Unreached(AndroidReachOutcome.NoTreeMatch, $"no clear Android tree match, so a {pass} stop could not be tied to it");
            }
            var unique = counts.TryGetValue(place.Key, out var count) && count == 1;
            var tied = place.Row is null && !unique ? null : first.ListStops.Where(stop => stop.Method == method && Same(stop.Place, place, unique))
                .ToArray();
            if (tied is null)
            {
                return Unreached(AndroidReachOutcome.Unclear, "other items of the mapped screen have the same words and kind, and Android gave " +
                    $"no row in the list that mapping trusted, so a {pass} stop could not be tied to it");
            }
            var how = place.Row is { } row && tied.Any(stop => stop.Place.Row == row) ?
                $"its item's place in the list ({row}), which Android gave and mapping trusted" :
                "its words and kind, which no other item of the mapped screen has";
            if (tied.FirstOrDefault(stop => stop.Shown) is { } reached)
            {
                return (AndroidReachOutcome.Reached, null, $"Reached on {reached.Where} of the passes from the start of the screen, as they " +
                    $"scrolled the list; {focus} focus (event {reached.Event}, tree {reached.Tree}). The stop is tied to this target by {how} " +
                    "(inference from the trees).");
            }
            if (tied.FirstOrDefault() is { } hidden)
            {
                return (AndroidReachOutcome.ReachedHidden, $"reached on {hidden.Where} only while Android reported it as not visible on screen",
                    $"Reached on {hidden.Where} of the passes from the start of the screen only while Android reported it as not visible on " +
                    $"screen; {focus} focus (event {hidden.Event}, tree {hidden.Tree}). A user can reach it there but not see it, so it is not " +
                    $"counted as reached. The stop is tied to this target by {how} (inference from the trees).");
            }
            return first.PassesCompleted.HasFlag(method) ?
                Unreached(AndroidReachOutcome.NotReached, $"the {pass} pass from the start of the screen ran to its end without reaching it") :
                Unreached(AndroidReachOutcome.NotRun, $"the {pass} pass from the start of the screen stopped before its end without reaching it");
        }
    }

    /// <summary>
    /// True when a stop at <paramref name="stop"/> was on the target at <paramref name="target"/>: the same identity, and the
    /// same row of the mapped list where both have one, or, where either has none, an identity no other node of the
    /// stitched screen has (<paramref name="unique"/>).
    /// </summary>
    internal static bool Same(AndroidListPlace stop, AndroidListPlace target, bool unique) =>
        stop.Key == target.Key && (stop.Row is { } row && target.Row is { } other ? row == other : unique);
}

/// <summary>
/// Where a node is, told apart in a way that holds wherever its list has scrolled: its identity apart from where it is on
/// screen and which window it is in, and, in an item of the mapped list, that item's row and column with the node's place
/// in it, where Android gave them and mapping trusted that position; null otherwise.
/// </summary>
internal sealed record AndroidListPlace(AndroidTalkBackExploration.NodeKey Key, string? Row)
{
    private static readonly AndroidNodeBounds Nowhere = new(0, 0, 0, 0);

    internal static AndroidTalkBackExploration.NodeKey Identity(AndroidAccessibilityNode node) =>
        AndroidTalkBackExploration.NodeKey.Of(node) with { WindowId = 0, Package = null, Bounds = Nowhere };
}

/// <summary>
/// A TalkBack swipe or Tab stop on a mapped screen: the method, where the item it was on is, the input that reached it in
/// words, such as "swipe 9 (right)", Android's focus event and the tree read after it, and whether Android reported the
/// node as visible on screen.
/// </summary>
internal sealed record AndroidListStop(AndroidInvestigationPasses Method, AndroidListPlace Place, string Where, long Event, long Tree,
    bool Shown);

public sealed partial class AndroidInteractionExploration
{
    /// <summary>
    /// After the model read the first segment of a mapped screen, whether or not it saw any targets there: the model
    /// reads each placed segment past it, on the picture mapping took there, and the targets seen on more than one
    /// segment are merged (stage 3, step 5). Returns the segments past the first, and the first segment's proposals that
    /// are tested on a segment further on. A segment that was not placed, or has no picture lined up with the phone's
    /// screen, is not read, and says why.
    /// </summary>
    private async Task<(IReadOnlyList<AndroidSegmentVisit> Segments, IReadOnlyDictionary<int, string> FirstElsewhere)> SegmentSightsAsync(
        AndroidScreenNode screen, AndroidScreenMap? map, AndroidScreenDiscovery first, AndroidInteractionSnapshot start,
        Func<AndroidInteractionSnapshot, CancellationToken, Task<AndroidScreenDiscovery>> discover, Func<string, bool> marker,
        IProgress<string>? progress, string tag, CancellationToken token)
    {
        if (map is not { Stitch: { } stitch, Target: not null, Pieces.Count: > 1 } || first.Proposals is not { } proposals ||
            start.Frame is not { } startFrame)
        {
            return ([], new Dictionary<int, string>());
        }
        // The first segment's items may have come back a few pixels from where they were; its proposals are placed from there.
        var sights = new List<AndroidSegmentSight>
        {
            new(1, proposals, startFrame.Width, startFrame.Height, map.Pieces[0].Target.Bounds, -(map.BackShift?.X ?? 0),
                -(map.BackShift?.Y ?? 0)) { Moves = Moves(start, map.Pieces[0].Target, first.Tree, proposals.Count) }
        };
        var segments = new List<AndroidSegmentVisit>();
        foreach (var piece in map.Pieces.Skip(1))
        {
            token.ThrowIfCancellationRequested();
            var placed = stitch.Segments.FirstOrDefault(segment => segment.Number == piece.Number && segment.Found is null);
            if (placed is not { Placed: true, OffsetX: { } x, OffsetY: { } y })
            {
                segments.Add(new(piece.Number, new(null, null, "The model did not read this segment, because it could not be placed in " +
                    "the stitched screen, so its targets could not be told apart from the other segments'.")) { Done = true });
                continue;
            }
            if (piece.Shot is not { HasScreenCoordinates: true, Frame: { } frame } shot)
            {
                segments.Add(new(piece.Number, new(null, null, "The model did not read this segment, because mapping kept no picture of " +
                    "it lined up with the phone's screen.")) { Done = true });
                continue;
            }
            progress?.Report($"Asking the model about segment {piece.Number} of {screen.Name}, from the picture mapping took there.");
            marker($"Recorder app exploration {tag}: asking the model about segment {piece.Number} of {screen.Name}, from mapping's picture.");
            var seen = await discover(shot, token).ConfigureAwait(false) with { Frame = frame };
            segments.Add(new(piece.Number, seen) { Shot = shot, Done = seen.Proposals is not { Count: > 0 } || seen.Tree is null });
            if (seen.Proposals is { Count: > 0 } found && seen.Tree is not null)
            {
                sights.Add(new(piece.Number, found, frame.Width, frame.Height, piece.Target.Bounds, x, y)
                {
                    Moves = Moves(shot, piece.Target, seen.Tree, found.Count)
                });
            }
        }
        var merged = AndroidSegmentTargets.Merge(sights);
        static Dictionary<int, string> Elsewhere(IReadOnlyList<AndroidSegmentTarget> targets) => targets
            .Where(target => !target.Kept).ToDictionary(target => target.Proposal, target => $"segment {target.SameAs!.Segment}");
        for (var at = 1; at < sights.Count; at++)
        {
            var place = segments.FindIndex(segment => segment.Number == sights[at].Number);
            var kept = merged[at].Where(target => target.Kept).Select(target => target.Proposal).ToHashSet();
            segments[place] = segments[place] with
            {
                Kept = kept, Elsewhere = Elsewhere(merged[at]), Done = kept.Count == 0,
                InputUnavailable = kept.Count == 0 ? "Every target the model saw on this segment is the same as one seen more whole on " +
                    "another segment, where it was tested, so nothing was tested here." : null
            };
        }
        // Each segment the model did not read says why. The list is changed by place, not while it is enumerated.
        for (var at = 0; at < segments.Count; at++)
        {
            if (segments[at] is { Discovery.Proposals: null, InputUnavailable: null } segment)
            {
                segments[at] = segment with { InputUnavailable = segment.Discovery.Problem ?? "The model's reading was not available." };
            }
        }
        return (segments, Elsewhere(merged[0]));
    }

    /// <summary>
    /// The visit with the swipe and Tab results of the passes run from the start of the screen given to the targets of its
    /// segments further down; see <see cref="AndroidSegmentRuns.Credit"/>.
    /// </summary>
    private static AndroidScreenVisit Credited(AndroidScreenVisit visit) =>
        visit is { Segments.Count: > 0, Input: { } first, Map.Stitch: { } stitch } ?
            visit with { Segments = visit.Segments.Select(segment => AndroidSegmentRuns.Credit(segment, first, stitch.Nodes)).ToArray() } :
            visit;

    /// <summary>
    /// For each proposal, whether the node it was matched to lies inside the container in the snapshot's tree, by its
    /// parents; null where it has no single matched node or the container is not found.
    /// </summary>
    private static IReadOnlyList<bool?> Moves(AndroidInteractionSnapshot snapshot, AndroidScrollTarget container,
        AndroidProposalTreeReport? tree, int count)
    {
        var moves = new bool?[count];
        if (snapshot.App.Items?.Nodes is not { } nodes || tree is null ||
            AndroidScrollContainers.Locate(nodes, container, exactBounds: false) is not { } list)
        {
            return moves;
        }
        var byIndex = nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        for (var at = 0; at < count && at < tree.Matches.Count; at++)
        {
            if (tree.Matches[at] is not { Kind: AndroidProposalTreeMatchKind.Matched, Candidates: [{ Item.NodeIndex: { } index }] } ||
                !byIndex.TryGetValue(index, out var node))
            {
                continue;
            }
            var inside = false;
            var seen = new HashSet<int>();
            for (var up = node.Parent; up is { } parent && seen.Add(parent) && byIndex.TryGetValue(parent, out var above); up = above.Parent)
            {
                if (parent == list.Index)
                {
                    inside = true;
                    break;
                }
            }
            moves[at] = inside || node.Index == list.Index;
        }
        return moves;
    }

    /// <summary>
    /// Tests each segment past the first of a mapped screen that still has targets left (stage 3, step 6). TalkBack is
    /// turned off, as it takes a one-finger drag for touch exploration and only measured drags can bring the list back to
    /// where mapping read the segment; the list is scrolled there and checked against mapping's tree and picture there,
    /// the segment's proposals are matched to the tree, and Explore by Touch and direct touch test the targets kept for it.
    /// A tap that leaves the screen for one Back cannot return from leaves the segment's remaining taps for a later visit,
    /// as on the first segment. Once the segments are done, the list is scrolled back to the start. A visit that tests
    /// none of the segments left makes no progress, so they are finished untested, with the reason.
    /// </summary>
    private async Task<(AndroidScreenVisit Visit, AndroidWindowAppearance? Appeared)> SegmentsAsync(AndroidScreenNode screen,
        AndroidScreenVisit visit, Navigator navigator, IAndroidExplorerInputs modes,
        Func<AndroidInteractionSnapshot, IReadOnlyList<AndroidVisionProposal>, CancellationToken, Task<AndroidProposalTreeReport?>> rematch,
        string package, Func<string, bool> marker, IProgress<string>? progress, string tag, Action touched, CancellationToken token)
    {
        var graph = navigator.Graph;
        var segments = visit.Segments.ToList();
        if (visit.Map is not { Target: { } target } map || AndroidTestedList.Of(map) is not { } list)
        {
            screen.SegmentsPending = false;
            return (visit, null);
        }
        var within = screen.Relation == AndroidScreenRelation.Overlay ? screen.Panel : null;
        var panelNode = within is null ? null : screen.PanelNode;
        AndroidWindowAppearance? appeared = null;
        var advanced = false;
        var left = false;
        var screenMap = map;
        // The words mapping saw in the list on each segment, for the way to a segment where Android gives no item positions.
        var segmentWords = map.Pieces.Select(piece => AndroidScrollMovement.Words(piece.Nodes, piece.Target)).ToArray();
        list = list with { SegmentWords = segmentWords };
        try
        {
            for (var at = 0; at < segments.Count && !left; at++)
            {
                var segment = segments[at];
                if (segment.Done || segment.Shot is not { } shot || segment.Discovery.Proposals is not { } proposals)
                {
                    continue;
                }
                var (here, onScreen) = await LocateAsync(graph, package, token).ConfigureAwait(false);
                if (here is null || !ReferenceEquals(onScreen, screen))
                {
                    left = true;
                    break;
                }
                touched();
                if (await TalkBackOffAsync(modes, Decide(AndroidExplorerRecords.ScrollingToSegment, AndroidExplorerRules.ModesForPass,
                    "to scroll the list to a segment to test"), token).ConfigureAwait(false) is { } off)
                {
                    segments[at] = segment with { Done = true, InputUnavailable = "The recorder could not scroll the list to this segment, " +
                        $"because TalkBack could not be turned off for the drags that bring it there: {off}" };
                    advanced = true;
                    continue;
                }
                await _modeSettle(token).ConfigureAwait(false);
                var number = segment.Number;
                progress?.Report($"Scrolling {screen.Name} to segment {number}, where mapping read it. Leave the phone untouched.");
                marker($"Recorder app exploration {tag}: scrolling {screen.Name} to segment {number}; this input is setup, not test evidence.");
                AndroidInteractionSnapshot placed;
                try
                {
                    if (Capture() is not { App.Items: not null } now)
                    {
                        left = true;
                        break;
                    }
                    var place = await ListToStartAsync(now, now, target, map.Axis, token, shot, AndroidSegmentRuns.Place(number),
                        words => AndroidSegmentRuns.Way(segmentWords, number, words)).ConfigureAwait(false);
                    var inputs = place.Inputs == 1 ? "1 setup input" : $"{place.Inputs} setup inputs";
                    if (!place.AtStart)
                    {
                        segments[at] = segment with
                        {
                            Done = true, Placing = [.. segment.Placing, $"After {inputs}, the items mapping read on segment {number} were not where " +
                                "they were then (observation from the tree and picture)" +
                                (place.Turned ? "; the steps went past it, as each step moves the list a whole step, so the way turned" : "") +
                                (place.WrongWay is { } wrong ? $"; the last step moved the list the other way: {wrong}" : "") +
                                $".{StepsSent(place.Steps)}"],
                            InputUnavailable = "The recorder could not scroll the list back to where mapping read this segment, so its targets " +
                                "were not tested: input sent there would not be at the places the model saw."
                        };
                        advanced = true;
                        continue;
                    }
                    placed = place.Current;
                    segments[at] = segment = segment with
                    {
                        Placing = [.. segment.Placing, place.Inputs == 0 ? $"The items mapping read on segment {number} were already where they " +
                            "were then, so no input was sent to scroll the list (observation from the tree and picture)." :
                            $"The recorder scrolled the list to segment {number} with {inputs}, and the items mapping read there were where " +
                            $"they were then (observation from the tree and picture). This input is setup, not test evidence.{StepsSent(place.Steps)}"]
                    };
                    if (place.RanOn is { } ranOn)
                    {
                        segments[at] = segment = segment with { Placing = [.. segment.Placing, ranOn] };
                    }
                }
                catch (MapStop stop)
                {
                    segments[at] = segment with
                    {
                        Placing = [.. segment.Placing, "The scroll to this segment stopped: " + stop.End switch
                        {
                            AndroidMapEnd.PhysicalInput => "physical phone input was detected.",
                            AndroidMapEnd.LeftScreen => "the active Android app or window changed.",
                            AndroidMapEnd.LongPressed => $"a scroll step was taken as a long press ({stop.Detail ?? "no detail"}).",
                            _ => $"the phone app could not scroll the list ({stop.Detail ?? "no answer"}).",
                        } + StepsSent(_listReturnSteps)]
                    };
                    left = true;
                    break;
                }
                var tree = await rematch(placed, proposals, token).ConfigureAwait(false);
                if (tree is null)
                {
                    segments[at] = segment with { Done = true, InputUnavailable = "The model's proposals for this segment could not be matched " +
                        "to the tree read once the list was back there, so they were not tested." };
                    advanced = true;
                    continue;
                }
                var firstRun = segment.Input is null;
                var passes = firstRun ? AndroidInvestigationPasses.ExploreByTouch | AndroidInvestigationPasses.DirectTouch :
                    segment.PendingPasses != AndroidInvestigationPasses.None ? segment.PendingPasses : AndroidInvestigationPasses.DirectTouch;
                var wanted = firstRun || segment.PendingPasses != AndroidInvestigationPasses.None ? segment.Kept : segment.Pending;
                var full = AndroidProposalInputPlan.Build(placed, proposals, tree) with { ProposalFrame = segment.Discovery.Frame };
                var plan = full with
                {
                    Candidates = full.Candidates.Where(candidate => candidate.ProposalIndex is { } index && wanted.Contains(index) &&
                        (passes != AndroidInvestigationPasses.DirectTouch || candidate.Tap)).ToArray()
                };
                if (plan.Candidates.Count == 0)
                {
                    segments[at] = segment with { Done = true, InputUnavailable = firstRun ? plan.Coverage + " No phone input was sent here." :
                        "The remaining taps here could not be matched to the screen again." };
                    advanced = true;
                    continue;
                }
                var report = await InvestigateFromAsync(placed, (_, _) => Task.FromResult(plan), marker, progress, token, passes: passes,
                    host: navigator, list: list with { Segment = number }).ConfigureAwait(false);
                advanced = true;
                if (report.ListViews.Count > 0 && screenMap is { Pieces.Count: > 0, LayoutStep: null })
                {
                    IReadOnlyList<AndroidListView> views = [.. screenMap.Tested, .. report.ListViews];
                    screenMap = screenMap with { Tested = views, Stitch = AndroidScreenStitch.Build(screenMap.Pieces, screenMap.Axis, views) };
                }
                var planned = plan.Candidates.Where(candidate => candidate.Tap && candidate.Item.Enabled != false)
                    .Select(candidate => candidate.ProposalIndex).OfType<int>().ToHashSet();
                var sent = report.Findings.Where(finding => finding.TouchOutcome != AndroidTouchOutcome.NotRun)
                    .Select(finding => finding.ProposalIndex).OfType<int>();
                var navigated = navigator.ResumesLater || navigator.Unconfirmed is not null;
                // As on the first segment: a visit that sent none of the taps planned made no progress, so they are left untried.
                var stalled = !planned.Intersect(sent).Any();
                var pending = navigated && !stalled ? planned.Except(sent).ToHashSet() : [];
                // As on the first segment (see MethodsLeft).
                var passesLeft = AndroidSegmentRuns.MethodsLeft(!firstRun, segment.PendingPasses, report.PassesLeft, appeared is not null);
                // A manual stop keeps what this segment got and leaves the rest for a later visit (see LeftAtStop).
                var stopped = token.IsCancellationRequested && report.Appeared is null && appeared is null;
                if (stopped)
                {
                    var tapsOnly = !firstRun && segment.PendingPasses == AndroidInvestigationPasses.None;
                    (pending, passesLeft) = AndroidSegmentRuns.LeftAtStop(tapsOnly, passes, report.PassesBegun,
                        tapsOnly ? segment.Pending : planned, sent);
                }
                segments[at] = segment = segment with
                {
                    Input = firstRun ? report : Merge(segment.Input!, report, passes, LaterIn(visit)),
                    Rematch = segment.Rematch ?? tree,
                    Pending = pending,
                    PendingPasses = passesLeft,
                    Done = pending.Count == 0 && passesLeft == AndroidInvestigationPasses.None
                };
                if (report.Appeared is not null)
                {
                    appeared = report.Appeared;
                    left = true;
                }
                left |= navigated;
                if (stopped)
                {
                    // Nothing more is sent once the tester stops; the segments not reached are left as they were.
                    left = true;
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A stop between segments, or while scrolling to one, keeps what the segments before it got.
            left = true;
        }
        if (!left)
        {
            // Back to the start once the segments are tested, so the screen is as mapping left it for what follows.
            var (here, onScreen) = await LocateAsync(graph, package, token).ConfigureAwait(false);
            if (here is not null && ReferenceEquals(onScreen, screen))
            {
                marker($"Recorder app exploration {tag}: scrolling {screen.Name} back to the start; this input is setup, not test evidence.");
                var (_, toStart) = await ToStartAsync(here, within, token, panelNode).ConfigureAwait(false);
                if (toStart.Count > 0)
                {
                    marker($"Recorder app exploration {tag}: the scroll back to the start ended.{StepsSent(toStart)}");
                }
            }
        }
        if (!advanced)
        {
            // No segment was tested on this visit, so the ones left are finished untested rather than visited again without end.
            for (var at = 0; at < segments.Count; at++)
            {
                if (!segments[at].Done)
                {
                    segments[at] = segments[at] with { Done = true, InputUnavailable = segments[at].InputUnavailable ??
                        "A visit to test the segments left found the phone elsewhere or could not scroll there, so this segment was not tested." };
                }
            }
        }
        var graphStart = ReferenceEquals(screen, graph.Start) && !graph.Rehomed;
        if (segments.Any(segment => !segment.Done) && screen.FoundBy is null && !graphStart)
        {
            // A screen with no route back to it cannot be visited again for the segments left.
            for (var at = 0; at < segments.Count; at++)
            {
                if (!segments[at].Done)
                {
                    segments[at] = segments[at] with { Done = true, InputUnavailable = "No route leads back to this screen, so the " +
                        "rest of this segment was not tested." };
                }
            }
        }
        var waiting = segments.Any(segment => !segment.Done);
        screen.SegmentsPending = waiting;
        if (waiting && screen.Progress == AndroidScreenProgress.Investigated)
        {
            screen.Progress = AndroidScreenProgress.PartlyInvestigated;
            screen.PartlyForSegments = true;
        }
        else if (!waiting && screen.PartlyForSegments)
        {
            screen.PartlyForSegments = false;
            if (screen.Pending.Count == 0 && screen.PendingPasses == AndroidInvestigationPasses.None && !screen.CutShort)
            {
                screen.Progress = AndroidScreenProgress.Investigated;
            }
        }
        return (visit with { Segments = segments, Map = screenMap }, appeared);
    }
}
