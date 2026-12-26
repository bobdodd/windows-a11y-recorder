namespace Recorder.Contracts;

/// <summary>
/// The records of the explorer, which tests a phone app by sending it input: one for each input it sends, one for each
/// decision of where the phone is, and its notes. They put what the explorer did, and why, on the player's timeline as
/// "Explorer", apart from the tester's own markers (docs/architecture/android-screen-understanding-plan.md, the explorer
/// on the timeline).
///
/// The explorer's input reaches the phone through the companion app's injection or through ADB, not through the touch
/// screen, so the phone's own touch records do not hold it. A step is written as the input is sent, at the session time
/// the explorer began sending it, and holds the reply the explorer had for it.
///
/// Recordings made before this channel hold the explorer's notes as session markers whose note starts with "Recorder ".
/// They stay there; see <see cref="IsExplorerNote"/>.
/// </summary>
public static class AndroidExplorerRecords
{
    public const string Channel = "exploration.android";

    /// <summary>One input the explorer sent to the phone, with what it was for.</summary>
    public const string StepEventType = "explorer-step";

    /// <summary>One decision of where the phone is.</summary>
    public const string PlaceEventType = "explorer-place";

    /// <summary>One line the explorer wrote about its work, as it wrote it.</summary>
    public const string NoteEventType = "explorer-note";

    /// <summary>
    /// What came of one step, as the explorer judged it after the input: written once the work that sent it has read the
    /// phone again, and naming the step by its number.
    /// </summary>
    public const string OutcomeEventType = "explorer-outcome";

    /// <summary>The form of a rule that has only one: no rule has a second form yet.</summary>
    public const string OnlyForm = "only";

    /// <summary>The inputs a step can hold.</summary>
    public static IReadOnlyList<string> Inputs { get; } =
    [
        Tap, ExploreByTouch, SwipeNext, SwipePrevious, TabKey, ShiftTabKey, BackKey, Drag, AccessibilityAction,
        ReopenApp, RestartApp, TalkBackOn, TalkBackOff, RestoreModes
    ];

    /// <summary>A tap on the screen, as a finger would.</summary>
    public const string Tap = "tap";

    /// <summary>A touch held where TalkBack reads what is under it, as Explore by Touch does.</summary>
    public const string ExploreByTouch = "explore-by-touch";

    /// <summary>TalkBack's swipe to the next item.</summary>
    public const string SwipeNext = "swipe-next";

    /// <summary>TalkBack's swipe to the previous item.</summary>
    public const string SwipePrevious = "swipe-previous";

    public const string TabKey = "tab";

    public const string ShiftTabKey = "shift-tab";

    public const string BackKey = "back";

    /// <summary>A slow drag from one point to another, held still before lifting.</summary>
    public const string Drag = "drag";

    /// <summary>An accessibility action sent to one item, such as scroll forward or show on screen.</summary>
    public const string AccessibilityAction = "accessibility-action";

    /// <summary>Opening the app again from its launcher entry, or bringing its task to the front.</summary>
    public const string ReopenApp = "reopen-app";

    /// <summary>Closing the app fully, as Force stop does, and opening it again from its launcher entry.</summary>
    public const string RestartApp = "restart-app";

    public const string TalkBackOn = "talkback-on";

    public const string TalkBackOff = "talkback-off";

    /// <summary>Putting the phone's accessibility modes back as they were before the explorer changed them.</summary>
    public const string RestoreModes = "restore-modes";

    /// <summary>What the explorer was doing when it sent an input.</summary>
    public static IReadOnlyList<string> Activities { get; } =
    [
        TestingByDirectTouch, TestingByExploreByTouch, TestingBySwipe, TestingByTab, MappingScreen, Returning,
        FollowingRoute, FindingPlace, PuttingValueBack, CancellingPicker, PuttingContentBack, ScrollingToSegment, ClosingDialog,
        PreparingModes, ActivityNotKnown
    ];

    public const string TestingByDirectTouch = "testing-direct-touch";

    public const string TestingByExploreByTouch = "testing-explore-by-touch";

