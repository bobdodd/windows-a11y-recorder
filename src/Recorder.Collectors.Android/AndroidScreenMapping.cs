using System.Diagnostics;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>Why mapping a screen by scrolling ended.</summary>
public enum AndroidMapEnd
{
    /// <summary>Nothing on the screen scrolls or offers scroll actions in the tree, so no input was sent.</summary>
    NoContainer,
    /// <summary>The phone app could not be asked to scroll, or did not answer.</summary>
    Unavailable,
    /// <summary>Neither the scroll action nor the slow drag moved the content: its end.</summary>
    ReachedEnd,
    /// <summary>A step moved the content but brought nothing new into the tree or the picture.</summary>
    NothingNew,
    /// <summary>A step brought again, in the same order, items mapped already: the list came round to its start.</summary>
    CameRound,
    /// <summary>
    /// The tree and the model agreed the list keeps loading more items of the same kinds, or the model said so where the
    /// tree has no items, and the last step brought no kind of item not mapped already: further steps would bring nothing
    /// new to test.
    /// </summary>
    LoadsMore,
    /// <summary>The container was not found again in the tree after a step.</summary>
    ContainerLost,
    /// <summary>After a step the phone was no longer on the screen being mapped.</summary>
    LeftScreen,
    /// <summary>Physical phone input was detected.</summary>
    PhysicalInput,
    /// <summary>The tester selected Stop exploration while the screen was being mapped.</summary>
    StoppedManually,
}

/// <summary>
/// One input sent while mapping: a scroll action or the slow drag tried after it, with Android's answer and what the
/// trees and pictures showed.
/// </summary>
/// <param name="Purpose">"to the start" before mapping, "forward" while mapping, or "back to the start" after it.</param>
/// <param name="Method">The input in words, such as "scroll action forward" or "slow drag up".</param>
/// <param name="Answer">The phone app's status: Android's answer to an action, or whether a drag was sent.</param>
/// <param name="Settled">False when the container's picture kept changing, so the tree after the step was read without a settled picture.</param>
public sealed record AndroidMapStep(string Purpose, string Method, string Answer, AndroidScrollOutcome Outcome,
    int ShiftX, int ShiftY, int Matched, int Arrived, long? Tree, ulong? Frame, bool Settled)
{
    public bool Moved => Outcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused;

    /// <summary>
    /// True when Android's scroll events showed the container pulled past its scrolling range during the step, as at an
    /// edge: the step reached the edge, whatever the tree read while it was pulled shows.
    /// </summary>
    public bool Edge { get; init; }

    /// <summary>True when Android's scroll events showed the first item in view moving the other way from the step.</summary>
    public bool WrongWay { get; init; }

    /// <summary>What Android's scroll events showed during the step, in words, when they showed an edge or the wrong way.</summary>
    public string? Android { get; init; }
}

/// <summary>One settled view of the container while mapping, with how many items with words it brought that were new.</summary>
public sealed record AndroidMapSegment(int Number, long? Tree, ulong? Frame, int NewItems);

