using System.Diagnostics;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

public sealed class AndroidInteractionSnapshot
{
    internal AndroidInteractionSnapshot(AndroidLiveTreeSnapshot tree, AndroidLiveWindowSnapshot app,
        AndroidTalkBackScope scope, AndroidLivePreviewSnapshot preview, AndroidDisplayState? display,
        AndroidTalkBackInput input, long cursor, bool feedsReady = true, long eventIndex = 0, long capturedAt = 0)
    {
        EventIndex = eventIndex;
        CapturedAt = capturedAt == 0 ? Stopwatch.GetTimestamp() : capturedAt;
        Tree = tree;
        App = app;
        Scope = scope;
        Preview = preview;
        Display = display;
        Input = input;
        Cursor = cursor;
        FeedsReady = feedsReady;
    }

    public AndroidLiveTreeSnapshot Tree { get; }
    public AndroidLiveWindowSnapshot App { get; }
    public AndroidLivePreviewFrame? Frame => Preview.Frame;
    public string PackageName => Scope.PackageName;
    public bool HasScreenCoordinates => Frame is { PhoneNanoseconds: > 0 } frame &&
        Display is { Rotation: 0 or 90 or 180 or 270, ShownWidth: > 0, ShownHeight: > 0 } display &&
        (frame.Width, frame.Height) == (display.ShownWidth, display.ShownHeight) &&
        !(App.Window.TransitionTimeMilliseconds is > 0 and var changed && frame.ShownPhoneNanoseconds / 1_000_000 < changed) &&
        !(Tree.Index != App.Items?.SnapshotIndex && Tree.EarlierUpdateMissing);
    public IReadOnlyList<AndroidNodeBounds> Occluders => Tree.Windows
        .Where(entry => entry.Window.DisplayId == 0 && entry.Window.Layer > App.Window.Layer)
        .Select(entry => entry.Window.Bounds).ToArray();
    internal AndroidTalkBackScope Scope { get; }
    internal AndroidLivePreviewSnapshot Preview { get; }
    internal AndroidDisplayState? Display { get; }
    internal AndroidTalkBackInput Input { get; }
    internal long Cursor { get; }
    internal bool FeedsReady { get; }
    /// <summary>The index of the last accessibility event seen when this was captured, for the quiet watch's changes.</summary>
    internal long EventIndex { get; }
    /// <summary>The host Stopwatch time of the capture; a copy made from a later tree keeps the first capture's time.</summary>
    internal long CapturedAt { get; }
}

public sealed record AndroidInteractionTapResult(string Evidence, long? ClickEvent = null, ulong? AfterFrame = null)
{
    /// <summary>
    /// The starting node a click event was matched to by its window, package, class and text rather than by its source:
    /// the event had no source, as when the window closed before Android could give it, or its source's reported bounds
    /// had moved off the point, as when the window is sliding away. Null when the source itself covered the point.
    /// </summary>
    public int? LabelledNode { get; init; }

    /// <summary>True when the event had a source whose reported bounds no longer covered the point.</summary>
    public bool MovedSource { get; init; }

    /// <summary>
    /// True when the event's source covered the point but no node of the tree read before the tap had its bounds and
    /// identity, as when its control was moving, such as a drawer sliding away, when Android read it.
    /// </summary>
    public bool ShiftedSource { get; init; }

    /// <summary>
    /// True when <see cref="LabelledNode"/> has no text of its own and was matched by the text its children hold, as
    /// Android fills a view group's click event with its children's text.
    /// </summary>
    public bool ByChildText { get; init; }

    public AndroidTouchOutcome Outcome { get; init; } = ClickEvent.HasValue ? AndroidTouchOutcome.Click :
        AfterFrame.HasValue ? AndroidTouchOutcome.PictureOnly : AndroidTouchOutcome.NoResponse;
}

/// <summary>Reads a live viewport independently of TalkBack and optionally tests one confirmed point.</summary>
public sealed partial class AndroidInteractionExploration
{
    private readonly AndroidLivePreview _preview;
    private readonly AndroidLiveTree _tree;
    private readonly AndroidTalkBackSignals _signals;
    private readonly Func<bool> _ready;
    private readonly Func<AndroidTalkBackInput> _input;
    private readonly Func<long, AndroidDisplayState?> _displayAt;
    private readonly Func<AndroidTalkBackScope, AndroidInteractionPoint, CancellationToken, Task<CompanionNavigationReply>> _dispatch;
    private readonly Func<CancellationToken, Task> _settle;
    private int _probing;