    public const string TestingBySwipe = "testing-swipe";

    public const string TestingByTab = "testing-tab";

    /// <summary>Scrolling a screen's lists to map what they hold.</summary>
    public const string MappingScreen = "mapping-screen";

    /// <summary>Going back to the screen under test after an input left it.</summary>
    public const string Returning = "returning";

    /// <summary>Following a known route to a screen not yet tested.</summary>
    public const string FollowingRoute = "following-route";

    /// <summary>Finding where the phone is when it is not where the explorer expected.</summary>
    public const string FindingPlace = "finding-place";

    /// <summary>Putting back a value a test changed, such as a switch.</summary>
    public const string PuttingValueBack = "putting-value-back";

    public const string CancellingPicker = "cancelling-picker";

    /// <summary>Putting a screen's content back to the state it was tested in, such as a list's position or a tab.</summary>
    public const string PuttingContentBack = "putting-content-back";

    /// <summary>Scrolling a list to the mapped segment that is tested next.</summary>
    public const string ScrollingToSegment = "scrolling-to-segment";

    public const string ClosingDialog = "closing-dialog";

    /// <summary>Turning TalkBack on or off, or restoring the modes, for the next pass.</summary>
    public const string PreparingModes = "preparing-modes";

    /// <summary>An input sent where no activity was set: a gap in the explorer's own records, listed in its report.</summary>
    public const string ActivityNotKnown = "activity-not-known";

    /// <summary>The replies a step can hold.</summary>
    public static IReadOnlyList<string> Replies { get; } = [Sent, Refused, Failed];

    /// <summary>The phone, or ADB, accepted the input.</summary>
    public const string Sent = "sent";

    /// <summary>The phone's app answered that it did not send the input.</summary>
    public const string Refused = "refused";

    /// <summary>No answer came, or sending failed; the input may or may not have reached the phone.</summary>
    public const string Failed = "failed";

    /// <summary>A place decision's verdicts: a known place, a new one, not decided, another app, or still loading.</summary>
    public static IReadOnlyList<string> Verdicts { get; } = ["known", "new", "undecided", "other-app", "loading"];

    private const string ExplorerNotePrefix = "Recorder ";

    /// <summary>
    /// Whether a session marker's note was written by the explorer, in a recording made before this channel: the explorer
    /// began each of its notes with "Recorder ". A tester's own marker can begin so too, so this is read from the note, not
    /// known.
    /// </summary>
    public static bool IsExplorerNote(string? note) =>
        note is not null && note.StartsWith(ExplorerNotePrefix, StringComparison.Ordinal);
}