/// <summary>
/// A screen's map (stage 3, step 2 of docs/architecture/android-screen-understanding-plan.md): the main container
/// stepped through to its end and back to the start before the screen is tested. Mapping input is setup, not test
/// evidence.
/// </summary>
public sealed record AndroidScreenMap(AndroidMapEnd End, string Container, IReadOnlyList<AndroidMapSegment> Segments,
    IReadOnlyList<AndroidMapStep> Steps)
{
    /// <summary>Other containers on the screen, such as sideways rows, not mapped yet.</summary>
    public int Others { get; init; }

    /// <summary>The collection's row count where Android gives one; reported, not taken as the end.</summary>
    public int? Rows { get; init; }

    /// <summary>
    /// After mapping, whether the list was back at its start; null when nothing scrolled. True with no
    /// <see cref="BackShift"/> when the first segment's items were back where they were.
    /// </summary>
    public bool? BackAtStart { get; init; }

    /// <summary>
    /// When the way back ended at the edge, by Android's scroll events, with the first segment's items in view but not
    /// where they were: how far they were from there, in pixels, positive right or down. Null otherwise.
    /// </summary>
    public (int X, int Y)? BackShift { get; init; }

    /// <summary>
    /// Steps that moved the content back before mapping began: the screen was first seen part way down, and its start
    /// is where those steps ended.
    /// </summary>
    public int Rewound { get; init; }

    /// <summary>
    /// True when a step back before mapping moved the content but brought nothing new, as in a list that comes round:
    /// no start was found, and mapping began where that step ended.
    /// </summary>
    public bool NoStart { get; init; }

    /// <summary>
    /// When a step back moved the list the other way, the step's number and what Android did, in words: the way back
    /// stopped there.
    /// </summary>
    public string? WrongWay { get; init; }

    /// <summary>
    /// When the list moved on by itself after the recorder's setup steps back to the start, in words for manual review
    /// (see the screen investigation's lists that moved on after input).
    /// </summary>
    public IReadOnlyList<string> RanOn { get; init; } = [];

    /// <summary>More about why mapping ended, when there is more to say.</summary>
    public string? Detail { get; init; }

    /// <summary>What the tree and the model showed about the container's items, when it scrolled.</summary>
    public AndroidListFindings? List { get; init; }

    /// <summary>True when any step moved the content.</summary>
    public bool Scrolls => Steps.Any(step => step.Moved);

    /// <summary>The main container as it was at its start, for testing and for matching later arrivals.</summary>
    internal AndroidScrollTarget? Target { get; init; }

    /// <summary>The way the main container scrolls.</summary>
    internal AndroidScrollAxis Axis { get; init; }

    /// <summary>The items with words that mapping saw whole in the main container, by shape and words.</summary>
    internal IReadOnlySet<string> MappedItems { get; init; } = new HashSet<string>();

    public string Summary
    {
        get
        {
            var count = Segments.Count == 1 ? "1 segment" : $"{Segments.Count} segments";
            var main = End switch
            {
                AndroidMapEnd.NoContainer => "Not mapped: nothing on the screen scrolls or offers scroll actions in the Android tree, so " +
                    "no scrolling input was sent (observation from the tree).",
                AndroidMapEnd.Unavailable => $"Not mapped: the phone app could not scroll {Container}" +
                    (Detail is null ? "." : $" ({Detail}).") + (Scrolls ? $" {count} were mapped before then." : ""),
                AndroidMapEnd.ReachedEnd when !Scrolls => $"{Capital(Container)} fits on the screen: neither the scroll action nor " +
                    "the slow drag moved its content, so the screen is one segment (observation from the trees and pictures).",
                AndroidMapEnd.ReachedEnd => $"Mapped in {count}, stepping {Container} to its end, where neither the scroll action " +
                    "nor the slow drag moved its content (observation from the trees and pictures).",
                AndroidMapEnd.NothingNew => $"Mapped in {count}, stepping {Container} until a step moved its content but brought " +
                    "nothing new into the tree or the picture, as at the end of a list that bounces or of one that comes round to " +
                    "its start (observation from the trees and pictures).",
                AndroidMapEnd.CameRound => $"Mapped in {count}, stepping {Container} until a step brought again, in the same order, " +
                    $"items mapped already{(List?.CameRoundAt is { } round ? $", starting with \"{round}\"" : "")}: the list comes round to " +
                    "its start, so every item in it was mapped once (observation from the tree).",
                AndroidMapEnd.LoadsMore => $"Mapped in {count}, stepping {Container} until it was judged a list that loads more as it is " +
                    "scrolled: " + (List is { HasWords: false } ?
                        "its items have no words in the Android tree, and the model judged from the segment pictures that it keeps " +
                            "loading more (inference from the model)." :
                        "the tree showed steps bringing only more items of kinds mapped already, and the list growing (observation), and " +
                            "the model, asked about the segment pictures, judged that it keeps loading more (inference from the model).") +
                    " Mapping stopped there, because further steps would bring only more of the kinds of item mapped already; items " +
                    "past the mapped part are not mapped or tested.",
                AndroidMapEnd.ContainerLost => $"Mapping stopped after {count}: {Container} was not found again in the Android tree " +
                    "after a step, so testing starts from where the phone was left.",
                AndroidMapEnd.LeftScreen => $"Mapping stopped after {count}: after a step the phone was no longer on this screen" +
                    (Detail is null ? "." : $" ({Detail}).") + " No testing input was sent.",
                AndroidMapEnd.PhysicalInput => $"Mapping stopped after {count}: physical phone input was detected. No testing input was sent.",
                _ => $"Mapping was stopped manually after {count}, so the screen is partly mapped. No testing input was sent.",
            };
            var rows = Rows is { } total ? $" Android reports {total} rows in it; this is reported, not taken as the end of its content." : "";
            var others = Others switch
            {
                0 => "",
                1 => " 1 other scrolling container on the screen, such as a sideways row, is not mapped yet.",
                _ => $" {Others} other scrolling containers on the screen, such as sideways rows, are not mapped yet.",
            };
            var above = Rewound switch
            {
                _ when NoStart => " Stepping back before mapping, a step moved the content but brought nothing new, as in a list " +
                    "that comes round, so no start was found; mapping began, and testing starts, where that step ended " +
                    "(observation from the trees and pictures).",
                0 => "",
                1 => " The screen was first seen part way down: 1 step back reached its start, where mapping began and testing starts.",
                _ => $" The screen was first seen part way down: {Rewound} steps back reached its start, where mapping began and testing starts.",
            };
            var back = BackAtStart switch
            {
                true when BackShift is { } shift => " After mapping, the recorder scrolled back until Android's scroll events showed the " +
                    $"list at its edge, but the first segment's items were {Shift(shift.X, shift.Y)} from where they were, so testing " +
                    "starts from there (observation from the tree and the events).",
                true => " After mapping, the recorder scrolled back to the start, and the first segment's items were where they were " +
                    "(observation from the tree).",
                false => " After mapping, the recorder scrolled back towards the start, but the first segment's items were not where " +
                    "they were, so testing starts from where the scroll back ended (observation from the tree).",
                null => "",
            };
            var wrong = WrongWay is { } way ? $" {way}." : "";
            return main + rows + others + above + back + wrong + (Steps.Count > 0 ? " Mapping input is setup for testing, not test evidence." : "");
        }
    }

    /// <summary>Each step in words, for the report.</summary>
    public IReadOnlyList<string> Lines() => Steps.Select((step, place) =>
        $"Step {place + 1}, {step.Purpose}: {step.Method}. {Answered(step)} {Seen(step)}" +
        (step.Settled ? "" : " The container's picture kept changing, so the tree was read without a settled picture.") +
        (step.Android is { } android ? $" {android}." : "") +
        $" Tree {step.Tree?.ToString() ?? "unknown"}, frame {step.Frame?.ToString() ?? "unknown"}.").ToArray();

    private static string Answered(AndroidMapStep step) => step.Answer switch
    {
        "accepted" => "Android accepted the action.",
        "refused" => "Android refused the action.",
        "dispatched" => "The drag was sent.",
        "node-changed" => "Not sent: the container had changed before the action could be sent.",
        "scope-changed" => "Not sent: the app window had changed.",
        "unsupported-action" => "Not sent: the phone app does not know this action.",
        "expired-or-busy" => "Not sent: the phone app was busy or the request had expired.",
        "gesture-refused" => "Not sent: Android refused the gesture.",
        "gesture-cancelled" => "Android cancelled the gesture part way.",
        "direct-touch-unavailable" => "Not sent: TalkBack's touch exploration was on, where one finger explores rather than drags.",
        "companion-update-required" => "Not sent: the phone app is older than the recorder.",
        "connection-lost" => "Not sent: the phone app connection was lost.",
        var other => $"Not sent: the phone app answered {other}.",
    };

    private static string Seen(AndroidMapStep step) => step.Outcome switch
    {
        AndroidScrollOutcome.NotSent => "",
        AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused => (step.Matched > 0 ?
            $"The content moved: {Items(step.Matched, "matched item")} shifted {Shift(step)}" :
            step.Arrived > 0 ? $"The content moved: {Items(step.Arrived, "new item")} appeared and none of the earlier ones stayed" :
            "The content moved in the picture; the tree has no items with words to match") +
            (step.Outcome == AndroidScrollOutcome.MovedThoughRefused ? ", though Android refused the action." : "."),
        _ => "Nothing was seen to move.",
    };

    /// <summary>The shift in words, by its size and direction: positive is right or down, negative left or up.</summary>
    private static string Shift(AndroidMapStep step) => Shift(step.ShiftX, step.ShiftY);

    private static string Shift(int x, int y)
    {
        var across = x switch { > 0 => Pixels(x, "right"), < 0 => Pixels(-x, "left"), _ => null };
        var along = y switch { > 0 => Pixels(y, "down"), < 0 => Pixels(-y, "up"), _ => null };
        return across is null ? along ?? "0 pixels" : along is null ? across : $"{across} and {along}";

        static string Pixels(int size, string way) => size == 1 ? $"1 pixel {way}" : $"{size} pixels {way}";
    }

    private static string Items(int count, string kind) => count == 1 ? $"1 {kind}" : $"{count} {kind}s";

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}

