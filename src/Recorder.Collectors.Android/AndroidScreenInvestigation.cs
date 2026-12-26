using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Recorder.Contracts;
using NodeKey = Recorder.Collectors.Android.AndroidTalkBackExploration.NodeKey;

namespace Recorder.Collectors.Android;

public sealed record AndroidInvestigationCandidate(AndroidInteractionCandidate Item, bool SampleByTouch, bool Tap)
{
    public string? VisionLabel { get; init; }
    public string? DuplicateTapRestriction { get; init; }
    public int? ProposalIndex { get; init; }
    public AndroidNodeBounds? OriginalProposalBox { get; init; }
    public string? TapSkipReason { get; init; }
    /// <summary>On a panel drawn over another screen, the name of that screen when this target lies on it, behind the panel.</summary>
    public string? Behind { get; init; }

    /// <summary>
    /// The tester allowed a direct tap on this target although its label holds a risky word (Decision 2): a tap at a point
    /// whose every target is allowed is not skipped for a risky word.
    /// </summary>
    public bool RiskAllowed { get; init; }
}

public sealed record AndroidInvestigationInventory(IReadOnlyList<AndroidInvestigationCandidate> Candidates, string Coverage)
{
    public bool ProposalsOnly { get; init; }

    /// <summary>
    /// The picture the model's proposals were read from, when it is not the starting snapshot's, as when a screen is
    /// investigated again after an interruption with its first proposals.
    /// </summary>
    public AndroidLivePreviewFrame? ProposalFrame { get; init; }

    /// <summary>
    /// On a panel drawn over another screen in the same window, the panel's area. Focus stops outside it are on the
    /// screen behind, and are listed for review; targets outside it are not tapped, as they belong to that screen.
    /// </summary>
    public AndroidNodeBounds? Panel { get; init; }
}

public sealed record AndroidInvestigationFinding(AndroidInteractionCandidate Item,
    IReadOnlyList<string> ExploreByTouch, IReadOnlyList<string> Tab, IReadOnlyList<string> DirectTouch)
{
    public int? ProposalIndex { get; init; }
    public IReadOnlyList<string> Swipe { get; init; } = [];
    public AndroidInvestigationCrop? StartingLocation { get; init; }
    public IReadOnlyList<AndroidInvestigationTapPictures> TapPictures { get; init; } = [];
    public AndroidReachOutcome SwipeOutcome { get; init; }
    public AndroidReachOutcome ExploreOutcome { get; init; }
    public AndroidReachOutcome TabOutcome { get; init; }
    public AndroidTouchOutcome TouchOutcome { get; init; }
    /// <summary>Short reasons for outcomes other than reached or clicked, when the run recorded one.</summary>
    public string? SwipeReason { get; init; }
    public string? ExploreReason { get; init; }
    public string? TabReason { get; init; }
    public string? TouchReason { get; init; }
    /// <summary>
    /// Whether Android declared a touch action (click, long press, context click, checkable or editable)
    /// on any node at a point that was tapped for this target, read from the tree just before the tap.
    /// Null when no tap was sent.
    /// </summary>
    public bool? TouchDeclaredAtTap { get; init; }
    /// <summary>On a panel drawn over another screen, the name of that screen when this target lies on it, behind the panel.</summary>
    public string? Behind { get; init; }

    /// <summary>
    /// The risky word, as the label spells it, for which the direct tap of this target was skipped (H9); null when it was
    /// not skipped for one.
    /// </summary>
    public string? RiskWord { get; init; }

    /// <summary>The model's name for the target it proposed, when it gave one.</summary>
    public string? VisionLabel { get; init; }

    /// <summary>
    /// The target's name for a person: the model's name for it, with the tree's label after it when the tree gives the
    /// node other words of its own; the tree's label when the model gave none. A label the tree does not give in words,
    /// such as a view id or the stand-in for an unnamed item, is not a name (see
    /// <see cref="AndroidInteractionInventory.WordsOf"/>).
    /// </summary>
    public string Named => VisionLabel?.Trim() is not { Length: > 0 } vision ? Item.Label :
        AndroidInteractionInventory.WordsOf(Item) is { } words &&
            AndroidInteractionInventory.Normalized(words) != AndroidInteractionInventory.Normalized(vision)
            ? $"{vision} (Android label \"{words}\")" : vision;
}

/// <summary>What one focus method established for one target. Later values outrank earlier ones.</summary>
public enum AndroidReachOutcome
{
    NotRun,
    Skipped,
    NoTreeMatch,
    NotReached,
    Unclear,
    /// <summary>
    /// Reached only while Android reported the target's node as not visible on screen, as on a page of a pager that is
    /// off the screen: a user can reach it there but not see it, so it is not counted as reached.
    /// </summary>
    ReachedHidden,
    Reached
}

/// <summary>What one direct tap established for one target. Later values outrank earlier ones.</summary>
public enum AndroidTouchOutcome
{
    NotRun,
    Skipped,
    NoResponse,
    Unclear,
    PictureOnly,
    /// <summary>
    /// No Android click was matched and no picture change was counted, but the app showed a message, such as a toast,
    /// after the tap and before any other input: something responded, though Android did not tie it to a control.
    /// </summary>
    AppMessage,
    /// <summary>No Android click was matched, and the tap took the phone away from the screen under test.</summary>
    LeftScreen,
    /// <summary>
    /// The tap opened a picker, such as a date or time picker, in a window of its own, and the recorder cancelled it
    /// without choosing a value (stage 3a, change 9); the opening control's value is then checked.
    /// </summary>
    OpenedPicker,
    /// <summary>
    /// No Android click was matched, and the tap closed the in-window panel under test: none of the panel's items were
    /// in the tree read after the tap. Android sends the click event after the control's own action, so a control that
    /// its tap removes sends none.
    /// </summary>
    ClosedPanel,
    ClickElsewhere,
    Click
}

/// <summary>The input methods of a screen investigation, in the order they run.</summary>
[Flags]
public enum AndroidInvestigationPasses
{
    None = 0,
    ExploreByTouch = 1,
    Swipe = 2,
    Tab = 4,
    DirectTouch = 8,
    All = ExploreByTouch | Swipe | Tab | DirectTouch
}

public sealed record AndroidInvestigationReport(string Status, string Coverage, string TalkBack, string Tab, string DirectTouch,
    IReadOnlyList<AndroidInvestigationFinding> Findings, string? Restoration, long? Tree, ulong? Frame)
{
    public string Swipe { get; init; } = "Not run.";
    public string? MotionNotice { get; init; }
    /// <summary>
    /// Set when picture changes were left out of the screen-change check because each came just after TalkBack began
    /// speaking, as TalkBack's own speech output shown on screen does; null otherwise.
    /// </summary>
    public string? SpeechOutputNotice { get; init; }
    /// <summary>
    /// Set when picture changes were left out of the screen-change check because each came just after the recorder sent
    /// input and stopped soon after, as press feedback or a transition does; null otherwise.
    /// </summary>
    public string? InputResponseNotice { get; init; }
    public string? StillScrollNotice { get; init; }
    /// <summary>
    /// On a mapped screen, each input that scrolled its list, each return to the start, and passes ended past the mapped
    /// part of a list judged to keep loading more, in words.
    /// </summary>
    public IReadOnlyList<string> ListScrolling { get; init; } = [];
    /// <summary>
    /// On a mapped screen, each input after which Android's scroll events showed the list moving on past one page, or
    /// the other way from the input, in words, for manual review.
    /// </summary>
    public IReadOnlyList<string> ListRanOn { get; init; } = [];
    /// <summary>
    /// Each value a direct tap changed, as a switch turned off, and what the recorder did to put it back, with the result
    /// read from the tree (stage 3a, rule 3). Restored is false for a value left changed, which needs manual review.
    /// </summary>
    public IReadOnlyList<AndroidValueReport> Values { get; init; } = [];
    /// <summary>
    /// On a mapped screen, the keys of the list items with words seen whole in trees that passed every scope check during
    /// testing, for recognising the screen later with its list left there.
    /// </summary>
    public IReadOnlySet<string> ListSeen { get; init; } = new HashSet<string>();
    /// <summary>On a mapped screen, the views of its list that testing scrolled to, for stitching with mapping's segments.</summary>
    internal IReadOnlyList<AndroidListView> ListViews { get; init; } = [];

    /// <summary>
    /// The swipe and Tab orders measured against the screen's visual order (WCAG 2.4.3, Focus Order), one per pass that
    /// reached at least one stop.
    /// </summary>
    public IReadOnlyList<AndroidFocusOrderResult> FocusOrders { get; init; } = [];
    /// <summary>On a mapped screen, each swipe and Tab stop, for tying stops to the targets of segments further down.</summary>
    internal IReadOnlyList<AndroidListStop> ListStops { get; init; } = [];
    /// <summary>On a mapped screen, where each matched target is, by its place in the model's list, for the same.</summary>
    internal IReadOnlyDictionary<int, AndroidListPlace> ListPlaces { get; init; } = new Dictionary<int, AndroidListPlace>();
    /// <summary>The swipe and Tab passes this visit ran to their own end.</summary>
    internal AndroidInvestigationPasses PassesCompleted { get; init; }

    /// <summary>
    /// When testing stopped because a container's content had moved within it, that container and the tree read when
    /// the investigation began, so the explorer can move the content back to where the screen was tested; null otherwise.
    /// </summary>
    internal AndroidLayoutMove? LayoutMoved { get; init; }
    public AndroidLivePreviewFrame? StartingPicture { get; init; }
    /// <summary>What the quiet watch saw change by itself before any input, followed through testing; null when not run.</summary>
    public AndroidQuietWatchReport? QuietWatch { get; init; }
    /// <summary>A window that came to the front with no activating input in flight, which ended testing of this screen.</summary>
    public AndroidWindowAppearance? Appeared { get; init; }
    /// <summary>
    /// On a screen investigated again from the start, the window that appeared without input and interrupted the first
    /// investigation; it is a change without input to review, but it did not end this investigation.
    /// </summary>
    public AndroidWindowAppearance? Interruption { get; init; }
    /// <summary>
    /// Swipe and Tab stops on nodes Android reported as not visible on screen, such as an off-screen page of a pager:
    /// reachable but not shown, for manual review.
    /// </summary>
    public IReadOnlyList<string> HiddenStops { get; init; } = [];
    /// <summary>
    /// Swipes after which TalkBack scrolled a container whose app reported no scroll event, and TalkBack's focus moved
    /// nowhere: the content moved and TalkBack read nothing new, in words, for review.
    /// </summary>
    public IReadOnlyList<string> UnfocusedScrolls { get; init; } = [];
    /// <summary>
    /// On a panel drawn over another screen, swipe, Explore by Touch and Tab stops on nodes outside the panel: the screen
    /// behind could still be reached while the panel was open, for manual review.
    /// </summary>
    public IReadOnlyList<string> BehindPanel { get; init; } = [];
    /// <summary>The methods that reached the screen behind the panel, in words, for the navigation section.</summary>
    public IReadOnlyList<string> BehindMethods { get; init; } = [];
    /// <summary>
    /// Whether Android hid the on-screen keyboard for the keyboard pass, and each time the on-screen keyboard opened during
    /// testing: the input after which Android listed its window, what the app's tree said it was for, and how it closed, in
    /// words.
    /// </summary>
    public IReadOnlyList<string> Keyboard { get; init; } = [];
    /// <summary>
    /// When a check that the screen was still under test stopped testing, and the stop did not come from outside the
    /// recorder's input (such as physical input), the methods that had not begun; None otherwise. The method that was
    /// running when testing stopped is not among them.
    /// </summary>
    public AndroidInvestigationPasses PassesLeft { get; init; }

    /// <summary>The methods this visit began, whether or not they finished.</summary>
    public AndroidInvestigationPasses PassesBegun { get; init; }
}

public sealed partial class AndroidInteractionExploration
{
    internal const string ExploreStart = "TYPE_TOUCH_EXPLORATION_GESTURE_START";
    internal const string ExploreEnd = "TYPE_TOUCH_EXPLORATION_GESTURE_END";
    internal const string HoverEnter = "TYPE_VIEW_HOVER_ENTER";
    internal const string InputFocus = "TYPE_VIEW_FOCUSED";
    /// <summary>The most successive swipe or Tab stops on content not shown on screen before the pass ends.</summary>
    internal const int HiddenRunLimit = 6;
    private int _investigating;
    private Func<AndroidTalkBackScope, AndroidInteractionPoint, AndroidInvestigationInput, CancellationToken,
        Task<CompanionNavigationReply>>? _investigationDispatch;
    private Func<bool, AndroidTalkBackScope, CancellationToken, Task<CompanionNavigationReply>>? _investigationSwipe;
    private Func<IAndroidInvestigationModes>? _investigationModes;
    private Func<bool> _investigationSupported = () => true;
    private Func<CancellationToken, Task> _modeSettle = token => Task.Delay(1200, token);
    private Func<CancellationToken, Task> _motionSettle = token => Task.Delay(1100, token);
    // The quiet watch (android-screen-understanding-plan.md, stage 1): 5 seconds on the phone, none in tests unless set.
    private TimeSpan _quietWatch;
    private Func<CancellationToken, Task> _watchWait = token => Task.Delay(250, token);
    // The wait before a direct tap for the app's last toast to go (see ToastGoneAsync).
    private Func<TimeSpan, CancellationToken, Task> _toastWait = Task.Delay;
    // The phone's Time to take action setting for messages, as last read: whether it was read, and its value.
    private Func<(bool Read, string? Value)>? _messageTimeout;
    // The project's longest toast wait before a direct tap, read at the start of each direct-touch pass; null for none.
    private Func<CancellationToken, Task<TimeSpan?>>? _toastWaitCap;
    private Func<IReadOnlyList<AndroidTalkBackFragment>>? _speech;
    // The latest actions TalkBack's log says it performed on views; null when TalkBack's log is not collected.
    private Func<IReadOnlyList<TalkBackNodeAction>>? _talkBackActions;
    // A tap, a return or a route that can open a window, from when it is sent until the check after it passes.
    private bool _activating;
    private long _lastInputAt;
    private string _pass = "the quiet watch";
    private readonly List<(long From, long? Until)> _talkBackOn = [];
    private readonly List<(long Time, string Target, int X, int Y)> _taps = [];
    // The control each direct tap was sent to, by the tap's phone time, so a slide show's step controls can be named.
    private readonly List<(long Time, AndroidNavigationControl Control)> _tapControls = [];
    // The last direct tap with the control it was sent to, and its words as the last action, so the explorer can tell that a
    // place reached after testing was reached by this tap: no other input was sent since while the last action is the same.
    private (string Action, AndroidNavigationControl Control)? _lastTap;
    // The last direct tap when a check of the screen's scope from the app itself stopped testing with that tap as the last
    // action; null when testing ended any other way.
    private (string Action, AndroidNavigationControl Control)? _tapBeforeStop;
    // Phone times of the recorder's own input, to tell picture changes in response to it from video or animation.
    private readonly List<long> _inputTimes = [];

    /// <summary>
    /// Phone times (ns), oldest first, at which TalkBack began speaking, from its recent speech log; null when TalkBack's
    /// speech is not collected. Used to tell TalkBack's own speech output shown on screen from other motion.
    /// </summary>
    private IReadOnlyList<long>? SpeechStarts() =>
        _speech?.Invoke().Select(fragment => fragment.PhoneMicroseconds * 1000).Order().ToArray();

    internal void ConfigureQuietWatch(TimeSpan length, Func<CancellationToken, Task>? wait = null,
        Func<IReadOnlyList<AndroidTalkBackFragment>>? speech = null)
    {
        _quietWatch = length;
        if (wait is not null)
        {
            _watchWait = wait;
        }
        _speech = speech ?? _speech;
    }

    internal void ConfigureTalkBackActions(Func<IReadOnlyList<TalkBackNodeAction>> actions) => _talkBackActions = actions;

    internal void ConfigureToastWait(Func<TimeSpan, CancellationToken, Task> wait) => _toastWait = wait;

    /// <summary>
    /// Where the phone's "Time to take action" setting for messages (secure/accessibility_non_interactive_ui_timeout_ms)
    /// is read: whether it has been read, and its value, null when it is not set. Android keeps a toast on screen for the
    /// longer of its own time and this setting, so the toast time is taken from it at the start of each direct-touch pass.
    /// </summary>
    public void ConfigureMessageTimeout(Func<(bool Read, string? Value)> read) => _messageTimeout = read;

    /// <summary>
    /// Where the project's longest toast wait is read, at the start of each direct-touch pass: the longest the recorder
    /// waits before a tap for the app's last toast to go, or null for no cap.
    /// </summary>
    public void ConfigureToastWaitCap(Func<CancellationToken, Task<TimeSpan?>> read) => _toastWaitCap = read;

    internal void ConfigureInvestigation(
        Func<AndroidTalkBackScope, AndroidInteractionPoint, AndroidInvestigationInput, CancellationToken, Task<CompanionNavigationReply>> dispatch,
        Func<IAndroidInvestigationModes> modes, Func<CancellationToken, Task> settleMode,
        Func<bool, AndroidTalkBackScope, CancellationToken, Task<CompanionNavigationReply>>? swipe = null,
        Func<CancellationToken, Task>? settleMotion = null)
    {
        _investigationDispatch = dispatch;
        _investigationModes = modes;
        VirtualPlacementWait();
        _modeSettle = settleMode;
        _investigationSwipe = swipe;
        if (settleMotion is not null)
        {
            _motionSettle = settleMotion;
        }
    }

    /// <summary>One recording-bound investigation of the viewport selected at invocation.</summary>
    public Task<AndroidInvestigationReport> InvestigateAsync(
        Func<AndroidInteractionSnapshot, CancellationToken, Task<AndroidInvestigationInventory>> inventory,
        Func<string, bool> marker, IProgress<string>? progress, CancellationToken cancellation) =>
        InvestigateFromAsync(Capture(), inventory, marker, progress, cancellation);

    public Task<AndroidInvestigationReport> InvestigateProposalsAsync(AndroidInteractionSnapshot start,
        AndroidInvestigationInventory inventory, Func<string, bool> marker, IProgress<string>? progress, CancellationToken cancellation) =>
        InvestigateFromAsync(start, (_, _) => Task.FromResult(inventory), marker, progress, cancellation);

    /// <summary>Investigates one screen whose main container was mapped, as app exploration does.</summary>
    internal Task<AndroidInvestigationReport> InvestigateMappedAsync(AndroidInteractionSnapshot start, AndroidInvestigationInventory inventory,
        AndroidScreenMap map, Func<string, bool> marker, CancellationToken cancellation) =>
        InvestigateFromAsync(start, (_, _) => Task.FromResult(inventory), marker, null, cancellation, list: AndroidTestedList.Of(map));

