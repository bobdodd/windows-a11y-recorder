using System.Globalization;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// What the explorer is doing, set where a piece of work starts: a test pass, mapping, a return, a route, finding where the
/// phone is, or a put back. Every input sent while it is set carries it, so no call site has to describe its own input.
/// </summary>
/// <param name="Activity">One of <see cref="AndroidExplorerRecords.Activities"/>.</param>
/// <param name="Purpose">The work's own words, such as a mapping step's purpose, or null.</param>
internal sealed record AndroidExplorerDoing(string Activity, string? Purpose = null);

/// <summary>
/// The explorer on the recording's timeline: one record for each input it sends, written through the recording's explorer
/// channel (<see cref="AndroidExplorerRecords"/>), with the activity set where the work started, the place last decided,
/// the item under the point and the input's intent in one sentence. An input sent with no activity set is recorded as
/// activity not known, and counted for the report, so a call site that sets none shows up instead of hiding.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private static readonly AsyncLocal<AndroidExplorerDoing?> CurrentDoing = new();
    private Func<long?>? _explorerNow;
    private Func<string, object, long?, bool>? _explorerWrite;
    private long _explorerSteps;
    private string? _explorerPlace;
    private readonly object _unknownGate = new();
    private readonly Dictionary<string, int> _unknownActivity = new(StringComparer.Ordinal);

    /// <summary>
    /// Where the explorer's records are written: the session time now, null when not recording, and a writer taking the
    /// event type, the payload and the session time the record is at (null for now). Without it, nothing is written.
    /// </summary>
    public void ConfigureExplorerLog(Func<long?> now, Func<string, object, long?, bool> write) =>
        (_explorerNow, _explorerWrite) = (now, write);

    /// <summary>The inputs sent since the run began with no activity set, by input, for the report; empty when none.</summary>
    internal IReadOnlyDictionary<string, int> InputsWithoutActivity()
    {
        lock (_unknownGate)
        {
            return new Dictionary<string, int>(_unknownActivity, StringComparer.Ordinal);
        }
    }

    /// <summary>Starts a run's count of inputs with no activity, and its place.</summary>
    private void BeginExplorerLog()
    {
        lock (_unknownGate)
        {
            _unknownActivity.Clear();
        }
        _explorerPlace = null;
    }

    /// <summary>
    /// Sets what the explorer is doing, for the inputs sent from here to the end of the calling async method, which is when
    /// the activity before it is in force again. Call it only in an async method.
    /// </summary>
    private static void Doing(string activity, string? purpose = null) => CurrentDoing.Value = new(activity, purpose);

    /// <summary>
    /// Turns TalkBack off for the activity given, which ends with this call, so a long method that needs TalkBack off for one
    /// step does not lend that step's activity to the inputs it sends later (L52). The failure words, or null.
    /// </summary>
    private static async Task<string?> TalkBackOffAsync(IAndroidInvestigationModes modes, string activity, string purpose,
        CancellationToken token)
    {
        Doing(activity, purpose);
        return await modes.SetTalkBackAsync(false, token).ConfigureAwait(false);
    }

    /// <summary>Records the place the explorer decided the phone is on, and writes the decision.</summary>
    internal void Placed(AndroidPlacementOutcome outcome, bool arrival, string reason, string? node, string detail)
    {
        var place = outcome.Place is { } known ? node is null ? known.Named : $"{node}, {known.Named}" : null;
        if (place is not null)
        {
            _explorerPlace = place;
        }
        if (_explorerWrite is { } write)
        {
            write(AndroidExplorerRecords.PlaceEventType, new AndroidExplorerPlace(place, Verdict(outcome.Decision.Verdict),
                outcome.Decision.By, arrival, reason, detail), null);
        }
    }

    private static string Verdict(AndroidPlacementVerdict verdict) => verdict switch
    {
        AndroidPlacementVerdict.Known => "known",
        AndroidPlacementVerdict.New => "new",
        AndroidPlacementVerdict.OtherApp => "other-app",
        _ => "undecided"
    };

    /// <summary>Sends one input through <paramref name="send"/> and records it with its companion reply.</summary>
    private async Task<CompanionNavigationReply> StepAsync(string input, AndroidInteractionPoint? at, AndroidInteractionPoint? to,
        string? action, string? method, Func<Task<CompanionNavigationReply>> send)
    {
        var started = _explorerNow?.Invoke();
        var target = at is { } point && input is not (AndroidExplorerRecords.Drag) ? TargetAt(point.X, point.Y) : null;
        try
        {
            var reply = await send().ConfigureAwait(false);
            Step(input, at, to, action, target, method, started, ReplyOf(reply.Status), reply.Status, reply.Started > 0 ? reply.Started : null);
            return reply;
        }
        catch (Exception ex)
        {
            Step(input, at, to, action, target, method, started, AndroidExplorerRecords.Failed, FailureWords(ex), null);
            throw;
        }
    }

    /// <summary>Sends one ADB input, whose answer is null when it was accepted or else the problem, and records it.</summary>
    private async Task<string?> StepAsync(string input, Func<Task<string?>> send)
    {
        var started = _explorerNow?.Invoke();
        try
        {
            var problem = await send().ConfigureAwait(false);
            Step(input, null, null, null, null, null, started, problem is null ? AndroidExplorerRecords.Sent : AndroidExplorerRecords.Refused,
                problem, null);
            return problem;
        }
        catch (Exception ex)
        {
            Step(input, null, null, null, null, null, started, AndroidExplorerRecords.Failed, FailureWords(ex), null);
            throw;
        }
    }

    private static string ReplyOf(string status) => status switch
    {
        "dispatched" or "accepted" => AndroidExplorerRecords.Sent,
        "connection-lost" or "gesture-cancelled" or "no-answer" or "timed-out" => AndroidExplorerRecords.Failed,
        _ => AndroidExplorerRecords.Refused
    };

    private void Step(string input, AndroidInteractionPoint? at, AndroidInteractionPoint? to, string? action, string? target,
        string? method, long? started, string reply, string? detail, long? phoneStarted)
    {
        var doing = CurrentDoing.Value;
        var activity = doing?.Activity ?? AndroidExplorerRecords.ActivityNotKnown;
        if (doing is null)
        {
            lock (_unknownGate)
            {
                _unknownActivity[input] = _unknownActivity.GetValueOrDefault(input) + 1;
            }
        }
        var number = Interlocked.Increment(ref _explorerSteps);
        if (_explorerWrite is not { } write)
        {
            return;
        }
        var place = _explorerPlace;
        var intent = Intent(input, activity, method ?? doing?.Purpose, target, at, to, action, place);
        write(AndroidExplorerRecords.StepEventType, new AndroidExplorerStep(number, input, activity, IsEvidence(input, activity),
            intent, place, target, at?.X, at?.Y, to?.X, to?.Y, action, reply, detail, phoneStarted,
            _explorerNow?.Invoke() ?? started ?? 0), started);
    }

    /// <summary>Whether an input is part of a test whose result is reported, rather than setup.</summary>
    internal static bool IsEvidence(string input, string activity) =>
        activity.StartsWith("testing-", StringComparison.Ordinal) &&
        input is not (AndroidExplorerRecords.TalkBackOn or AndroidExplorerRecords.TalkBackOff or AndroidExplorerRecords.RestoreModes or
            AndroidExplorerRecords.ReopenApp or AndroidExplorerRecords.RestartApp);

    /// <summary>
    /// The input's intent in one sentence: what the input does, what the work it belongs to is for, and the place, as
    /// "Swipe right to move TalkBack's focus to the next item, to test the swipe order, on Screen 3, Place 3, Trips."
    /// </summary>
    internal static string Intent(string input, string activity, string? purpose, string? target, AndroidInteractionPoint? at,
        AndroidInteractionPoint? to, string? action, string? place)
    {
        var where = at is { } point ? string.Create(CultureInfo.InvariantCulture, $"at {point.X}, {point.Y}") : null;
        var on = target ?? where ?? "the screen";
        var what = input switch
        {
            AndroidExplorerRecords.Tap => $"Tap {on}",
            AndroidExplorerRecords.ExploreByTouch => $"Touch {on} with Explore by Touch, for TalkBack to read it",
            AndroidExplorerRecords.SwipeNext => "Swipe right to move TalkBack's focus to the next item",
            AndroidExplorerRecords.SwipePrevious => "Swipe left to move TalkBack's focus to the previous item",
            AndroidExplorerRecords.TabKey => "Press Tab to move input focus to the next item",
            AndroidExplorerRecords.ShiftTabKey => "Press Shift+Tab to move input focus to the previous item",
            AndroidExplorerRecords.BackKey => "Press Back",
            AndroidExplorerRecords.Drag => at is { } from && to is { } end
                ? string.Create(CultureInfo.InvariantCulture, $"Drag slowly from {from.X}, {from.Y} to {end.X}, {end.Y}")
                : "Drag slowly",
            AndroidExplorerRecords.AccessibilityAction => $"Send {action ?? "an accessibility action"} to {target ?? "the item"}",
            AndroidExplorerRecords.ReopenApp => "Open the app again",
            AndroidExplorerRecords.RestartApp => "Close the app fully and open it again",
            AndroidExplorerRecords.TalkBackOn => "Turn TalkBack on",
            AndroidExplorerRecords.TalkBackOff => "Turn TalkBack off",
            AndroidExplorerRecords.RestoreModes => "Put the phone's accessibility modes back as they were",
            _ => $"Send {input}"
        };
        var why = activity switch
        {
            AndroidExplorerRecords.TestingByDirectTouch => "to test it by direct touch",
            AndroidExplorerRecords.TestingByExploreByTouch => "to test what Explore by Touch reads",
            AndroidExplorerRecords.TestingBySwipe => "to test the swipe order",
            AndroidExplorerRecords.TestingByTab => "to test the Tab order",
            AndroidExplorerRecords.MappingScreen => "to map the screen's lists",
            AndroidExplorerRecords.Returning => "to return to the screen under test",
            AndroidExplorerRecords.FollowingRoute => "to follow the route to a screen to test",
            AndroidExplorerRecords.FindingPlace => "to find where the phone is",
            AndroidExplorerRecords.PuttingValueBack => "to put back a value a test changed",
            AndroidExplorerRecords.CancellingPicker => "to cancel the picker a test opened",
            AndroidExplorerRecords.PuttingContentBack => "to put the screen back as it was tested",
            AndroidExplorerRecords.ScrollingToSegment => "to bring the list to the part tested next",
            AndroidExplorerRecords.ClosingDialog => "to close what opened over the app",
            AndroidExplorerRecords.PreparingModes => "to set the phone's accessibility modes for the work",
            _ => "for work the explorer did not name"
        };
        var text = $"{what}, {why}";
        if (purpose is { Length: > 0 })
        {
            text += $" ({purpose})";
        }
        if (place is { Length: > 0 })
        {
            text += $", on {place}";
        }
        return text + ".";
    }

    /// <summary>
    /// The item under a point in the tree now, by its words and kind, as "\"Save\" (Button)": of the items shown to the
    /// user that cover the point and that have text or a description or that a person can act on, the one drawn on top.
    /// One item is drawn over another when it is inside it, or when, where their branches part, its branch is drawn
    /// after the other's: Android draws a parent's children in their drawing order. An item without words is named by its
    /// kind and id, as "Unlabelled FloatingActionButton (fab_layers)". Null when no item covers the point or no tree
    /// is held. Read from the tree, so an item drawn without a node is not named.
    /// </summary>
    private string? TargetAt(int x, int y)
    {
        var current = _tree.Current;
        if (current.State != AndroidLiveTreeState.Observed || AndroidTalkBackScope.ActiveApp(current)?.Items?.Nodes is not { } nodes)
        {
            return null;
        }
        return TargetAt(nodes, x, y);
    }

    internal static string? TargetAt(IReadOnlyList<AndroidTreeNode> nodes, int x, int y)
    {
        if (TopAt(nodes, x, y) is not { } best)
        {
            return null;
        }
        var kind = best.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : null;
        if (StepWords(best) is not { } words)
        {
            var id = best.ViewId is { Length: > 0 } view ? $" ({view[(view.LastIndexOf('/') + 1)..]})" : "";
            return $"Unlabelled {kind ?? "item"}{id}";
        }
        return kind is null ? $"\"{words}\"" : $"\"{words}\" ({kind})";
    }

    /// <summary>
    /// Whether the item drawn on top at the point (see <see cref="TopAt"/>) is a drawing surface or below one (see
    /// <see cref="AndroidInWindow.Drawn"/>), as a map or a marker on one: a tap there acts on what the app draws, as a
    /// map's tap drops a pin or opens a place, not on a control of the screen.
    /// </summary>
    internal static bool DrawnAt(IReadOnlyList<AndroidTreeNode> nodes, int x, int y) =>
        TopAt(nodes, x, y) is { } top && AndroidInWindow.Drawn(nodes).Contains(top.Index);

    /// <summary>The problem a tap at the point has when <see cref="DrawnAt"/> holds there, or null.</summary>
    internal static string? DrawnTapProblem(AndroidInteractionSnapshot current, AndroidInteractionPoint point) =>
        current.App.Items?.Nodes is { } nodes && DrawnAt(nodes, point.X, point.Y) ? DrawnTap : null;

    internal const string DrawnTap = "the item drawn on top at the point is a drawing surface or part of one, such as a map, " +
        "where a tap acts on what is drawn, not on a control";

    /// <summary>
    /// Of the items shown at the point that have words or that a person can act on, the one drawn on top (see
    /// <see cref="TargetAt(int, int)"/>), or null when none covers the point.
    /// </summary>
    internal static AndroidTreeNode? TopAt(IReadOnlyList<AndroidTreeNode> nodes, int x, int y)
    {
        var byIndex = ByIndex(nodes);
        AndroidTreeNode? best = null;
        List<(int Order, int Index)>? bestPath = null;
        foreach (var node in nodes)
        {
            var box = node.Bounds;
            if (!node.VisibleToUser || x < box.Left || x >= box.Right || y < box.Top || y >= box.Bottom ||
                StepWords(node) is null && !(node.Clickable || node.LongClickable || node.Focusable || node.ScreenReaderFocusable ||
                    node.Checkable || node.Editable))
            {
                continue;
            }
            var path = DrawingPath(node, byIndex);
            if (bestPath is null || Over(path, bestPath))
            {
                (best, bestPath) = (node, path);
            }
        }
        return best;
    }

    /// <summary>
    /// The nodes at the point that pass <paramref name="which"/> and that a tap there may reach: all of them but those the
    /// tree shows drawn under the item on top (see <see cref="TopAt"/>). A node is shown drawn under it only when the two
    /// share a parent in the tree and, where their branches part, the top item's branch has the greater drawing order; the
    /// items that hold the top item get the tap it does not take. With no shared parent, or the same drawing order, the
    /// tree does not say which is drawn over the other, so the node is kept: a check of what a tap may reach does not
    /// leave out a control that may get it.
    /// </summary>
    internal static IEnumerable<AndroidTreeNode> MayReachAt(IReadOnlyList<AndroidTreeNode> nodes, int x, int y,
        Func<AndroidTreeNode, bool> which)
    {
        var top = TopAt(nodes, x, y);
        var byIndex = ByIndex(nodes);
        var topPath = top is null ? null : DrawingPath(top, byIndex);
        return nodes.Where(node => node.VisibleToUser && x >= node.Bounds.Left && x < node.Bounds.Right && y >= node.Bounds.Top &&
            y < node.Bounds.Bottom && which(node) && !(topPath is not null && DrawnUnder(DrawingPath(node, byIndex), topPath)));
    }

    /// <summary>The nodes at the point the tree shows drawn under the item on top there (see <see cref="MayReachAt"/>).</summary>
    internal static HashSet<int> DrawnUnderAt(IReadOnlyList<AndroidTreeNode> nodes, int x, int y)
    {
        var reached = MayReachAt(nodes, x, y, _ => true).Select(node => node.Index).ToHashSet();
        return nodes.Where(node => node.VisibleToUser && x >= node.Bounds.Left && x < node.Bounds.Right && y >= node.Bounds.Top &&
            y < node.Bounds.Bottom && !reached.Contains(node.Index)).Select(node => node.Index).ToHashSet();
    }

    private static Dictionary<int, AndroidTreeNode> ByIndex(IReadOnlyList<AndroidTreeNode> nodes)
    {
        var byIndex = new Dictionary<int, AndroidTreeNode>();
        foreach (var node in nodes)
        {
            byIndex.TryAdd(node.Index, node);
        }
        return byIndex;
    }

    // The node's place in the drawing, from the root down: each step's drawing order among its siblings, then its index, as
    // siblings with the same drawing order are drawn in the order they are held.
    private static List<(int Order, int Index)> DrawingPath(AndroidTreeNode node, Dictionary<int, AndroidTreeNode> byIndex)
    {
        var steps = new List<(int, int)>();
        var seen = new HashSet<int>();
        for (AndroidTreeNode? at = node; at is not null && seen.Add(at.Index);
            at = at.Parent is { } up && byIndex.TryGetValue(up, out var parent) ? parent : null)
        {
            steps.Add((at.DrawingOrder, at.Index));
        }
        steps.Reverse();
        return steps;
    }

    // Whether the first is drawn over the second: inside it, or in a branch drawn after its branch.
    private static bool Over(List<(int Order, int Index)> first, List<(int Order, int Index)> second)
    {
        for (var i = 0; i < Math.Min(first.Count, second.Count); i++)
        {
            if (first[i] != second[i])
            {
                return first[i].CompareTo(second[i]) > 0;
            }
        }
        return first.Count > second.Count;
    }

    // Whether the tree shows the node drawn under the top item: below a shared parent, the top item's branch has the greater
    // drawing order where the branches part. Not the top item itself, and not an item that holds it.
    private static bool DrawnUnder(List<(int Order, int Index)> node, List<(int Order, int Index)> top)
    {
        if (node.Count == 0 || top.Count == 0 || node[0] != top[0])
        {
            return false;
        }
        for (var i = 1; i < Math.Min(node.Count, top.Count); i++)
        {
            if (node[i] != top[i])
            {
                return top[i].Order > node[i].Order;
            }
        }
        return false;
    }

    private static string? StepWords(AndroidTreeNode node)
    {
        var text = string.IsNullOrWhiteSpace(node.Text) ? node.ContentDescription : node.Text;
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= 80 ? line : line[..79] + "…";
    }

    /// <summary>The investigation modes, with each input they send recorded as a step.</summary>
    private IAndroidInvestigationModes? Recorded(IAndroidInvestigationModes? modes) =>
        modes is null or RecordedModes ? modes : new RecordedModes(modes, this);

    private sealed class RecordedModes(IAndroidInvestigationModes inner, AndroidInteractionExploration owner) : IAndroidInvestigationModes
    {
        public Task<string?> SetTalkBackAsync(bool on, CancellationToken cancellation) =>
            owner.StepAsync(on ? AndroidExplorerRecords.TalkBackOn : AndroidExplorerRecords.TalkBackOff,
                () => inner.SetTalkBackAsync(on, cancellation));

        public Task<string?> TabAsync(CancellationToken cancellation) =>
            owner.StepAsync(AndroidExplorerRecords.TabKey, () => inner.TabAsync(cancellation));

        public Task<string?> ShiftTabUnsupportedAsync(CancellationToken cancellation) => inner.ShiftTabUnsupportedAsync(cancellation);

        public Task<string?> ShiftTabAsync(CancellationToken cancellation) =>
            owner.StepAsync(AndroidExplorerRecords.ShiftTabKey, () => inner.ShiftTabAsync(cancellation));

        public async Task<AndroidReopenResult> ReopenAsync(string package, CancellationToken cancellation)
        {
            AndroidReopenResult? result = null;
            await owner.StepAsync(AndroidExplorerRecords.ReopenApp, async () =>
            {
                result = await inner.ReopenAsync(package, cancellation).ConfigureAwait(false);
                return result.Problem;
            }).ConfigureAwait(false);
            return result!;
        }

        public async Task<AndroidReopenResult> RestartAsync(string package, CancellationToken cancellation)
        {
            AndroidReopenResult? result = null;
            await owner.StepAsync(AndroidExplorerRecords.RestartApp, async () =>
            {
                result = await inner.RestartAsync(package, cancellation).ConfigureAwait(false);
                return result.Problem;
            }).ConfigureAwait(false);
            return result!;
        }

        public Task<string?> BackAsync(CancellationToken cancellation) =>
            owner.StepAsync(AndroidExplorerRecords.BackKey, () => inner.BackAsync(cancellation));

        public Task<AndroidFrontTask?> FrontTaskAsync(CancellationToken cancellation) => inner.FrontTaskAsync(cancellation);

        public Task<string?> RestoreAsync() => owner.StepAsync(AndroidExplorerRecords.RestoreModes, inner.RestoreAsync);
    }
}