/// <summary>One input the explorer sent to the phone.</summary>
/// <param name="Step">The input's number in the run, from 1.</param>
/// <param name="Input">One of <see cref="AndroidExplorerRecords.Inputs"/>.</param>
/// <param name="Activity">One of <see cref="AndroidExplorerRecords.Activities"/>.</param>
/// <param name="Evidence">True when the input is part of a test, whose result is reported; false when it is setup.</param>
/// <param name="Intent">What the input was for, in one sentence.</param>
/// <param name="Place">The place the explorer last decided the phone is on, by number and name, or null before any.</param>
/// <param name="Target">
/// The item the Android tree shows drawn on top at the input's point, by its label, as the input was sent, or null when none
/// is known. Read from the tree alone, so it is not what the input was meant to reach: see <paramref name="Planned"/>.
/// </param>
/// <param name="X">The point's horizontal position in screen pixels, or null for an input with no point.</param>
/// <param name="Y">The point's vertical position in screen pixels, or null for an input with no point.</param>
/// <param name="ToX">Where a drag ended, horizontally, or null.</param>
/// <param name="ToY">Where a drag ended, vertically, or null.</param>
/// <param name="Action">The accessibility action's name, or null for other inputs.</param>
/// <param name="Reply">One of <see cref="AndroidExplorerRecords.Replies"/>.</param>
/// <param name="Detail">What the phone or ADB answered, as it answered it, or null when it gave nothing beyond the reply.</param>
/// <param name="PhoneStartedNanoseconds">The phone's time the input started, in nanoseconds as its app reported it, or null.</param>
/// <param name="EndedAtNanoseconds">The session time the reply came.</param>
/// <param name="Rule">
/// The rule that placed the input, by its id in the rule register and its words, as "J4: a tab change is undone by tapping
/// the previous tab". Null in recordings made before decision records.
/// </param>
/// <param name="RuleForm">Which form of the rule placed it, "only" while no rule has a second; null in older recordings.</param>
/// <param name="Planned">What the input was meant to reach, and where that came from, or null for an input with no target.</param>
/// <param name="OnTopByReading">
/// What the model's reading of the latest placement shows on top at the input's point, in words, or null when the latest
/// placement has no reading or the input has no point. Model inference, and only as current as that placement.
/// </param>
/// <param name="Reading">The model reading the input's choice used, in words, or null when none was used.</param>
/// <param name="PictureMatch">The picture match the input's choice used, with its score, or null when none was used.</param>
/// <param name="TreeRefusal">Why the tree refused a point the choice considered, or null when none was refused.</param>
/// <param name="PutBack">For an input that puts content back, the layout it puts back to and the closest so far, or null.</param>
public sealed record AndroidExplorerStep(
    long Step,
    string Input,
    string Activity,
    bool Evidence,
    string Intent,
    string? Place,
    string? Target,
    int? X,
    int? Y,
    int? ToX,
    int? ToY,
    string? Action,
    string Reply,
    string? Detail,
    long? PhoneStartedNanoseconds,
    long EndedAtNanoseconds,
    string? Rule = null,
    string? RuleForm = null,
    AndroidExplorerPlanned? Planned = null,
    string? OnTopByReading = null,
    string? Reading = null,
    string? PictureMatch = null,
    string? TreeRefusal = null,
    AndroidExplorerPutBack? PutBack = null);

/// <summary>What an input was meant to reach.</summary>
/// <param name="Words">The target in words, as "\"Save\" (Button)" or "outside the panel".</param>
/// <param name="By">Where the target came from, as "the model's proposal matched in the tree" or "a saved route control".</param>
/// <param name="Left">The target's box, left edge in screen pixels, or null when the target has no box.</param>
/// <param name="Top">The box's top edge, or null.</param>
/// <param name="Right">The box's right edge, exclusive, or null.</param>
/// <param name="Bottom">The box's bottom edge, exclusive, or null.</param>
/// <param name="Node">The target's node in the tree as read when the input was placed, or null when it has none.</param>
public sealed record AndroidExplorerPlanned(string Words, string By, int? Left, int? Top, int? Right, int? Bottom, int? Node);

/// <summary>The layouts an input that puts content back is measured against.</summary>
/// <param name="Reference">The layout it puts back to, in words, as "the screen as first seen".</param>
/// <param name="Closest">The closest layout reached so far, in words, as "the start's items 300 pixels away".</param>
public sealed record AndroidExplorerPutBack(string Reference, string Closest);

/// <summary>What came of one step.</summary>
/// <param name="Step">The step's number, as its step record gives it.</param>
/// <param name="Outcome">What came of it, in words, as the explorer judged it.</param>
public sealed record AndroidExplorerOutcome(long Step, string Outcome);

/// <summary>One decision of where the phone is.</summary>
/// <param name="Place">The place by number and name, or null when the decision found a new place and did not learn it.</param>
/// <param name="Verdict">One of <see cref="AndroidExplorerRecords.Verdicts"/>.</param>
/// <param name="By">The channel that decided, as the placement host names it, such as "tree" or "model".</param>
/// <param name="Arrival">True when the phone arrived somewhere after an input; false for a check that it is still there.</param>
/// <param name="Reason">Why the explorer asked, in words.</param>
/// <param name="Detail">The decision in words, as the explorer's placement note gives it.</param>
public sealed record AndroidExplorerPlace(
    string? Place,
    string Verdict,
    string By,
    bool Arrival,
    string Reason,
    string Detail);

/// <summary>One line the explorer wrote about its work.</summary>
public sealed record AndroidExplorerNote(string Note);