    /// <summary>
    /// Investigates one screen. App exploration passes a navigation host, which records each tap in the graph and
    /// decides how a tap that left the screen returns; a later visit to finish pending taps is touch only, so the
    /// Explore by Touch, swipe and Tab passes are not repeated.
    /// </summary>
    private async Task<AndroidInvestigationReport> InvestigateFromAsync(AndroidInteractionSnapshot? start,
        Func<AndroidInteractionSnapshot, CancellationToken, Task<AndroidInvestigationInventory>> inventory,
        Func<string, bool> marker, IProgress<string>? progress, CancellationToken cancellation,
        AndroidInvestigationPasses passes = AndroidInvestigationPasses.All, IAndroidNavigationHost? host = null, InheritedWatch? inherited = null, AndroidTestedList? list = null)
    {
        if (Interlocked.Exchange(ref _investigating, 1) != 0)
        {
            return new("An investigation is already running.", "", "", "", "", [], null, null, null);
        }
        var token = cancellation;
        var modes = Recorded(_investigationModes?.Invoke());
        var tag = Guid.NewGuid().ToString("N")[..8];
        var began = false;
        var coverage = "";
        var talkBack = "Not run.";
        var swipe = "Not run.";
        var keyboard = "Not run.";
        var direct = "Not run.";
        bool swipeCompleted = false, tabCompleted = false;
        // The methods this visit runs, those begun so far, and those left when a check that the screen was still under
        // test stopped testing.
        var exploreRuns = passes.HasFlag(AndroidInvestigationPasses.ExploreByTouch);
        var swipeRuns = passes.HasFlag(AndroidInvestigationPasses.Swipe);
        var tabRuns = passes.HasFlag(AndroidInvestigationPasses.Tab);
        var touchRuns = passes.HasFlag(AndroidInvestigationPasses.DirectTouch);
        var begun = AndroidInvestigationPasses.None;
        var passesLeft = AndroidInvestigationPasses.None;
        var status = "Investigation finished on the selected viewport.";
        _lastAction = null;
        _activating = false;
        _lastInputAt = 0;
        _pass = "the quiet watch";
        _talkBackOn.Clear();
        _taps.Clear();
        _tapControls.Clear();
        _lastTap = null;
        _tapBeforeStop = null;
        _values.Clear();
        _inputTimes.Clear();
        _preview.StopSlides();
        var held = new HashSet<int>();
        var pauseChecked = new HashSet<int>();
        var away = false;
        AndroidWindowAppearance? appeared = null;
        AndroidLayoutMove? layoutMoved = null;
        string? restoration = null;
        var modeTouched = false;
        var modelProposalsOnly = false;
        InvestigationViewport? guardedViewport = null;
        var rows = new List<Finding>();
        var hidden = new List<string>();
        var lastCount = Stopwatch.GetTimestamp();
        bool CountDue()
        {
            if (progress is null || Stopwatch.GetElapsedTime(lastCount) < TimeSpan.FromSeconds(4))
            {
                return false;
            }
            lastCount = Stopwatch.GetTimestamp();
            return true;
        }

        try
        {
            if (start?.App.Items is not { } original)
            {
                return new("No live app viewport was available.", "", talkBack, keyboard, direct, [], null, null, null);
            }
            began = marker($"Recorder screen investigation {tag}: started; window {start.App.Window.Id}, " +
                $"tree {original.SnapshotIndex}, frame {start.Frame?.Sequence}.");
            if (!began)
            {
                return new("The recording no longer accepts markers. No input was sent.", "", talkBack, keyboard, direct, [],
                    null, original.SnapshotIndex, start.Frame?.Sequence);
            }
            var found = await inventory(start, token).ConfigureAwait(false);
            modelProposalsOnly = found.ProposalsOnly;
            rows.AddRange(found.Candidates.Select(candidate => new Finding(candidate)));
            coverage = found.Coverage;
            token.ThrowIfCancellationRequested();
            if (rows.Count == 0)
            {
                throw new InvestigationStop("No model proposals were available for input testing. No input was sent.");
            }
            if (modes is null || _investigationDispatch is null)
            {
                throw new InvestigationStop("Input controls were unavailable. Only the inventory was produced.");
            }
            if (!_investigationSupported())
            {
                throw new InvestigationStop("The protocol 12 recorder companion is not connected. Only the inventory was produced.");
            }
            if (!start.FeedsReady || start.Tree.Problem is not null || start.Tree.EarlierUpdateMissing ||
                original.Truncated || original.MissingChildren > 0)
            {
                throw new InvestigationStop("The starting app tree or input evidence feed was incomplete. No input was sent.");
            }

            BeginKeyboard(start, modes);
            BeginUnlistedWindows();
            var viewport = guardedViewport = new InvestigationViewport(start, original, modelProposalsOnly ? rows : null)
            {
                ProposalFrame = found.ProposalFrame is { } proposalFrame && (proposalFrame.Width, proposalFrame.Height) == (start.Frame?.Width, start.Frame?.Height) ?
                    proposalFrame : start.Frame,
                Panel = found.Panel,
                List = list,
                Stopping = token
            };
            if (inherited is not null)
            {
                Inherit(viewport, start, inherited);
            }
            else
            {
                await WatchAsync(viewport, start, progress, token).ConfigureAwait(false);
            }
            var verifiedStart = await VerifyAsync(viewport, start.Cursor, token, beforeInput: true).ConfigureAwait(false);
            var explorePoints = Points(rows.Where(row => row.Candidate.SampleByTouch))
                .OrderBy(entry => !entry.Row.Candidate.Tap).GroupBy(entry => Center(entry.Box))
                .Select(group => (Box: group.First().Box, Rows: group.Select(entry => entry.Row).Distinct().ToArray())).ToArray();
            var closeArea = viewport.Panel ?? start.App.Window.Bounds;
            var tapPoints = Points(rows.Where(row => row.Candidate.Tap && row.Candidate.Item.Enabled != false))
                // Leave known links and text-entry areas until after buttons;
                // navigation or the soft keyboard can invalidate other targets.
                // The place's close control comes last of all, as its tap ends
                // the visit by closing the place (register H).
                .OrderBy(entry => TapPriority(entry.Row.Candidate, start.App.Items?.Nodes, closeArea))
                .GroupBy(entry => Center(entry.Box)).Select(group =>
                    (Box: group.First().Box, Rows: group.Select(entry => entry.Row).Distinct().ToArray())).ToArray();
            var clickCountLabel = modelProposalsOnly ? "clicks at sampled points" : "matched clicks";

            token.ThrowIfCancellationRequested();
            viewport.EndActivityObservation(verifiedStart);
            modeTouched = true;
            string? mode = null;
            var phase = verifiedStart;
            if (!exploreRuns && !swipeRuns)
            {
                talkBack = swipe = NotThisVisit;
            }
            else
            {
                progress?.Report($"Testing TalkBack Explore by Touch at {explorePoints.Length} points. Leave the phone untouched.");
                _lastAction = "the switch to TalkBack on";
                _pass = "the switch to TalkBack on";
                Sending();
                mode = await modes.SetTalkBackAsync(true, Preparing(), token).ConfigureAwait(false);
                Sent();
                if (mode is null)
                {
                    _talkBackOn.Add((PhoneNow(), null));
                }
                await _modeSettle(token).ConfigureAwait(false);
                phase = await VerifyAsync(viewport, verifiedStart.Cursor, token, beforeMode: verifiedStart).ConfigureAwait(false);
                if (mode is not null)
                {
                    talkBack = "Unavailable. " + mode;
                    swipe = "Unavailable. " + mode;
                }
                else
                {
                    int sent = 0, observed = 0, reached = 0, skipped = 0, wholeWindow = 0;
                    var retriedMode = false;
                    talkBack = exploreRuns ? "Interrupted before a point was tested." : NotThisVisit;
                    _pass = ExplorePass;
                    begun |= exploreRuns ? AndroidInvestigationPasses.ExploreByTouch : AndroidInvestigationPasses.None;
                    // Recomputed after skips too, so trailing skipped points are not
                    // reported as still to be sampled.
                    string ExploreSummary() =>
                        $"{sent} point samples completed; {observed} corroborated as touch exploration; {reached} mapped focus observations." +
                        (wholeWindow > 0 ? $" At {wholeWindow} of them, Android reported the hover only on a view covering the whole app window, " +
                            "not on an item at the point, and no TalkBack accessibility focus event followed." : "") +
                        (skipped > 0 ? $" {skipped} points skipped; see the individual reasons below." : "") +
                        (sent + skipped < explorePoints.Length ? $" {explorePoints.Length - sent - skipped} planned points not yet sampled." : "");
                    foreach (var (planned, targets) in exploreRuns ? explorePoints : [])
                    {
                        if (CountDue())
                        {
                            progress?.Report($"TalkBack Explore by Touch: {sent} sampled, {skipped} skipped, {explorePoints.Length} planned.");
                        }
                        phase = await ListBackAsync(viewport, phase, "the next Explore by Touch point", token).ConfigureAwait(false);
                        // Where the point is on the screen as it is taken from now on (see the direct taps below), once any
                        // content put back before it has been taken as the layout.
                        var box = viewport.AsReturned(planned);
                        // Inside an area that moves by itself, the tree is read again while the area is still first.
                        if (!await FreshForInputAsync(viewport, box, token).ConfigureAwait(false))
                        {
                            foreach (var target in targets)
                            {
                                target.Explore.Add(StaleTreeNote);
                            }
                        }
                        var before = await VerifyAsync(viewport, phase.Cursor, token).ConfigureAwait(false);
                        var problem = ExplorePointProblem(viewport, before, box, targets, out var point);
                        if ((problem == InvestigationViewport.NotReverified || PictureAway(viewport, before, box, targets)) &&
                            await SlideBackAsync(viewport, before, box, targets, progress, token).ConfigureAwait(false) is
                                { Seconds: { } exploreWait } exploreBack)
                        {
                            if (exploreBack.Back)
                            {
                                foreach (var target in targets)
                                {
                                    target.Explore.Add(SlideBackNote(exploreWait, true));
                                }
                                before = await VerifyAsync(viewport, exploreBack.Current.Cursor, token).ConfigureAwait(false);
                                problem = ExplorePointProblem(viewport, before, box, targets, out point);
                            }
                            else
                            {
                                problem = $"{SlideBackNote(exploreWait, false)}, so {problem ?? OtherSlide}";
                            }
                        }
                        // A point judged from the tree is judged again on a fresh read before it is skipped.
                        if (TreeJudged(problem) && await RecheckTreeAsync(viewport, before, box, token).ConfigureAwait(false) is { } rechecked)
                        {
                            var judged = before.App.Items!.SnapshotIndex;
                            before = rechecked;
                            problem = ExplorePointProblem(viewport, before, box, targets, out point);
                            foreach (var target in targets)
                            {
                                target.Explore.Add(RecheckNote(judged, before.App.Items!.SnapshotIndex, !TreeJudged(problem)));
                            }
                        }
                        if (problem is not null)
                        {
                            skipped++;
                            NoteExplore(targets, $"Skipped: {problem}.", AndroidReachOutcome.Skipped, problem);
                            continue;
                        }
                        var touch = new AndroidInputDecision(AndroidExplorerRecords.TestingByExploreByTouch, null,
                            AndroidExplorerRules.ExploreByTouchPass, Planned(targets, box));
                        var reply = await SendAsync(before, point, AndroidInvestigationInput.Explore, touch, token).ConfigureAwait(false);
                        // Starting a service is asynchronous. Retry only a positive refusal
                        // that cannot have sent any input, and recheck the frozen scope.
                        if (sent == 0 && !retriedMode && reply.Status == "talkback-unavailable")
                        {
                            retriedMode = true;
                            await _modeSettle(token).ConfigureAwait(false);
                            before = await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
                            if (ExplorePointProblem(viewport, before, box, targets, out point) is { } retryProblem)
                            {
                                skipped++;
                                NoteExplore(targets, $"Skipped: {retryProblem}.", AndroidReachOutcome.Skipped, retryProblem);
                                continue;
                            }
                            reply = await SendAsync(before, point, AndroidInvestigationInput.Explore, touch.Aimed(Planned(targets, box)), token)
                                .ConfigureAwait(false);
                        }
                        if (reply.Status != "dispatched" || reply.Started <= 0)
                        {
                            var unavailable = InputProblem(reply.Status);
                            NoteExplore(targets, unavailable, AndroidReachOutcome.NotRun, unavailable.TrimEnd('.'));
                            talkBack = $"{sent} completed point samples; {reached} mapped focus observations. {unavailable}";
                            if (UnsafeReply(reply))
                            {
                                throw new InvestigationStop(unavailable);
                            }
                            break;
                        }
                        sent++;
                        var exploreFocusNote = viewport.FocusHighlightNote(before, box);
                        var exploreCounts = targets.Select(target => target.Explore.Count).ToArray();
                        _lastAction = $"Explore by Touch at ({point.X}, {point.Y})";
                        talkBack = $"{sent} completed point samples; {reached} mapped focus observations. Pass interrupted.";
                        // Inside an area that moves by itself, the touch's result is read as soon as a tree shows it: the area
                        // can move the focused item off the point before the usual settle time ends.
                        var touchedAt = point;
                        phase = viewport.MostlyMoving(box) ?
                            await QuickSettleAsync(viewport, before, (after, seen) => ExploreGesture(seen, reply.Started, before.App.Window.Id) &&
                                VerifiedFocus(after, before, seen, reply.Started, explore: true, compareLayer: !modelProposalsOnly) is { } quick &&
                                AndroidInteractionInventory.Contains(quick.Node.Bounds, new(touchedAt.X, touchedAt.Y, touchedAt.X + 1, touchedAt.Y + 1)),
                                token).ConfigureAwait(false) :
                            await SettledAsync(viewport, before, token).ConfigureAwait(false);
                        var events = Events(before);
                        var observedExplore = ExploreGesture(events, reply.Started, before.App.Window.Id);
                        if (observedExplore)
                        {
                            observed++;
                        }
                        var focus = observedExplore ? VerifiedFocus(phase, before, events, reply.Started, explore: true,
                            compareLayer: !modelProposalsOnly) : null;
                        if (focus is { } hit && AndroidInteractionInventory.Contains(hit.Node.Bounds,
                            new(point.X, point.Y, point.X + 1, point.Y + 1)))
                        {
                            viewport.NoteBehind("Explore by Touch", $"Explore by Touch at ({point.X}, {point.Y})", hit.Node, hit.Event, hit.Tree);
                            var heldBy = new HashSet<Finding>();
                            var matched = FocusTargets(rows, original, hit.Node, modelProposalsOnly, viewport, phase.App.Items!.Nodes, heldBy);
                            if (modelProposalsOnly)
                            {
                                matched = matched.Intersect(targets).ToArray();
                            }
                            if (matched.Count > 0)
                            {
                                reached++;
                                foreach (var target in matched)
                                {
                                    target.Explored(AndroidReachOutcome.Reached);
                                    target.Explore.Add(modelProposalsOnly
                                        ? $"Matched Android node reached at ({point.X}, {point.Y}); event {hit.Event}, tree {hit.Tree}." +
                                            HeldNote(heldBy.Contains(target), hit.Node)
                                        : $"Reached at ({point.X}, {point.Y}); event {hit.Event}, tree {hit.Tree}.");
                                }
                            }
                            var elsewhere = $"TalkBack focused {AndroidTalkBackExploration.ItemLabel(hit.Node)} at the point";
                            var detail = $"At ({point.X}, {point.Y}), TalkBack reached {AndroidTalkBackExploration.ItemLabel(hit.Node)} " +
                                $"(event {hit.Event}, tree {hit.Tree}); this proposal was not verified.";
                            foreach (var target in targets.Except(matched))
                            {
                                // Without a unique matched node, the focused item might be this target.
                                NoteExplore([target], detail, target.Candidate.Item.NodeIndex is null ?
                                    AndroidReachOutcome.Unclear : AndroidReachOutcome.NotReached, elsewhere);
                            }
                        }
                        else
                        {
                            var hover = observedExplore ? ExploreHover(events, reply.Started, before) : ExploreHoverKind.Other;
                            if (hover == ExploreHoverKind.WholeWindowOnly)
                            {
                                wholeWindow++;
                            }
                            NoteExplore(targets, !observedExplore ?
                                $"At ({point.X}, {point.Y}), Android completed the gesture; touch-exploration events were not verified." :
                                hover == ExploreHoverKind.WholeWindowOnly ?
                                $"At ({point.X}, {point.Y}), touch exploration was observed, but Android reported the hover only on a view covering the whole app window, " +
                                "not on an item at the point, and no TalkBack accessibility focus event followed." :
                                hover == ExploreHoverKind.NoFocusEvent ?
                                $"At ({point.X}, {point.Y}), touch exploration was observed, but no TalkBack accessibility focus event followed." :
                                $"At ({point.X}, {point.Y}), exploration was observed but no app item focus was verified.",
                                observedExplore ? AndroidReachOutcome.NotReached : AndroidReachOutcome.Unclear,
                                !observedExplore ? "touch-exploration events were not verified" :
                                hover == ExploreHoverKind.WholeWindowOnly ? "Android reported the hover only on a view covering the whole app window" :
                                "no TalkBack focus on an item at the point was verified");
                        }
                        foreach (var (target, count) in targets.Zip(exploreCounts))
                        {
                            if (exploreFocusNote.Length > 0 && target.Explore.Count > count)
                            {
                                target.Explore[^1] += exploreFocusNote;
                            }
                        }
                        talkBack = ExploreSummary();
                        if (focus is { } focused && SlideUnder(viewport, focused.Node.Bounds) is { } slideItem && held.Add(slideItem.Index))
                        {
                            // Keep TalkBack's focus on the slide show for longer than a slide, to see whether it moves on.
                            var hold = Math.Min((slideItem.Period ?? 4) + 1.5, 8);
                            progress?.Report($"Holding TalkBack's focus on moving content for {hold:0.#} seconds. Leave the phone untouched.");
                            await QuietAsync(viewport, phase.Cursor, hold, () => false, token).ConfigureAwait(false);
                        }
                    }
                    if (sent + skipped > 0)
                    {
                        talkBack = ExploreSummary();
                    }
                    if (exploreRuns && sent == 0 && skipped == explorePoints.Length)
                    {
                        talkBack = skipped == 0 ? "No exploration points were planned." :
                            $"All {skipped} exploration points were skipped; see the individual reasons below.";
                    }
                    if (!swipeRuns)
                    {
                        swipe = NotThisVisit;
                    }
                    else if (_investigationSwipe is not null)
                    {
                        _pass = SwipePass;
                        begun |= AndroidInvestigationPasses.Swipe;
                        // What TalkBack spoke during the pass, for check B: utterances after the latest one before it.
                        var spokenBefore = _speech?.Invoke() is { Count: > 0 } earlier ? earlier[^1] : null;
                        phase = await InvestigateSwipesAsync(viewport, phase, original, rows, modelProposalsOnly,
                            summary => swipe = summary, () => swipeCompleted = true, hidden, progress, token).ConfigureAwait(false);
                        if (_speech?.Invoke() is { } spokenAfter)
                        {
                            var from = spokenBefore is null ? 0 : spokenAfter.ToList().FindLastIndex(fragment => fragment == spokenBefore) + 1;
                            viewport.SwipeSpeechCut = spokenBefore is not null && from == 0 && spokenAfter.Count > 0;
                            viewport.SwipeSpeech = [.. spokenAfter.Skip(from).Select(fragment => fragment.Text)];
                        }
                        if (swipeCompleted && modelProposalsOnly)
                        {
                            string? again;
                            (phase, again) = await SwipeToShownAsync(viewport, phase, rows, progress, token).ConfigureAwait(false);
                            swipe += again is null ? "" : " " + again;
                        }
                        if (swipeCompleted && viewport.SwipesEndedInList)
                        {
                            string? after;
                            (phase, after) = await SwipeAfterListAsync(viewport, phase, rows, progress, token).ConfigureAwait(false);
                            swipe += after is null ? "" : " " + after;
                        }
                    }
                }
            }

            phase = await VerifyAsync(viewport, phase.Cursor, token).ConfigureAwait(false);
            progress?.Report(!tabRuns ? "Turning TalkBack off for direct taps." : "Testing keyboard Tab without TalkBack intercepting it.");
            token.ThrowIfCancellationRequested();
            _lastAction = !tabRuns ? "the switch to TalkBack off for direct taps" : "the switch to TalkBack off for keyboard testing";
            _pass = "the switch to TalkBack off";
            Sending();
            mode = await modes.SetTalkBackAsync(false, Preparing(), token).ConfigureAwait(false);
            Sent();
            if (mode is null && _talkBackOn.Count > 0 && _talkBackOn[^1].Until is null)
            {
                _talkBackOn[^1] = (_talkBackOn[^1].From, PhoneNow());
            }
            await _modeSettle(token).ConfigureAwait(false);
            phase = await VerifyAsync(viewport, phase.Cursor, token, beforeMode: phase).ConfigureAwait(false);
            // The return comes after the switch: with TalkBack's touch exploration off, the slow drag that moves the list
            // by the distance left can be used, where whole scroll steps would go past the start.
            phase = await ListBackAsync(viewport, phase, !tabRuns ? "direct taps" : "keyboard testing", token).ConfigureAwait(false);
            if (mode is not null)
            {
                keyboard = direct = "Unavailable. " + mode;
            }
            else
            {
                var seen = new HashSet<NodeKey>();
                int sent = 0, consecutiveUnverified = 0, hiddenTabs = 0, hiddenRun = 0, tabRecoveries = 0;
                var goneSince = new HashSet<NodeKey>();
                // The stops in the order first reached, the stop the latest key reached, and the stops Tab may reach
                // again without ending the pass after content that changes by itself took the focused item away.
                var tabOrder = new List<NodeKey>();
                var tabPassing = new HashSet<NodeKey>();
                var tabRecovered = new List<string>();
                // The recovery notes before the latest stop, so the first stop after one is marked as reached after it.
                var tabOrderRecovered = 0;
                (NodeKey Key, AndroidAccessibilityNode Node, int Step, bool Shown)? latest = null;
                // The screen as read just before Tab 1, and where Tab 1 started when that was partway into a list.
                AndroidInteractionSnapshot? beforeFirstTab = null;
                TabListStart? tabStart = null;
                bool TabReached(NodeKey stop)
                {
                    if (seen.Add(stop))
                    {
                        tabOrder.Add(stop);
                        tabPassing.Clear();
                        return true;
                    }
                    return tabPassing.Remove(stop);
                }
                string HiddenTabs() => (hiddenTabs == 0 ? "" : $" {hiddenTabs} of them {(hiddenTabs == 1 ? "was" : "were")} on content " +
                    "Android reported as not visible on screen; see Reached but not shown on screen.") +
                    string.Concat(tabRecovered.Select(note => " " + note));
                // Why the stop reached went, in words: only what was seen is said.
                string GoneWhy() => viewport.Scrolled ?
                    "The mapped list had scrolled during testing (observation from Android's scroll events), which can take the " +
                        "focused item off the screen." :
                    viewport.Watch is { Places.Count: > 0 } ?
                        "Content that changes by itself, seen by the quiet watch, can take the focused item away (observation from " +
                            "the watch)." :
                        "Why it went is not known: no scroll of the mapped list and no content that changes by itself were seen.";
                keyboard = !tabRuns ? NotThisVisit : "No Tab key sent.";
                _pass = TabPass;
                begun |= tabRuns ? AndroidInvestigationPasses.Tab : AndroidInvestigationPasses.None;
                if (tabRuns)
                {
                    await HideKeyboardAsync(token).ConfigureAwait(false);
                }
                for (var step = 1; tabRuns; step++)
                {
                    if (CountDue())
                    {
                        progress?.Report($"Keyboard Tab: {sent} keys sent, {seen.Count} stops verified.");
                    }
                    var before = await VerifyAsync(viewport, phase.Cursor, token).ConfigureAwait(false);
                    if (!TryPoint(before, before.App.Window.Bounds, out var point, checkOverlay: false))
                    {
                        keyboard = "The app window or display could not be verified for Tab.";
                        break;
                    }
                    var reply = await TabReadyAsync(before, point, token).ConfigureAwait(false);
                    if (sent == 0 && reply.Status == "direct-touch-unavailable")
                    {
                        await _modeSettle(token).ConfigureAwait(false);
                        before = await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
                        reply = await TabReadyAsync(before, point, token).ConfigureAwait(false);
                    }
                    if (reply.Status != "ready" || reply.Started <= 0)
                    {
                        var unavailable = InputProblem(reply.Status);
                        keyboard = $"{sent} Tab keys sent; {seen.Count} items verified. {unavailable}";
                        if (UnsafeReply(reply))
                        {
                            throw new InvestigationStop(unavailable);
                        }
                        break;
                    }
                    before = await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
                    beforeFirstTab ??= before;
                    token.ThrowIfCancellationRequested();
                    // Wait for a command already sent before restoring TalkBack.
                    // The mode implementation has its own short ADB timeout.
                    _lastAction = $"Tab {step}";
                    _lastWay = (_lastAction, 1);
                    var keyProblem = await modes.TabAsync(Decide(AndroidExplorerRecords.TestingByTab, AndroidExplorerRules.TabPass),
                        CancellationToken.None).ConfigureAwait(false);
                    Sent();
                    token.ThrowIfCancellationRequested();
                    if (keyProblem is { } problem)
                    {
                        throw new InvestigationStop(problem + " No further input was sent.");
                    }
                    sent++;
                    keyboard = $"{sent} Tab keys sent; {seen.Count} items verified. Pass interrupted.";
                    await _settle(token).ConfigureAwait(false);
                    phase = await VerifyAsync(viewport, before.Cursor, token).ConfigureAwait(false);
                    var events = Events(before);
                    // A list keeps input focus and moves its selection with Tab, so an item selected in the focused
                    // list is a stop of its own, reported as selection rather than input focus.
                    var stops = new List<(AndroidTreeNode Node, long Event, long Tree, bool Selection, FocusMatch Moved)>();
                    if (VerifiedFocus(phase, before, events, reply.Started, explore: false, compareLayer: !modelProposalsOnly) is { } hit)
                    {
                        stops.Add((hit.Node, hit.Event, hit.Tree, false, hit.Moved));
                    }
                    if (VerifiedSelection(phase, before, events, reply.Started, compareLayer: !modelProposalsOnly) is { } chosen)
                    {
                        stops.Add((chosen.Node, chosen.Event, chosen.Tree, true, FocusMatch.Exact));
                    }
                    if (stops.Count == 0 && HiddenFocus(phase, before, events, reply.Started, explore: false,
                        compareLayer: !modelProposalsOnly) is { } offScreen)
                    {
                        // Focus moved to content not shown on screen: a stop all the same, so the pass goes on past it.
                        var offKey = viewport.StopKey(offScreen.Node, phase.App.Items!.Nodes);
                        var fresh = !seen.Contains(offKey);
                        TabReached(offKey);
                        latest = (offKey, offScreen.Node, step, false);
                        CreditHidden(rows, original, modelProposalsOnly, viewport, offScreen, false, $"Tab {step}", phase.App.Items!.Nodes);
                        if (fresh)
                        {
                            hiddenTabs++;
                            hidden.Add(HiddenStop($"Tab {step}", offScreen.Node, offScreen.Event, offScreen.Tree));
                        }
                        consecutiveUnverified = 0;
                        if (++hiddenRun >= HiddenRunLimit)
                        {
                            keyboard = $"{sent} Tab keys sent; {seen.Count} items verified.{HiddenTabs()} {HiddenRunLimit} successive keys " +
                                "went to content not shown on screen, so the pass ended there.";
                            viewport.TabIncomplete = $"{HiddenRunLimit} successive keys went to content not shown on screen, so the pass ended there";
                            tabCompleted = true;
                            break;
                        }
                        keyboard = $"{sent} Tab keys sent; {seen.Count} items verified.{HiddenTabs()}";
                        continue;
                    }
                    hiddenRun = 0;
                    if (stops.Count == 0 && GoneFocus(phase, before, events, reply.Started) is { } gone)
                    {
                        // Input focus went to an item the tree read after the key no longer shows, as a button on a slide
                        // that moved on in between: not a verified stop, but the item the next key goes on from. Going to
                        // the same such item again with no new stop in between is no progress, so the pass ends there.
                        var goneKey = viewport.StopKey(gone.Node, phase.App.Items!.Nodes);
                        if (!goneSince.Add(goneKey))
                        {
                            keyboard = $"{sent} Tab keys sent; {seen.Count} items verified.{HiddenTabs()} Tab {step} moved input focus " +
                                $"to {AndroidTalkBackExploration.ItemLabel(gone.Node)} again, which was not shown, with no new stop " +
                                "since the last time, so the pass ended there.";
                            viewport.TabIncomplete = "a key moved input focus again to content that was not shown, with no new stop since, so " +
                                "the pass ended there";
                            tabCompleted = true;
                            break;
                        }
                        latest = (goneKey, gone.Node, step, true);
                        tabRecovered.Add($"Tab {step} moved input focus to {AndroidTalkBackExploration.ItemLabel(gone.Node)} " +
                            $"(event {gone.Event}), which was no longer shown in the tree read after it (observation from the event " +
                            $"and tree {phase.App.Items!.SnapshotIndex}), so it is not counted as a verified stop.");
                        consecutiveUnverified = 0;
                        keyboard = $"{sent} Tab keys sent; {seen.Count} items verified.{HiddenTabs()}";
                        continue;
                    }
                    if (stops.Count > 0)
                    {
                        foreach (var stop in stops)
                        {
                            viewport.NoteBehind("Tab", $"Tab {step}", stop.Node, stop.Event, stop.Tree);
                            viewport.NoteStop(AndroidInvestigationPasses.Tab, stop.Node, phase.App.Items!.Nodes, $"Tab {step}", stop.Event,
                                stop.Tree, shown: true);
                            viewport.NoteOrder(AndroidInvestigationPasses.Tab, stop.Node, phase.App.Items!.Nodes,
                                viewport.StopKey(stop.Node, phase.App.Items!.Nodes), forward: true,
                                recovered: tabRecovered.Count != tabOrderRecovered);
                            tabOrderRecovered = tabRecovered.Count;
                            var heldBy = new HashSet<Finding>();
                            foreach (var matched in FocusTargets(rows, original, stop.Node, modelProposalsOnly, viewport, phase.App.Items!.Nodes, heldBy))
                            {
                                matched.Tabbed();
                                matched.Tab.Add($"{(modelProposalsOnly ? "Matched Android node reached" : "Reached")} on Tab {step}; " +
                                    (stop.Selection ? $"selected in the list that had input focus (event {stop.Event}, tree {stop.Tree})."
                                        : $"input focus (event {stop.Event}, tree {stop.Tree}).{MovedNote(stop.Moved)}") +
                                    HeldNote(heldBy.Contains(matched), stop.Node));
                            }
                        }
                        var nodes = phase.App.Items!.Nodes;
                        if (step == 1 && beforeFirstTab is { } firstBefore)
                        {
                            // Only Tab 1 shows where the keys start: when it reached no verified stop, the start is not known.
                            var first = stops.FindIndex(stop => stop.Selection) is >= 0 and var chosenAt ? stops[chosenAt] : stops[0];
                            tabStart = TabStartInList(first.Node, first.Selection, first.Event, first.Tree, firstBefore, phase,
                                node => viewport.StopKey(node, nodes));
                        }
                        var keys = stops.Select(stop => viewport.StopKey(stop.Node, nodes)).ToArray();
                        var added = keys.Select(TabReached).ToArray();
                        if (added.Any(fresh => fresh))
                        {
                            goneSince.Clear();
                        }
                        if (!added.Any(fresh => fresh))
                        {
                            var beforeNodes = before.App.Items!.Nodes;
                            bool ShownBefore(NodeKey key) =>
                                beforeNodes.Any(node => node.VisibleToUser && viewport.StopKey(node, beforeNodes) == key);
                            if (latest is { Shown: true } went && !keys.Contains(went.Key) &&
                                viewport.LastScroll is { Action: { } scroller } scroll && scroller == _lastAction &&
                                !ShownBefore(keys[0]) && Earlier(stops[0].Node.Bounds, went.Node.Bounds) &&
                                !nodes.Any(node => node.VisibleToUser && viewport.StopKey(node, nodes) == went.Key))
                            {
                                // The key itself scrolled the mapped list to bring into view, before the place of the stop
                                // the key before reached, an earlier stop that was not shown: input focus went round the Tab
                                // order to a stop already reached, as Tab does from the order's end to its start. When focus
                                // is lost, as when a slide takes the focused item away, the next key goes to an item already
                                // shown, with no scroll; a key that scrolls on to a later item brings it in after.
                                keyboard = $"{sent} Tab keys sent; {seen.Count} items verified.{HiddenTabs()} After Tab {step}, input " +
                                    $"focus was on {AndroidTalkBackExploration.ItemLabel(stops[0].Node)}, a stop already reached, which was " +
                                    $"not shown before the key, and {AndroidTalkBackExploration.ItemLabel(went.Node)}, reached on Tab " +
                                    $"{went.Step}, was no longer shown: the key scrolled the mapped list back to the " +
                                    "earlier stop, which came into view above or to the left of the place the other had (observation from Android's scroll event " +
                                    $"{scroll.Event} and trees {before.App.Items.SnapshotIndex} and {stops[0].Tree}). The keys had gone round " +
                                    "the Tab order to a stop already reached, as Tab does from the order's end to its start, so the pass " +
                                    "ended there (inference). A previous stop was revisited.";
                                viewport.TabIncomplete = null;
                                tabCompleted = true;
                                break;
                            }
                            if (tabRecoveries < FocusRecoveryLimit && latest is { Shown: true } last &&
                                !keys.Contains(last.Key) &&
                                !nodes.Any(node => node.VisibleToUser && viewport.StopKey(node, nodes) == last.Key))
                            {
                                // The stop the key before reached is no longer shown, as when a slide that holds it moves
                                // on: Android put input focus back on an earlier item, which is not the end of the
                                // traversal. The keys go on from there.
                                tabRecoveries++;
                                var back = tabOrder.IndexOf(keys[0]);
                                tabPassing = back < 0 ? [] : tabOrder.Skip(back + 1).ToHashSet();
                                tabRecovered.Add($"After Tab {step}, input focus was on {AndroidTalkBackExploration.ItemLabel(stops[0].Node)}, " +
                                    $"a stop already reached, while {AndroidTalkBackExploration.ItemLabel(last.Node)}, reached on Tab {last.Step}, " +
                                    $"was no longer shown (observation from tree {stops[0].Tree}). {GoneWhy()} Android put input focus back " +
                                    "on an earlier item, so this was not taken as the end of the traversal and the Tab keys went on from " +
                                    "there (inference).");
                                latest = (keys[0], stops[0].Node, step, true);
                                consecutiveUnverified = 0;
                                keyboard = $"{sent} Tab keys sent; {seen.Count} items verified.{HiddenTabs()}";
                                continue;
                            }
                            keyboard = $"{sent} Tab keys sent; {seen.Count} items verified.{HiddenTabs()} A previous stop was revisited.";
                            viewport.TabIncomplete = null;
                            tabCompleted = true;
                            break;
                        }
                        latest = (keys[^1], stops[^1].Node, step, true);
                        consecutiveUnverified = 0;
                        if (viewport.PastMapped(stops[^1].Node, nodes) is { } past)
                        {
                            // Past the mapped part of a list judged to keep loading more, further keys would reach only more
                            // items of the kinds tested already, for as long as the list goes on; past it on a list whose
                            // content repeats, only items with the words tested already.
                            var reached = $"Tab {step} moved {(stops[^1].Selection ? "the list's selection" : "input focus")} to " +
                                $"{AndroidTalkBackExploration.StopLabel(stops[^1].Node, nodes)} (tree {stops[^1].Tree}), ";
                            keyboard = $"{sent} Tab keys sent; {seen.Count} items verified.{HiddenTabs()} " + (past.Place is { } at ?
                                reached + $"{AndroidPastMapped.Repeating(at, viewport.List!.Repeats!)} Further keys would reach only items with the words " +
                                    "mapped already, for as long as the list goes on, so the pass ended there, and anything after the list in " +
                                    "the Tab order was not reached by these keys (inference from the map and Android's item positions)." :
                                reached + "in an item of the mapped list that mapping never saw, on a list mapping judged to keep loading " +
                                    "more items of the same kinds. Further keys would reach only more items of the kinds mapped already, for as long " +
                                    "as the list goes on, so the pass ended there, and anything after the list in the Tab order was not reached by these keys (inference " +
                                    "from the map).");
                            viewport.TabEndedInList = true;
                            viewport.TabIncomplete = "the keys ended in a list that keeps loading items of the kinds already mapped, so " +
                                "anything after the list in the Tab order was not reached by the pass";
                            tabCompleted = true;
                            break;
                        }
                    }
                    else if (++consecutiveUnverified == 2)
                    {
                        keyboard = $"{sent} Tab keys sent; {seen.Count} items verified.{HiddenTabs()} Two successive keys did not " +
                            "establish a new input-focus or list-selection stop.";
                        viewport.TabIncomplete = "two successive keys did not reach a new stop, so the pass ended there";
                        tabCompleted = true;
                        break;
                    }
                    keyboard = $"{sent} Tab keys sent; {seen.Count} items verified.{HiddenTabs()}" ;
                }
                if (tabStart is not null)
                {
                    keyboard += " " + tabStart.Note(seen);
                }
                if (tabRuns && sent > 0 && tabOrder.Count > 1)
                {
                    string? again;
                    (phase, again) = await TabToShownAsync(viewport, phase, rows, original, tabOrder, modes, progress, token)
                        .ConfigureAwait(false);
                    keyboard += again is null ? "" : " " + again;
                }
                if (viewport.TabEndedInList)
                {
                    string? afterList;
                    (phase, afterList) = await TabAfterListAsync(viewport, phase, rows, original, tabOrder, modes, modelProposalsOnly,
                        progress, token).ConfigureAwait(false);
                    keyboard += afterList is null ? "" : " " + afterList;
                }
                if (await ShowKeyboardAsync(token).ConfigureAwait(false) is { } shownAgain)
                {
                    throw new InvestigationStop(shownAgain + " Remaining input was not sent, as a tap on a text field could not show the keyboard.");
                }
                phase = await ListBackAsync(viewport, phase, "direct touch", token).ConfigureAwait(false);

                progress?.Report($"Testing apparent controls with direct taps at {tapPoints.Length} points. The app can react.");
                int tapped = 0, clicks = 0, visual = 0, skipped = 0, returns = 0, backReturns = 0;
                // Taps sent after waiting for the app's last toast to go, from the events after this pass began.
                int toastWaits = 0, toastsCapped = 0, toastsHeld = 0;
                var toastsFrom = _signals.EventIndex;
                var toastsUnexplained = false;
                // How long an Android toast can stay on this phone, and the project's longest wait for one, for this pass.
                var toastTime = ReadToastTime();
                var toastCap = _toastWaitCap is null ? null : await _toastWaitCap(token).ConfigureAwait(false);
                static string Taps(int count) => count == 1 ? "1 tap" : $"{count} taps";
                string ToastWaits() =>
                    (toastWaits == 0 ? "" : $" Before {Taps(toastWaits)} the recorder waited, with no input, for the app's last " +
                        "toast to have time to go, as Android shows an app's toasts one at a time, so a toast the tap brought could " +
                        "be shown at once.") +
                    (toastsCapped == 0 || toastCap is not { } cap ? "" : $" Before {Taps(toastsCapped)} the app's last toast could " +
                        $"stay longer than the project's longest toast wait, {cap.TotalSeconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} s, " +
                        "set in the project's settings, so the recorder waited that long and then tapped; a toast after such a tap " +
                        "may have waited for the earlier one to go, and is not tied to the tap.") +
                    (toastWaits + toastsCapped + toastsHeld == 0 ? "" : " " + toastTime.Basis) +
                    (toastsUnexplained ? " The app showed more toasts than the taps sent, so it shows toasts without input, and " +
                        "the recorder did not wait for them after that (observation from the events)." : "");
                var resumesLater = false;
                string Returns(bool stopped)
                {
                    var left = returns + (stopped ? 1 : 0);
                    var taps = left == 1 ? "1 tap left the screen" : $"{left} taps left the screen";
                    var way = backReturns == 0 ? "the app was opened again from its launcher entry" :
                        backReturns == returns ? "Back was sent on the screen the tap opened" :
                        $"the recorder returned ({backReturns} by Back, {returns - backReturns} from the launcher entry)";
                    var later = tapped + skipped < tapPoints.Length ? host?.Closed is not null ?
                        "which cannot be brought back on request, so the remaining taps were not sent." :
                        "so the remaining taps continue on a later visit." : "and no planned taps were left.";
                    var went = host?.Closed is { } closed ? $"closed {closed}" : "went to a screen on the way here";
                    return left == 0 ? "" :
                        !stopped && left == 1 ? $" {taps}; {way} and the starting screen was confirmed." :
                        !stopped ? $" {taps}; each time {way} and the starting screen was confirmed." :
                        returns == 0 ? $" {taps}; " + (resumesLater ? $"it {went}, {later}" :
                            "the starting screen was not confirmed after it, so testing stopped.") :
                        $" {taps}; the starting screen was confirmed after the first {(returns == 1 ? "" : $"{returns} ")}" +
                            (resumesLater ? $"and the last {went}, {later}" :
                                "and not after the last, so testing stopped.");
                }
                string Direct(bool stopped = false) =>
                    $"{tapped} completed taps; {clicks} {clickCountLabel}; {visual} picture-only responses (no Android click)." +
                    (skipped > 0 ? $" {skipped} points skipped." : "") +
                    (tapped + skipped < tapPoints.Length ? $" {tapPoints.Length - tapped - skipped} planned points not tested." : "") +
                    ToastWaits() + Returns(stopped);
                direct = touchRuns ? "No direct-tap points were available." : NotThisVisit;
                _pass = TouchPass;
                begun |= touchRuns ? AndroidInvestigationPasses.DirectTouch : AndroidInvestigationPasses.None;
                foreach (var (planned, targets) in touchRuns ? tapPoints : [])
                {
                    if (CountDue())
                    {
                        progress?.Report($"Direct touch: {tapped} completed, {skipped} skipped, {tapPoints.Length} planned.");
                    }
                    var toastWaited = false;
                    var toastCapped = false;
                    if (!toastsUnexplained)
                    {
                        (toastWaited, toastCapped, toastsUnexplained) = await ToastGoneAsync(viewport.Start.PackageName, toastsFrom,
                            tapped, toastTime, toastCap, token).ConfigureAwait(false);
                    }
                    phase = await ListBackAsync(viewport, phase, "the next direct tap", token).ConfigureAwait(false);
                    // Where the point is on the screen as it came back from an earlier tap, or as content was put back
                    // before it, when that screen was taken as the layout from then on; the planned box still tells which
                    // rows and controls the point belongs to.
                    var box = viewport.AsReturned(planned);
                    // Inside an area that moves by itself, the tree is read again while the area is still first.
                    if (!await FreshForInputAsync(viewport, box, token).ConfigureAwait(false))
                    {
                        foreach (var target in targets)
                        {
                            target.Touch.Add(StaleTreeNote);
                        }
                    }
                    var before = await VerifyAsync(viewport, phase.Cursor, token, pictureBaseline: phase.Frame).ConfigureAwait(false);
                    var at = Center(box);
                    var plannedAt = Center(planned);
                    // Another target whose node the tree shows drawn under another item at the point does not get the tap,
                    // so its restrictions and words do not decide it. A target of this tap keeps its own.
                    var under = AndroidInteractionExploration.DrawnUnderAt(original.Nodes, plannedAt.X, plannedAt.Y);
                    var overlapping = rows.Where(row => (row.Candidate.OriginalProposalBox is { } originalBox
                        ? new[] { originalBox }
                        : row.Candidate.Item.Boxes).Any(bounds =>
                        plannedAt.X >= bounds.Left && plannedAt.X < bounds.Right && plannedAt.Y >= bounds.Top && plannedAt.Y < bounds.Bottom) &&
                        (targets.Contains(row) || !(row.Candidate.Item.NodeIndex is { } index && under.Contains(index))));
                    if (overlapping.Select(row => row.Candidate.DuplicateTapRestriction).FirstOrDefault(reason => reason is not null)
                        is { } restriction)
                    {
                        skipped++;
                        NoteTap(targets, $"Skipped: {restriction}.", AndroidTouchOutcome.Skipped, restriction);
                        continue;
                    }
                    if (overlapping.Any(row => row.Candidate.Item.Enabled == false))
                    {
                        skipped++;
                        NoteTap(targets, "Skipped: the location overlaps a disabled Android item.", AndroidTouchOutcome.Skipped, "the location overlaps a disabled Android item");
                        continue;
                    }
                    // A risky word stops the tap unless the tester allowed every target at the point (Decision 2).
                    var riskAllowed = targets.Length > 0 && targets.All(row => row.Candidate.RiskAllowed);
                    // The word is looked for first in the words a person sees, the tree's and then the model's, and only
                    // then in a label the tree gives as a view id, so the word reported is one the tester can find (L51).
                    if (!riskAllowed && overlapping.Select(row =>
                            (AndroidInteractionInventory.WordsOf(row.Candidate.Item) is { } words ? AndroidRiskyWords.Word(words) : null) ??
                            (row.Candidate.VisionLabel is { } label ? AndroidRiskyWords.Word(label) : null) ??
                            AndroidRiskyWords.Word(row.Candidate.Item.Label)).FirstOrDefault(word => word is not null)
                        is { } risky)
                    {
                        skipped++;
                        var why = $"label suggests a consequential action (the word \"{risky}\")";
                        NoteTap(targets, $"Skipped: {why}.", AndroidTouchOutcome.Skipped, why);
                        Array.ForEach(targets, row => row.RiskWord ??= risky);
                        continue;
                    }
                    if (modelProposalsOnly && TreeTapRestriction(before, at, riskAllowed) is { } treeRestriction)
                    {
                        skipped++;
                        NoteTap(targets, $"Skipped: {treeRestriction.Reason}.", AndroidTouchOutcome.Skipped, treeRestriction.Reason);
                        if (treeRestriction.Word is { } word)
                        {
                            Array.ForEach(targets, row => row.RiskWord ??= word);
                        }
                        continue;
                    }
                    string? TapProblem(AndroidInteractionSnapshot current, out AndroidInteractionPoint tapAt) =>
                        !TryPoint(current, box, out tapAt) ? TapOutside :
                        modelProposalsOnly ? viewport.PointProblem(current, box, targets) :
                        targets.All(row => row.Candidate.Item.NodeIndex is null || row.Candidate.Item.Role == "Inline link") &&
                        PixelsChanged(viewport.PictureBase, current.Frame!, box) ? "the picture at this point changed" : null;
                    var pointProblem = TapProblem(before, out var point);
                    if (pointProblem != TapOutside &&
                        (pointProblem == InvestigationViewport.NotReverified || modelProposalsOnly && PictureAway(viewport, before, box, targets)) &&
                        await SlideBackAsync(viewport, before, box, targets, progress, token).ConfigureAwait(false) is
                            { Seconds: { } tapWait } tapBack)
                    {
                        if (tapBack.Back)
                        {
                            foreach (var target in targets)
                            {
                                target.Touch.Add(SlideBackNote(tapWait, true));
                            }
                            before = await VerifyAsync(viewport, tapBack.Current.Cursor, token).ConfigureAwait(false);
                            pointProblem = !TryPoint(before, box, out point) ? TapOutside : viewport.PointProblem(before, box, targets);
                        }
                        else
                        {
                            pointProblem = $"{SlideBackNote(tapWait, false)}, so {pointProblem ?? OtherSlide}";
                        }
                    }
                    // A point judged from the tree is judged again on a fresh read before it is skipped.
                    if (TreeJudged(pointProblem) &&
                        await RecheckTreeAsync(viewport, before, box, token, phase.Frame).ConfigureAwait(false) is { } tapRechecked)
                    {
                        var judged = before.App.Items!.SnapshotIndex;
                        before = tapRechecked;
                        pointProblem = TapProblem(before, out point);
                        foreach (var target in targets)
                        {
                            target.Touch.Add(RecheckNote(judged, before.App.Items!.SnapshotIndex, !TreeJudged(pointProblem)));
                        }
                    }
                    // A tap on a map or other drawing surface acts on what is drawn, whatever was proposed there.
                    pointProblem ??= DrawnTapProblemRead(before, point);
                    if (pointProblem is not null)
                    {
                        skipped++;
                        NoteTap(targets, $"Skipped: {pointProblem}.", AndroidTouchOutcome.Skipped, pointProblem);
                        continue;
                    }
                    var beforeMotion = viewport.Motion;
                    var tap = new AndroidInputDecision(AndroidExplorerRecords.TestingByDirectTouch, null, AndroidExplorerRules.DirectTouchPass,
                        Planned(targets, box));
                    var reply = await SendAsync(before, point, AndroidInvestigationInput.Tap, tap, token).ConfigureAwait(false);
                    if (reply.Status != "dispatched" || reply.Started <= 0)
                    {
                        var unavailable = InputProblem(reply.Status);
                        NoteTap(targets, unavailable, AndroidTouchOutcome.NotRun, unavailable.TrimEnd('.'));
                        direct = $"{tapped} completed taps; {clicks} {clickCountLabel}; {visual} picture-only responses (no Android click). {unavailable}";
                        if (UnsafeReply(reply))
                        {
                            throw new InvestigationStop(unavailable);
                        }
                        break;
                    }
                    _lastAction = $"the direct tap at ({point.X}, {point.Y})";
                    _activating = true;
                    _taps.Add((reply.Started, TargetName(targets[0]), point.X, point.Y));
                    _tapControls.Add((reply.Started, ControlOf(targets[0], original, planned)));
                    _lastTap = (_lastAction, _tapControls[^1].Control);
                    tapped++;
                    toastWaits += toastWaited && !toastCapped ? 1 : 0;
                    toastsCapped += toastCapped ? 1 : 0;
                    direct = $"{tapped} completed taps; {clicks} {clickCountLabel}; {visual} picture-only responses (no Android click). Pass interrupted.";
                    await _settle(token).ConfigureAwait(false);
                    var events = Events(before);
                    var after = Capture();
                    var left = LeftScreen(before, after);
                    if (left is null && events.Any(entry => entry.EventTypeName == AndroidAccessibilityRecords.WindowStateChangedName &&
                        entry.PackageName != AndroidDeviceChecks.TalkBackPackage &&
                        (entry.PackageName != before.PackageName || entry.WindowId != before.App.Window.Id)))
                    {
                        // Another window began to open; a slow launch may not be in front yet.
                        await _motionSettle(token).ConfigureAwait(false);
                        left = LeftScreen(before, Capture());
                    }
                    var inWindow = false;
                    if (left is null && host is not null && after is not null)
                    {
                        var (changedWindow, hostNote, lateChange) = await InWindowChangeAsync(viewport, before, after, box, targets, original, host, token)
                            .ConfigureAwait(false);
                        if (hostNote is not null)
                        {
                            marker($"Recorder screen investigation {tag}: {hostNote}.");
                        }
                        if (changedWindow)
                        {
                            // The app stayed in its window but now shows other content there, as single-activity apps,
                            // in-window panels and tabs do: the screen under test has gone, so the return is checked as for another window.
                            left = lateChange ? InWindowLeft + ", seen only when the screen was read again once motion had settled" :
                                InWindowLeft;
                            inWindow = true;
                        }
                    }
                    var panelClosed = inWindow && viewport.Panel is { } shown && Capture() is { } now ? PanelClosed(before, now, shown) : null;
                    var afterMotion = modelProposalsOnly && after is not null ? viewport.MotionAt(_preview, after) : null;
                    var result = ClickOrPicture(before, after, events, reply.Started, box, point, modelProposalsOnly,
                        beforeMotion, afterMotion, viewport.WatchedAreas);
                    var toastEvent = ToastEventAfter(before, reply.Started);
                    var toastBefore = ToastShownBefore(toastEvent, toastTime);
                    var toast = ToastNote(toastEvent, toastBefore, toastTime);
                    toastsHeld += toastBefore is null ? 0 : 1;
                    clicks += result.ClickEvent.HasValue ? 1 : 0;
                    visual += result.AfterFrame.HasValue ? 1 : 0;
                    var focusNote = viewport.FocusHighlightNote(before, box);
                    var declared = TouchDeclaredAt(before, at);
                    // Each target's result as if the tap had stayed on the screen, and its touch result before this tap,
                    // for when the content shown after the tap matches the screen under test again.
                    var stays = new Dictionary<Finding, (AndroidTouchOutcome Outcome, string? Reason, (AndroidTouchOutcome, string?) Prior)>();
                    foreach (var target in targets)
                    {
                        target.TapDeclared(declared);
                        var (evidence, outcome) = modelProposalsOnly ? AttributeClick(result, events, original, target.Candidate,
                            before.App.Items, viewport) :
                            (result.Evidence, result.Outcome);
                        string? reason = null;
                        if (outcome == AndroidTouchOutcome.NoResponse && toastEvent is not null && toastBefore is null)
                        {
                            // The app's own message after this tap, with no other input between, is a response to it. One
                            // that may have waited behind an earlier toast is not.
                            outcome = AndroidTouchOutcome.AppMessage;
                            reason = AndroidQuietWatch.IsAndroidToast(toastEvent) ?
                                "a toast from the app followed the tap, but Android reported no click to tie it to a control" :
                                $"a message from the app, a notification event of class {toastEvent.ClassName}, followed the tap, " +
                                    "but Android reported no click to tie it to a control";
                        }
                        stays[target] = (outcome, reason, target.TouchState);
                        if (panelClosed is not null && outcome is not (AndroidTouchOutcome.Click or AndroidTouchOutcome.ClickElsewhere))
                        {
                            (evidence, outcome, reason) = ($"No Android click event followed; {panelClosed}.", AndroidTouchOutcome.ClosedPanel,
                                panelClosed);
                        }
                        else if (left is not null && outcome is not (AndroidTouchOutcome.Click or AndroidTouchOutcome.ClickElsewhere))
                        {
                            // A click that was seen but not tied to this target keeps its evidence.
                            (evidence, outcome, reason) = (outcome == AndroidTouchOutcome.Unclear ? $"{evidence} After the tap {left}." :
                                $"No Android click was matched; after the tap {left}.", AndroidTouchOutcome.LeftScreen, left);
                        }
                        else if (left is not null)
                        {
                            evidence += $" After the tap {left}.";
                        }
                        target.Touch.Add($"At ({point.X}, {point.Y}): {evidence}{toast}{focusNote}");
                        target.Touched(outcome, reason);
                    }
                    // What came of the tap as judged once the screen was read after it; a return may add to it later.
                    Judged(tap, string.Join("; ", targets.Select(target => $"{TargetName(target)}: {target.Touch[^1]}")));
                    direct = Direct();
                    var control = host is null ? null : ControlOf(targets[0], original, planned);
                leave:
                    if (left is not null)
                    {
                        // The picture shows another screen from the tap until the return: none of it is this screen's slides.
                        _preview.PauseSlides(reply.Started);
                        viewport.Watch?.Left(reply.Started);
                        AndroidReopenResult way;
                        // Once the host has found where the tap went, a tap taken as closing its panel that opened another place,
                        // or one taken as leaving that closed the overlay under test, says what it did.
                        void Arrived()
                        {
                            if (host?.Arrival is not { } found)
                            {
                                return;
                            }
                            foreach (var target in targets)
                            {
                                if (target.TouchState.Outcome is not (AndroidTouchOutcome.ClosedPanel or AndroidTouchOutcome.LeftScreen) ||
                                    target.TouchState.Outcome == found.Outcome || !stays.TryGetValue(target, out var stay))
                                {
                                    continue;
                                }
                                target.Touch.Add(found.Outcome == AndroidTouchOutcome.ClosedPanel ?
                                    $"Then {found.Reason}, so the tap is counted as closing it, not as opening another screen." :
                                    $"Then {found.Reason}, so the tap is counted as opening it, not as only closing the panel it was on.");
                                target.TouchState = stay.Prior;
                                target.Touched(found.Outcome, found.Reason);
                            }
                        }
                        try
                        {
                            var rebases = viewport.Rebases;
                            (phase, way) = await ReturnAsync(viewport, modes, before, point, box, result.ClickEvent, tag, marker, progress, token,
                                host, control, inWindow, Arrived).ConfigureAwait(false);
                            if (viewport.Rebases > rebases)
                            {
                                foreach (var target in targets)
                                {
                                    target.Touch.Add(viewport.LayoutNotes[^1]);
                                }
                            }
                            var back = phase.Frame?.PhoneNanoseconds ?? PhoneNow();
                            viewport.Watch?.Returned(back);
                            _preview.ResumeSlides(back);
                        }
                        catch (InvestigationStop)
                        {
                            // The run status gives the reason; the target and the direct-touch line must not read as a confirmed return.
                            resumesLater = host?.ResumesLater == true;
                            var last = tapped + skipped >= tapPoints.Length;
                            foreach (var target in targets)
                            {
                                target.Touch.Add(resumesLater && host!.Closed is { } closed ? last ?
                                    $"This tap closed {closed} and was the last planned tap, " +
                                    "so testing of the dialog ended there with nothing left to send." :
                                    $"This tap closed {closed}. A dialog cannot be brought back " +
                                    "on request, so testing of the dialog ended here and the remaining taps were not sent." :
                                    resumesLater ? last ?
                                    "This tap went to a screen on the way here and was the last planned tap, so testing of this screen ended " +
                                    "there with nothing left to send." :
                                    "This tap went to a screen on the way here, which Back cannot return from, so testing of this screen " +
                                    "stopped here; the remaining taps continue on a later visit." :
                                    "The starting screen was not confirmed after this tap, so testing stopped here; the run status says why.");
                            }
                            direct = Direct(stopped: true);
                            if (resumesLater && last)
                            {
                                // Every planned input was sent: the screen's testing is finished, though the recorder is elsewhere.
                                away = true;
                                break;
                            }
                            throw;
                        }
                        foreach (var target in targets)
                        {
                            target.Touch.Add($"{way.Then}, and the starting screen was confirmed before testing continued.");
                            if (way.Same && stays.TryGetValue(target, out var stay))
                            {
                                // The screen under test was found again with what changes by itself left out: the tap stayed on it.
                                target.TouchState = stay.Prior;
                                target.Touched(stay.Outcome, stay.Reason);
                                target.Touch.Add("The tree after the tap matched the screen under test again, with what changes by itself " +
                                    "left out, so the tap is not counted as opening another screen (observation from the tree).");
                            }
                        }
                        // A tap whose content matched the screen again did not leave it, so it is not counted as a return.
                        returns += way.Same ? 0 : 1;
                        backReturns += way.ByBack ? 1 : 0;
                        direct = Direct();
                        if (way.Picker is { } picker)
                        {
                            // The tap opened a picker, which the host cancelled: no other screen was opened. A click Android
                            // reported on the control keeps its outcome; only "opened another screen" is replaced.
                            foreach (var target in targets.Where(target => target.TouchState.Outcome == AndroidTouchOutcome.LeftScreen))
                            {
                                target.TouchState = (AndroidTouchOutcome.OpenedPicker, $"it opened {picker}, which was cancelled");
                            }
                        }
                        // A value the tap changed is put back once the screen under test is confirmed.
                        phase = await PutBackAsync(viewport, before, phase, point, box, targets, way.Picker, tag, marker, token)
                            .ConfigureAwait(false);
                        continue;
                    }
                    var stayed = control is not null && result.Outcome is AndroidTouchOutcome.Click or AndroidTouchOutcome.PictureOnly;
                    var asksModel = host?.AsksModel == true;
                    if (stayed && !asksModel)
                    {
                        host!.Stayed(control!);
                    }
                    InvestigationStop? stoppedAfterTap = null;
                    try
                    {
                        phase = await VerifyAsync(viewport, before.Cursor, token, afterTap: true, expectedClick: result.ClickEvent,
                            pictureBaseline: before.Frame, tappedBox: box).ConfigureAwait(false);
                    }
                    catch (InvestigationStop stop) when (asksModel && control is not null && stop is ScopeStop { External: false })
                    {
                        stoppedAfterTap = stop;
                    }
                    if (stoppedAfterTap is not null && await LateLeftAsync(before, host!, token).ConfigureAwait(false) is { } late)
                    {
                        // The tap's response came after the first read, or only the model saw it as another place: the check
                        // that fired is the tap leaving, which is returned from as any other leave (stage 3a slice 14, fix 2).
                        marker($"Recorder screen investigation {tag}: a check stopped input just after the tap ({stoppedAfterTap.Message}), " +
                            $"but {late.Note}, so the tap is taken as leaving the screen.");
                        (left, inWindow) = (late.Left, late.InWindow);
                        foreach (var target in targets)
                        {
                            var stay = stays[target];
                            target.TouchState = stay.Prior;
                            if (stay.Outcome is AndroidTouchOutcome.Click or AndroidTouchOutcome.ClickElsewhere)
                            {
                                target.Touched(stay.Outcome, stay.Reason);
                                target.Touch.Add($"After the tap {left}, seen when the screen was read again.");
                            }
                            else
                            {
                                target.Touched(AndroidTouchOutcome.LeftScreen, left);
                                target.Touch.Add($"No Android click was matched; after the tap {left}, seen when the screen was read again.");
                            }
                        }
                        goto leave;
                    }
                    if (stayed && asksModel)
                    {
                        host!.Stayed(control!);
                    }
                    if (stoppedAfterTap is not null)
                    {
                        ExceptionDispatchInfo.Capture(stoppedAfterTap).Throw();
                    }
                    if (after is not null && result.AfterFrame.HasValue &&
                        !FrameChangedOutside(before.Frame!, after.Frame!, before.App.Window.Bounds, box, afterMotion, viewport.WatchedAreas) &&
                        AndroidInvestigationPictures.TapPair(before, after, box) is { } pictures)
                    {
                        foreach (var row in targets)
                        {
                            row.Pictures.Add(pictures);
                        }
                    }
                    // A child slide's pause controls belong to its show, which the parent screen's investigation checked.
                    if (inherited is null &&
                        targets.FirstOrDefault(row => PauseLabel(row.Candidate.VisionLabel ?? row.Candidate.Item.Label)) is { } pauseTarget &&
                        viewport.Watch is { } pauseWatch)
                    {
                        phase = await PauseCheckAsync(viewport, pauseWatch, pauseChecked, phase, original, pauseTarget, reply.Started, point, box,
                            progress, token).ConfigureAwait(false);
                    }
                    // A value the tap changed, as a switch turned off, is put back and checked before the next tap.
                    phase = await PutBackAsync(viewport, before, phase, point, box, targets, null, tag, marker, token).ConfigureAwait(false);
                }
                if (tapped == 0 && skipped > 0 && skipped == tapPoints.Length)
                {
                    direct = $"All {skipped} direct-tap points were skipped; see the individual reasons below.";
                }
                if (!away)
                {
                    phase = await ListBackAsync(viewport, phase, "the end of testing", token).ConfigureAwait(false);
                }
                if (!away && inherited is null && viewport.Watch is { } endWatch)
                {
                    await SlidesEndAsync(viewport, endWatch, phase, progress, token).ConfigureAwait(false);
                }
            }
        }
        catch (WindowAppearedStop exception)
        {
            Interrupted(exception.Appearance);
        }
        catch (InvestigationStop exception)
        {
            if (exception is ScopeStop scope && guardedViewport is { } stopped &&
                await WindowWithoutInputAsync(stopped, scope, token).ConfigureAwait(false) is { } found)
            {
                Interrupted(found.Appearance);
            }
            else
            {
                status = exception.Message + (_lastAction is { } last ? $" The last action before this stop was {last}." : "");
                _tapBeforeStop = exception is ScopeStop { External: false } && _lastTap is { } tap && tap.Action == _lastAction ? tap : null;
                // Content that testing followed and had not put back yet is moved back by the exploration, as for a stop it caused.
                if (((exception as ScopeStop)?.Moved ?? guardedViewport?.Followed) is { } moved &&
                    guardedViewport?.Start.App.Items?.Nodes is { } startNodes)
                {
                    layoutMoved = new(moved, startNodes);
                }
                passesLeft = exception is ScopeStop { External: false } ? passes & ~begun : AndroidInvestigationPasses.None;
                if (exception is ScopeStop { External: false } && guardedViewport is { } scrolled &&
                    await ListAfterStopAsync(scrolled, token).ConfigureAwait(false) is { } returned)
                {
                    status += " " + returned;
                }
            }
        }
        catch (OperationCanceledException)
        {
            status = "Investigation stopped manually" + (guardedViewport?.StoppedReturning is { } before ?
                $" while the recorder was scrolling the mapped list back to {guardedViewport.Home} before {before}, which is setup, not test " +
                    "evidence" : "") + ". The results below cover what was tested until then.";
        }
        catch (Exception ex) when (ex is IOException or CompanionUnavailableException or ObjectDisposedException)
        {
            status = "The phone evidence or command connection was interrupted. No further input was requested.";
        }
        finally
        {
            if (guardedViewport is not null)
            {
                // The screen's input has ended; the report below tells its stops apart whatever the tester does next.
                guardedViewport.Stopping = CancellationToken.None;
            }
            try
            {
                if (modes is not null && modeTouched)
                {
                    progress?.Report("Verifying restoration of the original TalkBack setting.");
                    restoration = await modes.RestoreAsync(Preparing(AndroidExplorerRules.ModesRestored, "testing is over")).ConfigureAwait(false) ??
                        (modelProposalsOnly ? "The original TalkBack setting was verified or no setting change was made." : null);
                }
                if (await ShowKeyboardAsync(CancellationToken.None).ConfigureAwait(false) is { } keyboardLeft)
                {
                    restoration = restoration is null ? keyboardLeft : restoration + " " + keyboardLeft;
                }
                if (began)
                {
                    // The result text may include live app names. Keep only stage summaries in recording markers.
                    marker($"Recorder screen investigation {tag}: ended. {status} Swipe: {swipe} Explore by Touch: {talkBack} " +
                        $"Keyboard: {keyboard} Direct touch: {direct}" + (restoration is null ? "" : " " + restoration));
                }
            }
            finally
            {
                _lastWatch = inherited is null ? guardedViewport?.Watch : null;
                Volatile.Write(ref _investigating, 0);
            }
        }
        void Interrupted(AndroidWindowAppearance window)
        {
            appeared = window;
            status = $"Testing was interrupted by a window that appeared without input: {window.Sentence} " +
                $"It came during {window.Pass}. No further input was sent on this screen.";
            const string interrupted = " Interrupted by a window that appeared without input; see the run status.";
            switch (window.Pass)
            {
                case ExplorePass:
                    talkBack += interrupted;
                    break;
                case SwipePass:
                    swipe += interrupted;
                    break;
                case TabPass:
                    keyboard += interrupted;
                    break;
                case TouchPass:
                    direct += interrupted;
                    break;
            }
        }
        var picture = !modelProposalsOnly && start is not null && AndroidInvestigationPictures.CanUse(start) ? start : null;
        var findings = rows.Select(row => row.Result(picture, swipeCompleted, tabCompleted)).ToArray();
        return new(status, coverage, talkBack, keyboard, direct, findings, restoration,
            start?.App.Items?.SnapshotIndex, picture?.Frame?.Sequence)
        {
            Swipe = swipe,
            ListScrolling = guardedViewport is null ? [] : guardedViewport.ListStillScrolls is { Count: > 0 } listStill ?
                [.. guardedViewport.ListNotes, ListStillNote(listStill), .. guardedViewport.LayoutNotes] :
                [.. guardedViewport.ListNotes, .. guardedViewport.LayoutNotes],
            ListRanOn = guardedViewport?.RanOn.ToArray() ?? [],
            Values = _values.ToArray(),
            ListSeen = guardedViewport?.ListSeen.ToHashSet() ?? [],
            ListViews = guardedViewport?.ListViews.ToArray() ?? [],
            ListStops = guardedViewport?.ListStops.ToArray() ?? [],
            FocusOrders = FocusOrders(guardedViewport),
            ListPlaces = guardedViewport is { List: not null } placing ? rows
                .Where(row => row.Candidate.ProposalIndex is not null && placing.PlaceOf(row) is not null)
                .GroupBy(row => row.Candidate.ProposalIndex!.Value)
                .ToDictionary(group => group.Key, group => placing.PlaceOf(group.First())!) :
                new Dictionary<int, AndroidListPlace>(),
            LayoutMoved = layoutMoved,
            PassesCompleted = (swipeCompleted ? AndroidInvestigationPasses.Swipe : AndroidInvestigationPasses.None) |
                (tabCompleted ? AndroidInvestigationPasses.Tab : AndroidInvestigationPasses.None),
            StillScrollNotice = guardedViewport?.StillScrolls is { Count: > 0 } still ?
                $"Android reported a list scrolling ({Events(still)}) with no scroll distance while the list showed all of its items, " +
                "and its items had not moved, so testing continued. This is inferred from the event and the tree; picture checks kept running." : null,
            MotionNotice = guardedViewport?.Picture is { MotionAllowed: true } moving ?
                $"Repeated visual motion, such as video or animation, was detected over about {moving.MotionPercent}% of the app window " +
                "and excluded from the screen-change check. It does not establish a response to input." : null,
            SpeechOutputNotice = guardedViewport?.Picture is { SpeechChangeAllowed: true } speaking ?
                $"Picture changes over about {speaking.SpeechPercent}% of the app window came each time within " +
                "0.6 s after TalkBack began speaking, as TalkBack's own " +
                "speech output shown on screen does, and were left out of the screen-change check. This is inferred from the times " +
                "of the picture changes and of TalkBack's speech log. They do not establish a response to input." : null,
            InputResponseNotice = guardedViewport?.Picture is { InputChangeAllowed: true } responding ?
                $"Picture changes over about {responding.InputPercent}% of the app window came each time within 1 s after the " +
                "recorder sent input and stopped within 1 s, as press feedback, a selection highlight or a screen or panel " +
                "transition does, and were left out of the screen-change check. This is inferred from the times of the picture " +
                "changes and of the recorder's input, so they are not taken as video or animation. They do not establish which " +
                "target responded." : null,
            StartingPicture = findings.Any(finding => finding.StartingLocation is not null) ? picture?.Frame : null,
            QuietWatch = inherited is not null ? InheritedReport(inherited) : guardedViewport?.Watch is { } watch ? WatchReport(watch, rows) : null,
            Appeared = appeared,
            HiddenStops = hidden.ToArray(),
            UnfocusedScrolls = guardedViewport?.UnfocusedScrolls.ToArray() ?? [],
            BehindPanel = guardedViewport?.Behind.ToArray() ?? [],
            BehindMethods = guardedViewport?.BehindMethods.ToArray() ?? [],
            Keyboard = _keyboardNotes.ToArray(),
            PassesLeft = passesLeft,
            PassesBegun = begun
        };
    }

