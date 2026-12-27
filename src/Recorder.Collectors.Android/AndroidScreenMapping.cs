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
    /// <summary>
    /// A step moved the container's items in the tree, but Android sent no scroll event from it while its other events
    /// came: a change of layout, such as a panel that slides, not a scroll. The recorder then returned towards the screen
    /// as first seen.
    /// </summary>
    LayoutChanged,
    /// <summary>After a step the phone was no longer on the screen being mapped.</summary>
    LeftScreen,
    /// <summary>
    /// Android reported a touch and hold on a control of the app during a setup drag, which can open its menu or list, so
    /// mapping went no further.
    /// </summary>
    LongPressed,
    /// <summary>
    /// A step opened a panel inside the app's window, such as a dropdown's list, rather than scrolling, so mapping went no
    /// further (stage 3a).
    /// </summary>
    PanelOpened,
    /// <summary>
    /// A scroll step changed the value of the container it was sent to while nothing moved, as on a control that holds a
    /// value the tree does not show as one; the step was undone where it could be, and the control left out of mapping.
    /// </summary>
    ValueControl,
    /// <summary>Physical phone input was detected.</summary>
    PhysicalInput,
    /// <summary>The tester selected Stop exploration while the screen was being mapped.</summary>
    StoppedManually,
}

/// <summary>
/// One input sent while mapping: a scroll action or the slow drag tried after it, with Android's answer and what the
/// trees and pictures showed.
/// </summary>
/// <param name="Purpose">"to the start" before mapping, "forward" while mapping, "back to the start" after it, or "back to
/// the screen as first seen" after a step taken as a change of layout.</param>
/// <param name="Method">The input in words, such as "scroll action forward" or "slow drag up".</param>
/// <param name="Answer">The phone app's status: Android's answer to an action, or whether a drag was sent.</param>
/// <param name="Settled">False when the container's picture kept changing, so the tree after the step was read without a settled picture.</param>
public sealed record AndroidMapStep(string Purpose, string Method, string Answer, AndroidScrollOutcome Outcome,
    int ShiftX, int ShiftY, int Matched, int Arrived, long? Tree, ulong? Frame, bool Settled)
{
    public bool Moved => Outcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused;

    /// <summary>Where a drag began, in screen pixels; null for a scroll action.</summary>
    public (int X, int Y)? DragFrom { get; init; }

    /// <summary>Where a drag ended, in screen pixels; null for a scroll action.</summary>
    public (int X, int Y)? DragTo { get; init; }

    /// <summary>
    /// True when Android's scroll events showed the container pulled past its scrolling range during the step, as at an
    /// edge: the step reached the edge, whatever the tree read while it was pulled shows.
    /// </summary>
    public bool Edge { get; init; }

    /// <summary>True when Android's scroll events showed the first item in view moving the other way from the step.</summary>
    public bool WrongWay { get; init; }

    /// <summary>
    /// For a step whose outcome is <see cref="AndroidScrollOutcome.Stopped"/>: what stopped mapping after the input was
    /// sent and before what it did could be judged, in words.
    /// </summary>
    public string? Stop { get; init; }

    /// <summary>What Android's scroll events showed during the step, in words, when they showed an edge or the wrong way.</summary>
    public string? Android { get; init; }

    /// <summary>
    /// True when the step moved the container's items in the tree but Android sent no scroll event from it while its
    /// other events came, so it was taken as a change of layout, not a scroll.
    /// </summary>
    public bool Layout { get; init; }

    /// <summary>
    /// True when the step's items were matched by the row and column Android gives each item, not by their words, so a
    /// label that comes round again in the list could not be taken for the same item.
    /// </summary>
    public bool ByPosition { get; init; }
}

