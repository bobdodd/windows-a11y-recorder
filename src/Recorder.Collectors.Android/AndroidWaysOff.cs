using Recorder.Contracts;

namespace Recorder.Collectors.Android;

// Decision 1 of the rule register (L39): every way off a place is tried before the tester is asked. Back has been tried by
// then, and the tap outside a panel is tried on every visit to an overlay (H5), so the route planner already uses both.
// What is left is tried here, in order: the place's own close control, the app's launcher entry, and a restart of the app.
public sealed partial class AndroidInteractionExploration
{
    /// <summary>The ways off a place that did not take the phone off it, so they are not tried there again.</summary>
    private readonly HashSet<(AndroidScreenNode? Place, string Way)> _waysOffFailed = [];

    /// <summary>Set when a way off turned TalkBack off, so the original setting is restored at the end of the run.</summary>
    private bool _waysOffTouchedModes;

    private const string CloseWay = "close control";
    private const string LauncherWay = "launcher entry";
    private const string RestartWay = "restart";

    /// <summary>
    /// Takes the phone off the place it is on without the tester, by the ways not yet known to fail there: the place's own
    /// close control (<see cref="AndroidCloseControl"/>), then the app's launcher entry, then a restart of the app, closing it
    /// fully and opening it again. Each arrival is checked; an overlay is transient, so landing on the screen below it, or on
    /// any known screen with a route from home, is a way off, and the stack is set to that route. Only when the app is in
    /// front and home is a screen of the app, not the dialog exploration started on. Null when none took the phone off.
    /// </summary>
    private async Task<AndroidInteractionSnapshot?> WayOffAsync(AndroidNavigationGraph graph, List<AndroidScreenNode> stack,
        AndroidInteractionSnapshot? snapshot, AndroidScreenNode? place, string package, Func<string, bool> marker,
        IProgress<string>? progress, string tag, CancellationToken token)
    {
        if (_exploreModes is not { } modes || snapshot is null || snapshot.PackageName != package ||
            graph.Home.Kind == AndroidScreenKind.Dialog || ReferenceEquals(place, graph.Home))
        {
            return null;
        }
        var name = place?.Name ?? "a screen of the app not yet known";
        if (place is not null && !_waysOffFailed.Contains((place, CloseWay)) &&
            await CloseControlAsync(graph, stack, snapshot, place, modes, package, marker, progress, tag, token).ConfigureAwait(false)
                is { } closed)
        {
            return closed;
        }
        _waysOffFailed.Add((place, CloseWay));
        foreach (var (way, action, words) in new[]
        {
            (LauncherWay, "Launcher entry", "opened the app from its launcher entry"),
            (RestartWay, "Restart of the app", "restarted the app, closing it fully and opening it again from its launcher entry")
        })
        {
            if (!_waysOffFailed.Add((place, way)))
            {
                continue;
            }
            marker($"Recorder app exploration {tag}: no way off {name} is known; " +
                (way == LauncherWay ? "opening the app from its launcher entry." :
                    "restarting the app, closing it fully and opening it again. What the app was holding is lost."));
            progress?.Report(way == LauncherWay ? "Opening the app from its launcher entry. Leave the phone untouched." :
                "Restarting the app. Leave the phone untouched.");
            var wayOff = Decide(AndroidExplorerRecords.FindingPlace,
                way == LauncherWay ? AndroidExplorerRules.WayOffLauncher : AndroidExplorerRules.WayOffRestart, WayOffPurpose);
            var result = way == LauncherWay ? await modes.ReopenAsync(package, wayOff, token).ConfigureAwait(false) :
                await modes.RestartAsync(package, wayOff, token).ConfigureAwait(false);
            if (result.Problem is { } problem)
            {
                Judged(wayOff, $"not sent: {problem}");
                marker($"Recorder app exploration {tag}: the recorder could not " +
                    (way == LauncherWay ? "open the app from its launcher entry" : "restart the app") + $". {problem}");
                continue;
            }
            var (after, _) = await LocateAsync(graph, package, token).ConfigureAwait(false);
            if (after is null || after.PackageName != package)
            {
                Judged(wayOff, "the app was not in front after it");
                marker($"Recorder app exploration {tag}: after the recorder {words}, the app was not in front.");
                continue;
            }
            var arrived = (await ArriveAsync(graph, after, package, $"the {(way == LauncherWay ? "launcher entry" : "restart of the app")} " +
                $"as a way off {name}", token).ConfigureAwait(false)).Screen;
            Judged(wayOff, $"the phone was then on {arrived.Name}" + (ReferenceEquals(arrived, place) ? ", still the place it was to leave" : ""));
            if (!ReferenceEquals(arrived, place) && Placed(graph, stack, arrived))
            {
                if (place is not null)
                {
                    graph.Record(place, action, AndroidNavigationMethod.Launcher, arrived);
                    // A way that worked is kept: it can be taken off the place again on a later visit.
                    _waysOffFailed.Remove((place, way));
                }
                graph.WentOff(place, words, arrived);
                marker($"Recorder app exploration {tag}: the recorder {words}, and the phone is now on {arrived.Name}.");
                return after;
            }
            marker($"Recorder app exploration {tag}: the recorder {words}, and the phone was then on {arrived.Name}, " +
                (ReferenceEquals(arrived, place) ? "still the place it was to leave." : "with no known route from home."));
            snapshot = after;
        }
        return null;
    }