    internal const string NotThisVisit = "Not run on this visit; see the first visit.";

    /// <summary>Investigation methods in words, in the order they run, such as "keyboard Tab and direct touch".</summary>
    internal static string PassWords(AndroidInvestigationPasses passes)
    {
        var words = new List<string>();
        if (passes.HasFlag(AndroidInvestigationPasses.ExploreByTouch))
        {
            words.Add("Explore by Touch");
        }
        if (passes.HasFlag(AndroidInvestigationPasses.Swipe))
        {
            words.Add("TalkBack swipes");
        }
        if (passes.HasFlag(AndroidInvestigationPasses.Tab))
        {
            words.Add("keyboard Tab");
        }
        if (passes.HasFlag(AndroidInvestigationPasses.DirectTouch))
        {
            words.Add("direct touch");
        }
        return words.Count <= 1 ? string.Concat(words) : string.Join(", ", words[..^1]) + " and " + words[^1];
    }

    internal const string InWindowLeft = "the app's window changed to show other content, another screen or a panel, in the same window";

    /// <summary>
    /// After a check of the screen's scope stopped input just after a tap, whether the tap left the screen: the phone is read
    /// again once motion has settled, and the tap left when another window or app is now in front, or when the host that
    /// asks the model does not find the screen under test in the app's window. Null when the screen is still the one under
    /// test, so the stop stands. Note says what was found, for the recording.
    /// </summary>
    private async Task<(string Left, bool InWindow, string Note)?> LateLeftAsync(AndroidInteractionSnapshot before,
        IAndroidNavigationHost host, CancellationToken token)
    {
        await _motionSettle(token).ConfigureAwait(false);
        if (Capture() is not { } now)
        {
            return null;
        }
        if (LeftScreen(before, now) is { } gone)
        {
            return (gone, false, $"when the screen was read again {gone}");
        }
        return await host.LeftAsync(now, token).ConfigureAwait(false) is { } found ? (InWindowLeft, true, found) : null;
    }

    /// <summary>
    /// Whether a tap that kept the app in its window changed the window's content enough to be another screen, a panel or
    /// a tab: the tree's shape changed outside the moving areas. Not when a tapped node declares that it expands or
    /// collapses content in place, nor when the tree only grew, keeping every node it had and adding more, as content
    /// that grows in place does unless the new nodes form a panel. When the shape is unchanged but the picture changed
    /// beyond the target, the tree is read again once the picture has had time to settle. The events Android sent since
    /// the tap say whether the app reported a window state change in its own window, a sign of a panel.
    /// With a host that asks the model where the phone is, those rules no longer have the last word when they take the tap
    /// as staying: a tap that changed the tree's shape, or the words shown outside the moving areas and the tapped box, is
    /// placed by the host, and has left when the host does not find the screen under test (stage 3a slice 14, fix 1). A
    /// list of one level replaced by the next keeps its rows' classes and view ids and only grows, so only the words show
    /// it. Note says what the host found, for the recording, when it was asked.
    /// </summary>
    private async Task<(bool Left, string? Note, bool Late)> InWindowChangeAsync(InvestigationViewport viewport, AndroidInteractionSnapshot before,
        AndroidInteractionSnapshot after, AndroidNodeBounds box, IReadOnlyList<Finding> targets, AndroidLiveTreeItems original,
        IAndroidNavigationHost? host, CancellationToken token)
    {
        var asksModel = host?.AsksModel == true;
        var controls = targets.Select(target => ControlOf(target, original, box)).ToArray();
        var discloses = controls.Any(control => AndroidInWindow.NodeOf(before, control) is { } node && AndroidInWindow.Discloses(node));
        if (discloses && !asksModel)
        {
            return (false, null, false);
        }
        bool Moved(AndroidInteractionSnapshot read) => AndroidInWindow.Changed(before, read, viewport.WatchedAreas) ||
            asksModel && AndroidInWindow.WordsChanged(before, read, viewport.WatchedAreas, box);
        var moved = Moved(after);
        string? late = null;
        if (!moved)
        {
            // An app can answer a tap after the first read, as a panel that opens with an animation does, before the
            // picture shows any change: the tree is read again once motion has settled, whether or not the picture changed.
            await _motionSettle(token).ConfigureAwait(false);
            var first = after.App.Items?.SnapshotIndex;
            if (Capture() is { } later)
            {
                (after, moved) = (later, Moved(later));
                late = moved ? $"tree {first}, read just after the tap, showed no change, but tree {later.App.Items?.SnapshotIndex}, " +
                    "read when the screen was read again once motion had settled, did (observation from the trees)" : null;
            }
        }
        if (!moved)
        {
            return (false, null, false);
        }
        var changed = AndroidInWindow.Changed(before, after, viewport.WatchedAreas);
        var stateChange = AndroidInWindow.StateChange(before, _signals.After(before.Cursor).Events.OfType<AndroidAccessibilityEvent>());
        if (!discloses && changed && (AndroidInWindow.Classify(before, after, controls[0], stateChange).Relation != AndroidScreenRelation.None ||
            !AndroidInWindow.Grew(before, after, viewport.WatchedAreas)))
        {
            return (true, late, late is not null);
        }
        if (!asksModel)
        {
            return (false, late, false);
        }
        var rule = discloses ? "the tapped control declares that it expands content in place" : changed ?
            "the tree only grew, keeping every node it had" : "the tree kept its shape and only the words shown changed";
        var found = await host!.LeftAsync(after, token).ConfigureAwait(false);
        rule += late is null ? "" : $"; {late}";
        return found is null ?
            (false, $"the tap changed the window's content, which the tree's rules take as staying on the screen ({rule}), and the " +
                "placement found the screen under test again", false) :
            (true, $"the tap changed the window's content, which the tree's rules take as staying on the screen ({rule}), but {found}",
                late is not null);
    }

    /// <summary>
    /// On a panel drawn in the app's window, states that a tap closed it: every item Android showed inside the panel
    /// before the tap, matched by class, view id, text and description, is missing from the tree read after it. Null when
    /// any of them is still there. The sentence gives the tree as the observation and the missing click as inference.
    /// When the tree holds the panel's own container, a node with the panel's bounds, its items are the nodes below it,
    /// so items of the screen behind whose middle lies under the panel are not taken for the panel's own.
    /// </summary>
    internal static string? PanelClosed(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after, AndroidNodeBounds panel)
    {
        static (string?, string?, string?, string?) Key(AndroidTreeNode node) =>
            (node.ClassName, node.ViewId, node.Text, node.ContentDescription);
        var nodes = before.App.Items?.Nodes ?? [];
        var window = before.App.Window.Bounds;
        var containers = nodes.Where(node => node.VisibleToUser &&
            (AndroidInteractionInventory.Intersection(node.Bounds, window) ?? node.Bounds) == panel).Select(node => node.Index).ToHashSet();
        var byIndex = nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        bool Below(AndroidTreeNode node)
        {
            var seen = new HashSet<int>();
            for (var parent = node.Parent; parent is { } at && seen.Add(at); parent = byIndex.TryGetValue(at, out var up) ? up.Parent : null)
            {
                if (containers.Contains(at))
                {
                    return true;
                }
            }
            return false;
        }
        var inside = nodes.Where(node => node.VisibleToUser && (containers.Count > 0 ? Below(node) :
            AndroidInWindow.Inside(node.Bounds, panel) && !AndroidInteractionInventory.Contains(node.Bounds, panel)) &&
            (node.Text is { Length: > 0 } || node.ContentDescription is { Length: > 0 } || node.Clickable)).Select(Key).ToHashSet();
        if (inside.Count == 0 || after.App.Items is not { } read || read.Nodes.Any(node => node.VisibleToUser && inside.Contains(Key(node))))
        {
            return null;
        }
        return $"the tap closed the panel it was on: none of the panel's {inside.Count} items were in the tree read after it " +
            $"(observation from tree {read.SnapshotIndex}). Android sends its click event after a control's own " +
            "action has run, so a control that its tap removes sends none (inference)";
    }

    /// <summary>
    /// States how a tap took the phone away from the screen under test, or null when the same app window is still active.
    /// The other app's package is named in the report only, never in recording markers.
    /// </summary>
    internal static string? LeftScreen(AndroidInteractionSnapshot before, AndroidInteractionSnapshot? after) =>
        after is null ? "no app window with a live Android tree was active" :
        after.PackageName != before.PackageName ? $"another app, {after.PackageName}, came to the front" :
        after.App.Window.Id != before.App.Window.Id || after.App.Window.DisplayId != before.App.Window.DisplayId ?
            "another window of this app came to the front" : null;

