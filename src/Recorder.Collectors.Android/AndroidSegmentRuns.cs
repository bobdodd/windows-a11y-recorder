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
    /// For a later segment's summary: TalkBack swipe and Tab run once for the whole screen, from its start, as they move
    /// into content off screen and the list scrolls with them.
    /// </summary>
    public const string SwipeAndTab = "run once for the whole screen, from its start, as far as they scrolled the list; see the " +
        "first segment's results. Whether they reached the targets of this segment is not matched to them yet.";
}

public sealed partial class AndroidInteractionExploration
{
    /// <summary>
    /// After the model read the first segment of a mapped screen: the model reads each placed segment past it, on the
    /// picture mapping took there, and the targets seen on more than one segment are merged (stage 3, step 5). Returns the
    /// segments past the first, and the first segment's proposals that are tested on a segment further on. A segment that
    /// was not placed, or has no picture lined up with the phone's screen, is not read, and says why.
    /// </summary>
    private async Task<(IReadOnlyList<AndroidSegmentVisit> Segments, IReadOnlyDictionary<int, string> FirstElsewhere)> SegmentSightsAsync(
        AndroidScreenNode screen, AndroidScreenMap? map, AndroidScreenDiscovery first, AndroidInteractionSnapshot start,
        Func<AndroidInteractionSnapshot, CancellationToken, Task<AndroidScreenDiscovery>> discover, Func<string, bool> marker,
        IProgress<string>? progress, string tag, CancellationToken token)
    {
        if (map is not { Stitch: { } stitch, Target: not null, Pieces.Count: > 1 } || first.Proposals is not { Count: > 0 } proposals ||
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
        foreach (var segment in segments.Where(segment => segment.Discovery.Proposals is null && segment.InputUnavailable is null))
        {
            segments[segments.IndexOf(segment)] = segment with { InputUnavailable = segment.Discovery.Problem ?? "The model's reading was not available." };
        }
        return (segments, Elsewhere(merged[0]));
    }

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
        AndroidScreenVisit visit, Navigator navigator, IAndroidInvestigationModes modes,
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
            if (await modes.SetTalkBackAsync(false, token).ConfigureAwait(false) is { } off)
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
            var methodsStalled = !firstRun && segment.PendingPasses != AndroidInvestigationPasses.None && report.PassesLeft == segment.PendingPasses;
            var passesLeft = methodsStalled || appeared is not null ? AndroidInvestigationPasses.None : report.PassesLeft;
            segments[at] = segment = segment with
            {
                Input = firstRun ? report : Merge(segment.Input!, report, passes),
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
            if (screen.Pending.Count == 0 && screen.PendingPasses == AndroidInvestigationPasses.None)
            {
                screen.Progress = AndroidScreenProgress.Investigated;
            }
        }
        return (visit with { Segments = segments, Map = screenMap }, appeared);
    }
}