    /// <summary>
    /// Taps the place's own close control, when the model named one on it that matches one node of the tree now and that
    /// node is its close control by <see cref="AndroidCloseControl.Why"/>; never a control already tapped there that stayed,
    /// nor the control that opened the place. Null when there is none, or the tap left the phone on the place.
    /// </summary>
    private async Task<AndroidInteractionSnapshot?> CloseControlAsync(AndroidNavigationGraph graph, List<AndroidScreenNode> stack,
        AndroidInteractionSnapshot snapshot, AndroidScreenNode place, IAndroidExplorerInputs modes, string package,
        Func<string, bool> marker, IProgress<string>? progress, string tag, CancellationToken token)
    {
        if (_exploreRematch is not { } rematch || place.Understanding?.Parts.Where(AndroidCloseControl.Names).ToArray() is not { Length: > 0 } parts ||
            snapshot.App.Items is not { } items)
        {
            return null;
        }
        var area = place.Panel ?? snapshot.App.Window.Bounds;
        var proposals = parts.Select(part => new AndroidVisionProposal(part.Name, part.Box)).ToArray();
        var tree = await rematch(snapshot, proposals, token).ConfigureAwait(false);
        if (tree is null)
        {
            return null;
        }
        foreach (var (part, match) in parts.Zip(tree.Matches))
        {
            if (match is not { Kind: AndroidProposalTreeMatchKind.Matched, Candidates: [var only] })
            {
                continue;
            }
            var control = ControlOf(new AndroidInvestigationCandidate(only.Item, false, true) { VisionLabel = part.Name }, items, only.Bounds);
            if (control.NodeIn(items.Nodes) is not { } node || AndroidCloseControl.Why(node, items.Nodes, area) is not { } why ||
                place.FoundBy?.Control?.NodeIn(items.Nodes)?.Index == node.Index ||
                graph.Edges.Any(edge => ReferenceEquals(edge.From, place) && ReferenceEquals(edge.To, place) &&
                    edge.Control?.NodeIn(items.Nodes)?.Index == node.Index))
            {
                continue;
            }
            var label = (!string.IsNullOrWhiteSpace(node.Text) ? node.Text : !string.IsNullOrWhiteSpace(node.ContentDescription) ?
                node.ContentDescription : AndroidNavigationControl.WordsBelow(node, items.Nodes))?.Trim() ?? part.Name;
            control = control with { Label = label };
            _waysOffTouchedModes = true;
            if (await modes.SetTalkBackAsync(false, Decide(AndroidExplorerRecords.FindingPlace, AndroidExplorerRules.WayOffClose,
                    $"to tap the close control of {place.Name} with TalkBack off"), token).ConfigureAwait(false) is { } off)
            {
                marker($"Recorder app exploration {tag}: the close control of {place.Name} was not tapped, because TalkBack could " +
                    $"not be turned off: {off}");
                return null;
            }
            await _modeSettle(token).ConfigureAwait(false);
            var (now, at) = await LocateAsync(graph, package, token).ConfigureAwait(false);
            if (now is null || !ReferenceEquals(at, place) || Locate(now, control) is not { } box || !TryPoint(now, box, out var point) ||
                DrawnTapProblem(now, point) is not null)
            {
                return null;
            }
            progress?.Report($"Tapping the close control of {place.Name}. Leave the phone untouched.");
            _lastAction = $"the tap on the close control of {place.Name}";
            var close = new AndroidInputDecision(AndroidExplorerRecords.FindingPlace, WayOffPurpose, AndroidExplorerRules.WayOffClose,
                new AndroidPlannedTarget(label, box, $"the model's close control, matched in the tree now ({why})", node.Index));
            var reply = await SendAsync(now, point, AndroidInvestigationInput.Tap, close, token).ConfigureAwait(false);
            if (reply.Status != "dispatched" || reply.Started <= 0)
            {
                throw new InvestigationStop(InputProblem(reply.Status) + " The exploration could not leave " + place.Name + ".");
            }
            await _settle(token).ConfigureAwait(false);
            var after = await SettledAsync(token).ConfigureAwait(false);
            if (after is null)
            {
                return null;
            }
            var arrived = (await ArriveAsync(graph, after, package, $"the tap on the close control of {place.Name}", token)
                .ConfigureAwait(false)).Screen;
            graph.Record(place, label, AndroidNavigationMethod.Touch, arrived, control: control);
            Judged(close, $"the phone was then on {arrived.Name}" + (ReferenceEquals(arrived, place) ? ", still the place it was to leave" : ""));
            marker($"Recorder app exploration {tag}: tapped {label}, the close control of {place.Name} ({why}), as a way off it; " +
                $"the phone was then on {arrived.Name}.");
            if (!ReferenceEquals(arrived, place) && after.PackageName == package && Placed(graph, stack, arrived))
            {
                graph.WentOff(place, $"tapped its close control \"{label}\"", arrived);
                return after;
            }
            return null;
        }
        return null;
    }

    private const string WayOffPurpose = "to leave the place by a way off it before asking the tester";

    /// <summary>Sets the stack to the route from home to where the phone is, when it is home or a screen with one.</summary>
    private static bool Placed(AndroidNavigationGraph graph, List<AndroidScreenNode> stack, AndroidScreenNode arrived)
    {
        var path = ReferenceEquals(arrived, graph.Home) ? [graph.Home] : graph.PathTo(arrived);
        if (!ReferenceEquals(path[0], graph.Home))
        {
            return false;
        }
        stack.Clear();
        stack.AddRange(path);
        return true;
    }
}