    /// <summary>
    /// After a tap left the screen under test, returns to it and continues only when the same window, structure and picture
    /// are confirmed. In app exploration the host returns: Back on a screen of the app the tap opened, Back on another app's
    /// screen that Android lists inside the app's own task, and the launcher entry otherwise. On its own, an investigation
    /// opens the app again from its launcher entry, as the apps display does, and Back is never used, because Back can end
    /// an app. The app is never force-stopped. Each step is written to the recording markers.
    /// </summary>
    private async ValueTask<(AndroidInteractionSnapshot Verified, AndroidReopenResult Way)> ReturnAsync(InvestigationViewport viewport,
        IAndroidExplorerInputs? modes, AndroidInteractionSnapshot before, AndroidInteractionPoint point, AndroidNodeBounds box,
        long? click, string tag, Func<string, bool> marker, IProgress<string>? progress, CancellationToken token,
        IAndroidNavigationHost? host = null, AndroidNavigationControl? control = null, bool inWindow = false, Action? arrived = null)
    {
        // The stop reason is also written to the ending marker, so it never names the app that came to the front.
        var tap = $"The direct tap at ({point.X}, {point.Y}) left the screen under test; the target's touch result says what came to the front.";
        _activating = true;
        if (modes is null)
        {
            throw new InvestigationStop(tap + " Opening the app again was unavailable. Remaining input was not sent.");
        }
        AndroidReopenResult reopened;
        if (host is not null && control is not null)
        {
            // App exploration: the host reads the new screen, records the edge, and sends Back or reopens the app.
            progress?.Report("A tap left the screen under test. Reading the screen it opened and returning.");
            marker($"Recorder screen investigation {tag}: a direct tap left the screen under test; returning to it.");
            _lastAction = $"returning after the direct tap at ({point.X}, {point.Y})";
            Sending();
            reopened = await host.ReturnAsync(modes, before, control, token).ConfigureAwait(false);
            Sent();
            arrived?.Invoke();
        }
        else
        {
            progress?.Report("A tap left the screen under test. Opening the app again from its launcher entry; Back is not used.");
            marker($"Recorder screen investigation {tag}: a direct tap left the screen under test; opening the app again from its launcher entry.");
            _lastAction = $"opening the app again after the direct tap at ({point.X}, {point.Y})";
            Sending();
            reopened = await modes.ReopenAsync(viewport.Start.PackageName, Decide(AndroidExplorerRecords.Returning,
                AndroidExplorerRules.ReturnByLauncher, $"to return after the direct tap at ({point.X}, {point.Y})"), token).ConfigureAwait(false);
            Sent();
        }
        if (reopened.Problem is { } problem)
        {
            marker($"Recorder screen investigation {tag}: " + (host is null ? "the app could not be opened again. " : "the screen under test was not returned to. ") + problem);
            throw new InvestigationStop($"{tap} {problem}" + (host?.Closed is not null ?
                " Testing of the dialog ended here; it cannot be brought back for any taps not yet sent." : host?.ResumesLater == true ?
                " Testing of this screen stopped here; any taps not yet sent continue on a later visit." : " Remaining input was not sent."));
        }
        marker($"Recorder screen investigation {tag}: {reopened.Way}. {reopened.Detail}");
        // Let the return finish and its frames leave the short motion history before anything is compared.
        await _modeSettle(token).ConfigureAwait(false);
        await _motionSettle(token).ConfigureAwait(false);
        var opened = $"{tap} The recorder {reopened.Way}. {reopened.Detail}";
        string? mismatch = null;
        AndroidInteractionSnapshot? current = null;
        // During exploration the placement host checks a return in the same window; the tree's shape is checked otherwise.
        // An overlay shares its window with the screen it is over, so after a tap that opened another window, coming back
        // to that window does not show which of the two is on screen, as when a drawer closed as its item opened a page:
        // the placement host checks that return too.
        var placed = (inWindow || host is { SharesWindowBelow: true }) && host is { Places: true };
        async Task CheckAsync()
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                current = Capture();
                mismatch = ReturnMismatch(viewport, current, reopened.ByBack, inWindow && !placed, host) ??
                    (current!.HasScreenCoordinates ? null : "no phone picture from after the app window's last change was received");
                if (mismatch is null && placed)
                {
                    mismatch = await host!.ReturnedAsync(viewport.Start, current!, token).ConfigureAwait(false);
                }
                if (mismatch is null || host?.ResumesLater == true)
                {
                    break;
                }
                await _motionSettle(token).ConfigureAwait(false);
            }
        }
        await CheckAsync().ConfigureAwait(false);
        if (mismatch is { } missed && reopened.Same && host is not null && control is not null && !host.ResumesLater)
        {
            // Where the tap arrived was placed on the screen under test, so nothing was sent, but the phone is somewhere
            // else now, as when a panel the tap opened showed only after the arrival was read: the tap's arrival is judged
            // again on the screen as it is now, and returned from as any other.
            marker($"Recorder screen investigation {tag}: where the tap arrived was placed on the screen under test, but the check " +
                $"that followed found that {missed}, so where the tap arrived is judged again.");
            Sending();
            var again = await host.ArrivedAgainAsync(modes, before, control, token).ConfigureAwait(false);
            Sent();
            arrived?.Invoke();
            if (again.Problem is { } againProblem)
            {
                marker($"Recorder screen investigation {tag}: the screen under test was not returned to. {againProblem}");
                throw new InvestigationStop($"{opened} The check that followed found that {missed}, so where the tap arrived was " +
                    $"judged again. {againProblem}" + (host.Closed is not null ?
                    " Testing of the dialog ended here; it cannot be brought back for any taps not yet sent." : host.ResumesLater ?
                    " Testing of this screen stopped here; any taps not yet sent continue on a later visit." : " Remaining input was not sent."));
            }
            if (!again.Same)
            {
                reopened = again with
                {
                    Then = $"Where the tap arrived was first placed on the screen under test, but the check that followed found " +
                        $"that {missed}, so it was judged again on the screen as it was then (inference from the placement). {again.Then}"
                };
                marker($"Recorder screen investigation {tag}: {reopened.Way}. {reopened.Detail}");
                await _modeSettle(token).ConfigureAwait(false);
                await _motionSettle(token).ConfigureAwait(false);
                opened = $"{tap} Where the tap arrived was first placed on the screen under test, but the check that followed found " +
                    $"that {missed}, so it was judged again. The recorder {reopened.Way}. {reopened.Detail}";
                placed = (inWindow || host.SharesWindowBelow) && host.Places;
                await CheckAsync().ConfigureAwait(false);
            }
        }
        while (mismatch is not null && host is not null && !host.ResumesLater && reopened.ByBack && current is not null)
        {
            // Back left the phone on the place it was sent on with only a state of it changed, such as the tab under a panel:
            // Back closed something inside that place, so it is sent again. This ends when a Back changes nothing new, the
            // phone reaches the screen under test, or it lands elsewhere.
            Sending();
            var again = await host.BackAgainAsync(modes, current, token).ConfigureAwait(false);
            Sent();
            if (again is null)
            {
                break;
            }
            if (again.Problem is { } againProblem)
            {
                marker($"Recorder screen investigation {tag}: the screen under test was not returned to. {againProblem}");
                throw new InvestigationStop($"{opened} The check that followed found that {mismatch}. {againProblem}" +
                    (host.ResumesLater ? " Testing of this screen stopped here; any taps not yet sent continue on a later visit." :
                        " Remaining input was not sent."));
            }
            marker($"Recorder screen investigation {tag}: {again.Way}. {again.Detail}");
            await _modeSettle(token).ConfigureAwait(false);
            await _motionSettle(token).ConfigureAwait(false);
            opened = $"{opened} The check that followed found that {mismatch}, so the recorder {again.Way}. {again.Detail}";
            reopened = reopened with { Then = $"{reopened.Then}. {again.Then}" };
            await CheckAsync().ConfigureAwait(false);
        }
        if (mismatch is not null && host is not null && !host.ResumesLater && reopened.ByBack && current is not null &&
            await host.ClosedUnderAsync(current, token).ConfigureAwait(false) is { } under)
        {
            // Back went to the screen the overlay under test is over, as the overlay closed when the tap opened the place.
            mismatch = under;
        }
        if (mismatch is not null)
        {
            marker($"Recorder screen investigation {tag}: the starting screen was not confirmed after the return.");
            throw new InvestigationStop($"{opened} The starting screen was not confirmed: {mismatch}." + (host?.Closed is not null ?
                " Testing of the dialog ended here; it cannot be brought back for any taps not yet sent." : host?.ResumesLater == true ?
                " Testing of this screen stopped here; any taps not yet sent continue on a later visit." : " Remaining input was not sent."));
        }
        viewport.Returned(current!);
        try
        {
            var verified = await VerifyAsync(viewport, _signals.After(before.Cursor).Cursor, token, afterTap: true,
                expectedClick: click, pictureBaseline: before.Frame, tappedBox: box).ConfigureAwait(false);
            marker($"Recorder screen investigation {tag}: the starting screen was confirmed after the return; testing continues.");
            // The return was confirmed, but the content of a container may have come back a little away from where the
            // layout checks last saw it, with no scroll event, as a page can settle a few pixels off when shown again.
            // The confirmation is the limit on how far: the screen as it came back is the layout from now on.
            if (viewport.Followed is null && viewport.LayoutMoved(verified.App.Items) is { } moved)
            {
                var action = $"the direct tap at ({point.X}, {point.Y})";
                var note = $"After the return from {action}, between {viewport.LayoutBase}, and tree " +
                    $"{verified.App.Items?.SnapshotIndex}, read when the return was confirmed, {moved.Words} (observation from the " +
                    "trees). The return was confirmed all the same, so later checks and inputs use the screen as it came back, " +
                    "with each planned point in that container moved with it.";
                viewport.Rebase(verified, moved, action, note);
                marker($"Recorder screen investigation {tag}: the screen as it came back is the layout from now on.");
            }
            host?.Confirmed();
            return (verified, reopened);
        }
        catch (InvestigationStop stop)
        {
            marker($"Recorder screen investigation {tag}: the starting screen was not confirmed after the return.");
            throw new InvestigationStop($"{opened} The starting screen was not confirmed: {stop.Message}");
        }
    }

    private static string? ReturnMismatch(InvestigationViewport viewport, AndroidInteractionSnapshot? current, bool byBack = false,
        bool inWindow = false, IAndroidNavigationHost? host = null)
    {
        var start = viewport.Start;
        if (current is null)
        {
            return "no app window with a live Android tree was active";
        }
        if (current.PackageName != start.PackageName)
        {
            return "another app was still in front";
        }
        var window = current.App.Window;
        if ((window.Id != start.App.Window.Id || window.DisplayId != start.App.Window.DisplayId) && byBack &&
            host is { BackSentOn: { } sentOn, BackWindow: { } sentIn } && sentIn == (window.Id, window.DisplayId))
        {
            return $"Back left {sentOn} shown: the window the tap opened, which Back was sent in, was still the app's active " +
                "window after Back (observation from the trees), so Back did not return to the starting screen";
        }
        if ((window.Id != start.App.Window.Id || window.DisplayId != start.App.Window.DisplayId) && byBack)
        {
            return "after Back the app was in a different window, such as another screen or a dialog of the app, " +
                "so Back did not return to the starting screen";
        }
        if (window.Id != start.App.Window.Id || window.DisplayId != start.App.Window.DisplayId)
        {
            return "the app came back in a different window, so it was not shown to be the same screen. " +
                "A tap that opens another screen inside the app leaves that screen on top of the app";
        }
        if (window.Bounds != start.App.Window.Bounds)
        {
            return "the app window had moved or resized";
        }
        if (viewport.ProposalsOnly && (window.ParentId != start.App.Window.ParentId || window.Title != start.App.Window.Title))
        {
            return "the app window's title or parent had changed";
        }
        // The tap changed the content of the same window, so the window alone does not show the return.
        return inWindow && AndroidInWindow.Changed(start, current, viewport.WatchedAreas) ?
            "the app's window still showed content whose Android tree differs in shape from the starting screen's, outside its " +
                "moving areas" : null;
    }

    private async ValueTask<AndroidInteractionSnapshot> VerifyAsync(InvestigationViewport viewport, long since, CancellationToken token,
        bool afterTap = false, long? expectedClick = null, AndroidInteractionSnapshot? beforeMode = null, bool beforeInput = false,
        AndroidLivePreviewFrame? pictureBaseline = null, AndroidNodeBounds? tappedBox = null)
    {
        // A tree read while the mapped list was scrolling can hold nodes whose children Android had not given yet. It is
        // read again once the motion settles, for as long as the list sent scroll events since the last read, and once
        // more on a fresh read after they stopped; then an incomplete tree stops testing as before.
        var moved = -1L;
        var asked = false;
        var fresh = false;
        bool Reread(AndroidLiveTreeItems? items)
        {
            if (viewport.ListMovedThrough(_signals.After(since).Events, items) is not { } latest)
            {
                return false;
            }
            if (latest > moved)
            {
                moved = latest;
                return true;
            }
            if (asked || _requestTrees is null)
            {
                return false;
            }
            (asked, fresh) = (true, true);
            return true;
        }
        // A scroll event of no distance from the mapped list, or from a view inside the container testing follows, is judged
        // on a tree read after it. When the latest
        // read is older, a fresh read is asked for once per event and waited for over the rounds a fresh read is given.
        var awaited = new Dictionary<long, int>();
        var watch = false;
        bool LaterTree(long index)
        {
            if (_requestTrees is null)
            {
                return false;
            }
            if (!awaited.TryGetValue(index, out var rounds))
            {
                awaited[index] = 0;
                (fresh, watch) = (true, true);
                return true;
            }
            if (rounds >= FreshTreeRounds)
            {
                return false;
            }
            awaited[index] = rounds + 1;
            watch = true;
            return true;
        }
        // One observation period for a suspected change. No input is sent while
        // waiting, and all independent scope and event checks run again.
        for (int attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            if (await CloseKeyboardAsync(since, token).ConfigureAwait(false))
            {
                // The keyboard closed; every check runs on the screen as it is now.
                attempt--;
                continue;
            }
            if (VerifyScope(viewport, since, afterTap, expectedClick, beforeMode, Reread, LaterTree) is not { } current)
            {
                if (fresh)
                {
                    fresh = false;
                    await _requestTrees!(token).ConfigureAwait(false);
                }
                if (watch)
                {
                    watch = false;
                    await _watchWait(token).ConfigureAwait(false);
                }
                else
                {
                    await _motionSettle(token).ConfigureAwait(false);
                }
                attempt--;
                continue;
            }
            var bounds = current.App.Window.Bounds;
            bool valid;
            if (viewport.Picture is { } reference)
            {
                var excluded = viewport.PictureExclusions(current, tappedBox);
                viewport.ObserveMotion(_preview, current);
                valid = reference.Check(viewport.Motion, bounds, tappedBox, excluded, RefreshWatch(viewport, current), SpeechStarts(),
                    InputTimes());
            }
            else
            {
                valid = !(beforeInput || beforeMode is not null || afterTap) ||
                    !FrameChangedOutside(pictureBaseline ?? viewport.PictureBase, current.Frame!, bounds, tappedBox);
            }
            var controlsRelocated = valid && viewport.ControlsRelocated(current.Frame!);
            if (valid && !controlsRelocated)
            {
                _activating = false;
                viewport.NoteUnlistedWindows();
                return current;
            }
            if (viewport.Picture is not null && attempt == 0)
            {
                await _motionSettle(token).ConfigureAwait(false);
                continue;
            }
            if (controlsRelocated)
            {
                throw new ScopeStop("Most tracked controls changed position in the Android tree, with matching picture changes at their original locations. Remaining input was not sent.",
                    false, _activating, since);
            }
            var where = viewport.Picture?.LastChange is { } change ?
                $" About {change.Percent}% of sampled app points changed outside detected motion, within ({change.Area.Left}, {change.Area.Top}) to " +
                $"({change.Area.Right}, {change.Area.Bottom}) in picture pixels." : "";
            // The tree can say what moved, where the picture only says that it changed: a container whose content moved, as
            // when TalkBack moves a container to bring an item into view, or a panel slides.
            if (viewport.Start.App.Items?.Nodes is { } startNodes && current.App.Items?.Nodes is { } nowNodes &&
                AndroidScrollMovement.Described(startNodes, nowNodes) is { } movedWords)
            {
                where += $" Between tree {viewport.Start.App.Items.SnapshotIndex}, read when the investigation began, and tree " +
                    $"{current.App.Items.SnapshotIndex}, {movedWords} (observation from the trees).";
            }
            if (beforeInput)
            {
                throw new ScopeStop("The app picture changed substantially during discovery." + where + " No input was sent.", false, _activating, since);
            }
            var reason = beforeMode is not null ? "The app picture changed substantially while switching TalkBack modes." :
                afterTap ? "The picture changed beyond the tapped target." : "The app picture changed substantially during input testing.";
            throw new ScopeStop(reason + where + " Remaining input was not sent.", false, _activating, since)
            {
                Moved = viewport.LayoutMoved(current.App.Items)
            };
        }
    }

    /// <summary>
    /// When <paramref name="moved"/> came during the swipe or Tab pass, and the item that pass's focus is on now, TalkBack's
    /// focus for swipes and input focus for Tab, is inside the container whose content moved, in words: the input, the
    /// item, how the content moved and what TalkBack's log says it asked the app to do. The app moved the content to show
    /// the focused item, as Android's views do when focus moves to a view that is not wholly on screen, so the move answered
    /// the input as it would for anyone. Null otherwise, as while the recorder scrolls the mapped list back, and for any
    /// other method, whose input is placed by where the screen showed each target when testing began.
    /// </summary>
    private string? FocusShown(InvestigationViewport viewport, AndroidInteractionSnapshot current, AndroidContentMove moved,
        IReadOnlyList<AndroidAccessibilityEvent> events)
    {
        if (_pass is not (SwipePass or TabPass) || viewport.Returning || _lastAction is not { } input ||
            current.App.Items?.Nodes is not { } nodes || AndroidScrollContainers.Locate(nodes, moved.Target, exactBounds: false) is not { } container)
        {
            return null;
        }
        var tab = _pass == TabPass;
        // The focus must have moved since the latest input: a focus left inside the container by an earlier method, as
        // Explore by Touch can leave TalkBack's focus, says nothing of why the content moved.
        if (events.LastOrDefault(entry => entry.EventTypeName == (tab ? InputFocus : AndroidTalkBackSignals.Focus)) is not { } focusEvent)
        {
            return null;
        }
        var byIndex = nodes.ToDictionary(node => node.Index);
        var focused = nodes.FirstOrDefault(node => node.VisibleToUser && node.Index != container.Index &&
            (tab ? node.Focused : node.AccessibilityFocused) && Inside(node));
        if (focused is null)
        {
            return null;
        }
        return $"{Capital(input)} moved {(tab ? "input focus" : "TalkBack's focus")} to {AndroidTalkBackExploration.ItemLabel(focused)} " +
            $"(event {focusEvent.Index}, tree {current.App.Items!.SnapshotIndex}), " +
            $"inside the container whose content then moved: {moved.Words}, and Android reported no scroll event from that container " +
            $"(observation from the trees and the events).{TalkBackMoves(viewport)} The app moved its content to show the item focus " +
            "moved to, as it would for anyone who moves focus there (inference from the focus and the trees), so the pass went on with " +
            "the content where the app put it, that container's area left out of the picture checks, until the recorder put the content " +
            "back before the next method.";

        bool Inside(AndroidTreeNode node)
        {
            for (int? at = node.Parent; at is { } index && byIndex.TryGetValue(index, out var parent); at = parent.Parent)
            {
                if (index == container.Index)
                {
                    return true;
                }
            }
            return false;
        }
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>
    /// The stop for content that moved within a container with no scroll event from it (see
    /// <see cref="InvestigationViewport.LayoutMoved"/>), in words: the trees that show it, and the actions TalkBack's log
    /// says it performed on views since the recorder's latest input, which can say why the layout changed.
    /// </summary>
    private string LayoutReport(InvestigationViewport viewport, AndroidInteractionSnapshot current, AndroidContentMove moved)
    {
        var text = $"The screen's layout changed with no scroll event: between {viewport.LayoutBase}, " +
            $"and tree {current.App.Items?.SnapshotIndex}, {moved.Words}, and Android reported no " +
            "scroll event from that container (observation from the trees and the events).";
        var actions = TalkBackMoves(viewport);
        return actions.Length == 0 ? text : text + actions + " TalkBack does this when its focus moves to a view that is not " +
            "wholly on screen, as it would for any user, so the layout change answered that input (inference from the order of " +
            "the log and the trees).";
    }

    /// <summary>The key a wait for TalkBack's focus after its own scroll is counted under, apart from any event's index.</summary>
    private const long TalkBackFocusKey = long.MinValue;

    /// <summary>
    /// True during a swipe pass when TalkBack's log shows that, since the recorder's latest input, TalkBack asked the app
    /// to scroll the container whose content moved, or bring it on screen, and the app accepted. TalkBack moves its focus
    /// only after such a scroll is done, so the focus event can come after the tree that shows the move.
    /// </summary>
    private bool AwaitsTalkBackFocus(InvestigationViewport viewport, AndroidContentMove moved) =>
        TalkBackMoved(viewport, moved, scrollOnly: false);

    /// <summary>
    /// As <see cref="AwaitsTalkBackFocus"/>; with <paramref name="scrollOnly"/>, only for a scroll action, the scroll TalkBack
    /// makes itself when a swipe reaches the last item shown of a container, after which it moves its focus on into the
    /// content brought on screen; bringing a view on screen is for a view TalkBack's focus is already moving to.
    /// </summary>
    private bool TalkBackMoved(InvestigationViewport viewport, AndroidContentMove moved, bool scrollOnly)
    {
        if (_pass is not SwipePass || viewport.Returning || _lastAction is null || _talkBackActions is null)
        {
            return false;
        }
        var since = _inputTimes.Count > 0 ? _inputTimes.Max() : viewport.Start.Frame?.PhoneNanoseconds ?? 0;
        return _talkBackActions().Any(action => action.Moves && action.Accepted && action.PhoneMicroseconds * 1000 >= since &&
            (!scrollOnly || action.Action.StartsWith("ACTION_SCROLL", StringComparison.Ordinal)) && SameView(action, moved.Target));

        static bool SameView(TalkBackNodeAction action, AndroidScrollTarget target) =>
            action.ViewId is { Length: > 0 } id && target.ViewId is { Length: > 0 } other ? id == other :
                action.ClassName is { Length: > 0 } name && name == target.ClassName;
    }

    /// <summary>
    /// When TalkBack scrolled the container whose content moved (see <see cref="TalkBackMoved"/>) and, over the rounds a
    /// fresh tree is given, Android reported no move of TalkBack's focus since the latest input, in words: the input, what
    /// TalkBack's log says it asked the app to do, how the content moved and where TalkBack's focus stayed. TalkBack moves its
    /// focus on into content it scrolled once the app reports the scroll, so a container that scrolls without a scroll event
    /// can leave the focus where it was: the swipe scrolled the content and read nothing new, as it would for anyone, and that
    /// is the swipe's result. Null when a focus event came since the input, which says the focus went somewhere else.
    /// </summary>
    private string? UnfocusedScroll(InvestigationViewport viewport, AndroidInteractionSnapshot current, AndroidContentMove moved,
        IReadOnlyList<AndroidAccessibilityEvent> events)
    {
        if (_lastAction is not { } input || events.Any(entry => entry.EventTypeName == AndroidTalkBackSignals.Focus) ||
            current.App.Items?.Nodes is not { } nodes)
        {
            return null;
        }
        var focused = nodes.Where(node => node.VisibleToUser && node.AccessibilityFocused).Take(2).ToArray();
        var stayed = focused is [var only] ? $"it stayed on {AndroidTalkBackExploration.ItemLabel(only)}" :
            focused.Length == 0 ? "no item shown on screen had it" : "more than one item shown on screen was marked as having it";
        return $"{Capital(input)} scrolled content but moved no focus:{TalkBackMoves(viewport)} Then, between tree " +
            $"{viewport.Start.App.Items?.SnapshotIndex}, read when the investigation began, and tree {current.App.Items!.SnapshotIndex}, " +
            $"{moved.Words}, and Android reported no scroll event from that container and no move of TalkBack's focus after the " +
            $"swipe; in tree {current.App.Items!.SnapshotIndex}, read after the recorder waited for one, {stayed} (observation from " +
            "TalkBack's log, the events and the trees). TalkBack moves its focus on into content it scrolled once the app reports " +
            "the scroll, so for anyone swiping here the content moves and TalkBack reads nothing new (inference from TalkBack's log " +
            "and the events). The swipe reached no new stop; the pass went on with the content where the app put it, that " +
            "container's area left out of the picture checks, until the recorder put the content back before the next method.";
    }

    /// <summary>
    /// The actions TalkBack's log says it performed on views since the recorder's latest input that move content, which
    /// can say why a layout changed, in words; empty when there are none.
    /// </summary>
    private string TalkBackMoves(InvestigationViewport viewport)
    {
        var since = _inputTimes.Count > 0 ? _inputTimes.Max() : viewport.Start.Frame?.PhoneNanoseconds ?? 0;
        var actions = _talkBackActions?.Invoke().Where(action => action.Moves && action.PhoneMicroseconds * 1000 >= since).ToArray() ?? [];
        if (actions.Length == 0)
        {
            return "";
        }
        var described = actions.Select(action =>
        {
            var kind = action.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "a view";
            var id = action.ViewId is { Length: > 0 } view ? $" (view id {view[(view.IndexOf('/') + 1)..]})" : "";
            var asked = action.Action == "ACTION_SHOW_ON_SCREEN" ? $"bring the {kind}{id} on screen" : $"scroll the {kind}{id}";
            return $"{asked} ({action.Action}), which the app {(action.Accepted ? "accepted" : "refused")}";
        }).Distinct().ToArray();
        return $" After the latest input, TalkBack's log shows it asked the app to {Joined(described)} (observation from " +
            "TalkBack's log).";

        static string Joined(IReadOnlyList<string> parts) => parts.Count == 1 ? parts[0] :
            string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
    }

    /// <summary>
    /// Every scope check on the screen as read now. Null, with no stop, when the tree is incomplete and
    /// <paramref name="reread"/> says to read it again, as when it was read while the mapped list was still scrolling, or
    /// when a scroll event from the mapped list needs a tree read after it and <paramref name="laterTree"/>, given the
    /// event's index, says to wait for one.
    /// </summary>
    private AndroidInteractionSnapshot? VerifyScope(InvestigationViewport viewport, long since,
        bool afterTap, long? expectedClick, AndroidInteractionSnapshot? beforeMode, Func<AndroidLiveTreeItems?, bool>? reread = null,
        Func<long, bool>? laterTree = null)
    {
        var current = Capture();
        if (!_ready())
        {
            throw Stop("The accessibility event feed or physical input monitor was unavailable.", external: true);
        }
        if (current is null)
        {
            throw Stop("No active app window with a live Android tree was available.");
        }
        if (current.Tree.Problem is not null || current.Tree.EarlierUpdateMissing ||
            current.App.Items is not { Truncated: false, MissingChildren: 0 })
        {
            if (reread?.Invoke(current.App.Items) == true)
            {
                return null;
            }
            throw Stop("The live Android tree was incomplete.");
        }
        var input = _input();
        if (input.Version != viewport.Start.Input.Version || input.TouchDown ||
            (input.LastAt > 0 && Stopwatch.GetElapsedTime(input.LastAt) < TimeSpan.FromMilliseconds(400)))
        {
            throw Stop("Physical phone input was detected.", external: true);
        }
        if (current.Preview.State != AndroidLivePreviewState.ShowingFrames ||
            current.Preview.StreamSession != viewport.Start.Preview.StreamSession)
        {
            throw Stop("The live phone video stream stopped or changed.", external: true);
        }
        if (current.Display is null || viewport.Start.Display is null)
        {
            throw Stop("Phone display geometry was unavailable for the picture.");
        }
        if (current.Display.Rotation != viewport.Start.Display.Rotation ||
            current.Frame?.Width != viewport.Start.Frame?.Width || current.Frame?.Height != viewport.Start.Frame?.Height)
        {
            throw Stop("The phone display rotated or the picture dimensions changed.", external: true);
        }
        var startingWindow = viewport.Start.App.Window;
        var activeWindow = current.App.Window;
        if (activeWindow.Id != startingWindow.Id || activeWindow.DisplayId != startingWindow.DisplayId ||
            current.PackageName != viewport.Start.PackageName)
        {
            throw Appeared(viewport, current.PackageName == viewport.Start.PackageName ? "Another window of this app" : "Another app") ??
                Stop("The active Android app or window changed.");
        }
        if (activeWindow.Bounds != startingWindow.Bounds)
        {
            throw Stop("The active app window moved or resized.");
        }
        if (activeWindow.TransitionTimeMilliseconds != viewport.Transition)
        {
            throw Stop("Android reported a new transition for the active app window.");
        }
        if (viewport.ProposalsOnly && (activeWindow.ParentId != startingWindow.ParentId || activeWindow.Title != startingWindow.Title))
        {
            throw Stop("The active app window's title or parent changed.");
        }
        if (!viewport.ProposalsOnly && activeWindow.Layer != startingWindow.Layer)
        {
            throw Stop("The active app window's stacking layer changed.");
        }
        if (!current.HasScreenCoordinates || !viewport.Start.HasScreenCoordinates)
        {
            throw Stop("The phone picture could not be aligned to the live display and app window.");
        }
        var batch = _signals.After(since);
        if (batch.Gap || batch.Events.Any(entry => entry is null))
        {
            throw Stop("Accessibility events were missing.");
        }
        var toasts = ToastTimes(viewport.Start);
        var events = batch.Events.OfType<AndroidAccessibilityEvent>().ToArray();
        foreach (var entry in events)
        {
            if (KeyboardEvent(entry, events))
            {
                // The keyboard's own window opening or closing, or every window's stack number changing with it, is
                // Android's keyboard, not a change of the app's screen; a keyboard still shown is closed before these checks.
                continue;
            }
            if (IsWindowChange(entry, current, beforeMode, viewport.ProposalsOnly) && !PaneStateChange(entry, viewport.Start, current) &&
                !ToastWindow(entry, viewport.Start, toasts) && !BarWindow(entry, viewport.Start, current))
            {
                if (UnlistedWindow(viewport, entry, current) is { } unlisted)
                {
                    if (current.App.Items!.StartedPhoneNanoseconds >= entry.ReceivedPhoneNanoseconds)
                    {
                        // A tree read after the event did not list the window either. Held until the picture check after
                        // these checks passes; a later tree that lists the window stops here.
                        viewport.HoldUnlistedWindow(entry.Index, unlisted);
                        continue;
                    }
                    if (laterTree?.Invoke(entry.Index) == true)
                    {
                        // Whether Android lists the window is judged on a tree read after the event, asked for when none has come.
                        return null;
                    }
                }
                throw (entry.PackageName == viewport.Start.PackageName && entry.WindowId != startingWindow.Id ?
                    Appeared(viewport, "A window of this app") : null) ?? Stop("Android reported a window change.");
            }
            if (entry.EventTypeName == "TYPE_VIEW_SCROLLED" && laterTree is not null &&
                viewport.AwaitsLaterTree(entry, current.App.Items) && laterTree(entry.Index))
            {
                // Whether the list moved is judged on a tree read after the event, asked for when none has come.
                return null;
            }
            if (entry.EventTypeName == "TYPE_VIEW_SCROLLED" && viewport.ListScroll(entry, current.App.Items, _lastAction, LastWay))
            {
                // The mapped list scrolled: input reached past what was shown, as on any long screen. The recorder
                // scrolls it back to the start before the next pass or touch.
                continue;
            }
            if (entry.EventTypeName == "TYPE_VIEW_TEXT_CHANGED" && viewport.InScrolledList(entry.Source))
            {
                // A list that reuses its rows as it scrolls sets their words again.
                continue;
            }
            if (entry.EventTypeName == "TYPE_VIEW_SCROLLED")
            {
                if (IsStillScroll(entry) && viewport.ItemsUnmoved(entry.Source!.Bounds, current.App.Items))
                {
                    viewport.NoteStillScroll(entry.Index);
                }
                else if (viewport.CarriedStill(entry, current.App.Items, current.App.Window.Bounds) is { } carried)
                {
                    // A view inside the container testing follows, carried with its content, reported a scroll of no
                    // distance and nothing inside it moved: the followed move, not a scroll of its own.
                    viewport.NoteCarriedScroll(entry.Index, carried);
                }
                else
                {
                    throw Stop(ScrollReport(entry, current.App.Window.Bounds));
                }
            }
            if (entry.EventTypeName == "TYPE_VIEW_TEXT_CHANGED" && viewport.Watched(entry.Source))
            {
                // Text the quiet watch saw changing by itself.
                continue;
            }
            if (entry.EventTypeName is "TYPE_VIEW_LONG_CLICKED" or "TYPE_VIEW_TEXT_CHANGED" ||
                entry.EventTypeName == "TYPE_VIEW_CLICKED" && (!afterTap || entry.Index != expectedClick))
            {
                throw Stop($"Android reported an unexpected action ({entry.EventTypeName}).");
            }
        }
        // Input that only moves focus, as a swipe, a key or a touch that TalkBack reads, should leave the layout as it was;
        // content that moved within a container with no scroll event from it is the screen changing its layout, as a
        // panel that slides open when TalkBack brings a view on screen. The stop comes at the input that did it.
        // A swipe or Tab that moved focus to an item inside the content that moved is followed instead: the app moved the
        // content to show the focused item, as it would for anyone, and the pass goes on from there.
        if (!afterTap && viewport.LayoutMoved(current.App.Items) is { } moved)
        {
            if (FocusShown(viewport, current, moved, events) is not { } shown)
            {
                var scrolledByTalkBack = AwaitsTalkBackFocus(viewport, moved);
                if (laterTree is not null && scrolledByTalkBack && laterTree(TalkBackFocusKey))
                {
                    // TalkBack scrolled the container that moved and moves its focus only once the scroll is done, so the
                    // focus is judged on a tree read after it, as for a scroll event that needs a later tree.
                    return null;
                }
                if (TalkBackMoved(viewport, moved, scrollOnly: true) && UnfocusedScroll(viewport, current, moved, events) is { } unfocused)
                {
                    // TalkBack scrolled the container itself and its focus went nowhere: that is what the swipe did, as it
                    // would for anyone, so it is the swipe's result, followed as a move that showed the focused item is.
                    viewport.Follow(moved, unfocused);
                    viewport.UnfocusedScrolls.Add(unfocused);
                    return Accepted();
                }
                throw new ScopeStop(LayoutReport(viewport, current, moved) + " Remaining input was not sent.", false, _activating, since)
                {
                    Moved = moved
                };
            }
            viewport.Follow(moved, shown);
        }
        return Accepted();

        AndroidInteractionSnapshot Accepted()
        {
            if (!viewport.UpdateTree(current.App.Items))
            {
                throw Stop("The visible app structure changed.");
            }
            viewport.Watch?.NoteTree(current.App.Items);
            viewport.NoteListItems(current.App.Items);
            viewport.NoteListView(current, _lastAction);
            return new(current.Tree, current.App, current.Scope, current.Preview, current.Display, current.Input, batch.Cursor,
                current.FeedsReady, current.EventIndex, current.CapturedAt);
        }

        InvestigationStop Stop(string reason, bool external = false) => new ScopeStop(reason + " Remaining input was not sent.", external, _activating, since);
    }

    /// <summary>
    /// True for a scroll event that reports no movement: both scroll distances are exactly 0, not the -1 of
    /// an unknown distance, and the list shows every item, from the first to the last. Android's AbsListView
    /// sends one when it lays out, for example when it gains keyboard focus. The caller must still find the
    /// items inside the scrolled view where they started; picture and anchor checks keep running.
    /// </summary>
    private static string Events(IReadOnlyList<long> indexes) => indexes.Count == 1 ? $"event {indexes[0]}" :
        $"events {string.Join(", ", indexes.Take(indexes.Count - 1))} and {indexes[^1]}";

    /// <summary>The report's words for scroll events from the mapped list that did not move it.</summary>
    /// <summary>
    /// Measures each pass's focus order from the stops the viewport noted, placing stops read in scrolled views of the
    /// list by stitching those views against the screen as testing began, and reading the screen right to left when most
    /// of its letters are of a right-to-left script.
    /// </summary>
    private static AndroidFocusOrderResult[] FocusOrders(InvestigationViewport? viewport)
    {
        if (viewport is null || viewport.FocusStops.Count == 0 || viewport.Start.App.Items?.Nodes is not { } nodes)
        {
            return [];
        }
        IReadOnlyList<(int X, int Y)?> viewAt = [];
        var axis = viewport.List?.Axis ?? AndroidScrollAxis.Vertical;
        if (viewport.List is { } list && viewport.ListViews.Count > 0)
        {
            viewAt = AndroidScreenStitch.Build([new AndroidScreenStitch.Piece(0, nodes, list.Target, [])], list.Axis,
                viewport.ListViews).TestedAt;
        }
        var rightToLeft = AndroidFocusOrder.RightToLeft(nodes.SelectMany(node => new[] { node.Text, node.ContentDescription }));
        var results = new[] { (Pass: AndroidInvestigationPasses.Swipe, Name: "Swipe"), (Pass: AndroidInvestigationPasses.Tab, Name: "Tab") }
            .Select(pass => (pass.Name, Stops: viewport.FocusStops.Where(stop => stop.Method == pass.Pass).ToArray()))
            .Where(pass => pass.Stops.Length > 0)
            .Select(pass => AndroidFocusOrder.FromCaptures(pass.Name, pass.Stops, viewAt, axis, rightToLeft) with
            {
                Ended = pass.Name == "Tab" ? viewport.TabIncomplete : viewport.SwipeIncomplete,
                Reach = pass.Name == "Tab" ? null : SwipeReach(viewport, nodes, pass.Stops)
            }).ToArray();
        // The screen as testing began, kept for the model's question when a pass has something to ask about.
        if (viewport.Start is { Frame: { } frame } start && results.Any(result => result.Askable))
        {
            var windows = start.Tree.Windows.Select(entry => entry.Window).ToArray();
            var picture = new AndroidFocusPicture(AndroidPictureArea.AppPart(frame, windows),
                AndroidPictureArea.AppRows(windows) ?? (0, frame.Height, frame.Width, frame.Height), AndroidScreenBrief.Tree(start.App));
            results = [.. results.Select(result => result.Askable ? result with { Picture = picture } : result)];
        }
        return results;
    }

    /// <summary>
    /// Check B for the swipe pass: the visible text on the screen as testing began that the pass never reached, when it
    /// ran to its end (see <see cref="AndroidFocusReach.Check"/>). A stop reached a text when it read the text's node, by
    /// the stop keys that tell nodes apart from tree to tree.
    /// </summary>
    private static AndroidFocusReachResult SwipeReach(InvestigationViewport viewport, IReadOnlyList<AndroidTreeNode> nodes,
        IReadOnlyList<AndroidFocusCapture> stops)
    {
        var read = stops.SelectMany(stop => stop.Reads).ToHashSet();
        return AndroidFocusReach.Check(viewport.SwipeIncomplete, nodes, viewport.Start.App.Window.Bounds, viewport.Panel, viewport.MostlyMoving,
            node => read.Contains(viewport.StopKey(node, nodes)), viewport.SwipeSpeech, viewport.SwipeSpeechCut);
    }

    internal static string ListStillNote(IReadOnlyList<long> still) =>
        (still.Count == 1 ? $"Android's scroll event {still[0]} came" : $"{still.Count} of Android's scroll events, event {still[0]} first, came") +
        " from the mapped list with no scroll distance, and a tree read after " + (still.Count == 1 ? "it" : "each") +
        " showed the list's items where they were, so " + (still.Count == 1 ? "it was" : "they were") +
        " not taken as scrolls and the list's area stayed in the screen-change check (observation from the events and the tree).";

    internal static bool IsStillScroll(AndroidAccessibilityEvent entry) =>
        entry.Source is not null && entry.ScrollDeltaX == 0 && entry.ScrollDeltaY == 0 &&
        entry.ItemCount > 0 && entry.FromIndex == 0 && entry.ToIndex == entry.ItemCount - 1;

    /// <summary>
    /// Describes a scroll stop from the event alone. Android reports -1 for an
    /// unknown scroll delta, so the axis comes from the scroll range: a range
    /// on one axis only is that axis.
    /// </summary>
    internal static string ScrollReport(AndroidAccessibilityEvent entry, AndroidNodeBounds window)
    {
        var axis = entry.MaxScrollX > 0 && entry.MaxScrollY <= 0 ? " sideways" :
            entry.MaxScrollY > 0 && entry.MaxScrollX <= 0 ? " vertically" : "";
        var source = entry.Source?.Bounds is { } bounds && CoversWindow(bounds, window) ?
            "a view covering the whole app window" : "an app view";
        return $"Android reported {source} scrolling{axis} (event {entry.Index}).";
    }

    private static bool CoversWindow(AndroidNodeBounds bounds, AndroidNodeBounds window) =>
        bounds.Left <= window.Left && bounds.Top <= window.Top && bounds.Right >= window.Right && bounds.Bottom >= window.Bottom;

    internal enum ExploreHoverKind
    {
        Other,
        NoFocusEvent,
        WholeWindowOnly,
    }

    /// <summary>
    /// Classifies an observed exploration that verified no focus. Only events
    /// are used: hover-enter sources in the app window and the absence of any
    /// TalkBack accessibility-focus event in the response window.
    /// </summary>
    internal static ExploreHoverKind ExploreHover(IReadOnlyList<AndroidAccessibilityEvent> events, long started,
        AndroidInteractionSnapshot before)
    {
        var timed = events.Where(entry => Timed(entry, started)).ToArray();
        if (timed.Any(entry => entry.EventTypeName == AndroidTalkBackSignals.Focus))
        {
            return ExploreHoverKind.Other;
        }
        var hovers = timed.Where(entry => entry.EventTypeName == HoverEnter && entry.WindowId == before.App.Window.Id &&
            entry.PackageName == before.PackageName).ToArray();
        return hovers.Length > 0 && hovers.All(entry => entry.Source?.Bounds is { } bounds &&
            CoversWindow(bounds, before.App.Window.Bounds)) ? ExploreHoverKind.WholeWindowOnly : ExploreHoverKind.NoFocusEvent;
    }

    /// <summary>The content change types that say a pane opened, closed or was renamed.</summary>
    private const int PaneLifecycle = 0x8 | 0x10 | 0x20;

    /// <summary>
    /// True when a window state change is Android reporting a state change of a pane already on the screen, not a
    /// window change: Android sends any state change of a view with a pane title, such as its losing keyboard focus,
    /// as a window state change from that view (AOSP <c>View.notifyViewAccessibilityStateChangedIfNeeded</c>). It is
    /// one only when it comes from the screen's own window, does not say a pane opened, closed or was renamed, and its
    /// source is a pane of the starting tree, by class, bounds and pane title, that the current tree still holds. Other
    /// checks still see what the change did to the screen.
    /// </summary>
    internal static bool PaneStateChange(AndroidAccessibilityEvent entry, AndroidInteractionSnapshot start,
        AndroidInteractionSnapshot current)
    {
        if (entry.EventTypeName != AndroidAccessibilityRecords.WindowStateChangedName ||
            entry.WindowId != start.App.Window.Id || entry.WindowId != current.App.Window.Id ||
            (entry.ContentChangeTypes & PaneLifecycle) != 0 || entry.Source is not { PaneTitle: { Length: > 0 } title } source)
        {
            return false;
        }
        bool Holds(AndroidLiveTreeItems? items) => items?.Nodes.Count(node => node.PaneTitle == title &&
            node.ClassName == source.ClassName && node.Bounds == source.Bounds) == 1;
        return Holds(start.App.Items) && Holds(current.App.Items);
    }

    /// <summary>
    /// Whether a TYPE_WINDOWS_CHANGED event is for a window of Android's system type, neither active nor
    /// focused, that lies wholly inside another system window listed with the same bounds in the tree read when testing
    /// began and in the one read now, as the status bar holds the chip saying a camera, microphone or location is in use.
    /// Android adds and removes such a window as the phone's state changes, with no input, and it adds nothing to the
    /// app's screen nor takes anything from it. A system window over the app's content, as a shade pulled down over it,
    /// lies inside no such window, so it still counts as a window change.
    /// </summary>
    internal static bool BarWindow(AndroidAccessibilityEvent entry, AndroidInteractionSnapshot start, AndroidInteractionSnapshot current)
    {
        const int systemType = 3;
        // The window under test is of Android's application type (see AndroidTalkBackScope.ActiveApp), so the system type
        // below already leaves it out.
        if (entry.EventTypeName != AndroidAccessibilityRecords.WindowsChangedName)
        {
            return false;
        }
        var (before, now) = (start.Tree.Windows.Select(listed => listed.Window).ToArray(), current.Tree.Windows.Select(listed => listed.Window).ToArray());
        if ((now.FirstOrDefault(window => window.Id == entry.WindowId) ?? before.FirstOrDefault(window => window.Id == entry.WindowId)) is not
            { Type: systemType, Active: false, Focused: false } shown)
        {
            return false;
        }
        return before.Any(bar => bar.Id != shown.Id && bar.Type == systemType && bar.DisplayId == shown.DisplayId &&
            now.Any(again => again.Id == bar.Id && again.Bounds == bar.Bounds) && AndroidInteractionInventory.Contains(bar.Bounds, shown.Bounds));
    }

    private static bool IsWindowChange(AndroidAccessibilityEvent entry, AndroidInteractionSnapshot current,
        AndroidInteractionSnapshot? beforeMode, bool proposalsOnly)
    {
        if (entry.EventTypeName is not (AndroidAccessibilityRecords.WindowStateChangedName or AndroidAccessibilityRecords.WindowsChangedName))
        {
            return false;
        }
        // Input moves focus, so Android reports a window becoming active or focused, or gaining or losing accessibility
        // focus (WINDOWS_CHANGE_ACTIVE, _FOCUSED and _ACCESSIBILITY_FOCUSED), on the app's window or any other. None
        // adds, removes, moves or retitles a window. Focus that leaves the app's window is still found from the tree
        // read after each input: the active window, and the app's window holding the focused node. Only
        // TYPE_WINDOWS_CHANGED carries change types; none given says nothing about what changed.
        const int focusOnly = 0x20 | 0x40 | 0x80;
        if (entry.WindowChanges != 0 && (entry.WindowChanges & ~focusOnly) == 0)
        {
            return false;
        }
        if (!proposalsOnly)
        {
            return beforeMode is null || entry.PackageName == current.PackageName;
        }
        // Stack numbering and accessibility focus are not window moves. The host
        // and companion still use the current overlay order to check each point.
        const int layerOrAccessibilityFocus = 0x10 | 0x80;
        if (entry.EventTypeName == AndroidAccessibilityRecords.WindowsChangedName &&
            entry.WindowId == current.App.Window.Id && entry.WindowChanges != 0 &&
            (entry.WindowChanges & ~layerOrAccessibilityFocus) == 0)
        {
            return false;
        }
        if (beforeMode is null || entry.WindowId == current.App.Window.Id || entry.PackageName == current.PackageName)
        {
            return true;
        }
        const int overlayLifecycle = 0x1 | 0x2 | 0x10 | 0x20 | 0x40 | 0x80;
        // Account for accessibility overlays added or removed while we switch
        // TalkBack, but do not suppress changes from another application window.
        return entry.PackageName != AndroidDeviceChecks.TalkBackPackage &&
            !(entry.EventTypeName == AndroidAccessibilityRecords.WindowsChangedName && entry.WindowChanges != 0 &&
              (entry.WindowChanges & ~overlayLifecycle) == 0 &&
              current.Tree.Windows.Concat(beforeMode.Tree.Windows).Any(window => window.Window is
                  { Type: 4, DisplayId: 0 } overlay && overlay.Id == entry.WindowId));
    }

    private AndroidAccessibilityEvent[] Events(AndroidInteractionSnapshot before)
    {
        var batch = _signals.After(before.Cursor);
        if (!_ready() || _input().Version != before.Input.Version || batch.Gap || batch.Events.Any(entry => entry is null))
        {
            throw new InvestigationStop("Other input or missing events made the response uncertain. Remaining input was not sent.");
        }
        return batch.Events.OfType<AndroidAccessibilityEvent>().ToArray();
    }

    /// <summary>
    /// The Tab guard: checks the window before a Tab key and sends no input, so it states no decision; the key itself is
    /// sent through <see cref="IAndroidExplorerInputs.TabAsync"/> with its own.
    /// </summary>
    private Task<CompanionNavigationReply> TabReadyAsync(AndroidInteractionSnapshot current, AndroidInteractionPoint point,
        CancellationToken token) => DispatchAsync(current, point, AndroidInvestigationInput.Tab, null, token);

    /// <summary>Sends a tap or an Explore by Touch at a point, recorded with the decision behind it.</summary>
    private Task<CompanionNavigationReply> SendAsync(AndroidInteractionSnapshot current, AndroidInteractionPoint point,
        AndroidInvestigationInput input, AndroidInputDecision decision, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(decision);
        if (input == AndroidInvestigationInput.Tab)
        {
            throw new ArgumentException("A Tab key is sent through the explorer's inputs, after its guard.", nameof(input));
        }
        return DispatchAsync(current, point, input, decision, token);
    }

    private async Task<CompanionNavigationReply> DispatchAsync(AndroidInteractionSnapshot current, AndroidInteractionPoint point,
        AndroidInvestigationInput input, AndroidInputDecision? decision, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Do not change the accessibility mode while a dispatched finger
        // may still be against the screen. Stop queues no further gestures.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            var physical = _input();
            if (!_ready() || physical.Version != current.Input.Version || physical.TouchDown)
            {
                throw new InvestigationStop("Live monitoring or sole control of the phone was lost before sending input.");
            }
            token.ThrowIfCancellationRequested();
            // The Tab guard checks the window before a Tab key and sends no input; the key itself is recorded where it is sent.
            var reply = decision is null
                ? await _investigationDispatch!(current.Scope, point, input, timeout.Token).ConfigureAwait(false)
                : await StepAsync(input == AndroidInvestigationInput.Explore ? AndroidExplorerRecords.ExploreByTouch : AndroidExplorerRecords.Tap,
                    point, null, null, null, decision, () => _investigationDispatch!(current.Scope, point, input, timeout.Token))
                    .ConfigureAwait(false);
            Sent(reply.Started);
            token.ThrowIfCancellationRequested();
            return reply;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new InvestigationStop("The phone command timed out and might have delivered input. No further input was requested.");
        }
    }

    private static bool TryPoint(AndroidInteractionSnapshot current, AndroidNodeBounds box, out AndroidInteractionPoint point,
        bool checkOverlay = true)
    {
        var (x, y) = Center(box);
        var frame = current.Frame!;
        var area = new AndroidNodeBounds(x - 1, y - 1, x + 2, y + 2);
        point = new(x, y, frame.Width, frame.Height, current.Display!.Rotation);
        return x >= 2 && y >= 2 && x < frame.Width - 2 && y < frame.Height - 2 &&
            AndroidInteractionInventory.Contains(new(0, 0, frame.Width, frame.Height), box) &&
            AndroidInteractionInventory.Contains(current.App.Window.Bounds, area) &&
            (!checkOverlay || !current.Occluders.Any(overlay => AndroidInteractionInventory.Intersection(overlay, area) is not null));
    }

    private static string? ExplorePointProblem(InvestigationViewport viewport, AndroidInteractionSnapshot current,
        AndroidNodeBounds box, IReadOnlyList<Finding> targets, out AndroidInteractionPoint point) =>
        !TryPoint(current, box, out point) ? ExploreOutside :
        viewport.ProposalsOnly ? viewport.PointProblem(current, box, targets) : null;

    internal static bool ExploreGesture(IReadOnlyList<AndroidAccessibilityEvent> events, long started, int window)
    {
        // Android constructs these boundaries itself; older or unresolved
        // events may not name a display. A focus hit still needs the exact app.
        var boundaries = events.Where(entry => Timed(entry, started, boundary: true) &&
            (entry.WindowId < 0 || entry.WindowId == window)).ToArray();
        var beginnings = boundaries.Where(entry => entry.EventTypeName == ExploreStart).Take(2).ToArray();
        var endings = boundaries.Where(entry => entry.EventTypeName == ExploreEnd).Take(2).ToArray();
        return beginnings.Length == 1 && endings.Length == 1 && beginnings[0].Index < endings[0].Index;
    }

    private static bool Timed(AndroidAccessibilityEvent item, long started, bool boundary = false) =>
        (item.DisplayId is null or 0 || (boundary && item.DisplayId == -1)) && item.ReceivedPhoneNanoseconds >= started &&
        item.ReceivedPhoneNanoseconds - started <= 1_700_000_000 &&
        item.EventTimeMilliseconds >= (started - 500_000) / 1_000_000;

    /// <summary>
    /// A focus stop on a node Android reports as not visible to the user, such as a page of a pager that is off the
    /// screen: verified as <see cref="VerifiedFocus"/> verifies a visible stop, by one focused node in a later tree of the
    /// same window and one matching focus event, with the node's key once in the tree.
    /// </summary>
    internal static (AndroidTreeNode Node, long Event, long Tree, FocusMatch Moved)? HiddenFocus(AndroidInteractionSnapshot after,
        AndroidInteractionSnapshot before, IReadOnlyList<AndroidAccessibilityEvent> events, long started, bool explore,
        bool compareLayer = true) =>
        VerifiedFocus(after, before, events, started, explore, allowHover: false, compareLayer, hidden: true);

    /// <summary>
    /// The one input-focus event of the app's window after <paramref name="started"/> whose source the tree read after it
    /// no longer shows, as when the button focused was on a slide that moved on before the read. Null otherwise.
    /// </summary>
    internal static (AndroidAccessibilityNode Node, long Event)? GoneFocus(AndroidInteractionSnapshot after,
        AndroidInteractionSnapshot before, IReadOnlyList<AndroidAccessibilityEvent> events, long started)
    {
        if (after.App.Items is not { } items || items.SnapshotIndex <= before.App.Items!.SnapshotIndex)
        {
            return null;
        }
        var focus = events.Where(entry => Timed(entry, started) && entry.WindowId == before.App.Window.Id &&
            entry.PackageName == before.PackageName && entry.Source is not null && entry.EventTypeName == InputFocus &&
            entry.ReceivedPhoneNanoseconds <= items.StartedPhoneNanoseconds).ToArray();
        if (focus is not [var only])
        {
            return null;
        }
        var unplaced = Unplaced(only.Source!);
        return items.Nodes.Any(node => node.VisibleToUser && Unplaced(node) == unplaced) ? null : (only.Source!, only.Index);
    }

    /// <summary>A sentence naming a stop on a node not shown on screen, for the pass summary and the review list.</summary>
    internal static string HiddenStop(string how, AndroidTreeNode node, long focusEvent, long tree)
    {
        var label = AndroidQuietWatch.Value(node) is { Length: > 0 } text ? $"\"{text}\"" : "a node with no text";
        var kind = node.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "node";
        var box = node.Bounds;
        // Android's bounds for a node off the screen can have their right edge left of their left edge, or their bottom
        // above their top: they are given as Android reported them, and said to mark no place on the screen.
        var place = $"Android reported its bounds as {box.Left},{box.Top} to {box.Right},{box.Bottom}" +
            (box.Right <= box.Left || box.Bottom <= box.Top ? ", which have no area, so they mark no place on the screen" : "");
        return $"{how} reached {label} ({kind}; {place}), which Android reported " +
            $"as not visible on screen (observation from the focus event {focusEvent} and tree {tree}). A user can reach it but not " +
            "see it, as on a page of a pager that is off the screen.";
    }

    /// <summary>
    /// A focus stop: one focused node in a later tree of the same window and one matching focus event, with the node's
    /// key once in the tree. Content that moves while focus is on it, as a pager, a carousel or a list still scrolling
    /// does, can move the node between Android's focus event and the tree read; the stop is then the same node when it
    /// is the only node of the tree with the event's window, package, class, resource name and text, and
    /// <c>Moved</c> says it was matched that way, not by its position. Content that changes by itself, as a carousel's
    /// slide does, can change the focused node's words in the same interval: the stop is then the same node when it is
    /// the only node of the tree with the event's window, package, class, resource name and bounds, and <c>Moved</c>
    /// says its words changed.
    /// </summary>
    internal static (AndroidTreeNode Node, long Event, long Tree, FocusMatch Moved)? VerifiedFocus(AndroidInteractionSnapshot after,
        AndroidInteractionSnapshot before, IReadOnlyList<AndroidAccessibilityEvent> events, long started, bool explore,
        bool allowHover = true, bool compareLayer = true, bool hidden = false)
    {
        if (after.App.Items is not { } items || items.SnapshotIndex <= before.App.Items!.SnapshotIndex ||
            !SameWindow(before, after.App, compareLayer) || !(explore ? after.App.Window.AccessibilityFocused : after.App.Window.Focused))
        {
            return null;
        }
        var focused = items.Nodes.Where(node => explore ? node.AccessibilityFocused : node.Focused).Take(2).ToArray();
        if (focused.Length != 1 || hidden && focused[0].VisibleToUser || focused[0].PackageName != before.PackageName)
        {
            return null;
        }
        var key = NodeKey.Of(focused[0]);
        var unplaced = Unplaced(focused[0]);
        var matches = events.Where(entry => Timed(entry, started) && entry.WindowId == before.App.Window.Id &&
            entry.PackageName == before.PackageName && entry.Source is not null &&
            entry.ReceivedPhoneNanoseconds <= items.StartedPhoneNanoseconds &&
            (explore ? entry.EventTypeName == AndroidTalkBackSignals.Focus || allowHover && entry.EventTypeName == HoverEnter
                : entry.EventTypeName == InputFocus))
            .ToArray();
        var preferred = matches.Where(entry => entry.EventTypeName == (explore ? AndroidTalkBackSignals.Focus : InputFocus)).ToArray();
        var candidates = preferred.Length > 0 ? preferred : matches.Where(entry => Unplaced(entry.Source!) == unplaced).ToArray();
        if (candidates.Length != 1)
        {
            return null;
        }
        var source = candidates[0].Source!;
        if (!focused[0].VisibleToUser && BlankRead(items.Nodes) && source.VisibleToUser && Unplaced(source) == unplaced &&
            AndroidInteractionInventory.Contains(after.App.Window.Bounds, source.Bounds))
        {
            // The focus event showed the item on screen, and the tree read after it shows nothing of the window but its
            // root, as a read taken while Android was placing the window's content can: the read contradicts the event
            // and is no evidence of a stop off the screen. The stop is the event's, at the event's place.
            return hidden || items.Nodes.Count(node => Unplaced(node) == unplaced) != 1 ? null :
                (focused[0] with { Bounds = source.Bounds, VisibleToUser = true }, candidates[0].Index, items.SnapshotIndex,
                    FocusMatch.ReadUnshown);
        }
        if (!hidden && !focused[0].VisibleToUser)
        {
            return null;
        }
        var shown = items.Nodes.Where(node => hidden || node.VisibleToUser).ToArray();
        if (NodeKey.Of(source) == key && shown.Count(node => NodeKey.Of(node) == key) == 1)
        {
            return (focused[0], candidates[0].Index, items.SnapshotIndex, FocusMatch.Exact);
        }
        if (Unplaced(source) == unplaced && shown.Count(node => Unplaced(node) == unplaced) == 1)
        {
            return (focused[0], candidates[0].Index, items.SnapshotIndex, FocusMatch.Moved);
        }
        var place = AndroidQuietWatch.PlaceOf(focused[0]);
        return AndroidQuietWatch.PlaceOf(source) == place && shown.Count(node => AndroidQuietWatch.PlaceOf(node) == place) == 1 ?
            (focused[0], candidates[0].Index, items.SnapshotIndex, FocusMatch.Reworded) : null;
    }

    /// <summary>How a focus stop's node was matched to the focus event's source.</summary>
    internal enum FocusMatch
    {
        /// <summary>The same window, package, class, ids, bounds and words.</summary>
        Exact,
        /// <summary>The same apart from its bounds: it moved.</summary>
        Moved,
        /// <summary>The same apart from its text and description: its words changed.</summary>
        Reworded,
        /// <summary>
        /// Shown on screen by the focus event, while the tree read after it showed nothing of the window but its root:
        /// the stop is taken at the event's place.
        /// </summary>
        ReadUnshown,
        /// <summary>
        /// The focus event's item, shown in the tree read after it, while a later focus event, after the screen's content
        /// changed, put the focus back where it was before the input: the stop is the first event's.
        /// </summary>
        Undone
    }

    /// <summary>
    /// True when a window's tree read shows nothing of the window but its root: every other node is reported not
    /// visible to the user. A window TalkBack or the keyboard has a focused item in is not shown that way, so such a
    /// read was taken while Android was placing the window's content, and is not evidence of what the screen shows.
    /// </summary>
    internal static bool BlankRead(IReadOnlyList<AndroidTreeNode> nodes) =>
        nodes.Count > 1 && nodes.Count(node => node.Parent is null) == 1 &&
        !nodes.Any(node => node.Parent is not null && node.VisibleToUser);

    private static readonly AndroidNodeBounds Nowhere = new(0, 0, 0, 0);

    /// <summary>A node's key without its bounds: its window, package, class, ids and text, wherever it is.</summary>
    internal static NodeKey Unplaced(AndroidAccessibilityNode node) => NodeKey.Of(node) with { Bounds = Nowhere };

    /// <summary>The words added to a stop's evidence when its node moved or its words changed between the focus event and the tree read.</summary>
    internal static string MovedNote(FocusMatch match) => match switch
    {
        FocusMatch.Moved => " The item moved between the focus event and the tree read, as moving content does, so it was " +
            "matched by its window, class, resource name and text, the only node with them (inference from the event and the tree).",
        FocusMatch.Reworded => " The item's words changed between the focus event and the tree read, as content that changes " +
            "by itself does, so it was matched by its window, class, resource name and place, the only node with them " +
            "(inference from the event and the tree).",
        FocusMatch.ReadUnshown => " The tree read after the focus event reported nothing of the app's window as shown but its " +
            "root, while the focus event reported this item shown on screen, so the stop is taken at the event's place " +
            "(observation from the event; the tree read disagreed with it).",
        FocusMatch.Undone => " After the screen's content changed, Android's next focus event put the focus back where it was " +
            "before the swipe, so the tree read shows it there; see the pass summary (observation from the events and the tree).",
        _ => ""
    };

    /// <summary>
    /// An item a Tab key selected inside the node with input focus, as Android's lists do: the list keeps input focus and
    /// sends a selection event from the item. Verified only when the after tree has one input-focused node, exactly one
    /// item inside it was reported selected in time, and that item is one visible node of a tree read after the event or
    /// showing the item selected.
    /// </summary>
    internal static (AndroidTreeNode Node, long Event, long Tree)? VerifiedSelection(AndroidInteractionSnapshot after,
        AndroidInteractionSnapshot before, IReadOnlyList<AndroidAccessibilityEvent> events, long started, bool compareLayer = true)
    {
        if (after.App.Items is not { } items || items.SnapshotIndex <= before.App.Items!.SnapshotIndex ||
            !SameWindow(before, after.App, compareLayer) || !after.App.Window.Focused)
        {
            return null;
        }
        var focused = items.Nodes.Where(node => node.Focused).Take(2).ToArray();
        if (focused.Length != 1 || !focused[0].VisibleToUser || focused[0].PackageName != before.PackageName)
        {
            return null;
        }
        var list = NodeKey.Of(focused[0]);
        var selected = events.Where(entry => Timed(entry, started) && entry.EventTypeName == AndroidTalkBackSignals.Selected &&
                entry.WindowId == before.App.Window.Id && entry.PackageName == before.PackageName &&
                entry.Source is { } source && !source.Password && NodeKey.Of(source) != list &&
                AndroidInteractionInventory.Contains(focused[0].Bounds, source.Bounds))
            .ToArray();
        if (selected.Select(entry => NodeKey.Of(entry.Source!)).Distinct().Count() != 1)
        {
            return null;
        }
        var key = NodeKey.Of(selected[^1].Source!);
        var nodes = items.Nodes.Where(node => node.VisibleToUser && NodeKey.Of(node) == key).Take(2).ToArray();
        // The companion refreshes the tree for focus, not selection, so the tree may have been read before the selection
        // event arrived; it then still counts when it already shows the item selected.
        return nodes.Length == 1 && (selected[^1].ReceivedPhoneNanoseconds <= items.StartedPhoneNanoseconds || nodes[0].Selected) ?
            (nodes[0], selected[^1].Index, items.SnapshotIndex) : null;
    }

    private static AndroidInteractionTapResult ClickOrPicture(AndroidInteractionSnapshot before, AndroidInteractionSnapshot? after,
        AndroidAccessibilityEvent[] events, long started, AndroidNodeBounds box, AndroidInteractionPoint point,
        bool explicitProposal, AndroidPreviewMotion? beforeMotion, AndroidPreviewMotion? afterMotion,
        IReadOnlyList<AndroidNodeBounds>? watched = null)
    {
        var clicks = events.Where(entry => MatchesClick(entry, before.Scope, started, point.X, point.Y)).Take(2).ToArray();
        if (clicks.Length == 1)
        {
            // A control that is moving when Android reads the click's source, such as a drawer sliding away after its row's
            // click, gives bounds a few pixels from any node's in the tree read before the tap, though they still cover the
            // point. It is then tied by its window, class and text, as a source that moved off the point is.
            if (clicks[0].Source is { } covering && before.App.Items is { } items &&
                !items.Nodes.Any(node => node.VisibleToUser && NodeKey.Of(node) == NodeKey.Of(covering)) &&
                LabelledClickNode(clicks[0], before, started, point.X, point.Y, covering: true) is { } shifted)
            {
                var moved = covering.Bounds;
                var byText = string.IsNullOrEmpty(shifted.Text) && clicks[0].Text.Count > 0;
                return new($"Android click source covered the point (event {clicks[0].Index}), but its reported bounds " +
                    $"[{moved.Left}, {moved.Top}, {moved.Right}, {moved.Bottom}] are no node's in the tree read before the tap, as " +
                    $"when its control is moving; its window, class and " +
                    $"{(byText ? "the text node " + shifted.Index + "'s children hold" : "text")} match only node {shifted.Index}, " +
                    "which covers the point.", clicks[0].Index)
                    { LabelledNode = shifted.Index, ShiftedSource = true, ByChildText = byText };
            }
            return new($"Android click source covered the point (event {clicks[0].Index}).", clicks[0].Index);
        }
        if (clicks.Length > 1)
        {
            return new("More than one matching click followed the tap; attribution is uncertain.") { Outcome = AndroidTouchOutcome.Unclear };
        }
        var unplaced = events.Where(entry => entry.EventTypeName == "TYPE_VIEW_CLICKED" && Timed(entry, started)).ToArray();
        if (unplaced.Length == 1 && LabelledClickNode(unplaced[0], before, started, point.X, point.Y) is { } labelled)
        {
            var how = unplaced[0].Source is { Bounds: var moved }
                ? $"whose source's reported bounds [{moved.Left}, {moved.Top}, {moved.Right}, {moved.Bottom}] no longer covered " +
                    "the point, as when its window is sliding away"
                : "without its source node, as when the click closes its window first";
            var byChildren = string.IsNullOrEmpty(labelled.Text) && unplaced[0].Text.Count > 0;
            return new($"Android reported a click (event {unplaced[0].Index}) {how}; its window, class and " +
                $"{(byChildren ? "the text node " + labelled.Index + "'s children hold" : "text")} match only " +
                $"node {labelled.Index}, which covers the point.", unplaced[0].Index)
                { LabelledNode = labelled.Index, MovedSource = unplaced[0].Source is not null, ByChildText = byChildren };
        }
        if (explicitProposal && events.Any(entry => entry.EventTypeName == "TYPE_VIEW_CLICKED" && Timed(entry, started)))
        {
            return new("Android reported a click, but its source could not be tied to the sampled point.") { Outcome = AndroidTouchOutcome.Unclear };
        }
        var responseArea = PointPictureRegion(box);
        if (explicitProposal && watched?.Any(area => AndroidInteractionInventory.Intersection(area, responseArea) is not null) == true)
        {
            return new("No Android click was matched; the picture here changes by itself, as the quiet watch saw, so a change " +
                "after the tap was not counted as a response.");
        }
        if (explicitProposal && (beforeMotion?.Intersects(responseArea) == true || afterMotion?.Intersects(responseArea) == true))
        {
            return new("Tap completed; motion at the sampled region prevented verification of a visual response. No Android click was matched.")
                { Outcome = AndroidTouchOutcome.Unclear };
        }
        if (after?.Frame is { } picture && after.HasScreenCoordinates && SameWindow(before, after.App, compareLayer: !explicitProposal) &&
            before.Preview.StreamSession == after.Preview.StreamSession && before.Display?.Rotation == after.Display?.Rotation &&
            picture.Sequence > before.Frame!.Sequence && picture.PhoneNanoseconds >= started + 55_000_000 &&
            PixelsChanged(before.Frame, picture, box))
        {
            if (explicitProposal && FrameChangedOutside(before.Frame, picture, before.App.Window.Bounds, box, afterMotion, watched))
            {
                return new($"The picture changed at and beyond the sampled region (frame {picture.Sequence}); no target activation was verified.")
                    { Outcome = AndroidTouchOutcome.Unclear };
            }
            return new($"Pixels at the target changed after the tap (frame {picture.Sequence}); no Android click was matched.",
                AfterFrame: picture.Sequence);
        }
        return new("Tap completed; no target response was corroborated. This does not establish that the target is inactive.");
    }

    internal static bool FrameChangedOutside(AndroidLivePreviewFrame before, AndroidLivePreviewFrame after,
        AndroidNodeBounds viewport, AndroidNodeBounds? target = null, AndroidPreviewMotion? motion = null,
        IReadOnlyList<AndroidNodeBounds>? watched = null)
    {
        if (before.Sequence == after.Sequence)
        {
            return false;
        }
        if (before.Width != after.Width || before.Height != after.Height || before.Rgb.Length != after.Rgb.Length ||
            before.Rgb.Length != (long)before.Width * before.Height * 3)
        {
            return true;
        }
        var old = before.Rgb.Span;
        var next = after.Rgb.Span;
        int samples = 0, changed = 0;
        for (var y = Math.Max(0, viewport.Top); y < Math.Min(before.Height, viewport.Bottom); y += 8)
        {
            for (var x = Math.Max(0, viewport.Left); x < Math.Min(before.Width, viewport.Right); x += 8)
            {
                if (target is { } excluded && x >= excluded.Left - 8 && x < excluded.Right + 8 &&
                    y >= excluded.Top - 8 && y < excluded.Bottom + 8)
                {
                    continue;
                }
                var i = (y * before.Width + x) * 3;
                samples++;
                if (motion?.AtPixel(x, y) == true ||
                    watched?.Any(area => x >= area.Left && x < area.Right && y >= area.Top && y < area.Bottom) == true)
                {
                    continue;
                }
                if (Math.Abs(old[i] - next[i]) + Math.Abs(old[i + 1] - next[i + 1]) + Math.Abs(old[i + 2] - next[i + 2]) >= 60)
                {
                    changed++;
                }
            }
        }
        return changed >= 8 && changed * 100 >= samples * 6;
    }

    private static IEnumerable<(Finding Row, AndroidNodeBounds Box)> Points(IEnumerable<Finding> rows) =>
        rows.SelectMany(row => row.Candidate.Item.Boxes.Select(box => (Row: row, Box: box)))
            .OrderBy(entry => entry.Box.Top).ThenBy(entry => entry.Box.Left);

    private static int TapPriority(AndroidInvestigationCandidate candidate, IReadOnlyList<AndroidTreeNode>? nodes, AndroidNodeBounds area)
    {
        var item = candidate.Item;
        var node = item.NodeIndex is { } index ? nodes?.FirstOrDefault(each => each.Index == index) : null;
        if (AndroidCloseControl.NamesWords(candidate.VisionLabel) || node is not null && AndroidCloseControl.Why(node, nodes!, area) is not null)
        {
            return 2;
        }
        return item.Role == "Inline link" || item.Evidence.Split(", ").Contains("Editable", StringComparer.Ordinal) ? 1 : 0;
    }

    /// <summary>
    /// The node of the starting tree that <paramref name="focused"/>, in <paramref name="tree"/>, is by Android's item
    /// positions, when they decide it: the focused node is in an item, one of a scrolling container's own children, that
    /// gives its row and column; no two of the container's children in view give the same one, in either tree; the
    /// container is found again in the starting tree; and, where the screen's map scrolled that container, mapping
    /// trusted its positions. Then the node is the one at the same place, among the nodes alike, in the starting tree's
    /// item at the same position, or null, decided, when the starting tree has no item there, as the focused item is one
    /// not shown at the start, though it may have the same words as one that was. Not decided when the starting tree's
    /// item at that position has other words, as positions that do not follow the items have, or holds no such node.
    /// </summary>
    internal static (bool Decided, AndroidTreeNode? Node) ByItemPosition(AndroidTreeNode focused, IReadOnlyList<AndroidTreeNode>? tree,
        IReadOnlyList<AndroidTreeNode> original, AndroidTestedList? list = null)
    {
        if (tree is null)
        {
            return (false, null);
        }
        var byIndex = new Dictionary<int, AndroidTreeNode>();
        foreach (var each in tree)
        {
            byIndex.TryAdd(each.Index, each);
        }
        AndroidTreeNode? item = null, container = null;
        for (var at = focused; at.Parent is { } parent && byIndex.TryGetValue(parent, out var up); at = up)
        {
            if (up.Scrollable)
            {
                (item, container) = at.CollectionItemInfo is not null ? (at, up) : (null, null);
                break;
            }
        }
        if (item is null || container is null || Positioned(tree, container) is not { } now)
        {
            return (false, null);
        }
        var target = AndroidScrollContainers.TargetOf(tree, container.Index);
        if (list is { } mapped && AndroidScrollContainers.Locate(tree, mapped.Target, exactBounds: false)?.Index == container.Index &&
            mapped.Places.Count == 0)
        {
            // Mapping scrolled this container and did not trust its positions.
            return (false, null);
        }
        if (AndroidScrollContainers.Locate(original, target, exactBounds: false) is not { } before ||
            Positioned(original, before) is not { Count: > 0 } then)
        {
            return (false, null);
        }
        var place = (item.CollectionItemInfo!.RowIndex, item.CollectionItemInfo.ColumnIndex);
        if (!then.TryGetValue(place, out var was))
        {
            return (true, null);
        }
        var inside = Inside(tree, item);
        var wasInside = Inside(original, was);
        if (!Said(inside).SequenceEqual(Said(wasInside)))
        {
            return (false, null);
        }
        var unplaced = Unplaced(focused);
        var order = inside.Where(node => Unplaced(node) == unplaced).ToList().FindIndex(node => node.Index == focused.Index);
        var alike = wasInside.Where(node => Unplaced(node) == unplaced).ToArray();
        return order >= 0 && order < alike.Length ? (true, alike[order]) : (false, null);

        static Dictionary<(int Row, int Column), AndroidTreeNode>? Positioned(IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode box)
        {
            var placed = new Dictionary<(int Row, int Column), AndroidTreeNode>();
            foreach (var node in nodes)
            {
                if (node.Parent == box.Index && node.CollectionItemInfo is { } at && !placed.TryAdd((at.RowIndex, at.ColumnIndex), node))
                {
                    return null;
                }
            }
            return placed;
        }

        // The item and the nodes inside it, in tree order.
        static List<AndroidTreeNode> Inside(IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode top)
        {
            var within = new HashSet<int> { top.Index };
            var found = new List<AndroidTreeNode>();
            foreach (var node in nodes)
            {
                if (node.Index == top.Index || (node.Parent is { } up && within.Contains(up) && within.Add(node.Index)))
                {
                    found.Add(node);
                }
            }
            return found;
        }

        static IEnumerable<string> Said(IEnumerable<AndroidTreeNode> nodes) =>
            nodes.SelectMany(node => new[] { node.Text, node.ContentDescription }).OfType<string>();
    }

    /// <summary>
    /// The index in <paramref name="tree"/> of the container the screen's map scrolled, when mapping trusted the item
    /// positions Android gave in it; null otherwise.
    /// </summary>
    internal static int? MappedContainer(IReadOnlyList<AndroidTreeNode> tree, AndroidTestedList? list) =>
        list is { Places.Count: > 0 } ? AndroidScrollContainers.Locate(tree, list.Target, exactBounds: false)?.Index : null;

    /// <summary>
    /// The row and column Android gives <paramref name="item"/>, when they tell it apart as an item of the mapped list: the
    /// item is a child of the <paramref name="mapped"/> container, as <see cref="MappedContainer"/> gives it, no other of
    /// its children in <paramref name="tree"/> gives the same position, and mapping saw that position. Null otherwise: a
    /// list that goes on past what mapping saw keeps the words to tell its stops apart, so its stops do not all look new.
    /// </summary>
    internal static (int Row, int Column)? MappedPosition(AndroidTreeNode item, IEnumerable<AndroidTreeNode> tree,
        AndroidTestedList? list, int? mapped)
    {
        if (mapped is not { } box || item.Parent != box || list is null || item.CollectionItemInfo is not { } given)
        {
            return null;
        }
        var place = (given.RowIndex, given.ColumnIndex);
        return list.Places.Contains(place) &&
            tree.Count(other => other.Parent == box && other.CollectionItemInfo is { } at && (at.RowIndex, at.ColumnIndex) == place) == 1 ?
            place : null;
    }

    /// <summary>
    /// True when the box lies wholly above the other, or beside it on its left, as an item earlier in a list's order does
    /// once the list has scrolled back to show it.
    /// </summary>
    internal static bool Earlier(AndroidNodeBounds box, AndroidNodeBounds other) =>
        box.Bottom <= other.Top || (box.Right <= other.Left && box.Top < other.Bottom && box.Bottom > other.Top);

    /// <summary>
    /// The targets a stop on <paramref name="focused"/> reaches. With the model's proposals, the stop's node is found in the
    /// starting tree, and a target is reached when its Android match is that node or a node it holds with no stop of its
    /// own (see <see cref="AndroidFocusReach.Holds"/>), as a row's text is when TalkBack focuses the row as one item. Those
    /// reached through the node that holds them are added to <paramref name="held"/>, for <see cref="HeldNote"/>.
    /// </summary>
    private static IReadOnlyList<Finding> FocusTargets(List<Finding> findings, AndroidLiveTreeItems original,
        AndroidTreeNode focused, bool proposalsOnly, InvestigationViewport? viewport = null, IReadOnlyList<AndroidTreeNode>? tree = null,
        ISet<Finding>? held = null)
    {
        if (!proposalsOnly)
        {
            return [FocusRow(findings, original, focused, ByItemPosition(focused, tree, original.Nodes, viewport?.List), tree)];
        }
        if (ByItemPosition(focused, tree, original.Nodes, viewport?.List) is { Decided: true } positioned)
        {
            // Android's item positions say which item of the starting tree it is, or that it is none of them.
            return positioned.Node is not { } same || !same.VisibleToUser ? [] : Reached(same);
        }
        Func<AndroidAccessibilityNode, NodeKey> keyOf = viewport is null ? NodeKey.Of : viewport.Key;
        // In a scrolling container whose content has moved since the starting tree, a place says nothing of which item
        // is there: another item can have scrolled to the very place a starting one was.
        var moved = ScrolledAround(focused, tree, original.Nodes, keyOf);
        var key = keyOf(focused);
        var nodes = moved ? [] : original.Nodes.Where(node => node.VisibleToUser && keyOf(node) == key).Take(2).ToArray();
        if (nodes.Length == 0)
        {
            // Moving content moves its nodes after the starting tree: one node with the same identity apart from position.
            var unplaced = Unplaced(focused);
            nodes = original.Nodes.Where(node => node.VisibleToUser && Unplaced(node) == unplaced).Take(2).ToArray();
        }
        if (nodes.Length == 0 && !moved)
        {
            // Content that changes by itself changes its words after the starting tree: one node at the same place.
            var place = AndroidQuietWatch.PlaceOf(focused);
            nodes = original.Nodes.Where(node => node.VisibleToUser && AndroidQuietWatch.PlaceOf(node) == place).Take(2).ToArray();
        }
        return nodes.Length != 1 ? [] : Reached(nodes[0]);

        Finding[] Reached(AndroidTreeNode stop)
        {
            var holds = AndroidFocusReach.Holds(stop, original.Nodes).Where(node => node.VisibleToUser).Select(node => node.Index).ToHashSet();
            var result = findings.Where(finding => finding.Candidate.Item.NodeIndex is { } index && holds.Contains(index) &&
                finding.Candidate.Item.Role != "Inline link").ToArray();
            foreach (var finding in result.Where(finding => finding.Candidate.Item.NodeIndex != stop.Index))
            {
                held?.Add(finding);
            }
            return result;
        }
    }

    /// <summary>
    /// For a target reached through the stop that holds its Android match (see <see cref="FocusTargets"/>), says so: the
    /// stop, and that the match has no stop of its own. Empty for a target whose match is the stop's own node.
    /// </summary>
    internal static string HeldNote(bool held, AndroidTreeNode stop) => !held ? "" :
        $" The focus was on {AndroidTalkBackExploration.ItemLabel(stop)}, which holds the matched node, and the matched node " +
        "can be neither focused nor tapped on its own, so it is reached with the item that holds it (measurement from the tree).";

    /// <summary>
    /// True when <paramref name="focused"/> is inside a scrolling container in <paramref name="tree"/> whose content may
    /// have moved since the starting tree: the container is not found there at the same place, or a node shown inside it,
    /// other than the focused node, the nodes that hold it and the nodes inside it, has no node with the same identity
    /// and place inside it in the starting tree, or no such node is shown, so nothing shows the content stayed put. A
    /// node the quiet watch saw changing by itself is known by its place alone (<paramref name="keyOf"/>). False when the
    /// node is in no scrolling container, or the tree is not known.
    /// </summary>
    internal static bool ScrolledAround(AndroidTreeNode focused, IReadOnlyList<AndroidTreeNode>? tree,
        IReadOnlyList<AndroidTreeNode> original, Func<AndroidAccessibilityNode, NodeKey> keyOf)
    {
        if (tree is null)
        {
            return false;
        }
        var byIndex = new Dictionary<int, AndroidTreeNode>();
        foreach (var each in tree)
        {
            byIndex.TryAdd(each.Index, each);
        }
        var holding = new HashSet<int> { focused.Index };
        AndroidTreeNode? box = null;
        for (var at = focused; at.Parent is { } parent && byIndex.TryGetValue(parent, out var up) && holding.Count < 64; at = up)
        {
            if (up.Scrollable)
            {
                box = up;
                break;
            }
            holding.Add(up.Index);
        }
        if (box is null)
        {
            return false;
        }
        if (AndroidScrollContainers.Locate(original, AndroidScrollContainers.TargetOf(tree, box.Index), exactBounds: false) is not { } then ||
            then.Bounds != box.Bounds)
        {
            return true;
        }
        var before = Below(original, then.Index).Where(node => node.VisibleToUser).Select(node => keyOf(node)).ToHashSet();
        var inFocused = Below(tree, focused.Index).Select(node => node.Index).ToHashSet();
        var others = Below(tree, box.Index).Where(node => node.VisibleToUser && !holding.Contains(node.Index) &&
            !inFocused.Contains(node.Index)).ToArray();
        return others.Length == 0 || others.Any(node => !before.Contains(keyOf(node)));

        // The nodes inside a node, at any depth.
        static IEnumerable<AndroidTreeNode> Below(IReadOnlyList<AndroidTreeNode> nodes, int top)
        {
            var within = new HashSet<int> { top };
            foreach (var node in nodes)
            {
                if (node.Index != top && node.Parent is { } up && within.Contains(up) && within.Add(node.Index))
                {
                    yield return node;
                }
            }
        }
    }

    /// <summary>
    /// The rows a stop on a node Android reports as not visible on screen belongs to, found as <see cref="FocusTargets"/>
    /// finds them, with no row added for a node no row has, and the stop noted on each as reached only while not shown.
    /// <paramref name="where"/> names the input, such as "Tab 9".
    /// </summary>
    private static void CreditHidden(List<Finding> findings, AndroidLiveTreeItems original, bool proposalsOnly,
        InvestigationViewport viewport, (AndroidTreeNode Node, long Event, long Tree, FocusMatch Moved) stop, bool swipe, string where,
        IReadOnlyList<AndroidTreeNode>? tree = null)
    {
        if (tree is not null)
        {
            viewport.NoteStop(swipe ? AndroidInvestigationPasses.Swipe : AndroidInvestigationPasses.Tab, stop.Node, tree, where,
                stop.Event, stop.Tree, shown: false);
            viewport.NoteOrder(swipe ? AndroidInvestigationPasses.Swipe : AndroidInvestigationPasses.Tab, stop.Node, tree,
                viewport.StopKey(stop.Node, tree), forward: !where.Contains("(left)", StringComparison.Ordinal), shown: false);
        }
        var probe = new List<Finding>(findings);
        foreach (var target in FocusTargets(probe, original, stop.Node, proposalsOnly, viewport, tree).Where(findings.Contains))
        {
            if (swipe ? target.SwipedHidden(where) : target.TabbedHidden(where))
            {
                (swipe ? target.Swipe : target.Tab).Add($"Reached on {where} only while Android reported it as not visible on " +
                    $"screen; {(swipe ? "accessibility" : "input")} focus (event {stop.Event}, tree {stop.Tree}). A user can reach it " +
                    "there but not see it, so it is not counted as reached (observation from the event and tree).");
            }
        }
    }

    private static (string Evidence, AndroidTouchOutcome Outcome) AttributeClick(AndroidInteractionTapResult result,
        AndroidAccessibilityEvent[] events, AndroidLiveTreeItems original, AndroidInvestigationCandidate candidate,
        AndroidLiveTreeItems? before = null, InvestigationViewport? viewport = null)
    {
        if (result is { ClickEvent: { } clicked, LabelledNode: { } labelled } && !(result.ShiftedSource &&
            events.FirstOrDefault(item => item.Index == clicked)?.Source is { } exact &&
            original.Nodes.Count(node => node.VisibleToUser && NodeKey.Of(node) == NodeKey.Of(exact)) == 1))
        {
            if (candidate.Item.NodeIndex is not { } wanted || candidate.Item.Role == "Inline link")
            {
                return ($"{result.Evidence} This establishes a click at the sampled point, not the identity of a separate control.",
                    AndroidTouchOutcome.Unclear);
            }
            var byFields = $" The event {(result.ShiftedSource ? "source's bounds were no node's, as when its control is moving" : result.MovedSource ? "source's bounds had moved off the point" : "had no source node")}, so this is " +
                $"matched by the event's window, class and {(result.ByChildText ? "the text its children hold" : "text")}, not by the node itself.";
            return labelled == wanted ?
                ($"Android reported a click on the matched node (event {clicked}).{byFields}", AndroidTouchOutcome.Click) :
                HoldsExpected(labelled, wanted, original.Nodes) ?
                ($"Android reported a click on node {labelled}, {HolderWords} (event {clicked}).{byFields}", AndroidTouchOutcome.Click) :
                ($"Android reported a click on another starting node ({labelled}, event {clicked}), not on the matched node.{byFields}",
                    AndroidTouchOutcome.ClickElsewhere);
        }
        if (result.ClickEvent is not { } index || events.FirstOrDefault(item => item.Index == index)?.Source is not { } source)
        {
            return (result.Evidence, result.ClickEvent.HasValue ? AndroidTouchOutcome.Unclear : result.Outcome);
        }
        if (candidate.Item.NodeIndex is not { } expected || candidate.Item.Role == "Inline link")
        {
            return ($"{result.Evidence} This establishes a click at the sampled point, not the identity of a separate control.",
                AndroidTouchOutcome.Unclear);
        }
        var key = NodeKey.Of(source);
        var nodes = original.Nodes.Where(node => node.VisibleToUser && NodeKey.Of(node) == key).Take(2).ToArray();
        var relabelled = "";
        if (nodes.Length == 0 && !source.Password)
        {
            // A click handler often changes the control's own label, such as Pause
            // becoming Resume, before Android reports the click. Accept only a unique
            // starting node with the same window, package, class, identifiers and bounds.
            nodes = original.Nodes.Where(node => node.VisibleToUser && !node.Password && SamePlace(node, source)).Take(2).ToArray();
            if (nodes.Length == 1 && Label(nodes[0]) is var was && Label(source) is var became && was != became)
            {
                relabelled = $" Its reported label changed from \"{was}\" to \"{became}\".";
            }
        }
        if (nodes.Length != 1)
        {
            // The starting tree has no one node with the source's identity, as when testing went on with the content a few
            // pixels from where the starting tree had it. The tree read just before the tap is the screen the tap was sent
            // to: the source is looked for there, and compared with the matched node as found in that tree.
            if (before is not null && viewport is not null && viewport.InTree(before, expected) is { } expectedNow)
            {
                var sourceKey = viewport.Key(source);
                var now = before.Nodes.Where(node => node.VisibleToUser && viewport.Key(node) == sourceKey).Take(2).ToArray();
                if (now.Length == 0 && !source.Password)
                {
                    now = before.Nodes.Where(node => node.VisibleToUser && !node.Password && SamePlace(node, source)).Take(2).ToArray();
                }
                if (now.Length == 1)
                {
                    var read = $"in the tree read just before the tap (tree {before.SnapshotIndex}), where the matched node is " +
                        $"node {expectedNow.Index}, as the starting tree's nodes were not where Android reported the source";
                    return now[0].Index == expectedNow.Index ?
                        ($"Android reported a click on the matched node (event {index}), found {read}.", AndroidTouchOutcome.Click) :
                        AndroidControlIdentity.IsControlOf(now[0], expectedNow, before.Nodes) ?
                        ($"Android reported a click on node {now[0].Index}, {HolderWords} (event {index}), found {read}.",
                            AndroidTouchOutcome.Click) :
                        ($"Android reported a click on another node ({now[0].Index}, event {index}), not on the matched node, found {read}.",
                            AndroidTouchOutcome.ClickElsewhere);
                }
            }
            return ($"Android reported a click at the point (event {index}), but the matched Android node was not uniquely identified.",
                AndroidTouchOutcome.Unclear);
        }
        return nodes[0].Index == expected ? ($"Android reported a click on the matched node (event {index}).{relabelled}", AndroidTouchOutcome.Click) :
            HoldsExpected(nodes[0].Index, expected, original.Nodes) ?
            ($"Android reported a click on node {nodes[0].Index}, {HolderWords} (event {index}).{relabelled}", AndroidTouchOutcome.Click) :
            ($"Android reported a click on another starting node ({nodes[0].Index}, event {index}), not on the matched node.{relabelled}",
                AndroidTouchOutcome.ClickElsewhere);

        static bool HoldsExpected(int clicked, int expected, IReadOnlyList<AndroidTreeNode> tree) =>
            tree.FirstOrDefault(node => node.Index == expected) is { } wanted &&
            tree.FirstOrDefault(node => node.Index == clicked) is { } node && AndroidControlIdentity.IsControlOf(node, wanted, tree);

        static bool SamePlace(AndroidAccessibilityNode a, AndroidAccessibilityNode b) =>
            a.WindowId == b.WindowId && a.PackageName == b.PackageName && a.ClassName == b.ClassName &&
            a.UniqueId == b.UniqueId && a.ViewId == b.ViewId && a.Bounds == b.Bounds;

        static string Label(AndroidAccessibilityNode node) =>
            string.Join(", ", new[] { node.Text, node.ContentDescription }.Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    /// <summary>What a click on the control that holds the matched node is, by the one rule for which node is the control.</summary>
    private const string HolderWords = "the control that holds the matched node, which does not respond to a touch itself, so a tap on " +
        "the matched node reaches that control (measurement from the tree)";

    /// <summary>Whether a control a tap at the point may reach declares a touch: not one the tree shows drawn under another item.</summary>
    private static bool TouchDeclaredAt(AndroidInteractionSnapshot current, (int X, int Y) point) =>
        current.App.Items?.Nodes is { } nodes &&
        AndroidInteractionExploration.MayReachAt(nodes, point.X, point.Y, AndroidProposalInputPlan.AcceptsTouch).Any();

    /// <summary>
    /// Why a tap at the point is not sent, from the controls Android lists there that the tap may reach, not those the tree
    /// shows drawn under another item: a disabled control, or one whose words hold a risky word, unless the tester allowed
    /// the tap (Decision 2). The risky word is given with its reason.
    /// </summary>
    private static (string Reason, string? Word)? TreeTapRestriction(AndroidInteractionSnapshot start, (int X, int Y) point,
        bool riskAllowed = false)
    {
        foreach (var node in AndroidInteractionExploration.MayReachAt(start.App.Items!.Nodes, point.X, point.Y,
            AndroidProposalInputPlan.AcceptsTouch))
        {
            if (!node.Enabled)
            {
                return ("Android reports a disabled control at the point", null);
            }
            if (!riskAllowed && new[] { node.Text, node.ContentDescription, node.Hint }
                .Concat(node.Actions.Select(action => action.Label)).OfType<string>().Select(AndroidRiskyWords.Word)
                .FirstOrDefault(word => word is not null) is { } word)
            {
                return ($"an Android control at the point suggests a consequential action (the word \"{word}\")", word);
            }
        }
        return null;
    }

    private static Finding FocusRow(List<Finding> rows, AndroidLiveTreeItems original, AndroidTreeNode node,
        (bool Decided, AndroidTreeNode? Node) positioned = default, IReadOnlyList<AndroidTreeNode>? tree = null)
    {
        var key = NodeKey.Of(node);
        // As in FocusTargets, a place says nothing of which item is there once a scrolling container's content has moved.
        var moved = !positioned.Decided && ScrolledAround(node, tree, original.Nodes, NodeKey.Of);
        var matching = positioned.Decided ? positioned.Node is { } same ? [same] : [] : moved ? [] :
            original.Nodes.Where(item => NodeKey.Of(item) == key).Take(2).ToArray();
        if (matching.Length == 0 && !positioned.Decided)
        {
            var unplaced = Unplaced(node);
            matching = original.Nodes.Where(item => Unplaced(item) == unplaced).Take(2).ToArray();
        }
        if (matching.Length == 0 && !positioned.Decided && !moved)
        {
            var place = AndroidQuietWatch.PlaceOf(node);
            matching = original.Nodes.Where(item => AndroidQuietWatch.PlaceOf(item) == place).Take(2).ToArray();
        }
        var index = matching.Length == 1 ? matching[0].Index : (int?)null;
        var label = AndroidTalkBackExploration.ItemLabel(node);
        var existing = rows.Find(row => (index.HasValue && row.Candidate.Item.NodeIndex == index &&
            row.Candidate.Item.Role != "Inline link") || row.Observed == key);
        if (existing is not null)
        {
            return existing;
        }
        var result = new Finding(new(new(label, "No matching Android action declaration in the inventory",
            [index.HasValue ? matching[0].Bounds : node.Bounds], node.Enabled, index, node.ClassName), false, false))
        { Observed = key, HasStartingLocation = index.HasValue };
        rows.Add(result);
        return result;
    }

    private static void NoteExplore(IEnumerable<Finding> rows, string detail, AndroidReachOutcome outcome, string? reason = null)
    {
        foreach (var row in rows)
        {
            row.Explore.Add(detail);
            row.Explored(outcome, reason);
        }
    }

    private static void NoteTap(IEnumerable<Finding> rows, string detail, AndroidTouchOutcome outcome, string? reason = null)
    {
        foreach (var row in rows)
        {
            row.Touch.Add(detail);
            row.Touched(outcome, reason);
        }
    }

    private static string InputProblem(string status) => status switch
    {
        "scope-changed" => "The phone could not confirm the active app, focused window or an unobstructed point.",
        "talkback-unavailable" => "TalkBack Explore by Touch was not verified on the phone; no swipe traversal was substituted.",
        "direct-touch-unavailable" => "The phone did not confirm ordinary input mode without touch exploration or magnification.",
        "gesture-cancelled" => "Android cancelled the gesture. Its response is unknown.",
        "connection-lost" => "The phone companion connection was lost.",
        "expired-or-busy" => "The phone companion was busy or the input request expired.",
        "companion-update-required" => "Update the phone companion to run this investigation.",
        _ => "The companion did not confirm this input.",
    };

    private static bool UnsafeReply(CompanionNavigationReply reply) => reply.Started > 0 ||
        reply.Status is "scope-changed" or "connection-lost" or "expired-or-busy" or "companion-update-required" or "gesture-cancelled";

    /// <summary>True when the label holds a risky word in any of its forms (AndroidRiskyWords).</summary>
    internal static bool SensitiveAction(string label) => AndroidRiskyWords.Word(label) is not null;

    private sealed class Finding(AndroidInvestigationCandidate candidate)
    {
        public AndroidInvestigationCandidate Candidate { get; } = candidate;
        public NodeKey? Observed { get; init; }
        public bool HasStartingLocation { get; init; } = true;
        public List<string> Explore { get; } = [];
        public List<string> Swipe { get; } = [];
        public List<string> Tab { get; } = [];
        public List<string> Touch { get; } = [];
        public List<AndroidInvestigationTapPictures> Pictures { get; } = [];
        private (AndroidReachOutcome Outcome, string? Reason) _explore, _swipe, _tab;
        private (AndroidTouchOutcome Outcome, string? Reason) _touch;
        private bool? _touchDeclared;
        private string? _swipeGap, _tabGap;
        private string? _swipeHidden, _tabHidden;

        public bool SwipeReached => _swipe.Outcome == AndroidReachOutcome.Reached;
        public bool TabReached => _tab.Outcome == AndroidReachOutcome.Reached;

        public void TapDeclared(bool declared) => _touchDeclared = _touchDeclared == true || declared;

        /// <summary>The risky word the target's direct tap was skipped for, if any.</summary>
        public string? RiskWord { get; set; }

        // A target sampled at more than one point keeps its strongest result.
        public void Explored(AndroidReachOutcome outcome, string? reason = null) => Raise(ref _explore, outcome, reason);
        public void Swiped() => Raise(ref _swipe, AndroidReachOutcome.Reached, null);

        /// <summary>
        /// The swipe pass ran to its end without covering the whole screen, so a target it did not reach is reported as
        /// not tested by swipe for <paramref name="reason"/>, not as not reached.
        /// </summary>
        public void SwipeUntested(string reason) => _swipeGap ??= reason;
        public void Tabbed() => Raise(ref _tab, AndroidReachOutcome.Reached, null);

        /// <summary>
        /// The Tab pass could not reach this target for <paramref name="reason"/>, so a target it did not reach is reported
        /// as not tested by Tab, not as not reached.
        /// </summary>
        public void TabUntested(string reason) => _tabGap ??= reason;

        /// <summary>
        /// A swipe or Tab stop reached this target's node while Android reported it as not visible on screen, on
        /// <paramref name="where"/>, such as "swipe 9 (left)". Unless the method also reached it while shown, it is
        /// reported as reached only while not shown, not as not reached. The first such stop is kept, and the return
        /// value says whether this was it.
        /// </summary>
        public bool SwipedHidden(string where) => Hide(ref _swipeHidden, where);
        public bool TabbedHidden(string where) => Hide(ref _tabHidden, where);

        private static bool Hide(ref string? current, string where)
        {
            if (current is not null)
            {
                return false;
            }
            current = where;
            return true;
        }

        /// <summary>The touch result so far, to put back when a later finding replaces one tap's result.</summary>
        public (AndroidTouchOutcome Outcome, string? Reason) TouchState
        {
            get => _touch;
            set => _touch = value;
        }

        public void Touched(AndroidTouchOutcome outcome, string? reason = null)
        {
            if (outcome > _touch.Outcome || _touch.Reason is null && outcome == _touch.Outcome)
            {
                _touch = (outcome, reason);
            }
        }

        private static void Raise(ref (AndroidReachOutcome Outcome, string? Reason) current, AndroidReachOutcome outcome, string? reason)
        {
            if (outcome > current.Outcome || current.Reason is null && outcome == current.Outcome)
            {
                current = (outcome, reason);
            }
        }

        // Swipe and Tab stops are attributed only to a unique matched Android node,
        // so absence means "not reached" only when that pass ran to its own end.
        private (AndroidReachOutcome, string?) Traversal((AndroidReachOutcome Outcome, string? Reason) reached,
            bool completed, string pass, string? gap = null, string? hidden = null)
        {
            if (reached.Outcome == AndroidReachOutcome.Reached)
            {
                return reached;
            }
            if (hidden is not null)
            {
                return (AndroidReachOutcome.ReachedHidden, $"reached on {hidden} only while Android reported it as not visible on screen");
            }
            if (Candidate.ProposalIndex is not null && Candidate.Item.NodeIndex is null)
            {
                return (AndroidReachOutcome.NoTreeMatch, $"no clear Android tree match, so a {pass} stop could not be tied to it");
            }
            if (Candidate.ProposalIndex is not null && Candidate.Item.Role == "Inline link")
            {
                return (AndroidReachOutcome.Unclear,
                    $"an inline link shares its Android node with surrounding text, so a {pass} stop could not be tied to it");
            }
            if (completed && gap is not null)
            {
                return (AndroidReachOutcome.NotRun, gap);
            }
            return (completed ? AndroidReachOutcome.NotReached : AndroidReachOutcome.NotRun, null);
        }

        /// <summary>
        /// The line for a target a pass gave no line of its own, led by the word the results table uses for its outcome.
        /// </summary>
        private static string Unverified((AndroidReachOutcome Outcome, string? Reason) result, string pass) => result switch
        {
            (var outcome, { } reason) => $"{AndroidInvestigationSummary.Word(outcome)}: {reason}.",
            (AndroidReachOutcome.NotReached, _) => $"Not reached: the {pass} pass ended without reaching it.",
            _ => "Not tested in this run."
        };

        public AndroidInvestigationFinding Result(AndroidInteractionSnapshot? picture, bool swipeCompleted, bool tabCompleted)
        {
            var swipe = Traversal(_swipe, swipeCompleted, "swipe", _swipeGap, _swipeHidden);
            var tab = Traversal(_tab, tabCompleted, "Tab", _tabGap, _tabHidden);
            (AndroidTouchOutcome Outcome, string? Reason) touch = _touch.Outcome != AndroidTouchOutcome.NotRun || _touch.Reason is not null ? _touch :
                Candidate.TapSkipReason is { } skip ? (AndroidTouchOutcome.Skipped, skip) :
                Candidate.Item.Enabled == false ? (AndroidTouchOutcome.Skipped, "Android reports disabled") :
                Candidate.Tap ? (AndroidTouchOutcome.NotRun, null) : (AndroidTouchOutcome.Skipped, "not a direct-tap candidate");
            return new(Candidate.Item,
                Explore.Count > 0 ? Explore : [Unverified(_explore, "Explore by Touch")],
                Tab.Count > 0 ? Tab : [Unverified(tab, "Tab")],
                Touch.Count > 0 ? Touch : [touch.Reason is { } reason ? $"{AndroidInvestigationSummary.Word(touch.Outcome)}: {reason}." :
                    "Not tested in this run."])
            {
                ProposalIndex = Candidate.ProposalIndex,
                Behind = Candidate.Behind,
                Swipe = Swipe.Count > 0 ? Swipe : [Unverified(swipe, "swipe")],
                StartingLocation = HasStartingLocation && picture is not null ?
                    AndroidInvestigationPictures.Locate(picture, Candidate.Item.Boxes) : null,
                TapPictures = Pictures.ToArray(),
                SwipeOutcome = swipe.Item1,
                SwipeReason = swipe.Item2,
                ExploreOutcome = _explore.Outcome,
                ExploreReason = _explore.Reason,
                TabOutcome = tab.Item1,
                TabReason = tab.Item2,
                TouchOutcome = touch.Item1,
                TouchReason = touch.Item2,
                TouchDeclaredAtTap = _touchDeclared,
                RiskWord = RiskWord,
                VisionLabel = Candidate.VisionLabel
            };
        }
    }

    /// <summary>True when at least half of <paramref name="bounds"/> lies inside one of <paramref name="areas"/>.</summary>
    internal static bool MostlyInside(IReadOnlyList<AndroidNodeBounds> areas, AndroidNodeBounds bounds)
    {
        var size = (long)Math.Max(0, bounds.Right - bounds.Left) * Math.Max(0, bounds.Bottom - bounds.Top);
        return size > 0 && areas.Any(area => AndroidInteractionInventory.Intersection(area, bounds) is { } shared &&
            2L * (shared.Right - shared.Left) * (shared.Bottom - shared.Top) >= size);
    }

    private sealed class InvestigationViewport
    {
        private VisibleTree _original;
        private Dictionary<int, NodeKey> _matchedTargets;
        private readonly AndroidLiveTreeItems _originalItems;
        private readonly HashSet<int> _targetIds;
        private readonly (NodeKey Identity, AndroidNodeBounds Box)[] _anchors;
        private readonly ViewportNode[] _legacyNodes;
        private AndroidLiveTreeItems _last;
        private VisibleTree _live;
        private bool _legacyMatches = true;
        private HashSet<NodeKey> _relocated = [];

        public InvestigationViewport(AndroidInteractionSnapshot start, AndroidLiveTreeItems original, List<Finding>? proposals)
        {
            Start = start;
            Transition = start.App.Window.TransitionTimeMilliseconds;
            ProposalsOnly = proposals is not null;
            Picture = ProposalsOnly && start.Frame is { } frame ? new(frame) : null;
            _original = _live = new(original, Key);
            _originalItems = original;
            _last = original;
            _startFocusAreas = FocusAreas(original.Nodes, start.App.Window.Bounds);
            _legacyNodes = ProposalsOnly ? [] : Nodes(original);
            _targetIds = proposals?.Select(finding => finding.Candidate.Item.NodeIndex).OfType<int>().ToHashSet() ?? [];
            _matchedTargets = _original.Nodes.Where(node => _targetIds.Contains(node.Index))
                .ToDictionary(node => node.Index, node => Key(node));
            var controlIds = proposals?.Where(finding => finding.Candidate.Item.Role != "Inline link")
                .Select(finding => finding.Candidate.Item.NodeIndex).OfType<int>().ToHashSet() ?? [];
            _anchors = controlIds.Count < 2 ? [] : UniqueLocations(_original.Nodes)
                .Where(entry => controlIds.Contains(entry.Value.Index))
                .Select(entry => (Identity: entry.Key, Box: AndroidInteractionInventory.Intersection(entry.Value.Bounds, start.App.Window.Bounds)))
                .Where(entry => entry.Box is not null)
                .Select(entry => (entry.Identity, entry.Box!)).ToArray();
        }

        public AndroidInteractionSnapshot Start { get; }
        public bool ProposalsOnly { get; }

        /// <summary>The starting tree's nodes the model's proposals are matched to, when testing is of proposals only; else null.</summary>
        public IReadOnlySet<int>? TargetIds => ProposalsOnly ? _targetIds : null;

        private bool _listEverScrolled;
        private AndroidLiveTreeItems? _layoutFor;
        private AndroidContentMove? _layoutMove;

        /// <summary>
        /// A scroll container, other than the mapped list, whose content <paramref name="items"/> shows moved within it since
        /// the investigation began: the screen's layout changed, as when a panel slides open or a page moves to bring a
        /// view on screen, though no scroll event came from it. Its items are judged where they are on the screen, so a
        /// panel whose own box slides, with its items, counts too. Once the mapped list has scrolled, only containers whose
        /// own box stayed where it was count, as the list's scrolling can carry others along, as a row of chips in a header
        /// that collapses when the list below it scrolls. Left out are the mapped list and the containers inside it or
        /// holding it, whose movement the mapped-list checks judge, and containers mostly inside an area the quiet watch saw
        /// changing by itself, and the container whose content testing follows (see <see cref="Follow"/>). A container inside the
        /// followed one moves with its content, so it is judged as after the mapped list scrolled: only by its own box staying
        /// where it was. Null when none moved.
        /// </summary>
        public AndroidContentMove? LayoutMoved(AndroidLiveTreeItems? items)
        {
            if (items is null)
            {
                return null;
            }
            if (ReferenceEquals(items, _layoutFor))
            {
                return _layoutMove;
            }
            _layoutFor = items;
            // After a rebased return, the screen as it came back (see Rebase).
            var start = _rebasedItems?.Nodes ?? Start.App.Items?.Nodes ?? _originalItems.Nodes;
            var byIndex = start.ToDictionary(node => node.Index);
            var list = List is { } tested ? AndroidScrollContainers.Locate(start, tested.Target, exactBounds: false)?.Index : null;
            // Found by its place in the starting tree, as a target's path is a list that two equal targets need not share.
            var followedNode = Followed is { } followed ? AndroidScrollContainers.Locate(start, followed.Target, exactBounds: false)?.Index : null;
            bool Within(int inner, int outer)
            {
                for (int? at = inner; at is { } index && byIndex.TryGetValue(index, out var node); at = node.Parent)
                {
                    if (index == outer)
                    {
                        return true;
                    }
                }
                return false;
            }
            bool Counted(AndroidScrollContainer container)
            {
                if (list is { } listNode && (Within(container.Node, listNode) || Within(listNode, container.Node)) ||
                    followedNode == container.Node ||
                    !byIndex.TryGetValue(container.Node, out var was) || MostlyMoving(was.Bounds) ||
                    AndroidScrollContainers.Locate(items.Nodes, container.Target, exactBounds: false) is not { } now)
                {
                    return false;
                }
                // A container inside the one testing follows is carried by that one's movement, as a list is carried by
                // the page it sits in, so it counts only if its own box stayed put, as after the mapped list scrolled.
                var carried = followedNode is { } outer && Within(container.Node, outer);
                return !(_listEverScrolled || carried) ||
                    Math.Abs(now.Bounds.Left - was.Bounds.Left) <= 2 && Math.Abs(now.Bounds.Top - was.Bounds.Top) <= 2;
            }
            return _layoutMove = AndroidScrollMovement.Moving(start, items.Nodes, Counted);
        }

        /// <summary>
        /// The container whose content moved within it to show the item that a swipe or Tab moved focus to, which testing
        /// follows until the recorder puts the content back (see <see cref="Follow"/>); null otherwise.
        /// </summary>
        public AndroidContentMove? Followed { get; private set; }

        /// <summary>How testing went on through changes of layout and how the content was put back, in words, for the report.</summary>
        public List<string> LayoutNotes { get; } = [];

        /// <summary>
        /// Each swipe after which TalkBack scrolled a container that sent no scroll event and moved no focus, in words, for the
        /// review list (see <see cref="UnfocusedScroll"/>).
        /// </summary>
        public List<string> UnfocusedScrolls { get; } = [];

        /// <summary>
        /// Follows the content of a container that moved to show the item a swipe or Tab moved focus to: the pass goes on,
        /// with the container's area left out of the picture checks while it is away, as the mapped list's is while it is
        /// scrolled, and the recorder puts the content back before the next method.
        /// </summary>
        public void Follow(AndroidContentMove moved, string note)
        {
            Followed = moved;
            _layoutFor = null;
            LayoutNotes.Add(note);
        }

        /// <summary>Ends the following once the recorder has put the content back where it was when testing began.</summary>
        public void PutBack(string note)
        {
            Followed = null;
            _layoutFor = null;
            LayoutNotes.Add(note);
        }

        // The content moves taken as the screen's layout at confirmed returns (see Rebase), oldest first, with the tree and
        // picture of the latest such return and words for it.
        private readonly List<AndroidContentMove> _rebased = [];
        private AndroidLiveTreeItems? _rebasedItems;
        private VisibleTree? _rebasedTree;
        private AndroidLivePreviewFrame? _rebasedFrame;
        private string? _rebasedAt;

        /// <summary>How many times a confirmed return was taken as the screen's layout from then on (see <see cref="Rebase"/>).</summary>
        public int Rebases => _rebased.Count;

        /// <summary>The tree that later layout checks compare with, in words for the report.</summary>
        public string LayoutBase => _rebasedAt ?? $"tree {Start.App.Items?.SnapshotIndex}, read when the investigation began";

        /// <summary>The picture that later point checks compare with: the one of the latest rebased return, or else the starting one.</summary>
        public AndroidLivePreviewFrame PictureBase => _rebasedFrame ?? Start.Frame!;

        /// <summary>
        /// Takes <paramref name="current"/>, the screen as it came back after a tap that left it, as the layout from now on,
        /// once the return was confirmed with the content of a container <paramref name="moved"/> a little away from where it
        /// was, with no scroll event, as an app's page can settle a few pixels off when it is shown again. The checks that
        /// confirmed the return are the limit on how far it may be: later layout checks compare with this tree, later
        /// picture checks with this picture in the container's area, and each planned point inside the container moves with
        /// it (see <see cref="AsReturned"/>). Only a confirmed return changes the baseline; swipes and Tab presses are still
        /// checked as before.
        /// </summary>
        public void Rebase(AndroidInteractionSnapshot current, AndroidContentMove moved, string action, string note, string? at = null)
        {
            if (current.App.Items is not { } items)
            {
                return;
            }
            var areas = new List<AndroidNodeBounds> { moved.Target.Bounds };
            if (AndroidScrollContainers.Locate(items.Nodes, moved.Target, exactBounds: false) is { } now)
            {
                areas.Add(now.Bounds);
            }
            _rebased.Add(moved);
            _rebasedItems = items;
            _rebasedTree = new(items, Key);
            _rebasedFrame = current.Frame;
            _rebasedAt = at ?? $"tree {items.SnapshotIndex}, read when the return after {action} was confirmed";
            _layoutFor = null;
            if (current.Frame is { } frame)
            {
                Picture?.Rebase(frame, areas);
            }
            LayoutNotes.Add(note);
        }

        /// <summary>
        /// Where a point planned on the starting screen is on the screen as it came back: moved with each container whose
        /// content a rebased return showed moved (see <see cref="Rebase"/>), when its center is inside that container and not
        /// inside a target that return found where it was (see <see cref="AndroidContentMove.Stayed"/>).
        /// </summary>
        public AndroidNodeBounds AsReturned(AndroidNodeBounds box)
        {
            foreach (var moved in _rebased)
            {
                // A target found where it was, as a layer drawn over the container or an item fixed in it can be, keeps its point.
                if (AndroidInteractionInventory.Contains(moved.Target.Bounds, CenterPixel(box)) &&
                    !moved.Stayed.Any(stayed => AndroidInteractionInventory.Contains(stayed, CenterPixel(box))))
                {
                    box = moved.Axis == AndroidScrollAxis.Horizontal ?
                        new(box.Left + moved.Shift, box.Top, box.Right + moved.Shift, box.Bottom) :
                        new(box.Left, box.Top + moved.Shift, box.Right, box.Bottom + moved.Shift);
                }
            }
            return box;
        }

        /// <summary>
        /// How far, along <paramref name="axis"/>, the layout from now on takes the content of the container
        /// <paramref name="target"/> names as moved from where it was when testing began (see <see cref="AsReturned"/>).
        /// </summary>
        public int RebasedShift(AndroidScrollTarget target, AndroidScrollAxis axis) => _rebased
            .Where(moved => moved.Axis == axis && AndroidInteractionInventory.Contains(moved.Target.Bounds, CenterPixel(target.Bounds)))
            .Sum(moved => moved.Shift);

        /// <summary>True when <paramref name="box"/> overlaps a container whose content a rebased return showed moved.</summary>
        private bool InRebased(AndroidNodeBounds box) =>
            _rebased.Any(moved => AndroidInteractionInventory.Intersection(moved.Target.Bounds, box) is not null);

        /// <summary>
        /// The areas of the container testing follows: where it was when testing began and where it is in
        /// <paramref name="nodes"/>, as content that moves within it, or a panel whose box slides, changes the picture
        /// there and under it.
        /// </summary>
        public IEnumerable<AndroidNodeBounds> LayoutAreas(IReadOnlyList<AndroidTreeNode>? nodes)
        {
            if (Followed is { } moved)
            {
                yield return moved.Target.Bounds;
                if (nodes is not null && AndroidScrollContainers.Locate(nodes, moved.Target, exactBounds: false) is { } now &&
                    now.Bounds != moved.Target.Bounds)
                {
                    yield return now.Bounds;
                }
            }
        }

        private IReadOnlyList<AndroidNodeBounds> _layoutAreas = [];

        /// <summary>The picture the model's proposals were read from.</summary>
        public AndroidLivePreviewFrame? ProposalFrame { get; init; }

        /// <summary>On a panel drawn over another screen in the same window, the panel's area; null otherwise.</summary>
        public AndroidNodeBounds? Panel { get; init; }

        /// <summary>Focus stops outside the panel, on the screen behind it, in words for the review list.</summary>
        public List<string> Behind { get; } = [];

        /// <summary>The methods that reached the screen behind the panel, in the order first seen.</summary>
        public List<string> BehindMethods { get; } = [];

        private readonly HashSet<(string, string?, string?, string?, string?, AndroidNodeBounds)> _behind = [];

        /// <summary>
        /// Notes a focus stop outside the panel, on the screen behind it: a node whose centre is outside the panel and
        /// that does not hold the whole panel, as the window's own containers do. Each node is listed once per method.
        /// </summary>
        public void NoteBehind(string method, string how, AndroidTreeNode node, long focusEvent, long tree)
        {
            if (Panel is not { } panel || !node.VisibleToUser || AndroidInWindow.Inside(node.Bounds, panel) ||
                AndroidInteractionInventory.Contains(node.Bounds, panel) ||
                !_behind.Add((method, node.ClassName, node.ViewId, node.Text, node.ContentDescription, node.Bounds)))
            {
                return;
            }
            if (!BehindMethods.Contains(method))
            {
                BehindMethods.Add(method);
            }
            // The item's label already names its class.
            Behind.Add($"{how} reached {AndroidTalkBackExploration.ItemLabel(node)}, outside the panel, on the screen " +
                $"behind it (observation from the focus event {focusEvent} and tree {tree}).");
        }

        /// <summary>The quiet watch, once it has run.</summary>
        public AndroidQuietWatch? Watch { get; private set; }

        /// <summary>The areas the quiet watch saw changing by themselves, left out of every picture comparison.</summary>
        public IReadOnlyList<AndroidNodeBounds> WatchedAreas { get; private set; } = [];

        private long _followedFrom;
        private AndroidNodeBounds? _held;

        /// <summary>
        /// Marks the watch as taken from another investigation, with its moving content followed again from phone time
        /// <paramref name="from"/> only, but for the content inside <paramref name="held"/>, which the recorder's tap holds still.
        /// </summary>
        public void FollowedFrom(long from, AndroidNodeBounds? held)
        {
            _followedFrom = from;
            _held = held;
        }

        /// <summary>
        /// The phone time from which the quiet of the moving content in <paramref name="area"/> is counted: its last change,
        /// or when it was followed again after a time nothing followed it, whichever is later. Quiet that was not seen
        /// is not counted.
        /// </summary>
        public long QuietSince(AndroidNodeBounds area, long lastChange) =>
            _held is { } held && HeldInside(area, held) ? lastChange : Math.Max(lastChange, _followedFrom);

        /// <summary>
        /// Takes the watch's nodes and regions. A watched node is known by its place, without its text or description,
        /// which change by themselves, so a target there can still be reverified; no new motion is learned in its area.
        /// </summary>
        public void SetWatch(AndroidQuietWatch watch, AndroidNodeBounds? held = null)
        {
            Watch = watch;
            _known = new();
            WatchedAreas = held is { } still ? watch.Areas.Where(area => !HeldInside(area, still)).ToArray() : watch.Areas;
            var tiles = watch.AllTiles();
            for (var tile = 0; tile < tiles.Length; tile++)
            {
                _inputTiles[tile] |= tiles[tile];
            }
            if (watch.Places.Count == 0)
            {
                return;
            }
            _original = new(_originalItems, Key);
            _live = new(_last, Key);
            _rebasedTree = _rebasedItems is { } rebased ? new(rebased, Key) : null;
            _matchedTargets = _original.Nodes.Where(node => _targetIds.Contains(node.Index))
                .ToDictionary(node => node.Index, node => Key(node));
        }

        /// <summary>A node's identity for this screen: its place alone for a node the quiet watch saw changing.</summary>
        public NodeKey Key(AndroidAccessibilityNode node)
        {
            var key = NodeKey.Of(node);
            if (Watch is not { Places.Count: > 0 } watch)
            {
                return key;
            }
            var place = key with { Text = null, Description = null };
            return watch.Places.Contains(place) ? place : key;
        }

        /// <summary>
        /// A focus stop's key for telling stops apart. A node in an item of the mapped list is told apart by that item's
        /// row and column, when Android gives them, no other item of the list in view gives the same, and mapping saw
        /// and trusted that position: a list reuses its rows, so a later item can have words no other node in view has
        /// and still be the same words as an item reached earlier, further along. Rows mapping did not see keep the rule
        /// below, so a list that goes on past them cannot make every stop new. Otherwise, its identity apart from position
        /// when no other node of its tree has that identity, so a stop on moving content is the same stop wherever the
        /// content has moved it.
        /// Where others share it, as each item's "Read story" button in a list does, a node in an item of a scrolling
        /// container is told apart by that item, when that alone tells it apart: a list reuses its rows as it scrolls,
        /// so another item's button can come to the very place an earlier one was. Otherwise <see cref="Key"/>, with its
        /// bounds.
        /// </summary>
        public NodeKey StopKey(AndroidAccessibilityNode node, IEnumerable<AndroidAccessibilityNode> tree)
        {
            var known = Known(tree);
            if (known.StopKeys.TryGetValue(node, out var stopKey))
            {
                return stopKey;
            }
            Stopping.ThrowIfCancellationRequested();
            stopKey = known.StopKeys[node] = NewStopKey(node, known);
            return stopKey;
        }

        private NodeKey NewStopKey(AndroidAccessibilityNode node, KnownTree known)
        {
            var key = Key(node);
            if (key != NodeKey.Of(node))
            {
                return key;
            }
            var unplaced = Unplaced(node);
            if (node is AndroidTreeNode rowNode && InItem(rowNode, known, mappedRow: true) is { } row)
            {
                return unplaced with { Item = row };
            }
            var alike = known.Alike.TryGetValue(unplaced, out var sharing) ? sharing : [];
            if (alike.Count < 2)
            {
                return unplaced;
            }
            if (node is AndroidTreeNode treeNode && InItem(treeNode, known) is { } item)
            {
                var same = 0;
                foreach (var other in alike)
                {
                    // Many nodes can share one identity, as the markers of a map do, so Stop is heeded between them.
                    Stopping.ThrowIfCancellationRequested();
                    if (other is AndroidTreeNode otherNode && InItem(otherNode, known) == item && ++same > 1)
                    {
                        break;
                    }
                }
                if (same == 1)
                {
                    return unplaced with { Item = item };
                }
            }
            return key;
        }

        /// <summary>
        /// Stopped by the tester: while it is set, working out stop keys ends with the stop, so a screen whose nodes take
        /// long to tell apart cannot hold up Stop. Cleared once the screen's input has ended, for the report.
        /// </summary>
        public CancellationToken Stopping { get; set; }

        /// <summary>
        /// What is known of one tree read: its nodes by place, each node's children in order, the nodes sharing each
        /// identity apart from position, and each node's item and stop key once worked out. A stop key depends only on the
        /// node, its tree, the quiet watch and the mapped list, so it is worked out once per tree, not again for every
        /// node it is compared with; without this, a screen with hundreds of nodes sharing one identity, as a map's
        /// markers do, took minutes for every stop.
        /// </summary>
        private sealed class KnownTree
        {
            public required IReadOnlyList<AndroidTreeNode> Nodes { get; init; }
            public required Dictionary<int, AndroidTreeNode> ByIndex { get; init; }
            public required Dictionary<int, AndroidTreeNode[]> Children { get; init; }
            public required Dictionary<NodeKey, List<AndroidAccessibilityNode>> Alike { get; init; }
            public int? MappedIndex { get; init; }
            public Dictionary<(int Index, bool MappedRow), string?> Items { get; } = [];
            public Dictionary<int, (string Name, Dictionary<NodeKey, List<int>> Places)> ItemWords { get; } = [];
            public Dictionary<AndroidAccessibilityNode, NodeKey> StopKeys { get; } = new(ReferenceEqualityComparer.Instance);
        }

        // The trees worked on, kept while each is in use; renewed when the quiet watch, and with it each node's key, changes.
        private ConditionalWeakTable<object, KnownTree> _known = new();

        private KnownTree Known(IEnumerable<AndroidAccessibilityNode> tree) => _known.GetValue(tree, _ =>
        {
            var byIndex = new Dictionary<int, AndroidTreeNode>();
            foreach (var each in tree.OfType<AndroidTreeNode>())
            {
                byIndex.TryAdd(each.Index, each);
            }
            var nodes = tree.OfType<AndroidTreeNode>().ToList();
            return new KnownTree
            {
                Nodes = nodes,
                ByIndex = byIndex,
                Children = byIndex.Values.Where(each => each.Parent is not null).GroupBy(each => each.Parent!.Value)
                    .ToDictionary(group => group.Key, group => group.OrderBy(each => each.Index).ToArray()),
                Alike = tree.GroupBy(Unplaced).ToDictionary(group => group.Key, group => group.ToList()),
                MappedIndex = MappedContainer(nodes, List)
            };
        });

        /// <summary>
        /// The item of a scrolling container that holds <paramref name="node"/>, with the node's place in it, in words:
        /// the item is the container's child it is in, or, where that child is a wrapper with no words or actions of its
        /// own that covers the container, as a scroll view's column does, the wrapper's child. The item is named by its
        /// place in the list where Android's collection item information gives it, otherwise by its own words, and the
        /// node's place is which of the item's nodes with its identity it is, in tree order. Null when the node is in no
        /// scrolling container, or the item has neither. With <paramref name="mappedRow"/>, null too unless the container is
        /// the mapped list and the item is its own child, giving a position mapping trusted that no other child in view gives.
        /// </summary>
        private string? InItem(AndroidTreeNode node, IEnumerable<AndroidAccessibilityNode> tree, bool mappedRow = false) =>
            InItem(node, Known(tree), mappedRow);

        private string? InItem(AndroidTreeNode node, KnownTree known, bool mappedRow = false)
        {
            if (known.Items.TryGetValue((node.Index, mappedRow), out var said))
            {
                return said;
            }
            said = known.Items[(node.Index, mappedRow)] = NewInItem(node, known, mappedRow);
            return said;
        }

        private string? NewInItem(AndroidTreeNode node, KnownTree known, bool mappedRow)
        {
            var path = new List<AndroidTreeNode> { node };
            AndroidTreeNode? container = null;
            for (var at = node; at.Parent is { } parent && known.ByIndex.TryGetValue(parent, out var up) && path.Count < 64; at = up)
            {
                if (up.Scrollable)
                {
                    container = up;
                    break;
                }
                path.Add(up);
            }
            if (container is null)
            {
                return null;
            }
            // From the container's child down: wrappers that cover the container are looked through.
            var level = path.Count - 1;
            while (level > 0 && Covering(path[level], container))
            {
                level--;
            }
            var item = path[level];
            if (mappedRow && MappedPosition(item, known.ByIndex.Values, List, known.MappedIndex) is null)
            {
                return null;
            }
            if (!known.ItemWords.TryGetValue(item.Index, out var words))
            {
                var inside = Below(item).Prepend(item).ToArray();
                var name = item.CollectionItemInfo is { } place ? $"row {place.RowIndex}, column {place.ColumnIndex}" :
                    string.Join(" ", inside.Where(each => each.VisibleToUser)
                        .SelectMany(each => new[] { each.Text, each.ContentDescription }).OfType<string>()
                        .Where(text => text.Trim().Length > 0).Select(text => text.Trim()));
                var places = new Dictionary<NodeKey, List<int>>();
                foreach (var each in inside)
                {
                    var identity = Unplaced(each);
                    if (!places.TryGetValue(identity, out var indexes))
                    {
                        places[identity] = indexes = [];
                    }
                    indexes.Add(each.Index);
                }
                words = known.ItemWords[item.Index] = (name, places);
            }
            if (words.Name.Length == 0)
            {
                return null;
            }
            var nth = words.Places.TryGetValue(Unplaced(node), out var alike) ? alike.IndexOf(node.Index) : -1;
            return $"{words.Name}; {nth + 1}";

            // The nodes under the item in tree order, children in order of place, found by walking down from it.
            IEnumerable<AndroidTreeNode> Below(AndroidTreeNode top)
            {
                var below = new List<AndroidTreeNode>();
                var walked = new HashSet<int>();
                var waiting = new Stack<AndroidTreeNode>();
                waiting.Push(top);
                while (waiting.Count > 0)
                {
                    var at = waiting.Pop();
                    if (!walked.Add(at.Index))
                    {
                        continue;
                    }
                    if (!ReferenceEquals(at, top))
                    {
                        below.Add(at);
                    }
                    if (known.Children.TryGetValue(at.Index, out var children))
                    {
                        for (var child = children.Length - 1; child >= 0; child--)
                        {
                            waiting.Push(children[child]);
                        }
                    }
                }
                return below;
            }

            static bool Covering(AndroidTreeNode wrapper, AndroidTreeNode box) =>
                string.IsNullOrWhiteSpace(wrapper.Text) && string.IsNullOrWhiteSpace(wrapper.ContentDescription) && !wrapper.Clickable &&
                !wrapper.LongClickable && !wrapper.Focusable && !wrapper.ScreenReaderFocusable &&
                AndroidScrollContainers.Intersect(wrapper.Bounds, box.Bounds) == box.Bounds;
        }

        public bool Watched(AndroidAccessibilityNode? node) =>
            node is not null && Watch?.Places.Contains(AndroidQuietWatch.PlaceOf(node)) == true;

        /// <summary>The scroll events let through because they reported no movement; see <see cref="IsStillScroll"/>.</summary>
        public IReadOnlyList<long> StillScrolls => _stillScrolls;
        private readonly List<long> _stillScrolls = [];

        public void NoteStillScroll(long index)
        {
            if (!_stillScrolls.Contains(index))
            {
                _stillScrolls.Add(index);
            }
        }

        /// <summary>The scroll events let through as the followed container's move; see <see cref="CarriedStill"/>.</summary>
        public IReadOnlyList<long> CarriedScrolls => _carriedScrolls;
        private readonly List<long> _carriedScrolls = [];

        // Window events for windows no list showed, held until the picture check after them passes, and those noted.
        private readonly SortedDictionary<long, string> _unlistedHeld = [];
        private readonly HashSet<long> _unlistedNoted = [];

        /// <summary>Holds the words for a window event no window list explains until the picture check after it passes.</summary>
        public void HoldUnlistedWindow(long index, string note)
        {
            if (!_unlistedNoted.Contains(index))
            {
                _unlistedHeld[index] = note;
            }
        }

        /// <summary>Adds the held window events to the layout notes once the picture check after them has passed.</summary>
        public void NoteUnlistedWindows()
        {
            foreach (var (index, note) in _unlistedHeld)
            {
                if (_unlistedNoted.Add(index))
                {
                    LayoutNotes.Add(note);
                }
            }
            _unlistedHeld.Clear();
        }

        public void NoteCarriedScroll(long index, string note)
        {
            if (!_carriedScrolls.Contains(index))
            {
                _carriedScrolls.Add(index);
                LayoutNotes.Add(note);
            }
        }

        /// <summary>The list the screen's map scrolled, which testing input may scroll; null when the screen was not mapped.</summary>
        public AndroidTestedList? List { get; init; }

        /// <summary>
        /// True from a scroll of the mapped list during testing until the recorder has scrolled it back to the start.
        /// While it is true, the list's area is left out of the picture check and its controls do not count as moved.
        /// </summary>
        public bool Scrolled { get; private set; }

        /// <summary>
        /// The input in flight at the latest scroll of the mapped list during testing, null for none, with Android's scroll
        /// event; null before any.
        /// </summary>
        public (string? Action, long Event)? LastScroll { get; private set; }

        /// <summary>
        /// Where testing began, in words, for the notes on scrolling the list back there: the start, or, on a segment further
        /// down a long screen, where mapping read it.
        /// </summary>
        public string Home => List?.Segment is { } segment ? AndroidSegmentRuns.Place(segment) : "the start";

        /// <summary>True while the recorder scrolls the list back to the start, which is setup, not test evidence.</summary>
        public bool Returning { get; set; }

        /// <summary>
        /// What the recorder was scrolling the list back to the start before, in words, when the tester stopped the run
        /// during that return; null otherwise.
        /// </summary>
        public string? StoppedReturning { get; set; }

        /// <summary>How testing went on through scrolls of the mapped list and back to its start, in words, for the report.</summary>
        public IReadOnlyList<string> ListNotes => _episode is null ? _listNotes : [.. _listNotes, Episode()];

        private readonly List<string> _listNotes = [];
        private AndroidNodeBounds? _listNow;

        // The scrolls since the list was last at its start: the first input and event, the last input, and how many inputs.
        private (string First, long Event, string Last, HashSet<string> Inputs)? _episode;

        private string Episode()
        {
            var (first, index, last, inputs) = _episode!.Value;
            return (inputs.Count == 1 ? $"{Capital(first)} scrolled the mapped list" :
                    $"From {first} to {last}, {inputs.Count} inputs scrolled the mapped list") +
                $" (Android's scroll event {index} first), and testing went on with the list's area left out of the screen-change " +
                "check (observation from the events).";
        }

        private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

        /// <summary>
        /// True when the scroll event came from the mapped list: the source has its class, and the bounds it has in the
        /// tree or had at the start. Testing goes on, and the first scroll by each input is noted; the recorder's own
        /// return to the start is not. <paramref name="way"/> is the way the input moves through the items, 1 to the next
        /// and -1 to the previous, or null when it has none, for telling when the list moved on by itself.
        /// </summary>
        public bool ListScroll(AndroidAccessibilityEvent entry, AndroidLiveTreeItems items, string? action, int? way = null)
        {
            if (!FromList(entry, items, out var located))
            {
                return false;
            }
            var listNow = located?.Bounds ?? entry.Source!.Bounds;
            _listNow = listNow;
            if (!Returning)
            {
                if (Unmoved(entry, items, listNow))
                {
                    if (!_listStill.Contains(entry.Index))
                    {
                        _listStill.Add(entry.Index);
                    }
                    return true;
                }
                Scrolled = true;
                _listEverScrolled = true;
                LastScroll = (action, entry.Index);
                _viewScrolls.Add(entry);
                var input = action ?? "content that moved with no recorder input in flight";
                _episode ??= (input, entry.Index, input, []);
                _episode.Value.Inputs.Add(input);
                _episode = _episode.Value with { Last = input };
                if (action is not null)
                {
                    RunOn(entry, action, way);
                }
            }
            return true;
        }

        /// <summary>
        /// True when a scroll event from the mapped list did not move it. An Android list can send a scroll event whenever
        /// it lays out its rows again, as when keyboard focus moves between them, so the event alone does not show
        /// movement. The list counts as unmoved only when the event reports no scroll distance (0, or -1 for unknown), a
        /// tree read after the event shows the list in the same place, and every node inside it is where it was, with the
        /// same words, as in the tree the last check passed. A tree read before the event cannot show this: the check first
        /// asks for a fresh read and waits for it (see <see cref="AwaitsLaterTree"/>), and when none comes the event counts
        /// as a scroll, as it does for any other doubt.
        /// </summary>
        private bool Unmoved(AndroidAccessibilityEvent entry, AndroidLiveTreeItems items, AndroidNodeBounds now)
        {
            if (List is not { } list || entry.ScrollDeltaX is not (0 or -1) || entry.ScrollDeltaY is not (0 or -1) ||
                items.StartedPhoneNanoseconds <= 0 || items.StartedPhoneNanoseconds < entry.ReceivedPhoneNanoseconds ||
                AndroidScrollContainers.Locate(_last.Nodes, list.Target, exactBounds: false) is not { } before ||
                before.Bounds != now)
            {
                return false;
            }
            static NodeKey[] Inside(IEnumerable<AndroidTreeNode> nodes, AndroidNodeBounds area) => nodes
                .Where(node => node.VisibleToUser && node.Bounds != area && AndroidInteractionInventory.Contains(area, node.Bounds))
                .Select(NodeKey.Of).ToArray();
            var then = Inside(_last.Nodes, now);
            var shown = Inside(items.Nodes, now);
            return then.Length > 0 && then.Length == shown.Length && then.ToHashSet().SetEquals(shown);
        }

        /// <summary>
        /// True when a scroll event from the mapped list reports no scroll distance (0, or -1 for unknown), or one from any
        /// view reports exactly none while testing follows a container's content, and the tree in use was read before the
        /// event reached the recorder, so it cannot show whether anything moved (see <see cref="Unmoved"/> and
        /// <see cref="CarriedStill"/>). A view can send such an event about 0.1 s after a focus move and then nothing more,
        /// so no later tree comes until the next input unless one is asked for.
        /// </summary>
        public bool AwaitsLaterTree(AndroidAccessibilityEvent entry, AndroidLiveTreeItems items) =>
            !Returning && items.StartedPhoneNanoseconds < entry.ReceivedPhoneNanoseconds &&
            (entry.ScrollDeltaX is 0 or -1 && entry.ScrollDeltaY is 0 or -1 && FromList(entry, items, out _) ||
                Followed is not null && entry.ScrollDeltaX == 0 && entry.ScrollDeltaY == 0);

        /// <summary>Scroll events from the mapped list that did not move it; see <see cref="Unmoved"/>.</summary>
        public IReadOnlyList<long> ListStillScrolls => _listStill;
        private readonly List<long> _listStill = [];

        private bool FromList(AndroidAccessibilityEvent entry, AndroidLiveTreeItems? items, out AndroidTreeNode? located)
        {
            located = null;
            if (List is not { } list || entry.EventTypeName != "TYPE_VIEW_SCROLLED" || entry.Source is not { } source ||
                source.ClassName != list.Target.ClassName)
            {
                return false;
            }
            located = items is null ? null : AndroidScrollContainers.Locate(items.Nodes, list.Target, exactBounds: false);
            return source.Bounds == list.Target.Bounds || source.Bounds == located?.Bounds;
        }

        /// <summary>The index of the last scroll event from the mapped list in <paramref name="events"/>; null when there is none.</summary>
        public long? ListMovedThrough(IEnumerable<AndroidAccessibilityEvent?> events, AndroidLiveTreeItems? items) =>
            events.OfType<AndroidAccessibilityEvent>().Where(entry => FromList(entry, items, out _))
                .Select(entry => (long?)entry.Index).LastOrDefault();

        /// <summary>
        /// Inputs after which Android's scroll events showed the mapped list moving on past what one input moves it, in
        /// words, for manual review: a TalkBack or keyboard user can lose their place. The recorder's own setup scrolls back
        /// to the start, in mapping and in returns during testing, are among them when the list moved on after them.
        /// </summary>
        public IReadOnlyList<string> RanOn => [.. List?.RanOn ?? [], .. _ranOn];
        private readonly List<string> _ranOn = [];

        /// <summary>
        /// The items with words seen whole in the mapped list in trees that passed every scope check during testing, as
        /// mapping keeps them (see <see cref="AndroidTestedList.Mapped"/>): items of this screen's own list, since testing
        /// judged each of those trees to be this screen. Exploration recognises the screen by them as well as by the
        /// mapped items when the list is later left showing them.
        /// </summary>
        public IReadOnlySet<string> ListSeen => _listSeen;
        private readonly HashSet<string> _listSeen = [];

        /// <summary>Notes the mapped list's whole items with words in a tree that passed the scope checks.</summary>
        public void NoteListItems(AndroidLiveTreeItems? items)
        {
            if (List is not { } list || items is null)
            {
                return;
            }
            foreach (var item in AndroidListWatch.Items(items.Nodes, list.Target))
            {
                if (!item.Cut && item.Text.Length > 0)
                {
                    _listSeen.Add(item.Key);
                }
            }
        }

        /// <summary>
        /// The views of the mapped list that testing scrolled to, for stitching with mapping's segments: for each input that
        /// scrolled it, the last tree read after that input that passed every scope check, with its picture where it lines
        /// up with the phone's screen and the list's scroll events since the view before.
        /// </summary>
        public IReadOnlyList<AndroidListView> ListViews => _views;
        private readonly List<AndroidListView> _views = [];

        /// <summary>
        /// On a mapped screen, each swipe and Tab stop, with the item it was on told apart in a way that holds wherever the
        /// list has scrolled, for tying stops to the targets of segments further down (see <see cref="AndroidListStop"/>).
        /// </summary>
        public IReadOnlyList<AndroidListStop> ListStops => _stops;
        private readonly List<AndroidListStop> _stops = [];

        /// <summary>The swipe and Tab stops in the order first reached, for the focus order check (see <see cref="AndroidFocusCapture"/>).</summary>
        public IReadOnlyList<AndroidFocusCapture> FocusStops => _focusStops;
        private readonly List<AndroidFocusCapture> _focusStops = [];
        private readonly HashSet<(AndroidInvestigationPasses, NodeKey)> _focusSeen = [];

        /// <summary>
        /// Notes a swipe or Tab stop for the focus order check when the pass reaches it for the first time: where it is on
        /// the screen, whether it is in the mapped list's content and where the list was then, and, when its place in the
        /// order is the recorder's rather than the app's, why. <paramref name="forward"/> is false for a stop a left swipe
        /// reached first, which comes before the starting focus in the order.
        /// </summary>
        public void NoteOrder(AndroidInvestigationPasses method, AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> tree, NodeKey key,
            bool forward, bool recovered = false, bool shown = true, string? notCompared = null)
        {
            if (!_focusSeen.Add((method, key)))
            {
                return;
            }
            AndroidNodeBounds? container = null;
            var inList = false;
            if (List is { } list && AndroidScrollContainers.Locate(tree, list.Target, exactBounds: false) is { } holder)
            {
                container = holder.Bounds;
                var byIndex = tree.ToDictionary(entry => entry.Index);
                for (int? at = node.Parent; at is { } index && byIndex.TryGetValue(index, out var up); at = up.Parent)
                {
                    if (index == holder.Index)
                    {
                        inList = true;
                        break;
                    }
                }
            }
            // A stop read while the list was scrolled is in the view noted after the input that scrolled it; the view
            // is unknown when the list scrolled with no view noted since the recorder last brought it back.
            int? view = !Scrolled ? null : _views.Count > 0 && _views[^1].Episode == _returns ? _views.Count - 1 : -1;
            // A stop read while the app had moved the content of a container to show it is placed where the same node was
            // when testing began, told apart by its identity apart from position; one that was not on the screen then is not
            // compared, as the screen's visual order holds only what it showed.
            var bounds = node.Bounds;
            if (notCompared is null && Followed is { } followed && Inside(node, tree, followed.Target))
            {
                var start = Start.App.Items?.Nodes ?? _originalItems.Nodes;
                var was = start.Where(entry => entry.VisibleToUser && StopKey(entry, start) == key).Take(2).ToArray();
                if (was.Length == 1)
                {
                    bounds = was[0].Bounds;
                }
                else
                {
                    notCompared = "brought on screen when the app moved the content of its container to show it, so not where the " +
                        "screen showed it when testing began";
                }
            }
            var window = Start.App.Window.Bounds;
            var onScreen = AndroidInteractionInventory.Intersection(bounds, window) is { } seen ? Area(seen) : 0;
            var why = notCompared ??
                (!shown ? AndroidFocusOrderResult.NotVisible :
                 onScreen * 2 < Area(bounds) ? "lying mostly outside the app's window" :
                 MostlyMoving(bounds) ? "on content that changes by itself" : null);
            // For the focus checks: content drawn over the stop, whether it lies outside the open panel, and what it reads.
            _focusStops.Add(new(method, AndroidTalkBackExploration.StopLabel(node, tree), bounds, forward, recovered, why, inList,
                container, Scrolled, view)
            {
                Cover = AndroidFocusReach.Cover(node, tree),
                Outside = AndroidFocusReach.OutsidePanel(node.Bounds, Panel),
                Reads = [.. AndroidFocusReach.Reads(node, tree).Select(read => StopKey(read, tree))]
            });
        }

        /// <summary>True when <paramref name="node"/> is inside the container <paramref name="target"/> names in <paramref name="tree"/>.</summary>
        private static bool Inside(AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> tree, AndroidScrollTarget target)
        {
            if (AndroidScrollContainers.Locate(tree, target, exactBounds: false) is not { } holder)
            {
                return false;
            }
            var byIndex = tree.ToDictionary(entry => entry.Index);
            for (int? at = node.Parent; at is { } index && byIndex.TryGetValue(index, out var up); at = up.Parent)
            {
                if (index == holder.Index)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Why the swipe pass did not run to its end, or null when it did (see <see cref="AndroidFocusOrderResult.Ended"/>).
        /// It starts as not run to its end and is cleared only when the pass finishes with the whole screen covered.
        /// </summary>
        public string? SwipeIncomplete { get; set; } = "the swipes stopped before the pass ran to its end";

        /// <summary>Why the Tab pass did not run to its end, or null when the keys went round to a stop already reached.</summary>
        public string? TabIncomplete { get; set; } = "the keys stopped before the pass ran to its end";

        /// <summary>What TalkBack spoke during the swipe pass, oldest first; null when its speech is not collected.</summary>
        public IReadOnlyList<string>? SwipeSpeech { get; set; }

        /// <summary>True when some of TalkBack's speech during the swipe pass was not kept, as the recent speech holds a limited number.</summary>
        public bool SwipeSpeechCut { get; set; }

        private static long Area(AndroidNodeBounds box) => (long)Math.Max(0, box.Right - box.Left) * Math.Max(0, box.Bottom - box.Top);

        /// <summary>Notes a swipe or Tab stop on <paramref name="node"/>, on <paramref name="where"/>, such as "swipe 9 (right)".</summary>
        public void NoteStop(AndroidInvestigationPasses method, AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> tree, string where,
            long focusEvent, long focusTree, bool shown)
        {
            if (List is not null)
            {
                _stops.Add(new(method, Place(node, tree), where, focusEvent, focusTree, shown));
            }
        }

        /// <summary>
        /// Where <paramref name="node"/> is, told apart in a way that holds wherever the list has scrolled: its identity apart
        /// from where it is on screen and which window it is in, and, in an item of the mapped list, that item's row and
        /// column, when Android gives them and mapping trusted that position, with the node's place in the item.
        /// </summary>
        public AndroidListPlace Place(AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> tree) =>
            new(AndroidListPlace.Identity(node), InItem(node, tree, mappedRow: true));

        /// <summary>Where the target's node on the starting screen is (see <see cref="Place"/>); null when it has none.</summary>
        public AndroidListPlace? PlaceOf(Finding target) => Original(target) is { } node ? Place(node, _originalItems.Nodes) : null;
        private readonly List<AndroidAccessibilityEvent> _viewScrolls = [];
        private int _returns;

        /// <summary>
        /// Notes the screen as a view of the mapped list when <paramref name="action"/> scrolled it, after the tree passed
        /// the scope checks; a later tree after the same input takes its place, so the view is the list as it settled.
        /// The recorder's own return to the start is setup and is not noted.
        /// </summary>
        public void NoteListView(AndroidInteractionSnapshot current, string? action)
        {
            if (List is not { } list || Returning || !Scrolled || action is null || _episode?.Inputs.Contains(action) != true ||
                current.App.Items is not { } items)
            {
                return;
            }
            var frame = current.HasScreenCoordinates ? current.Frame : null;
            if (_views.Count > 0 && _views[^1] is { } last && last.Input == action && last.Episode == _returns)
            {
                _views[^1] = last with { Nodes = items.Nodes, Frame = frame, Scrolls = [.. last.Scrolls, .. _viewScrolls] };
            }
            else
            {
                _views.Add(new(action, _returns, items.Nodes, list.Target, frame, [.. _viewScrolls], _originalItems.Nodes));
            }
            _viewScrolls.Clear();
        }

        /// <summary>Notes a run-on after the recorder's own scroll back to the start of testing, for manual review.</summary>
        public void SetupRanOn(string? note)
        {
            if (note is not null)
            {
                _ranOn.Add(note);
            }
        }

        // The current input's first scroll event with item positions, the items Android reported in view then, and where
        // its note is in the list once the list ran on.
        private (string Action, AndroidAccessibilityEvent First, int Page, int? Note, int Farthest)? _run;
        private long _runThrough = -1;

        /// <summary>
        /// Follows one input's scroll events from the mapped list. The list ran on when its first item in view moved,
        /// from where the input's first event had it, the other way from the input, or by more than the items Android
        /// reported in view then, which is more than one input moving focus one item scrolls.
        /// </summary>
        private void RunOn(AndroidAccessibilityEvent entry, string action, int? way)
        {
            if (entry.Index <= _runThrough || !AndroidListMotion.Positions(entry))
            {
                return;
            }
            _runThrough = entry.Index;
            if (_run is not { } run || run.Action != action)
            {
                _run = (action, entry, entry.ToIndex >= entry.FromIndex ? entry.ToIndex - entry.FromIndex + 1 : 0, null, 0);
                return;
            }
            var moved = entry.FromIndex - run.First.FromIndex;
            var reason = way is { } w && moved != 0 && Math.Sign(moved) == -w ?
                $"the other way from the input, which moves to the {(w > 0 ? "next" : "previous")} item" :
                run.Page > 0 && Math.Abs(moved) > run.Page ? $"more than the {run.Page} items Android reported in view as it began" : null;
            if (reason is null || (run.Note is not null && Math.Abs(moved) <= run.Farthest))
            {
                return;
            }
            var note = $"After {action}, the mapped list moved on: Android's scroll events {run.First.Index} to {entry.Index} showed its " +
                $"first item in view going from position {run.First.FromIndex} to position {entry.FromIndex} in its item order, {reason}. " +
                "A TalkBack or keyboard user can lose their place when a list moves on like this. Listed for manual review " +
                "(observation from the events; what in the app moved the list is not known).";
            if (run.Note is { } at)
            {
                _ranOn[at] = note;
            }
            else
            {
                _ranOn.Add(note);
            }
            _run = run with { Note = run.Note ?? _ranOn.Count - 1, Farthest = Math.Abs(moved) };
        }

        /// <summary>True once the recorder could not bring the list back to the start, so it is not tried again.</summary>
        public bool ReturnFailed { get; set; }

        /// <summary>True for a node inside the mapped list while it is scrolled, as a recycled row whose words are set again.</summary>
        public bool InScrolledList(AndroidAccessibilityNode? node) =>
            Scrolled && node is not null && ListAreas().Any(area => AndroidInteractionInventory.Contains(area, node.Bounds));

        private IEnumerable<AndroidNodeBounds> ListAreas() =>
            List is not { } list ? [] : _listNow is { } now && now != list.Target.Bounds ? [list.Target.Bounds, now] : [list.Target.Bounds];

        private bool InList(AndroidNodeBounds box) =>
            Scrolled && ListAreas().Any(area => AndroidInteractionInventory.Intersection(area, box) is not null);

        /// <summary>
        /// After the recorder scrolled the list back to the start, the picture and the controls are checked whole again.
        /// Short-term motion is judged from then on only from pictures shown since <paramref name="current"/>, the check
        /// that found the list back: the pictures of the recorder's own scroll back are setup, and taking them for video
        /// or animation would leave out of the check whatever the list still shows of it, such as its scroll bar.
        /// </summary>
        public void BackAtStart(string next, int inputs, AndroidInteractionSnapshot current)
        {
            Scrolled = false;
            _listNow = null;
            _returns++;
            _viewScrolls.Clear();
            _returnedAt = current.Frame?.ShownPhoneNanoseconds ?? _returnedAt;
            Motion = null;
            _listNotes.Add((_episode is null ? "" : Episode() + " ") + (inputs == 0 ?
                $"Before {next}, the items shown at the start of testing were back where they were, so the recorder sent no input to " +
                    "scroll the list back (observation from the tree)." :
                $"Before {next}, the recorder scrolled the mapped list back to {Home} with {(inputs == 1 ? "1 input" : $"{inputs} inputs")}, " +
                    "and the items shown at the start of testing were where they were (observation from the tree). This input is setup, " +
                    "not test evidence."));
            _episode = null;
        }

        /// <summary>
        /// Where input has gone past the mapped part of the list, the words of the whole item of the list that holds the
        /// node, with the item's position where that is how it was told: on a list its map judged to keep loading more,
        /// an item mapping never saw; on a list whose content mapping found repeating, an item at a position Android gives
        /// that mapping never saw, with words mapping saw at another position. Null otherwise.
        /// </summary>
        public (string Words, (int Row, int Column)? Place)? PastMapped(AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> nodes)
        {
            if (List is not { } list || (!list.LoadsMore && list.Repeats is null))
            {
                return null;
            }
            var (x, y) = ((node.Bounds.Left + node.Bounds.Right) / 2, (node.Bounds.Top + node.Bounds.Bottom) / 2);
            if (AndroidListWatch.Items(nodes, list.Target).FirstOrDefault(entry => !entry.Cut &&
                x >= entry.Bounds.Left && x < entry.Bounds.Right && y >= entry.Bounds.Top && y < entry.Bounds.Bottom) is not
                { Text.Length: > 0 } item)
            {
                return null;
            }
            if (list.LoadsMore)
            {
                return list.Mapped.Contains(item.Key) ? null : (item.Text, null);
            }
            return item.Place is { } place && list.Places.Count > 0 && !list.Places.Contains(place) && list.Mapped.Contains(item.Key) ?
                (item.Text, place) : null;
        }

        /// <summary>
        /// True when the visible items inside a scrolled view are where they were on the starting screen:
        /// the same items, by identity, at the same bounds. A view with no items inside it is not accepted.
        /// </summary>
        public bool ItemsUnmoved(AndroidNodeBounds scrolled, AndroidLiveTreeItems? items)
        {
            if (items is null)
            {
                return false;
            }
            // A node key includes its bounds, so equal keys are the same items at the same places.
            static NodeKey[] Inside(IEnumerable<AndroidTreeNode> nodes, AndroidNodeBounds scrolled) => nodes
                .Where(node => node.VisibleToUser && node.Bounds != scrolled && AndroidInteractionInventory.Contains(scrolled, node.Bounds))
                .Select(NodeKey.Of).ToArray();
            var before = Inside(_original.Nodes, scrolled);
            var now = Inside(items.Nodes, scrolled);
            return before.Length > 0 && before.Length == now.Length &&
                before.ToHashSet().SetEquals(now);
        }

        /// <summary>
        /// Words for a scroll event of no distance from a view inside the container whose content testing follows (see
        /// <see cref="Follow"/>), judged by <see cref="AndroidCarriedScroll.Judge"/> on the view's own items in the tree the
        /// last check passed and in <paramref name="items"/>, which must have been read after the event; a tree read
        /// before it cannot show what the event did, and the check first asks for a fresh read (see
        /// <see cref="AwaitsLaterTree"/>). Null otherwise.
        /// </summary>
        public string? CarriedStill(AndroidAccessibilityEvent entry, AndroidLiveTreeItems? items, AndroidNodeBounds window) =>
            Followed is { } followed && items is not null && items.StartedPhoneNanoseconds > 0 &&
            items.StartedPhoneNanoseconds >= entry.ReceivedPhoneNanoseconds
                ? AndroidCarriedScroll.Judge(entry, _last.Nodes, items.Nodes, window, followed.Target)
                : null;

        /// <summary>
        /// The window transition time Android reports for the screen under test. It starts as the starting
        /// window's and changes only when the app was opened again on the same window after a tap left it.
        /// </summary>
        public long? Transition { get; private set; }

        /// <summary>
        /// Accepts the transition of the same window coming back to the front. From now on no new motion is
        /// learned anywhere, because the frames of leaving and returning must not be taken for video or animation,
        /// and short-term motion is judged only from pictures shown since the return was confirmed.
        /// </summary>
        public void Returned(AndroidInteractionSnapshot current)
        {
            Transition = current.App.Window.TransitionTimeMilliseconds;
            _returnedAt = current.Frame?.ShownPhoneNanoseconds ?? _returnedAt;
            Array.Fill(_inputTiles, true);
            Motion = null;
        }
        public AndroidInvestigationPicture? Picture { get; }
        public AndroidPreviewMotion? Motion { get; private set; }

        // Ongoing change is collected from the starting frame through discovery.
        // After the first mode change or input it continues, so a video whose
        // scenes cut only every few seconds is still learned, but never in a tile
        // that a focus band or tapped target has touched: TalkBack focus outlines,
        // keyboard focus indicators and tap responses must not be learned as motion.
        private long? _activityUntil;
        private readonly bool[] _inputTiles = new bool[AndroidPreviewSample.Columns * AndroidPreviewSample.Rows];
        private (AndroidNodeBounds Bounds, bool Whole)[] _focusAreas = [];
        private readonly (AndroidNodeBounds Bounds, bool Whole)[] _startFocusAreas;

        /// <summary>
        /// Areas left out of the screen-change check: system windows above the app, such as the status
        /// and navigation bars, and the focus band around each node focused now or at the previous check.
        /// A node with input focus is left out whole, as in the point check, because Android and apps
        /// commonly shade a keyboard-focused view's whole area, unless it covers more than half of the
        /// app window, where a real change inside it must still be seen. The previous focus stays
        /// excluded because the picture can lag behind the tree. The focus of the starting tree stays
        /// excluded throughout, because the starting picture, which every later picture is compared with,
        /// holds its shading: once focus moves on, that shading goes, and its going is not a change of screen.
        /// </summary>
        public IReadOnlyList<AndroidPictureExclusion> PictureExclusions(AndroidInteractionSnapshot current, AndroidNodeBounds? tapped)
        {
            if (current.Frame is not { Width: > 0, Height: > 0 } frame)
            {
                return [];
            }
            var focused = FocusAreas(current.App.Items?.Nodes ?? [], current.App.Window.Bounds);
            var bands = focused.Concat(_focusAreas).Concat(_startFocusAreas).Distinct()
                .Select(area => AndroidPictureExclusion.Band(area.Bounds, frame.Width, frame.Height) is var ring && area.Whole ?
                    ring with { Inner = null } : ring)
                .Distinct().ToArray();
            _focusAreas = focused;
            foreach (var band in bands)
            {
                band.Mark(_inputTiles, frame.Width, frame.Height);
            }
            if (tapped is { } box)
            {
                new AndroidPictureExclusion(new(box.Left - 8, box.Top - 8, box.Right + 8, box.Bottom + 8))
                    .Mark(_inputTiles, frame.Width, frame.Height);
            }
            var list = Scrolled ? ListAreas().Select(area => new AndroidPictureExclusion(area)) : [];
            // A container whose content testing follows changes the picture where it was and where it is.
            _layoutAreas = [.. LayoutAreas(current.App.Items?.Nodes)];
            return current.Occluders.Select(area => new AndroidPictureExclusion(area)).Concat(bands).Concat(list)
                .Concat(_layoutAreas.Select(area => new AndroidPictureExclusion(area))).ToArray();
        }

        private static (AndroidNodeBounds Bounds, bool Whole)[] FocusAreas(IEnumerable<AndroidTreeNode> nodes, AndroidNodeBounds window) => nodes
            .Where(node => node.VisibleToUser && (node.AccessibilityFocused || node.Focused))
            .Select(node => AndroidInteractionInventory.Intersection(node.Bounds, window) is { } box ?
                (Bounds: box, Whole: node.Focused && 2 * AreaOf(box) <= AreaOf(window)) : ((AndroidNodeBounds Bounds, bool Whole)?)null)
            .OfType<(AndroidNodeBounds Bounds, bool Whole)>().ToArray();

        private static long AreaOf(AndroidNodeBounds box) => (long)(box.Right - box.Left) * (box.Bottom - box.Top);

        public void ObserveMotion(AndroidLivePreview preview, AndroidInteractionSnapshot current)
        {
            if (Motion is null || Motion.Sample.Sequence != current.Frame?.Sequence)
            {
                Motion = MotionAt(preview, current);
            }
        }

        public AndroidPreviewMotion? MotionAt(AndroidLivePreview preview, AndroidInteractionSnapshot current) =>
            preview.MotionAt(current.Preview, ProposalsOnly ? Start.Frame?.PhoneNanoseconds : null, _activityUntil,
                _activityUntil is null ? null : _inputTiles, _returnedAt);

        // The phone time from which short-term motion is judged: since the app came back from another screen
        // (Returned) or the recorder scrolled the mapped list back to the start (BackAtStart); null for all pictures.
        private long? _returnedAt;

        public void EndActivityObservation(AndroidInteractionSnapshot current)
        {
            _activityUntil ??= current.Frame?.PhoneNanoseconds ?? Start.Frame?.PhoneNanoseconds;
            Motion = null;
        }

        public bool UpdateTree(AndroidLiveTreeItems items)
        {
            if (!ReferenceEquals(_last, items))
            {
                if (ProposalsOnly)
                {
                    _live = new(items, Key);
                            if (_anchors.Length >= 2)
                    {
                        var locations = UniqueLocations(_live.Nodes);
                        _relocated = _anchors.Where(anchor => locations.TryGetValue(anchor.Identity, out var live) &&
                            !AndroidInteractionInventory.Contains(live.Bounds, CenterPixel(anchor.Box)))
                            .Select(anchor => anchor.Identity).ToHashSet();
                    }
                }
                else
                {
                    _legacyMatches = _legacyNodes.SequenceEqual(Nodes(items));
                }
                _last = items;
            }
            return _legacyMatches;
        }

        /// <summary>The target's matched node as Android reports it shown now, when it is uniquely there.</summary>
        /// <summary>
        /// Set when the right swipes, or the Tab keys, ended on an item past the mapped part of the list, so anything after
        /// the list in that order was not reached by them.
        /// </summary>
        public bool SwipesEndedInList { get; set; }
        public bool TabEndedInList { get; set; }

        /// <summary>
        /// True when the target's node on the starting screen lies outside the mapped list's container: the container is not
        /// among the nodes that hold it. False when there is no mapped list, or no node or container to tell by.
        /// </summary>
        public bool OutsideList(Finding target)
        {
            var nodes = _originalItems.Nodes;
            if (List is not { } list || target.Candidate.Item.NodeIndex is not { } id ||
                AndroidScrollContainers.Locate(nodes, list.Target, exactBounds: false) is not { } container)
            {
                return false;
            }
            var byIndex = nodes.ToDictionary(node => node.Index);
            if (!byIndex.ContainsKey(id))
            {
                return false;
            }
            for (int? at = id; at is { } index && byIndex.TryGetValue(index, out var node); at = node.Parent)
            {
                if (index == container.Index)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>True when the node lies in the mapped list's container in the tree.</summary>
        public bool InMappedList(AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> nodes)
        {
            if (List is not { } list || AndroidScrollContainers.Locate(nodes, list.Target, exactBounds: false) is not { } container)
            {
                return false;
            }
            var byIndex = new Dictionary<int, AndroidTreeNode>();
            foreach (var each in nodes)
            {
                byIndex.TryAdd(each.Index, each);
            }
            for (int? at = node.Index; at is { } index && byIndex.TryGetValue(index, out var held); at = held.Parent)
            {
                if (index == container.Index)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The target's node on the starting screen, or null when it has none.</summary>
        public AndroidTreeNode? Original(Finding target) => target.Candidate.Item.NodeIndex is { } id ?
            _originalItems.Nodes.FirstOrDefault(node => node.Index == id) : null;

        /// <summary>How the mapped list was found to go on, for the passes that ended in it.</summary>
        public string ListGoesOn => List is { LoadsMore: true } ? "a list mapping judged to keep loading more" :
            "a list whose content mapping found repeating";

        /// <summary>
        /// The starting tree's node <paramref name="id"/>, one of the matched targets, as found in <paramref name="items"/>
        /// the way a tap point is checked (see <see cref="PointProblem"/>): moved with its container after a rebased
        /// return, and found apart from position on content that moves by itself. Null when it is not found there.
        /// </summary>
        public AndroidTreeNode? InTree(AndroidLiveTreeItems items, int id)
        {
            if (!_matchedTargets.ContainsKey(id) || _original.Node(id) is not { } original)
            {
                return null;
            }
            var baseTree = _rebasedTree ?? _original;
            var expected = _rebasedTree is null ? original : _rebasedTree.Unique(Key(original) with { Bounds = AsReturned(original.Bounds) });
            return expected is null ? null : new VisibleTree(items, Key).Find(expected, baseTree, Moving);
        }

        public AndroidTreeNode? Shown(Finding target) =>
            target.Candidate.Item.NodeIndex is { } id && _matchedTargets.ContainsKey(id) &&
            _original.Node(id) is { } original ? _live.Find(original, _original, Moving) : null;

        /// <summary>True when <paramref name="bounds"/> meet an area the quiet watch saw changing by itself.</summary>
        private bool Moving(AndroidNodeBounds bounds) =>
            WatchedAreas.Any(area => AndroidInteractionInventory.Intersection(area, bounds) is not null);

        /// <summary>
        /// True when at least half of <paramref name="bounds"/> lies inside one area the quiet watch saw changing by
        /// itself, so an item that only touches such an area by a few pixels is not counted as moving.
        /// </summary>
        public bool MostlyMoving(AndroidNodeBounds bounds) => MostlyInside(WatchedAreas, bounds);

        public bool ControlsRelocated(AndroidLivePreviewFrame frame)
        {
            if (_relocated.Count == 0)
            {
                return false;
            }
            // An unrecognizable node is not evidence of movement. Look for the
            // same uniquely identifiable node away from its original point and
            // require a local picture change outside ongoing motion. A region
            // with ongoing motion at its original point does not vote.
            int comparable = 0, changed = 0;
            foreach (var (identity, box) in _anchors)
            {
                var (x, y) = Center(box);
                // A control inside the mapped list moves with it while it is scrolled, which is not a change of screen, and
                // so does one in a container whose content testing follows.
                // A control in a container whose content a rebased return showed moved was checked at that return.
                if (Motion?.AtPixel(x, y) == true || InList(box) || InRebased(box) ||
                    _layoutAreas.Any(area => AndroidInteractionInventory.Intersection(area, box) is not null))
                {
                    continue;
                }
                comparable++;
                if (_relocated.Contains(identity) && PixelsChanged(PictureBase, frame, box, Motion))
                {
                    changed++;
                }
            }
            return comparable >= 2 && changed * 2 > comparable;
        }

        private static AndroidNodeBounds CenterPixel(AndroidNodeBounds box)
        {
            var (x, y) = Center(box);
            return new(x, y, x + 1, y + 1);
        }

        private static readonly AndroidNodeBounds IgnoredBounds = new(0, 0, 0, 0);

        private static Dictionary<NodeKey, AndroidTreeNode> UniqueLocations(IEnumerable<AndroidTreeNode> nodes) => nodes
            .GroupBy(node => NodeKey.Of(node) with { Bounds = IgnoredBounds })
            .Where(group => !string.IsNullOrWhiteSpace(group.Key.UniqueId ?? group.Key.ViewId ??
                group.Key.Text ?? group.Key.Description ?? group.Key.Hint) && group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());

        internal const string NotReverified = "the starting Android match could not be uniquely reverified at this point";

        public string? PointProblem(AndroidInteractionSnapshot current, AndroidNodeBounds box, IReadOnlyList<Finding> targets)
        {
            var (x, y) = Center(box);
            var at = new AndroidNodeBounds(x, y, x + 1, y + 1);
            var fixedTouchControl = true;
            // After a rebased return, the screen as it came back, where each starting node is moved with its container.
            var baseTree = _rebasedTree ?? _original;
            foreach (var target in targets)
            {
                if (target.Candidate.Item.NodeIndex is not { } id)
                {
                    fixedTouchControl = false;
                    continue;
                }
                if (!_matchedTargets.ContainsKey(id) || _original.Node(id) is not { } original ||
                    (_rebasedTree is null ? original : _rebasedTree.Unique(Key(original) with { Bounds = AsReturned(original.Bounds) }))
                        is not { } expected ||
                    _live.Find(expected, baseTree, Moving) is not { } live || !AndroidInteractionInventory.Contains(live.Bounds, at) ||
                    !SamePointState(original, live))
                {
                    return NotReverified;
                }
                fixedTouchControl &= target.Candidate.Item.Role != "Inline link" && AndroidProposalInputPlan.AcceptsTouch(live);
            }

            // Even an unchanged proposed node can acquire a different hit target
            // over the point. Compare actual touch declarations, not focus flags.
            var originalHits = baseTree.TouchHits(at).ToArray();
            var liveHits = _live.TouchHits(at).ToArray();
            if (!SameBag(originalHits.Select(node => baseTree.HitKey(node, Moving)), liveHits.Select(node => _live.HitKey(node, Moving))) ||
                liveHits.Any(node => baseTree.Find(node, _live, Moving) is not { } original ||
                    _live.Find(node, _live, Moving) is null || !SamePointState(original, node)) ||
                !SameBag(baseTree.LinksAt(at), _live.LinksAt(at)))
            {
                return TargetsChanged;
            }
            if (!fixedTouchControl && Motion?.Intersects(new(x - 1, y - 1, x + 2, y + 2)) == true)
            {
                return "motion covers the point and a fixed Android touch target could not be verified";
            }
            return PixelsChanged(PictureBase, current.Frame!, box, Motion,
                    FocusHighlights(current).Concat(WatchedAreas.Select(area => new AndroidPictureExclusion(area))).ToArray())
                ? "the picture at this point changed outside detected motion" : null;
        }

        /// <summary>
        /// Focus indicators Android reports at the start or now, left out of the point picture check:
        /// the band around a TalkBack-focused node, where TalkBack draws its outline, and the whole
        /// area of a node with input focus, which apps commonly shade as a focused state. The point
        /// still needs the same unique Android touch targets.
        /// </summary>
        public IReadOnlyList<AndroidPictureExclusion> FocusHighlights(AndroidInteractionSnapshot current)
        {
            if (current.Frame is not { Width: > 0, Height: > 0 } frame)
            {
                return [];
            }
            return new[] { Start, current }
                .SelectMany(snapshot => (snapshot.App.Items?.Nodes ?? []).Where(node => node.VisibleToUser)
                    .SelectMany(node => (node.AccessibilityFocused ? [Highlight(snapshot, node, band: true)] : Array.Empty<AndroidPictureExclusion?>())
                        .Concat(node.Focused ? [Highlight(snapshot, node, band: false)] : [])))
                .OfType<AndroidPictureExclusion>().Distinct().ToArray();

            AndroidPictureExclusion? Highlight(AndroidInteractionSnapshot snapshot, AndroidTreeNode node, bool band)
            {
                if (AndroidInteractionInventory.Intersection(node.Bounds, snapshot.App.Window.Bounds) is not { } bounds)
                {
                    return null;
                }
                var ring = AndroidPictureExclusion.Band(bounds, frame.Width, frame.Height);
                return band ? ring : ring with { Inner = null };
            }
        }

        /// <summary>A sentence for the finding when a focus highlight overlapped the point picture check.</summary>
        public string FocusHighlightNote(AndroidInteractionSnapshot current, AndroidNodeBounds box)
        {
            var region = PointPictureRegion(box);
            return ProposalsOnly && FocusHighlights(current).Any(area =>
                area.Outer.Left < region.Right && area.Outer.Right > region.Left &&
                area.Outer.Top < region.Bottom && area.Outer.Bottom > region.Top &&
                !(area.Inner is { } inner && inner.Left <= region.Left && inner.Top <= region.Top &&
                    inner.Right >= region.Right && inner.Bottom >= region.Bottom))
                ? " Focus highlighting reported by Android was left out of the picture check at this point." : "";
        }

        private static bool SamePointState(AndroidTreeNode a, AndroidTreeNode b) =>
            (a.Enabled, a.Clickable, a.LongClickable, a.ContextClickable, a.Editable, a.Checkable, a.Checked) ==
            (b.Enabled, b.Clickable, b.LongClickable, b.ContextClickable, b.Editable, b.Checkable, b.Checked) &&
            SameBag(a.Actions.Where(action => action.Id is not (1 or 2 or 64 or 128)),
                b.Actions.Where(action => action.Id is not (1 or 2 or 64 or 128)));

        private static bool SameBag<T>(IEnumerable<T> a, IEnumerable<T> b) where T : notnull
        {
            var counts = a.GroupBy(item => item).ToDictionary(group => group.Key, group => group.Count());
            foreach (var item in b)
            {
                if (!counts.TryGetValue(item, out var count))
                {
                    return false;
                }
                if (count == 1)
                {
                    counts.Remove(item);
                }
                else
                {
                    counts[item] = count - 1;
                }
            }
            return counts.Count == 0;
        }

        private sealed class VisibleTree(AndroidLiveTreeItems items, Func<AndroidAccessibilityNode, NodeKey> key)
        {
            private readonly Dictionary<NodeKey, AndroidTreeNode> _uniqueNodes = items.Nodes.Where(node => node.VisibleToUser)
                .GroupBy(node => key(node)).Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());
            public AndroidTreeNode[] Nodes { get; } = items.Nodes.Where(node => node.VisibleToUser).ToArray();

            private readonly Dictionary<NodeKey, AndroidTreeNode> _unplacedNodes = items.Nodes.Where(node => node.VisibleToUser)
                .GroupBy(Unplaced).Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());

            public AndroidTreeNode? Unique(NodeKey key) => _uniqueNodes.GetValueOrDefault(key);

            // Each node's place in the tree: the class and position among its parent's children of it and of each
            // ancestor, from the root. Two nodes of one tree never share a place.
            private readonly Dictionary<int, string> _places = Places(items.Nodes);
            private readonly Dictionary<int, AndroidTreeNode> _byIndex = items.Nodes.Where(node => node.VisibleToUser)
                .GroupBy(node => node.Index).Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());
            private readonly Dictionary<(NodeKey, string), AndroidTreeNode> _byPlace = PlacedNodes(items, key);

            /// <summary>This tree's shown node with the index, or null.</summary>
            public AndroidTreeNode? Node(int index) => _byIndex.GetValueOrDefault(index);

            /// <summary>
            /// The node of this tree that is <paramref name="node"/> of <paramref name="from"/>: the one with its key when
            /// that key is unique in <paramref name="from"/>, or else the one with its key at the same place in the tree,
            /// as an unnamed layer over the whole window that shares its class and bounds with the window's own
            /// containers. When <paramref name="moving"/> says it is on content that moves by itself, it is also the only
            /// node with its identity apart from position, as a button on a pager page that settles a little way from
            /// where a read caught it sliding. A node known by its place, whose words change there by themselves, keeps
            /// that identity.
            /// </summary>
            public AndroidTreeNode? Find(AndroidTreeNode node, VisibleTree from, Func<AndroidNodeBounds, bool> moving) =>
                (from.Unique(key(node)) is not null ? Unique(key(node)) :
                    from.PlaceOf(node) is { } place ? _byPlace.GetValueOrDefault((key(node), place)) : null) ??
                (Placed(node, moving) ? _unplacedNodes.GetValueOrDefault(Unplaced(node)) : null);

            /// <summary>The place in this tree of one of its own nodes, or null for a node of another tree.</summary>
            private string? PlaceOf(AndroidTreeNode node) =>
                _byIndex.TryGetValue(node.Index, out var own) && ReferenceEquals(own, node) ? _places.GetValueOrDefault(node.Index) : null;

            private static Dictionary<(NodeKey, string), AndroidTreeNode> PlacedNodes(AndroidLiveTreeItems items,
                Func<AndroidAccessibilityNode, NodeKey> key)
            {
                var places = Places(items.Nodes);
                return items.Nodes.Where(node => node.VisibleToUser && places.ContainsKey(node.Index))
                    .GroupBy(node => (key(node), places[node.Index])).Where(group => group.Count() == 1)
                    .ToDictionary(group => group.Key, group => group.Single());
            }

            internal static Dictionary<int, string> Places(IReadOnlyList<AndroidTreeNode> nodes)
            {
                var byIndex = nodes.GroupBy(node => node.Index).Where(group => group.Count() == 1)
                    .ToDictionary(group => group.Key, group => group.Single());
                var position = nodes.GroupBy(node => node.Parent).SelectMany(group => group.OrderBy(node => node.Index)
                    .Select((node, at) => (node.Index, at))).GroupBy(entry => entry.Index)
                    .ToDictionary(group => group.Key, group => group.First().at);
                var places = new Dictionary<int, string>();
                foreach (var node in nodes)
                {
                    var steps = new List<string>();
                    var seen = new HashSet<int>();
                    AndroidTreeNode? at = node;
                    while (at is not null && seen.Add(at.Index))
                    {
                        steps.Add($"{position.GetValueOrDefault(at.Index)}:{at.ClassName}");
                        at = at.Parent is { } parent ? byIndex.GetValueOrDefault(parent) : null;
                    }
                    if (at is null && byIndex.ContainsKey(node.Index))
                    {
                        steps.Reverse();
                        places[node.Index] = string.Join("/", steps);
                    }
                }
                return places;
            }

            /// <summary>A touch target's key for comparing trees: apart from position when it is on moving content and unique.</summary>
            public NodeKey HitKey(AndroidTreeNode node, Func<AndroidNodeBounds, bool> moving) =>
                Placed(node, moving) && _unplacedNodes.TryGetValue(Unplaced(node), out var only) && ReferenceEquals(only, node) ?
                    Unplaced(node) : key(node);

            private bool Placed(AndroidTreeNode node, Func<AndroidNodeBounds, bool> moving) =>
                moving(node.Bounds) && key(node) == NodeKey.Of(node);

            public IEnumerable<AndroidTreeNode> TouchHits(AndroidNodeBounds at) => Nodes.Where(node =>
                AndroidProposalInputPlan.AcceptsTouch(node) && AndroidInteractionInventory.Contains(node.Bounds, at));

            public IEnumerable<(NodeKey, int, int, string, string?, AndroidNodeBounds)> LinksAt(AndroidNodeBounds at) =>
                from node in Nodes
                from link in node.Links ?? []
                from box in link.Boxes
                where AndroidInteractionInventory.Contains(box, at)
                select (key(node), link.Start, link.End, link.Kind, link.Url, box);
        }

        // Focus and selected-state changes are expected. Changes to positions, control labels,
        // or which visible items are present require another investigation of the new viewport.
        private static ViewportNode[] Nodes(AndroidLiveTreeItems items) => items.Nodes
            .Where(node => node.VisibleToUser).Select(node =>
            {
                var key = NodeKey.Of(node);
                if (!node.Clickable && !node.Focusable && !node.ScreenReaderFocusable && !node.Heading)
                {
                    key = key with { Text = null, Description = null, Hint = null };
                }
                return new ViewportNode(key, node.Depth, node.Enabled, node.Clickable, node.Focusable, node.Editable);
            }).ToArray();
        private sealed record ViewportNode(NodeKey Key, int Depth, bool Enabled, bool Clickable, bool Focusable, bool Editable);
    }

    private class InvestigationStop(string message) : Exception(message);

    /// <summary>
    /// Brings the mapped list back to where testing began: its start, or, on a segment further down a long screen, where
    /// mapping read that segment, where Android gives no item positions the way from the mapped segment whose words best
    /// match what is in view (stage 3, step 6).
    /// </summary>
    private Task<(AndroidInteractionSnapshot Current, bool AtStart, int Inputs, string? WrongWay, string? RanOn, bool Turned, string? Held,
        string? Layout, IReadOnlyList<AndroidMapStep> Steps)> ListHomeAsync(AndroidInteractionSnapshot current, InvestigationViewport viewport,
        AndroidTestedList list, CancellationToken token) => list.Segment is { } segment ?
        ListToStartAsync(current, viewport.Start, list.Target, list.Axis, token, viewport.Start, AndroidSegmentRuns.Place(segment),
            words => AndroidSegmentRuns.Way(list.SegmentWords, segment, words)) :
        ListToStartAsync(current, viewport.Start, list.Target, list.Axis, token);

    /// <summary>
    /// After testing stopped while the mapped list was scrolled, and not for physical input, the feeds or the display:
    /// scrolls it back to the start, as before a pass, so the exploration finds the screen as it was mapped, and says in
    /// words whether that worked. Nothing is sent when another window or app is in front or the phone was touched, or
    /// when an earlier return failed. Null when nothing was tried.
    /// </summary>
    private async Task<string?> ListAfterStopAsync(InvestigationViewport viewport, CancellationToken token)
    {
        if (!viewport.Scrolled || viewport.List is not { } list || viewport.ReturnFailed || _scroll is null || token.IsCancellationRequested)
        {
            return null;
        }
        const string after = "After testing stopped, the recorder";
        viewport.Returning = true;
        try
        {
            await _motionSettle(token).ConfigureAwait(false);
            AndroidInteractionSnapshot current;
            try
            {
                current = Checked(Capture(), viewport.Start);
            }
            catch (MapStop)
            {
                return null;
            }
            if (current.App.Items is not { Truncated: false, MissingChildren: 0 })
            {
                return $"{after} did not scroll the mapped list back to {viewport.Home}, because the live Android tree was still incomplete.";
            }
            var back = await ListHomeAsync(current, viewport, list, token).ConfigureAwait(false);
            viewport.SetupRanOn(back.RanOn);
            var inputs = back.Inputs == 1 ? "1 input" : $"{back.Inputs} inputs";
            return back.AtStart ? back.Inputs == 0 ?
                    $"{after} found the items shown at the start of testing back where they were, so it sent no input to scroll the " +
                        "mapped list back (observation from the tree)." :
                    $"{after} scrolled the mapped list back to {viewport.Home} with {inputs}, and the items shown at the start of testing were " +
                        "where they were (observation from the tree). This input is setup, not test evidence." :
                $"{after} tried to scroll the mapped list back to {viewport.Home} with {inputs}, but the items shown at the start of testing " +
                    "were not where they were (observation from the tree)" +
                    (back.Turned ? "; the steps went past where testing began, as each step moves the list a whole step, so the " +
                        $"way turned (observation from Android's item positions{(list.Segment is null ? "" : " or, without them, the words in view")})" : "") +
                    (back.WrongWay is { } wrong ? $"; the last step moved the list the other way: {wrong}" : "") +
                    Held(back.Held) + Layout(back.Layout) + $". The exploration looks for the screen from where the list was left.{StepsSent(back.Steps)}";
        }
        catch (MapStop stop)
        {
            return $"{after} could not scroll the mapped list back to {viewport.Home}: " + stop.End switch
            {
                AndroidMapEnd.PhysicalInput => "physical phone input was detected.",
                AndroidMapEnd.LeftScreen => "the active Android app or window changed.",
                AndroidMapEnd.LongPressed => $"a scroll step was taken as a long press ({stop.Detail ?? "no detail"}).",
                _ => $"the phone app could not scroll it ({stop.Detail ?? "no answer"}).",
            };
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return $"{after} began to scroll the mapped list back to {viewport.Home}, but the tester stopped the exploration.";
        }
        catch (Exception ex) when (ex is IOException or CompanionUnavailableException or ObjectDisposedException)
        {
            return $"{after} could not scroll the mapped list back to {viewport.Home}: the phone connection was interrupted.";
        }
        finally
        {
            viewport.Returning = false;
        }
    }

    /// <summary>
    /// Why the return stopped with the start's items in view, when it did: the rest of the way was less than a whole
    /// scroll step, and the slow drag that moves the list by the distance left was not sent.
    /// </summary>
    private static string Held(string? held) => held is null ? "" :
        "; the start's items were in view, so less than a whole scroll step was left, which a scroll action would go past, and " +
        $"the slow drag that moves the list by the distance left could not be used ({AndroidScreenMap.Answered(held).TrimEnd('.')}) " +
        "(observation from the tree and the phone app's answer)";

    /// <summary>Why the return stopped at a step taken as a change of layout, not a scroll, when it did.</summary>
    private static string Layout(string? layout) => layout is null ? "" : $"; {layout}";

    /// <summary>
    /// Before the next pass, touch or the end of testing: when input scrolled the mapped list, scrolls it back to the
    /// start, as mapping does, and checks the screen again. Testing stops when it cannot be brought back, because input
    /// sent then would not be at the places planned.
    /// </summary>
    private async Task<AndroidInteractionSnapshot> ListBackAsync(InvestigationViewport viewport, AndroidInteractionSnapshot phase,
        string next, CancellationToken token)
    {
        phase = await LayoutBackAsync(viewport, phase, next, token).ConfigureAwait(false);
        if (!viewport.Scrolled || viewport.List is not { } list)
        {
            return phase;
        }
        phase = await VerifyAsync(viewport, phase.Cursor, token).ConfigureAwait(false);
        if (_scroll is null)
        {
            viewport.ReturnFailed = true;
            throw new ScopeStop($"Input scrolled the mapped list, and the recorder could not scroll it back to {viewport.Home}. " +
                "Remaining input was not sent.", false, false, phase.Cursor);
        }
        _lastAction = list.Segment is { } segment ? $"the scroll back to {AndroidSegmentRuns.Place(segment)} before {next}" :
            $"the scroll back to the start of the list before {next}";
        viewport.Returning = true;
        try
        {
            (AndroidInteractionSnapshot Current, bool AtStart, int Inputs, string? WrongWay, string? RanOn, bool Turned, string? Held,
                string? Layout, IReadOnlyList<AndroidMapStep> Steps) back;
            try
            {
                back = await ListHomeAsync(phase, viewport, list, token).ConfigureAwait(false);
                viewport.SetupRanOn(back.RanOn);
            }
            catch (MapStop stop)
            {
                viewport.ReturnFailed = true;
                throw new ScopeStop(stop.End switch
                {
                    AndroidMapEnd.PhysicalInput => "Physical phone input was detected.",
                    AndroidMapEnd.LeftScreen => "The active Android app or window changed.",
                    AndroidMapEnd.LongPressed => $"A scroll step was taken as a long press ({stop.Detail ?? "no detail"}).",
                    _ => $"The phone app could not scroll the mapped list back to {viewport.Home} ({stop.Detail ?? "no answer"})."
                } + $" Remaining input was not sent.{StepsSent(_listReturnSteps)}", stop.End == AndroidMapEnd.PhysicalInput, false,
                    phase.Cursor);
            }
            if (!back.AtStart)
            {
                viewport.ReturnFailed = true;
            }
            var verified = await VerifyAsync(viewport, phase.Cursor, token).ConfigureAwait(false);
            if (!back.AtStart)
            {
                throw new ScopeStop($"Input scrolled the mapped list, and after {(back.Inputs == 1 ? "1 setup step" : $"{back.Inputs} setup steps")} " +
                    "to return it the items shown at the start of testing were not where they were (observation from the tree)" +
                    (back.Turned ? "; the steps went past where testing began, as each step moves the list a whole step, so the " +
                        $"way turned (observation from Android's item positions{(list.Segment is null ? "" : " or, without them, the words in view")})" : "") +
                    (back.WrongWay is { } wrong ? $"; the last step moved the list the other way: {wrong}" : "") + Held(back.Held) +
                    Layout(back.Layout) + $", so the recorder could not return to {viewport.Home}. Remaining input was not sent.{StepsSent(back.Steps)}", false, false,
                    phase.Cursor);
            }
            viewport.BackAtStart(next, back.Inputs, verified);
            return verified;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            viewport.StoppedReturning = next;
            throw;
        }
        finally
        {
            viewport.Returning = false;
        }
    }

    /// <summary>
    /// A stop from a check of the screen's scope. External is true for causes outside the app: the evidence feeds, the
    /// tester's own touch, the video stream and the display. InFlight is true while a tap, return or route was in flight,
    /// so that its result is what the stop reports. Since is the event cursor the check read from; At is when it fired.
    /// </summary>
    private sealed class ScopeStop(string message, bool external, bool inFlight, long since) : InvestigationStop(message)
    {
        public bool External { get; } = external;
        public bool InFlight { get; } = inFlight;
        public long Since { get; } = since;
        public long At { get; } = Stopwatch.GetTimestamp();

        /// <summary>The container whose content moved within it since the investigation began, when the trees name one.</summary>
        public AndroidContentMove? Moved { get; init; }
    }

    private sealed class WindowAppearedStop(AndroidWindowAppearance appearance) : InvestigationStop(appearance.Sentence)
    {
        public AndroidWindowAppearance Appearance { get; } = appearance;
    }

    /// <summary>The most recent input or mode change, named in a stop message.</summary>
    private string? _lastAction;

    /// <summary>
    /// Before the next pass, touch or the end of testing: when testing followed content that moved to show the item a swipe
    /// or Tab moved focus to (see <see cref="FocusShown"/>), moves it back to where it was when testing began, as mapping
    /// does after a change of layout, and checks the screen again. Testing stops when the items first seen are not back
    /// where they were, because input sent then would not be at the places planned; the stop names the container, so the
    /// exploration can move it back before placing the phone.
    /// </summary>
    private async Task<AndroidInteractionSnapshot> LayoutBackAsync(InvestigationViewport viewport, AndroidInteractionSnapshot phase,
        string next, CancellationToken token)
    {
        if (viewport.Followed is not { } moved || viewport.Start.App.Items?.Nodes is not { } startNodes)
        {
            return phase;
        }
        phase = await VerifyAsync(viewport, phase.Cursor, token).ConfigureAwait(false);
        _lastAction = $"the move of the content back to where it was when testing began, before {next}";
        var (current, restored, ended, inputs, steps, off) = await RestoreLayoutAsync(phase, startNodes, moved.Target, moved.Axis,
            $"the layout the investigation started from, before {next}", token)
            .ConfigureAwait(false);
        var sent = inputs == 1 ? "1 setup input" : $"{inputs} setup inputs";
        // Back exactly: no item first seen more than a pixel or two from where it was, as the movement check allows.
        var back = restored && off is not > 2 && current.App.Items is { } exact &&
            AndroidScrollContainers.Locate(exact.Nodes, moved.Target, exactBounds: false) is not null &&
            !AndroidScrollMovement.Compare(startNodes, exact.Nodes, moved.Target).Shifted;
        // Otherwise, once the drags stopped improving, the content as they left it, when every item that moved with it is
        // off by the same amount and every target in the container is wholly on screen and uncovered there: testing goes
        // on with the planned points moved by that amount.
        var left = back || off is null || current.App.Items is not { } read ? null : LeftOff(viewport, startNodes, read.Nodes, moved,
            current.App.Window.Bounds);
        if (!back && left is not { Problem: null })
        {
            var why = left is { Problem: { } problem } ? $"; {problem}, so the screen as the drags left it was not taken as the layout" : "";
            var near = off is { } pixels ? $"; the drags landed them {(pixels == 1 ? "1 pixel" : $"{pixels} pixels")} from where they were " +
                "at the closest" : "";
            throw new ScopeStop($"Testing followed the content of a container that moved to show the item focus moved to, and after " +
                $"{sent} to move it back the items shown when testing began were not where they were (observation from the tree)" +
                $"{near}{(ended is null ? "" : $"; {ended}")}{why}, so input planned on the screen as testing began would not land where " +
                $"planned. Remaining input was not sent.{StepsSent(steps)}", false, false, phase.Cursor)
            {
                Moved = moved
            };
        }
        var now = current.App.Items!;
        if (left is { Shift: var leftShift, Words: var leftWords, Stayed: var leftStayed })
        {
            viewport.PutBack($"Before {next}, the recorder moved the content back with {sent}, and the drags stopped improving with " +
                $"the items shown when testing began {leftWords} (observation from the tree). This input is setup, not test evidence." +
                StepsSent(steps));
            var tree = now.SnapshotIndex;
            viewport.Rebase(current, moved with
                {
                    Shift = leftShift - viewport.RebasedShift(moved.Target, moved.Axis), Words = $"the items were left {leftWords}",
                    Stayed = leftStayed
                },
                $"the move back before {next}",
                $"After the move back before {next}, tree {tree} showed every item that moved with the content {leftWords}, to within 2 " +
                    "pixels, leaving out drawn content, and every target in the container wholly on screen, with nothing drawn over " +
                    $"it, either moved with the content or where it was{(leftStayed.Count == 0 ? "" : $" ({leftStayed.Count} where they were)")} " +
                    "(observation from the tree), so later checks and inputs use the screen as it was then, with each planned point in " +
                    "that container moved with it, except those on a target that stayed where it was.",
                $"tree {tree}, read when the content was moved back before {next}");
            return await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
        }
        viewport.PutBack(inputs == 0 ?
            $"Before {next}, the items shown when testing began were back where they were, so no input was sent to move the content back " +
                "(observation from the tree)." :
            $"Before {next}, the recorder moved the content back with {sent}, and the items shown when testing began were where they " +
                $"were (observation from the tree). This input is setup, not test evidence.{StepsSent(steps)}");
        // Back within the movement check's pixel, but not exactly: later checks match each item by its bounds, so the
        // screen as it came back is the layout from now on, as after a confirmed return, with each planned point in the
        // container moved with it. Otherwise every tap's target would read as changed by that pixel.
        var residual = AndroidScrollMovement.Compare(startNodes, now.Nodes, moved.Target);
        var shift = residual.Agreeing == 0 ? 0 : moved.Axis == AndroidScrollAxis.Horizontal ? residual.ShiftX : residual.ShiftY;
        if (shift - viewport.RebasedShift(moved.Target, moved.Axis) is var change and not 0)
        {
            var pixels = Math.Abs(shift) == 1 ? "1 pixel" : $"{Math.Abs(shift)} pixels";
            var way = moved.Axis == AndroidScrollAxis.Horizontal ? shift > 0 ? "right" : "left" : shift > 0 ? "down" : "up";
            var away = shift == 0 ? "exactly where they were when testing began" :
                $"{pixels} {way} of where they were when testing began";
            var tree = current.App.Items?.SnapshotIndex;
            viewport.Rebase(current, moved with { Shift = change, Words = $"the items were left {away}" }, $"the move back before {next}",
                $"After the move back before {next}, tree {tree} showed the items {away} (observation from the tree), within the " +
                    "movement check's limit, so later checks and inputs use the screen as it was then, with each planned point in that " +
                    "container moved with it.",
                $"tree {tree}, read when the content was moved back before {next}");
        }
        return await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
    }

    /// <summary>
    /// After the drags of a move back stopped improving with the content <paramref name="moved"/> followed off from where it
    /// was: the shift along the container's way that every item that moved with it agrees on, to within 2 pixels, with drawn
    /// content left out, and that shift in words, with a null problem when every target in the container is wholly on
    /// screen there, and the problem in words otherwise. Null when the items do not agree on a shift, or it is across the
    /// container's way.
    /// </summary>
    private static (int Shift, string Words, string? Problem, IReadOnlyList<AndroidNodeBounds> Stayed)? LeftOff(InvestigationViewport viewport, IReadOnlyList<AndroidTreeNode> start,
        IReadOnlyList<AndroidTreeNode> now, AndroidContentMove moved, AndroidNodeBounds window)
    {
        if (AndroidScrollMovement.Uniform(start, now, moved.Target) is not { } uniform)
        {
            return null;
        }
        var horizontal = moved.Axis == AndroidScrollAxis.Horizontal;
        var (along, across) = horizontal ? (uniform.ShiftX, uniform.ShiftY) : (uniform.ShiftY, uniform.ShiftX);
        if (Math.Abs(across) > 1 || along == 0)
        {
            return null;
        }
        var pixels = Math.Abs(along) == 1 ? "1 pixel" : $"{Math.Abs(along)} pixels";
        var way = horizontal ? along > 0 ? "right" : "left" : along > 0 ? "down" : "up";
        var words = $"{pixels} {way} of where they were when testing began";
        var stayed = new List<AndroidNodeBounds>();
        var problem = ShiftedTargetProblem(start, now, moved.Target, moved.Axis, along, window, viewport.TargetIds, stayed);
        return (along, words, problem, stayed);
    }

    /// <summary>
    /// Null when each target whose center was in the container <paramref name="target"/> at the start is found in
    /// <paramref name="now"/>, by its class, view id and words, either with its bounds those at the start moved by
    /// <paramref name="shift"/> along <paramref name="axis"/> to within 2 pixels, or, as a layer drawn over the container or
    /// an item fixed in it can be, where it was at the start to within a pixel; wholly inside the window and the container;
    /// and with the item drawn on top at its center itself, an item inside it, one holding it or the one drawn over its
    /// center at the start, found again moved with the content or where it was; else the first that is
    /// not, in words. A target that moved must not have had its center inside one that stayed, as its planned point could
    /// not then be told from the other's. A target whose center was on drawn content, such as a map, need only have that
    /// point, moved with the content, still on drawn content, as an item holding a map can change size with the content. The targets are the nodes <paramref name="targets"/> holds, or, when it is null,
    /// each item shown with words or that takes a tap that was wholly inside the container at the start, leaving out drawn
    /// content. The starting bounds of each target that stayed are added to <paramref name="stayed"/>, so its planned point
    /// is not moved.
    /// </summary>
    internal static string? ShiftedTargetProblem(IReadOnlyList<AndroidTreeNode> start, IReadOnlyList<AndroidTreeNode> now,
        AndroidScrollTarget target, AndroidScrollAxis axis, int shift, AndroidNodeBounds window, IReadOnlySet<int>? targets,
        ICollection<AndroidNodeBounds>? stayed = null)
    {
        var was = AndroidScrollContainers.Locate(start, target, exactBounds: false)?.Bounds ?? target.Bounds;
        if (AndroidScrollContainers.Locate(now, target, exactBounds: false)?.Bounds is not { } box)
        {
            return "the container was not found in the Android tree";
        }
        var byIndex = new Dictionary<int, AndroidTreeNode>();
        foreach (var node in now)
        {
            byIndex.TryAdd(node.Index, node);
        }
        var startByIndex = new Dictionary<int, AndroidTreeNode>();
        foreach (var node in start)
        {
            startByIndex.TryAdd(node.Index, node);
        }
        bool Inside(AndroidNodeBounds item, AndroidNodeBounds area) =>
            item.Left >= area.Left && item.Top >= area.Top && item.Right <= area.Right && item.Bottom <= area.Bottom;
        bool Within(AndroidTreeNode inner, AndroidTreeNode outer) => Under(byIndex, inner, outer);
        static bool Under(Dictionary<int, AndroidTreeNode> byIndex, AndroidTreeNode inner, AndroidTreeNode outer)
        {
            for (AndroidTreeNode? at = inner; at is not null; at = at.Parent is { } parent ? byIndex.GetValueOrDefault(parent) : null)
            {
                if (at.Index == outer.Index)
                {
                    return true;
                }
            }
            return false;
        }
        var startDrawn = AndroidInWindow.Drawn(start);
        AndroidTreeNode[] At(AndroidTreeNode node, AndroidNodeBounds expected, int within) => now.Where(item => item.VisibleToUser &&
            item.ClassName == node.ClassName && item.ViewId == node.ViewId && item.Text == node.Text &&
            item.ContentDescription == node.ContentDescription &&
            Math.Abs(item.Bounds.Left - expected.Left) <= within && Math.Abs(item.Bounds.Top - expected.Top) <= within &&
            Math.Abs(item.Bounds.Right - expected.Right) <= within && Math.Abs(item.Bounds.Bottom - expected.Bottom) <= within).ToArray();
        AndroidNodeBounds Shifted(AndroidNodeBounds box) => axis == AndroidScrollAxis.Horizontal ?
            new(box.Left + shift, box.Top, box.Right + shift, box.Bottom) : new(box.Left, box.Top + shift, box.Right, box.Bottom + shift);
        var moved = new List<AndroidTreeNode>();
        var kept = new List<AndroidTreeNode>();
        foreach (var node in start)
        {
            var (x, y) = ((node.Bounds.Left + node.Bounds.Right) / 2, (node.Bounds.Top + node.Bounds.Bottom) / 2);
            if (!AndroidInteractionInventory.Contains(was, new AndroidNodeBounds(x, y, x + 1, y + 1)) ||
                (targets is null ? !node.VisibleToUser || !Inside(node.Bounds, was) || startDrawn.Contains(node.Index) ||
                    string.IsNullOrWhiteSpace(node.Text) && string.IsNullOrWhiteSpace(node.ContentDescription) && !node.Clickable :
                    !targets.Contains(node.Index)))
            {
                continue;
            }
            var expected = Shifted(node.Bounds);
            // A point on drawn content, such as a map, lands on it wherever the item holding it is drawn to, so it is
            // enough that the point, moved with the content, is still on drawn content.
            if (DrawnAt(start, x, y))
            {
                var (px, py) = axis == AndroidScrollAxis.Horizontal ? (x + shift, y) : (x, y + shift);
                if (DrawnAt(now, px, py))
                {
                    continue;
                }
                return $"{Named(node)} had its center on drawn content, and that point moved with the content is not";
            }
            var found = At(node, expected, 2);
            if (found is [] && At(node, node.Bounds, 1) is [var still])
            {
                found = [still];
                kept.Add(node);
            }
            else if (found is [_])
            {
                moved.Add(node);
            }
            if (found is not [var live])
            {
                return $"{Named(node)} was not found once where that shift puts it, or where it was";
            }
            if (!Inside(live.Bounds, window) || !Inside(live.Bounds, box))
            {
                return $"{Named(live)} was not wholly on screen";
            }
            var (cx, cy) = ((live.Bounds.Left + live.Bounds.Right) / 2, (live.Bounds.Top + live.Bounds.Bottom) / 2);
            // An item inside the target, or one holding it, is not drawn over it; nor is one that was already drawn over its
            // center when testing began and is there again, moved with it or where it was, as the point lands as planned.
            if (TopAt(now, cx, cy) is { } top && !Within(top, live) && !Within(live, top) &&
                !(TopAt(start, x, y) is { } before && !Under(startByIndex, before, node) && !Under(startByIndex, node, before) &&
                    (At(before, Shifted(before.Bounds), 2).Contains(top) || At(before, before.Bounds, 1).Contains(top))))
            {
                return $"{Named(live)} had {Named(top)} drawn over its center";
            }
        }
        foreach (var node in moved)
        {
            var center = new AndroidNodeBounds((node.Bounds.Left + node.Bounds.Right) / 2, (node.Bounds.Top + node.Bounds.Bottom) / 2,
                (node.Bounds.Left + node.Bounds.Right) / 2 + 1, (node.Bounds.Top + node.Bounds.Bottom) / 2 + 1);
            if (kept.FirstOrDefault(other => AndroidInteractionInventory.Contains(other.Bounds, center)) is { } over)
            {
                return $"{Named(node)} moved with the content, but its center was inside {Named(over)}, which did not";
            }
        }
        foreach (var node in kept)
        {
            stayed?.Add(node.Bounds);
        }
        return null;
    }

    /// <summary>
    /// The way the last input moves through the screen's items, with the input it is for: 1 to the next item, as a
    /// TalkBack right swipe or Tab does, and -1 to the previous one. It counts only while that input is the last action.
    /// </summary>
    private (string Action, int Way)? _lastWay;

    private int? LastWay => _lastWay is { } way && way.Action == _lastAction ? way.Way : null;
}

internal static class AndroidPastMapped
{
    /// <summary>
    /// Why an item reached at <paramref name="place"/>, an Android item position mapping never saw, with words it saw at
    /// another, is past the mapped part of a list whose content <paramref name="repeats"/>, as mapping found it, in words.
    /// </summary>
    internal static string Repeating((int Row, int Column) place, string repeats) =>
        $"an item at Android's item position {(place.Column == 0 ? $"{place.Row}" : $"row {place.Row}, column {place.Column}")} " +
        "in the mapped list, which mapping never reached, with the words of an item mapping saw at another position, on a list " +
        $"where {repeats}.";
}

/// <summary>
/// The list a screen's map scrolled, for testing (stage 3, step 6 of docs/architecture/android-screen-understanding-plan.md):
/// the main container at its start, the way it scrolls, whether mapping ended on the judgement that it keeps loading
/// more of the same kinds, and the items mapping saw whole in it.
/// </summary>
internal sealed record AndroidTestedList(AndroidScrollTarget Target, AndroidScrollAxis Axis, bool LoadsMore, IReadOnlySet<string> Mapped)
{
    /// <summary>The map's notes of the list moving on after its setup scroll back to the start.</summary>
    public IReadOnlyList<string> RanOn { get; init; } = [];

    /// <summary>The positions Android gave the items mapping saw, whole or cut; none when it gave none or they were not trusted.</summary>
    public IReadOnlySet<(int Row, int Column)> Places { get; init; } = new HashSet<(int Row, int Column)>();

    /// <summary>
    /// When testing began on a segment further down a long screen, scrolled to where mapping read it, that segment's number;
    /// null when testing began at the start (stage 3, step 6).
    /// </summary>
    public int? Segment { get; init; }

    /// <summary>
    /// The words of the items mapping saw in the list on each of its segments, in order, so a return to a segment can tell
    /// which way to go from the words in view where Android gives no item positions; empty when not known.
    /// </summary>
    public IReadOnlyList<HashSet<(string?, string?, string?, string?)>> SegmentWords { get; init; } = [];

    /// <summary>
    /// How mapping ended, in words, when it found the list's content repeating: a step that moved it brought nothing new,
    /// brought again, in order, items mapped already, or brought, at positions not mapped before, only words mapped
    /// already. Null otherwise.
    /// </summary>
    public string? Repeats { get; init; }

    /// <summary>The map's list, when its container scrolled; null otherwise.</summary>
    public static AndroidTestedList? Of(AndroidScreenMap? map) =>
        map is { Scrolls: true, Target: { } target } ? new(target, map.Axis, map.End == AndroidMapEnd.LoadsMore, map.MappedItems)
        {
            RanOn = map.RanOn, Places = map.MappedPlaces,
            Repeats = map.End switch
            {
                AndroidMapEnd.NothingNew => "a step that moved the list brought nothing new",
                AndroidMapEnd.CameRound when map.List is { CameRoundByPositions: true } =>
                    "a step brought, at positions in the list not mapped before, only items whose words were mapped already",
                AndroidMapEnd.CameRound => "a step brought again, in the same order, items mapped already",
                _ => null,
            }
        } : null;
}

/// <summary>
/// A stop for content that moved within a container (see <see cref="AndroidInvestigationReport.LayoutMoved"/>): the
/// container and how it moved, and the tree read when the investigation began, where the screen was tested.
/// </summary>
internal sealed record AndroidLayoutMove(AndroidContentMove Move, IReadOnlyList<AndroidTreeNode> Start);