    public AndroidInteractionExploration(AndroidLivePreview preview, AndroidLiveTree tree,
        AndroidAccessibilityCollector events, AndroidTouchCollector touch, AndroidCompanionCollector companion,
        IAdb adb, string serial, AndroidTalkBackCollector? talkBack = null)
        : this(preview, tree, events.LiveSignals,
            () => events.ExplorationEventsAvailable && touch.ExplorationInputAvailable,
            () => touch.ExplorationInput, companion.DisplayAt, companion.ProbeInteractionAsync,
            cancellation => Task.Delay(1100, cancellation))
    {
        _investigationDispatch = companion.CheckInvestigationInputAsync;
        _investigationSwipe = companion.NavigateTalkBackAsync;
        _investigationModes = () => new AndroidInvestigationModes(adb, serial);
        _investigationSupported = () => companion.SupportsScreenInvestigation;
        _quietWatch = TimeSpan.FromSeconds(5);
        _speech = talkBack is null ? null : talkBack.RecentSpeech;
        _talkBackActions = talkBack is null ? null : talkBack.RecentActions;
        _requestTrees = async cancellation => await companion.RequestAccessibilityTreesAsync(cancellation).ConfigureAwait(false);
        _scroll = companion.ScrollAsync;
        _drag = companion.DragAsync;
        _softKeyboard = companion.SetSoftKeyboardHiddenAsync;
        ConfigureTouch(cancellation => AndroidTouchTiming.ReadAsync(adb, serial, cancellation));
    }

    internal AndroidInteractionExploration(AndroidLivePreview preview, AndroidLiveTree tree, AndroidTalkBackSignals signals,
        Func<bool> ready, Func<AndroidTalkBackInput> input, Func<long, AndroidDisplayState?> displayAt,
        Func<AndroidTalkBackScope, AndroidInteractionPoint, CancellationToken, Task<CompanionNavigationReply>> dispatch,
        Func<CancellationToken, Task> settle)
    {
        _preview = preview;
        _tree = tree;
        _signals = signals;
        _ready = ready;
        _input = input;
        _displayAt = displayAt;
        _dispatch = dispatch;
        _settle = settle;
    }

    public AndroidInteractionSnapshot? Capture()
    {
        var ready = _ready();
        var input = _input();
        var cursor = _signals.Cursor;
        var eventIndex = _signals.EventIndex;
        var picture = _preview.Current;
        var current = _tree.Current;
        var app = AndroidTalkBackScope.ActiveApp(current);
        if (current.State != AndroidLiveTreeState.Observed ||
            app?.Items?.Nodes.FirstOrDefault()?.PackageName is not { Length: > 0 } package)
        {
            return null;
        }
        var display = picture.Frame?.PhoneNanoseconds is { } time ? _displayAt(time) : null;
        return new(current, app, new(app.Window, package), picture, display, input, cursor, ready, eventIndex);
    }

    public string? TapProblem(AndroidInteractionSnapshot snapshot, AndroidNodeBounds box)
    {
        if (!snapshot.HasScreenCoordinates || snapshot.Frame is not { } frame)
        {
            return "The picture could not be mapped to phone coordinates. Refresh on a settled screen.";
        }
        if (!_ready())
        {
            return "Live accessibility events and physical touch monitoring are required to send a test tap.";
        }
        var current = Capture();
        var input = _input();
        if (current?.App.Items?.SnapshotIndex != snapshot.App.Items?.SnapshotIndex ||
            current?.Tree.State != AndroidLiveTreeState.Observed || current.Tree.EarlierUpdateMissing ||
            !SameWindow(snapshot, current.App) || current.Preview.StreamSession != snapshot.Preview.StreamSession ||
            current.Frame?.Sequence != frame.Sequence ||
            input.Version != snapshot.Input.Version || input.TouchDown ||
            (input.LastAt > 0 && Stopwatch.GetElapsedTime(input.LastAt) < TimeSpan.FromMilliseconds(400)))
        {
            return "The picture, active window, tree or physical input changed. Refresh the scan before testing.";
        }
        var changes = _signals.After(snapshot.Cursor);
        if (changes.Gap || changes.Events.Any(entry => entry is null ||
            entry.EventTypeName is AndroidAccessibilityRecords.WindowStateChangedName or
                AndroidAccessibilityRecords.WindowsChangedName or "TYPE_VIEW_SCROLLED" or "TYPE_VIEW_CLICKED" or
                "TYPE_VIEW_LONG_CLICKED" or "TYPE_VIEW_TEXT_CHANGED"))
        {
            return "The screen changed or events are missing. Refresh the scan before testing.";
        }
        if (!AndroidInteractionInventory.Contains(new(0, 0, frame.Width, frame.Height), box))
        {
            return "The selected bounds are not fully inside the recorded picture.";
        }
        var (x, y) = Center(box);
        var pointBox = new AndroidNodeBounds(x - 1, y - 1, x + 2, y + 2);
        if (x < 2 || y < 2 || x >= frame.Width - 2 || y >= frame.Height - 2 ||
            !AndroidInteractionInventory.Contains(current.App.Window.Bounds, pointBox) ||
            current.Occluders.Any(overlay => AndroidInteractionInventory.Intersection(overlay, pointBox) is not null))
        {
            return "The test point is outside the app or covered by another window.";
        }
        return null;
    }