/// <summary>
/// When mapping judged the list to keep loading more: after how many segments, and how mapping then saw everything the
/// list had loaded at that point, in words with their evidence status. <paramref name="Reached"/> is null when mapping
/// ended another way first, or stopped at the judgment; <paramref name="WentOn"/> is false when it stopped there because
/// nothing showed how much the list had loaded.
/// </summary>
public sealed record AndroidMapLoaded(int JudgedAt, string? Reached, bool WentOn);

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

    /// <summary>For a panel over another screen, the scrolling containers outside the panel, left out: they belong to the screen behind.</summary>
    public int Behind { get; init; }

    /// <summary>
    /// What mapping saw drawn over the container in the trees it read, by <see cref="AndroidScrollContainers.BranchesOver"/>,
    /// as a button that shows once the list has scrolled: an arrival with these over the container can still be the screen.
    /// </summary>
    public IReadOnlySet<string> Over { get; init; } = new HashSet<string>();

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

    /// <summary>
    /// When no step back was sent to find the start, because the list showed it was at its start: where its first item in
    /// view was seen, "the tree" or "Android's scroll events". Null otherwise.
    /// </summary>
    public string? ShownAtStart { get; init; }

    /// <summary>More about why mapping ended, when there is more to say.</summary>
    public string? Detail { get; init; }

    /// <summary>
    /// Nodes that scroll or offer scroll actions but were left out of mapping as controls that hold a value, such as a
    /// dropdown, seek bar, number picker or switch, each with why, in words (stage 3a, change 1).
    /// </summary>
    public IReadOnlyList<string> LeftOut { get; init; } = [];

    /// <summary>How setup drags were timed and placed for the phone's touch and hold delay and density, in words; null when none was planned.</summary>
    public string? Touch { get; init; }

    /// <summary>
    /// For a mapping that ended with <see cref="AndroidMapEnd.PanelOpened"/>, the panel's area, and the area and class of
    /// the node it is known again by.
    /// </summary>
    internal (AndroidNodeBounds Bounds, AndroidNodeBounds KeyBounds, string? KeyClass)? OpenedPanel { get; init; }

    /// <summary>
    /// Where a slow drag would have gone down and up on one control that responds to a touch: each drag moved off it or not
    /// sent, in words.
    /// </summary>
    public IReadOnlyList<string> Drags { get; init; } = [];

    /// <summary>
    /// When mapping stopped because a setup input opened another window of the app: what the recorder did to close it and
    /// what it found after, in words (stage 3a, change 4). Null otherwise.
    /// </summary>
    public string? Undo { get; init; }

    /// <summary>When a scroll step changed a control's value while nothing moved: what was undone and how, in words.</summary>
    public string? ValueRestored { get; init; }

    /// <summary>
    /// Mappings of this screen that stopped at a control holding a value, in order, before this one ran with those
    /// controls left out; each keeps its own steps for the report.
    /// </summary>
    public IReadOnlyList<AndroidScreenMap> Earlier { get; init; } = [];

    /// <summary>What the tree and the model showed about the container's items, when it scrolled.</summary>
    public AndroidListFindings? List { get; init; }

    /// <summary>
    /// The segments stitched into one screen, placed by the items matched across steps or by Android's scroll distance,
    /// when steps brought more than one segment and none was taken as a change of layout; null otherwise.
    /// </summary>
    public AndroidScreenStitch? Stitch { get; init; }

    /// <summary>When the list was judged to keep loading more, what mapping did then; null when it was not.</summary>
    public AndroidMapLoaded? Loaded { get; init; }

    /// <summary>Each segment's tree, picture and scroll events, for stitching again with what testing later scrolled to.</summary>
    internal IReadOnlyList<AndroidScreenStitch.Piece> Pieces { get; init; } = [];

    /// <summary>The views of the list that testing scrolled to on this screen's visits so far, stitched after mapping's segments.</summary>
    internal IReadOnlyList<AndroidListView> Tested { get; init; } = [];

    /// <summary>True when any step moved the content by scrolling: never when a step was taken as a change of layout.</summary>
    public bool Scrolls => LayoutStep is null && Steps.Any(step => step.Moved);

    /// <summary>The number of the step taken as a change of layout, not a scroll; null for none.</summary>
    public int? LayoutStep { get; init; }

    /// <summary>
    /// After a change of layout, whether the recorder brought the screen back to how it was first seen: the first-seen
    /// items back where they were. Null when there was no change of layout, or the return was stopped.
    /// </summary>
    public bool? Restored { get; init; }

    /// <summary>When the screen as first seen was not reached after a change of layout, why the return ended, in words.</summary>
    public string? RestoreEnded { get; init; }

    /// <summary>
    /// When the screen was taken as brought back with the first-seen items as close to where they were as the return's
    /// measured drags had landed them, rather than drag further away and back again: how many pixels they were from
    /// there. Null otherwise.
    /// </summary>
    public int? RestoredOff { get; init; }

    /// <summary>
    /// The container whose step was taken as a change of layout, as first seen, for knowing the screen again with its
    /// content left elsewhere; null when no step was.
    /// </summary>
    internal AndroidScrollTarget? LayoutTarget { get; init; }

    /// <summary>The purpose of the inputs that return the screen to how it was first seen after a change of layout.</summary>
    internal const string RestorePurpose = "back to the screen as first seen";

    /// <summary>The main container as it was at its start, for testing and for matching later arrivals.</summary>
    internal AndroidScrollTarget? Target { get; init; }

    /// <summary>The way the main container scrolls.</summary>
    internal AndroidScrollAxis Axis { get; init; }

    /// <summary>The items with words that mapping saw whole in the main container, by shape and words.</summary>
    internal IReadOnlySet<string> MappedItems { get; init; } = new HashSet<string>();

    /// <summary>
    /// The positions Android gave the items mapping saw in the main container, whole or cut; none when Android gave none
    /// or they could not be trusted to follow the items.
    /// </summary>
    internal IReadOnlySet<(int Row, int Column)> MappedPlaces { get; init; } = new HashSet<(int Row, int Column)>();

    /// <summary>
    /// For a report's summary: how many segments mapping took and, when testing scrolled the list further and its views
    /// were added as segments, how many it added and how many placed segments the stitched screen has, so the count agrees
    /// with the stitched screen's.
    /// </summary>
    public string SegmentCount
    {
        get
        {
            var mapped = Segments.Count == 1 ? "1 segment" : $"{Segments.Count} segments";
            if (Stitch is not { } stitch || stitch.Segments.Count(segment => segment.Found is not null) is not (> 0 and var added))
            {
                return mapped;
            }
            var placed = stitch.Segments.Count(segment => segment.Placed);
            return $"{mapped}, and testing scrolled the list further, adding {(added == 1 ? "1 segment" : $"{added} segments")}, so " +
                $"the stitched screen has {(placed == 1 ? "1 placed segment" : $"{placed} placed segments")}";
        }
    }

    public string Summary
    {
        get
        {
            var count = Segments.Count == 1 ? "1 segment" : $"{Segments.Count} segments";
            var main = End switch
            {
                AndroidMapEnd.NoContainer when LeftOut.Count > 0 => $"Not mapped: nothing {(Behind > 0 ? "in the panel" : "on the screen")} " +
                    "that scrolls or offers scroll actions in the Android tree is a container of content, so no scrolling input was " +
                    "sent (observation from the tree).",
                AndroidMapEnd.NoContainer when Behind > 0 => "Not mapped: nothing in the panel scrolls or offers scroll actions in the " +
                    "Android tree, so no scrolling input was sent (observation from the tree).",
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
                AndroidMapEnd.CameRound when List is { CameRoundByPositions: true } => $"Mapped in {count}, stepping {Container} until a " +
                    "step brought, at positions in the list not mapped before, by Android's row numbers, only items whose words were " +
                    $"mapped already{(List.CameRoundAt is { } round ? $", starting with \"{round}\"" : "")}: the list comes round to " +
                    "items mapped already, so every different item in it was mapped once (observation from the tree; that the list " +
                    "goes on repeating them is inference).",
                AndroidMapEnd.CameRound => $"Mapped in {count}, stepping {Container} until a step brought again, in the same order, " +
                    $"items mapped already{(List?.CameRoundAt is { } round ? $", starting with \"{round}\"" : "")}: the list comes round to " +
                    "its start, so every item in it was mapped once (observation from the tree).",
                AndroidMapEnd.LoadsMore => $"Mapped in {count}, stepping {Container}, which was judged a list that loads more as it is " +
                    "scrolled: " + (List is { HasWords: false } ?
                        "its items have no words in the Android tree, and the model judged from the segment pictures that it keeps " +
                            "loading more (inference from the model)." :
                        "the tree showed steps bringing only more items of kinds mapped already, and the list growing (observation), and " +
                            "the model, asked about the segment pictures, judged that it keeps loading more (inference from the model).") +
                    Judged(),
                AndroidMapEnd.ContainerLost => $"Mapping stopped after {count}: {Container} was not found again in the Android tree " +
                    "after a step, so testing starts from where the phone was left.",
                AndroidMapEnd.LayoutChanged => $"Mapping stopped at step {LayoutStep}: it moved the items of {Container} in the Android " +
                    "tree, but Android sent no scroll event from it during the step, though its other events came, so the step was " +
                    "taken as a change of layout, such as a panel that slides or changes size, not a scroll (observation from the " +
                    "events and the tree). " + Restore(),
                AndroidMapEnd.LeftScreen => $"Mapping stopped after {count}: after a step the phone was no longer on this screen" +
                    (Detail is null ? "." : $" ({Detail}).") + " No testing input was sent.",
                AndroidMapEnd.LongPressed => $"Mapping stopped after {count}: {Detail ?? "Android reported a touch and hold during a setup drag"} " +
                    "(observation from Android's events). A touch and hold can open a control's menu or list, so mapping went no " +
                    "further. No testing input was sent.",
                AndroidMapEnd.PanelOpened => $"Mapping stopped after {count}: a step opened a panel inside the app's window rather " +
                    $"than scrolling ({Detail ?? "a panel appeared"}). A finger that goes down and up on a control without moving the " +
                    "content can be taken as a tap on it, which opens a dropdown's list or a menu, so mapping went no further " +
                    "(inference from the trees). No testing input was sent.",
                AndroidMapEnd.ValueControl => $"Mapping stopped after {count}: a scroll step changed the value of {Container} while nothing " +
                    $"moved{(Detail is null ? "" : $" ({Detail})")}, so it is a control that holds a value, not a container of content " +
                    "(observation from the tree). It is left out of mapping from now on." + (ValueRestored is { } restored ? $" {restored}" : ""),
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
            // Each is outside the panel's part of the tree, or, where that part is not known, outside the panel's area.
            var behind = Behind switch
            {
                0 => "",
                1 => " 1 scrolling container outside the panel, drawn behind it, was left out: it belongs to the screen behind (observation from the tree).",
                _ => $" {Behind} scrolling containers outside the panel, drawn behind it, were left out: they belong to the screen behind (observation from the tree).",
            };
            var above = LayoutStep is not null ? "" : Rewound switch
            {
                _ when NoStart => " Stepping back before mapping, a step moved the content but brought nothing new, as in a list " +
                    "that comes round, so no start was found; mapping began, and testing starts, where that step ended " +
                    "(observation from the trees and pictures).",
                0 when ShownAtStart is { } seen => $" {Capital(Container)} showed it was at its start, so no step back was sent to find " +
                    $"it: its first item was in view, from {seen}, and it offered to scroll forward but not back (observation).",
                0 => "",
                1 => " The screen was first seen part way down: 1 step back reached its start, where mapping began and testing starts.",
                _ => $" The screen was first seen part way down: {Rewound} steps back reached its start, where mapping began and testing starts.",
            };
            var back = LayoutStep is not null ? End == AndroidMapEnd.LayoutChanged ? "" :
                $" Before then, step {LayoutStep} was taken as a change of layout, not a scroll, and the recorder was returning to the " +
                "screen as first seen." : BackAtStart switch
            {
                true when BackShift is { } shift => " After mapping, the recorder scrolled back until Android showed the " +
                    $"list at its edge, but the first segment's items were {Shift(shift.X, shift.Y)} from where they were, so testing " +
                    "starts from there (observation from the tree and the events).",
                true => " After mapping, the recorder scrolled back to the start, and the first segment's items were where they were " +
                    "(observation from the tree).",
                false => " After mapping, the recorder scrolled back towards the start, but the first segment's items were not where " +
                    "they were, so testing starts from where the scroll back ended (observation from the tree).",
                null => "",
            };
            var wrong = WrongWay is { } way ? $" {way}." : "";
            var left = LeftOut.Count == 0 ? "" : $" Left out of mapping as {(LeftOut.Count == 1 ? "a control that holds" : "controls that hold")} " +
                $"a value rather than {(LeftOut.Count == 1 ? "a container" : "containers")} of content: {string.Join("; ", LeftOut)} " +
                "(observation from the tree).";
            var undo = Undo is { } undone ? $" {undone}" : "";
            var touch = Touch is { } timed && Steps.Any(step => step.DragFrom is not null) ? $" {timed}" : "";
            var drags = Drags.Count == 0 ? "" : $" A finger that goes down on a control can be taken as a tap on it, even when it " +
                "lifts off elsewhere, and so can one that goes down and up on one control, so " +
                $"{string.Join("; ", Drags)} (observation from the tree).";
            if (Loaded is { } judged && End != AndroidMapEnd.LoadsMore)
            {
                main += $" After {Plural(judged.JudgedAt, "segment")}, the list was judged to keep loading more, and mapping went on to " +
                    "see everything it had loaded then; it ended as said.";
            }
            var earlier = Earlier.Count == 0 ? "" : $"Mapping was run again after {(Earlier.Count == 1 ? "a scroll step" : $"{Earlier.Count} scroll steps")} " +
                "showed a control that holds a value, with it left out; its steps are listed separately. ";
            return earlier + main + rows + others + behind + left + above + back + wrong + undo + touch + drags +
                (Steps.Count > 0 ? " Mapping input is setup for testing, not test evidence." : "");
        }
    }

    /// <summary>How mapping went on after the list was judged to keep loading more, and why it stopped, in words.</summary>
    private string Judged() => Loaded switch
    {
        { WentOn: false } judged => $" That judgment came after {Plural(judged.JudgedAt, "segment")}; nothing in the Android tree " +
            $"or events showed how much the list had loaded, so mapping stopped there. Items past the mapped part are not mapped.{PastNote}",
        { Reached: { } reached } judged when Segments.Count > judged.JudgedAt => $" That judgment came after " +
            $"{Plural(judged.JudgedAt, "segment")}; mapping went on until every item the list had loaded then had been in view: " +
            $"{reached}. Mapping stopped there, because further steps would bring only items it loaded after that; those are not " +
            $"mapped.{PastNote}",
        { Reached: { } reached } => $" When it was judged, every item the list had loaded had been in view: {reached}. Mapping " +
            $"stopped there, because further steps would bring only items it loaded after that; those are not mapped.{PastNote}",
        _ => " Mapping stopped there, because further steps would bring only more of the kinds of item mapped already; items " +
            $"past the mapped part are not mapped.{PastNote}",
    };

    /// <summary>What testing does with the items past the mapped part of a list that keeps loading, in words.</summary>
    private const string PastNote = " A TalkBack swipe or Tab pass that scrolls the list ends at the first of them it reaches; " +
        "no others are tested.";

    private static string Plural(int count, string word) => count == 1 ? $"1 {word}" : $"{count} {word}s";

    /// <summary>After a change of layout, the return to the screen as first seen, in words.</summary>
    private string Restore()
    {
        var sent = Steps.Count(step => step.Purpose == RestorePurpose && step.Outcome != AndroidScrollOutcome.NotSent);
        var inputs = sent == 1 ? "1 input" : $"{sent} inputs";
        if (Restored == true && RestoredOff is { } off)
        {
            return $"The recorder then sent {inputs} back to the screen as first seen, and the items first seen were " +
                $"{Plural(off, "pixel")} from where they were, as close as its drags had landed them during the return, so it " +
                "stopped there rather than drag further away and back again, and testing starts from there (observation from the tree).";
        }
        return Restored == true ?
            $"The recorder then sent {inputs} back to the screen as first seen, and the items first seen were back where they " +
                "were, so testing starts from the screen as first seen (observation from the tree)." :
            $"The recorder then sent {inputs} back towards the screen as first seen, but did not reach it: " +
                $"{RestoreEnded ?? "the return ended"}, so testing starts from where they ended, which is not the screen as first " +
                "seen (observation from the tree).";
    }

    /// <summary>Each step in words, for the report.</summary>
    public IReadOnlyList<string> Lines() => StepLines(Steps);

    /// <summary>
    /// Each of <paramref name="steps"/> in words, numbered from 1: its purpose, what was sent, with where a drag began and
    /// ended, the phone app's answer, what the trees showed it move, and the tree and frame read after it.
    /// </summary>
    internal static IReadOnlyList<string> StepLines(IReadOnlyList<AndroidMapStep> steps) => steps.Select((step, place) =>
        $"Step {place + 1}, {step.Purpose}: {step.Method}{Points(step)}. {Answered(step)} {Seen(step)}" +
        (step.Settled ? "" : " The container's picture kept changing, so the tree was read without a settled picture.") +
        (step.Android is { } android ? $" {android}." : "") +
        $" Tree {step.Tree?.ToString() ?? "unknown"}, frame {step.Frame?.ToString() ?? "unknown"}.").ToArray();

    private static string Answered(AndroidMapStep step) => Answered(step.Answer);

    private static string Points(AndroidMapStep step) => step.DragFrom is { } from && step.DragTo is { } to ?
        $", from ({from.X}, {from.Y}) to ({to.X}, {to.Y}) in screen pixels" : "";

    /// <summary>The phone app's answer to a scroll action or drag, in words.</summary>
    internal static string Answered(string answer) => answer switch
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
        "no-drag" => "Not sent: the recorder had no way to drag on the phone.",
        "companion-update-required" => "Not sent: the phone app is older than the recorder.",
        "connection-lost" => "Not sent: the phone app connection was lost.",
        "no-answer" => "The phone app did not answer, so whether it was sent is not known.",
        "stopped-manually" => "The tester stopped the exploration before the phone app answered.",
        var other => $"Not sent: the phone app answered {other}.",
    };

    internal static string Seen(AndroidMapStep step) => step.Outcome switch
    {
        AndroidScrollOutcome.NotSent => "",
        AndroidScrollOutcome.Stopped => $"Mapping stopped before what the step did could be judged: {step.Stop ?? "no reason was given"}.",
        AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused => (step.Matched > 0 ?
            $"The content moved: {(step.ByPosition ? Items(step.Matched, "item") + " matched by Android's item positions" : Items(step.Matched, "matched item"))} shifted {Shift(step)}" :
            step.Arrived > 0 && step.ByPosition ? $"The content moved: {Items(step.Arrived, "new item")} by Android's item positions " +
                "appeared, and no item was in view whole both before and after, so how far it moved is not known" :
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
            // An answer out of form is asked again at once with its fault named (L50); each fault not used is kept with the answer.
            var rejected = new List<string>();
            var answer = await AndroidAnswerForm.AskAsync(_askList!, AndroidListWatch.Sheet(views), (_, problem) => rejected.Add(problem), token)
                .ConfigureAwait(false);
            return answer with { Rejected = rejected };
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

    /// <summary>A step was taken as a change of layout, not a scroll: the screen after it, the container in it and the step.</summary>
    private sealed class LayoutStop(AndroidInteractionSnapshot current, AndroidScrollTarget target, bool forward, int step)
        : Exception("a step changed the layout")
    {
        public AndroidInteractionSnapshot Current { get; } = current;
        public AndroidScrollTarget Target { get; } = target;
        public bool Forward { get; } = forward;
        public int Step { get; } = step;
    }

    // False while the recorder returns the screen to how it was first seen, when steps are not judged for a change of layout.
    private bool _layoutCheck = true;

    // Where the last step that moved the content left the container's items: those that moved with it and those it left
    // where they were, for starting drags on content that moves. Kept while later steps move nothing, so the bounds still
    // hold; null when unknown, as after a step that moved the content without showing which items moved.
    private (IReadOnlyList<AndroidNodeBounds> Moved, IReadOnlyList<AndroidNodeBounds> Stayed)? _parts;

    // The input sent last, with where Android's events stood before it, until its step is listed: when mapping stops after
    // the input and before what it did is judged, it is listed with the stop, so the report shows every input sent.
    private (AndroidMapSteps Steps, int At, AndroidMapStep Step, long Cursor)? _unlisted;

    // Controls a scroll step changed the value of while nothing moved, by their class, view id and place in the tree, left
    // out of mapping from then on, for the whole exploration.
    private readonly HashSet<string> _valueControls = [];

    /// <summary>How many controls the mapper has learnt hold a value, so a caller can tell a remap would see something new.</summary>
    internal int ValueControlsLearnt => _valueControls.Count;

    // Whether each mapping step is checked for a panel it opened in the app's window; set only while a screen is mapped,
    // so the moves back of testing are not stopped by one. The screen before the step just sent, with the event cursor
    // then and how far the finger moved along the container, null for a scroll action; and the last screen read.
    private bool _panelCheck;
    private (AndroidInteractionSnapshot Before, long Cursor, int? Finger)? _stepBefore;
    private (AndroidInteractionSnapshot Read, long Cursor)? _lastRead;
    private (AndroidNodeBounds Bounds, AndroidNodeBounds KeyBounds, string? KeyClass)? _openedPanel;
    // The screen as mapping first saw it, the reference a panel found after a step is also judged against (see Panel).
    private AndroidInteractionSnapshot? _firstSeen;
    // The way the main container being mapped scrolls, for telling content a step could have scrolled in.
    private AndroidScrollAxis? _panelAxis;

    // What was done where a slow drag would have gone down and up on one control, in words, for the map (see Apart).
    private readonly List<string> _heldDrags = [];

    // How the phone's touch and hold delay and density are read, once; without it no drag is timed or placed for them.
    private Func<CancellationToken, Task<AndroidTouchTiming>>? _readTouch;
    private AndroidTouchTiming? _touch;
    private bool _touchRead;

    /// <summary>How the phone's touch and hold delay and density are read for timing setup drags (stage 3a, change 2).</summary>
    internal void ConfigureTouch(Func<CancellationToken, Task<AndroidTouchTiming>>? read) =>
        (_readTouch, _touch, _touchRead) = (read, null, false);

    /// <summary>Reads the touch timing from the phone the first time it is needed; Android's defaults where it cannot be read.</summary>
    private async Task ReadTouchAsync(CancellationToken token)
    {
        if (_touchRead || _readTouch is null)
        {
            return;
        }
        try
        {
            _touch = await _readTouch(token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or CompanionUnavailableException)
        {
            _touch = AndroidTouchTiming.Default;
        }
        _touchRead = true;
    }

    /// <summary>The key a control the mapper learnt holds a value is known again by.</summary>
    private static string ValueKey(IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode node) =>
        $"{node.PackageName}|{node.ClassName}|{node.ViewId}|{string.Join(".", AndroidScrollContainers.TargetOf(nodes, node.Index).Path)}";

    /// <summary>The leave-out rule for <see cref="AndroidScrollContainers.Find"/>: the controls learnt to hold a value.</summary>
    private Func<AndroidTreeNode, bool>? LearntControls(IReadOnlyList<AndroidTreeNode> nodes) =>
        _valueControls.Count == 0 ? null : node => _valueControls.Contains(ValueKey(nodes, node));

    /// <summary>
    /// Sends one mapping input and waits for the phone app's answer, keeping the input as <see cref="_unlisted"/> until its
    /// step is listed. When the phone app does not answer, or the tester stops the run while it is being sent, the input is
    /// listed at once with that, as it may have been sent.
    /// </summary>
    private async Task<CompanionNavigationReply> InputAsync(AndroidMapSteps steps, string purpose, string method,
        (AndroidInteractionPoint From, AndroidInteractionPoint To)? points, AndroidPlannedTarget container,
        Func<CancellationToken, Task<CompanionNavigationReply>> send, CancellationToken token, AndroidInputDecision? own = null)
    {
        // A drag states the reading its start was checked with (L79).
        var decision = steps.Next(container, own, points is null ? null : TakeDragReading());
        var cursor = _signals.Cursor;
        _unlisted = null;
        _stepBefore = _panelCheck && Capture() is { } shown ? (shown, cursor,
            points is { } line ? Math.Max(Math.Abs(line.To.X - line.From.X), Math.Abs(line.To.Y - line.From.Y)) : null) : null;
        AndroidMapStep Unjudged(string answer) => new(purpose, method, answer, AndroidScrollOutcome.Stopped, 0, 0, 0, 0, null, null, true)
        {
            DragFrom = points is { } from ? (from.From.X, from.From.Y) : null,
            DragTo = points is { } to ? (to.To.X, to.To.Y) : null
        };
        try
        {
            // A drag has its two points; an input without them is an accessibility action sent to the container.
            var reply = await AnswerAsync(answer => StepAsync(points is null ? AndroidExplorerRecords.AccessibilityAction : AndroidExplorerRecords.Drag,
                points?.From, points?.To, points is null ? method : null, $"{purpose}, by {method}", decision, () => send(answer)), token).ConfigureAwait(false);
            _unlisted = (steps, steps.Count, Unjudged(reply.Status), cursor);
            return reply;
        }
        catch (MapStop stop)
        {
            steps.Add(Unjudged("no-answer") with { Stop = stop.Detail ?? "the phone app did not answer" });
            throw;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            steps.Add(Unjudged("stopped-manually") with { Stop = "the tester stopped the exploration" });
            throw;
        }
    }

    /// <summary>The steps of work that states its decision once, for every input among them, with no layout to put back to.</summary>
    private AndroidMapSteps Steps(string activity, string? purpose, string rule) => new(activity, purpose, rule, Judged);

    /// <summary>The scroll container an input of mapping is sent to, as the tree read before it shows it.</summary>
    private static AndroidPlannedTarget Scrolled(AndroidInteractionSnapshot before, AndroidScrollTarget target)
    {
        var node = Container(before, target);
        var type = target.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "scroll container";
        return new($"the {type} being scrolled", node?.Bounds ?? target.Bounds, "the scroll container found in the tree", node?.Index);
    }

    /// <summary>
    /// A touch and hold Android reported on a control of the app since <paramref name="cursor"/>, in words, or null for
    /// none: TYPE_VIEW_LONG_CLICKED from the app being mapped.
    /// </summary>
    private string? LongClick(long cursor, AndroidInteractionSnapshot start) =>
        _signals.After(cursor).Events.OfType<AndroidAccessibilityEvent>().FirstOrDefault(entry =>
            entry.EventTypeName == "TYPE_VIEW_LONG_CLICKED" && entry.PackageName == start.PackageName) is { } held ?
            $"Android reported a touch and hold (TYPE_VIEW_LONG_CLICKED) on {Held(held)} during the step" : null;

    private static string Held(AndroidAccessibilityEvent held)
    {
        var name = held.ClassName is { Length: > 0 } type ? type[(type.LastIndexOf('.') + 1)..] : "a control";
        var words = string.Join(" ", held.Text.Where(text => !string.IsNullOrWhiteSpace(text)));
        words = words.Length > 0 ? words : held.ContentDescription ?? "";
        return (held.ClassName is { Length: > 0 } ? $"the {name}" : name) + (words.Length > 0 ? $" \"{words}\"" : "") +
            (held.Source is { } source ? $" at {Box(source.Bounds)}" : "");
    }

    /// <summary>
    /// One step's result: the screen after it, the container in it, whether the content moved, whether Android showed the
    /// container pulled at an edge, and Android's events in words when the content moved the other way from the step.
    /// </summary>
    private sealed record MapStepResult(AndroidInteractionSnapshot Current, AndroidScrollTarget Target, bool Moved, bool Edge = false,
        string? WrongWay = null);

    /// <summary>
    /// Maps the screen before it is tested: steps its main container back to its start, then forward by measured slow
    /// drags that leave an item in view whole on both sides of each step, so the segments overlap, with the
    /// accessibility scroll action where a drag moves nothing or is not sent, until a step makes no progress, then back
    /// to that start. Each step is judged by what the trees and pictures show, not by Android's answer.
    /// There is no page limit; an endless list is mapped until the tester stops. Returns null for the map when the
    /// recorder cannot scroll at all, and the screen as the mapping left it, settled.
    /// </summary>
    internal async Task<(AndroidScreenMap? Map, AndroidInteractionSnapshot Current)> MapAsync(AndroidInteractionSnapshot start,
        AndroidNodeBounds? within, string name, IProgress<string>? progress, CancellationToken token, AndroidScrollTarget? panelNode = null)
    {
        (_panelCheck, _stepBefore, _lastRead, _openedPanel, _panelAxis, _firstSeen) = (true, null, null, null, null, start);
        try
        {
            return await MapStepsAsync(start, within, name, progress, token, panelNode).ConfigureAwait(false);
        }
        finally
        {
            (_panelCheck, _stepBefore, _lastRead, _panelAxis, _firstSeen) = (false, null, null, null, null);
        }
    }

    private async Task<(AndroidScreenMap? Map, AndroidInteractionSnapshot Current)> MapStepsAsync(AndroidInteractionSnapshot start,
        AndroidNodeBounds? within, string name, IProgress<string>? progress, CancellationToken token, AndroidScrollTarget? panelNode)
    {
        if (_scroll is null || start.App.Items is not { } items)
        {
            return (null, start);
        }
        var learnt = LearntControls(items.Nodes);
        var containers = AndroidScrollContainers.Find(items.Nodes, within, panelNode, learnt);
        var behind = AndroidScrollContainers.Behind(items.Nodes, within, panelNode);
        var leftOut = AndroidScrollContainers.LeftOut(items.Nodes, within, panelNode, learnt)
            .Select(entry => $"{Named(entry.Node)}, as {entry.Reason}").ToArray();
        if (containers.FirstOrDefault(container => container.Main) is not { } main)
        {
            return (new(AndroidMapEnd.NoContainer, "", [], []) { Others = containers.Count, Behind = behind, LeftOut = leftOut }, start);
        }
        await ReadTouchAsync(token).ConfigureAwait(false);
        var described = Describe(main, items.Nodes);
        (_dragsOff, _shownAtStart, _layoutCheck, _measuredOff, _parts, _valueRestored, _unlisted) = (null, null, true, false, null, null, null);
        _heldDrags.Clear();
        _panelAxis = main.Axis;
        var steps = Steps(AndroidExplorerRecords.MappingScreen, null, AndroidExplorerRules.Mapping);
        var segments = new List<AndroidMapSegment>();
        // Each segment's tree and the container's scroll events since the segment before, for stitching.
        var pieces = new List<AndroidScreenStitch.Piece>();
        var pieceCursor = _signals.Cursor;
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
        var cameRoundByPositions = false;
        string? notAsked = null;
        string? shownAtStart = null;
        int? layoutStep = null;
        bool? restored = null;
        string? restoreEnded = null;
        int? restoredOff = null;
        // When the list was judged to keep loading more: what it had loaded then, and words for how mapping saw all of it.
        AndroidListWatch.Loaded? loaded = null;
        string? loadedReached = null;
        // What mapping saw drawn over the container in each tree it read, as a button that shows once the list has scrolled.
        var over = new HashSet<string>();
        void Over(AndroidInteractionSnapshot? snapshot, AndroidScrollTarget? at)
        {
            if (snapshot?.App.Items is { } read && at is not null)
            {
                over.UnionWith(AndroidScrollContainers.BranchesOver(read.Nodes, at));
            }
        }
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
            shownAtStart = steps.Count == 0 ? _shownAtStart : null;
            _setupStep = null;
            // The start is read from the tree that shows it settled: after a step that reached the edge, the tree read
            // once the motion settled.
            startTarget = Retarget(reference, target) ?? target;
            var top = reference.App.Items!.Nodes;
            Over(start, main.Target);
            Over(reference, startTarget);
            var topPicture = Picture(reference, startTarget);
            var seen = AndroidScrollMovement.Words(top, startTarget);
            var lastPicture = topPicture;
            segments.Add(new(1, reference.App.Items.SnapshotIndex, reference.Frame?.Sequence, seen.Count));
            pieces.Add(new(1, top, startTarget, [.. Scrolls(pieceCursor, startTarget)], reference.HasScreenCoordinates ? reference.Frame : null)
                { Shot = reference });
            pieceCursor = _signals.Cursor;
            watch.Start(AndroidListWatch.Items(top, startTarget), RowsOf(top, startTarget));
            Keep(topPicture);
            var forwardMoves = 0;
            var nextAsk = 0;
            while (true)
            {
                progress?.Report($"Mapping {name} by scrolling: {Count(segments.Count)} so far. Select Stop exploration to end the run.");
                var cursor = _signals.Cursor;
                var stepsBefore = steps.Count;
                var step = await StepAsync(current, target, main.Axis, forward: true, steps, "forward", start, token, measured: true)
                    .ConfigureAwait(false);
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
                Over(current, target);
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
                    (end, cameRound, cameRoundByPositions) = finding.CameRound is { } round ?
                        (AndroidMapEnd.CameRound, round, finding.ByPositions) : (AndroidMapEnd.NothingNew, null, false);
                    break;
                }
                seen.UnionWith(words);
                lastPicture = picture;
                segments.Add(new(segments.Count + 1, current.App.Items.SnapshotIndex, current.Frame?.Sequence, fresh));
                pieces.Add(new(segments.Count, nodes, target, [.. Scrolls(pieceCursor, target)], current.HasScreenCoordinates ? current.Frame : null)
                    { Shot = current });
                pieceCursor = _signals.Cursor;
                Keep(picture);
                // Judged to load more: mapping goes on until every item the list had loaded then has been in view.
                if (loaded is not null)
                {
                    if (watch.Shown(loaded) is { } shown)
                    {
                        (end, loadedReached) = (AndroidMapEnd.LoadsMore, shown);
                        break;
                    }
                    continue;
                }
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
                        // Not the end of mapping: what the list had loaded when it was judged is mapped whole, and only what
                        // it loads after that is left. Where Android gives no measure of what it had loaded and its items
                        // have no words, nothing can show how much that is, so mapping stops at the judgment.
                        loaded = watch.Judge(segments.Count);
                        if (watch.Shown(loaded) is { } shown)
                        {
                            (end, loadedReached) = (AndroidMapEnd.LoadsMore, shown);
                            break;
                        }
                        if (!loaded.Measured && !watch.HasWords)
                        {
                            end = AndroidMapEnd.LoadsMore;
                            break;
                        }
                        progress?.Report($"Mapping {name} by scrolling: judged a list that loads more; mapping what it has loaded so far.");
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
                // What the drags teach is kept for the whole way back, across the steps between approaches. The way back
                // still ends only with the items where they were or the list at its edge, as said below. Where the
                // screen as first seen showed the list at its own start, the way back ends against that edge, so the
                // items are exactly where they were, not merely within a pixel of it.
                var intoEdge = AtStartEdge(reference, startTarget, main.Axis) is not null ? 1 : 0;
                var learning = new DragLearning(stopNear: false, intoEdge);
                // Where the start's item positions are known: from the tree or Android's scroll events, or, where the
                // step back and the slow drag that followed it moved nothing, from that: a list nothing moves back is
                // at its own start, where its first item in view is its first item.
                var startAt = FirstShown(top, startTarget, main.Axis, reference.EventIndex) ??
                    (steps.LastOrDefault(entry => entry.Purpose == "to the start") is { Moved: false, Edge: false } &&
                        steps.Where(entry => entry.Purpose == "to the start").All(entry => !entry.Moved)
                        ? (0, 1, "the step back and the slow drag moving nothing at the start")
                        : ((int First, int Count, string Source)?)null);
                while (!Back(top, topPicture, current, target, main.Axis, intoEdge) && moves <= forwardMoves)
                {
                    // Once the start's items are in view, the rest of the way is a measured drag: a whole step from less
                    // than a step away would go past the start, or reach the edge with distance to go.
                    if (_drag is not null && _dragsOff is null && Remaining(top, current, target, main.Axis) is not null)
                    {
                        string? notSent;
                        (current, target, notSent, _) = await ApproachAsync(current, target, main.Axis, top, topPicture, steps,
                            "back to the start", start, learning, token).ConfigureAwait(false);
                        if (notSent is null)
                        {
                            // Where the drags could bring the items no closer, as when the start was past the edge, the
                            // list at its edge is said with how far the items are, as after a step that reached it.
                            edge = AtStartEdge(current, target, main.Axis) is not null;
                            break;
                        }
                    }
                    if (await NearDragAsync(current, target, main.Axis, startAt, steps, "back to the start", start, token)
                        .ConfigureAwait(false) is { } near)
                    {
                        (current, target) = (near.Current, near.Target);
                        if (!near.Moved)
                        {
                            break;
                        }
                        continue;
                    }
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
                if (Back(top, topPicture, current, target, main.Axis, intoEdge))
                {
                    back = true;
                }
                else if (edge && (EdgeAtStart(top, current, target) ||
                    (AtStartEdge(current, target, main.Axis) is not null && Remaining(top, current, target, main.Axis) is > 0)))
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
            if (_lastRead is { } last)
            {
                // A panel can open a moment after the step that opened it was read, as a web page's dropdown does.
                Panel(last.Read, current, target, last.Cursor, 0);
            }
            if (forwardMoves > 0 && SetupRanOn(target, main.Axis, "mapping") is { } setup)
            {
                ranOnList.Add(setup);
            }
        }
        catch (LayoutStop layout)
        {
            // Not a scroll: the screen is brought back to how it was first seen, and mapping ends.
            (end, layoutStep) = (AndroidMapEnd.LayoutChanged, layout.Step);
            Over(layout.Current, layout.Target);
            try
            {
                progress?.Report($"Mapping {name}: a step changed the layout rather than scrolling; returning to the screen as first seen.");
                (current, var back2, restoreEnded, restoredOff) = await RestoreAsync(start, layout.Current, layout.Target, layout.Forward, main.Axis,
                    steps, token).ConfigureAwait(false);
                await _motionSettle(token).ConfigureAwait(false);
                current = Checked(Capture(), start);
                restored = back2;
            }
            catch (MapStop stop)
            {
                (end, detail) = (stop.End, stop.Detail);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                end = AndroidMapEnd.StoppedManually;
            }
            finally
            {
                _layoutCheck = true;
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
            Over(current, startTarget ?? main.Target);
            var rows = AndroidScrollContainers.Find(current.App.Items?.Nodes ?? items.Nodes, within, panelNode, LearntControls(current.App.Items?.Nodes ?? items.Nodes))
                .FirstOrDefault(container => container.Node == main.Node)?.Rows ?? main.Rows;
            _unlisted = null;
            // The map keeps its steps as a plain list, which a saved state can hold; the list that judges them stays here.
            return (new(end, described, segments, [.. steps])
            {
                Others = containers.Count - 1, Behind = behind, LeftOut = leftOut, Touch = _touch?.Words, Drags = [.. _heldDrags.Distinct()], OpenedPanel = end == AndroidMapEnd.PanelOpened ? _openedPanel : null, ValueRestored = _valueRestored, Rows = rows, BackAtStart = back, BackShift = backShift, Detail = detail, Rewound = rewound,
                NoStart = repeating, WrongWay = wrongWay, RanOn = ranOnList, List = segments.Count > 0 ? watch.Findings(answers, cameRound, notAsked, cameRoundByPositions) : null,
                Target = startTarget, Axis = main.Axis, MappedItems = watch.Mapped, MappedPlaces = watch.Places, ShownAtStart = shownAtStart,
                LayoutStep = layoutStep, Restored = restored, RestoreEnded = restoreEnded, RestoredOff = restoredOff, LayoutTarget = layoutStep is null ? null : main.Target,
                Loaded = loaded is null ? null : new(loaded.Segments, loadedReached, loaded.Measured || watch.HasWords),
                Pieces = layoutStep is null ? pieces : [], Over = over,
                Stitch = layoutStep is null && pieces.Count > 1 ? AndroidScreenStitch.Build(pieces, main.Axis) : null
            }, current);
        }
    }

    /// <summary>
    /// Steps the container back until a step does not move it, reaches the edge, moves it the other way, leaves it showing
    /// it is at its start, or moves it but brings no words not seen since the first view, as in a list that comes round. Returns the last step's result, null
    /// when the container was lost; the screen that is the start, which after a step that reached the edge is the tree
    /// read once the motion settled; how many steps moved; whether the last one moved but brought nothing new; and
    /// Android's events in words when a step moved the other way.
    /// </summary>
    private async Task<(MapStepResult? Last, AndroidInteractionSnapshot Start, int Moves, bool NothingNew, string? WrongWay)> BackAsync(
        AndroidInteractionSnapshot current, AndroidScrollTarget target, AndroidScrollAxis axis, AndroidMapSteps steps, string purpose,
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
            if (AtStartEdge(step.Current, step.Target, axis) is not null)
            {
                // The list shows it is at its start, so a step that brought nothing new reached the start; it is not a
                // list that comes round.
                return (last, last.Current, moves, false, null);
            }
            if (nothingNew)
            {
                return (last, last.Current, moves, true, null);
            }
            seen.UnionWith(words);
        }
    }

    /// <summary>
    /// Before a later visit's input: steps the main container back to its start, as mapping left it, when the first
    /// visit's map showed it scrolls. Returns the screen as it was left, settled, and the steps, with where each drag
    /// began and ended.
    /// </summary>
    internal async Task<(AndroidInteractionSnapshot Current, IReadOnlyList<AndroidMapStep> Steps)> ToStartAsync(
        AndroidInteractionSnapshot current, AndroidNodeBounds? within, CancellationToken token, AndroidScrollTarget? panelNode = null)
    {
        if (_scroll is null || current.App.Items is not { } items ||
            AndroidScrollContainers.Find(items.Nodes, within, panelNode, LearntControls(items.Nodes)).FirstOrDefault(container => container.Main) is not { } main)
        {
            return (current, []);
        }
        await ReadTouchAsync(token).ConfigureAwait(false);
        var start = current;
        var steps = Steps(AndroidExplorerRecords.PuttingContentBack, "to bring its list back to the start", AndroidExplorerRules.MappingToStart);
        (_dragsOff, _parts) = (null, null);
        try
        {
            await BackAsync(current, main.Target, main.Axis, steps, "to the start", start, token).ConfigureAwait(false);
            await _motionSettle(token).ConfigureAwait(false);
            return (Checked(Capture(), start), steps);
        }
        catch (MapStop)
        {
            // The investigation's own checks then find where the phone is.
            return (Capture() ?? current, steps);
        }
        catch (LayoutStop layout)
        {
            // Not a scroll: the step moved the content some other way, as a sheet that slides. The return ends there, as
            // mapping's does, the step says why in its words, and the caller's own checks find where the phone is.
            await _motionSettle(token).ConfigureAwait(false);
            return (Capture() ?? layout.Current, steps);
        }
    }

    /// <summary>
    /// During testing, after input scrolled the mapped list: steps it towards the start of testing, as mapping did, until
    /// the items at the start of testing are where they were, a step does not move it, moves it the other way or reaches
    /// the edge, or a step moves it but brings no words not seen since the return began, as in a list that comes round.
    /// The way is forward when Android's first item in view, from the list's last scroll event, is before the one it was at
    /// when testing began, and back otherwise, as when Android gives no item positions; once the way turns, the steps went
    /// past the start, which whole steps cannot reach, so the return stops there. With <paramref name="destination"/>, a
    /// segment mapping read further on, the list is brought there instead, the way is forward where Android gives no item
    /// positions, and <paramref name="place"/> names it in the steps' words (stage 3, step 6). Where Android gives no item
    /// positions, <paramref name="wayByWords"/>, when given, says the way from the words in view: forward, back, or null
    /// where they do not tell. Each check is against
    /// <paramref name="start"/>, the screen as testing began: the same window, and no physical input since. Returns the
    /// screen as it was left, settled, whether it is back at the start, how many inputs were sent, whether the way
    /// turned, why the return stopped at a step taken as a change of layout, not a scroll, as a sheet that slides, in
    /// words, and the steps, with where each drag began and ended. The steps so far are also kept in
    /// <see cref="_listReturnSteps"/>, for a return that a stop ends part way.
    /// </summary>
    internal async Task<(AndroidInteractionSnapshot Current, bool AtStart, int Inputs, string? WrongWay, string? RanOn, bool Turned,
        string? Held, string? Layout, IReadOnlyList<AndroidMapStep> Steps)> ListToStartAsync(AndroidInteractionSnapshot current, AndroidInteractionSnapshot start, AndroidScrollTarget target,
        AndroidScrollAxis axis, CancellationToken token, AndroidInteractionSnapshot? destination = null, string? place = null,
        Func<HashSet<(string?, string?, string?, string?)>, bool?>? wayByWords = null)
    {
        await ReadTouchAsync(token).ConfigureAwait(false);
        // The place to bring the list to: where testing began, or a mapped segment further on (stage 3, step 6).
        var goal = destination ?? start;
        var to = place ?? "the start of testing";
        var startNodes = goal.App.Items!.Nodes;
        var startPicture = Picture(goal, target);
        var located = Retarget(current, target) ?? target;
        var steps = new AndroidMapSteps(place is null ? AndroidExplorerRecords.PuttingContentBack : AndroidExplorerRecords.ScrollingToSegment,
            $"to bring the list to {to}", place is null ? AndroidExplorerRules.MappingToStart : AndroidExplorerRules.MappingToSegment, Judged)
        {
            Reference = $"the list as at {to}",
            Distance = () => Capture() is { App.Items: not null } now ? Remaining(startNodes, now, located, axis) : null
        };
        _listReturnSteps = steps;
        var seen = AndroidScrollMovement.Words(current.App.Items!.Nodes, located);
        // Android's item positions seen on the way, where it gives them: in a list whose labels come round again, a step
        // back brings no words not seen already but does bring items at positions not seen.
        var placesSeen = AndroidScrollMovement.Places(current.App.Items.Nodes, located);
        string? wrongWay = null;
        var startAt = FirstInView(located, goal.EventIndex);
        var startShown = FirstShown(startNodes, located, axis, goal.EventIndex);
        // A whole step can land on the place only where the edge stops it: the place was at the list's start or its end.
        var startAtEdge = EdgeOf(goal, located, axis);
        _setupStep = null;
        (_dragsOff, _parts) = (null, null);
        bool? way = null;
        var turned = false;
        string? held = null;
        // What the drags teach is kept for the whole return. Testing's input goes to places planned from the start of
        // testing, so the approach does not stop with the items merely as close as the drags bring them.
        var learning = new DragLearning(stopNear: false, intoEdge: startAtEdge);
        string? layoutWords = null;
        try
        {
            while (!Back(startNodes, startPicture, current, located, axis, startAtEdge))
            {
                if (Remaining(startNodes, current, located, axis) is { } remaining)
                {
                    // The start's items are in view: the rest of the way is a measured drag, as a whole step would go past.
                    if (_drag is not null && _dragsOff is null)
                    {
                        string? notSent;
                        (current, located, notSent, _) = await ApproachAsync(current, located, axis, startNodes, startPicture, steps,
                            $"to {to}", start, learning, token).ConfigureAwait(false);
                        if (notSent is null)
                        {
                            break;
                        }
                    }
                    // Without drags, a whole step is sent only towards a place at the list's own start or end, where the edge
                    // stops it; anywhere else it would go past, so the return stops and says why.
                    if (!(startAtEdge != 0 && Math.Sign(remaining) == startAtEdge))
                    {
                        held = _dragsOff ?? "no-drag";
                        break;
                    }
                }
                else if (await NearDragAsync(current, located, axis, startShown, steps, $"to {to}", start, token)
                    .ConfigureAwait(false) is { } near)
                {
                    (current, located) = (near.Current, near.Target);
                    if (!near.Moved)
                    {
                        break;
                    }
                    continue;
                }
                // Without Android's item positions, the way is from the mapped segment whose words best match what is in view,
                // where that is known, and otherwise back to a start and forward to a mapped segment further on.
                var forward = startAt is { } at && FirstInView(located, null) is { } inView ? inView < at :
                    wayByWords?.Invoke(AndroidScrollMovement.Words(current.App.Items!.Nodes, located)) ?? destination is not null;
                if (way is { } before && before != forward)
                {
                    turned = true;
                    break;
                }
                way = forward;
                var step = await StepAsync(current, located, axis, forward, steps,
                    forward ? $"forward to {to}" : place is null ? "back to the start" : $"back to {to}", start, token).ConfigureAwait(false);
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
                var places = AndroidScrollMovement.Places(current.App.Items.Nodes, located);
                if (!words.Any(word => !seen.Contains(word)) && !(words.Count == 0 && seen.Count == 0) &&
                    !places.Any(place => !placesSeen.Contains(place)) && !Back(startNodes, startPicture, current, located, axis, startAtEdge))
                {
                    break;
                }
                seen.UnionWith(words);
                placesSeen.UnionWith(places);
            }
        }
        catch (LayoutStop layout)
        {
            // Not a scroll: the step moved the content some other way, as a sheet that slides. The return ends there, as
            // mapping's does, and the caller's own checks find where the phone is, from the screen read again below.
            layoutWords = $"the return stopped at step {layout.Step}, which was taken as a change of layout, not a scroll (observation from the events)";
        }
        await _motionSettle(token).ConfigureAwait(false);
        current = Checked(Capture(), start);
        var now = Retarget(current, located) ?? located;
        // Testing needs the items where they were, since input goes to the places planned from the start of testing: at
        // the edge with the items elsewhere is not back.
        // A drag the phone app did not send is in the steps, for the report, but is not an input.
        var inputs = steps.Count(step => step.Outcome != AndroidScrollOutcome.NotSent);
        return (current, Back(startNodes, startPicture, current, now, axis, startAtEdge), inputs, wrongWay,
            inputs > 0 ? SetupRanOn(located, axis, "return") : null, turned, held, layoutWords, steps);
    }

    // The steps of the latest return of a mapped list to the start of testing, kept as they are sent, so a return that a
    // stop ends part way can still say what each input was.
    private IReadOnlyList<AndroidMapStep> _listReturnSteps = [];

    // The last setup step back to a start: the event cursor before it, its way, its number and what it was for.
    // Action is true when that step was a scroll action, not a drag.
    private (long Cursor, bool Forward, int Number, string Purpose, bool Action)? _setupStep;

    /// <summary>
    /// After the recorder's setup steps back to a start, and once the motion settled: when Android's scroll events from
    /// the last step on, through the settled tree, showed the list's first item in view moving the other way from that
    /// step, the list moved on with no further input, in words for manual review; null otherwise. The step may have reached
    /// the start before the list moved on. <paramref name="label"/> says which steps these were.
    /// </summary>
    private string? SetupRanOn(AndroidScrollTarget target, AndroidScrollAxis axis, string label)
    {
        if (_setupStep is not { } step || AndroidListMotion.WrongWay(Scrolls(step.Cursor, target), step.Forward) is not { } wrong)
        {
            return null;
        }
        var ran = $"After the recorder's setup scroll {step.Purpose} ({label} step {step.Number}), the list moved on: {wrong}.";
        if (step.Action && AndroidListMotion.Pulled(Scrolls(step.Cursor, target), axis) is { } edge)
        {
            var kind = target.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "unnamed class";
            return ran + $" The step was a scroll action, and it reached the list's edge: {AndroidListMotion.PulledWords(edge, axis)} " +
                "(observation from the events). " + (AbsListViews.Contains(target.ClassName ?? "") ?
                    $"This list is an Android {kind}. Android's list code for it, when a scroll action reaches the edge with distance " +
                        "still to go, carries the list past the edge and then throws it back the other way, which fits these events " +
                        "(inference from Android's AbsListView source, not checked on this phone). " :
                    $"Android's own list views (AbsListView) carry a list past the edge and throw it back the other way when a scroll " +
                        $"action reaches the edge with distance still to go; this list is a {kind}, so whether the same happened here " +
                        "is not known (inference from Android's AbsListView source). ") +
                "A person who scrolls with an accessibility scroll action near the edge, as TalkBack's scroll commands and Switch " +
                "Access do, may meet the same jump and lose their place (inference). Listed for manual review (the input was the " +
                "recorder's setup scroll, not test input).";
        }
        return ran + " A TalkBack or keyboard user can lose their place when a list moves on like this. Listed for manual review " +
            "(observation from the events; the input was the recorder's setup scroll, not test input, and what in the app moved the " +
            "list is not known).";
    }

    // Android's own list views that scroll with AbsListView's code.
    private static readonly HashSet<string> AbsListViews =
        ["android.widget.ListView", "android.widget.GridView", "android.widget.ExpandableListView"];

    /// <summary>
    /// Where it was seen, when two things agree that the list is at its start: its first item is in view, by Android's
    /// item positions, and it offers to scroll forward but not back. Either alone is not taken: a first item in view can
    /// be part scrolled off, and an app can leave its actions out of date. A list that offers no scroll actions says
    /// nothing either way. Null otherwise.
    /// </summary>
    private string? AtStartEdge(AndroidInteractionSnapshot current, AndroidScrollTarget target, AndroidScrollAxis axis)
    {
        var nodes = current.App.Items!.Nodes;
        if (AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is not { } node ||
            AndroidScrollContainers.Find(nodes).FirstOrDefault(container => container.Node == node.Index) is not
                { Forward: not null, Backward: null } ||
            FirstShown(nodes, target, axis, null) is not { First: 0 } first)
        {
            return null;
        }
        return first.Source;
    }

    /// <summary>
    /// Where it was seen, when two things agree that the list is at its end: its last item is in view, by Android's item
    /// positions in the tree and the list's item count, and it offers to scroll back but not forward. As for the start,
    /// either alone is not taken. Null otherwise.
    /// </summary>
    private static string? AtEndEdge(AndroidInteractionSnapshot current, AndroidScrollTarget target, AndroidScrollAxis axis)
    {
        var nodes = current.App.Items!.Nodes;
        if (AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is not { } node ||
            AndroidScrollContainers.Find(nodes).FirstOrDefault(container => container.Node == node.Index) is not
                { Forward: null, Backward: not null } ||
            (axis == AndroidScrollAxis.Horizontal ? node.CollectionInfo?.ColumnCount : node.CollectionInfo?.RowCount) is not { } count ||
            count <= 0)
        {
            return null;
        }
        var places = nodes.Where(item => item.Parent == node.Index && item.VisibleToUser && item.CollectionItemInfo is not null)
            .Select(item => axis == AndroidScrollAxis.Horizontal ? item.CollectionItemInfo!.ColumnIndex : item.CollectionItemInfo!.RowIndex)
            .ToArray();
        return places.Length > 0 && places.Max() == count - 1 ? "the tree" : null;
    }

    /// <summary>
    /// Which edge of its own the list shows it is at, as the way the items move to go towards it, the sign used for the
    /// distance: 1 at its start (<see cref="AtStartEdge"/>), -1 at its end (<see cref="AtEndEdge"/>), 0 at neither.
    /// </summary>
    private int EdgeOf(AndroidInteractionSnapshot current, AndroidScrollTarget target, AndroidScrollAxis axis) =>
        AtStartEdge(current, target, axis) is not null ? 1 : AtEndEdge(current, target, axis) is not null ? -1 : 0;

    /// <summary>
    /// Whether the container shows it is at its edge the way a drag that way, <paramref name="way"/> being the sign of the
    /// finger's movement along the axis, moves the content: it no longer offers the scroll action that way while still
    /// offering the other, as Android lists do at an end. A container that offers neither shows nothing.
    /// </summary>
    private static bool AtEdgeWay(AndroidInteractionSnapshot current, AndroidScrollTarget target, int way)
    {
        var nodes = current.App.Items!.Nodes;
        return AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is { } node &&
            AndroidScrollContainers.Find(nodes).FirstOrDefault(container => container.Node == node.Index) is { } found &&
            (way < 0 ? found is { Forward: null, Backward: not null } : found is { Backward: null, Forward: not null });
    }

    // Set when a step back was not sent because the list showed it was at its start: where that was seen.
    private string? _shownAtStart;

    // The phone app's answer when a slow drag was not sent during the current mapping or return, as when TalkBack's touch
    // exploration is on: no further drag is tried until the next one begins.
    private string? _dragsOff;

    // True once, during the current mapping, a measured drag forward moved nothing and the scroll action after it moved
    // the content: the list takes no drags, and later steps forward are sent as the action only.
    private bool _measuredOff;

    /// <summary>
    /// Android's item positions in the container: its first item in view and how many are in view, from the items' own
    /// positions in the tree or, where the tree gives none, from the container's last scroll event with item positions up
    /// to event index <paramref name="through"/> or the latest; null when neither gives them.
    /// </summary>
    private (int First, int Count, string Source)? FirstShown(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget target,
        AndroidScrollAxis axis, long? through)
    {
        if (AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is { } node)
        {
            var places = nodes.Where(item => item.Parent == node.Index && item.VisibleToUser && item.CollectionItemInfo is not null)
                .Select(item => axis == AndroidScrollAxis.Horizontal ? item.CollectionItemInfo!.ColumnIndex : item.CollectionItemInfo!.RowIndex)
                .Distinct().ToArray();
            if (places.Length > 0)
            {
                return (places.Min(), places.Length, "the tree");
            }
        }
        return _signals.ScrollsAfter(0)
            .Where(entry => (through is null || entry.Index <= through) && IsScroll(entry, target) && AndroidListMotion.Positions(entry))
            .Select(entry => ((int First, int Count, string Source)?)(entry.FromIndex, Math.Max(1, entry.ToIndex - entry.FromIndex + 1),
                "Android's scroll events"))
            .LastOrDefault();
    }

    /// <summary>
    /// How far the content must move, in pixels along the axis, positive right or down, for the start's items to be where
    /// they were: measured from the items found in both trees. Null when none of the start's items is in view whole, or
    /// the ones that are do not agree.
    /// </summary>
    private static int? Remaining(IReadOnlyList<AndroidTreeNode> startNodes, AndroidInteractionSnapshot current, AndroidScrollTarget target,
        AndroidScrollAxis axis)
    {
        var movement = AndroidScrollMovement.Compare(startNodes, current.App.Items!.Nodes, target);
        if (!movement.Found || movement.Matched == 0 || movement.Agreeing * 2 < movement.Matched)
        {
            return null;
        }
        return -(axis == AndroidScrollAxis.Horizontal ? movement.ShiftX : movement.ShiftY);
    }

    /// <summary>
    /// The final approach to a start whose items are in view: slow drags by the distance the items are from where they
    /// were, measured from the tree, each held still before lifting so the list is not flung and moves no further than
    /// the finger. Android takes a touch as a drag only once it has moved a little, and the content follows the finger
    /// less that distance, while some lists carry on a little after the finger lifts, so the difference between how far
    /// each drag that moved the content was sent and how far the content went, short or past, is learnt from it and
    /// added to the next the same way, or taken off it when the content went further than sent. It is learnt for each way
    /// apart, as content can answer drags one way differently from the other, such as a panel that carries on after the
    /// finger lifts one way but not the other; until a way is learnt, what was learnt the other way is used. A drag too
    /// short to be sure of being taken as a drag, rather than a touch held on an item, is not sent: the list is first
    /// dragged further from the start, then back the whole way. A drag further from the start can reach the content's
    /// end, which cuts it short, so it teaches nothing when the list then shows it is at its end that way. Ends at the
    /// start; when the start is further back than the list's own start and the list shows it is there; when two drags
    /// towards the start in a row leave the items no closer than the closest they have been since the approach began, as
    /// when drags go past the start one way and then the other, or the items measured are not the start's own; when a
    /// drag of the longest length moved nothing before any drag had; when a drag moved nothing and the next would start
    /// at the same place and go the same way, since a finger there moves nothing, as on a view the content moves over,
    /// however far it goes; or when a drag was not sent, with the phone app's answer. What the drags teach is kept in
    /// <paramref name="learning"/> for the whole return, across the scroll actions between approaches, as the same
    /// content answers drags the same way. When <see cref="DragLearning.StopNear"/> is set, the approach also ends before
    /// a drag further from the start first, when the items are no further from where they were than the closest that a
    /// drag the way back would go, sent the whole distance corrected by the difference that way now has and not held to a
    /// length or shortened to fit, has left them during the return: a drag away and back lands no closer than the drags
    /// have. A difference learnt since such a drag, as from the drag itself when it landed further off than drags that
    /// way had, is tried with a drag away and back first; when two drags towards the start in a row then leave the items
    /// no closer, the approach ends there if they are no further off than any such drag has left them.
    /// Returns, with the screen and the container, the phone app's answer to a drag not sent, and, when the approach
    /// ended that way, how many pixels the items were from where they were.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, AndroidScrollTarget Target, string? NotSent, int? Near)> ApproachAsync(
        AndroidInteractionSnapshot current, AndroidScrollTarget target, AndroidScrollAxis axis, IReadOnlyList<AndroidTreeNode> startNodes,
        AndroidLivePreviewFrame? startPicture, AndroidMapSteps steps, string purpose, AndroidInteractionSnapshot start,
        DragLearning learning, CancellationToken token)
    {
        var (extras, own, learnt) = (learning.Extras, learning.Own, learning.Learnt);
        int Extra(int way) => learning.Extra(way);
        var still = 0;
        var away = false;
        int? closest = null;
        (AndroidInteractionPoint From, int Way)? dead = null;
        while (_drag is not null && !Back(startNodes, startPicture, current, target, axis, learning.IntoEdge) &&
            Remaining(startNodes, current, target, axis) is { } remaining && remaining != 0)
        {
            closest ??= Math.Abs(remaining);
            if (Length(current, target, axis) is not { } length || EdgeOf(current, target, axis) == Math.Sign(remaining))
            {
                // A place further than the list's own start or end, as one left pulled past its edge, cannot be reached
                // by input sent towards an edge the list is at.
                break;
            }
            // Never shorter than twice the touch slop, so the drag cannot end inside it, where a held finger is a touch and hold.
            var shortest = Math.Max(Math.Max(1, length / 8), _touch?.Shortest ?? 0);
            var longest = length * 3 / 4;
            // Towards a place at the content's own start or end, the drag is sent a shortest drag further than the
            // distance, so it ends against the edge.
            var edgeward = learning.IntoEdge != 0 && Math.Sign(remaining) == learning.IntoEdge;
            var need = Math.Abs(remaining) + Extra(Math.Sign(remaining)) + (edgeward ? shortest : 0);
            var outward = need < shortest && !away && !edgeward;
            if (outward && learning.StopNear && learning.Landed.TryGetValue(Math.Sign(remaining), out var landed) &&
                Math.Abs(remaining) <= landed)
            {
                // A drag away and back, the way back corrected as each drag that way has been, would land no closer than
                // the closest they have landed, so the items are as close as the drags bring them. When the difference
                // that way was learnt again since, as from a drag that landed further off than the ones before, and the
                // drag back after a shortest drag away, corrected as drags each way now are, would be sent the whole
                // distance with it, not held to a length, that difference has not been tried, so the drag away and back
                // is sent. A difference already sent the whole distance is judged by where its own drags landed.
                var toward = Math.Sign(remaining);
                var back = Math.Abs(remaining) + shortest - Extra(-toward) + Extra(toward);
                var untried = back >= shortest && back < longest &&
                    !(learning.LandedWith.TryGetValue((toward, Extra(toward)), out var tried) && Math.Abs(remaining) <= tried);
                if (!untried)
                {
                    return (current, target, null, Math.Abs(remaining));
                }
            }
            if (still >= 2)
            {
                // Two drags towards the start in a row left the items no closer than the closest yet. Items no further off
                // than any drag sent the whole distance corrected has landed them are as close as the drags bring them, so
                // they are brought back, not short of progress.
                if (outward && learning.StopNear && learning.Landed.TryGetValue(Math.Sign(remaining), out var closestLanded) &&
                    Math.Abs(remaining) <= closestLanded)
                {
                    return (current, target, null, Math.Abs(remaining));
                }
                break;
            }
            var finger = outward ? -Math.Sign(remaining) * shortest : Math.Sign(remaining) * Math.Min(Math.Max(need, shortest), longest);
            if (MeasuredDragPoints(current, target, axis, finger, _parts, _touch, _heldDrags, DragStarts(current)) is not { } points)
            {
                break;
            }
            var sent = axis == AndroidScrollAxis.Horizontal ? points.To.X - points.From.X : points.To.Y - points.From.Y;
            // A drag towards the start sent the whole distance corrected by its own way's difference, learnt from one that
            // moved the content: where it lands shows how close the drags that way can bring the items. One held to the
            // shortest or longest length, or shortened to fit the container, was not sent to land there.
            var corrected = !outward && !edgeward && learnt.Contains(Math.Sign(remaining)) && Math.Abs(sent) == need;
            var correction = Extra(Math.Sign(remaining));
            if (dead is { } stuck && stuck.From == points.From && stuck.Way == Math.Sign(sent))
            {
                // The last drag moved nothing from this place this way, so a longer one from it is no progress.
                break;
            }
            var cursor = _signals.Cursor;
            var duration = Timed(TimeSpan.FromMilliseconds(Math.Clamp(DragLength.TotalMilliseconds * Math.Abs(sent) / Math.Max(1, length / 2), 200, 1200)), sent);
            var method = (outward ? "slow drag further from the start first, " :
                    edgeward ? $"measured slow drag past the {(learning.IntoEdge > 0 ? "start" : "place")} into the list's edge, " : "measured slow drag ") +
                $"{Way(axis, sent)} {Math.Abs(sent)} pixels, for the start's items {Math.Abs(remaining)} pixels away";
            var reply = await InputAsync(steps, purpose, method, points, Scrolled(current, target),
                answer => _drag(current.Scope, points.From, points.To, duration, answer), token).ConfigureAwait(false);
            var (after, settled) = await MapSettledAsync(target, start, token).ConfigureAwait(false);
            var outcome = Judge(current, after, target, reply.Status, out var movement);
            steps.Add(Step(purpose, method, reply.Status, outcome, movement, after, settled, points));
            if (purpose.Contains("to the start", StringComparison.Ordinal))
            {
                _setupStep = (cursor, sent < 0, steps.Count, purpose, false);
            }
            if (reply.Status != "dispatched")
            {
                _dragsOff = reply.Status;
                return (after, Retarget(after, target) ?? target, reply.Status, null);
            }
            if (Retarget(after, target) is not { } located)
            {
                return (after, target, null, null);
            }
            (current, target) = (after, located);
            var moved = movement.Matched > 0 && movement.Agreeing * 2 >= movement.Matched ?
                axis == AndroidScrollAxis.Horizontal ? movement.ShiftX : movement.ShiftY : 0;
            dead = outcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused ? null : (points.From, Math.Sign(sent));
            away = outward;
            var way = Math.Sign(sent);
            if (outward)
            {
                // A drag away from the start can reach the content's end, as past a start near the list's end, and the end
                // then cuts it short, so it moved the content less than drags that way do. When the list then shows it is
                // at its end that way, it teaches nothing, so it does not undo what drags that moved freely taught.
                if (moved != 0 && Math.Sign(moved) == way && !AtEdgeWay(current, target, way))
                {
                    extras[way] = Math.Abs(sent) - Math.Abs(moved);
                    learnt.Add(way);
                    own.Add(way);
                }
                continue;
            }
            if (moved == 0 && !learnt.Contains(way))
            {
                if (Math.Abs(sent) >= longest)
                {
                    break;
                }
                extras[way] = Math.Max(Extra(way) * 2, Math.Abs(sent));
                own.Add(way);
                continue;
            }
            if (moved != 0 && Math.Sign(moved) == way)
            {
                extras[way] = Math.Abs(sent) - Math.Abs(moved);
                learnt.Add(way);
                own.Add(way);
            }
            // Progress is judged against the closest the items have been since the approach began, not against the drag
            // before: drags that go past the start one way and then the other can each come closer than the drag before
            // while never coming closer than the closest yet.
            var now = Remaining(startNodes, current, target, axis);
            if (corrected && moved != 0 && now is { } landing)
            {
                learning.Landed[Math.Sign(remaining)] = Math.Min(learning.Landed.GetValueOrDefault(Math.Sign(remaining), int.MaxValue),
                    Math.Abs(landing));
                var with = (Math.Sign(remaining), correction);
                learning.LandedWith[with] = Math.Min(learning.LandedWith.GetValueOrDefault(with, int.MaxValue), Math.Abs(landing));
            }
            if (now is { } left && Math.Abs(left) < closest)
            {
                (closest, still) = (Math.Abs(left), 0);
            }
            else
            {
                still++;
            }
        }
        return (current, target, null, null);
    }

    /// <summary>
    /// What measured drags taught during one return of content to where it was: for each way, the difference between how
    /// far a drag was sent and how far the content went, and the closest a drag sent the whole distance corrected by that
    /// difference left the items. Kept for the whole return, across the scroll actions between approaches.
    /// </summary>
    private sealed class DragLearning(bool stopNear, int intoEdge = 0)
    {
        /// <summary>For each way, the difference added to the next drag that way; taken off when below zero.</summary>
        internal readonly Dictionary<int, int> Extras = new() { [-1] = 0, [1] = 0 };

        /// <summary>The ways with a difference of their own, from a drag that moved the content or one that moved nothing.</summary>
        internal readonly HashSet<int> Own = [];

        /// <summary>The ways whose difference was learnt from a drag that moved the content.</summary>
        internal readonly HashSet<int> Learnt = [];

        /// <summary>
        /// For each way, the closest, in pixels, a drag sent the whole distance corrected by that way's learnt difference
        /// left the items.
        /// </summary>
        internal readonly Dictionary<int, int> Landed = [];

        /// <summary>
        /// For each way and difference a drag that way was sent with, the closest, in pixels, such a drag sent the whole
        /// distance corrected by that difference left the items.
        /// </summary>
        internal readonly Dictionary<(int Way, int Extra), int> LandedWith = [];

        /// <summary>Whether an approach ends once the items are as close as the drags bring them, as above.</summary>
        internal bool StopNear { get; } = stopNear;

        /// <summary>
        /// Whether the place to bring the content back to was at its own start (1) or end (-1), as Android showed then,
        /// or neither (0): a drag towards it is then sent past it, so the edge stops the content exactly there, as a drag
        /// sent the distance lands only as near as drags land. The sign is the way the items move, as for the distance.
        /// </summary>
        internal int IntoEdge { get; } = intoEdge;

        /// <summary>
        /// The difference for a drag this way: its own, or, until it has one, the other way's, as content can answer
        /// drags one way differently from the other.
        /// </summary>
        internal int Extra(int way) => Own.Contains(way) || !Own.Contains(-way) ? Extras[way] : Extras[-way];
    }

    /// <summary>
    /// Before a step towards a start whose items are not in view: when Android's item positions show the start's first
    /// item fewer items away than are now in view, counting those the container's edges cut, a whole step may be more
    /// than is left, and a scroll action would go past the start or reach the edge with distance to go. Then a slow drag of half the container is sent instead, towards the start, held still before lifting.
    /// Returns its result, or null when the positions do not show that, drags are not available, or the drag was not
    /// sent.
    /// </summary>
    private async Task<MapStepResult?> NearDragAsync(AndroidInteractionSnapshot current, AndroidScrollTarget target, AndroidScrollAxis axis,
        (int First, int Count, string Source)? startAt, AndroidMapSteps steps, string purpose, AndroidInteractionSnapshot start,
        CancellationToken token)
    {
        if (_drag is null || _dragsOff is not null || startAt is not { } at ||
            FirstShown(current.App.Items!.Nodes, target, axis, null) is not { } now || now.First == at.First ||
            Math.Abs(now.First - at.First) >= now.Count)
        {
            return null;
        }
        var forward = now.First < at.First;
        if (DragPoints(current, target, axis, forward, _parts, _touch, _heldDrags, DragStarts(current)) is not { } points)
        {
            return null;
        }
        var cursor = _signals.Cursor;
        var sent = axis == AndroidScrollAxis.Horizontal ? points.To.X - points.From.X : points.To.Y - points.From.Y;
        var method = $"slow drag {Way(axis, sent)}, as Android's item positions showed less than a whole step left " +
            $"(first item in view at position {now.First}, the start's at {at.First}, from {now.Source})";
        var reply = await InputAsync(steps, purpose, method, points, Scrolled(current, target),
            answer => _drag(current.Scope, points.From, points.To, Timed(DragLength, sent), answer), token).ConfigureAwait(false);
        var (after, settled) = await MapSettledAsync(target, start, token).ConfigureAwait(false);
        var outcome = Judge(current, after, target, reply.Status, out var movement);
        steps.Add(Step(purpose, method, reply.Status, outcome, movement, after, settled, points));
        if (purpose.Contains("to the start", StringComparison.Ordinal))
        {
            _setupStep = (cursor, forward, steps.Count, purpose, false);
        }
        if (reply.Status != "dispatched")
        {
            _dragsOff = reply.Status;
            return null;
        }
        return Retarget(after, target) is { } located ?
            new(after, located, outcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused) : null;
    }

    private static AndroidNodeBounds? Box(AndroidInteractionSnapshot current, AndroidScrollTarget target) =>
        current.Frame is { } frame ? Clip(AndroidScrollContainers.Intersect(target.Bounds, current.App.Window.Bounds), frame) : null;

    /// <summary>
    /// How far a measured mapping step moves the content: two thirds of the container's length on screen, so the
    /// segments' pictures overlap by a third, shortened where that would take the last item whole in view out of view
    /// whole, so it lands an eighth of the length in from the edge the content moves to and is in view whole on both
    /// sides of the step, for placing the segments by. An item counts when the movement check could pair it, it is
    /// within the container across the way it scrolls, and it ends short of the container's far end along it, where
    /// the edge would cut it; one that would make the step less than a quarter of the length is not kept, so a kept
    /// item starts well clear of the near end and lands whole. Keeps is false when no item is kept.
    /// </summary>
    internal static (int Reach, bool Keeps) Reach(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget target, AndroidNodeBounds box,
        AndroidScrollAxis axis)
    {
        var across = axis == AndroidScrollAxis.Horizontal;
        var (low, high) = across ? (box.Left, box.Right) : (box.Top, box.Bottom);
        var length = high - low;
        var (most, least, margin) = (length * 2 / 3, length / 4, length / 8);
        var reaches = AndroidScrollMovement.Pairable(nodes, target)
            .Where(item => across ? item.Top >= box.Top && item.Bottom <= box.Bottom : item.Left >= box.Left && item.Right <= box.Right)
            .Select(item => across ? (Start: item.Left, End: item.Right) : (Start: item.Top, End: item.Bottom))
            .Where(item => item.End < high - 1)
            .Select(item => item.Start - low - margin)
            .Where(reach => reach >= least)
            .ToArray();
        return reaches.Length > 0 ? (Math.Min(most, reaches.Max()), true) : (most, false);
    }

    private static int? Length(AndroidInteractionSnapshot current, AndroidScrollTarget target, AndroidScrollAxis axis) =>
        current.Frame is { } frame && Clip(AndroidScrollContainers.Intersect(target.Bounds, current.App.Window.Bounds), frame) is { } box ?
            axis == AndroidScrollAxis.Horizontal ? box.Right - box.Left : box.Bottom - box.Top : null;

    private static string Way(AndroidScrollAxis axis, int sent) =>
        axis == AndroidScrollAxis.Horizontal ? sent < 0 ? "left" : "right" : sent < 0 ? "up" : "down";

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
        bool forward, AndroidMapSteps steps, string purpose, AndroidInteractionSnapshot start, CancellationToken token,
        bool measured = false)
    {
        var cursor = _signals.Cursor;
        var eventIndex = _signals.EventIndex;
        var first = steps.Count;
        var result = await SendStepAsync(before, target, axis, forward, steps, purpose, start, token, measured).ConfigureAwait(false);
        if (result is null || steps.Count == first)
        {
            return result;
        }
        if (_layoutCheck && LayoutChange(eventIndex, target, result.Target, steps[^1]) is { } layout)
        {
            steps[^1] = steps[^1] with { Layout = true, Android = layout };
            throw new LayoutStop(result.Current, result.Target, forward, steps.Count);
        }
        if (purpose.Contains("to the start", StringComparison.Ordinal))
        {
            _setupStep = (cursor, forward, steps.Count, purpose, steps[^1].Method.StartsWith("scroll action", StringComparison.Ordinal));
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
            steps[^1] = Measured(steps[^1] with { Outcome = outcome, Tree = again.App.Items?.SnapshotIndex, Frame = again.Frame?.Sequence },
                movement);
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

    /// <summary>
    /// Why a step that moved the container's items in the tree was a change of layout, such as a panel that slides or
    /// changes size, rather than a scroll, in words; null when it was not shown to be. Android's view system sends a
    /// scroll event itself whenever a view scrolls (from <c>View.onScrollChanged</c>), so a step whose tree shows the
    /// items moved, with Android's events arriving from event index <paramref name="eventIndex"/> on without a gap but no
    /// scroll event that could be the container's, moved them some other way. The tree alone cannot tell: Android clips
    /// each node's bounds to what is in view, so a view that grows looks like one scrolled into view. With no event
    /// before the step, as when the step is the first input on a quiet screen, its events are judged from the first one
    /// on: the phone app numbers each connection's events from 1, so they are complete when the first event observed was
    /// number 1 and none were missed after it. Not judged when events were missed before the first one observed, when
    /// none came during the step, as when the event feed is not running, when events were missed, or when the tree shows
    /// no items moving, as in a canvas, where only the picture moved.
    /// </summary>
    private string? LayoutChange(long eventIndex, AndroidScrollTarget before, AndroidScrollTarget after, AndroidMapStep step)
    {
        if (!step.Moved || (step.Matched == 0 && step.Arrived == 0) || (eventIndex <= 0 && !_signals.StartComplete))
        {
            return null;
        }
        var now = _signals.EventIndex;
        if (now <= eventIndex || !_signals.ChangesAfter(eventIndex).Complete ||
            _signals.ScrollsAfter(eventIndex).Any(entry => entry.Source is null || IsScroll(entry, before) || IsScroll(entry, after)))
        {
            return null;
        }
        var count = now - eventIndex;
        return $"Android sent {(count == 1 ? "1 event" : $"{count} events")} during the step but no scroll event from the container, " +
            "which Android's view system sends whenever a view scrolls, so the step was taken as a change of layout, not a scroll " +
            "(observation from the events)";
    }

    /// <summary>
    /// After a change of layout: brings the screen back to how it was first seen, judged by the items first seen being
    /// back where they were. Where those items are in view, by measured slow drags as on the way back to a start; and
    /// otherwise, or when they do not reach it, by steps the other way from the one that changed the layout, then the
    /// same way. Each way ends when a step moves nothing, leaves none of the items first seen in view, or brings back a
    /// layout seen already during the return, which is no progress. What the drags teach is kept for the whole return,
    /// across the steps between approaches, and an approach ends once the items are as close as the drags have landed
    /// them, which is taken as brought back, as a drag away and back lands no closer. Returns the screen, whether it was
    /// brought back, why the return ended when it was not, and, when it was brought back that close, how many pixels the
    /// items were from where they were.
    /// </summary>
    private Task<(AndroidInteractionSnapshot Current, bool Restored, string? Ended, int? Off)> RestoreAsync(AndroidInteractionSnapshot first,
        AndroidInteractionSnapshot current, AndroidScrollTarget target, bool forward, AndroidScrollAxis axis, AndroidMapSteps steps,
        CancellationToken token) =>
        RestoreAsync(first.App.Items!.Nodes, Picture(first, Retarget(first, target) ?? target), first, current, target, forward, axis, steps,
            token);

    /// <summary>
    /// <see cref="RestoreAsync(AndroidInteractionSnapshot, AndroidInteractionSnapshot, AndroidScrollTarget, bool, AndroidScrollAxis, AndroidMapSteps, CancellationToken)"/>
    /// from the first-seen tree's nodes and, where known, its picture of the container, with each check against
    /// <paramref name="scope"/>: the same window, and no physical input since.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot Current, bool Restored, string? Ended, int? Off)> RestoreAsync(IReadOnlyList<AndroidTreeNode> firstNodes,
        AndroidLivePreviewFrame? firstPicture, AndroidInteractionSnapshot first, AndroidInteractionSnapshot current, AndroidScrollTarget target,
        bool forward, AndroidScrollAxis axis, AndroidMapSteps steps, CancellationToken token)
    {
        const string purpose = AndroidScreenMap.RestorePurpose;
        var firstTarget = AndroidScrollContainers.Locate(firstNodes, target, exactBounds: false) is { } firstNode ?
            AndroidScrollContainers.TargetOf(firstNodes, firstNode.Index) : target;
        var hasWords = AndroidScrollMovement.Words(firstNodes, firstTarget).Count > 0;
        var seen = new HashSet<string> { Layout(current, target) };
        _layoutCheck = false;
        _setupStep = null;
        var learning = new DragLearning(stopNear: true);
        int? off = null;
        async Task<bool> NearAsync()
        {
            if (_drag is null || _dragsOff is not null || Remaining(firstNodes, current, target, axis) is null)
            {
                return false;
            }
            (current, target, _, off) = await ApproachAsync(current, target, axis, firstNodes, firstPicture, steps, purpose, first,
                learning, token).ConfigureAwait(false);
            seen.Add(Layout(current, target));
            return off is not null || AtStart(firstNodes, firstPicture, current, target);
        }
        if (AtStart(firstNodes, firstPicture, current, target) || await NearAsync().ConfigureAwait(false))
        {
            return (current, true, null, off);
        }
        string? ended = null;
        foreach (var way in new[] { !forward, forward })
        {
            while (true)
            {
                var step = await StepAsync(current, target, axis, way, steps, purpose, first, token).ConfigureAwait(false);
                if (step is null)
                {
                    return (current, false, "the container was not found again in the Android tree", null);
                }
                (current, target) = (step.Current, step.Target);
                if (AtStart(firstNodes, firstPicture, current, target))
                {
                    return (current, true, null, null);
                }
                if (!step.Moved)
                {
                    ended = "the last step moved nothing";
                    break;
                }
                if (hasWords && AndroidScrollMovement.Compare(firstNodes, current.App.Items!.Nodes, target).Matched == 0)
                {
                    ended = "the last step left none of the items first seen in view";
                    break;
                }
                if (!seen.Add(Layout(current, target)))
                {
                    ended = "the last step brought back a layout seen already during the return";
                    break;
                }
                if (await NearAsync().ConfigureAwait(false))
                {
                    return (current, true, null, off);
                }
            }
        }
        return (current, false, $"steps both ways were tried, and {ended}", null);
    }

    /// <summary>
    /// Outside mapping, on a screen known to change its layout, with the content of its container moved from where it was
    /// when the screen was first seen: brings it back as mapping does after a change of layout (see <see cref="RestoreAsync(AndroidInteractionSnapshot, AndroidInteractionSnapshot, AndroidScrollTarget, bool, AndroidScrollAxis, AndroidMapSteps, CancellationToken)"/>),
    /// first the way that moves the content back, then the other. Each check is against the screen as read now. Returns
    /// the screen as left, settled, whether the first-seen items are back where they were, why the return ended when
    /// they are not, how many inputs were sent, the steps, with where each drag began and ended, and, when the return
    /// ended with the items as close as the drags had landed them, how many pixels they were from where they were.
    /// </summary>
    internal async Task<(AndroidInteractionSnapshot Current, bool Restored, string? Ended, int Inputs, IReadOnlyList<AndroidMapStep> Steps, int? Off)> RestoreLayoutAsync(
        AndroidInteractionSnapshot current, IReadOnlyList<AndroidTreeNode> firstNodes, AndroidScrollTarget target, AndroidScrollAxis axis,
        string reference, CancellationToken token)
    {
        if (_scroll is null || current.App.Items is not { } items || Retarget(current, target) is not { } located)
        {
            return (current, false, "the container was not found in the Android tree", 0, [], null);
        }
        var shift = AndroidScrollMovement.Compare(firstNodes, items.Nodes, located) is var movement && axis == AndroidScrollAxis.Horizontal ?
            movement.ShiftX : movement.ShiftY;
        await ReadTouchAsync(token).ConfigureAwait(false);
        var steps = new AndroidMapSteps(AndroidExplorerRecords.PuttingContentBack, "to move content back where it was", AndroidExplorerRules.PutBack,
            Judged)
        {
            Reference = reference,
            Distance = () => Capture() is { App.Items: not null } now ? Remaining(firstNodes, now, located, axis) : null
        };
        (_dragsOff, _parts, _setupStep) = (null, null, null);
        try
        {
            // Content further down or right than first seen was moved there by a step back, so the way back is forward;
            // RestoreAsync takes the way the content was moved and tries the opposite way first.
            var (left, restored, ended, off) = await RestoreAsync(firstNodes, null, current, current, located, forward: shift < 0, axis, steps,
                token).ConfigureAwait(false);
            await _motionSettle(token).ConfigureAwait(false);
            return (MovedBackTo(Capture() ?? left), restored, ended, steps.Count, steps, off);
        }
        catch (MapStop stop)
        {
            return (MovedBackTo(Capture() ?? current), false, stop.Detail ?? stop.End.ToString(), steps.Count, steps, null);
        }
        finally
        {
            _layoutCheck = true;
        }
    }

    /// <summary>
    /// What each move back outside mapping left the window showing, by <see cref="AndroidSettle.ContentOf"/>: a move back
    /// does all it can, so content one left is not moved back again by a later visit (see LayoutBackForVisitAsync).
    /// </summary>
    private readonly HashSet<string> _movedBackTo = [];

    private AndroidInteractionSnapshot MovedBackTo(AndroidInteractionSnapshot left)
    {
        if (left.App.Items is { } items)
        {
            _movedBackTo.Add(AndroidSettle.ContentOf(items.Nodes));
        }
        return left;
    }

    /// <summary>The container's layout, for telling one already seen: its bounds and the place and words of what is in it.</summary>
    private static string Layout(AndroidInteractionSnapshot snapshot, AndroidScrollTarget target)
    {
        var nodes = snapshot.App.Items!.Nodes;
        var box = AndroidScrollContainers.Locate(nodes, target, exactBounds: false)?.Bounds ?? target.Bounds;
        return box + ";" + string.Join(";", nodes
            .Where(node => node.VisibleToUser && AndroidScrollContainers.Area(AndroidScrollContainers.Intersect(node.Bounds, box)) > 0)
            .Select(node => $"{node.ClassName}|{node.ViewId}|{node.Text}|{node.ContentDescription}|{node.Bounds}"));
    }

    private static bool IsScroll(AndroidAccessibilityEvent entry, AndroidScrollTarget target) =>
        entry.EventTypeName == "TYPE_VIEW_SCROLLED" && entry.Source is { } source && source.ClassName == target.ClassName &&
        AndroidScrollContainers.Area(AndroidScrollContainers.Intersect(source.Bounds, target.Bounds)) > 0;

    private async Task<MapStepResult?> SendStepAsync(AndroidInteractionSnapshot before, AndroidScrollTarget target, AndroidScrollAxis axis,
        bool forward, AndroidMapSteps steps, string purpose, AndroidInteractionSnapshot start, CancellationToken token,
        bool measured = false)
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
        var draggedFirst = false;
        if (measured && _drag is not null && _dragsOff is null && !_measuredOff && Length(before, target, axis) is { } length &&
            Box(before, target) is { } box && Reach(nodes, target, box, axis) is var (reach, keeps) &&
            MeasuredDragPoints(before, target, axis, forward ? -reach : reach, _parts, _touch, _heldDrags, DragStarts(before)) is { } measuredPoints)
        {
            // A measured slow drag, so the segments overlap: a scroll action can move the content by a whole page, as
            // Android's own lists do, leaving no item in view on both sides of the step to place the segments by.
            var sent = axis == AndroidScrollAxis.Horizontal ? measuredPoints.To.X - measuredPoints.From.X : measuredPoints.To.Y - measuredPoints.From.Y;
            var duration = Timed(TimeSpan.FromMilliseconds(Math.Clamp(DragLength.TotalMilliseconds * Math.Abs(sent) / Math.Max(1, length / 2), 200, 1200)), sent);
            var measuredMethod = $"measured slow drag {Way(axis, sent)} {Math.Abs(sent)} pixels, " + (keeps ?
                "so the last item whole in view stays in view whole" : "two thirds of the container, as no item in view could stay in view whole");
            var measuredReply = await InputAsync(steps, purpose, measuredMethod, measuredPoints, Scrolled(before, target),
                answer => _drag(before.Scope, measuredPoints.From, measuredPoints.To, duration, answer), token).ConfigureAwait(false);
            var (moved, movedSettled) = await MapSettledAsync(target, start, token).ConfigureAwait(false);
            var measuredOutcome = Judge(before, moved, target, measuredReply.Status, out var measuredMovement);
            steps.Add(Step(purpose, measuredMethod, measuredReply.Status, measuredOutcome, measuredMovement, moved, movedSettled, measuredPoints));
            if (measuredReply.Status != "dispatched")
            {
                _dragsOff = measuredReply.Status;
            }
            else if (Retarget(moved, target) is not { } movedTarget)
            {
                return null;
            }
            else if (measuredOutcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused)
            {
                return new(moved, movedTarget, true);
            }
            else
            {
                draggedFirst = true;
            }
            // The drag moved nothing, or was not sent: the scroll action is tried from the screen as the drag left it.
            before = moved;
            nodes = before.App.Items!.Nodes;
            if (AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is not { } again)
            {
                return null;
            }
            target = AndroidScrollContainers.TargetOf(nodes, again.Index);
            offered = AndroidScrollContainers.Find(nodes).FirstOrDefault(container => container.Node == again.Index);
        }
        var first = forward ? null : FirstShown(nodes, target, axis, null);
        if (!forward && AtStartEdge(before, target, axis) is { } seen)
        {
            // A step back would only pull the list past its edge, so none is sent.
            _shownAtStart = seen;
            return new(before, target, false);
        }
        if (!forward && first?.First == 0 && offered?.Backward is not null && _dragsOff is null && _drag is not null &&
            DragPoints(before, target, axis, forward: false, _parts, _touch, _heldDrags, DragStarts(before)) is { } near)
        {
            // Its first item is in view, so less than a whole step is left to its start: a scroll action of a whole step
            // would reach the edge with distance to go, where a list can be carried past it and thrown back. A slow drag,
            // held still before lifting, moves it no further than the finger.
            var nearMethod = $"slow drag {(axis == AndroidScrollAxis.Horizontal ? "right" : "down")}, as the list's first item was in view";
            var nearSent = axis == AndroidScrollAxis.Horizontal ? near.To.X - near.From.X : near.To.Y - near.From.Y;
            var nearReply = await InputAsync(steps, purpose, nearMethod, near, Scrolled(before, target),
                answer => _drag(before.Scope, near.From, near.To, Timed(DragLength, nearSent), answer), token).ConfigureAwait(false);
            var (neared, nearSettled) = await MapSettledAsync(target, start, token).ConfigureAwait(false);
            var nearOutcome = Judge(before, neared, target, nearReply.Status, out var nearMovement);
            steps.Add(Step(purpose, nearMethod, nearReply.Status, nearOutcome, nearMovement, neared, nearSettled, near));
            if (nearReply.Status == "dispatched")
            {
                return Retarget(neared, target) is { } nearTarget ?
                    new(neared, nearTarget, nearOutcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused) : null;
            }
            _dragsOff = nearReply.Status;
            before = neared;
            nodes = before.App.Items!.Nodes;
            if (AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is not { } again)
            {
                return null;
            }
            target = AndroidScrollContainers.TargetOf(nodes, again.Index);
            offered = AndroidScrollContainers.Find(nodes).FirstOrDefault(container => container.Node == again.Index);
        }
        // An action Android does not list is still sent: an app can act on one it does not declare.
        var action = forward ? offered?.Forward ?? AndroidScrollAction.Forward : offered?.Backward ?? AndroidScrollAction.Backward;
        var reply = await InputAsync(steps, purpose, $"scroll action {ActionWords(action)}", null, Scrolled(before, target),
            answer => _scroll!(before.Scope, target, action, answer), token).ConfigureAwait(false);
        var (after, settled) = await MapSettledAsync(target, start, token).ConfigureAwait(false);
        var outcome = Judge(before, after, target, reply.Status, out var movement);
        steps.Add(Step(purpose, $"scroll action {ActionWords(action)}", reply.Status, outcome, movement, after, settled));
        if (outcome is not (AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused) &&
            ValueChange(before, after, target) is { } change)
        {
            await UndoValueAsync(before, after, target, action, change, steps, purpose, start, token).ConfigureAwait(false);
        }
        var nextTarget = Retarget(after, target);
        if (outcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused)
        {
            // The measured drag moved nothing where the action moved the content: the list takes no drags, so the rest of
            // the mapping steps it by the action.
            _measuredOff |= draggedFirst;
            return nextTarget is null ? null : new(after, nextTarget, true);
        }
        if (_drag is null || draggedFirst || (measured && _measuredOff) || nextTarget is null ||
            DragPoints(after, nextTarget, axis, forward, _parts, _touch, _heldDrags, DragStarts(after)) is not { } points)
        {
            return nextTarget is null ? null : new(after, nextTarget, false);
        }
        var way = axis == AndroidScrollAxis.Horizontal ? forward ? "left" : "right" : forward ? "up" : "down";
        var dragSent = axis == AndroidScrollAxis.Horizontal ? points.To.X - points.From.X : points.To.Y - points.From.Y;
        var dragReply = await InputAsync(steps, purpose, $"slow drag {way}", points, Scrolled(after, nextTarget),
            answer => _drag(after.Scope, points.From, points.To, Timed(DragLength, dragSent), answer), token).ConfigureAwait(false);
        if (dragReply.Status != "dispatched")
        {
            _dragsOff = dragReply.Status;
        }
        var (dragged, dragSettled) = await MapSettledAsync(nextTarget, start, token).ConfigureAwait(false);
        var dragOutcome = Judge(after, dragged, nextTarget, dragReply.Status, out var dragMovement);
        steps.Add(Step(purpose, $"slow drag {way}", dragReply.Status, dragOutcome, dragMovement, dragged, dragSettled, points));
        return Retarget(dragged, nextTarget) is { } last ?
            new(dragged, last, dragOutcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused) : null;
    }

    private static AndroidMapStep Step(string purpose, string method, string answer, AndroidScrollOutcome outcome,
        AndroidScrollMovement movement, AndroidInteractionSnapshot after, bool settled,
        (AndroidInteractionPoint From, AndroidInteractionPoint To)? drag = null) =>
        Measured(new(purpose, method, answer, outcome, 0, 0, 0, 0, after.App.Items?.SnapshotIndex, after.Frame?.Sequence, settled),
            movement) with
        {
            DragFrom = drag is { } points ? (points.From.X, points.From.Y) : null,
            DragTo = drag is { } ends ? (ends.To.X, ends.To.Y) : null
        };

    /// <summary>The step with what the trees showed it move: its shift, the items matched and how, and the items that arrived.</summary>
    private static AndroidMapStep Measured(AndroidMapStep step, AndroidScrollMovement movement) => step with
    {
        ShiftX = movement.ShiftX, ShiftY = movement.ShiftY, Matched = movement.Matched, Arrived = movement.Arrived,
        ByPosition = movement.ByPosition
    };

    private static AndroidScrollTarget? Retarget(AndroidInteractionSnapshot snapshot, AndroidScrollTarget target) =>
        snapshot.App.Items?.Nodes is { } nodes && AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is { } node ?
            AndroidScrollContainers.TargetOf(nodes, node.Index) : null;

    private AndroidScrollOutcome Judge(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after, AndroidScrollTarget target,
        string status, out AndroidScrollMovement movement)
    {
        movement = AndroidScrollMovement.Compare(before.App.Items!.Nodes, after.App.Items!.Nodes, target);
        var after2 = Retarget(after, target) ?? target;
        var outcome = AndroidScrollStep.Judge(status, movement, Changed(Picture(before, target), Picture(after, after2)));
        if (movement.Shifted)
        {
            _parts = AndroidScrollMovement.Parts(before.App.Items.Nodes, after.App.Items.Nodes, target);
        }
        else if (outcome is AndroidScrollOutcome.Scrolled or AndroidScrollOutcome.MovedThoughRefused)
        {
            _parts = null;
        }
        return outcome;
    }

    /// <summary>
    /// How the container's own value changed in a step, in words, or null when it did not: its text, its state
    /// description or its range's current value, each read from the tree. A list's own node carries none of these, so a
    /// change in one, with nothing moved, shows a control that holds a value, as a scroll action sets a seek bar's.
    /// </summary>
    internal static string? ValueChange(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after, AndroidScrollTarget target)
    {
        if (before.App.Items?.Nodes is not { } first || after.App.Items?.Nodes is not { } second ||
            AndroidScrollContainers.Locate(first, target, exactBounds: false) is not { } was ||
            AndroidScrollContainers.Locate(second, target, exactBounds: false) is not { } now)
        {
            return null;
        }
        static string Show(object? value) => value is null ? "none" : $"\"{value}\"";
        string? Changed(string what, object? from, object? to) => Equals(from, to) ? null : $"its {what} went from {Show(from)} to {Show(to)}";
        return Changed("text", was.Text, now.Text) ?? Changed("state description", was.StateDescription, now.StateDescription) ??
            Changed("range's current value", was.RangeInfo?.Current, now.RangeInfo?.Current);
    }

    // What the undoing of a value a scroll step changed did, in words, for the map; null when no step changed a value.
    private string? _valueRestored;

    /// <summary>
    /// After a scroll action changed the container's own value while nothing moved: sends the opposite action once to
    /// put the value back, checks it from the tree, leaves the control out of mapping from then on, and stops mapping
    /// with <see cref="AndroidMapEnd.ValueControl"/>.
    /// </summary>
    private async Task UndoValueAsync(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after, AndroidScrollTarget target,
        AndroidScrollAction action, string change, AndroidMapSteps steps, string purpose, AndroidInteractionSnapshot start,
        CancellationToken token)
    {
        if (after.App.Items?.Nodes is { } nodes && AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is { } node)
        {
            _valueControls.Add(ValueKey(nodes, node));
        }
        var opposite = action switch
        {
            AndroidScrollAction.Forward => AndroidScrollAction.Backward,
            AndroidScrollAction.Backward => AndroidScrollAction.Forward,
            AndroidScrollAction.Up => AndroidScrollAction.Down,
            AndroidScrollAction.Down => AndroidScrollAction.Up,
            AndroidScrollAction.Left => AndroidScrollAction.Right,
            _ => AndroidScrollAction.Left,
        };
        var located = Retarget(after, target) ?? target;
        var method = $"scroll action {ActionWords(opposite)}, to put back the value the step before changed";
        var own = Decide(AndroidExplorerRecords.PuttingValueBack, AndroidExplorerRules.MappingValueBack,
            $"to put back {change}");
        var reply = await InputAsync(steps, purpose, method, null, Scrolled(after, located),
            answer => _scroll!(after.Scope, located, opposite, answer), token, own).ConfigureAwait(false);
        var (undone, settled) = await MapSettledAsync(located, start, token).ConfigureAwait(false);
        var outcome = Judge(after, undone, located, reply.Status, out var movement);
        steps.Add(Step(purpose, method, reply.Status, outcome, movement, undone, settled));
        var left = ValueChange(before, undone, target);
        _valueRestored = left is null ?
            $"Step {steps.Count} sent the opposite scroll action once, and the value was back as it was (observation from the tree)." :
            $"Step {steps.Count} sent the opposite scroll action once, but the value was not back as it was: compared with before " +
                $"the first step, {left} (observation from the tree). Testing starts with the value changed.";
        throw new MapStop(AndroidMapEnd.ValueControl, change);
    }

    /// <summary>A drag's length of time, made safe for the phone's touch and hold delay when it is known (see <see cref="AndroidTouchTiming.Safe"/>).</summary>
    private TimeSpan Timed(TimeSpan planned, int distance) => _touch?.Safe(planned, distance) ?? planned;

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
        var sent = _unlisted;
        _unlisted = null;
        // Listed here when mapping stops before the step is judged, as when the input opened another window of the app.
        void List(string detail)
        {
            if (sent is { } input && input.Steps.Count == input.At)
            {
                input.Steps.Add(input.Step with { Stop = detail });
            }
        }
        try
        {
            await _watchWait(token).ConfigureAwait(false);
            var area = Capture() is { Frame: { } frame } ? Clip(target.Bounds, frame) : null;
            var fresh = area is { } box ? await FreshTreeAsync(box, token).ConfigureAwait(false) : null;
            (AndroidInteractionSnapshot Current, bool Settled) read;
            if (fresh is not null)
            {
                read = (Checked(fresh, start), true);
            }
            else
            {
                await _motionSettle(token).ConfigureAwait(false);
                read = (Checked(Capture(), start), _requestTrees is null);
            }
            if (sent is { } input && LongClick(input.Cursor, start) is { } held)
            {
                // A touch and hold can open a control's menu or list, or start a drag to move it; nothing after it is setup.
                List(held);
                throw new MapStop(AndroidMapEnd.LongPressed, held);
            }
            if (_panelCheck && _stepBefore is { } prior)
            {
                // Every mapping input is sent by InputAsync, which read the screen before it.
                Panel(prior.Before, read.Current, target, prior.Cursor, prior.Finger);
            }
            if (_panelCheck)
            {
                _lastRead = (read.Current, _signals.Cursor);
            }
            return read;
        }
        catch (MapStop stop) when (stop.End is not AndroidMapEnd.LongPressed && sent is { } input)
        {
            var held = LongClick(input.Cursor, start);
            var detail = held is null ? stop.Detail ?? Words(stop.End) : $"{held}, and then {stop.Detail ?? Words(stop.End)}";
            List(detail);
            // The touch and hold came first, so it is the cause, unless someone touched the phone, which could be it.
            throw new MapStop(held is null || stop.End == AndroidMapEnd.PhysicalInput ? stop.End : AndroidMapEnd.LongPressed,
                held is null ? stop.Detail : detail);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            List("the tester stopped the exploration");
            throw;
        }

        static string Words(AndroidMapEnd end) => end switch
        {
            AndroidMapEnd.PhysicalInput => "physical phone input was detected",
            AndroidMapEnd.LeftScreen => "the phone was no longer on this screen",
            _ => end.ToString(),
        };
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
    /// Stops mapping when the screen after an input shows a panel the input opened inside the app's window, by
    /// <see cref="AndroidInWindow.Opened"/>, with the reach of the input from <see cref="Reach"/>; the stop lists the
    /// step with why, and the panel is kept for closing it (stage 3a). A panel the screen as first seen already showed is
    /// not one the input opened, by <see cref="FirstSeenShows"/>: a step can hide part of the screen, as content moved
    /// over it does, and a later step that brings the content back shows that part again, new against the step before but
    /// the screen coming back.
    /// </summary>
    private void Panel(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after, AndroidScrollTarget target, long cursor,
        int? finger)
    {
        var events = _signals.After(cursor).Events.OfType<AndroidAccessibilityEvent>().ToArray();
        var reach = Reach(before, after, target, [.. Scrolls(cursor, target)], finger);
        if (AndroidInWindow.Opened(before, after, target, reach, AndroidInWindow.StateChange(before, events), _panelAxis) is not { } opened ||
            FirstSeenShows(before, after, opened.Panel, opened.Key))
        {
            return;
        }
        _openedPanel = (opened.Panel, opened.Key.Bounds, opened.Key.ClassName);
        var detail = $"after the step, a panel was open at {Box(opened.Panel)} inside the app's window: {string.Join("; ", opened.Signals)}";
        throw new MapStop(AndroidMapEnd.PanelOpened, detail);
    }

    /// <summary>
    /// Whether the screen as mapping first saw it already showed the panel found after a step: its key node, and every new
    /// node visible in its area or holding the key node, as a layer over the screen it is in, against the screen before
    /// the step, were visible in the first tree with the same class, view id, text, description and bounds. Then the step
    /// brought back part of the screen, not a panel; anything in the area the first tree did not show makes it a panel,
    /// as before. False when the first tree is not known or not whole.
    /// </summary>
    private bool FirstSeenShows(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after, AndroidNodeBounds panel,
        AndroidTreeNode key)
    {
        // The window's items read whole: from a tree with no update missing before it, or sent whole in that tree.
        if (_firstSeen?.App.Items is not { Truncated: false, MissingChildren: 0 } first ||
            _firstSeen.Tree.EarlierUpdateMissing && first.SnapshotIndex != _firstSeen.Tree.Index ||
            _firstSeen.App.Window.Id != after.App.Window.Id || _firstSeen.PackageName != after.PackageName)
        {
            return false;
        }
        var shown = first.Nodes.Where(node => node.VisibleToUser).ToArray();
        var now = after.App.Items?.Nodes ?? [];
        var byIndex = now.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        var holders = new HashSet<int>();
        var up = key.Parent;
        while (up is { } at && byIndex.TryGetValue(at, out var holder) && holders.Add(at))
        {
            up = holder.Parent;
        }
        var added = AndroidInWindow.Added(before.App.Items?.Nodes ?? [], now)
            .Where(node => node.VisibleToUser && (node.Index == key.Index || holders.Contains(node.Index) ||
                AndroidInWindow.Inside(node.Bounds, panel))).ToArray();
        return key.VisibleToUser && AndroidInWindow.Added(shown, [key]).Count == 0 && AndroidInWindow.Added(shown, added).Count == 0;
    }

    /// <summary>
    /// How far an input can have moved the container's content, in pixels: the most of the finger's travel along it, the
    /// matched items' shift between the trees, and the distance its scroll events report, by their deltas, or by the
    /// change of position from one event to the next where an event gives no delta. Null when an event gives neither, or
    /// when no item is seen on both sides of a scroll action, as when it jumped the content a whole page or more; then
    /// nothing is taken as out of the input's reach. After a slow drag, or with no input, the finger's travel and the
    /// events bound it even when no item is seen on both sides, as when a panel that opened hid the content.
    /// </summary>
    internal static int? Reach(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after, AndroidScrollTarget target,
        IReadOnlyList<AndroidAccessibilityEvent> scrolls, int? finger)
    {
        var reach = finger ?? 0;
        var matched = false;
        var compared = false;
        if (before.App.Items is { } was && after.App.Items is { } now)
        {
            var moved = AndroidScrollMovement.Compare(was.Nodes, now.Nodes, target);
            reach = Math.Max(reach, Math.Max(Math.Abs(moved.ShiftX), Math.Abs(moved.ShiftY)));
            (matched, compared) = (moved.Matched > 0, true);
        }
        if (!matched && finger is null && (compared || scrolls.Count == 0))
        {
            // A scroll action with no item seen on both sides of it, or one that Android reported no scroll for: it can
            // have jumped the content further than the container shows, and an event's delta does not bound a jump. How
            // far it moved is not known. After a slow drag, or with no input, the content moved no further than the
            // finger's travel and the scroll events say, even when no item stayed, as when a panel that opened hid the
            // content from the tree: the drag ends with a hold, so the content does not fling on, and a snap to a page,
            // which can move it further, is reported in scroll events.
            return null;
        }
        var total = 0;
        (int X, int Y)? last = null;
        foreach (var entry in scrolls)
        {
            if (entry.ScrollDeltaX != -1 || entry.ScrollDeltaY != -1)
            {
                total += Math.Max(entry.ScrollDeltaX == -1 ? 0 : Math.Abs(entry.ScrollDeltaX), entry.ScrollDeltaY == -1 ? 0 : Math.Abs(entry.ScrollDeltaY));
            }
            else if (last is { } previous && (entry.ScrollX >= 0 || entry.ScrollY >= 0))
            {
                total += Math.Max(entry.ScrollX >= 0 && previous.X >= 0 ? Math.Abs(entry.ScrollX - previous.X) : 0,
                    entry.ScrollY >= 0 && previous.Y >= 0 ? Math.Abs(entry.ScrollY - previous.Y) : 0);
            }
            else
            {
                return null;
            }
            last = (entry.ScrollX, entry.ScrollY);
        }
        return Math.Max(reach, total);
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
    /// Whether the content is back where it was: as <see cref="AtStart"/>, and, when <paramref name="intoEdge"/> says
    /// that was at its own start or end, also against that edge or with the place's items exactly where they were, not
    /// merely within the pixel <see cref="AtStart"/> allows, as input planned there needs them exactly there.
    /// </summary>
    private bool Back(IReadOnlyList<AndroidTreeNode> startNodes, AndroidLivePreviewFrame? startPicture,
        AndroidInteractionSnapshot current, AndroidScrollTarget target, AndroidScrollAxis axis, int intoEdge) =>
        AtStart(startNodes, startPicture, current, target) && !(intoEdge != 0 &&
            Remaining(startNodes, current, target, axis) is { } remaining && Math.Sign(remaining) == intoEdge &&
            EdgeOf(current, target, axis) != intoEdge);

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
    /// start on one, and starting on content that moves (see <see cref="StartOnContent"/>). Null when the container is too
    /// small to drag in, or the picture cannot be aligned to the phone.
    /// </summary>
    internal static (AndroidInteractionPoint From, AndroidInteractionPoint To)? DragPoints(AndroidInteractionSnapshot current,
        AndroidScrollTarget target, AndroidScrollAxis axis, bool forward,
        (IReadOnlyList<AndroidNodeBounds> Moved, IReadOnlyList<AndroidNodeBounds> Stayed)? parts = null, AndroidTouchTiming? touch = null,
        ICollection<string>? held = null, Func<AndroidDragContent, int, int, string?>? refused = null)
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
        return DragLine(current, box, axis, from, to, parts, touch, held, Container(current, target), refused);
    }

    /// <summary>
    /// A drag that moves the content by <paramref name="finger"/> pixels along the axis, positive right or down: from an
    /// eighth of the container's length in from the edge it moves away from, held to three quarters of the length, at the
    /// place across it that crosses the fewest controls that respond to a touch, and starting on content that moves (see
    /// <see cref="StartOnContent"/>). Null when the container is too small to drag in, or the picture cannot be aligned to
    /// the phone.
    /// </summary>
    internal static (AndroidInteractionPoint From, AndroidInteractionPoint To)? MeasuredDragPoints(AndroidInteractionSnapshot current,
        AndroidScrollTarget target, AndroidScrollAxis axis, int finger,
        (IReadOnlyList<AndroidNodeBounds> Moved, IReadOnlyList<AndroidNodeBounds> Stayed)? parts = null, AndroidTouchTiming? touch = null,
        ICollection<string>? held = null, Func<AndroidDragContent, int, int, string?>? refused = null)
    {
        if (!current.HasScreenCoordinates || current.Frame is not { } frame || current.Display is null || finger == 0 ||
            Clip(AndroidScrollContainers.Intersect(target.Bounds, current.App.Window.Bounds), frame) is not { } box)
        {
            return null;
        }
        var across = axis == AndroidScrollAxis.Horizontal;
        var low = across ? box.Left : box.Top;
        var length = across ? box.Right - box.Left : box.Bottom - box.Top;
        if (length < 40)
        {
            return null;
        }
        var reach = Math.Min(Math.Abs(finger), length * 3 / 4);
        var from = finger > 0 ? low + length / 8 : low + length - length / 8;
        return DragLine(current, box, axis, from, finger > 0 ? from + reach : from - reach, parts, touch, held, Container(current, target),
            refused);
    }

    /// <summary>
    /// What a drag of the container moves, for finding its layer (Phase 2b): the items the last step saw move with its
    /// content, where that is known, or else the container's shown items with words, leaving out what the app draws
    /// itself, such as a map; each cut to <paramref name="box"/>. Empty where neither is known, and the container's box
    /// then stands for what moves. From the tree; the layer it is judged against is the model's reading.
    /// </summary>
    internal static IReadOnlyList<AndroidNodeBounds> Moves(IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode? container,
        AndroidNodeBounds box, (IReadOnlyList<AndroidNodeBounds> Moved, IReadOnlyList<AndroidNodeBounds> Stayed)? parts)
    {
        static IReadOnlyList<AndroidNodeBounds> Cut(IEnumerable<AndroidNodeBounds> boxes, AndroidNodeBounds box) =>
            [.. boxes.Select(bounds => AndroidScrollContainers.Intersect(bounds, box)).Where(bounds => AndroidScrollContainers.Area(bounds) > 0)];
        if (parts is { Moved: { Count: > 0 } moved } && Cut(moved, box) is { Count: > 0 } seen)
        {
            return seen;
        }
        if (container is null)
        {
            return [];
        }
        var drawn = AndroidInWindow.Drawn(nodes);
        var byIndex = nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        bool Under(AndroidTreeNode node)
        {
            var steps = 0;
            for (var at = node.Parent; at is { } parent && byIndex.TryGetValue(parent, out var up) && steps++ < nodes.Count; at = up.Parent)
            {
                if (up.Index == container.Index)
                {
                    return true;
                }
                if (drawn.Contains(up.Index))
                {
                    return false;
                }
            }
            return false;
        }
        return Cut(nodes.Where(node => node.VisibleToUser && !drawn.Contains(node.Index) &&
            (!string.IsNullOrEmpty(node.Text) || !string.IsNullOrEmpty(node.ContentDescription)) && Under(node))
            .Select(node => node.Bounds), box);
    }

    private static AndroidTreeNode? Container(AndroidInteractionSnapshot current, AndroidScrollTarget target) =>
        current.App.Items?.Nodes is { } nodes ? AndroidScrollContainers.Locate(nodes, target, exactBounds: false) : null;

    private static (AndroidInteractionPoint From, AndroidInteractionPoint To)? DragLine(AndroidInteractionSnapshot current,
        AndroidNodeBounds box, AndroidScrollAxis axis, int from, int to,
        (IReadOnlyList<AndroidNodeBounds> Moved, IReadOnlyList<AndroidNodeBounds> Stayed)? parts, AndroidTouchTiming? touch,
        ICollection<string>? held = null, AndroidTreeNode? container = null, Func<AndroidDragContent, int, int, string?>? refused = null)
    {
        var frame = current.Frame!;
        var display = current.Display!;
        var across = axis == AndroidScrollAxis.Horizontal;
        var breadth = across ? box.Bottom - box.Top : box.Right - box.Left;
        if (breadth < 4)
        {
            return null;
        }
        // Along the drag, the points are kept clear of the screen's edges, where Android's system gestures start, by moving
        // the whole drag inwards within the container, and shortening it only where the container leaves no room.
        var span = (Low: across ? box.Left : box.Top, High: (across ? box.Right : box.Bottom) - 1);
        if (touch is not null)
        {
            if (Clear(touch, frame, across, box) is not { } clear)
            {
                return null;
            }
            span = clear;
            (from, to) = Inside(from, to, span);
        }
        var (near, far) = (Math.Min(from, to), Math.Max(from, to));
        var nodes = current.App.Items!.Nodes;
        var touchable = nodes.Where(node => node.VisibleToUser &&
            (node.Clickable || node.LongClickable || node.Actions.Any(entry => entry.Id is 16 or 32))).ToArray();
        // Controls that respond to a touch and hold, other than the container and what holds it: a finger that starts on
        // one and is slow to pass the touch slop is a touch and hold on it.
        var holdable = nodes.Where(node => node.VisibleToUser && (node.LongClickable || node.Actions.Any(entry => entry.Id == 32)) &&
            !AndroidInteractionInventory.Contains(node.Bounds, box)).Select(node => node.Bounds).ToArray();
        // Controls that respond to a touch, other than the container and what holds it, for keeping a drag from going down
        // and up on one of them (see Apart).
        var controls = touchable.Where(node => !AndroidInteractionInventory.Contains(node.Bounds, box)).ToArray();
        var occluders = current.Occluders;
        var (crossLow, crossHigh) = touch is null ? (int.MinValue, int.MaxValue) : across ? (touch.End, frame.Height - touch.End) : (touch.Side, frame.Width - touch.Side);
        var places = new List<(int Place, (int Crossed, int Held) Score, int Order)>();
        foreach (var share in new[] { 3, 2, 4, 1, 5 })
        {
            var place = (across ? box.Top : box.Left) + breadth * share / 6;
            if (place < crossLow || place > crossHigh)
            {
                continue;
            }
            var line = across ? new AndroidNodeBounds(near, place, far + 1, place + 1) : new AndroidNodeBounds(place, near, place + 1, far + 1);
            if (occluders.Any(overlay => AndroidScrollContainers.Area(AndroidScrollContainers.Intersect(overlay, line)) > 0))
            {
                continue;
            }
            var crossed = touchable.Count(node => AndroidScrollContainers.Area(AndroidScrollContainers.Intersect(node.Bounds, line)) > 0 &&
                !AndroidInteractionInventory.Contains(node.Bounds, box));
            var start = across ? (X: from, Y: place) : (X: place, Y: from);
            var heldAt = touch is not null && holdable.Any(bounds => bounds.Left <= start.X && start.X < bounds.Right &&
                bounds.Top <= start.Y && start.Y < bounds.Bottom) ? 1 : 0;
            places.Add((place, (crossed, heldAt), places.Count));
        }
        // The place across that crosses the fewest controls, then the fewest that start on one that responds to a touch and
        // hold, the first in the order above among equals. First, the drag starts on no control that responds to a touch
        // where any place allows it (see Free); only where none does, it may start on one, kept from going down and up on
        // one control, the next place being tried only where a drag there would do that and cannot be moved off it.
        var ordered = places.OrderBy(entry => entry.Score).ThenBy(entry => entry.Order).Select(entry => entry.Place).ToArray();
        AndroidInteractionPoint Point(int at, int along) => across ?
            new(along, at, frame.Width, frame.Height, display.Rotation) : new(at, along, frame.Width, frame.Height, display.Rotation);
        Func<int, bool> Over(int at, int start)
        {
            var (x, y) = across ? (start, at) : (at, start);
            return CoveredFrom(nodes, container, x, y) is { } covered ? along => across ? covered(along, at) : covered(at, along) : _ => false;
        }
        // Rule A, part A3: the drag starts only where the model's reading, followed to where its layers are now, has the
        // dragged content's layer on top (see AndroidDragStarts). A drag whose start it refuses is moved whole along the
        // line, keeping its length and way, by the least distance to a start it allows, within the span and, for the first
        // choice, on no control that responds to a touch; null when there is none. Without a reading, nothing is changed.
        string? firstRefusal = null;
        int currentAt = 0;
        AndroidDragContent? moving = null;
        (int From, int To)? Allowed((int From, int To) drag, bool clear)
        {
            if (refused is null)
            {
                return drag;
            }
            var at = currentAt;
            moving ??= new AndroidDragContent(box, Moves(nodes, container, box, parts));
            string? Why(int start) => across ? refused(moving, start, at) : refused(moving, at, start);
            if (Why(drag.From) is not { } why)
            {
                return drag;
            }
            firstRefusal ??= why;
            var length = Math.Abs(span.High - span.Low);
            for (var distance = 1; distance <= length; distance++)
            {
                foreach (var shift in new[] { distance, -distance })
                {
                    var (start, end) = (drag.From + shift, drag.To + shift);
                    if (Math.Min(start, end) < span.Low || Math.Max(start, end) > span.High || Why(start) is not null ||
                        (clear && Free(controls, across, at, start, end, span, parts, box) != (start, end)))
                    {
                        continue;
                    }
                    held?.Add($"a drag was moved {Math.Abs(shift)} pixels along its line, as at its first start {why}");
                    return (start, end);
                }
            }
            return null;
        }
        foreach (var at in ordered)
        {
            currentAt = at;
            var (start, end) = parts is { } seen ? StartOnContent(seen, box, across, at, from, to) : (from, to);
            if (touch is not null && Math.Abs(end - start) < touch.Shortest)
            {
                // Shorter than twice the touch slop, the drag could end inside it, and a finger held still there is a touch and hold.
                return null;
            }
            if (Free(controls, across, at, start, end, span, parts, box, held, Over(at, start)) is { } free &&
                Allowed(free, clear: true) is { } allowed)
            {
                return (Point(at, allowed.From), Point(at, allowed.To));
            }
        }
        var tried = new List<string>();
        foreach (var at in ordered)
        {
            currentAt = at;
            var (start, end) = parts is { } seen ? StartOnContent(seen, box, across, at, from, to) : (from, to);
            if (Apart(controls, across, at, start, end, span, parts, box, tried, Over(at, start)) is not { } apart ||
                Allowed(apart, clear: false) is not { } placed)
            {
                continue;
            }
            if (apart != (start, end))
            {
                held?.Add(tried[^1]);
            }
            held?.Add("where no place along the container was clear of every control that responds to a touch, a slow drag " +
                "started on one");
            return (Point(at, placed.From), Point(at, placed.To));
        }
        foreach (var note in tried.Distinct())
        {
            held?.Add(note);
        }
        if (firstRefusal is { } why)
        {
            held?.Add("no drag was sent, as the model's reading of the place allowed no start along the container: at the first " +
                $"start tried, {why}");
        }
        return null;
    }

    /// <summary>
    /// The drag along the line at <paramref name="at"/>, started on no control that responds to a touch (stage 3a). A
    /// finger that goes down on a control can be taken as a tap on it even when it lifts off elsewhere: a slow drag that
    /// started on a web page's dropdown and ended off it opened its list. Unchanged when its start is on no such control.
    /// Otherwise moved whole along the line, keeping its length and way, by the least distance that takes its start off
    /// every such control, within <paramref name="span"/> and, when <paramref name="parts"/> are known, still starting on
    /// content that moves, and not where <paramref name="over"/> says it would be on something drawn over what the first
    /// start was on (see <see cref="CoveredFrom"/>); the move is said in <paramref name="held"/>. Null when no such move
    /// is left.
    /// </summary>
    internal static (int From, int To)? Free(IReadOnlyList<AndroidTreeNode> controls, bool across, int at, int from, int to,
        (int Low, int High) span, (IReadOnlyList<AndroidNodeBounds> Moved, IReadOnlyList<AndroidNodeBounds> Stayed)? parts,
        AndroidNodeBounds box, ICollection<string>? held = null, Func<int, bool>? over = null)
    {
        bool Crosses(AndroidNodeBounds bounds) => across ? bounds.Top <= at && at < bounds.Bottom : bounds.Left <= at && at < bounds.Right;
        bool On(AndroidNodeBounds bounds, int along) => Crosses(bounds) &&
            (across ? bounds.Left <= along && along < bounds.Right : bounds.Top <= along && along < bounds.Bottom);
        AndroidTreeNode? Under(int start) => controls.FirstOrDefault(node => On(node.Bounds, start));
        if (Under(from) is not { } first)
        {
            return (from, to);
        }
        // A start clear of every control is at an end of the run of controls under the line, so each control's ends are tried,
        // nearest first.
        var shifts = controls.SelectMany(node =>
            {
                var (low, high) = across ? (node.Bounds.Left, node.Bounds.Right) : (node.Bounds.Top, node.Bounds.Bottom);
                return new[] { low - 1 - from, high - from };
            })
            .Distinct().OrderBy(Math.Abs);
        foreach (var shift in shifts)
        {
            var (start, end) = (from + shift, to + shift);
            if (Math.Min(start, end) < span.Low || Math.Max(start, end) > span.High || Under(start) is not null ||
                (parts is { } seen && StartOnContent(seen, box, across, at, start, end) != (start, end)) || over?.Invoke(start) == true)
            {
                continue;
            }
            held?.Add($"a slow drag was moved {Math.Abs(shift)} pixels along the container, so it did not start on " +
                $"{AndroidInteractionExploration.Named(first)}");
            return (start, end);
        }
        return null;
    }

    /// <summary>
    /// The drag along the line at <paramref name="at"/>, kept from going down and up on one control that responds to a
    /// touch (stage 3a), where no place lets it start on none (see <see cref="Free"/>). A finger that goes down and up on one control can be taken as a tap
    /// on it, as where the content under it does not move with the finger, which a web page can do: such a drag opened a
    /// dropdown's list. Unchanged when no one control holds both its start and its end. Otherwise moved whole along the
    /// line, keeping its length and way, by the least distance that takes its start or its end off each such control, within
    /// <paramref name="span"/> and, when <paramref name="parts"/> are known, still starting on content that moves, and not
    /// where <paramref name="over"/> says it would be on something drawn over what the first start was on. Null when
    /// no such move is left; then no drag is sent there. Each drag moved or not sent is said in <paramref name="held"/>.
    /// </summary>
    internal static (int From, int To)? Apart(IReadOnlyList<AndroidTreeNode> controls, bool across, int at, int from, int to,
        (int Low, int High) span, (IReadOnlyList<AndroidNodeBounds> Moved, IReadOnlyList<AndroidNodeBounds> Stayed)? parts,
        AndroidNodeBounds box, ICollection<string>? held = null, Func<int, bool>? over = null)
    {
        bool On(AndroidNodeBounds bounds, int along) => across ?
            bounds.Left <= along && along < bounds.Right && bounds.Top <= at && at < bounds.Bottom :
            bounds.Top <= along && along < bounds.Bottom && bounds.Left <= at && at < bounds.Right;
        AndroidTreeNode? Holding(int start, int end) => controls.FirstOrDefault(node => On(node.Bounds, start) && On(node.Bounds, end));
        if (Holding(from, to) is not { } first)
        {
            return (from, to);
        }
        var shifts = controls.Where(node => On(node.Bounds, from) && On(node.Bounds, to))
            .SelectMany(node =>
            {
                var (low, high) = across ? (node.Bounds.Left, node.Bounds.Right) : (node.Bounds.Top, node.Bounds.Bottom);
                return new[] { low - 1 - from, high - from, low - 1 - to, high - to };
            })
            .Distinct().OrderBy(Math.Abs).ThenBy(shift => shift);
        foreach (var shift in shifts)
        {
            var (start, end) = (from + shift, to + shift);
            if (Math.Min(start, end) < span.Low || Math.Max(start, end) > span.High || Holding(start, end) is not null ||
                (parts is { } seen && StartOnContent(seen, box, across, at, start, end) != (start, end)) || over?.Invoke(start) == true)
            {
                continue;
            }
            held?.Add($"a slow drag was moved {Math.Abs(shift)} pixels along the container, so it did not start and end on " +
                $"{AndroidInteractionExploration.Named(first)}");
            return (start, end);
        }
        held?.Add($"no slow drag was sent where it would have started and ended on {AndroidInteractionExploration.Named(first)} " +
            "and could not be moved off it");
        return null;
    }

    /// <summary>
    /// The span along the drag's axis its points may use: the container's, less the screen's edges where Android's system
    /// gestures start; null when that leaves less than the shortest drag.
    /// </summary>
    private static (int Low, int High)? Clear(AndroidTouchTiming touch, AndroidLivePreviewFrame frame, bool across, AndroidNodeBounds box)
    {
        var (low, high) = across ? (Math.Max(box.Left, touch.Side), Math.Min(box.Right - 1, frame.Width - touch.Side)) :
            (Math.Max(box.Top, touch.End), Math.Min(box.Bottom - 1, frame.Height - touch.End));
        return high - low >= touch.Shortest ? (low, high) : null;
    }

    /// <summary>The drag moved whole inside the span, keeping its way, and shortened only where the span is shorter than it.</summary>
    internal static (int From, int To) Inside(int from, int to, (int Low, int High) span)
    {
        var (near, far) = (Math.Min(from, to), Math.Max(from, to));
        var shift = near < span.Low ? span.Low - near : far > span.High ? span.High - far : 0;
        (near, far) = (Math.Max(span.Low, near + shift), Math.Min(span.High, far + shift));
        return from <= to ? (near, far) : (far, near);
    }

    /// <summary>
    /// The nodes a touch at the point is offered to first, from the window's root down: at each level the child Android
    /// reports as visible that holds the point and is drawn last, since Android offers a touch to a parent's children
    /// from the one drawn last, over the others. Whether a node takes the touch is not known from the tree, so the
    /// first offered is taken as the one that may.
    /// </summary>
    internal static IReadOnlySet<int> TouchedFirst(IReadOnlyList<AndroidTreeNode> nodes, int x, int y)
    {
        var chain = new HashSet<int>();
        var known = nodes.Select(node => node.Index).ToHashSet();
        var children = nodes.ToLookup(node => node.Parent is { } parent && known.Contains(parent) ? parent : -1);
        var parent = -1;
        while (children[parent].Where(node => node.VisibleToUser && Holds(node.Bounds, x, y))
            .OrderBy(node => node.DrawingOrder).ThenBy(node => node.Index).LastOrDefault() is { } top && chain.Add(top.Index))
        {
            parent = top.Index;
        }
        return chain;
    }

    private static bool Holds(AndroidNodeBounds bounds, int x, int y) =>
        bounds.Left <= x && x < bounds.Right && bounds.Top <= y && y < bounds.Bottom;

    /// <summary>
    /// For a drag that would start at the point: whether a start moved elsewhere would be on something drawn over what
    /// this start is on, so that a touch there goes to that first. What the start is on is the container's child that a
    /// touch there is offered first, or the container itself where none of its children is offered it, as where the
    /// start is already on something drawn over the container. A start moved off a control onto a card, bar or panel
    /// that the app draws over the container's content, in the container or outside it, would drag that and not the
    /// content: such a moved drag moved nothing. Null when the container is not found.
    /// </summary>
    internal static Func<int, int, bool>? CoveredFrom(IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode? container, int x, int y)
    {
        if (container is null)
        {
            return null;
        }
        var chain = TouchedFirst(nodes, x, y);
        var under = nodes.FirstOrDefault(node => node.Parent == container.Index && chain.Contains(node.Index)) ?? container;
        return (movedX, movedY) => Holds(under.Bounds, movedX, movedY) && !TouchedFirst(nodes, movedX, movedY).Contains(under.Index);
    }

    /// <summary>
    /// Where a drag along the line at <paramref name="at"/> across the container starts and ends, so that it starts on
    /// content that moves. A finger moves only what is under it: a container can hold views that its content moves over
    /// or past, as a map behind a panel that slides, and a drag that starts on one moves nothing. When the start is on an
    /// item that did not move whole with the last step that moved the content, as one it left where it was or one that
    /// changed size (see <see cref="AndroidScrollMovement.Parts"/>), and not on one that moved whole with it, it is moved
    /// along the line to the nearest place on an item that moved whole, an eighth of the container's length or half the item's
    /// length in from its ends, whichever is less, and the end goes with it, held a sixteenth of the length inside the
    /// container. Unchanged otherwise, when no item that moved crosses the line, or when holding the end inside the
    /// container would leave the drag no length its own way.
    /// </summary>
    internal static (int From, int To) StartOnContent((IReadOnlyList<AndroidNodeBounds> Moved, IReadOnlyList<AndroidNodeBounds> Stayed) parts,
        AndroidNodeBounds box, bool across, int at, int from, int to)
    {
        bool On(AndroidNodeBounds item, int along) => across ?
            item.Left <= along && along < item.Right && item.Top <= at && at < item.Bottom :
            item.Top <= along && along < item.Bottom && item.Left <= at && at < item.Right;
        if (!parts.Stayed.Any(item => On(item, from)) || parts.Moved.Any(item => On(item, from)))
        {
            return (from, to);
        }
        var (low, high) = across ? (box.Left, box.Right) : (box.Top, box.Bottom);
        var length = high - low;
        int? best = null;
        foreach (var item in parts.Moved)
        {
            var crosses = across ? item.Top <= at && at < item.Bottom : item.Left <= at && at < item.Right;
            var (start, end) = across ? (Math.Max(item.Left, low), Math.Min(item.Right, high)) : (Math.Max(item.Top, low), Math.Min(item.Bottom, high));
            if (!crosses || end - start < 2)
            {
                continue;
            }
            var inset = Math.Min(length / 8, (end - start) / 2);
            var place = Math.Clamp(from, start + inset, Math.Max(start + inset, end - 1 - inset));
            if (best is not { } kept || Math.Abs(place - from) < Math.Abs(kept - from))
            {
                best = place;
            }
        }
        if (best is not { } moved)
        {
            return (from, to);
        }
        var margin = length / 16;
        var ends = Math.Clamp(moved + (to - from), low + margin, high - margin);
        return Math.Sign(ends - moved) == Math.Sign(to - from) && ends != moved ? (moved, ends) : (from, to);
    }

    /// <summary>The container's area of the picture, or null when the picture cannot be aligned to the phone.</summary>
    private static AndroidLivePreviewFrame? Picture(AndroidInteractionSnapshot snapshot, AndroidScrollTarget target) =>
        snapshot.HasScreenCoordinates && snapshot.Frame is { } frame && Clip(target.Bounds, frame) is { } box ?
            AndroidInvestigationPictures.Pixels(frame, box) : null;

    /// <summary>
    /// Whether the container's area of <paramref name="snapshot"/>'s picture differs from that area of an earlier picture
    /// of the same screen; false when either cannot be cut out or compared.
    /// </summary>
    private static bool ContainerPictureChanged(AndroidLivePreviewFrame earlier, AndroidInteractionSnapshot snapshot, AndroidScrollTarget target) =>
        Clip(target.Bounds, earlier) is { } box && Changed(AndroidInvestigationPictures.Pixels(earlier, box), Picture(snapshot, target)) == true;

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

    /// <summary>A node left out of mapping in words: its class, its words where it has any, and its bounds.</summary>
    internal static string Named(AndroidTreeNode node)
    {
        var name = node.ClassName is { Length: > 0 } type ? type[(type.LastIndexOf('.') + 1)..] : "a node";
        var words = node.Text ?? node.ContentDescription;
        return $"{(node.ClassName is { Length: > 0 } ? $"the {name}" : name)}{(string.IsNullOrWhiteSpace(words) ? "" : $" \"{words}\"")} at {Box(node.Bounds)}";
    }

    /// <summary>Bounds in words, such as "(761, 1059) to (1080, 1118)".</summary>
    internal static string Box(AndroidNodeBounds box) => $"({box.Left}, {box.Top}) to ({box.Right}, {box.Bottom})";

    /// <summary>The main container in words, such as "the main scrolling container (ScrollView, view id page)".</summary>
    private static string Describe(AndroidScrollContainer main, IReadOnlyList<AndroidTreeNode> nodes)
    {
        var node = nodes.First(entry => entry.Index == main.Node);
        var kind = node.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "unnamed class";
        var id = node.ViewId is { Length: > 0 } view ? $", view id {view[(view.IndexOf('/') + 1)..]}" : "";
        return $"the main scrolling container ({kind}{id})";
    }
}