public sealed partial class AndroidInteractionExploration
{
    private Func<AndroidTalkBackScope, AndroidScrollTarget, AndroidScrollAction, CancellationToken, Task<CompanionNavigationReply>>? _scroll;
    private Func<AndroidTalkBackScope, AndroidInteractionPoint, AndroidInteractionPoint, TimeSpan, CancellationToken,
        Task<CompanionNavigationReply>>? _drag;

    /// <summary>How long the slow drag takes; it is then held still before lifting, so the content is not flung.</summary>
    private static readonly TimeSpan DragLength = TimeSpan.FromMilliseconds(800);

    /// <summary>How long the phone app is given to answer one scroll action or drag before the recorder gives up on it.</summary>
    private static readonly TimeSpan MapAnswer = TimeSpan.FromSeconds(5);

    /// <summary>The share of a container's sampled points that may differ while its picture still counts as unchanged.</summary>
    private const double SamePicture = 0.05;

    internal void ConfigureScrolling(
        Func<AndroidTalkBackScope, AndroidScrollTarget, AndroidScrollAction, CancellationToken, Task<CompanionNavigationReply>>? scroll,
        Func<AndroidTalkBackScope, AndroidInteractionPoint, AndroidInteractionPoint, TimeSpan, CancellationToken,
            Task<CompanionNavigationReply>>? drag)
    {
        _scroll = scroll;
        _drag = drag;
    }

    private Func<AndroidListQuestion, CancellationToken, Task<AndroidListAnswer>>? _askList;

    /// <summary>
    /// How the recorder asks the model about a list while mapping (stage 3, step 3): with the container's segment
    /// pictures so far. Without it, the model is never asked, and a list that keeps loading is mapped until Stop.
    /// </summary>
    public void AskAboutListsWith(Func<AndroidListQuestion, CancellationToken, Task<AndroidListAnswer>>? ask) => _askList = ask;