    public async Task<AndroidInteractionTapResult> TapAsync(AndroidInteractionSnapshot snapshot, AndroidNodeBounds box,
        int candidateNumber, Func<string, bool> recordMarker, CancellationToken cancellation)
    {
        if (Interlocked.Exchange(ref _probing, 1) != 0)
        {
            return new("A test tap is already in progress.");
        }
        var id = Guid.NewGuid().ToString("N")[..8];
        var began = false;
        AndroidInteractionTapResult result = new("Observation ended before a result could be verified.");
        // The tester's probe of one candidate: its box is the candidate's, chosen by the tester.
        var tap = new AndroidInputDecision(AndroidExplorerRecords.TestingByDirectTouch, $"the tester's probe of candidate {candidateNumber}",
            AndroidExplorerRules.TesterProbe, new AndroidPlannedTarget($"candidate {candidateNumber}", box, "the tester's choice of candidate"));
        try
        {
            cancellation.ThrowIfCancellationRequested();
            if (TapProblem(snapshot, box) is { } problem)
            {
                return result = new(problem);
            }
            var (x, y) = Center(box);
            var before = snapshot.Frame!;
            began = recordMarker($"Recorder interaction probe {id}: started; candidate {candidateNumber}, " +
                $"window {snapshot.App.Window.Id}, frame {before.Sequence}, point ({x}, {y}).");
            if (!began)
            {
                return result = new("The recording no longer accepts annotations. No tap was sent.");
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            AndroidInteractionPoint probe = new(x, y, before.Width, before.Height, snapshot.Display!.Rotation);
            var reply = await StepAsync(AndroidExplorerRecords.Tap, probe, null, null, null, tap,
                () => _dispatch(snapshot.Scope, probe, timeout.Token)).ConfigureAwait(false);
            if (reply.Status != "dispatched" || reply.Started <= 0)
            {
                return result = new(reply.Status switch
                {
                    "direct-touch-unavailable" => "Tap refused. Turn off TalkBack touch exploration and magnification for direct touch.",
                    "scope-changed" => "Tap refused. The phone could not verify the active window, display or test point.",
                    "gesture-cancelled" => "Android cancelled the touch. Activation is unknown.",
                    _ => $"No completed tap was verified ({reply.Status}). Activation is unknown."
                });
            }
            await _settle(cancellation).ConfigureAwait(false);
            var afterTree = _tree.Current;
            var after = _preview.Current;
            var batch = _signals.After(snapshot.Cursor);
            if (!_ready() || _input().Version != snapshot.Input.Version || batch.Gap ||
                batch.Events.Any(change => change is null))
            {
                return result = new("Android completed the tap, but other touch input or missing evidence makes the response uncertain.");
            }
            var started = reply.Started;
            var clicks = batch.Events.OfType<AndroidAccessibilityEvent>()
                .Where(change => MatchesClick(change, snapshot.Scope, started, x, y)).Take(2).ToArray();
            if (clicks.Length == 1)
            {
                return result = new($"Android reported a click with source bounds covering the point (event {clicks[0].Index}).",
                    clicks[0].Index);
            }
            if (clicks.Length > 1)
            {
                return result = new("Multiple click events followed the tap. The affected target is uncertain.");
            }
            if (afterTree.State != AndroidLiveTreeState.Observed ||
                !SameWindow(snapshot, AndroidTalkBackScope.ActiveApp(afterTree)) ||
                batch.Events.OfType<AndroidAccessibilityEvent>().Any(change =>
                    (change.ReceivedPhoneNanoseconds >= started && change.EventTypeName is
                        AndroidAccessibilityRecords.WindowsChangedName or AndroidAccessibilityRecords.WindowStateChangedName
                        or "TYPE_VIEW_SCROLLED")))
            {
                return result = new("The window or viewport changed after the tap. No click source was matched to the point.");
            }
            if (after.StreamSession != snapshot.Preview.StreamSession || after.Frame is not { } next ||
                next.Width != before.Width || next.Height != before.Height ||
                (next.Sequence > before.Sequence && (next.PhoneNanoseconds is not { } time ||
                    _displayAt(time)?.Rotation != snapshot.Display!.Rotation)))
            {
                return result = new("Android completed the tap, but comparable screen evidence is unavailable.");
            }
            // Identical frames are deduplicated; the settled result may first appear just after the 55 ms touch.
            if (next.Sequence > before.Sequence && next.PhoneNanoseconds >= started + 55_000_000 &&
                PixelsChanged(before, next, box))
            {
                return result = new($"Pixels at the test target changed after the tap (frame {next.Sequence}); " +
                    "no Android click source was matched. Review the recording to verify what changed.", AfterFrame: next.Sequence);
            }
            return result = new("No target response was corroborated by a click event or a comparable later picture. " +
                "This does not show that the target is inactive.");
        }
        catch (Exception exception) when (exception is OperationCanceledException or CompanionUnavailableException or ObjectDisposedException)
        {
            return result = new(began ? "Observation stopped or timed out; a tap might have been sent. Activation is unknown."
                : "Observation stopped before a tap was requested.");
        }
        finally
        {
            if (began)
            {
                recordMarker($"Recorder interaction probe {id}: ended. {result.Evidence}");
            }
            Judged(tap, result.Evidence);
            Volatile.Write(ref _probing, 0);
        }
    }

    private static bool SameWindow(AndroidInteractionSnapshot before, AndroidLiveWindowSnapshot? after, bool compareLayer = true) =>
        after?.Window is { } window && before.App.Window.Id == window.Id &&
        before.App.Window.Bounds == window.Bounds && (!compareLayer || before.App.Window.Layer == window.Layer) &&
        before.App.Window.TransitionTimeMilliseconds == window.TransitionTimeMilliseconds &&
        string.Equals(before.PackageName, after.Items?.Nodes.FirstOrDefault()?.PackageName, StringComparison.Ordinal);

    public static (int X, int Y) Center(AndroidNodeBounds bounds) =>
        (bounds.Left + (bounds.Right - bounds.Left) / 2, bounds.Top + (bounds.Bottom - bounds.Top) / 2);

    internal static bool MatchesClick(AndroidAccessibilityEvent change, AndroidTalkBackScope scope, long started, int x, int y) =>
        change.EventTypeName == "TYPE_VIEW_CLICKED" && change.WindowId == scope.Window.Id && change.DisplayId is null or 0 &&
        string.Equals(change.PackageName, scope.PackageName, StringComparison.Ordinal) &&
        change.ReceivedPhoneNanoseconds >= started && change.ReceivedPhoneNanoseconds - started <= 1_700_000_000 &&
        change.EventTimeMilliseconds >= (started - 500_000) / 1_000_000 &&
        change.Source is { } source && source.WindowId == scope.Window.Id &&
        string.Equals(source.PackageName, scope.PackageName, StringComparison.Ordinal) &&
        AndroidInteractionInventory.Contains(source.Bounds, new(x, y, x + 1, y + 1));

    /// <summary>
    /// A click event whose source cannot place it at the point, matched to the one visible starting node in the same
    /// window with the event's class and text (or description) that covers the point. A node with no text of its own
    /// matches by the text its children hold, joined in the tree's order, as Android fills a view group's click event
    /// with the text of its children (<see cref="ChildText"/>). The event either has no source, as
    /// when the click closed its window first, or a source with the same window, class, text, description and view ID as
    /// that node whose reported bounds no longer cover the point, as when the window is sliding away. With
    /// <paramref name="covering"/>, the source may cover the point, for a source whose bounds match no node because its
    /// control was moving when Android read it. Null when the source covers the point and <paramref name="covering"/> is
    /// not set, the event lacks a label, or the fields match no node or several.
    /// </summary>
    internal static AndroidTreeNode? LabelledClickNode(AndroidAccessibilityEvent change, AndroidInteractionSnapshot before,
        long started, int x, int y, bool covering = false)
    {
        var point = new AndroidNodeBounds(x, y, x + 1, y + 1);
        if (change.EventTypeName != "TYPE_VIEW_CLICKED" || change.WindowId != before.Scope.Window.Id ||
            !covering && change.Source is { } over && AndroidInteractionInventory.Contains(over.Bounds, point) ||
            change.DisplayId is not (null or 0) || !string.Equals(change.PackageName, before.PackageName, StringComparison.Ordinal) ||
            change.ReceivedPhoneNanoseconds < started || change.ReceivedPhoneNanoseconds - started > 1_700_000_000 ||
            change.EventTimeMilliseconds < (started - 500_000) / 1_000_000 || string.IsNullOrEmpty(change.ClassName) ||
            before.App.Items is not { } items)
        {
            return null;
        }
        var text = string.Join(" ", change.Text);
        var description = change.ContentDescription;
        if (string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(description))
        {
            return null;
        }
        var labelled = items.Nodes.Where(node => node.VisibleToUser && !node.Password && node.WindowId == change.WindowId &&
            string.Equals(node.ClassName, change.ClassName, StringComparison.Ordinal) &&
            (string.IsNullOrWhiteSpace(text) || string.Equals(node.Text, text, StringComparison.Ordinal) ||
                string.IsNullOrEmpty(node.Text) && string.Equals(ChildText(node, items.Nodes), text, StringComparison.Ordinal)) &&
            (string.IsNullOrWhiteSpace(description) || string.Equals(node.ContentDescription, description, StringComparison.Ordinal)))
            .Take(2).ToArray();
        if (labelled.Length != 1 || !AndroidInteractionInventory.Contains(labelled[0].Bounds, point))
        {
            return null;
        }
        var node = labelled[0];
        return change.Source is not { } source || source.WindowId == node.WindowId && !source.Password &&
            string.Equals(source.ClassName, node.ClassName, StringComparison.Ordinal) &&
            string.Equals(source.Text, node.Text, StringComparison.Ordinal) &&
            string.Equals(source.ContentDescription, node.ContentDescription, StringComparison.Ordinal) &&
            string.Equals(source.ViewId, node.ViewId, StringComparison.Ordinal) ? node : null;
    }

    /// <summary>
    /// The text Android puts in a click event for a view group with no text of its own: the text of each node below it
    /// in the window's tree, in the tree's order, joined by spaces. Null when a node below it is a password field, whose
    /// text Android leaves out, or none holds text.
    /// </summary>
    internal static string? ChildText(AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> nodes)
    {
        var below = new HashSet<int> { node.Index };
        var parts = new List<string>();
        foreach (var entry in nodes.Where(entry => entry.WindowId == node.WindowId).OrderBy(entry => entry.Index))
        {
            if (entry.Index == node.Index || entry.Parent is not { } parent || !below.Contains(parent))
            {
                continue;
            }
            below.Add(entry.Index);
            if (entry.Password)
            {
                return null;
            }
            if (!string.IsNullOrEmpty(entry.Text))
            {
                parts.Add(entry.Text);
            }
        }
        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private static AndroidNodeBounds PointPictureRegion(AndroidNodeBounds box)
    {
        var (x, y) = Center(box);
        return new(Math.Max(box.Left, x - 72), Math.Max(box.Top, y - 40), Math.Min(box.Right, x + 73), Math.Min(box.Bottom, y + 41));
    }

    internal static bool PixelsChanged(AndroidLivePreviewFrame before, AndroidLivePreviewFrame after, AndroidNodeBounds box,
        AndroidPreviewMotion? motion = null, IReadOnlyList<AndroidPictureExclusion>? excluded = null)
    {
        var region = AndroidInteractionInventory.Intersection(PointPictureRegion(box), new(0, 0, before.Width, before.Height));
        if (region is null || (before.Width, before.Height) != (after.Width, after.Height) ||
            before.Rgb.Length != (long)before.Width * before.Height * 3 || after.Rgb.Length != before.Rgb.Length)
        {
            return false;
        }
        int samples = 0, changed = 0;
        var first = before.Rgb.Span;
        var second = after.Rgb.Span;
        for (var row = region.Top; row < region.Bottom; row += 2)
        {
            for (var col = region.Left; col < region.Right; col += 2)
            {
                if (motion?.AtPixel(col, row) == true || excluded?.Any(area => area.Contains(col, row)) == true)
                {
                    continue;
                }
                var offset = (row * before.Width + col) * 3;
                samples++;
                if (Math.Abs(first[offset] - second[offset]) + Math.Abs(first[offset + 1] - second[offset + 1]) +
                    Math.Abs(first[offset + 2] - second[offset + 2]) >= 30)
                {
                    changed++;
                }
            }
        }
        return changed >= 8 && changed * 100 >= samples * 18;
    }
}
