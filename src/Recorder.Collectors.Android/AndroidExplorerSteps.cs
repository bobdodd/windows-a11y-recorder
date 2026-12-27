using System.Globalization;
using System.Runtime.CompilerServices;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The decision behind one input (Rule D of docs/architecture/android-exploration-failure-review-f5.md, phase 1, step 3 of
/// the pre-retest plan): what the explorer is doing, what for, the rule of the register that placed the input, and what it
/// was meant to reach. Every send takes one as a required argument, so an input never takes its purpose from the work
/// around it, as the Back sent again inside a direct-touch test once did (L59), and a send that states none does not
/// build. The evidence the choice used is added where it was used; null means none was used.
/// </summary>
/// <param name="Activity">One of <see cref="AndroidExplorerRecords.Activities"/>.</param>
/// <param name="Purpose">The work's own words, such as a mapping step's purpose, or null.</param>
/// <param name="Rule">The rule's id in the register and its words, as "J4: a tab change is undone by tapping the previous tab".</param>
/// <param name="Planned">What the input was meant to reach, or null for an input with no target, such as a key.</param>
internal sealed class AndroidInputDecision(string activity, string? purpose, string rule, AndroidPlannedTarget? planned)
{
    public string Activity { get; } = activity;

    public string? Purpose { get; } = purpose;

    public string Rule { get; } = rule;

    public AndroidPlannedTarget? Planned { get; } = planned;

    /// <summary>Which form of the rule placed the input; "only" while no rule has a second form.</summary>
    public string RuleForm { get; init; } = AndroidExplorerRecords.OnlyForm;

    /// <summary>The model reading the choice used, in words, or null.</summary>
    public string? Reading { get; init; }

    /// <summary>
    /// For a drag, the reading its start was checked with, followed to where its layers were then, and the place it was
    /// read on, so the step's record reads what was on top at the start from it; null otherwise. Not written itself.
    /// </summary>
    internal (AndroidPlaceReading Reading, string? Place)? ReadWith { get; init; }

    /// <summary>The picture match the choice used, with its score, or null.</summary>
    public string? PictureMatch { get; init; }

    /// <summary>Why the tree refused a point the choice considered, or null.</summary>
    public string? TreeRefusal { get; init; }

    /// <summary>For an input that puts content back, the layout it puts back to and the closest so far, or null.</summary>
    public AndroidExplorerPutBack? PutBack { get; init; }

    /// <summary>The number of the last step sent with this decision, or null before any; set as the step is written.</summary>
    public long? Step { get; set; }

    /// <summary>The same decision aimed at another target.</summary>
    public AndroidInputDecision Aimed(AndroidPlannedTarget? target) => new(Activity, Purpose, Rule, target)
    {
        RuleForm = RuleForm, Reading = Reading, ReadWith = ReadWith, PictureMatch = PictureMatch, TreeRefusal = TreeRefusal, PutBack = PutBack
    };

    /// <summary>The same decision with the layouts of a put-back.</summary>
    public AndroidInputDecision Putting(AndroidExplorerPutBack layouts) => new(Activity, Purpose, Rule, Planned)
    {
        RuleForm = RuleForm, Reading = Reading, ReadWith = ReadWith, PictureMatch = PictureMatch, TreeRefusal = TreeRefusal, PutBack = layouts
    };
}

/// <summary>What an input was meant to reach: its words, its box, where the target came from and its node, when known.</summary>
internal sealed record AndroidPlannedTarget(string Words, AndroidNodeBounds? Box, string By, int? Node = null)
{
    /// <summary>A target from a tree node: its words as a step names them, its box and its index.</summary>
    public static AndroidPlannedTarget Of(AndroidTreeNode node, string by) =>
        new(AndroidInteractionExploration.NodeWords(node), node.Bounds, by, node.Index);

    /// <summary>A target that is a point the explorer chose, such as a point outside a panel or a drag's start.</summary>
    public static AndroidPlannedTarget Point(string words, string by) => new(words, null, by);

    internal AndroidExplorerPlanned Record() => new(Words, By, Box?.Left, Box?.Top, Box?.Right, Box?.Bottom, Node);
}

/// <summary>
/// The explorer on the recording's timeline: one record for each input it sends, written through the recording's explorer
/// channel (<see cref="AndroidExplorerRecords"/>), with the decision the send stated, the place last decided, the item the
/// tree shows on top at the point, what the latest placement's reading shows there, and the input's intent in one
/// sentence; and one record of what came of an input, where the work that sent it judged that.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private Func<long?>? _explorerNow;
    private Func<string, object, long?, bool>? _explorerWrite;
    private long _explorerSteps;
    private string? _explorerPlace;
    private (AndroidPlaceReading? Reading, string? Place) _explorerReading;
    private (IReadOnlyList<AndroidTreeNode> Nodes, AndroidLivePreviewFrame? Picture) _explorerSeen = ([], null);
    // Each place's last placement on each of its screen nodes, such as its tab states: its words, its reading and what the
    // reading was read on, so a return to the place that makes no placement takes its own, not the last place's (L80).
    private readonly Dictionary<(AndroidPlace Place, string? Node), (string Place, AndroidPlaceReading? Reading,
        (IReadOnlyList<AndroidTreeNode> Nodes, AndroidLivePreviewFrame? Picture) Seen)> _explorerByPlace = new(new PlaceAndNode());

    /// <summary>A place by reference with a node's name by its words.</summary>
    private sealed class PlaceAndNode : IEqualityComparer<(AndroidPlace Place, string? Node)>
    {
        public bool Equals((AndroidPlace Place, string? Node) x, (AndroidPlace Place, string? Node) y) =>
            ReferenceEquals(x.Place, y.Place) && string.Equals(x.Node, y.Node, StringComparison.Ordinal);

        public int GetHashCode((AndroidPlace Place, string? Node) key) =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(key.Place), key.Node is null ? 0 : StringComparer.Ordinal.GetHashCode(key.Node));
    }
    // The reading the last drag-start check used, followed to now, with its place and the layers it could not follow, for
    // the drag sent next to state (L79); taken by that send.
    private (AndroidPlaceReading Followed, string? Place, IReadOnlyList<string> Lost)? _dragReading;
    private readonly object _unknownGate = new();
    private readonly Dictionary<string, int> _unknownActivity = new(StringComparer.Ordinal);

    /// <summary>
    /// Where the explorer's records are written: the session time now, null when not recording, and a writer taking the
    /// event type, the payload and the session time the record is at (null for now). Without it, nothing is written.
    /// </summary>
    public void ConfigureExplorerLog(Func<long?> now, Func<string, object, long?, bool> write) =>
        (_explorerNow, _explorerWrite) = (now, write);

    /// <summary>
    /// The inputs sent since the run began whose decision named activity not known, by input, for the report; empty when
    /// none. Every send states its decision, so this is a check that none states that it does not know.
    /// </summary>
    internal IReadOnlyDictionary<string, int> InputsWithoutActivity()
    {
        lock (_unknownGate)
        {
            return new Dictionary<string, int>(_unknownActivity, StringComparer.Ordinal);
        }
    }

    /// <summary>Starts a run's count of inputs with no activity, its place and its reading.</summary>
    private void BeginExplorerLog()
    {
        lock (_unknownGate)
        {
            _unknownActivity.Clear();
        }
        _explorerPlace = null;
        _explorerReading = (null, null);
        _explorerSeen = ([], null);
        _explorerByPlace.Clear();
    }

    /// <summary>
    /// Turns TalkBack off for the decision given, the failure words, or null. A long method that needs TalkBack off for
    /// one step states that step's own decision, so it does not lend it to the inputs it sends later (L52).
    /// </summary>
    private static Task<string?> TalkBackOffAsync(IAndroidExplorerInputs modes, AndroidInputDecision decision, CancellationToken token) =>
        modes.SetTalkBackAsync(false, decision, token);

    /// <summary>
    /// Writes what came of the last step sent with <paramref name="decision"/>, in words, as the work that sent it judged
    /// it. Nothing is written when no step was sent with it.
    /// </summary>
    internal void Judged(AndroidInputDecision decision, string outcome)
    {
        if (decision.Step is { } step && _explorerWrite is { } write && !string.IsNullOrWhiteSpace(outcome))
        {
            write(AndroidExplorerRecords.OutcomeEventType, new AndroidExplorerOutcome(step, outcome.Trim()), null);
        }
    }

    /// <summary>Records the place the explorer decided the phone is on, and writes the decision.</summary>
    internal void Placed(AndroidPlacementOutcome outcome, bool arrival, string reason, string? node, string detail)
    {
        var place = outcome.Place is { } known ? node is null ? known.Named : $"{node}, {known.Named}" : null;
        if (place is not null)
        {
            _explorerPlace = place;
        }
        // The reading a later step is read against is this placement's, or none when it has none: an earlier placement's
        // reading is not carried over as if it were current.
        _explorerReading = (outcome.Reading, place);
        // What the model's reading was read on, the app window's tree and the whole picture, to follow its layers by.
        _explorerSeen = (outcome.Seen.Front?.Items?.Nodes ?? [], outcome.Seen.Whole);
        if (outcome.Place is { } placed && place is not null)
        {
            _explorerByPlace[(placed, node)] = (place, outcome.Reading, _explorerSeen);
        }
        if (_explorerWrite is { } write)
        {
            write(AndroidExplorerRecords.PlaceEventType, new AndroidExplorerPlace(place, Verdict(outcome.Decision.Verdict),
                outcome.Decision.By, arrival, reason, detail), null);
        }
    }

    /// <summary>
    /// A return to <paramref name="place"/>, shown as the screen node named <paramref name="node"/>, was confirmed with no
    /// placement, as from the tree: the steps from now on are on it, so they take its own last placement's words, reading
    /// and what the reading was read on, to be followed from there. With no placement recorded on that node, such as another
    /// tab state of the place, they take its name and no reading, as a reading belongs to what it was read on and another's
    /// is not lent to it (L80). Nothing is written; the return's own steps record it.
    /// </summary>
    internal void Returned(AndroidPlace? place, string? node)
    {
        if (place is null)
        {
            return;
        }
        if (_explorerByPlace.TryGetValue((place, node), out var last))
        {
            _explorerPlace = last.Place;
            _explorerReading = (last.Reading, last.Place);
            _explorerSeen = last.Seen;
            return;
        }
        _explorerPlace = node is null ? place.Named : $"{node}, {place.Named}";
        _explorerReading = (null, null);
        _explorerSeen = ([], null);
    }

    private static string Verdict(AndroidPlacementVerdict verdict) => verdict switch
    {
        AndroidPlacementVerdict.Known => "known",
        AndroidPlacementVerdict.New => "new",
        AndroidPlacementVerdict.OtherApp => "other-app",
        _ => "undecided"
    };

    /// <summary>Sends one input through <paramref name="send"/> and records it with its decision and companion reply.</summary>
    private async Task<CompanionNavigationReply> StepAsync(string input, AndroidInteractionPoint? at, AndroidInteractionPoint? to,
        string? action, string? method, AndroidInputDecision decision, Func<Task<CompanionNavigationReply>> send)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var started = _explorerNow?.Invoke();
        var target = at is { } point && input is not (AndroidExplorerRecords.Drag) ? TargetAt(point.X, point.Y) : null;
        try
        {
            var reply = await send().ConfigureAwait(false);
            Step(input, at, to, action, target, method, decision, started, ReplyOf(reply.Status), reply.Status,
                reply.Started > 0 ? reply.Started : null);
            return reply;
        }
        catch (Exception ex)
        {
            Step(input, at, to, action, target, method, decision, started, AndroidExplorerRecords.Failed, FailureWords(ex), null);
            throw;
        }
    }

    /// <summary>Sends one ADB input, whose answer is null when it was accepted or else the problem, and records it.</summary>
    private async Task<string?> StepAsync(string input, AndroidInputDecision decision, Func<Task<string?>> send)
    {
        ArgumentNullException.ThrowIfNull(decision);
        var started = _explorerNow?.Invoke();
        try
        {
            var problem = await send().ConfigureAwait(false);
            Step(input, null, null, null, null, null, decision, started,
                problem is null ? AndroidExplorerRecords.Sent : AndroidExplorerRecords.Refused, problem, null);
            return problem;
        }
        catch (Exception ex)
        {
            Step(input, null, null, null, null, null, decision, started, AndroidExplorerRecords.Failed, FailureWords(ex), null);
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
        string? method, AndroidInputDecision decision, long? started, string reply, string? detail, long? phoneStarted)
    {
        var activity = decision.Activity;
        if (activity == AndroidExplorerRecords.ActivityNotKnown)
        {
            lock (_unknownGate)
            {
                _unknownActivity[input] = _unknownActivity.GetValueOrDefault(input) + 1;
            }
        }
        var number = Interlocked.Increment(ref _explorerSteps);
        decision.Step = number;
        if (_explorerWrite is not { } write)
        {
            return;
        }
        var place = _explorerPlace;
        var intent = Intent(input, activity, method ?? decision.Purpose, target, at, to, action, place);
        var read = at is not { } point ? null : decision.ReadWith is ({ } used, var on) ?
            OnTop(used, on, point.X, point.Y, "the model's reading of the latest placement, followed to where its layers were when the start was checked") :
            ReadingAt(point.X, point.Y);
        write(AndroidExplorerRecords.StepEventType, new AndroidExplorerStep(number, input, activity, IsEvidence(input, activity),
            intent, place, target, at?.X, at?.Y, to?.X, to?.Y, action, reply, detail, phoneStarted,
            _explorerNow?.Invoke() ?? started ?? 0, decision.Rule, decision.RuleForm, decision.Planned?.Record(), read,
            decision.Reading, decision.PictureMatch, decision.TreeRefusal, decision.PutBack), started);
    }

    /// <summary>
    /// What the latest placement's reading shows on top at a point, in words, naming the placement it is from; null when
    /// the latest placement has no reading. Model inference, as current as that placement.
    /// </summary>
    private string? ReadingAt(int x, int y)
    {
        return _explorerReading is ({ } reading, var place) ? OnTop(reading, place, x, y, "the model's reading of the latest placement") : null;
    }

    /// <summary>What <paramref name="reading"/>, read on <paramref name="place"/>, shows on top at a point, in words.</summary>
    private static string OnTop(AndroidPlaceReading reading, string? place, int x, int y, string by)
    {
        var hit = reading.At(x, y);
        var what = hit.Outside ? "outside the app's rows, where the model read nothing" :
            hit.Layer is { } layer ? $"{layer.Kind} \"{layer.Name}\"" + (hit.Area is { } on ? $", over drawn area \"{on.Name}\"" +
                (hit.OnMap ? " (a map)" : "") : "") :
            hit.Area is { } area ? $"drawn area \"{area.Name}\" on the content under every layer" + (hit.OnMap ? " (a map)" : "") :
            "the content under every layer, with nothing drawn there";
        return $"{what}, by {by}" + (place is null ? "" : $", on {place}");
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
        return TopAt(nodes, x, y) is { } best ? NodeWords(best) : null;
    }

    /// <summary>A node by its words and kind, as a step names it, as "\"Save\" (Button)" or "Unlabelled ImageButton (fab)".</summary>
    internal static string NodeWords(AndroidTreeNode node)
    {
        var kind = node.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : null;
        if (StepWords(node) is not { } words)
        {
            var id = node.ViewId is { Length: > 0 } view ? $" ({view[(view.LastIndexOf('/') + 1)..]})" : "";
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

    /// <summary>
    /// The problem a tap at the point has for drawn content, judged from the tree with the latest placement's reading
    /// (Rule A): where the model reads a layer on top at the point, the point at least <see cref="LayerEdge"/> pixels
    /// inside its box, and no drawing area on that layer there, a drawing surface the tree shows is under that layer, as
    /// a map is under a sheet whose container the tree gives no words or actions, and the tap is not refused for it, but
    /// only where the model also read a drawing area under that layer at the point, so the tree and the picture agree.
    /// Otherwise, or with no reading, the tree decides as <see cref="DrawnTapProblem(AndroidInteractionSnapshot,
    /// AndroidInteractionPoint)"/> does. Model inference, as current as that placement.
    /// </summary>
    internal string? DrawnTapProblemRead(AndroidInteractionSnapshot current, AndroidInteractionPoint point)
    {
        if (DrawnTapProblem(current, point) is not { } problem || _explorerReading is not ({ } reading, _))
        {
            return DrawnTapProblem(current, point);
        }
        var hit = reading.At(point.X, point.Y);
        if (hit is not { Outside: false, Layer: { } layer, Area: null })
        {
            return problem;
        }
        var (left, top, right, bottom) = reading.PhoneBox(layer.Box);
        if (point.X < left + LayerEdge || point.X >= right - LayerEdge || point.Y < top + LayerEdge || point.Y >= bottom - LayerEdge)
        {
            return problem;
        }
        // The tree and the picture must agree: the model read a drawing area under the layer at the point, as the tree's
        // drawing surface is. Where it read none there, the reading may have left the surface out, and the tree decides.
        var on = IndexOf(reading.Layers, layer) + 1;
        return reading.DrawingAreas.Any(area => (area.On > on || area.On == 0) && Within(reading.PhoneBox(area.Box), point)) ? null : problem;
    }

    private static bool Within((int Left, int Top, int Right, int Bottom) box, AndroidInteractionPoint point) =>
        point.X >= box.Left && point.X < box.Right && point.Y >= box.Top && point.Y < box.Bottom;

    private static int IndexOf(IReadOnlyList<AndroidPlacementModelAnswer.Layer> layers, AndroidPlacementModelAnswer.Layer layer)
    {
        for (var at = 0; at < layers.Count; at++)
        {
            if (ReferenceEquals(layers[at], layer))
            {
                return at;
            }
        }
        return -1;
    }

    /// <summary>
    /// Where a drag may start now (Rule A, part A3): the latest placement's reading, followed to where its layers are on
    /// the current tree and picture, as a check of a start's point in phone pixels for what the drag is meant to move (its
    /// container's box and the boxes that move in it), giving the reason a start is refused, or null where it is allowed. Null with no reading, so starts are judged
    /// as before. A layer that could not be followed is said in the drags' notes. Model inference, followed by the picture,
    /// with the tree's words only proposing a move the picture must confirm (L83).
    /// </summary>
    private Func<AndroidDragContent, int, int, string?>? DragStarts(AndroidInteractionSnapshot current)
    {
        _dragReading = null;
        if (_explorerReading is not ({ } reading, var place))
        {
            return null;
        }
        if (_explorerSeen.Picture is not { } seen || current.Frame is not { } now)
        {
            // Not met: a drag is placed only on a current picture, and a reading is made only from one, which is kept with
            // it (checked in code). Should it ever be, no start is allowed rather than one judged without the pictures.
            return (_, _, _) => "no picture to follow the model's reading by, so no start can be checked against it";
        }
        var (followed, lost) = AndroidDragStarts.Followed(reading, _explorerSeen.Nodes, seen,
            current.App.Items?.Nodes ?? [], now, RelocationSettings);
        foreach (var line in lost)
        {
            _heldDrags.Add(line);
        }
        _dragReading = (followed, place, lost);
        return (content, x, y) => AndroidDragStarts.Refused(followed, content, x, y);
    }

    /// <summary>
    /// The reading the last drag-start check used, for the drag sent next, in words and as read, or null when that check had
    /// no reading; taken, so a later drag never states a check it was not placed by (L79). Every drag is sent just after
    /// its start is checked, so the reading taken is the one its start used. Model inference, followed by the picture,
    /// with the tree's words only proposing a move the picture must confirm (L83).
    /// </summary>
    private (string Words, AndroidPlaceReading Followed, string? Place)? TakeDragReading()
    {
        if (_dragReading is not ({ } followed, var place, var lost))
        {
            return null;
        }
        _dragReading = null;
        var words = $"{followed.Line}; the reading of the latest placement" + (place is null ? "" : $" on {place}") +
            ", followed to where its layers were when the start was checked" +
            (lost.Count == 0 ? "" : "; left out, as not found again: " + string.Join("; ", lost)) + " (model inference)";
        return (words, followed, place);
    }

    /// <summary>How far, in phone pixels, a point must be inside a layer's box for the layer to count as on top there.</summary>
    internal const int LayerEdge = 12;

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

    /// <summary>The investigation modes, with each input they send recorded as a step with the decision its caller stated.</summary>
    internal IAndroidExplorerInputs? Recorded(IAndroidInvestigationModes? modes) => modes is null ? null : new RecordedModes(modes, this);

    private sealed class RecordedModes(IAndroidInvestigationModes inner, AndroidInteractionExploration owner) : IAndroidExplorerInputs
    {
        public Task<string?> SetTalkBackAsync(bool on, AndroidInputDecision decision, CancellationToken cancellation) =>
            owner.StepAsync(on ? AndroidExplorerRecords.TalkBackOn : AndroidExplorerRecords.TalkBackOff, decision,
                () => inner.SetTalkBackAsync(on, cancellation));

        public Task<string?> TabAsync(AndroidInputDecision decision, CancellationToken cancellation) =>
            owner.StepAsync(AndroidExplorerRecords.TabKey, decision, () => inner.TabAsync(cancellation));

        public Task<string?> ShiftTabUnsupportedAsync(CancellationToken cancellation) => inner.ShiftTabUnsupportedAsync(cancellation);

        public Task<string?> ShiftTabAsync(AndroidInputDecision decision, CancellationToken cancellation) =>
            owner.StepAsync(AndroidExplorerRecords.ShiftTabKey, decision, () => inner.ShiftTabAsync(cancellation));

        public async Task<AndroidReopenResult> ReopenAsync(string package, AndroidInputDecision decision, CancellationToken cancellation)
        {
            AndroidReopenResult? result = null;
            await owner.StepAsync(AndroidExplorerRecords.ReopenApp, decision, async () =>
            {
                result = await inner.ReopenAsync(package, cancellation).ConfigureAwait(false);
                return result.Problem;
            }).ConfigureAwait(false);
            return result!;
        }

        public async Task<AndroidReopenResult> RestartAsync(string package, AndroidInputDecision decision, CancellationToken cancellation)
        {
            AndroidReopenResult? result = null;
            await owner.StepAsync(AndroidExplorerRecords.RestartApp, decision, async () =>
            {
                result = await inner.RestartAsync(package, cancellation).ConfigureAwait(false);
                return result.Problem;
            }).ConfigureAwait(false);
            return result!;
        }

        public Task<string?> BackAsync(AndroidInputDecision decision, CancellationToken cancellation) =>
            owner.StepAsync(AndroidExplorerRecords.BackKey, decision, () => inner.BackAsync(cancellation));

        public Task<AndroidFrontTask?> FrontTaskAsync(CancellationToken cancellation) => inner.FrontTaskAsync(cancellation);

        public Task<string?> RestoreAsync(AndroidInputDecision decision) =>
            owner.StepAsync(AndroidExplorerRecords.RestoreModes, decision, inner.RestoreAsync);
    }
}