    private async Task<AndroidListAnswer> AskListAsync(IReadOnlyList<AndroidLivePreviewFrame> views, CancellationToken token)
    {
        if (views.Count == 0)
        {
            return new("no picture of the container could be aligned to the phone", null);
        }
        try
        {
            return await _askList!(AndroidListWatch.Sheet(views), token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !token.IsCancellationRequested)
        {
            return new("the model question failed", null);
        }
    }

    /// <summary>Android's scroll events from the container since <paramref name="cursor"/>.</summary>
    private IEnumerable<AndroidAccessibilityEvent> Scrolls(long cursor, AndroidScrollTarget target) =>
        _signals.After(cursor).Events.OfType<AndroidAccessibilityEvent>().Where(entry => IsScroll(entry, target)).ToArray();

    private static int? RowsOf(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget target) =>
        AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is { CollectionInfo: { RowCount: > 0 } rows } ? rows.RowCount : null;

    private sealed class MapStop(AndroidMapEnd end, string? detail) : Exception(detail)
    {
        public AndroidMapEnd End { get; } = end;
        public string? Detail { get; } = detail;
    }

    /// <summary>
    /// One step's result: the screen after it, the container in it, whether the content moved, whether Android showed the
    /// container pulled at an edge, and Android's events in words when the content moved the other way from the step.
    /// </summary>
    private sealed record MapStepResult(AndroidInteractionSnapshot Current, AndroidScrollTarget Target, bool Moved, bool Edge = false,
        string? WrongWay = null);

    /// <summary>
    /// Maps the screen before it is tested: steps its main container back to its start, then forward one page at a time
    /// with the accessibility scroll action, with a slow drag as the fallback, until a step makes no progress, then back
    /// to that start the same way. Each step is judged by what the trees and pictures show, not by Android's answer.
    /// There is no page limit; an endless list is mapped until the tester stops. Returns null for the map when the
    /// recorder cannot scroll at all, and the screen as the mapping left it, settled.
    /// </summary>
    internal async Task<(AndroidScreenMap? Map, AndroidInteractionSnapshot Current)> MapAsync(AndroidInteractionSnapshot start,
        AndroidNodeBounds? within, string name, IProgress<string>? progress, CancellationToken token)
    {
        if (_scroll is null || start.App.Items is not { } items)
        {
            return (null, start);
        }
        var containers = AndroidScrollContainers.Find(items.Nodes, within);
        if (containers.FirstOrDefault(container => container.Main) is not { } main)
        {
            return (new(AndroidMapEnd.NoContainer, "", [], []) { Others = containers.Count }, start);
        }
        var described = Describe(main, items.Nodes);
        var steps = new List<AndroidMapStep>();
        var segments = new List<AndroidMapSegment>();
        var current = start;
        var target = main.Target;
        var end = AndroidMapEnd.ReachedEnd;
        string? detail = null;
        bool? back = null;
        (int X, int Y)? backShift = null;
        var rewound = 0;
        var repeating = false;
        var ranOnList = new List<string>();
        string? wrongWay = null;
        var watch = new AndroidListWatch();
        AndroidScrollTarget? startTarget = null;
        var answers = new List<AndroidListAnswer>();
        var views = new List<AndroidLivePreviewFrame>();
        string? cameRound = null;
        string? notAsked = null;
        void Keep(AndroidLivePreviewFrame? picture)
        {
            if (picture is not null)
            {
                views.Add(AndroidListWatch.Thumbnail(picture));
            }
        }
        try
        {
            // To the start first: the screen may have been first seen part way down. Each step back must bring
            // something new, so a list that comes round without end is not stepped back for ever.
            progress?.Report($"Mapping {name} by scrolling: finding the start.");
            var (atTop, reference, rewinding, noStart, wentWrong) = await BackAsync(current, target, main.Axis, steps, "to the start", start, token)
                .ConfigureAwait(false);
            if (atTop is null)
            {
                end = AndroidMapEnd.ContainerLost;
                return Finish();
            }
            (current, target, rewound, repeating, wrongWay) = (atTop.Current, atTop.Target, rewinding, noStart, wentWrong);
            _setupStep = null;
            // The start is read from the tree that shows it settled: after a step that reached the edge, the tree read
            // once the motion settled.
            startTarget = Retarget(reference, target) ?? target;
            var top = reference.App.Items!.Nodes;
            var topPicture = Picture(reference, startTarget);
            var seen = AndroidScrollMovement.Words(top, startTarget);
            var lastPicture = topPicture;
            segments.Add(new(1, reference.App.Items.SnapshotIndex, reference.Frame?.Sequence, seen.Count));
            watch.Start(AndroidListWatch.Items(top, startTarget), RowsOf(top, startTarget));
            Keep(topPicture);
            var forwardMoves = 0;
            var nextAsk = 0;
            while (true)
            {
                progress?.Report($"Mapping {name} by scrolling: {Count(segments.Count)} so far. Select Stop exploration to end the run.");
                var cursor = _signals.Cursor;
                var stepsBefore = steps.Count;
                var step = await StepAsync(current, target, main.Axis, forward: true, steps, "forward", start, token).ConfigureAwait(false);
                if (step is null)
                {
                    end = AndroidMapEnd.ContainerLost;
                    break;
                }
                (current, target) = (step.Current, step.Target);
                // New items that arrived while the items before them stayed put: the list grew at its end, which is
                // progress, so mapping goes on though the step did not move the content.
                var arrivedInPlace = steps.Skip(stepsBefore).Any(entry => !entry.Moved && entry.Matched > 0 && entry.Arrived > 0);
                if (!step.Moved && !arrivedInPlace)
                {
                    if (await GrowsAtEndAsync(watch, target, cursor, segments.Count, start, name, progress, token).ConfigureAwait(false) is { } grown)
                    {
                        (current, target) = grown;
                        continue;
                    }
                    end = AndroidMapEnd.ReachedEnd;
                    break;
                }
                if (step.Moved)
                {
                    forwardMoves++;
                }
                var nodes = current.App.Items!.Nodes;
                var finding = watch.Step(AndroidListWatch.Items(nodes, target), RowsOf(nodes, target), Scrolls(cursor, target),
                    arrivedInPlace, segments.Count + 1);
                var words = AndroidScrollMovement.Words(nodes, target);
                var fresh = words.Count(word => !seen.Contains(word));
                var picture = Picture(current, target);
                // With no items with words in the tree, as in a canvas, the picture says whether anything new came.
                var pictureNew = words.Count == 0 && seen.Count == 0 && Changed(lastPicture, picture) == true;
                if (fresh == 0 && !pictureNew)
                {
                    if (finding.CameRound is null &&
                        await GrowsAtEndAsync(watch, target, cursor, segments.Count, start, name, progress, token).ConfigureAwait(false) is { } grown)
                    {
                        (current, target) = grown;
                        continue;
                    }
                    (end, cameRound) = finding.CameRound is { } round ? (AndroidMapEnd.CameRound, round) : (AndroidMapEnd.NothingNew, null);
                    break;
                }
                seen.UnionWith(words);
                lastPicture = picture;
                segments.Add(new(segments.Count + 1, current.App.Items.SnapshotIndex, current.Frame?.Sequence, fresh));
                Keep(picture);
                // Step 3: more of the same kinds and growth in the tree, or no items with words at all, call for the model.
                // It is asked again only once the map has doubled since it was last asked.
                if (((watch.Grew && finding.SameKinds) || !watch.HasWords) && segments.Count >= nextAsk)
                {
                    nextAsk = segments.Count * 2;
                    if (_askList is null)
                    {
                        notAsked = "no model question was available in this run";
                        continue;
                    }
                    var answer = await AskListAsync(views, token).ConfigureAwait(false) with { Segments = segments.Count };
                    answers.Add(answer);
                    if (answer.LoadsMore == true)
                    {
                        end = AndroidMapEnd.LoadsMore;
                        break;
                    }
                }
            }
            if (end != AndroidMapEnd.ContainerLost && forwardMoves > 0)
            {
                // Back to the start found above: until the first segment's items are where they were, or a step does
                // not move, reaches the edge or moves the other way, or the way back has taken more steps than the way
                // there, which is no progress.
                progress?.Report($"Mapping {name}: scrolling back to the start.");
                _setupStep = null;
                var moves = 0;
                var edge = false;
                while (!AtStart(top, topPicture, current, target) && moves <= forwardMoves)
                {
                    var step = await StepAsync(current, target, main.Axis, forward: false, steps, "back to the start", start, token)
                        .ConfigureAwait(false);
                    if (step is null)
                    {
                        detail = "the container was not found again on the way back to the start";
                        break;
                    }
                    (current, target) = (step.Current, step.Target);
                    if (step.WrongWay is { } wrong)
                    {
                        wrongWay = $"Step {steps.Count}, back to the start, moved the list the other way: {wrong}, so the way back stopped there";
                        break;
                    }
                    edge = step.Edge;
                    if (!step.Moved || step.Edge)
                    {
                        break;
                    }
                    moves++;
                }
                if (AtStart(top, topPicture, current, target))
                {
                    back = true;
                }
                else if (edge && EdgeAtStart(top, current, target))
                {
                    // At the edge, but the items are not where they were: said with how far, not as back where they were.
                    var moved = AndroidScrollMovement.Compare(top, current.App.Items!.Nodes, target);
                    (back, backShift) = (true, (moved.ShiftX, moved.ShiftY));
                }
                else
                {
                    back = false;
                }
            }
            // The screen as testing will start from: read once more after the scrolling has ended.
            await _motionSettle(token).ConfigureAwait(false);
            current = Checked(Capture(), start);
            if (forwardMoves > 0 && SetupRanOn(target, "mapping") is { } setup)
            {
                ranOnList.Add(setup);
            }
        }
        catch (MapStop stop)
        {
            end = stop.End;
            detail = stop.Detail;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            end = AndroidMapEnd.StoppedManually;
        }
        return Finish();

        (AndroidScreenMap, AndroidInteractionSnapshot) Finish()
        {
            var rows = AndroidScrollContainers.Find(current.App.Items?.Nodes ?? items.Nodes, within)
                .FirstOrDefault(container => container.Node == main.Node)?.Rows ?? main.Rows;
            return (new(end, described, segments, steps)
            {
                Others = containers.Count - 1, Rows = rows, BackAtStart = back, BackShift = backShift, Detail = detail, Rewound = rewound,
                NoStart = repeating, WrongWay = wrongWay, RanOn = ranOnList, List = segments.Count > 0 ? watch.Findings(answers, cameRound, notAsked) : null,
                Target = startTarget, Axis = main.Axis, MappedItems = watch.Mapped
            }, current);
        }
    }

    /// <summary>
    /// Steps the container back until a step does not move it, reaches the edge, moves it the other way, or moves it but
    /// brings no words not seen since the first view, as in a list that comes round. Returns the last step's result, null
    /// when the container was lost; the screen that is the start, which after a step that reached the edge is the tree
    /// read once the motion settled; how many steps moved; whether the last one moved but brought nothing new; and
    /// Android's events in words when a step moved the other way.
    /// </summary>
    private async Task<(MapStepResult? Last, AndroidInteractionSnapshot Start, int Moves, bool NothingNew, string? WrongWay)> BackAsync(
        AndroidInteractionSnapshot current, AndroidScrollTarget target, AndroidScrollAxis axis, List<AndroidMapStep> steps, string purpose,
        AndroidInteractionSnapshot start, CancellationToken token)
    {
        var seen = AndroidScrollMovement.Words(current.App.Items!.Nodes, target);
        var last = new MapStepResult(current, target, false);
        var moves = 0;
        while (true)
        {
            var step = await StepAsync(last.Current, last.Target, axis, forward: false, steps, purpose, start, token).ConfigureAwait(false);
            if (step is null)
            {
                return (null, current, moves, false, null);
            }
            last = step;
            if (step.WrongWay is { } wrong)
            {
                return (last, last.Current, moves, false, $"Step {steps.Count}, {purpose}, moved the list the other way: {wrong}, so the " +
                    "search for the start stopped there, and mapping began where that step ended");
            }
            var words = AndroidScrollMovement.Words(step.Current.App.Items!.Nodes, step.Target);
            var nothingNew = !words.Any(word => !seen.Contains(word)) && !(words.Count == 0 && seen.Count == 0);
            if (step.Edge)
            {
                // Pulled at the edge: the start, as the tree read once the motion settled shows it. The step counts as a
                // move only when that tree shows the content moved.
                return (last, last.Current, step.Moved ? moves + 1 : moves, false, null);
            }
            if (!step.Moved)
            {
                return (last, last.Current, moves, false, null);
            }
            moves++;
            if (nothingNew)
            {
                return (last, last.Current, moves, true, null);
            }
            seen.UnionWith(words);
        }
    }

    /// <summary>
    /// Before a later visit's input: steps the main container back to its start, as mapping left it, when the first
    /// visit's map showed it scrolls. Returns the screen as it was left, settled.
    /// </summary>
    internal async Task<AndroidInteractionSnapshot> ToStartAsync(AndroidInteractionSnapshot current, AndroidNodeBounds? within,
        CancellationToken token)
    {
        if (_scroll is null || current.App.Items is not { } items ||
            AndroidScrollContainers.Find(items.Nodes, within).FirstOrDefault(container => container.Main) is not { } main)
        {
            return current;
        }
        var start = current;
        try
        {
            await BackAsync(current, main.Target, main.Axis, [], "to the start", start, token).ConfigureAwait(false);
            await _motionSettle(token).ConfigureAwait(false);
            return Checked(Capture(), start);
        }
        catch (MapStop)
        {
            // The investigation's own checks then find where the phone is.
            return Capture() ?? current;
        }
    }

    /// <summary>
    /// During testing, after input scrolled the mapped list: steps it towards the start of testing, as mapping did, until
    /// the items at the start of testing are where they were, a step does not move it, moves it the other way or reaches
    /// the edge, or a step moves it but brings no words not seen since the return began, as in a list that comes round.
    /// The way is forward when Android's first item in view, from the list's last scroll event, is before the one it was at
    /// when testing began, and back otherwise, as when Android gives no item positions; once the way turns, the steps went
    /// past the start, which whole steps cannot reach, so the return stops there. Each check is against
    /// <paramref name="start"/>, the screen as testing began: the same window, and no physical input since. Returns the
    /// screen as it was left, settled, whether it is back at the start, how many inputs were sent, and whether the way
    /// turned.
    /// </summary>
    internal async Task<(AndroidInteractionSnapshot Current, bool AtStart, int Inputs, string? WrongWay, string? RanOn, bool Turned)> ListToStartAsync(
        AndroidInteractionSnapshot current, AndroidInteractionSnapshot start, AndroidScrollTarget target, AndroidScrollAxis axis,
        CancellationToken token)
    {
        var startNodes = start.App.Items!.Nodes;
        var startPicture = Picture(start, target);
        var steps = new List<AndroidMapStep>();
        var located = Retarget(current, target) ?? target;
        var seen = AndroidScrollMovement.Words(current.App.Items!.Nodes, located);
        string? wrongWay = null;
        var startAt = FirstInView(located, start.EventIndex);
        _setupStep = null;
        bool? way = null;
        var turned = false;
        while (!AtStart(startNodes, startPicture, current, located))
        {
            var forward = startAt is { } at && FirstInView(located, null) is { } inView && inView < at;
            if (way is { } before && before != forward)
            {
                turned = true;
                break;
            }
            way = forward;
            var step = await StepAsync(current, located, axis, forward, steps,
                forward ? "forward to the start of testing" : "back to the start", start, token).ConfigureAwait(false);
            if (step is null)
            {
                break;
            }
            (current, located) = (step.Current, step.Target);
            if (step.WrongWay is { } wrong)
            {
                wrongWay = wrong;
                break;
            }
            if (!step.Moved || step.Edge)
            {
                break;
            }
            var words = AndroidScrollMovement.Words(current.App.Items!.Nodes, located);
            if (!words.Any(word => !seen.Contains(word)) && !(words.Count == 0 && seen.Count == 0) &&
                !AtStart(startNodes, startPicture, current, located))
            {
                break;
            }
            seen.UnionWith(words);
        }
        await _motionSettle(token).ConfigureAwait(false);
        current = Checked(Capture(), start);
        var now = Retarget(current, located) ?? located;
        // Testing needs the items where they were, since input goes to the places planned from the start of testing: at
        // the edge with the items elsewhere is not back.
        return (current, AtStart(startNodes, startPicture, current, now), steps.Count, wrongWay,
            steps.Count > 0 ? SetupRanOn(located, "return") : null, turned);
    }

    // The last setup step back to a start: the event cursor before it, its way, its number and what it was for.
    private (long Cursor, bool Forward, int Number, string Purpose)? _setupStep;

    /// <summary>
    /// After the recorder's setup steps back to a start, and once the motion settled: when Android's scroll events from
    /// the last step on, through the settled tree, showed the list's first item in view moving the other way from that
    /// step, the list moved on with no further input, in words for manual review; null otherwise. The step may have reached
    /// the start before the list moved on. <paramref name="label"/> says which steps these were.
    /// </summary>
    private string? SetupRanOn(AndroidScrollTarget target, string label)
    {
        if (_setupStep is not { } step || AndroidListMotion.WrongWay(Scrolls(step.Cursor, target), step.Forward) is not { } wrong)
        {
            return null;
        }
        return $"After the recorder's setup scroll {step.Purpose} ({label} step {step.Number}), the list moved on: {wrong}. A TalkBack " +
            "or keyboard user can lose their place when a list moves on like this. Listed for manual review (observation from the " +
            "events; the input was the recorder's setup scroll, not test input, and what in the app moved the list is not known).";
    }

    /// <summary>
    /// Android's first item in view in the container, from its last scroll event with item positions, up to event index
    /// <paramref name="through"/> or the latest; null when none was kept.
    /// </summary>
    private int? FirstInView(AndroidScrollTarget target, long? through) => _signals.ScrollsAfter(0)
        .Where(entry => (through is null || entry.Index <= through) && IsScroll(entry, target) && AndroidListMotion.Positions(entry))
        .Select(entry => (int?)entry.FromIndex).LastOrDefault();

    /// <summary>
    /// One step: the scroll action, then, when it is not seen to move the content, the slow drag. Null when the
    /// container is not in the tree before the step. When Android's scroll events show the container pulled past its
    /// range, the step reached the edge, and the tree is read again once the motion settles: whether the step moved the
    /// content is judged from that tree against the one before the step, and that tree is the one kept, so a tree read
    /// while the container was pulled is not. A position past the range counts as a pull only when the container's last
    /// scroll event before the step was within it, or there was none: a list can give a position past its range at
    /// rest, and then it says nothing about this step. When Android's first item in view moved the other way from the
    /// step, the result says so with the events.
    /// </summary>
    private async Task<MapStepResult?> StepAsync(AndroidInteractionSnapshot before, AndroidScrollTarget target, AndroidScrollAxis axis,
        bool forward, List<AndroidMapStep> steps, string purpose, AndroidInteractionSnapshot start, CancellationToken token)
    {
        var cursor = _signals.Cursor;
        var first = steps.Count;
        var result = await SendStepAsync(before, target, axis, forward, steps, purpose, start, token).ConfigureAwait(false);
        if (result is null || steps.Count == first)
        {
            return result;
        }
        if (purpose.Contains("to the start", StringComparison.Ordinal))
        {
            _setupStep = (cursor, forward, steps.Count, purpose);
        }
        var scrolls = Scrolls(cursor, target).ToArray();
        var pulled = RestsPastRange(cursor, target, axis) ? null : AndroidListMotion.Pulled(scrolls, axis);
        // Only Android's item positions say which way the list went: items matched by their words can be other items
        // with the same words, as in a list that comes round, so their shift is not taken as the way.
        var wrong = AndroidListMotion.WrongWay(scrolls, forward);
        if (pulled is null && wrong is null)
        {
            return result;
        }
        var words = new List<string>();
        if (pulled is not null)
        {
            words.Add(AndroidListMotion.PulledWords(pulled, axis) + ": the step reached the edge (observation from the event)");
            await _motionSettle(token).ConfigureAwait(false);
            var again = Checked(Capture(), start);
            if (Retarget(again, result.Target) is not { } located)
            {
                return null;
            }
            // Whether the step moved the content is judged from the tree once settled: a pull that springs back leaves the
            // content where it was, while a step that moved it and left the position past the range does not.
            var outcome = Judge(before, again, located, steps[^1].Answer, out var movement);
            steps[^1] = steps[^1] with
            {
                Outcome = outcome, ShiftX = movement.ShiftX, ShiftY = movement.ShiftY, Matched = movement.Matched,
                Arrived = movement.Arrived, Tree = again.App.Items?.SnapshotIndex, Frame = again.Frame?.Sequence
            };
            result = result with
            {
                Current = again, Target = located, Moved = outcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused
            };
            words.Add($"The tree was read again once the motion settled, and the step was judged from it: tree " +
                $"{again.App.Items?.SnapshotIndex.ToString() ?? "unknown"}");
        }
        if (wrong is not null)
        {
            wrong += " (observation from the events)";
            words.Add(wrong);
        }
        steps[^1] = steps[^1] with { Edge = pulled is not null, WrongWay = wrong is not null, Android = string.Join(". ", words) };
        return result with { Edge = pulled is not null, WrongWay = wrong };
    }

    /// <summary>
    /// True when the container's last scroll event before <paramref name="cursor"/> gave a position past its range: the
    /// list rests there, so a position past the range during the next step is not a pull by that step. False when that
    /// event was within the range, or none was kept since the last gap in the events.
    /// </summary>
    private bool RestsPastRange(long cursor, AndroidScrollTarget target, AndroidScrollAxis axis)
    {
        foreach (var entry in _signals.Through(cursor).Reverse())
        {
            if (entry is null)
            {
                return false;
            }
            if (IsScroll(entry, target))
            {
                return AndroidListMotion.IsPulled(entry, axis);
            }
        }
        return false;
    }

    private static bool IsScroll(AndroidAccessibilityEvent entry, AndroidScrollTarget target) =>
        entry.EventTypeName == "TYPE_VIEW_SCROLLED" && entry.Source is { } source && source.ClassName == target.ClassName &&
        AndroidScrollContainers.Area(AndroidScrollContainers.Intersect(source.Bounds, target.Bounds)) > 0;

    private async Task<MapStepResult?> SendStepAsync(AndroidInteractionSnapshot before, AndroidScrollTarget target, AndroidScrollAxis axis,
        bool forward, List<AndroidMapStep> steps, string purpose, AndroidInteractionSnapshot start, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var nodes = before.App.Items!.Nodes;
        if (AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is not { } node)
        {
            return null;
        }
        // Named from the tree just read, so the phone app finds it with the bounds it has now.
        target = AndroidScrollContainers.TargetOf(nodes, node.Index);
        var offered = AndroidScrollContainers.Find(nodes).FirstOrDefault(container => container.Node == node.Index);
        // An action Android does not list is still sent: an app can act on one it does not declare.
        var action = forward ? offered?.Forward ?? AndroidScrollAction.Forward : offered?.Backward ?? AndroidScrollAction.Backward;
        var reply = await AnswerAsync(answer => _scroll!(before.Scope, target, action, answer), token).ConfigureAwait(false);
        var (after, settled) = await MapSettledAsync(target, start, token).ConfigureAwait(false);
        var outcome = Judge(before, after, target, reply.Status, out var movement);
        steps.Add(Step(purpose, $"scroll action {ActionWords(action)}", reply.Status, outcome, movement, after, settled));
        var nextTarget = Retarget(after, target);
        if (outcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused)
        {
            return nextTarget is null ? null : new(after, nextTarget, true);
        }
        if (_drag is null || nextTarget is null || DragPoints(after, nextTarget, axis, forward) is not { } points)
        {
            return nextTarget is null ? null : new(after, nextTarget, false);
        }
        var dragReply = await AnswerAsync(answer => _drag(after.Scope, points.From, points.To, DragLength, answer), token)
            .ConfigureAwait(false);
        var (dragged, dragSettled) = await MapSettledAsync(nextTarget, start, token).ConfigureAwait(false);
        var dragOutcome = Judge(after, dragged, nextTarget, dragReply.Status, out var dragMovement);
        var way = axis == AndroidScrollAxis.Horizontal ? forward ? "left" : "right" : forward ? "up" : "down";
        steps.Add(Step(purpose, $"slow drag {way}", dragReply.Status, dragOutcome, dragMovement, dragged, dragSettled));
        return Retarget(dragged, nextTarget) is { } last ?
            new(dragged, last, dragOutcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused) : null;
    }

    private static AndroidMapStep Step(string purpose, string method, string answer, AndroidScrollOutcome outcome,
        AndroidScrollMovement movement, AndroidInteractionSnapshot after, bool settled) =>
        new(purpose, method, answer, outcome, movement.ShiftX, movement.ShiftY, movement.Matched, movement.Arrived,
            after.App.Items?.SnapshotIndex, after.Frame?.Sequence, settled);

    private static AndroidScrollTarget? Retarget(AndroidInteractionSnapshot snapshot, AndroidScrollTarget target) =>
        snapshot.App.Items?.Nodes is { } nodes && AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is { } node ?
            AndroidScrollContainers.TargetOf(nodes, node.Index) : null;

    private static AndroidScrollOutcome Judge(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after, AndroidScrollTarget target,
        string status, out AndroidScrollMovement movement)
    {
        movement = AndroidScrollMovement.Compare(before.App.Items!.Nodes, after.App.Items!.Nodes, target);
        var after2 = Retarget(after, target) ?? target;
        return AndroidScrollStep.Judge(status, movement, Changed(Picture(before, target), Picture(after, after2)));
    }

    /// <summary>Sends one request and waits for the phone app's answer, giving up after <see cref="MapAnswer"/>.</summary>
    private static async Task<CompanionNavigationReply> AnswerAsync(Func<CancellationToken, Task<CompanionNavigationReply>> send,
        CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(MapAnswer);
        try
        {
            return await send(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new MapStop(AndroidMapEnd.Unavailable, $"the phone app did not answer within {MapAnswer.TotalSeconds:0} s");
        }
    }

    /// <summary>
    /// The screen once the container's picture has stopped changing, read from a tree the phone app took after the
    /// picture it is for; when the picture keeps changing, as with a slide show inside the container, the screen after
    /// the motion settle time, with settled false.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, bool Settled)> MapSettledAsync(AndroidScrollTarget target,
        AndroidInteractionSnapshot start, CancellationToken token)
    {
        await _watchWait(token).ConfigureAwait(false);
        var area = Capture() is { Frame: { } frame } ? Clip(target.Bounds, frame) : null;
        var fresh = area is { } box ? await FreshTreeAsync(box, token).ConfigureAwait(false) : null;
        if (fresh is not null)
        {
            return (Checked(fresh, start), true);
        }
        await _motionSettle(token).ConfigureAwait(false);
        return (Checked(Capture(), start), _requestTrees is null);
    }

    /// <summary>The screen, when it is still the one being mapped and no one has touched the phone.</summary>
    private AndroidInteractionSnapshot Checked(AndroidInteractionSnapshot? current, AndroidInteractionSnapshot start)
    {
        if (current?.App.Items is null)
        {
            throw new MapStop(AndroidMapEnd.LeftScreen, "no active app window with a live Android tree was available");
        }
        if (current.App.Window.Id != start.App.Window.Id || current.PackageName != start.PackageName)
        {
            throw new MapStop(AndroidMapEnd.LeftScreen, current.PackageName == start.PackageName ?
                "another window of the app came to the front" : "another app came to the front");
        }
        var input = _input();
        if (input.Version != start.Input.Version || input.TouchDown)
        {
            throw new MapStop(AndroidMapEnd.PhysicalInput, null);
        }
        return current;
    }

    /// <summary>
    /// Whether the first segment's items are back where they were: matched items that did not shift, or, with no items
    /// with words, a picture of the container that did not change.
    /// </summary>
    private static bool AtStart(IReadOnlyList<AndroidTreeNode> startNodes, AndroidLivePreviewFrame? startPicture,
        AndroidInteractionSnapshot current, AndroidScrollTarget target)
    {
        var movement = AndroidScrollMovement.Compare(startNodes, current.App.Items!.Nodes, target);
        if (movement.Matched > 0)
        {
            return movement.Found && !movement.Shifted;
        }
        return AndroidScrollMovement.Words(startNodes, target).Count == 0 &&
            AndroidScrollMovement.Words(current.App.Items.Nodes, target).Count == 0 &&
            Changed(startPicture, Picture(current, target)) == false;
    }

    /// <summary>
    /// After a step back that reached the edge: the start's items are still in the container and nothing came into
    /// view before them, so the content is at its start, though the tree may show it pulled.
    /// </summary>
    private static bool EdgeAtStart(IReadOnlyList<AndroidTreeNode> startNodes, AndroidInteractionSnapshot current, AndroidScrollTarget target) =>
        AndroidScrollMovement.Compare(startNodes, current.App.Items!.Nodes, target) is { Found: true, Matched: > 0, Arrived: 0 };

    /// <summary>
    /// Before mapping ends where the list seems to end: watches it, with no input, for as long as the quiet watch, for
    /// more items loading, as a feed does once its end has been shown. Returns the screen and the container in it as soon
    /// as Android's item count or row count rises or new items appear, with the growth recorded in the watch; null when
    /// the watch ended with none. Each time mapping goes on from here it has growth as evidence, so a list that has
    /// stopped growing ends.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, AndroidScrollTarget Target)?> GrowsAtEndAsync(AndroidListWatch watch,
        AndroidScrollTarget target, long cursor, int segment, AndroidInteractionSnapshot start, string name, IProgress<string>? progress,
        CancellationToken token)
    {
        if (_quietWatch <= TimeSpan.Zero)
        {
            return null;
        }
        progress?.Report($"Mapping {name}: watching the end of the list for {_quietWatch.TotalSeconds:0} seconds for more items loading. " +
            "Leave the phone untouched.");
        var began = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(began) < _quietWatch)
        {
            await _watchWait(token).ConfigureAwait(false);
            var read = Checked(Capture(), start);
            if (Retarget(read, target) is not { } located)
            {
                return null;
            }
            var nodes = read.App.Items!.Nodes;
            if (watch.Waited(AndroidListWatch.Items(nodes, located), RowsOf(nodes, located), Scrolls(cursor, located), _quietWatch, segment))
            {
                return (read, located);
            }
        }
        return null;
    }

    /// <summary>
    /// The slow drag's start and end: along the container's axis from three quarters to one quarter of its length, at
    /// the place across it that crosses the fewest controls that respond to a touch, so the finger is least likely to
    /// start on one. Null when the container is too small to drag in, or the picture cannot be aligned to the phone.
    /// </summary>
    internal static (AndroidInteractionPoint From, AndroidInteractionPoint To)? DragPoints(AndroidInteractionSnapshot current,
        AndroidScrollTarget target, AndroidScrollAxis axis, bool forward)
    {
        if (!current.HasScreenCoordinates || current.Frame is not { } frame || current.Display is not { } display ||
            Clip(AndroidScrollContainers.Intersect(target.Bounds, current.App.Window.Bounds), frame) is not { } box)
        {
            return null;
        }
        var across = axis == AndroidScrollAxis.Horizontal;
        var length = across ? box.Right - box.Left : box.Bottom - box.Top;
        var breadth = across ? box.Bottom - box.Top : box.Right - box.Left;
        if (length < 40 || breadth < 4)
        {
            return null;
        }
        var near = (across ? box.Left : box.Top) + length / 4;
        var far = (across ? box.Left : box.Top) + length * 3 / 4;
        var (from, to) = forward ? (far, near) : (near, far);
        var touchable = current.App.Items!.Nodes.Where(node => node.VisibleToUser &&
            (node.Clickable || node.LongClickable || node.Actions.Any(entry => entry.Id is 16 or 32))).Select(node => node.Bounds).ToArray();
        var occluders = current.Occluders;
        int? best = null;
        var fewest = int.MaxValue;
        foreach (var share in new[] { 3, 2, 4, 1, 5 })
        {
            var place = (across ? box.Top : box.Left) + breadth * share / 6;
            var line = across ? new AndroidNodeBounds(near, place, far + 1, place + 1) : new AndroidNodeBounds(place, near, place + 1, far + 1);
            if (occluders.Any(overlay => AndroidScrollContainers.Area(AndroidScrollContainers.Intersect(overlay, line)) > 0))
            {
                continue;
            }
            var crossed = touchable.Count(bounds => AndroidScrollContainers.Area(AndroidScrollContainers.Intersect(bounds, line)) > 0 &&
                !AndroidInteractionInventory.Contains(bounds, box));
            if (crossed < fewest)
            {
                (best, fewest) = (place, crossed);
            }
        }
        if (best is not { } at)
        {
            return null;
        }
        AndroidInteractionPoint Point(int along) => across ?
            new(along, at, frame.Width, frame.Height, display.Rotation) : new(at, along, frame.Width, frame.Height, display.Rotation);
        return (Point(from), Point(to));
    }

    /// <summary>The container's area of the picture, or null when the picture cannot be aligned to the phone.</summary>
    private static AndroidLivePreviewFrame? Picture(AndroidInteractionSnapshot snapshot, AndroidScrollTarget target) =>
        snapshot.HasScreenCoordinates && snapshot.Frame is { } frame && Clip(target.Bounds, frame) is { } box ?
            AndroidInvestigationPictures.Pixels(frame, box) : null;

    /// <summary>Whether two pictures of the container differ, or null when either is missing or their sizes differ.</summary>
    private static bool? Changed(AndroidLivePreviewFrame? before, AndroidLivePreviewFrame? after) =>
        before is null || after is null ? null : AndroidSlideShow.Differs(before, after) is { } share ? share > SamePicture : null;

    private static AndroidNodeBounds? Clip(AndroidNodeBounds bounds, AndroidLivePreviewFrame frame)
    {
        var box = AndroidScrollContainers.Intersect(bounds, new(0, 0, frame.Width, frame.Height));
        return box.Right - box.Left >= 2 && box.Bottom - box.Top >= 2 ? box : null;
    }

    private static string Count(int segments) => segments == 1 ? "1 segment" : $"{segments} segments";

    private static string ActionWords(AndroidScrollAction action) => action switch
    {
        AndroidScrollAction.Forward => "forward",
        AndroidScrollAction.Backward => "backward",
        AndroidScrollAction.Up => "up",
        AndroidScrollAction.Down => "down",
        AndroidScrollAction.Left => "left",
        AndroidScrollAction.Right => "right",
        _ => "show on screen",
    };

    /// <summary>The main container in words, such as "the main scrolling container (ScrollView, view id page)".</summary>
    private static string Describe(AndroidScrollContainer main, IReadOnlyList<AndroidTreeNode> nodes)
    {
        var node = nodes.First(entry => entry.Index == main.Node);
        var kind = node.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "unnamed class";
        var id = node.ViewId is { Length: > 0 } view ? $", view id {view[(view.IndexOf('/') + 1)..]}" : "";
        return $"the main scrolling container ({kind}{id})";
    }
}
