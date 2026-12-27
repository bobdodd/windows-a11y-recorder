using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// During app exploration, records each direct tap in the navigation graph and decides how a tap that left the
/// screen under test returns to it. The investigation still confirms the same window, structure and picture
/// before it sends more input.
/// </summary>
internal interface IAndroidNavigationHost
{
    /// <summary>True after a tap went to a screen on the way here: the remaining taps wait for a later visit.</summary>
    bool ResumesLater { get; }

    /// <summary>
    /// After a tap closed a dialog that cannot be brought back on request, the dialog it was: "the dialog that was open
    /// when exploration started" or "the dialog that appeared without input". ResumesLater is then true as well, but no
    /// later visit can come. Null otherwise.
    /// </summary>
    string? Closed { get; }

    /// <summary>A tap that drew a response and stayed on the screen under test.</summary>
    void Stayed(AndroidNavigationControl control);

    /// <summary>Reads the screen a tap opened, records it, and sends Back or reopens the app, or refuses with a problem.</summary>
    Task<AndroidReopenResult> ReturnAsync(IAndroidExplorerInputs modes, AndroidInteractionSnapshot before,
        AndroidNavigationControl control, CancellationToken token);

    /// <summary>
    /// After a return that sent no input, as where the tap arrived was placed on the screen under test, when the check
    /// that followed found the phone somewhere else: withdraws the tap's record as staying on the screen, then reads,
    /// records and returns from where the phone is now, as <see cref="ReturnAsync"/> does.
    /// </summary>
    Task<AndroidReopenResult> ArrivedAgainAsync(IAndroidExplorerInputs modes, AndroidInteractionSnapshot before,
        AndroidNavigationControl control, CancellationToken token);

    /// <summary>The investigation confirmed the screen under test after the return.</summary>
    void Confirmed();

    /// <summary>Whether the placement host checks a return in the same window, instead of the tree's shape.</summary>
    bool Places { get; }

    /// <summary>
    /// Whether the screen under test is an overlay, drawn in the window of the screen it is over, so a return to that
    /// window does not by itself show which of the two is on screen.
    /// </summary>
    bool SharesWindowBelow { get; }

    /// <summary>
    /// After a return in the same window: null when the placement host places the phone on the screen under test with the
    /// same tabs selected as at <paramref name="start"/>, else what it found, in words.
    /// </summary>
    Task<string?> ReturnedAsync(AndroidInteractionSnapshot start, AndroidInteractionSnapshot current, CancellationToken token);

    /// <summary>
    /// Whether the model is asked where the phone is: the placement host places the screen under test and a model is wired.
    /// Then a tap whose trees the shape rules take as staying on the screen is placed by the host, not by those rules.
    /// </summary>
    bool AsksModel { get; }

    /// <summary>
    /// After a tap, with the phone in the window of the screen under test: null when the placement host places the phone on
    /// that screen, in any state, else what it found, in words.
    /// </summary>
    Task<string?> LeftAsync(AndroidInteractionSnapshot current, CancellationToken token);

    /// <summary>
    /// What the last tap that left the screen under test did, as the host found where it went: it closed the screen under
    /// test, an overlay, onto the screen it is over, or it opened another place; with the reason in words. Null when the
    /// tap went nowhere the host could name, or stayed. Set by <see cref="ReturnAsync"/>.
    /// </summary>
    (AndroidTouchOutcome Outcome, string Reason)? Arrival { get; }

    /// <summary>
    /// After Back on the place a tap opened did not return to the screen under test: when that screen is an overlay and the
    /// phone is on the screen it is over, the overlay closed as the tap opened the place, as a navigation drawer does once
    /// an item is chosen. The remaining taps then wait for a later visit, which opens the overlay again by its route, and
    /// this says so in words; null otherwise.
    /// </summary>
    Task<string?> ClosedUnderAsync(AndroidInteractionSnapshot current, CancellationToken token);

    /// <summary>
    /// After Back on the place a tap opened did not return to the screen under test: when the phone is still on the place
    /// Back was sent on, but a state fact of it changed, such as the tab selected under a panel, Back closed something inside
    /// that place rather than the place, so Back is sent again on it, and the result says so. Null, with nothing sent, when
    /// the phone is elsewhere, or when the state is one a Back of this return was already sent in, as the Back before
    /// changed nothing new.
    /// </summary>
    Task<AndroidReopenResult?> BackAgainAsync(IAndroidExplorerInputs modes, AndroidInteractionSnapshot current, CancellationToken token);

    /// <summary>The place the last Back not yet confirmed was sent on, by its name now; null when there is none.</summary>
    string? BackSentOn { get; }

    /// <summary>The app window, by id and display, that was active when that Back was sent; null when there is none.</summary>
    (int Id, int DisplayId)? BackWindow { get; }
}

/// <summary>
/// What the model and the tree matching found on one screen, from the caller. Proposals and Tree are null when
/// discovery could not run; Problem then says why. Detail is the caller's own record of the discovery, returned
/// untouched with the visit so the caller can write its report section.
/// </summary>
public sealed record AndroidScreenDiscovery(IReadOnlyList<AndroidVisionProposal>? Proposals, AndroidProposalTreeReport? Tree,
    string? Problem)
{
    public object? Detail { get; init; }

    /// <summary>The picture the model read, kept so a later visit can tell which slide a target was seen on.</summary>
    public AndroidLivePreviewFrame? Frame { get; init; }

    /// <summary>
    /// The tree read with <see cref="Frame"/>, kept so a later visit can tell whether content testing moved is still away
    /// from where it was when the model read the screen; null when discovery could not run, or in a state saved before it
    /// was kept.
    /// </summary>
    public IReadOnlyList<AndroidTreeNode>? Nodes { get; init; }
}

/// <summary>
/// One screen's investigation. Input holds the first visit's results, with the taps sent on later visits merged
/// in for the targets they tested.
/// </summary>
public sealed record AndroidScreenVisit(AndroidScreenNode Screen, AndroidScreenDiscovery Discovery)
{
    /// <summary>
    /// The model's reading of the place when this visit began (phase 1, step 1 of
    /// docs/architecture/android-exploration-pre-retest-plan.md): the layers it saw drawn over other content, top first,
    /// and the areas the app draws itself, marked map or not, from the last placement before the visit, when that placement
    /// put the phone on this screen. Null when it put the phone elsewhere, when the model gave no usable answer or answered
    /// the question in the order before caching, or when no model was asked; never carried over from another screen or an
    /// earlier visit. A later visit to the screen keeps its own. Later checks during the visit are in their placement lines.
    /// All of it is model inference.
    /// </summary>
    public AndroidPlaceReading? Arrival { get; init; }

    public AndroidInvestigationReport? Input { get; init; }
    public string? InputUnavailable { get; init; }

    /// <summary>For a slide, how many of the model's proposals lay outside the show's area: they belong to the parent screen.</summary>
    public int OutsideArea { get; init; }

    /// <summary>
    /// The first investigation, when a window that appeared without input interrupted it and the screen was then
    /// investigated again from the start; Input holds the second.
    /// </summary>
    public AndroidInvestigationReport? Interrupted { get; init; }

    /// <summary>
    /// After an interruption, the model's first proposals matched to the screen again, which the second investigation's
    /// input was planned from; null when the screen was not investigated again.
    /// </summary>
    public AndroidProposalTreeReport? Rematch { get; init; }

    /// <summary>
    /// The screen's map, made by scrolling its main container to its end and back before the model read the screen;
    /// null when the recorder could not scroll.
    /// </summary>
    public AndroidScreenMap? Map { get; init; }

    /// <summary>
    /// True when mapping ended the visit before any testing input: the phone left the screen, was touched, or the run was
    /// stopped, or mapping's setup input left the phone on another place.
    /// </summary>
    public bool MappingStopped => LeftByMapping || Map?.End is AndroidMapEnd.LeftScreen or AndroidMapEnd.LongPressed or
        AndroidMapEnd.PanelOpened or AndroidMapEnd.PhysicalInput or AndroidMapEnd.StoppedManually;

    /// <summary>
    /// True when mapping's setup input left the phone on another place than the screen, so nothing was tested and the
    /// model did not read the screen: the visit is not kept, and the screen is investigated from the start on a later
    /// visit, without mapping (see <see cref="AndroidScreenNode.MappingLeft"/>).
    /// </summary>
    public bool LeftByMapping { get; init; }

    /// <summary>
    /// The mapped segments past the first, each read by the model on mapping's picture and tested once the list was
    /// scrolled back there (stage 3, steps 5 and 6); empty when the screen was not mapped in more than one segment.
    /// </summary>
    public IReadOnlyList<AndroidSegmentVisit> Segments { get; init; } = [];

    /// <summary>
    /// The first segment's proposals that are the same as one seen more whole on a segment further on, by their place in
    /// the model's list, with that segment in words: they are tested there, not here.
    /// </summary>
    public IReadOnlyDictionary<int, string> Elsewhere { get; init; } = new Dictionary<int, string>();

    /// <summary>
    /// The name of the recording the screen's first visit was made in; null while the run that made it has not yet ended.
    /// An exploration carried on over several recordings keeps every visit, so the report names where each was made.
    /// </summary>
    public string? Recording { get; init; }
}

public sealed record AndroidAppExplorationReport(string Status, AndroidNavigationGraph? Graph,
    IReadOnlyList<AndroidScreenVisit> Screens, string? Restoration)
{
    /// <summary>
    /// The inputs the explorer sent with no activity set, by input: a gap in its own records of what each input was for,
    /// said in the report so it is not hidden. Empty when every input had its activity.
    /// </summary>
    public IReadOnlyDictionary<string, int> InputsWithoutActivity { get; init; } = new Dictionary<string, int>();

    /// <summary>The recording whose saved state the run continued from, or null for a run that began anew.</summary>
    public string? ContinuedFrom { get; init; }

    /// <summary>
    /// The recordings the exploration has run over, in the order they were made, this one last; empty when the run saves
    /// no state. The report's screens are every screen tested in any of them.
    /// </summary>
    public IReadOnlyList<string> Recordings { get; init; } = [];

    /// <summary>The report's sentence on <see cref="InputsWithoutActivity"/>, or null when there were none.</summary>
    public string? InputsWithoutActivityWords => InputsWithoutActivity.Count == 0 ? null :
        "The recorder sent some inputs without saying what they were for, so the Explorer timeline gives no activity for them " +
        $"(measurement): {string.Join(", ", InputsWithoutActivity.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key} {pair.Value}"))}.";
}

public sealed partial class AndroidInteractionExploration
{
    private const int RouteFailureLimit = 2;

    /// <summary>The run status when the tester stopped the exploration; the report still covers what was tested.</summary>
    internal const string ManuallyStopped = "Exploration was stopped manually before it finished. This report covers what was " +
        "tested until then; the navigation section lists the screens not yet investigated or only partly investigated.";
    private const int TesterAttempts = 3;
    private int _exploring;

    /// <summary>The input controls of the exploration running, for reading which task is in front when the tester is asked.</summary>
    private IAndroidExplorerInputs? _exploreModes;

    /// <summary>The exploration's matching of model proposals to the tree, for finding a place's close control again.</summary>
    private Func<AndroidInteractionSnapshot, IReadOnlyList<AndroidVisionProposal>, CancellationToken, Task<AndroidProposalTreeReport?>>?
        _exploreRematch;

    /// <summary>
    /// Explores the app from the screen the tester left it on, taken as home. Each screen is investigated with the
    /// model's proposals; a tap that opens another screen of the app adds it to the graph, and Back returns, checked
    /// on arrival. A tap that goes to a screen on the way here leaves the remaining taps for a later visit. The next
    /// screen is the nearest one not yet finished. Back is never sent on home. When the recorder cannot tell how to
    /// return safely, it asks the tester to put the app back on home. When exploration starts on a dialog, the screen
    /// of the app it closes onto is taken as home instead, since a dialog cannot be brought back on request, and the
    /// tester is only ever asked for a screen. Recording markers name screens by number only.
    /// </summary>
    public async Task<AndroidAppExplorationReport> ExploreAppAsync(AndroidInteractionSnapshot? home,
        Func<AndroidInteractionSnapshot, CancellationToken, Task<AndroidScreenDiscovery>> discover,
        Func<AndroidInteractionSnapshot, IReadOnlyList<AndroidVisionProposal>, CancellationToken, Task<AndroidProposalTreeReport?>> rematch,
        Func<string, CancellationToken, Task<bool>> askTester,
        Func<string, bool> marker, IProgress<string>? progress, CancellationToken cancellation,
        AndroidSavedExploration? continuing = null, string? saveIn = null,
        Func<string, IReadOnlyList<string>, CancellationToken, Task<IReadOnlyList<bool>?>>? askPermission = null)
    {
        if (home?.App.Items is null)
        {
            return new("No live app viewport was available. No input was sent.", null, [], null);
        }
        if (continuing is not null && continuing.Package != home.PackageName)
        {
            return new("The saved state is for another app than the one on the phone, so the run did not continue from it. " +
                "No input was sent.", null, [], null);
        }
        if (Interlocked.Exchange(ref _exploring, 1) != 0)
        {
            return new("An app exploration is already running.", null, [], null);
        }
        var token = cancellation;
        var package = home.PackageName;
        BeginExplorerLog();
        _slideRuns.Clear();
        _noted.Clear();
        _recordingName = saveIn is null ? null : RecordingName(saveIn);
        var graph = continuing?.Graph ?? new AndroidNavigationGraph(Sign(home, package), AndroidScreenSignature.LabelOf(home.App));
        // A run that carries on keeps every visit the exploration's earlier recordings made, so it goes on as one long run
        // would: finished work is not done again, and a screen with work left does only that on a later visit. Only the
        // screen whose testing ended without its results kept is tested again from the start (AndroidSavedExploration).
        var again = continuing?.TestedAgain() ?? [];
        foreach (var node in again)
        {
            graph.Unfinish(node);
        }
        var visits = continuing is null ? new Dictionary<AndroidScreenNode, AndroidScreenVisit>() :
            new Dictionary<AndroidScreenNode, AndroidScreenVisit>(continuing.Visits);
        var order = continuing is null ? new List<AndroidScreenNode>() : [.. continuing.Order];
        if (continuing is not null)
        {
            foreach (var (slide, run) in continuing.SlideRuns)
            {
                _slideRuns[slide] = run;
            }
            _noted.AddRange(continuing.Noted);
        }
        var recordings = _recordingName is null ? [] : (continuing?.Recordings ?? []).Append(_recordingName).ToArray();
        var stack = new List<AndroidScreenNode> { graph.Home };
        var failures = continuing is null ? new Dictionary<AndroidScreenNode, int>() : new Dictionary<AndroidScreenNode, int>(continuing.Failures);
        // The screen under test, from the start of its visit to its end, so a run that ends during it saves what it keeps.
        AndroidScreenNode? testing = null;
        // Set when the run ended at an error rather than the tester's stop: the screen under test then keeps no results.
        var failed = false;
        var modes = Recorded(_investigationModes?.Invoke());
        _exploreModes = modes;
        _exploreRematch = rematch;
        _waysOffFailed.Clear();
        _waysOffTouchedModes = false;
        var tag = Guid.NewGuid().ToString("N")[..8];
        var status = "Exploration finished: every screen found in the app was investigated.";
        string? restoration = null;
        var modesTouched = false;
        var began = marker(continuing is null ? $"Recorder app exploration {tag}: started on {graph.Home.Name}; window {home.App.Window.Id}, " +
            $"tree {home.App.Items.SnapshotIndex}." :
            $"Recorder app exploration {tag}: continued from the state saved in recording {continuing.Recording}, with " +
            $"{graph.Screens.Count(node => node.Kind != AndroidScreenKind.OutsideApp && node.StateOf is null)} app screens and dialogs known " +
            $"and {order.Count} visits kept" +
            (again.Count == 0 ? "" : $", {again.Count} of the screens tested again from the start") +
            $"; window {home.App.Window.Id}, tree {home.App.Items.SnapshotIndex}.");
        if (!began)
        {
            Volatile.Write(ref _exploring, 0);
            return new("The recording no longer accepts markers. No input was sent.", graph, [], null);
        }
        try
        {
            if (modes is null || _investigationDispatch is null)
            {
                throw new InvestigationStop("Input controls were unavailable. No input was sent.");
            }
            await BeginPlacesAsync(graph, home, marker, progress, tag, token, continuing).ConfigureAwait(false);
            // A kept visit whose screen has no work left gets the focus judgement a stop cut off before it was asked; one with
            // work left gets it after its later visit, as in one long run.
            foreach (var node in order.Where(node => visits.ContainsKey(node) && !WorkLeft(node)))
            {
                await JudgeFocusAsync(node, visits[node].Input, marker, progress, tag, token).ConfigureAwait(false);
            }
            var current = home;
            var screen = graph.Home;
            // A run that continues first finds where the phone is, then routes to the next screen left to test.
            var placeFirst = continuing is not null;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (placeFirst)
                {
                    placeFirst = false;
                    var (found, on) = await LocateAsync(graph, package, token).ConfigureAwait(false);
                    current = await PlaceAsync(graph, stack, found, on, package, askTester, marker, progress, tag, token).ConfigureAwait(false);
                }
                else
                {
                    testing = screen;
                    var navigator = new Navigator(this, graph, stack, screen, package, tag, marker);
                    // A stop on this visit for content that moved within a container, which placing the phone can undo.
                    AndroidLayoutMove? layoutStop = null;
                    if (screen.OutsidePending)
                    {
                        // Only the tap outside the panel is left, because a tap inside it closed the panel during its
                        // investigation; the investigation is not run again.
                        await OutsideTapAsync(graph, screen, modes, package, marker, progress, tag, () => modesTouched = true, last: true,
                            token).ConfigureAwait(false);
                    }
                    else if (screen.SegmentsPending && screen.Pending.Count == 0 && screen.PendingPasses == AndroidInvestigationPasses.None &&
                        visits.TryGetValue(screen, out var held))
                    {
                        // Only segments further down are left: the first segment is not tested again.
                        progress?.Report($"Returning to {screen.Name} to test the segments further down that are left.");
                        marker($"Recorder app exploration {tag}: investigating {screen.Name}, remaining segments only.");
                        screen.Visits++;
                        // This visit's own reading, from the placement it began from, before any setup input.
                        var segmentsArrival = ArrivalOf(screen);
                        var within = screen.Relation == AndroidScreenRelation.Overlay ? screen.Panel : null;
                        marker($"Recorder app exploration {tag}: scrolling {screen.Name} back to the start; this input is setup, not test evidence.");
                        var (_, toStart) = await ToStartAsync(current, within, token, within is null ? null : screen.PanelNode).ConfigureAwait(false);
                        if (toStart.Count > 0)
                        {
                            marker($"Recorder app exploration {tag}: the scroll back to the start ended.{StepsSent(toStart)}");
                        }
                        var (segmentVisit, segmentAppeared) = await SegmentsAsync(screen, held, navigator, modes, rematch, package, marker, progress,
                            tag, () => modesTouched = true, token).ConfigureAwait(false);
                        visits[screen] = segmentVisit with { Arrival = segmentsArrival };
                        // A stop keeps what the visit got; nothing more is sent.
                        token.ThrowIfCancellationRequested();
                        if (segmentAppeared is { } appeared && navigator.Unconfirmed is null)
                        {
                            var there = await SettledAsync(token).ConfigureAwait(false);
                            var window = there is null ? null :
                                (await ArriveAsync(graph, there, package, "a window appeared without input", token).ConfigureAwait(false)).Screen;
                            if (window is not null && !ReferenceEquals(window, screen))
                            {
                                graph.AppearedOver(screen, window, appeared);
                                marker($"Recorder app exploration {tag}: {window.Name} appeared over {screen.Name} without input.");
                            }
                        }
                    }
                    else
                    {
                        // The model's reading from the placement this visit begins from, taken before mapping's setup input.
                        var arrival = ArrivalOf(screen);
                        var visit = await VisitAsync(screen, current, visits, navigator, discover, rematch, marker, progress, tag, token,
                                modes, () => modesTouched = true)
                            .ConfigureAwait(false) with { Arrival = arrival };
                        // A visit that mapping left the screen on tested nothing and is not kept: the screen is still to be
                        // investigated, and the route to it brings the phone back for that.
                        if (!visit.LeftByMapping)
                        {
                            if (!visits.ContainsKey(screen))
                            {
                                order.Add(screen);
                            }
                            visits[screen] = visit;
                        }
                        // A stop keeps what the visit got; nothing more is sent or asked, and the focus judgement comes after the
                        // later visit that does the rest.
                        token.ThrowIfCancellationRequested();
                        // Departures from the visual order get the model's judgement once the screen's passes are measured.
                        await JudgeFocusAsync(screen, visit.Input, marker, progress, tag, token).ConfigureAwait(false);
                        layoutStop = visit.Input?.LayoutMoved;
                        graph.Moving(screen, new[] { visit.Interrupted, visit.Input }.SelectMany(report =>
                            report?.QuietWatch?.MovingAreas ?? []));
                        // The segments further down are tested next, each where mapping read it (stage 3, step 6).
                        var segmentAppeared = (AndroidWindowAppearance?)null;
                        if (visit.Segments.Any(segment => !segment.Done) && visit.Input?.Appeared is null && navigator.Unconfirmed is null &&
                            !navigator.ResumesLater && !visit.MappingStopped && screen.PendingPasses == AndroidInvestigationPasses.None &&
                            screen.Pending.Count == 0)
                        {
                            (visit, segmentAppeared) = await SegmentsAsync(screen, visit, navigator, modes, rematch, package, marker, progress, tag,
                                () => modesTouched = true, token).ConfigureAwait(false);
                            visits[screen] = visit;
                            token.ThrowIfCancellationRequested();
                        }
                        // Every slide of the screen's slide shows is a child screen, investigated once, after the screen itself.
                        var slideAppeared = (AndroidWindowAppearance?)null;
                        if (visit.Input is { Appeared: null } && segmentAppeared is null && navigator.Unconfirmed is null && !navigator.ResumesLater &&
                            screen.Relation != AndroidScreenRelation.Slide && !graph.Slides.Any(slide => ReferenceEquals(slide.Parent, screen)))
                        {
                            var (appearedOnSlide, unconfirmedOnSlide) = await SlidesAsync(graph, screen, visit, stack, visits, order, modes,
                                discover, package, marker, progress, tag, () => modesTouched = true, token).ConfigureAwait(false);
                            slideAppeared = appearedOnSlide;
                            navigator.Unconfirm(unconfirmedOnSlide);
                        }
                        if (screen.Relation == AndroidScreenRelation.Overlay && screen.OutsideTap is null && visit.Input?.Appeared is null &&
                            segmentAppeared is null && !navigator.ResumesLater &&
                            navigator.Unconfirmed is null && !visit.MappingStopped)
                        {
                            await OutsideTapAsync(graph, screen, modes, package, marker, progress, tag, () => modesTouched = true, last: false,
                                token).ConfigureAwait(false);
                        }

                        // A window that appeared without input is a node of its own, investigated next when it is the app's.
                        if ((visit.Input?.Appeared ?? segmentAppeared ?? slideAppeared) is { } appeared && navigator.Unconfirmed is null)
                        {
                            var there = await SettledAsync(token).ConfigureAwait(false);
                            var window = there is null ? null :
                                (await ArriveAsync(graph, there, package, "a window appeared without input", token).ConfigureAwait(false)).Screen;
                            if (window is not null && !ReferenceEquals(window, screen))
                            {
                                graph.AppearedOver(screen, window, appeared);
                                marker($"Recorder app exploration {tag}: {window.Name} appeared over {screen.Name} without input.");
                                if (window.Kind != AndroidScreenKind.OutsideApp && window.Progress == AndroidScreenProgress.NotInvestigated &&
                                    stack.IndexOf(screen) is var below and >= 0 && !stack.Contains(window))
                                {
                                    stack.RemoveRange(below + 1, stack.Count - below - 1);
                                    stack.Add(window);
                                    screen = window;
                                    current = there!;
                                    continue;
                                }
                            }
                        }
                    }

                    // A visit that Stop ended part way still reports what it tested, and the screen is still the one under test.
                    if (!cancellation.IsCancellationRequested)
                    {
                        testing = null;
                    }
                    // Where the phone is now: the screen under test, a screen on the way here, or somewhere the recorder cannot route from.
                    var (here, at) = await LocateAsync(graph, package, token).ConfigureAwait(false);
                    if (navigator.Unconfirmed is { } unconfirmed && here is not null)
                    {
                        // A return that went elsewhere is an edge of its own, even to a screen not seen before.
                        at = (await ArriveAsync(graph, here, package, $"the return from {unconfirmed.From.Name}", token).ConfigureAwait(false)).Screen;
                        // Back that left the phone on the place it was sent on, with the window it was sent in still the active one.
                        var windowKept = unconfirmed.Method == AndroidNavigationMethod.Back && ReferenceEquals(at, unconfirmed.From) &&
                            navigator.BackWindow is { } sentIn && here.App.Window.Id == sentIn.Id && here.App.Window.DisplayId == sentIn.DisplayId;
                        graph.Record(unconfirmed.From, unconfirmed.Action, unconfirmed.Method, at, expected: navigator.ExpectedBack ?? screen,
                            control: unconfirmed.Control, windowKept: windowKept);
                        if (at.Kind == AndroidScreenKind.OutsideApp && unconfirmed.Method == AndroidNavigationMethod.Back)
                        {
                            (here, at) = await ReopenAfterBackAsync(graph, unconfirmed.From, at, here!, modes, package, marker, progress, tag, token)
                                .ConfigureAwait(false);
                        }
                    }
                    else if (here is { } settled && at is null && settled.PackageName == package && _tapBeforeStop is { } tap &&
                        tap.Action == _lastAction && _places?.Last is { Decision: { By: "model", Verdict: AndroidPlacementVerdict.New } decision })
                    {
                        // A tap whose new place the investigation's checks missed is returned from by Back before anything else.
                        (here, at) = await LeftByTestAsync(graph, stack, screen, settled, tap, decision.Reason, modes, package, marker, progress, tag,
                            token).ConfigureAwait(false);
                    }
                    current = await PlaceAsync(graph, stack, here, at, package, askTester, marker, progress, tag, token,
                        stopped: layoutStop is null ? null : (screen, layoutStop)).ConfigureAwait(false);
                }

                // Follow the route to the next unfinished screen, checking each step. A route that goes astray is planned again.
                AndroidNavigationRoute? route;
                while (true)
                {
                    route = graph.NextRoute(stack, out var noWayOff);
                    if (route is null && noWayOff is not null)
                    {
                        // The screens left are past a screen with no known way off: its Back went elsewhere and no tap on it
                        // is known to lead down. No step is planned there; the tester is asked to return to home, from
                        // where the screens left are routed to.
                        marker($"Recorder app exploration {tag}: {noWayOff.Name} has no known way off: Back on it went elsewhere " +
                            "and no tap on it is known to lead off it, so no route step was planned there.");
                        modesTouched = true;
                        if (await TalkBackOffAsync(modes, Decide(AndroidExplorerRecords.FindingPlace, AndroidExplorerRules.TesterHome,
                            "to ask the tester to put the app on home"), token).ConfigureAwait(false) is { } off)
                        {
                            throw new InvestigationStop(off + " The exploration needs TalkBack off to move between screens.");
                        }
                        await _modeSettle(token).ConfigureAwait(false);
                        current = await AskForHomeAsync(graph, stack, noWayOff, package, askTester, marker, progress, tag, token)
                            .ConfigureAwait(false);
                        continue;
                    }
                    if (route is null)
                    {
                        // Nothing else is left: the tester is asked about the targets held back for a risky word, and the
                        // ones allowed become pending taps of their screens, which are then routed to (Decision 2).
                        if (await AskHeldAsync(graph, visits, askPermission, marker, progress, tag, token).ConfigureAwait(false))
                        {
                            continue;
                        }
                        break;
                    }
                    var arrived = await FollowAsync(graph, stack, route, modes, package, failures, askTester, marker, progress, tag,
                        () => modesTouched = true, token).ConfigureAwait(false);
                    current = arrived.Snapshot;
                    if (arrived.Reached)
                    {
                        break;
                    }
                }
                if (route is null)
                {
                    var unfinished = graph.Screens.Count(node => node.Kind != AndroidScreenKind.OutsideApp && node.StateOf is null &&
                        node.Progress != AndroidScreenProgress.Investigated);
                    var states = graph.States.Count(node => node.Progress != AndroidScreenProgress.Investigated);
                    status = unfinished + states == 0 ? status : $"Exploration finished with no screen left to route to; {unfinished} of the app's " +
                        "screens and dialogs" + (states == 0 ? "" : $" and {states} of their tab states") +
                        " were partly investigated or not explored. The navigation section says why.";
                    break;
                }
                screen = route.Target;
            }
        }
        catch (InvestigationStop exception)
        {
            status = exception.Message;
            failed = true;
        }
        catch (OperationCanceledException)
        {
            status = ManuallyStopped;
        }
        catch (Exception ex) when (ex is IOException or CompanionUnavailableException or ObjectDisposedException)
        {
            status = "The phone evidence or command connection was interrupted. No further input was requested.";
            failed = true;
        }
        catch (Exception ex)
        {
            failed = true;
            // Any other error ends the run, as the others do, and what was found until then is still reported. The recording
            // says what the error was and where in the recorder it was raised.
            marker($"Recorder app exploration {tag}: stopped by an error in the recorder: {FailureWords(ex)}");
            status = $"The exploration stopped at an error in the recorder ({ex.GetType().Name}). No further input was requested. " +
                "This report covers the screens tested until then. The results of the screen being tested when it happened are not in it, " +
                "though its input is in the recording, and the navigation section lists it with the screens not yet investigated.";
        }
        finally
        {
            // A stop asked for by the tester is said as such whichever step it ended, including a request to the tester
            // that it answered and the screen investigation it interrupted, which still reports what it tested.
            if (cancellation.IsCancellationRequested)
            {
                status = ManuallyStopped;
            }
            RewriteSlideShowNotes();
            try
            {
                if (modes is not null && (modesTouched || _waysOffTouchedModes))
                {
                    progress?.Report("Verifying restoration of the original TalkBack setting.");
                    restoration = await modes.RestoreAsync(Preparing(AndroidExplorerRules.ModesRestored, "testing is over")).ConfigureAwait(false);
                }
                var counts = graph.Screens.Count(node => node.Kind != AndroidScreenKind.OutsideApp && node.StateOf is null);
                var states = graph.States.Count;
                marker($"Recorder app exploration {tag}: ended" + (cancellation.IsCancellationRequested ? ", stopped manually" : "") +
                    $". {counts} app screens and dialogs found, " + (states == 0 ? "" : states == 1 ? "1 tab state, " : $"{states} tab states, ") +
                    $"{order.Count(node => node.Relation != AndroidScreenRelation.Slide)} investigated." +
                    (restoration is null ? "" : " " + restoration));
            }
            finally
            {
                if (saveIn is not null)
                {
                    status += " " + SaveState(saveIn, graph, testing, visits, order, failures, status, continuing, recordings,
                        stopped: cancellation.IsCancellationRequested && !failed, marker, tag);
                }
                _places = null;
                Volatile.Write(ref _exploring, 0);
            }
        }
        // A screen whose testing an error ended before its visit was kept is left to the navigation section.
        return new(status, graph, order.Where(visits.ContainsKey).Select(node => Credited(Stamped(visits[node]))).ToArray(), restoration)
        {
            InputsWithoutActivity = InputsWithoutActivity(),
            ContinuedFrom = continuing?.Recording,
            Recordings = recordings
        };
    }

    /// <summary>
    /// Saves what the run knew in the recording's folder, however it ended, to continue from in a later recording
    /// (<see cref="AndroidSavedExploration"/>), and says so in words for the run's status. A save that fails is said too; it
    /// does not change how the run ended.
    /// </summary>
    /// <summary>The state the last run saved, as it was held when saved.</summary>
    internal AndroidSavedExploration? Saved { get; private set; }

    private string SaveState(string recording, AndroidNavigationGraph graph, AndroidScreenNode? testing,
        Dictionary<AndroidScreenNode, AndroidScreenVisit> visits, List<AndroidScreenNode> order, Dictionary<AndroidScreenNode, int> failures,
        string status, AndroidSavedExploration? continuing, IReadOnlyList<string> recordings, bool stopped, Func<string, bool> marker, string tag)
    {
        // The screen under test when the run ended keeps its visit when the tester stopped it and the visit holds its
        // results, or the screen was finished whole; its methods and taps not reached are left for a later visit. After an
        // error, or a stop before testing began, as during mapping or the model's reading, its results cannot be kept, so it
        // is tested again from the start.
        var kept = testing is not null && stopped && visits.TryGetValue(testing, out var held) &&
            (held.Input is not null || testing.Progress == AndroidScreenProgress.Investigated);
        var again = testing is not null && !kept ? testing : null;
        try
        {
            var bindings = _places?.Bindings();
            AndroidSavedExploration.Save(recording, Saved = new()
            {
                Package = graph.Home.Signature.PackageName,
                Recording = RecordingName(recording),
                ContinuedFrom = continuing?.Recording,
                Recordings = [.. recordings],
                Ended = status,
                Graph = graph,
                Interrupted = again,
                Visits = visits.Where(pair => !ReferenceEquals(pair.Key, again)).ToDictionary(pair => pair.Key, pair => Stamped(pair.Value)),
                Order = [.. order.Where(node => !ReferenceEquals(node, again) && visits.ContainsKey(node))],
                SlideRuns = new(_slideRuns),
                Noted = [.. _noted],
                Failures = failures,
                Places = [.. _places?.Host.Places ?? []],
                LastScreen = _places?.Host.Resolver.LastScreen,
                PlaceNodes = bindings?.Nodes ?? [],
                PlaceTabs = bindings?.Tabs ?? [],
                NodePlaces = bindings?.Places ?? [],
                PutBack = [.. _putBack],
                PutBackFailed = [.. _putBackFailed],
                MovedBackTo = [.. _movedBackTo],
                ValueControls = [.. _valueControls]
            });
            var then = again is not null ? $"; {again.Name}, being tested when the run ended, is tested again from the start then" :
                kept ? $"; {testing!.Name}, being tested when the run was stopped, keeps what it tested, and what it did not reach is " +
                    "tested on a later visit then" : "";
            marker($"Recorder app exploration {tag}: its state was saved in the recording's folder, with every visit, to carry on from" +
                then + ".");
            return "The state at the end was saved in this recording's folder, with every screen's results, so the project's next " +
                "exploration carries on from it" + then + ".";
        }
        catch (Exception ex)
        {
            marker($"Recorder app exploration {tag}: its state could not be saved: {FailureWords(ex)}");
            return $"The state at the end could not be saved, so no later run can continue from this recording ({ex.GetType().Name}: {ex.Message}).";
        }
    }

    /// <summary>The name of the recording this run saves its state in, from its folder; null when it saves none.</summary>
    private string? _recordingName;

    private static string RecordingName(string folder) => Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)));

    /// <summary>A visit with the recording its first visit was made in: this run's, when it was made here.</summary>
    private AndroidScreenVisit Stamped(AndroidScreenVisit visit) =>
        visit.Recording is not null || _recordingName is null ? visit : visit with { Recording = _recordingName };

    /// <summary>Whether a screen still has taps, methods, segments or a tap outside its panel left to test.</summary>
    /// <summary>
    /// Holds back each target of the visit whose direct tap was skipped for a risky word, and notes each allowed one whose
    /// tap was sent (Decision 2). An allowed one whose tap was refused on the visit, as by a check that its control was no
    /// longer where it was planned, is noted with the refusal's reason, in the report and in the recording at the time.
    /// </summary>
    private static void HoldRisky(AndroidNavigationGraph graph, AndroidScreenNode screen, AndroidInvestigationReport report,
        Func<string, bool> marker, string tag)
    {
        foreach (var finding in report.Findings)
        {
            if (finding.ProposalIndex is not { } index)
            {
                continue;
            }
            if (screen.Risky.TryGetValue(index, out var held) && held.Allowed == true)
            {
                if (finding.TouchOutcome is not (AndroidTouchOutcome.NotRun or AndroidTouchOutcome.Skipped))
                {
                    graph.TappedHeld(screen, index);
                }
                else if (finding.TouchOutcome == AndroidTouchOutcome.Skipped && !held.Tapped)
                {
                    var reason = NotSentReason(finding.DirectTouch);
                    graph.HeldNotSent(screen, index, reason);
                    marker($"Recorder app exploration {tag}: the allowed tap of \"{held.Label}\" on {screen.Name} was not sent: {reason}");
                }
                continue;
            }
            if (finding.RiskWord is { } word && finding.TouchOutcome == AndroidTouchOutcome.Skipped)
            {
                graph.Hold(screen, index, finding.Named, word);
            }
        }
    }

    /// <summary>The reason a direct tap was skipped, from the finding's direct-touch result, as a sentence.</summary>
    internal static string NotSentReason(IReadOnlyList<string> directTouch)
    {
        var text = string.Join(" ", directTouch).Trim();
        var at = text.LastIndexOf("Skipped: ", StringComparison.Ordinal);
        var reason = at >= 0 ? text[(at + "Skipped: ".Length)..].Trim() : text;
        if (reason.Length == 0)
        {
            return "the visit gave no reason.";
        }
        return reason.EndsWith('.') ? reason : reason + ".";
    }

    /// <summary>
    /// Asks the tester once about the targets held back for a risky word that the tester has not been asked about, each
    /// listed with its label, its word and its screen. True when the tester allowed at least one, which is then a pending
    /// tap of its screen. Stop exploration on the request ends the exploration. With no way to ask, nothing is allowed.
    /// </summary>
    private static async Task<bool> AskHeldAsync(AndroidNavigationGraph graph,
        Dictionary<AndroidScreenNode, AndroidScreenVisit> visits,
        Func<string, IReadOnlyList<string>, CancellationToken, Task<IReadOnlyList<bool>?>>? askPermission,
        Func<string, bool> marker, IProgress<string>? progress, string tag, CancellationToken token)
    {
        var held = graph.Unasked();
        if (held.Count == 0 || askPermission is null)
        {
            return false;
        }
        var items = held.Select(entry => $"\"{entry.Label}\" on {entry.Screen.Name}, which holds the risky word \"{entry.Word}\"")
            .ToArray();
        var one = held.Count == 1;
        var message = "Everything else in the app has been explored. " + (one ? "One control was" : $"{held.Count} controls were") +
            " held back because " + (one ? "its label holds a word" : "their labels hold words") + " that can mark an action with " +
            "consequences, such as a purchase, a message sent or data deleted. Check each one the recorder may tap, then select " +
            "Continue. A control left unchecked is not tapped. Select Stop exploration to end it.";
        marker($"Recorder app exploration {tag}: asked the tester whether to tap {(one ? "1 control" : $"{held.Count} controls")} " +
            $"held back for a risky word: {string.Join("; ", items)}.");
        progress?.Report("Waiting for the tester to choose which held controls may be tapped.");
        var answers = await askPermission(message, items, token).ConfigureAwait(false);
        if (answers is null)
        {
            throw new InvestigationStop("The tester stopped the exploration.");
        }
        var allowed = new List<string>();
        var refused = new List<string>();
        for (var at = 0; at < held.Count; at++)
        {
            var (screen, index, _, _) = held[at];
            var yes = at < answers.Count && answers[at];
            graph.Answer(screen, index, yes);
            (yes ? allowed : refused).Add(items[at]);
            if (!yes && visits.TryGetValue(screen, out var visit) && visit.Input is { } input)
            {
                visits[screen] = visit with
                {
                    Input = input with
                    {
                        Findings = input.Findings.Select(finding => finding.ProposalIndex == index ? finding with
                        {
                            TouchReason = $"{finding.TouchReason}; the tester did not allow the tap",
                            DirectTouch = [.. finding.DirectTouch,
                                "Not tapped: the tester did not allow the tap when asked at the end of the exploration."]
                        } : finding).ToArray()
                    }
                };
            }
        }
        marker($"Recorder app exploration {tag}: the tester allowed " +
            (allowed.Count == 0 ? "none of them" : string.Join("; ", allowed)) +
            (refused.Count == 0 ? "" : $", and did not allow {string.Join("; ", refused)}") + ".");
        return allowed.Count > 0;
    }

    /// <summary>
    /// Before a later visit to a screen whose mapping found its layout changes, as a panel that slides or a page whose map
    /// collapses as it scrolls: when the content of the screen's container is away from where it was when the model read
    /// the screen, the picture of the container differing from the one the model read and its items moved together in the
    /// tree, it is moved back once, as mapping does, so the methods and taps left are sent on what the model saw, where it
    /// saw it. Testing can leave the content moved with nothing that puts it back, as a stop on another view's scroll event
    /// while a pass had raised a panel over the whole screen (L85). Content the picture shows unchanged is left as it is, and
    /// so is content a move back left, as when the content cannot be moved or the drags landed it as close as they could:
    /// moving it again would make no progress. Returns the screen as left.
    /// </summary>
    private async Task<AndroidInteractionSnapshot> LayoutBackForVisitAsync(AndroidScreenNode screen, AndroidScreenDiscovery read,
        AndroidInteractionSnapshot current, Func<string, bool> marker, string tag, CancellationToken token)
    {
        if (screen.LayoutTarget is not { } target || read is not { Nodes: { } seen, Frame: { } picture } ||
            current.App.Items is not { } items || _movedBackTo.Contains(AndroidSettle.ContentOf(items.Nodes)) ||
            AndroidScrollMovement.Split(seen, items.Nodes, target) is not { Moved.Count: > 0 } ||
            !ContainerPictureChanged(picture, current, target))
        {
            return current;
        }
        var what = AndroidScrollMovement.Described(seen, items.Nodes) is { } words ? $" ({words})" : "";
        marker($"Recorder app exploration {tag}: the content of {screen.Name}'s container is away from where it was when its testing " +
            $"began, in the picture and in the tree{what}; moving it back as mapping does before going on; this input is setup, not " +
            "test evidence.");
        var (back, restored, ended, inputs, steps, off) = await RestoreLayoutAsync(current, seen, target, screen.LayoutAxis,
            $"the layout {screen.Name} had when its testing began, to go on testing it", token).ConfigureAwait(false);
        var near = off is { } pixels ? $", with the items first seen {(pixels == 1 ? "1 pixel" : $"{pixels} pixels")} from where " +
            "they were, as close as the drags had landed them during the move back" : "";
        marker($"Recorder app exploration {tag}: the move back ended after {(inputs == 1 ? "1 input" : $"{inputs} inputs")}" + near +
            (restored ? "" : ended is null ? "" : $", as {ended}") + "." + StepsSent(steps));
        return back;
    }

    private static bool WorkLeft(AndroidScreenNode screen) => screen.Pending.Count > 0 ||
        screen.PendingPasses != AndroidInvestigationPasses.None || screen.SegmentsPending || screen.OutsidePending;

    /// <summary>
    /// An error in words for the recording: its type, its message, and where in the recorder it was raised, as the names
    /// of up to four of the recorder's own methods, from the innermost out, so a run that an error ended can be told apart from one that finished.
    /// </summary>
    public static string FailureWords(Exception error)
    {
        var frames = (error.StackTrace ?? "").Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("at Recorder.", StringComparison.Ordinal))
            .Select(line => line[3..] is var frame && frame.IndexOf('(') is var at and > 0 ? frame[..at] : frame)
            .Distinct()
            .Take(4)
            .ToArray();
        var message = string.Join(" ", error.Message.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim().TrimEnd('.');
        return $"{error.GetType().FullName}: {message}" + (frames.Length == 0 ? "." : $", raised in {string.Join(", called from ", frames)}.");
    }

    /// <summary>
    /// The model's reading of the place from the last placement, when that placement put the phone on
    /// <paramref name="screen"/> (see <see cref="AndroidScreenVisit.Arrival"/>); null without the placement host.
    /// </summary>
    private AndroidPlaceReading? ArrivalOf(AndroidScreenNode screen) => _places?.ReadingOn(screen);

    /// <summary>
    /// The first visit to a screen runs every pass. A later visit runs only the methods that had not begun when a check
    /// that the screen was still under test stopped its testing, or else sends only the taps still pending.
    /// </summary>
    private async Task<AndroidScreenVisit> VisitAsync(AndroidScreenNode screen, AndroidInteractionSnapshot current,
        Dictionary<AndroidScreenNode, AndroidScreenVisit> visits, Navigator navigator,
        Func<AndroidInteractionSnapshot, CancellationToken, Task<AndroidScreenDiscovery>> discover,
        Func<AndroidInteractionSnapshot, IReadOnlyList<AndroidVisionProposal>, CancellationToken, Task<AndroidProposalTreeReport?>> rematch,
        Func<string, bool> marker, IProgress<string>? progress, string tag, CancellationToken token,
        IAndroidExplorerInputs? modes = null, Action? touched = null)
    {
        var graph = navigator.Graph;
        var resume = visits.TryGetValue(screen, out var earlier);
        var restart = resume && screen.Restarting;
        resume &= !restart;
        screen.Restarting = false;
        // The methods left when testing stopped on an earlier visit; none when this visit only sends pending taps.
        var later = resume ? screen.PendingPasses : AndroidInvestigationPasses.None;
        var methods = later != AndroidInvestigationPasses.None;
        progress?.Report(methods ? $"Returning to {screen.Name} to run the methods left when its testing stopped: {PassWords(later)}." :
            resume ? $"Returning to {screen.Name} to send its remaining taps." :
            restart ? $"Investigating {screen.Name} again from the start." : $"Investigating {screen.Name}.");
        marker($"Recorder app exploration {tag}: investigating {screen.Name}" + (methods ? ", remaining methods only." :
            resume ? ", remaining taps only." : restart ? " again from the start." : "."));
        AndroidScreenVisit visit;
        AndroidInvestigationInventory plan;
        var within = screen.Relation == AndroidScreenRelation.Overlay ? screen.Panel : null;
        var panelNode = within is null ? null : screen.PanelNode;
        if ((resume || restart) && earlier?.Map is { Scrolls: true })
        {
            // Testing starts from the start, where mapping left the screen; a route back can leave it part way down.
            marker($"Recorder app exploration {tag}: scrolling {screen.Name} back to the start; this input is setup, not test evidence.");
            (current, var toStart) = await ToStartAsync(current, within, token, panelNode).ConfigureAwait(false);
            if (toStart.Count > 0)
            {
                marker($"Recorder app exploration {tag}: the scroll back to the start ended.{StepsSent(toStart)}");
            }
        }
        if ((resume || restart) && earlier is not null)
        {
            current = await LayoutBackForVisitAsync(screen, earlier.Discovery, current, marker, tag, token).ConfigureAwait(false);
        }
        if (restart || methods)
        {
            // The model's proposals from the first visit are matched to the screen again; the model is not asked again.
            visit = restart ? earlier! with { Interrupted = earlier!.Interrupted ?? earlier.Input, Input = null } : earlier!;
            var proposals = visit.Discovery.Proposals!;
            AndroidProposalTreeReport? tree;
            (current, tree) = await RematchShownAsync(current, visit.Discovery.Tree, proposals, rematch, progress, token)
                .ConfigureAwait(false);
            // The first visit's results, which a later visit's are added to, stay tied to the tree it matched.
            if (tree is not null && restart)
            {
                visit = visit with { Rematch = tree };
            }
            plan = tree is null ? new([], "The model's proposals could not be matched to the screen again.") :
                AndroidProposalInputPlan.Build(current, proposals, tree, ArrivalOf(screen)) with { ProposalFrame = visit.Discovery.Frame };
        }
        else if (!resume)
        {
            // Mapped before the model reads it, so the model and the tests start from the top of its content.
            marker($"Recorder app exploration {tag}: mapping {screen.Name} by scrolling; this input is setup, not test evidence.");
            var premapped = current;
            var learnt = ValueControlsLearnt;
            var unmapped = screen.MappingLeft is not null;
            if (unmapped)
            {
                marker($"Recorder app exploration {tag}: not mapping {screen.Name}: mapping it on an earlier visit left the phone on " +
                    "another place, so it is tested as it was reached.");
            }
            var (map, mapped) = unmapped ? ((AndroidScreenMap?)null, current) :
                await MapAsync(current, within, screen.Name, progress, token, panelNode).ConfigureAwait(false);
            current = mapped;
            // A scroll step that set a control's value is undone and the control is left out, so the screen is mapped again
            // until no new such control is found; each run learns one more, so this ends.
            var earlierMaps = new List<AndroidScreenMap>();
            while (map is { End: AndroidMapEnd.ValueControl } && ValueControlsLearnt > learnt)
            {
                learnt = ValueControlsLearnt;
                earlierMaps.Add(map);
                marker($"Recorder app exploration {tag}: mapping {screen.Name} again without a control that holds a value; this input is setup, not test evidence.");
                (map, mapped) = await MapAsync(current = mapped, within, screen.Name, progress, token, panelNode).ConfigureAwait(false);
                current = mapped;
            }
            if (earlierMaps.Count > 0 && map is not null)
            {
                map = map with { Earlier = earlierMaps };
            }
            if (map is { End: AndroidMapEnd.LeftScreen or AndroidMapEnd.LongPressed or AndroidMapEnd.PanelOpened } &&
                await UndoSetupWindowAsync(graph, screen, premapped, map, modes, package: premapped.PackageName, touched ?? (() => { }), token)
                    .ConfigureAwait(false) is { } undo)
            {
                map = map with { Undo = undo };
                marker($"Recorder app exploration {tag}: {(map.End == AndroidMapEnd.PanelOpened ? "a panel" : "a window")} mapping opened on " +
                    $"{screen.Name} was closed; this input is setup, not test evidence.");
            }
            if (map is not null)
            {
                graph.Mapped(screen, map);
                marker($"Recorder app exploration {tag}: mapped {screen.Name}, {map.Segments.Count} segments, {map.Steps.Count} inputs; " +
                    $"ended: {map.End}.");
            }
            // Mapping's setup input can leave the place with nothing that ends mapping, as a card over a screen that a scroll
            // closes in the same window: before the model reads the screen, the phone is placed by the rule every arrival is
            // placed by, so nothing is read or tested on another place under this one's name.
            if (map is not null && map.Earlier.Sum(earlier => earlier.Steps.Count) + map.Steps.Count is var setupSent and > 0 &&
                map.End is not (AndroidMapEnd.LeftScreen or AndroidMapEnd.LongPressed or AndroidMapEnd.PanelOpened or
                    AndroidMapEnd.PhysicalInput or AndroidMapEnd.StoppedManually) &&
                await LeftByMappingAsync(graph, screen, current, premapped.PackageName, setupSent, token).ConfigureAwait(false) is { } leftBy)
            {
                screen.Unmapped();
                screen.MappingLeft = leftBy;
                marker($"Recorder app exploration {tag}: {screen.Name}: {leftBy}");
                progress?.Report($"Mapping {screen.Name} left it; it is investigated again later, without mapping.");
                // Named from the picture before mapping, which is of the screen; mapping's pictures are not.
                await UnderstandAsync(graph, screen, premapped, null, marker, progress, tag, token).ConfigureAwait(false);
                return new(screen, new AndroidScreenDiscovery(null, null, leftBy)) { InputUnavailable = leftBy, LeftByMapping = true };
            }
            // Understood and named once, mapped, so the model sees its whole content; before mapping's early ends return, so a
            // place whose mapping stopped is named too (stage 3b, changes 2 and 3).
            await UnderstandAsync(graph, screen, premapped, map, marker, progress, tag, token).ConfigureAwait(false);
            if (map is { End: AndroidMapEnd.LeftScreen or AndroidMapEnd.LongPressed or AndroidMapEnd.PanelOpened or AndroidMapEnd.PhysicalInput or
                AndroidMapEnd.StoppedManually })
            {
                graph.Finish(screen, partly: true, note: map.End == AndroidMapEnd.StoppedManually ?
                    "exploration was stopped manually while the screen was being mapped" : map.Undo is not null ?
                    $"mapping it stopped early, and {(map.End == AndroidMapEnd.PanelOpened ? "a panel" : "a window")} the mapping opened was closed; see its section" :
                    "mapping it stopped early; see its section");
                return new(screen, new AndroidScreenDiscovery(null, null, map.Summary)) { Map = map, InputUnavailable = map.Summary };
            }
            (current, var fresher) = await FreshForModelAsync(current, token).ConfigureAwait(false);
            if (fresher is not null)
            {
                marker($"Recorder app exploration {tag}: before the model reads {screen.Name}, {fresher}");
            }
            var found = await discover(current, token).ConfigureAwait(false);
            visit = new(screen, found with { Frame = current.Frame, Nodes = current.App.Items?.Nodes }) { Map = map };
            if (found.Proposals is not { } proposals || found.Tree is null ||
                proposals.Count == 0 && map is not { Stitch: not null, Target: not null, Pieces.Count: > 1 })
            {
                graph.Finish(screen, partly: found.Problem is not null, note: found.Problem is null ? null : "model discovery did not complete");
                return visit with { InputUnavailable = (found.Problem ?? "No model proposals were available.") + " No phone input was sent." };
            }
            // The model reads each segment further down on mapping's picture there, and targets seen on more than one are
            // merged, so each is tested once, on the segment where it was seen most whole (stage 3, step 5). This holds when
            // the model saw nothing to operate on the first segment: a long page can begin with words alone and hold its
            // links or buttons further down.
            var (segments, elsewhere) = await SegmentSightsAsync(screen, map, visit.Discovery, current, discover, marker, progress, tag, token)
                .ConfigureAwait(false);
            visit = visit with { Segments = segments, Elsewhere = elsewhere };
            screen.SegmentsPending = segments.Any(segment => !segment.Done);
            if (proposals.Count == 0)
            {
                // Nothing is tested on the first segment; the segments further down with targets are tested next, as when
                // every target of the first segment was seen more whole further down.
                graph.Finish(screen, partly: false);
                var read = 1 + segments.Count(segment => segment.Discovery.Proposals is not null);
                var tested = segments.Count(segment => !segment.Done);
                return visit with
                {
                    InputUnavailable = AndroidInvestigationSummary.NoTargets + (tested == 0 ?
                        $" on any of the {read} segments the model read, so no phone input was sent." :
                        $" on the first segment, so no phone input was sent on it; the model's targets on " +
                        $"{(tested == 1 ? "1 segment" : $"{tested} segments")} further down are tested there, each in its own section.")
                };
            }
            plan = AndroidProposalInputPlan.Build(current, proposals, found.Tree, ArrivalOf(screen));
        }
        else
        {
            visit = earlier!;
            var proposals = visit.Discovery.Proposals!;
            AndroidProposalTreeReport? tree;
            // Rule A, part A1: each tap still pending is found again in the current picture before it is matched in the
            // tree, as the content may have moved since the model read it, as a sheet raised or lowered does.
            var again = Relocate(visit.Discovery, current, screen.Pending);
            (current, tree) = await RematchShownAsync(current, again.Earlier, again.Proposals, rematch, progress, token)
                .ConfigureAwait(false);
            if (again.Moved && !ReferenceEquals(current.Frame, again.Frame))
            {
                // The rematch waited for a newer screen: the taps are found again on that one, with no further wait.
                again = Relocate(visit.Discovery, current, screen.Pending);
                tree = await rematch(current, again.Proposals, token).ConfigureAwait(false) is { } found ?
                    AndroidProposalTreeMatching.KeepPlaces(again.Earlier, found, current) : null;
            }
            var full = tree is null ? new([], "") : AndroidProposalInputPlan.Build(current, again.Proposals, tree, ArrivalOf(screen),
                screen.Pending);
            // A held target the tester allowed is tapped although its label holds a risky word (Decision 2). One that
            // cannot be tapped now stays in the plan, so the reason is recorded where the tester's answer is (L73), as does
            // a pending tap that is not found again.
            full = full with { Candidates = full.Candidates.Where(candidate => candidate.ProposalIndex is { } index &&
                screen.Pending.Contains(index) && (candidate.Tap || screen.Risky.TryGetValue(index, out var asked) && asked.Allowed == true))
                .ToArray() };
            full = again.Check(full, tree);
            plan = full with { Candidates = full.Candidates
                .Select(candidate => screen.Risky.TryGetValue(candidate.ProposalIndex!.Value, out var held) && held.Allowed == true ?
                    candidate with { RiskAllowed = true } : candidate).ToArray(),
                ProposalFrame = again.Moved ? current.Frame : visit.Discovery.Frame };
        }
        if (screen.Relation == AndroidScreenRelation.Overlay && screen.Panel is { } panel && screen.Parent is { } under)
        {
            plan = OnPanel(plan, panel, under, current, ArrivalOf(screen));
        }
        if (visit.Elsewhere.Count > 0)
        {
            // Targets seen more whole on a segment further down are tested there.
            var moved = plan.Candidates.Count(candidate => candidate.ProposalIndex is { } index && visit.Elsewhere.ContainsKey(index));
            plan = plan with { Candidates = plan.Candidates.Where(candidate =>
                candidate.ProposalIndex is not { } index || !visit.Elsewhere.ContainsKey(index)).ToArray() };
            if (plan.Candidates.Count == 0 && moved > 0 && !resume && !methods && !restart)
            {
                graph.Finish(screen, partly: false);
                return visit with { InputUnavailable = "Every target the model saw on the first segment was seen more whole on a " +
                    "segment further down, where it was tested. No phone input was sent on the first segment." };
            }
        }
        if (plan.Candidates.Count == 0)
        {
            var reason = methods ? $"testing stopped early; see its section; the methods left then, {PassWords(later)}, were not run, " +
                    "as its proposals could not be matched to the screen again" :
                resume ? "the remaining taps could not be matched to the screen again" :
                restart ? "its proposals could not be matched to the screen again after the interruption" : "no input could be planned";
            graph.Finish(screen, partly: true, note: reason);
            return resume ? visit : visit with { InputUnavailable = plan.Coverage + " No phone input was sent." };
        }
        var report = await InvestigateFromAsync(current, (_, _) => Task.FromResult(plan), marker, progress, token,
            passes: methods ? later : resume ? AndroidInvestigationPasses.DirectTouch : AndroidInvestigationPasses.All, host: navigator, inherited: _slideRuns.TryGetValue(screen, out var slideRun) ? slideRun.Inherited : null,
            list: AndroidTestedList.Of(visit.Map)).ConfigureAwait(false);
        graph.SeenInList(screen, report.ListSeen);
        HoldRisky(graph, screen, report, marker, tag);
        if (visit.Map is { Pieces.Count: > 0, LayoutStep: null } screenMap && report.ListViews.Count > 0)
        {
            // Every view testing scrolled the list to is stitched with mapping's segments, so the stitched screen holds
            // all of the list the run reached, on this visit and the ones before.
            IReadOnlyList<AndroidListView> views = [.. screenMap.Tested, .. report.ListViews];
            visit = visit with { Map = screenMap with { Tested = views, Stitch = AndroidScreenStitch.Build(screenMap.Pieces, screenMap.Axis, views) } };
        }
        if (restart)
        {
            report = report with { Interruption = visit.Interrupted?.Appeared };
        }
        if (report.Appeared is not null && !resume)
        {
            if (graph.Restart(screen))
            {
                screen.Note = "a window that appeared without input interrupted its testing; it is investigated again from the start";
                return visit with { Input = report };
            }
            graph.Finish(screen, partly: true, note: "a window that appeared without input interrupted its testing again");
            return visit with { Input = report };
        }
        if (report.BehindMethods.Count > 0)
        {
            screen.ReachedBehind = screen.ReachedBehind.Union(report.BehindMethods).ToArray();
        }
        var planned = plan.Candidates.Where(candidate => candidate.Tap && candidate.Item.Enabled != false)
            .Select(candidate => candidate.ProposalIndex).OfType<int>().ToHashSet();
        var sent = report.Findings.Where(finding => finding.TouchOutcome != AndroidTouchOutcome.NotRun)
            .Select(finding => finding.ProposalIndex).OfType<int>();
        var navigated = navigator.ResumesLater || navigator.Unconfirmed is not null;
        // There is no limit on visits: a screen is visited again for as long as each visit sends at least one of the taps
        // planned for it. A visit that sent none of them made no progress, so the screen is finished with them untried
        // rather than visited again without end.
        var stalled = !planned.Intersect(sent).Any();
        var pending = navigated && !stalled ? planned.Except(sent).ToArray() : [];
        var finished = report.Status == "Investigation finished on the selected viewport.";
        var closed = ReferenceEquals(screen, graph.Start) && graph.Rehomed;
        var unroutable = screen.FoundBy is null && (screen.Appeared is not null || closed);
        // A check that the screen was still under test can stop testing before every method has begun. The methods that
        // had not begun run on a later visit, once the screen is found again; the method that was running is not run
        // again. There is no limit on these visits: each must begin at least one of the methods left for it, otherwise
        // it made no progress and the screen is finished with them untried. The set left shrinks with each visit.
        var methodsStalled = methods && report.PassesLeft == later;
        // A visit that only sends the taps left runs no method of its own, so its stop leaves none for later (see MethodsLeft);
        // one that sends none of its taps finishes the screen with them untried.
        var tapsOnly = resume && !methods;
        var left = AndroidSegmentRuns.MethodsLeft(resume, later, report.PassesLeft, unroutable);
        // A manual stop keeps every result this visit got; the methods and taps it did not reach are left for a later
        // visit, in this run or in the next recording of the exploration (see LeftAtStop).
        // The methods this visit was to run: those left, the direct touch whose taps were left, or all of them.
        var requested = methods ? later : resume ? AndroidInvestigationPasses.DirectTouch : AndroidInvestigationPasses.All;
        var stopped = token.IsCancellationRequested && !finished && !unroutable && navigator.Closed is null;
        if (stopped)
        {
            var (taps, passes) = AndroidSegmentRuns.LeftAtStop(tapsOnly, requested, report.PassesBegun,
                tapsOnly ? screen.Pending : planned, sent);
            pending = [.. taps];
            left = passes;
        }
        var stoppedNote = !finished && !navigated ? token.IsCancellationRequested ? "testing was stopped manually; see its section" +
                (stopped && (pending.Length > 0 || left != AndroidInvestigationPasses.None) ?
                    $"; {StopLeftWords(pending.Length, left)} continue on a later visit" : "") :
            "testing stopped early; see its section" : null;
        if (methods)
        {
            screen.LaterMethods.Add((report.PassesBegun & later, stoppedNote is not null));
        }
        // A visit that runs the methods left follows visits that each stopped; a method cut short on one of them is not run
        // again, so the screen stays partly tested (see CutShort). When none was, the screen is tested in full once the
        // methods left have all run.
        var cut = methods && screen.CutShort;
        // What this visit lost for good: the method that was running when testing stopped, unless it was direct touch and
        // the taps it had not sent were left for later; the taps it was to send that were neither sent nor left; and the
        // methods it was to run that neither began nor were left.
        var running = Running(report.PassesBegun);
        var lost = !finished && running is AndroidInvestigationPasses.ExploreByTouch or AndroidInvestigationPasses.Swipe or
                AndroidInvestigationPasses.Tab && !report.PassesCompleted.HasFlag(running) ||
            requested.HasFlag(AndroidInvestigationPasses.DirectTouch) && (tapsOnly || report.PassesBegun.HasFlag(AndroidInvestigationPasses.DirectTouch)) &&
                planned.Except(sent).Except(unroutable ? [] : pending).Any() ||
            !finished && (requested & ~report.PassesBegun & ~left) != AndroidInvestigationPasses.None;
        // Every later visit that began a method is named, with what it began, so the note does not speak only of the last.
        var history = LaterHistory(screen.LaterMethods);
        var ran = history is null ? "" : $"the methods that had not begun then ran on " +
            $"{(screen.LaterMethods.Count(entry => entry.Begun != AndroidInvestigationPasses.None) == 1 ? "a later visit" : "later visits")}: {history}";
        var methodsNote = stopped ? null : left != AndroidInvestigationPasses.None ?
                $"testing stopped early; see its section; {(methods && history is not null ? ran + "; " : "")}the methods that had not " +
                    $"begun, {PassWords(left)}, continue on a later visit once the screen is found again" :
            !methods && unroutable && report.PassesLeft != AndroidInvestigationPasses.None ?
                $"testing stopped early; see its section; it appeared without input, so no route leads back to it for the methods " +
                    $"that had not begun, {PassWords(report.PassesLeft)}" :
            methodsStalled ? $"testing stopped early; see its section; {(history is null ? "" : ran + "; ")}a later visit to run the " +
                $"methods left then, {PassWords(later)}, began none of them, so they were not run" :
            methods && cut ? $"testing stopped early; see its section; {ran}" :
            methods ? $"testing was stopped before any method began; {ran}" :
            null;
        graph.Finish(screen, partly: methods && (cut || methodsStalled) || !finished && !navigated || navigated && planned.Except(sent).Any(),
            unroutable ? [] : pending,
            passes: left, lost: lost,
            note: methodsNote ?? (stoppedNote is not null ? stoppedNote + (!stopped && tapsOnly && planned.Except(sent).Any() ?
                    "; the taps left for it that this visit did not send were not tried" : "") :
                closed && planned.Except(sent).Any() ? "it was open when exploration started and has closed; a dialog cannot be " +
                    "brought back on request, so its remaining taps were not sent" :
                navigator.Closed is not null && planned.Except(sent).Any() ? "it appeared without input and has closed; a dialog " +
                    "cannot be brought back on request, so its remaining taps were not sent" :
                unroutable && planned.Except(sent).Any() ? "it appeared without input, so no route leads back to it for the remaining taps" :
                navigated && stalled && planned.Except(sent).Any() ? "a visit sent none of the taps left for it, so they were not tried" :
                    null));
        return visit with { Input = resume && visit.Input is { } first ?
            Merge(first, report, methods ? later : AndroidInvestigationPasses.DirectTouch, LaterIn(visit)) : report };
    }

    /// <summary>
    /// The method a visit was running when its testing ended: the last it began, in the order the methods run (Explore by
    /// Touch, swipe, Tab, direct touch), since each begins only once the one before has ended.
    /// </summary>
    internal static AndroidInvestigationPasses Running(AndroidInvestigationPasses begun) =>
        new[] { AndroidInvestigationPasses.DirectTouch, AndroidInvestigationPasses.Tab, AndroidInvestigationPasses.Swipe,
            AndroidInvestigationPasses.ExploreByTouch }.FirstOrDefault(pass => begun.HasFlag(pass));

    /// <summary>
    /// What a manual stop left for a later visit, in words: the taps with no result, not sent or sent as Stop was pressed,
    /// and the methods not begun.
    /// </summary>
    private static string StopLeftWords(int taps, AndroidInvestigationPasses passes)
    {
        var tapWords = taps == 1 ? "the 1 tap with no result" : $"the {taps} taps with no result";
        return passes == AndroidInvestigationPasses.None ? tapWords :
            $"the methods that had not begun, {PassWords(passes)}," + (taps == 0 ? "" : " and " + tapWords);
    }

    /// <summary>
    /// The recording a later visit to a screen is made in, to name in its results, when it is another than the one the
    /// screen's first visit was made in; null when both are this run's, or the run saves no state.
    /// </summary>
    private string? LaterIn(AndroidScreenVisit visit) =>
        _recordingName is { } now && visit.Recording is { } first && !string.Equals(first, now, StringComparison.Ordinal) ? now : null;

    /// <summary>
    /// After a panel drawn over another screen was investigated, and while it is still open, taps once outside it, at a
    /// point inside the window that no control of the screen behind declares a touch action at, as a person tries to
    /// close a panel. Whether it closed is read from the tree, recorded as an edge and said in the report.
    /// </summary>
    private async Task OutsideTapAsync(AndroidNavigationGraph graph, AndroidScreenNode screen, IAndroidExplorerInputs modes,
        string package, Func<string, bool> marker, IProgress<string>? progress, string tag, Action touched, bool last,
        CancellationToken token)
    {
        const string outsidePurpose = "to close the panel by tapping outside it";
        // Straight after the investigation the phone can be elsewhere, as when a tap inside the panel closed it; the walk
        // then comes back for this tap. When it has come back and still is not on the panel, the report says so.
        var missed = $"A tap outside the panel was not tried, because the phone was not showing {screen.Name} when the " +
            "recorder came back to try it.";
        var (snapshot, at) = await LocateAsync(graph, package, token).ConfigureAwait(false);
        if (screen.Panel is not { } panel)
        {
            return;
        }
        if (snapshot is null || !ReferenceEquals(at, screen))
        {
            screen.OutsideTap = last ? missed : null;
            return;
        }
        // With the model's reading of a backdrop beside the panel, the point is on it (Rule A, part A2); otherwise it is
        // chosen clear of the controls the tree shows behind the panel, as before.
        var reading = ArrivalOf(screen);
        var onBackdrop = reading?.Layers.Any(layer => layer.Kind == "backdrop") == true;
        var choice = onBackdrop ? AndroidInWindow.BackdropPoint(reading!, snapshot.App.Items?.Nodes ?? [], snapshot.App.Window.Bounds, panel) :
            AndroidInWindow.OutsidePoint(snapshot, panel);
        if (choice is not { } box)
        {
            screen.OutsideTap = onBackdrop ? "No point on the backdrop the model read beside the panel was clear of the panel, the " +
                "drawing areas and the layers above it, so a tap outside it was not tried." :
                "No point outside the panel was clear of the controls behind it, so a tap outside it was not tried.";
            return;
        }
        progress?.Report($"Tapping outside the panel on {screen.Name}. Leave the phone untouched.");
        touched();
        if (await modes.SetTalkBackAsync(false, Decide(AndroidExplorerRecords.ClosingDialog, AndroidExplorerRules.PanelOutside,
                outsidePurpose + " with TalkBack off"), token).ConfigureAwait(false) is { } off)
        {
            screen.OutsideTap = $"A tap outside the panel was not tried, because TalkBack could not be turned off: {off}";
            return;
        }
        await _modeSettle(token).ConfigureAwait(false);
        (snapshot, at) = await LocateAsync(graph, package, token).ConfigureAwait(false);
        if (snapshot is null || !ReferenceEquals(at, screen))
        {
            screen.OutsideTap = last ? missed : null;
            return;
        }
        if (!TryPoint(snapshot, box, out var point))
        {
            screen.OutsideTap = "A tap outside the panel was not tried, because the point chosen outside it could not be placed on " +
                "the phone's screen.";
            return;
        }
        if (DrawnTapProblemRead(snapshot, point) is { } drawn)
        {
            screen.OutsideTap = $"A tap outside the panel was not tried, because on the tree read just before it {drawn}.";
            return;
        }
        _lastAction = $"the tap outside the panel on {screen.Name}";
        var outside = new AndroidInputDecision(AndroidExplorerRecords.ClosingDialog, outsidePurpose, AndroidExplorerRules.PanelOutside,
            onBackdrop ? new AndroidPlannedTarget("a point on the backdrop outside the panel", box,
                    "the explorer's point outside the panel, on the backdrop the model read beside it") :
                new AndroidPlannedTarget("a point outside the panel where no control behind it declared a touch action", box,
                    "the explorer's point outside the panel, clear of the controls the tree shows behind it"));
        var reply = await SendAsync(snapshot, point, AndroidInvestigationInput.Tap, outside, token).ConfigureAwait(false);
        if (reply.Status != "dispatched" || reply.Started <= 0)
        {
            screen.OutsideTap = $"A tap outside the panel was not completed: {InputProblem(reply.Status)}";
            return;
        }
        await _settle(token).ConfigureAwait(false);
        var after = await SettledAsync(token).ConfigureAwait(false);
        var arrived = after is null ? null :
            (await ArriveAsync(graph, after, package, $"the tap outside the panel on {screen.Name}", token).ConfigureAwait(false)).Screen;
        const string action = OutsideTapAction;
        if (arrived is not null)
        {
            graph.Record(screen, action, AndroidNavigationMethod.Touch, arrived, control: new(action, box));
        }
        var where = onBackdrop ? $"at ({point.X}, {point.Y}), on the backdrop the model read beside it" :
            $"at ({point.X}, {point.Y}), where no control behind it declared a touch action";
        screen.OutsideTap = arrived is null ? $"After a tap outside the panel, {where}, the screen could not be read." :
            ReferenceEquals(arrived, screen) ? $"A tap outside the panel, {where}, left it open (observation from the tree)." :
            ReferenceEquals(arrived, screen.Parent) ? $"A tap outside the panel, {where}, closed it onto {arrived.Name} " +
                "(observation from the tree)." :
            $"A tap outside the panel, {where}, went to {arrived.Name} (observation from the tree).";
        Judged(outside, screen.OutsideTap);
        marker($"Recorder app exploration {tag}: a tap outside the panel on {screen.Name} led to {arrived?.Name ?? "a screen that could not be read"}.");
    }

    /// <summary>The values picture relocation decides by, when a tap still pending is found again (Rule A, part A1).</summary>
    public AndroidRelocationSettings RelocationSettings { get; set; } = new();

    /// <summary>
    /// The taps still pending on a later visit, found again: each pending proposal's box from the picture the model read is
    /// kept where it was when the picture there is unchanged, and otherwise found in the current picture by picture
    /// relocation, and moved there. Without both pictures, nothing is moved and
    /// the taps are planned at their stored places, where the tree's check of the starting match still refuses a tap whose
    /// control has moved. A box not found, or not found uniquely, is refused with the relocation's reason, and nothing is
    /// sent for it. A proposal that moved loses its earlier match by place, so it is matched only where it is now.
    /// </summary>
    private Relocated Relocate(AndroidScreenDiscovery discovery, AndroidInteractionSnapshot current, IReadOnlySet<int> pending)
    {
        var proposals = discovery.Proposals!;
        if (discovery.Frame is not { } before || current.Frame is not { } now || (before.Width, before.Height) != (now.Width, now.Height))
        {
            return new(proposals, discovery.Tree, current.Frame, false, new Dictionary<int, string>(), discovery.Tree);
        }
        var moved = proposals.ToArray();
        var refused = new Dictionary<int, string>();
        var within = current.App.Window.Bounds;
        var changed = false;
        foreach (var index in pending.Where(index => index >= 0 && index < proposals.Count).Order())
        {
            var box = proposals[index].ImageBounds(before.Width, before.Height);
            // A control shown as it was where it was has not moved; only one whose place looks different is searched for.
            if (AndroidPictureRelocation.Unchanged(before, box, now, within, RelocationSettings))
            {
                continue;
            }
            var found = AndroidPictureRelocation.Find(before, box, now, within, [], RelocationSettings);
            if (found is not { Outcome: AndroidRelocationOutcome.Found, Box: { } at })
            {
                refused[index] = $"the control was not found again in the current picture, so nothing was sent: {found.Reason}";
                continue;
            }
            if (at == box)
            {
                continue;
            }
            changed = true;
            moved[index] = proposals[index] with { NormalizedBox = new(
                (int)Math.Round(at.Left * 1000.0 / now.Width), (int)Math.Round(at.Top * 1000.0 / now.Height),
                (int)Math.Round(at.Right * 1000.0 / now.Width), (int)Math.Round(at.Bottom * 1000.0 / now.Height)) };
        }
        var earlier = discovery.Tree;
        if (changed && earlier is not null && earlier.Matches.Count == proposals.Count)
        {
            earlier = earlier with { Matches = earlier.Matches.Select((match, index) => moved[index] == proposals[index] ? match :
                new AndroidProposalTreeMatch(AndroidProposalTreeMatchKind.NoMatch, [])).ToArray() };
        }
        return new(moved, earlier, now, changed, refused, discovery.Tree);
    }

    /// <summary>
    /// Pending proposals found again (see <see cref="Relocate"/>): the proposals with their boxes where the picture shows
    /// them now, the earlier matches to keep places by, the picture they were found on, whether any moved, the reason each
    /// refused one was refused, and the matches of the visit the model read them on.
    /// </summary>
    private sealed record Relocated(IReadOnlyList<AndroidVisionProposal> Proposals, AndroidProposalTreeReport? Earlier,
        AndroidLivePreviewFrame? Frame, bool Moved, IReadOnlyDictionary<int, string> Refused, AndroidProposalTreeReport? First)
    {
        /// <summary>
        /// The plan with each refused proposal not tapped, and, where a proposal matched a node when the model read it, its
        /// tap kept only if the tree now matches it, where the picture shows it, to a node with the same words and role:
        /// otherwise the tree and the picture disagree about the control, and nothing is sent.
        /// </summary>
        public AndroidInvestigationInventory Check(AndroidInvestigationInventory plan, AndroidProposalTreeReport? now) => plan with
        {
            Candidates = plan.Candidates.Select(candidate => candidate.ProposalIndex is not { } index || !candidate.Tap ? candidate :
                Refused.TryGetValue(index, out var why) ? candidate with { Tap = false, TapSkipReason = why } :
                Disagree(index, now) is { } differs ? candidate with { Tap = false, TapSkipReason = differs } : candidate).ToArray()
        };

        private string? Disagree(int index, AndroidProposalTreeReport? now)
        {
            if (First is null || index >= First.Matches.Count ||
                First.Matches[index] is not { Kind: AndroidProposalTreeMatchKind.Matched, Candidates: [var then, ..] })
            {
                return null;
            }
            if (now is null || index >= now.Matches.Count ||
                now.Matches[index] is not { Kind: AndroidProposalTreeMatchKind.Matched, Candidates: [var match, ..] })
            {
                return $"the tree holds no control where the picture shows \"{then.Item.Label}\" now, so the tree and the picture " +
                    "disagree, and nothing was sent";
            }
            return match.Item.Label == then.Item.Label && match.Item.Role == then.Item.Role ? null :
                $"the tree's control where the picture shows \"{then.Item.Label}\" now is \"{match.Item.Label}\", so the tree and " +
                "the picture disagree, and nothing was sent";
        }
    }

    /// <summary>The action of the edge a tap outside a panel records, whose target is the backdrop or the place beside the panel.</summary>
    internal const string OutsideTapAction = "Tap outside the panel";

    // What the tester is told first when a window mapping opened could not be closed, or null; cleared once said.
    private string? _setupWindow;

    /// <summary>Why the window or panel a mapping opened could not be closed, kept until the explorer next asks for help.</summary>
    internal string? SetupWindowProblem => _setupWindow;

    /// <summary>
    /// After mapping sent its setup input, whether the phone still shows the screen, by the placement every arrival is
    /// judged by; nothing is added to the graph. Null when it does; else where it was left instead, in words.
    /// </summary>
    internal async Task<string?> LeftByMappingAsync(AndroidNavigationGraph graph, AndroidScreenNode screen, AndroidInteractionSnapshot mapped,
        string package, int sent, CancellationToken token)
    {
        var now = await SettledAsync(token).ConfigureAwait(false) ?? mapped;
        var at = await FindAsync(graph, now, package, $"the check that {screen.Name} was still shown after it was mapped", token)
            .ConfigureAwait(false);
        if (ReferenceEquals(at, screen))
        {
            return null;
        }
        var inputs = sent == 1 ? "1 setup input" : $"{sent} setup inputs";
        var where = at is null ? "on a place the recorder did not know" : $"on {at.Name}";
        return $"Mapping it by scrolling on its first visit left the phone {where} after mapping's {inputs}, in Android window " +
            $"{now.App.Window.Id}, tree {now.App.Items?.SnapshotIndex} (observation from the tree; the placement decided). Nothing was " +
            "tested on that visit, and the model was not asked to read it then; it is investigated from the start on a later visit, " +
            "reached by its route, and tested as it is reached, without mapping, so the same setup input cannot leave it again.";
    }

    /// <summary>
    /// After mapping stopped because another window of the app came to the front, as a selector's list opens on a long
    /// press, or because a step opened a panel inside the app's window, as a web page's dropdown opens on a tap: closes
    /// that window or panel and checks the screen is back with every control's value as before mapping. For another window
    /// off home it sends Back. On home Back could leave the app, so it taps outside the window, on a point clear of every
    /// control of the screen behind as read before mapping, with TalkBack off. A panel in the app's window is closed by
    /// such a tap first, as Back could also take a web page or the app back a page; off home Back follows when the tap
    /// did not close it. Returns the undo in words, or null when nothing of the app was opened or it could not be undone;
    /// then the tester is told why before being asked for help.
    /// </summary>
    internal async Task<string?> UndoSetupWindowAsync(AndroidNavigationGraph graph, AndroidScreenNode screen, AndroidInteractionSnapshot before,
        AndroidScreenMap map, IAndroidExplorerInputs? modes, string package, Action touched, CancellationToken token)
    {
        const string closePurpose = "to close what mapping opened";
        // The last input sent to close it, whose outcome is written as the undo ends.
        AndroidInputDecision? last = null;
        var opened = Capture();
        if (opened is null || opened.PackageName != package)
        {
            return null;
        }
        var panel = map is { End: AndroidMapEnd.PanelOpened, OpenedPanel: { } shown } && opened.App.Window.Id == before.App.Window.Id ? shown :
            ((AndroidNodeBounds Bounds, AndroidNodeBounds KeyBounds, string? KeyClass)?)null;
        if (panel is null && opened.App.Window.Id == before.App.Window.Id || panel is { } open && !Open(opened, open))
        {
            return null;
        }
        var window = opened.App.Window;
        var area = panel?.Bounds ?? window.Bounds;
        var name = panel is { } found ? $"a panel in the app's window at {Box(found.Bounds)}" :
            $"a window{(window.Title is { Length: > 0 } title ? $" titled \"{title}\"" : "")} at {Box(window.Bounds)}";
        var input = map.Steps.Count == 0 ? "mapping began" :
            $"step {map.Steps.Count} of the mapping ({map.Steps[^1].Purpose}, by {map.Steps[^1].Method})";
        string? Fail(string why)
        {
            _setupWindow = $"Mapping {screen.Name} opened {name} after {input}, and the recorder could not close it: {why}.";
            if (last is not null)
            {
                Judged(last, $"not closed: {why}");
            }
            return null;
        }
        // Whether what was opened is still in front: the window, or the panel in the app's window.
        bool Front(AndroidInteractionSnapshot? now) => now is not null && now.App.Window.Id == window.Id && (panel is not { } kept || Open(now, kept));
        if (modes is null)
        {
            return Fail("input controls were unavailable");
        }
        var home = ReferenceEquals(screen, graph.Home);
        string how;
        if (panel is null && !home)
        {
            if (!Front(Capture()))
            {
                return Fail("the window was no longer in front when Back was about to be sent");
            }
            touched();
            _lastAction = $"Back to close a window mapping opened on {screen.Name}";
            last = Decide(AndroidExplorerRecords.ClosingDialog, AndroidExplorerRules.SetupWindowBack, closePurpose);
            if (await modes.BackAsync(last, token).ConfigureAwait(false) is { } problem)
            {
                return Fail($"Back could not be sent: {problem}");
            }
            how = "Back was sent";
        }
        else
        {
            var what = panel is null ? "window" : "panel";
            if (AndroidInWindow.OutsidePoint(before, area, everyControl: true) is not { } box)
            {
                return Fail(panel is null ? "no point outside it was clear of every control on the screen behind, and Back could leave the app from home" :
                    "no point outside it was clear of every control on the screen behind");
            }
            if (!TryPoint(before, box, out var point))
            {
                return Fail("the point chosen outside it could not be placed on the phone's screen");
            }
            touched();
            if (await modes.SetTalkBackAsync(false, Decide(AndroidExplorerRecords.ClosingDialog, AndroidExplorerRules.SetupWindowOutside,
                    closePurpose + " with TalkBack off"), token).ConfigureAwait(false) is { } off)
            {
                return Fail($"TalkBack could not be turned off for a tap outside it: {off}");
            }
            await _modeSettle(token).ConfigureAwait(false);
            if (Capture() is not { } fresh || !Front(fresh))
            {
                return Fail($"the {what} was no longer in front when the tap outside it was about to be sent");
            }
            if (DrawnTapProblem(fresh, point) is { } drawn)
            {
                return Fail($"on the tree read just before the tap outside it, {drawn}");
            }
            _lastAction = $"the tap outside a {what} mapping opened on {screen.Name}";
            last = new AndroidInputDecision(AndroidExplorerRecords.ClosingDialog, closePurpose, AndroidExplorerRules.SetupWindowOutside,
                new AndroidPlannedTarget($"a point outside the {what} where nothing on the screen behind declared a touch action", box,
                    "the explorer's point outside it, clear of every control the tree showed on the screen behind"));
            var reply = await SendAsync(fresh, point, AndroidInvestigationInput.Tap, last, token).ConfigureAwait(false);
            if (reply.Status != "dispatched" || reply.Started <= 0)
            {
                return Fail($"the tap outside it was not completed: {InputProblem(reply.Status)}");
            }
            how = $"a tap outside it at ({point.X}, {point.Y}), where nothing on the screen behind declared a touch action, was sent";
        }
        await _settle(token).ConfigureAwait(false);
        var after = await SettledAsync(token).ConfigureAwait(false);
        if (panel is not null && !home && Front(after) && Capture() is { } still && Front(still))
        {
            // The tap left the panel open; off home Back closes it as a person would.
            _lastAction = $"Back to close a panel mapping opened on {screen.Name}";
            Judged(last!, "the panel stayed open (observation from the tree)");
            last = Decide(AndroidExplorerRecords.ClosingDialog, AndroidExplorerRules.SetupWindowBack, closePurpose + ", as the tap outside it left it open");
            if (await modes.BackAsync(last, token).ConfigureAwait(false) is { } problem)
            {
                return Fail($"{how}, but the panel stayed open, and Back could not be sent: {problem}");
            }
            how += ", and, with the panel still open, Back was sent";
            await _settle(token).ConfigureAwait(false);
            after = await SettledAsync(token).ConfigureAwait(false);
        }
        if (panel is not null && Front(after))
        {
            return Fail($"{how}, but the panel was still open afterwards (observation from the tree)");
        }
        if (after is null || await FindAsync(graph, after, package, $"the check after a window mapping opened on {screen.Name} was closed",
            token).ConfigureAwait(false) is not { } at || !ReferenceEquals(at, screen))
        {
            return Fail($"{how}, but the phone was not back on {screen.Name} afterwards (observation from the tree)");
        }
        var changed = ControlChanges(before.App.Items?.Nodes ?? [], after.App.Items?.Nodes ?? []);
        if (changed.Count > 0)
        {
            return Fail($"{how}, and the phone was back on {screen.Name}, but {string.Join("; ", changed)} (observation from the trees)");
        }
        Judged(last!, $"closed: the phone was back on {screen.Name} with every control's value as before mapping (observation from the trees)");
        return $"Mapping opened {name} after {input}. {how[..1].ToUpperInvariant()}{how[1..]}, and the phone was back on {screen.Name} " +
            "with every control's value as before mapping (observation from the trees).";
    }

    /// <summary>Whether the panel is still open: a visible node of the app with the area and class of the node it is known by.</summary>
    private static bool Open(AndroidInteractionSnapshot snapshot, (AndroidNodeBounds Bounds, AndroidNodeBounds KeyBounds, string? KeyClass) panel) =>
        (snapshot.App.Items?.Nodes ?? []).Any(node => node.VisibleToUser && node.Bounds == panel.KeyBounds && node.ClassName == panel.KeyClass);

    /// <summary>
    /// The controls whose value differs between two trees of one screen, in words: each node that holds a value (checkable,
    /// a range, editable, with a state description, or a value control such as a selector) is matched by its view id, class and place among nodes
    /// with both, and compared by its checked state, range's current value, text, state description and its descendants' text.
    /// </summary>
    internal static IReadOnlyList<string> ControlChanges(IReadOnlyList<AndroidTreeNode> before, IReadOnlyList<AndroidTreeNode> after)
    {
        var was = AndroidValueControls.Values(before);
        var now = AndroidValueControls.Values(after);
        var changes = new List<string>();
        foreach (var (key, (node, value)) in was)
        {
            if (!now.TryGetValue(key, out var later))
            {
                changes.Add($"{AndroidInteractionExploration.Named(node)} was no longer there");
            }
            else if (later.Value != value)
            {
                changes.Add($"{AndroidInteractionExploration.Named(node)} changed from {value} to {later.Value}");
            }
        }
        return changes;
    }

    /// <summary>
    /// The plan for a panel drawn over another screen: every pass runs, so focus stops outside the panel show whether the
    /// screen behind can be reached, but targets outside the panel are not tapped. They are on the screen behind, where
    /// their taps were tested, and a tap there could act on that screen while the panel is open. A target whose node holds
    /// the panel in the tree, such as the darkening layer it is drawn on, is the panel's own, not the screen behind's.
    /// </summary>
    internal static AndroidInvestigationInventory OnPanel(AndroidInvestigationInventory plan, AndroidNodeBounds panel,
        AndroidScreenNode under, AndroidInteractionSnapshot? current = null, AndroidPlaceReading? reading = null) => plan with
    {
        Panel = panel,
        Candidates = plan.Candidates.Select(candidate => candidate.Tap && candidate.Item.Boxes.Count > 0 &&
            !candidate.Item.Boxes.Any(box => AndroidInWindow.Inside(box, panel)) &&
            // The backdrop the model reads on top at the target's point, kept by the plan as the backdrop itself, is the
            // panel's own: a tap there reaches the backdrop, not the screen behind (Rule A, part A2).
            !(reading is not null && AndroidInteractionExploration.Center(candidate.Item.Boxes[0]) is var point &&
                reading.At(point.X, point.Y).Layer is { Kind: "backdrop" }) &&
            !(current?.App.Items?.Nodes is { } nodes && candidate.Item.NodeIndex is { } index &&
                AndroidInWindow.Holds(nodes, current.App.Window.Bounds, panel, index)) ?
            candidate with
            {
                Tap = false,
                Behind = under.Name,
                TapSkipReason = $"it lies outside the panel, on {under.Name} behind it, where its taps were tested; a tap here " +
                    "could act on that screen while the panel is open"
            } : candidate).ToArray()
    };

    /// <summary>
    /// The later visits that began methods left when testing stopped, in words, such as "keyboard Tab on the first later
    /// visit, which also stopped early; direct touch on the second later visit". Null when none began any.
    /// </summary>
    internal static string? LaterHistory(IReadOnlyList<(AndroidInvestigationPasses Begun, bool Stopped)> visits)
    {
        string[] ordinals = ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth"];
        var parts = visits.Select((entry, at) => (entry, at)).Where(pair => pair.entry.Begun != AndroidInvestigationPasses.None)
            .Select(pair => $"{PassWords(pair.entry.Begun)} on " +
                (pair.at < ordinals.Length ? $"the {ordinals[pair.at]} later visit" : $"later visit {pair.at + 1}") +
                (pair.entry.Stopped ? ", which also stopped early" : "")).ToArray();
        return parts.Length == 0 ? null : string.Join("; ", parts);
    }

    /// <summary>
    /// Adds a later visit's results to the first visit's, for the methods the later visit ran: its taps, or the methods
    /// that had not begun when the first visit's testing stopped. Only those methods' results change; the pass summaries
    /// say which visit ran what.
    /// </summary>
    internal static AndroidInvestigationReport Merge(AndroidInvestigationReport first, AndroidInvestigationReport later,
        AndroidInvestigationPasses ran = AndroidInvestigationPasses.DirectTouch, string? recording = null)
    {
        // A later visit made in another recording than the first names it, as its frames, trees and events are that recording's.
        var label = recording is null ? "Later visit" : $"Later visit, in recording {recording}";
        var where = recording is null ? "later visit, " : $"later visit in recording {recording}, ";
        static Dictionary<int, AndroidInvestigationFinding> By(IEnumerable<AndroidInvestigationFinding> findings) => findings
            .Where(finding => finding.ProposalIndex is not null).GroupBy(finding => finding.ProposalIndex!.Value)
            .ToDictionary(group => group.Key, group => group.First());
        // For the methods a later visit ran after testing stopped, a first visit that did not run one gave each target only
        // a placeholder line for it, which the later visit's lines replace.
        var methods = ran != AndroidInvestigationPasses.DirectTouch;
        IReadOnlyList<string> Later(IReadOnlyList<string> before, bool notRun, IReadOnlyList<string> after) =>
            [.. methods && notRun ? [] : before, .. after.Select(line => $"{label}. " + line)];
        var tapped = By(later.Findings.Where(finding => finding.TouchOutcome != AndroidTouchOutcome.NotRun));
        var explored = ran.HasFlag(AndroidInvestigationPasses.ExploreByTouch) ?
            By(later.Findings.Where(finding => finding.ExploreOutcome != AndroidReachOutcome.NotRun)) : [];
        var swiped = ran.HasFlag(AndroidInvestigationPasses.Swipe) ?
            By(later.Findings.Where(finding => finding.SwipeOutcome != AndroidReachOutcome.NotRun)) : [];
        var tabbed = ran.HasFlag(AndroidInvestigationPasses.Tab) ?
            By(later.Findings.Where(finding => finding.TabOutcome != AndroidReachOutcome.NotRun)) : [];
        var findings = first.Findings.Select(finding =>
        {
            if (finding.ProposalIndex is not { } index)
            {
                return finding;
            }
            if (explored.TryGetValue(index, out var explore))
            {
                finding = finding with
                {
                    ExploreByTouch = Later(finding.ExploreByTouch, finding.ExploreOutcome == AndroidReachOutcome.NotRun, explore.ExploreByTouch),
                    ExploreOutcome = explore.ExploreOutcome,
                    ExploreReason = explore.ExploreReason
                };
            }
            if (swiped.TryGetValue(index, out var swipe))
            {
                finding = finding with
                {
                    Swipe = Later(finding.Swipe, finding.SwipeOutcome == AndroidReachOutcome.NotRun, swipe.Swipe),
                    SwipeOutcome = swipe.SwipeOutcome,
                    SwipeReason = swipe.SwipeReason
                };
            }
            if (tabbed.TryGetValue(index, out var tab))
            {
                finding = finding with
                {
                    Tab = Later(finding.Tab, finding.TabOutcome == AndroidReachOutcome.NotRun, tab.Tab),
                    TabOutcome = tab.TabOutcome,
                    TabReason = tab.TabReason
                };
            }
            return tapped.TryGetValue(index, out var again) ? finding with
            {
                DirectTouch = Later(finding.DirectTouch, finding.TouchOutcome == AndroidTouchOutcome.NotRun, again.DirectTouch),
                TouchOutcome = again.TouchOutcome,
                TouchReason = again.TouchReason,
                TouchDeclaredAtTap = again.TouchDeclaredAtTap,
                RiskWord = finding.RiskWord ?? again.RiskWord,
                VisionLabel = finding.VisionLabel ?? again.VisionLabel,
                TapPictures = [.. finding.TapPictures, .. again.TapPictures]
            } : finding;
        }).ToArray();
        // A method's summary gains the later visit's only when that visit began it; otherwise the later visit has nothing
        // to add, and its "Not run." would repeat in the line each time another later visit is merged.
        var begun = later.PassesBegun & ran;
        var merged = first with
        {
            Status = $"{first.Status} {label}: {later.Status}",
            DirectTouch = begun.HasFlag(AndroidInvestigationPasses.DirectTouch) ? $"{first.DirectTouch} {label}: {later.DirectTouch}" :
                first.DirectTouch,
            Findings = findings,
            Restoration = later.Restoration ?? first.Restoration,
            Keyboard = [.. first.Keyboard, .. later.Keyboard.Select(line => $"{label}. " + line)],
            Values = [.. first.Values, .. later.Values.Select(value => value with { Detail = $"{label}. " + value.Detail })],
            PassesBegun = first.PassesBegun | begun
        };
        if (!methods)
        {
            return merged;
        }
        // A later visit that ran methods other than direct touch also adds what those methods reached and saw.
        return merged with
        {
            TalkBack = begun.HasFlag(AndroidInvestigationPasses.ExploreByTouch) ? $"{first.TalkBack} {label}: {later.TalkBack}" : first.TalkBack,
            Swipe = begun.HasFlag(AndroidInvestigationPasses.Swipe) ? $"{first.Swipe} {label}: {later.Swipe}" : first.Swipe,
            Tab = begun.HasFlag(AndroidInvestigationPasses.Tab) ? $"{first.Tab} {label}: {later.Tab}" : first.Tab,
            HiddenStops = [.. first.HiddenStops, .. later.HiddenStops.Select(line => $"{label}. " + line)],
            UnfocusedScrolls = [.. first.UnfocusedScrolls, .. later.UnfocusedScrolls.Select(line => $"{label}. " + line)],
            BehindPanel = [.. first.BehindPanel, .. later.BehindPanel.Select(line => $"{label}. " + line)],
            BehindMethods = first.BehindMethods.Union(later.BehindMethods).ToArray(),
            ListScrolling = [.. first.ListScrolling, .. later.ListScrolling.Select(line => $"{label}. " + line)],
            ListRanOn = [.. first.ListRanOn, .. later.ListRanOn.Select(line => $"{label}. " + line)],
            ListSeen = first.ListSeen.Union(later.ListSeen).ToHashSet(),
            ListStops = [.. first.ListStops, .. later.ListStops.Where(stop => ran.HasFlag(stop.Method))
                .Select(stop => stop with { Where = where + stop.Where })],
            ListPlaces = first.ListPlaces.Count > 0 ? first.ListPlaces : later.ListPlaces,
            FocusOrders = [.. first.FocusOrders, .. later.FocusOrders
                .Where(order => ran.HasFlag(order.Method == "Tab" ? AndroidInvestigationPasses.Tab : AndroidInvestigationPasses.Swipe))
                .Select(order => order with { Later = true, LaterIn = recording })],
            PassesCompleted = first.PassesCompleted | (later.PassesCompleted & ran),
            MotionNotice = first.MotionNotice ?? later.MotionNotice,
            SpeechOutputNotice = first.SpeechOutputNotice ?? later.SpeechOutputNotice,
            InputResponseNotice = first.InputResponseNotice ?? later.InputResponseNotice,
            StillScrollNotice = first.StillScrollNotice ?? later.StillScrollNotice
        };
    }

    /// <summary>Reads where the phone settled: the snapshot and its known screen, if any. Nothing is added to the graph.</summary>
    private async Task<(AndroidInteractionSnapshot? Snapshot, AndroidScreenNode? Screen)> LocateAsync(AndroidNavigationGraph graph,
        string package, CancellationToken token)
    {
        var snapshot = await SettledAsync(token).ConfigureAwait(false);
        if (snapshot is null)
        {
            return (null, null);
        }
        var screen = await FindAsync(graph, snapshot, package, "where the phone settled", token).ConfigureAwait(false);
        return (Loaded(snapshot), screen);
    }

    /// <summary>
    /// Makes the stack match where the phone is: a screen in the stack keeps the screens below it. An app screen or
    /// dialog not yet investigated, with a route from home, takes that route as the screens below it, so it is
    /// investigated where the phone is, before anything else and without the tester; each screen is investigated
    /// once, so this happens at most once for each. An app screen or dialog already known, with a route from home,
    /// takes that route the same way, and the exploration goes on from it without the tester: its next route leaves it
    /// as those steps came, checked on arrival, and a Back that went elsewhere is not sent again, nor a route that went
    /// elsewhere twice followed again, so this cannot go round without end. On an app screen not known, before the tester
    /// is asked, a list left scrolled is scrolled back, and content a container moved is moved back, each at most once in
    /// one placing, whichever comes first, so placing ends. Anywhere else, the tester is asked to put the app on home.
    /// </summary>
    internal async Task<AndroidInteractionSnapshot> PlaceAsync(AndroidNavigationGraph graph, List<AndroidScreenNode> stack,
        AndroidInteractionSnapshot? here, AndroidScreenNode? at, string package, Func<string, CancellationToken, Task<bool>> askTester,
        Func<string, bool> marker, IProgress<string>? progress, string tag, CancellationToken token, bool listTried = false,
        (AndroidScreenNode Screen, AndroidLayoutMove Move)? stopped = null, bool layoutTried = false)
    {
        var content = here is null ? null : AndroidSettle.ContentOf(here.App.Items?.Nodes ?? []);
        if (_puttingBack is { } tried)
        {
            // The placing after a put back: when the content is as it was before, the put back changed nothing.
            _puttingBack = null;
            if (content == tried.Content)
            {
                _putBackFailed.Add(tried);
            }
        }
        if (_places is not null && here is not null && at is not null && here.PackageName == package &&
            Away(graph, here, at, package, listTried, stopped, layoutTried) is { } away &&
            !_putBackFailed.Contains((at, content!)) && _putBack.Add((at, content!, at.Progress, at.PendingPasses)))
        {
            _puttingBack = (at, content!);
            // The host places the phone on a screen in any state, but testing and routes rely on the state the screen was
            // investigated in: its list showing items seen there, its moving content where mapping left it. When the
            // screen's own shape rules no longer match it, and its list was scrolled past or a container moved its content,
            // it is put back, as for a screen not found, before going on from it. Two no-progress guards: a put back that
            // left the content as it was is not tried again from that content, and the same state read again with the
            // screen's testing no further on is not put back again. So a screen whose content moves each time it is tested
            // is put back once for each step its testing makes, and content that cannot be moved is tried once.
            marker($"Recorder app exploration {tag}: the placement took the phone to be on {at.Name}, with {away}; putting it back " +
                "as it was when investigated before going on; this input is setup, not test evidence.");
            at = null;
        }
        if (here is not null && at?.Picker is { } picker)
        {
            // A picker is never a place to go on from: it is not explored, and the phone is placed on one only when Back did
            // not cancel it, so the tester is asked, as for any return that fails (stage 3a, change 9).
            marker($"Recorder app exploration {tag}: the app is on {at.Name}, {picker} that Back did not cancel; asking the tester.");
            return await AskForHomeAsync(graph, stack, at, package, askTester, marker, progress, tag, token).ConfigureAwait(false);
        }
        if (here is not null && at is not null && stack.IndexOf(at) is var index and >= 0)
        {
            stack.RemoveRange(index + 1, stack.Count - index - 1);
            return here;
        }
        if (here is not null && at is { Kind: not AndroidScreenKind.OutsideApp, Progress: AndroidScreenProgress.NotInvestigated } &&
            here.PackageName == package && graph.PathTo(at) is var path && ReferenceEquals(path[0], graph.Home))
        {
            stack.Clear();
            stack.AddRange(path);
            marker($"Recorder app exploration {tag}: the app is on {at.Name}, not yet investigated, reached from " +
                $"{path[^2].Name}; investigating it here.");
            return here;
        }
        if (await TryRehomeAsync(graph, stack, here, at, package, marker, tag, token).ConfigureAwait(false))
        {
            return here!;
        }
        if (here is not null && at is { Kind: not AndroidScreenKind.OutsideApp } && here.PackageName == package &&
            graph.PathTo(at) is { Count: > 1 } known && ReferenceEquals(known[0], graph.Home))
        {
            // A screen already investigated, off the way here, that home leads to along known steps: the exploration goes
            // on from it, as from any screen on its way, so the next route leaves it as those steps came, by Back or the tab
            // selected before, each step checked on arrival. Back is not sent where it already went elsewhere; the tester
            // is asked then, as before.
            stack.Clear();
            stack.AddRange(known);
            marker($"Recorder app exploration {tag}: the app is on {at.Name}, already known, reached from {known[^2].Name}; " +
                "going on from there.");
            return here;
        }
        if (!listTried && here is not null && at is null && here.PackageName == package &&
            graph.ScrolledLike(Sign(here, package)) is { } like)
        {
            // The app may be on a screen whose list was left showing items not seen before. The list is scrolled back to
            // its start once, as on a return before testing, and the phone placed again; the tester is asked only when
            // that does not find a known screen.
            marker($"Recorder app exploration {tag}: the app is on a screen with the shape of {like.Name} and its list scrolled " +
                "to items not seen before; scrolling the list back to the start; this input is setup, not test evidence.");
            progress?.Report($"Scrolling the list back to the start to find {like.Name} again.");
            var (_, toStart) = await ToStartAsync(here, like.Relation == AndroidScreenRelation.Overlay ? like.Panel : null, token,
                like.Relation == AndroidScreenRelation.Overlay ? like.PanelNode : null)
                .ConfigureAwait(false);
            var (back, found) = await LocateAsync(graph, package, token).ConfigureAwait(false);
            marker($"Recorder app exploration {tag}: the scroll back ended. {Where(back, found, package, labels: false, graph)}" +
                StepsSent(toStart));
            // The scroll back is tried once. It leaves a layout that moved, as a panel that slides, for the steps below
            // that move content back: the scroll may itself have moved it, as on a sheet that answers a scroll by changing
            // its size, so a scroll that found no known screen does not stop the phone being placed by them.
            return await PlaceAsync(graph, stack, back, found, package, askTester, marker, progress, tag, token, listTried: true,
                stopped, layoutTried).ConfigureAwait(false);
        }
        if (!layoutTried && here is not null && at is null && here.PackageName == package && here.App.Items is { } items &&
            graph.MovedLike(Sign(here, package), items.Nodes) is { LayoutTarget: { } target } moved)
        {
            // The app may be on a screen whose mapping found its layout changes, as a panel that slides, with the content
            // left elsewhere. It is moved back once, as mapping does, and the phone placed again; the tester is asked only
            // when that does not find a known screen.
            var what = AndroidScrollMovement.Described(moved.Signature.Nodes, items.Nodes) is { } words ? $" ({words})" : "";
            marker($"Recorder app exploration {tag}: the app is on a screen with the shape of {moved.Name} but for its container, " +
                $"whose content moved since {moved.Name} was first seen{what}; moving it back as mapping does; this input is setup, " +
                "not test evidence.");
            progress?.Report($"Moving content back to find {moved.Name} again.");
            var (_, restored, ended, inputs, steps, off) = await RestoreLayoutAsync(here, moved.Signature.Nodes, target, moved.LayoutAxis,
                $"the layout {moved.Name} was first seen with, to place the phone", token).ConfigureAwait(false);
            var (back, found) = await LocateAsync(graph, package, token).ConfigureAwait(false);
            // Stopped as close as the drags land: how far off is said, as the screen is then found by its shape, not by the
            // items being exactly where they were.
            var near = off is { } pixels ? $", with the items first seen {(pixels == 1 ? "1 pixel" : $"{pixels} pixels")} from where " +
                "they were, as close as the drags had landed them during the move back" : "";
            marker($"Recorder app exploration {tag}: the move back ended after {(inputs == 1 ? "1 input" : $"{inputs} inputs")}" +
                near + (restored ? "" : ended is null ? "" : $", as {ended}") + $". {Where(back, found, package, labels: false, graph)}" +
                StepsSent(steps));
            return await PlaceAsync(graph, stack, back, found, package, askTester, marker, progress, tag, token, listTried,
                layoutTried: true).ConfigureAwait(false);
        }
        // The move backs pass no stopped layout on, so this is tried at most once in one placing, as the one above.
        if (here is not null && at is null && here.PackageName == package && here.App.Items is { } now &&
            stopped is ({ } tested, { } layout) && tested.Signature.SameWindow(Sign(here, package)) &&
            AndroidScrollContainers.Locate(now.Nodes, layout.Move.Target, exactBounds: false) is not null)
        {
            // Testing on the screen just visited stopped because the content of a container moved within it, as a panel
            // that slides open when TalkBack brings a view on screen, and the phone is now in the same window with a shape
            // not seen before. This holds for a screen of any kind, and whether or not its own mapping found a container
            // to scroll: the trees of the stop name the container. Its content is moved back once to where it was when
            // testing began, as mapping does, and the phone placed again; the tester is asked only when that does not
            // find a known screen.
            var what = AndroidScrollMovement.Moving(layout.Start, now.Nodes)?.Words is { } words ? $" ({words})" : "";
            marker($"Recorder app exploration {tag}: the app is in the window of {tested.Name} with a shape not seen before, and " +
                $"testing on {tested.Name} stopped when the content of a container moved within it{what}; moving it back to where " +
                $"it was when testing began, as mapping does; this input is setup, not test evidence.");
            progress?.Report($"Moving content back to find {tested.Name} again.");
            var (_, restored, ended, inputs, steps, off) = await RestoreLayoutAsync(here, layout.Start, layout.Move.Target,
                layout.Move.Axis, $"the layout {tested.Name} had when testing began, to place the phone", token).ConfigureAwait(false);
            var (back, found) = await LocateAsync(graph, package, token).ConfigureAwait(false);
            var near = off is { } pixels ? $", with the items first seen {(pixels == 1 ? "1 pixel" : $"{pixels} pixels")} from where " +
                "they were, as close as the drags had landed them during the move back" : "";
            marker($"Recorder app exploration {tag}: the move back ended after {(inputs == 1 ? "1 input" : $"{inputs} inputs")}" +
                near + (restored ? "" : ended is null ? "" : $", as {ended}") + $". {Where(back, found, package, labels: false, graph)}" +
                StepsSent(steps));
            return await PlaceAsync(graph, stack, back, found, package, askTester, marker, progress, tag, token, listTried,
                layoutTried: true).ConfigureAwait(false);
        }
        return await AskForHomeAsync(graph, stack, at, package, askTester, marker, progress, tag, token).ConfigureAwait(false);
    }

    /// <summary>Whether two nodes are one screen: the same node, or a screen and a tab state of it, or two states of one screen.</summary>
    internal static bool SameScreen(AndroidScreenNode one, AndroidScreenNode other) =>
        ReferenceEquals(one.StateOf ?? one, other.StateOf ?? other);

    /// <summary>
    /// Why a screen the host placed the phone on is not in the state it was investigated in, in words, or null: its shape
    /// rules do not match the tree, and one of the ways back applies to that same screen, each at most once in one placing:
    /// its list scrolled so that no item seen there whole is in view, content a container moved since it was first seen, or
    /// content that moved while it was tested and is still away from where it was when testing began.
    /// </summary>
    private static string? Away(AndroidNavigationGraph graph, AndroidInteractionSnapshot here, AndroidScreenNode at, string package,
        bool listTried, (AndroidScreenNode Screen, AndroidLayoutMove Move)? stopped, bool layoutTried)
    {
        var signature = Sign(here, package);
        if (at.Kind == AndroidScreenKind.OutsideApp || graph.Find(signature) is not null)
        {
            return null;
        }
        if (!listTried && ReferenceEquals(graph.ScrolledLike(signature), at) && AndroidNavigationGraph.ScrolledPast(at, signature))
        {
            return "its list scrolled to items not seen there";
        }
        if (!layoutTried && here.App.Items is { } items && graph.MovedLike(signature, items.Nodes) is { LayoutTarget: not null } moved &&
            ReferenceEquals(moved, at))
        {
            return "content a container moved since it was first seen";
        }
        // A tab state shares its screen's window and content, so content that moved while a state of a screen was tested
        // is away on that screen and each of its states alike.
        return here.App.Items is { } now && stopped is ({ } tested, { } layout) && SameScreen(tested, at) &&
            tested.Signature.SameWindow(signature) && AndroidScrollContainers.Locate(now.Nodes, layout.Move.Target, exactBounds: false) is not null &&
            AndroidScrollMovement.Moving(layout.Start, now.Nodes) is not null ?
            "content that moved while it was tested" : null;
    }

    /// <summary>
    /// The setup steps sent, in words, with where each drag began and ended, after the line that says how they ended, so
    /// the recording shows what each input was; empty when none was sent.
    /// </summary>
    private static string StepsSent(IReadOnlyList<AndroidMapStep> steps) =>
        steps.Count == 0 ? "" : " " + string.Join(" ", AndroidScreenMap.StepLines(steps));

    /// <summary>
    /// Testing on a screen was stopped by a check of its scope just after a test tap on it, the tap being the last input, and
    /// the phone is where the model places a place not known before: the tap opened it, though the investigation's own
    /// checks did not take it as leaving (stage 3a slice 14, fix 3). The place is recorded as reached by that tap, as any
    /// other tap that leaves, Back is sent on it once, and the phone is placed again, so the exploration goes on from the
    /// screen under test rather than moving content back on a place it never showed, or asking the tester. A place the
    /// arrival finds known, or one on the way here, is left to the placing that follows, which knows how to go on from it.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot? Snapshot, AndroidScreenNode? Screen)> LeftByTestAsync(AndroidNavigationGraph graph,
        List<AndroidScreenNode> stack, AndroidScreenNode screen, AndroidInteractionSnapshot here,
        (string Action, AndroidNavigationControl Control) tap, string reason, IAndroidExplorerInputs modes, string package,
        Func<string, bool> marker, IProgress<string>? progress, string tag, CancellationToken token)
    {
        var (to, found) = await ArriveAsync(graph, here, package, $"where testing on {screen.Name} left the phone", token).ConfigureAwait(false);
        if (!found || to.Kind == AndroidScreenKind.OutsideApp || SameScreen(to, screen) || stack.Contains(to))
        {
            return (here, to);
        }
        graph.Record(screen, tap.Control.Label, AndroidNavigationMethod.Touch, to, control: tap.Control);
        marker($"Recorder app exploration {tag}: testing on {screen.Name} ended with the phone on a place not known before " +
            $"({reason}), and the last input was {tap.Action} on {screen.Name}, so that tap led to {to.Name}, found now; sending Back " +
            "on it to return; this input is setup, not test evidence.");
        progress?.Report($"A tap on {screen.Name} led to {to.Name}. Sending Back to return.");
        _lastAction = $"Back on {to.Name}, which a tap on {screen.Name} led to";
        var leave = Decide(AndroidExplorerRecords.Returning, AndroidExplorerRules.NewPlaceLeftByBack, $"to return from {to.Name}");
        if (await modes.BackAsync(leave, token).ConfigureAwait(false) is { } problem)
        {
            marker($"Recorder app exploration {tag}: Back could not be sent on {to.Name}: {problem}");
            return (here, to);
        }
        var (back, at) = await LocateAsync(graph, package, token).ConfigureAwait(false);
        if (back is null)
        {
            return (null, null);
        }
        var arrived = at ?? (await ArriveAsync(graph, back, package, $"Back on {to.Name}", token).ConfigureAwait(false)).Screen;
        graph.Record(to, "Back", AndroidNavigationMethod.Back, arrived, expected: screen);
        Judged(leave, $"Back on {to.Name} led to {arrived.Name}");
        marker($"Recorder app exploration {tag}: Back on {to.Name} led to {arrived.Name}.");
        return arrived.Kind == AndroidScreenKind.OutsideApp ?
            await ReopenAfterBackAsync(graph, to, arrived, back, modes, package, marker, progress, tag, token).ConfigureAwait(false) :
            (back, arrived);
    }

    /// <summary>
    /// Back on a screen left the app, as Back does on the first screen of an app's task. The app is opened again once
    /// from its launcher entry, as a person would from its icon; it is never force-stopped and its task is not cleared.
    /// Where it opens is an edge of its own, from the other app in front.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot? Snapshot, AndroidScreenNode? Screen)> ReopenAfterBackAsync(
        AndroidNavigationGraph graph, AndroidScreenNode from, AndroidScreenNode outside, AndroidInteractionSnapshot here,
        IAndroidExplorerInputs modes, string package, Func<string, bool> marker, IProgress<string>? progress, string tag,
        CancellationToken token)
    {
        marker($"Recorder app exploration {tag}: Back on {from.Name} left the app; opening the app again from its launcher entry.");
        progress?.Report("Back left the app. Opening the app again from its launcher entry.");
        var reopen = Decide(AndroidExplorerRecords.Returning, AndroidExplorerRules.ReopenAfterBackLeft, "to open the app again after Back left it");
        var reopened = await modes.ReopenAsync(package, reopen, token).ConfigureAwait(false);
        if (reopened.Problem is { } problem)
        {
            Judged(reopen, $"not opened again: {problem}");
            marker($"Recorder app exploration {tag}: the app could not be opened again. {problem}");
            graph.ReopenFailed(from, problem);
            return (here, outside);
        }
        var (snapshot, _) = await LocateAsync(graph, package, token).ConfigureAwait(false);
        if (snapshot is null)
        {
            return (null, null);
        }
        var arrived = (await ArriveAsync(graph, snapshot, package, "the launcher entry after Back left the app", token).ConfigureAwait(false)).Screen;
        graph.Record(outside, "Launcher entry", AndroidNavigationMethod.Launcher, arrived);
        graph.ReopenedAfterBack(from, arrived);
        // The launcher entry has just opened the app on this place, so it is known not to be a way off it.
        _waysOffFailed.Add((arrived, LauncherWay));
        Judged(reopen, $"the launcher entry opened {arrived.Name}");
        marker($"Recorder app exploration {tag}: the launcher entry opened {arrived.Name}.");
        return (snapshot, arrived);
    }

    /// <summary>
    /// Returns to the app from another app's screen that an action in the app brought to the front. When Android lists, in
    /// the task in front, an activity of the app below the other app's activity, the app opened that screen inside its own
    /// task, as a browser's in-app tab for a sign-in page is opened. Opening the app from its launcher entry would bring that
    /// task back as it is, with the other screen still on top, so Back is sent, as a person returns: it finishes the
    /// activity on top and shows the app's below it. Back is sent again only while each one changed what the other app
    /// showed and Android still lists the app's activity below it, so a screen that keeps Back to itself stops the return;
    /// Back is never sent when the app's own activity is not listed below, because there Back can end the other app's task
    /// or reach the launcher. Otherwise, and when the task cannot be read, the app is opened from its launcher entry.
    /// </summary>
    private async Task<AndroidReopenResult> LeaveOtherAppAsync(IAndroidExplorerInputs modes, string package,
        AndroidInteractionSnapshot shown, CancellationToken token)
    {
        const string purpose = "to return to the app from another app";
        if (await modes.FrontTaskAsync(token).ConfigureAwait(false) is not { } task || !task.OpenedInside(package))
        {
            return await modes.ReopenAsync(package, Decide(AndroidExplorerRecords.Returning, AndroidExplorerRules.OtherAppByLauncher, purpose),
                token).ConfigureAwait(false);
        }
        var backs = 0;
        var showing = Shown(shown);
        while (true)
        {
            token.ThrowIfCancellationRequested();
            _lastAction = "Back on the other app's screen opened inside the app's task";
            if (await modes.BackAsync(Decide(AndroidExplorerRecords.Returning, AndroidExplorerRules.OtherAppByBack, purpose), token)
                .ConfigureAwait(false) is { } problem)
            {
                return new(problem, "");
            }
            backs++;
            await _settle(token).ConfigureAwait(false);
            var after = await SettledAsync(token).ConfigureAwait(false);
            if (after is null)
            {
                return new("After Back on the other app's screen, the phone's screen could not be read, so no further input was sent.", "");
            }
            if (after.PackageName == package)
            {
                return new(null, backs == 1 ? "Android accepted the Back key." :
                    $"Android accepted {backs} Back keys; each one before the last changed what the other app showed.")
                {
                    Way = "sent Back on the other app's screen, which Android listed in the app's own task above an activity of the app",
                    Then = "Back was then sent on the other app's screen, which Android listed in the app's own task above an activity of the app",
                    ByBack = true
                };
            }
            if (await modes.FrontTaskAsync(token).ConfigureAwait(false) is not { } now || !now.OpenedInside(package))
            {
                return new("After Back, Android no longer listed an activity of the app below the screen in front in the same task, " +
                    "so no further Back was sent.", "");
            }
            if (Shown(after) == showing)
            {
                return new("Back on the other app's screen, opened inside the app's task, changed nothing it showed, so no " +
                    "further Back was sent.", "");
            }
            showing = Shown(after);
        }

        static string Shown(AndroidInteractionSnapshot snapshot) =>
            $"{snapshot.PackageName}|{snapshot.App.Window.Id}|{Sign(snapshot, snapshot.PackageName).Key}";
    }

    /// <summary>The known screen with a mapped list that a screen not found before has the shape of; null otherwise.</summary>
    private static AndroidScreenNode? Scrolled(AndroidNavigationGraph graph, AndroidInteractionSnapshot? snapshot, AndroidScreenNode? screen,
        string package) =>
        snapshot is not null && screen is null && snapshot.PackageName == package ? graph.ScrolledLike(Sign(snapshot, package)) : null;

    /// <summary>
    /// Where the phone is, for the tester and the report. Markers use <paramref name="labels"/> false: numbers only. With
    /// <paramref name="graph"/>, a screen not found before that has the shape of a known screen with a mapped list, but
    /// shows none of the list's items seen before, is said to be that, as its list may have been left scrolled there.
    /// </summary>
    private static string Where(AndroidInteractionSnapshot? snapshot, AndroidScreenNode? screen, string package, bool labels,
        AndroidNavigationGraph? graph = null, bool? openedInside = null) =>
        snapshot is null ? "The phone's screen could not be read." :
        snapshot.PackageName != package ? openedInside switch
        {
            true => "Another app's screen is in front, opened inside the app: Android lists an activity of the app below it in the " +
                "same task (observation from Android's task list). Closing that screen, with Back or its own close button, should " +
                "show the app again (inference).",
            false => "Another app is in front, and Android does not list the app below it in the same task (observation from " +
                "Android's task list); the app may be in the background, or it may have closed.",
            null => "Another app is in front of the app; the app may be in the background, or it may have closed."
        } :
        screen is not null ? $"The app is on {screen.Name}" + (labels ? $", \"{screen.Label}\"." : ".") :
        graph?.ScrolledLike(Sign(snapshot, package)) is { } like ? (labels ?
            $"The app is on \"{Label(snapshot, package)}\", which has the shape of {like.Name}, \"{like.Label}\", with its list " +
                "scrolled to items the recorder has not seen, so it is not confirmed as that screen." :
            $"The app is on a screen with the shape of {like.Name} and its list scrolled to items not seen before.") :
        labels ? $"The app is on \"{Label(snapshot, package)}\", a screen not found before." : "The app is on a screen not found before.";

    /// <summary>
    /// On a screen not found before, in the same window as <paramref name="home"/>: which container's content the trees
    /// show moved since home was first seen, in words (see <see cref="AndroidScrollMovement.Described"/>), so the tester
    /// knows what to move back, as a panel that slid. Null otherwise.
    /// </summary>
    private static string? Moved(AndroidScreenNode home, AndroidInteractionSnapshot? snapshot, AndroidScreenNode? screen, string package) =>
        snapshot is { App.Items.Nodes: { } nodes } && screen is null && snapshot.PackageName == package &&
        home.Kind == AndroidScreenKind.Screen && home.Signature.Nodes.Count > 0 && Sign(snapshot, package).SameWindow(home.Signature) ?
            AndroidScrollMovement.Described(home.Signature.Nodes, nodes) : null;

    /// <summary>
    /// When the exploration started on a dialog that is no longer in front and the phone is on a screen of the
    /// app, that screen becomes home: a dialog cannot be brought back on request, by Back or by the tester.
    /// </summary>
    private async Task<bool> TryRehomeAsync(AndroidNavigationGraph graph, List<AndroidScreenNode> stack, AndroidInteractionSnapshot? here,
        AndroidScreenNode? at, string package, Func<string, bool> marker, string tag, CancellationToken token)
    {
        if (graph.Rehomed || graph.Home.Kind != AndroidScreenKind.Dialog || here is null || here.PackageName != package ||
            ReferenceEquals(at, graph.Home))
        {
            return false;
        }
        var signature = Sign(here, package);
        if (signature.Kind != AndroidScreenKind.Screen)
        {
            return false;
        }
        var screen = at ?? (await ArriveAsync(graph, here, package, "a screen of the app after the dialog exploration started on closed", token)
            .ConfigureAwait(false)).Screen;
        if (!graph.Rehome(screen))
        {
            return false;
        }
        stack.Clear();
        stack.Add(screen);
        marker($"Recorder app exploration {tag}: {graph.Start.Name}, open when exploration started, has closed; {screen.Name} is home now.");
        return true;
    }

    private async Task<AndroidInteractionSnapshot> AskForHomeAsync(AndroidNavigationGraph graph, List<AndroidScreenNode> stack,
        AndroidScreenNode? from, string package, Func<string, CancellationToken, Task<bool>> askTester,
        Func<string, bool> marker, IProgress<string>? progress, string tag, CancellationToken token)
    {
        var home = $"\"{graph.Home.Label}\" ({graph.Home.Name})";
        var (snapshot, screen) = await LocateAsync(graph, package, token).ConfigureAwait(false);
        // Every way off the place the recorder has is tried before the tester is asked (Decision 1).
        if (await WayOffAsync(graph, stack, snapshot, screen, package, marker, progress, tag, token).ConfigureAwait(false) is { } off)
        {
            return off;
        }
        (snapshot, screen) = await LocateAsync(graph, package, token).ConfigureAwait(false);
        var seen = new List<string>();
        for (var attempt = 1; attempt <= TesterAttempts; attempt++)
        {
            // A dialog cannot be brought back on request, so while home is the dialog the exploration started on,
            // the tester is asked for a screen of the app, and that screen becomes home.
            var dialog = graph.Home.Kind == AndroidScreenKind.Dialog;
            // With another app in front, Android's task list says whether the app opened it inside its own task.
            var inside = snapshot is null || snapshot.PackageName == package || _exploreModes is not { } controls ? (bool?)null :
                (await controls.FrontTaskAsync(token).ConfigureAwait(false))?.OpenedInside(package);
            marker($"Recorder app exploration {tag}: asked the tester to return the app to " +
                (dialog ? "a screen of the app." : $"{graph.Home.Name}."));
            progress?.Report("Waiting for the tester to return the app to " + (dialog ? "a screen of the app." : $"{graph.Home.Name}."));
            var message = dialog ?
                (attempt == 1 ? $"Exploration started on {home}, a dialog, and the recorder cannot bring a dialog back. " :
                    "The app was still not on one of its screens when Continue was selected. ") +
                Where(snapshot, screen, package, labels: true, openedInside: inside) +
                " Please put the app on one of its screens; the recorder takes it as home. If the app has closed, open it from " +
                "its icon, but do not force-stop it or clear its data. Then select Continue. Select Stop exploration to end it." :
                (attempt == 1 ?
                    $"Exploration started on {home}, so that screen is home, and the recorder cannot return there safely. " :
                    $"The app was still not on {home} when Continue was selected. ") +
                Where(snapshot, screen, package, labels: true, graph, inside) +
                (Scrolled(graph, snapshot, screen, package) is { } like && ReferenceEquals(like, graph.Home) ?
                    $" Please scroll its list back to the start, so that it shows items seen before, or go to {home} in the app." :
                    Moved(graph.Home, snapshot, screen, package) is { } moved ?
                    $" Compared with {graph.Home.Name} as first seen, {moved} (observation from the trees). Please move that content " +
                        $"back to where it was, or go to {home} in the app." :
                    $" Please go to {home} in the app.") +
                " If the app has closed, open it from its icon, but do not force-stop it " +
                "or clear its data. Then select Continue. Select Stop exploration to end it.";
            if (attempt == 1 && _setupWindow is { } opened)
            {
                message = $"{opened} {message}";
            }
            _setupWindow = null;
            if (!await askTester(message, token).ConfigureAwait(false))
            {
                throw new InvestigationStop("The tester stopped the exploration.");
            }
            (snapshot, screen) = await LocateAsync(graph, package, token).ConfigureAwait(false);
            if (dialog && await TryRehomeAsync(graph, stack, snapshot, screen, package, marker, tag, token).ConfigureAwait(false))
            {
                if (from is not null && !ReferenceEquals(from, graph.Home))
                {
                    graph.Record(from, "Tester", AndroidNavigationMethod.Tester, graph.Home);
                }
                graph.TesterReturned(from);
                marker($"Recorder app exploration {tag}: {graph.Home.Name} was confirmed after the tester's return.");
                return snapshot!;
            }
            if (snapshot is not null && !ReferenceEquals(screen, graph.Home))
            {
                var where = Where(snapshot, screen, package, labels: false, graph);
                seen.Add(where);
                marker($"Recorder app exploration {tag}: after the tester's Continue, {graph.Home.Name} was not confirmed. {where}");
            }
            else if (snapshot is null)
            {
                seen.Add(Where(null, null, package, labels: false));
            }
            if (snapshot is not null && ReferenceEquals(screen, graph.Home))
            {
                if (from is not null && !ReferenceEquals(from, graph.Home))
                {
                    graph.Record(from, "Tester", AndroidNavigationMethod.Tester, graph.Home);
                }
                graph.TesterReturned(from);
                marker($"Recorder app exploration {tag}: {graph.Home.Name} was confirmed after the tester's return.");
                stack.Clear();
                stack.Add(graph.Home);
                return snapshot;
            }
        }
        throw new InvestigationStop((graph.Home.Kind == AndroidScreenKind.Dialog ? "No screen of the app was confirmed" :
            $"{graph.Home.Name} was not confirmed") + $" after {TesterAttempts} requests to the tester. " +
            (seen.Count == 0 ? "" : seen.Distinct().Count() == 1 ? $"Each time Continue was selected: {seen[0]}" :
                $"When Continue was last selected: {seen[^1]}"));
    }

    /// <summary>
    /// Takes each step of a route with TalkBack off, checking the screen on arrival. Back is never sent on home. The route
    /// holds no step known to be unusable, such as a Back that already went somewhere other than the step expects: the
    /// route planner leaves those out when it chooses the route.
    /// </summary>
    private async Task<(bool Reached, AndroidInteractionSnapshot Snapshot)> FollowAsync(AndroidNavigationGraph graph,
        List<AndroidScreenNode> stack, AndroidNavigationRoute route, IAndroidExplorerInputs modes, string package,
        Dictionary<AndroidScreenNode, int> failures, Func<string, CancellationToken, Task<bool>> askTester,
        Func<string, bool> marker, IProgress<string>? progress, string tag, Action touched, CancellationToken token)
    {
        var purpose = $"to go to {route.Target.Name}";
        progress?.Report($"Going to {route.Target.Name}.");
        marker($"Recorder app exploration {tag}: going to {route.Target.Name} in {route.Steps.Count} {(route.Steps.Count == 1 ? "step" : "steps")}.");
        touched();
        if (await modes.SetTalkBackAsync(false, Decide(AndroidExplorerRecords.FollowingRoute, AndroidExplorerRules.ModesForRoute, purpose), token)
            .ConfigureAwait(false) is { } off)
        {
            throw new InvestigationStop(off + " The exploration needs TalkBack off to move between screens.");
        }
        await _modeSettle(token).ConfigureAwait(false);
        var snapshot = await SettledAsync(token).ConfigureAwait(false);
        foreach (var step in route.Steps)
        {
            // The input this step sent, whose outcome is written once the phone is read after it.
            AndroidInputDecision? sent = null;
            var top = stack[^1];
            if (snapshot is null || await FindAsync(graph, snapshot, package, $"the check before a step of the route to {route.Target.Name}", token)
                .ConfigureAwait(false) is not { } where || !ReferenceEquals(where, AndroidNavigationGraph.Shown(top)))
            {
                return (false, await AskForHomeAsync(graph, stack, null, package, askTester, marker, progress, tag, token).ConfigureAwait(false));
            }
            if (step.Slide is { } slide)
            {
                // Onto a slide: show it in its show's area. Off a slide: the phone already shows its parent screen.
                if (!ReferenceEquals(step.Expected, slide))
                {
                    stack.RemoveAt(stack.Count - 1);
                    continue;
                }
                if (!_slideRuns.TryGetValue(slide, out var run) || await ShowSlideAsync(run, slide, token).ConfigureAwait(false) is not { } shown)
                {
                    GiveUpAfterFailures(graph, failures, route.Target, $"{slide.Name}, which it is reached from, could not be shown again");
                    return (false, snapshot);
                }
                stack.Add(slide);
                snapshot = shown;
                continue;
            }
            if (step.Method == AndroidNavigationMethod.Back)
            {
                if (ReferenceEquals(top, graph.Home))
                {
                    return (false, await AskForHomeAsync(graph, stack, top, package, askTester, marker, progress, tag, token).ConfigureAwait(false));
                }
                _lastAction = $"Back on {top.Name}";
                sent = Decide(AndroidExplorerRecords.FollowingRoute, AndroidExplorerRules.RouteBack, $"{purpose}, by Back to {step.Expected.Name}");
                if (await modes.BackAsync(sent, token).ConfigureAwait(false) is { } problem)
                {
                    throw new InvestigationStop(problem + " No further input was sent.");
                }
            }
            else
            {
                var box = step.Control is { } control ? Locate(snapshot, control) : null;
                var byModel = false;
                if (step.Control is { } sought && (box is null || !TryPoint(snapshot, box, out _)))
                {
                    // The control was seen on the screen in the state it was first read in. That state is brought back, and the
                    // model asked where the tree still does not hold it, before the control is counted as not found.
                    var again = await ControlAgainAsync(graph, top, sought, step.Action, snapshot, package, marker, progress, tag, token)
                        .ConfigureAwait(false);
                    if (again.Left || again.Snapshot is null)
                    {
                        // Bringing the content back left the screen, so the phone is placed again from where it is; nothing is counted.
                        var (here, at) = await LocateAsync(graph, package, token).ConfigureAwait(false);
                        return (false, await PlaceAsync(graph, stack, here, at, package, askTester, marker, progress, tag, token)
                            .ConfigureAwait(false));
                    }
                    snapshot = again.Snapshot;
                    (box, byModel) = (again.Box, again.ByModel);
                }
                if (step.Control is null || box is null || !TryPoint(snapshot, box, out var point))
                {
                    if (step.Control is not { } missing)
                    {
                        GiveUpAfterFailures(graph, failures, route.Target, "the control that reached it was not found again");
                        return (false, snapshot);
                    }
                    // A control not found again is counted on its screen, for every route that takes it, not for one target.
                    var times = graph.NotFound(top, missing);
                    marker($"Recorder app exploration {tag}: {step.Action} on {top.Name} was not found again " +
                        $"({times} of {AndroidNavigationGraph.LostAfter}).");
                    if (stack.IndexOf(step.Expected) is var below and >= 0 && below < stack.Count - 1)
                    {
                        // A way back down that is not found again leaves no known way off the screen; the routes stop
                        // using it, and the tester is asked to return to home, from where the screens left are reached.
                        return times < AndroidNavigationGraph.LostAfter ? (false, snapshot) :
                            (false, await AskForHomeAsync(graph, stack, top, package, askTester, marker, progress, tag, token)
                                .ConfigureAwait(false));
                    }
                    if (times >= AndroidNavigationGraph.LostAfter)
                    {
                        graph.GiveUpThrough(top, missing,
                            $"the control on {top.Name} that leads to it was not found again {AndroidNavigationGraph.LostAfter} times");
                    }
                    return (false, snapshot);
                }
                if (DrawnTapProblemRead(snapshot, point) is { } drawn)
                {
                    // Where the control was found now is drawn content, so the tap would act on that, not the control: every
                    // route through it stops, as for a control not found again, and nothing is sent.
                    marker($"Recorder app exploration {tag}: {step.Action} on {top.Name} was not tapped: {drawn}.");
                    graph.GiveUpThrough(top, step.Control, $"the control on {top.Name} that leads to it was not tapped: {drawn}");
                    return (false, snapshot);
                }
                if (step.Action != OutsideTapAction && ArrivalOf(top) is { } reading &&
                    AndroidProposalInputPlan.CoveredBy(reading, box) is { } covered)
                {
                    // The model's reading shows a layer over the control where it was found now, so a tap would reach that
                    // layer, not the control (Rule A, part A2): every route through it stops, and nothing is sent. The tap
                    // outside a panel is exempt, as its target is the backdrop or the place beside the panel by design.
                    marker($"Recorder app exploration {tag}: {step.Action} on {top.Name} was not tapped: {covered}.");
                    graph.GiveUpThrough(top, step.Control, $"the control on {top.Name} that leads to it was not tapped: {covered}");
                    return (false, snapshot);
                }
                _lastAction = byModel ? $"the route tap on {top.Name} where the model located the control" : $"the route tap on {top.Name}";
                sent = new AndroidInputDecision(AndroidExplorerRecords.FollowingRoute, $"{purpose}, by {step.Action} on {top.Name}",
                    AndroidExplorerRules.RouteStep, new AndroidPlannedTarget(step.Control.Label, box,
                        byModel ? "a saved route control, located now by the model where the tree did not hold it" : BySavedControl));
                var reply = await SendAsync(snapshot, point, AndroidInvestigationInput.Tap, sent, token).ConfigureAwait(false);
                if (reply.Status != "dispatched" || reply.Started <= 0)
                {
                    throw new InvestigationStop(InputProblem(reply.Status) + " The exploration could not move to the next screen.");
                }
                await _settle(token).ConfigureAwait(false);
            }
            snapshot = await SettledAsync(token).ConfigureAwait(false);
            var arrived = snapshot is null ? null :
                step.Method == AndroidNavigationMethod.Back && top.Kind == AndroidScreenKind.Dialog &&
                !snapshot.Tree.Windows.Any(entry => entry.Window.Id == top.LastWindow) ?
                    (await ArriveAfterDialogAsync(graph, top, step.Expected, snapshot, package, marker, tag, token).ConfigureAwait(false)).Screen :
                    (await ArriveAsync(graph, snapshot, package, $"{step.Method} on {top.Name}, a step of the route to {route.Target.Name}", token)
                        .ConfigureAwait(false)).Screen;
            if (arrived is not null && !ReferenceEquals(arrived, step.Expected) &&
                ReferenceEquals(arrived, AndroidNavigationGraph.Shown(step.Expected)))
            {
                // Back to a slide arrives on its parent screen, which the slide is shown on.
                arrived = step.Expected;
            }
            if (arrived is not null)
            {
                graph.Record(top, step.Action, step.Method, arrived, expected: step.Expected, control: step.Control);
            }
            if (sent is not null)
            {
                Judged(sent, arrived is null ? "the screen after it could not be read" :
                    ReferenceEquals(arrived, step.Expected) ? $"reached {arrived.Name}, as the step expects" :
                    $"went to {arrived.Name}, not {step.Expected.Name}");
            }
            if (arrived is not null && ReferenceEquals(arrived, step.Expected))
            {
                // A step to a screen below goes back down the stack to it, as Back and a tap on the tab selected before do,
                // and a known tap to a screen further down, such as a close button to the app's first screen; any other
                // step, a Back that opens a screen among them, goes forward.
                if (stack.IndexOf(arrived) is var below and >= 0 && below < stack.Count - 1)
                {
                    stack.RemoveRange(below + 1, stack.Count - below - 1);
                }
                else
                {
                    stack.Add(arrived);
                }
                continue;
            }
            marker($"Recorder app exploration {tag}: {step.Method} on {top.Name} went to " +
                $"{arrived?.Name ?? "a screen that could not be read"}, not {step.Expected.Name}.");
            if (step.Method != AndroidNavigationMethod.Back)
            {
                GiveUpAfterFailures(graph, failures, route.Target, "the route to it went elsewhere");
            }
            if (arrived?.Kind == AndroidScreenKind.OutsideApp)
            {
                var reopened = await LeaveOtherAppAsync(modes, package, snapshot!, token).ConfigureAwait(false);
                if (reopened.Problem is null)
                {
                    var (back, screen) = await LocateAsync(graph, package, token).ConfigureAwait(false);
                    if (screen is not null)
                    {
                        graph.Record(arrived, reopened.ByBack ? "Back" : "Launcher entry",
                            reopened.ByBack ? AndroidNavigationMethod.Back : AndroidNavigationMethod.Launcher, screen,
                            expected: reopened.ByBack ? top : null);
                    }
                    return (false, await PlaceAsync(graph, stack, back, screen, package, askTester, marker, progress, tag, token)
                        .ConfigureAwait(false));
                }
                marker($"Recorder app exploration {tag}: the app was not returned to from the other app. {reopened.Problem}");
                // Back may have been sent before the return stopped, so where the phone is now is read again.
                (snapshot, arrived) = await LocateAsync(graph, package, token).ConfigureAwait(false);
            }
            return (false, await PlaceAsync(graph, stack, snapshot, arrived, package, askTester, marker, progress, tag, token)
                .ConfigureAwait(false));
        }
        return (true, snapshot!);
    }

    private static void GiveUpAfterFailures(AndroidNavigationGraph graph, Dictionary<AndroidScreenNode, int> failures,
        AndroidScreenNode target, string reason)
    {
        failures[target] = failures.GetValueOrDefault(target) + 1;
        if (failures[target] >= RouteFailureLimit)
        {
            graph.GiveUp(target, $"{reason} {RouteFailureLimit} times");
        }
    }

    /// <summary>
    /// Where to tap a control again: its one Android node on the screen, by its class, view id, text and description, and
    /// by the words below it when those are not enough (see <see cref="AndroidNavigationControl.NodeIn"/>), else the
    /// recorded box when the control had no node. Two matching nodes are not guessed between.
    /// </summary>
    internal static AndroidNodeBounds? Locate(AndroidInteractionSnapshot snapshot, AndroidNavigationControl control) =>
        !control.HasNode ? control.Box :
        control.NodeIn(snapshot.App.Items?.Nodes ?? []) is { } node ?
            AndroidInteractionInventory.Intersection(node.Bounds, snapshot.App.Window.Bounds) : null;

    /// <summary>
    /// The control a tap was sent to, to be found again (see <see cref="Locate"/>): by the node it was matched to, or,
    /// when that node does not respond to a touch and cannot be told apart from others in the tree it was matched in, as
    /// a bare button inside a clickable area in a dialog with other bare buttons, by its nearest ancestor that responds
    /// to a touch, holds it and can be told apart, as by the words below it. Android gives a tap on a node that does not
    /// respond to a touch to that ancestor, so it is the control the tap reached. The node as matched otherwise.
    /// </summary>
    internal static AndroidNavigationControl ControlOf(AndroidInvestigationCandidate candidate, AndroidLiveTreeItems items,
        AndroidNodeBounds box)
    {
        var node = candidate.Item.NodeIndex is { } index ? items.Nodes.FirstOrDefault(entry => entry.Index == index) : null;
        var label = candidate.VisionLabel ?? candidate.Item.Label;
        var control = ControlOf(label, box, node, items.Nodes);
        if (node is null || Touchable(node) || control.NodeIn(items.Nodes) is not null)
        {
            return control;
        }
        // The control a tap on the node reaches, by the one rule for which node is the control (AndroidControlIdentity).
        if (AndroidControlIdentity.Touched(node, items.Nodes) is not { } parent)
        {
            return control;
        }
        var lifted = ControlOf(label, box, parent, items.Nodes);
        return AndroidInteractionInventory.Contains(parent.Bounds, node.Bounds) && lifted.NodeIn(items.Nodes)?.Index == parent.Index ?
            lifted : control;
    }

    private static bool Touchable(AndroidTreeNode node) => AndroidControlIdentity.Touchable(node);

    private static AndroidNavigationControl ControlOf(string label, AndroidNodeBounds box, AndroidTreeNode? node,
        IReadOnlyList<AndroidTreeNode> nodes) => new(label, box)
    {
        ClassName = node?.ClassName,
        ViewId = node?.ViewId,
        Text = node?.Text,
        Description = node?.ContentDescription,
        Words = node is null ? null : AndroidNavigationControl.WordsBelow(node, nodes)
    };

    private static AndroidNavigationControl ControlOf(Finding target, AndroidLiveTreeItems items, AndroidNodeBounds box) =>
        ControlOf(target.Candidate, items, box);

    /// <summary>
    /// Matches the model's proposals from the first visit to the screen again, as <see cref="AndroidProposalTreeMatching.KeepPlaces"/>
    /// does. When some that matched one node then are now only on items Android reports as not visible, as on a slide
    /// or page of moving content not shown now, waits with no input for up to 30 seconds of phone time for a tree of the
    /// same window in which they are shown again and have stopped moving, at the same place in two reads in a row, and
    /// starts from that tree, so they are tested where the model saw them, not where a read caught them sliding in.
    /// The match's summary says what was waited for and whether it was shown and stopped.
    /// </summary>
    internal async Task<(AndroidInteractionSnapshot Current, AndroidProposalTreeReport? Tree)> RematchShownAsync(
        AndroidInteractionSnapshot current, AndroidProposalTreeReport? earlier, IReadOnlyList<AndroidVisionProposal> proposals,
        Func<AndroidInteractionSnapshot, IReadOnlyList<AndroidVisionProposal>, CancellationToken, Task<AndroidProposalTreeReport?>> rematch,
        IProgress<string>? progress, CancellationToken token)
    {
        async Task<AndroidProposalTreeReport?> Match(AndroidInteractionSnapshot snapshot) =>
            await rematch(snapshot, proposals, token).ConfigureAwait(false) is { } found ?
                AndroidProposalTreeMatching.KeepPlaces(earlier, found, snapshot) : null;
        var tree = await Match(current).ConfigureAwait(false);
        var missing = tree is null ? 0 : AndroidProposalTreeMatching.NotShown(earlier, tree, current).Count;
        if (tree is null || missing == 0)
        {
            return (current, tree);
        }
        var seconds = AndroidSlideShow.EndWaitSeconds;
        var what = missing == 1 ? "1 item the model found" : $"{missing} items the model found";
        progress?.Report($"Waiting up to {seconds:0} seconds for {what} to be shown again. Leave the phone untouched.");
        var waiting = AndroidProposalTreeMatching.NotShown(earlier, tree, current);
        var from = current.Frame?.PhoneNanoseconds ?? 0;
        var waited = 0d;
        // An item shown again may still be sliding in: it counts as shown once it is at the same place in two tree reads
        // in a row, so the proposals are matched where it stops, not where a read caught it moving.
        IReadOnlyList<string?> places = waiting.Select(_ => (string?)null).ToArray();
        (int Settled, int Shown) best = (0, 0);
        var rounds = (int)Math.Ceiling(seconds / 0.25) + 4;
        for (var round = 0; round < rounds && best.Settled < missing; round++)
        {
            await _watchWait(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (Capture() is not { } next || next.App.Window.Id != current.App.Window.Id || next.PackageName != current.PackageName)
            {
                break;
            }
            var now = next.Frame?.PhoneNanoseconds ?? 0;
            waited = from > 0 && now > from ? (now - from) / 1e9 : waited;
            // A read of the same tree as the round before is a second read at the same place: Android reported no change.
            var at = AndroidProposalTreeMatching.ShownPlaces(earlier, waiting, next);
            (int Settled, int Shown) score = (at.Where((place, index) => place is not null && place == places[index]).Count(),
                at.Count(place => place is not null));
            places = at;
            if ((score.Settled > best.Settled || score.Settled == best.Settled && score.Shown > best.Shown) &&
                await Match(next).ConfigureAwait(false) is { } again)
            {
                (current, tree, best) = (next, again, score);
            }
            if (from > 0 && now - from >= (long)(seconds * 1e9))
            {
                break;
            }
        }
        var those = missing == 1 ? "it" : "them";
        var left = missing - best.Shown;
        var moving = best.Shown - best.Settled;
        var note = $" {(missing == 1 ? "1 proposal" : $"{missing} proposals")} matched on the first visit {(missing == 1 ? "was" : "were")} " +
            "then only on items Android reported as not visible on screen, as on a slide or page of moving content not shown " +
            "then (observation from the tree). " + (best.Settled == missing ?
                $"The recorder waited {AndroidWindowAppearance.Seconds(waited)}, with no input, for {those} to be shown and to stop " +
                    "moving, and matched the screen again then." :
                $"The recorder waited {AndroidWindowAppearance.Seconds(waited)} with no input" +
                    (left > 0 ? $"; {(left == missing ? those : $"{left} of {those}")} {(left == 1 ? "was" : "were")} not shown again" : "") +
                    (moving > 0 ? $"; {(moving == missing ? those : $"{moving} of {those}")} {(moving == 1 ? "was" : "were")} shown but " +
                        "still moving in every tree read, so the screen was matched again while " +
                        (moving == 1 ? "it was" : "they were") + " moving" : "") +
                    (left > 0 ? $", so {(left == 1 ? "it is" : "they are")} listed without a match" : "") + ".");
        return (current, tree with { Summary = tree.Summary + note });
    }

    /// <summary>Waits for a screen to settle and reads it until two reads agree on the screen's signature.</summary>
    private async Task<AndroidInteractionSnapshot?> SettledAsync(CancellationToken token)
    {
        await _modeSettle(token).ConfigureAwait(false);
        AndroidInteractionSnapshot? last = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var first = Capture();
            await _motionSettle(token).ConfigureAwait(false);
            last = Capture();
            if (first is not null && last is not null && first.App.Window.Id == last.App.Window.Id &&
                first.PackageName == last.PackageName && Sign(first, first.PackageName).Key == Sign(last, last.PackageName).Key)
            {
                return last;
            }
        }
        return last;
    }

    /// <summary>
    /// The screen below a dialog: the one it appeared over, else the one below it in the stack, else the one it was
    /// first reached from.
    /// </summary>
    private static AndroidScreenNode? Below(List<AndroidScreenNode> stack, AndroidScreenNode dialog) =>
        dialog.AppearedOver ?? (stack.IndexOf(dialog) is var at and > 0 ? stack[at - 1] : null) ?? dialog.FoundBy?.From;

    internal static AndroidScreenSignature Sign(AndroidInteractionSnapshot snapshot, string package) =>
        snapshot.PackageName == package ? AndroidScreenSignature.Of(snapshot.App, package, snapshot.Tree.Windows) :
            AndroidScreenSignature.Outside(snapshot.PackageName);

    private static string Label(AndroidInteractionSnapshot snapshot, string package) =>
        snapshot.PackageName == package ? AndroidScreenSignature.LabelOf(snapshot.App) : snapshot.PackageName;

    /// <summary>The navigation host for one investigation of one screen.</summary>
    private sealed class Navigator(AndroidInteractionExploration owner, AndroidNavigationGraph graph, List<AndroidScreenNode> stack,
        AndroidScreenNode screen, string package, string tag, Func<string, bool> marker) : IAndroidNavigationHost
    {
        public AndroidNavigationGraph Graph => graph;
        public bool ResumesLater { get; private set; }
        public string? Closed { get; private set; }

        /// <summary>The screen a closed dialog left the phone on, for the exploration to place itself from.</summary>
        public AndroidScreenNode? ClosedOnto { get; private set; }

        /// <summary>
        /// A return the investigation has not confirmed yet: the screen it was sent from, how, the action's name for the
        /// graph, and for a tap on a tab, the tab tapped.
        /// </summary>
        public (AndroidScreenNode From, AndroidNavigationMethod Method, string Action, AndroidNavigationControl? Control)? Unconfirmed
        {
            get; private set;
        }

        public (AndroidTouchOutcome Outcome, string Reason)? Arrival { get; private set; }

        public string? BackSentOn => Unconfirmed is { Method: AndroidNavigationMethod.Back } sent ? sent.From.Name : null;

        public (int Id, int DisplayId)? BackWindow { get; private set; }

        /// <summary>
        /// Where Back on the place the last tap opened was right to go when it was not the screen under test: the screen
        /// that screen, an overlay, is over, once the overlay closed as the tap opened the place. Null otherwise.
        /// </summary>
        public AndroidScreenNode? ExpectedBack { get; private set; }

        public void Stayed(AndroidNavigationControl control) =>
            graph.Record(screen, control.Label, AndroidNavigationMethod.Touch, screen, control: control);

        // The record of the last return that found the tap staying on the screen under test, for when the check after it
        // finds otherwise.
        private AndroidNavigationEdge? staying;

        public async Task<AndroidReopenResult> ArrivedAgainAsync(IAndroidExplorerInputs modes, AndroidInteractionSnapshot before,
            AndroidNavigationControl control, CancellationToken token)
        {
            if (staying is { } kept)
            {
                graph.Withdraw(kept);
                staying = null;
            }
            return await ReturnAsync(modes, before, control, token).ConfigureAwait(false);
        }

        public async Task<AndroidReopenResult> ReturnAsync(IAndroidExplorerInputs modes, AndroidInteractionSnapshot before,
            AndroidNavigationControl control, CancellationToken token)
        {
            Arrival = null;
            staying = null;
            backStates.Clear();
            backTree = null;
            tabTap = null;
            tabTried = false;
            var after = await owner.SettledAsync(token).ConfigureAwait(false);
            if (after is null)
            {
                return new("The screen it opened could not be read, so the recorder did not return.", "");
            }
            var dialogGone = screen.Kind == AndroidScreenKind.Dialog &&
                !after.Tree.Windows.Any(entry => entry.Window.Id == before.App.Window.Id);
            // The same window with other content: a panel over the screen, another tab beside it, or a screen of its own.
            var inWindow = after.PackageName == package && after.App.Window.Id == before.App.Window.Id &&
                after.App.Window.DisplayId == before.App.Window.DisplayId;
            // The events since the tap say whether the app reported a window state change in its own window.
            var arrival = inWindow ? AndroidInWindow.Classify(before, after, control,
                AndroidInWindow.StateChange(before, owner._signals.After(before.Cursor).Events.OfType<AndroidAccessibilityEvent>())) : null;
            var reason = $"a tap on {screen.Name}";
            var (to, found) = dialogGone ? await owner.ArriveAfterDialogAsync(graph, screen, Below(stack, screen), after, package, marker, tag, token)
                .ConfigureAwait(false) : await owner.ArriveAsync(graph, after, package, reason, token,
                arrival, screen).ConfigureAwait(false);
            // Once the host waited for the place to load or move into place, what follows uses it as it is now.
            after = owner.Loaded(after);
            if (ReferenceEquals(to, AndroidNavigationGraph.Shown(screen)))
            {
                // On a slide, the screen it is shown on is the slide still.
                to = screen;
            }
            // With the host, its relation stands, none included: the model's judgement of a screen of its own is not undone
            // by falling back to the trees' panel.
            if (found && inWindow && (owner._places is { } places ? places.Relation(arrival, after) : arrival) is { } related)
            {
                graph.InWindow(to, screen, related);
            }
            else if (found && !inWindow && !dialogGone && after.PackageName == package && to.Kind == AndroidScreenKind.Screen &&
                owner._places?.NewWindow(screen) is var (overlay, over))
            {
                // A window of the app's own that the model judged an overlay, as a full-screen sign-in prompt with a close
                // control of its own, is an overlay over the screen it opened over, not a screen of its own.
                graph.InWindow(to, over, overlay);
                to.OwnWindow = to.Relation == AndroidScreenRelation.Overlay;
            }
            else if (found && dialogGone && after.PackageName == package && to.Kind == AndroidScreenKind.Screen &&
                owner._places?.NewWindow(Below(stack, screen) ?? screen) is var (overDialog, beneath))
            {
                // The same for a window that came as a dialog's item closed the dialog.
                graph.InWindow(to, beneath, overDialog);
                to.OwnWindow = to.Relation == AndroidScreenRelation.Overlay;
            }
            // A picker, in a window of its own or as a panel in the app's window taken as an overlay, is kept as an overlay
            // of the screen it opened over and cancelled without choosing a value; it is not explored (stage 3a, change 9).
            // Only a place found now is asked about; one found before is a picker when it was taken as one then.
            (string Words, string Evidence)? picker = null;
            if (!dialogGone && after.PackageName == package && to.Kind != AndroidScreenKind.OutsideApp && to.StateOf is null &&
                !ReferenceEquals(to, screen) && !ReferenceEquals(to, graph.Home) && (!inWindow || to.Relation == AndroidScreenRelation.Overlay))
            {
                picker = to.Picker is { } known ? (known, $"it was taken as {known} when it first opened") : found ?
                    await owner.PickerAsync(screen, control, after, inWindow ? before : null, inWindow ? to.Panel : null, marker, tag, token)
                        .ConfigureAwait(false) : null;
                if (found && picker is { } taken)
                {
                    graph.Picker(to, screen, taken.Words, taken.Evidence, inWindow ? arrival ?? new AndroidInWindowArrival(
                        AndroidScreenRelation.Overlay, []) : null);
                    owner._places?.Picker(to, screen, taken.Evidence);
                }
            }
            var edge = graph.Record(screen, control.Label, AndroidNavigationMethod.Touch, to, control: control);
            marker($"Recorder app exploration {tag}: a tap on {screen.Name} led to {to.Name}" + (found ? ", found now." : "."));
            if (picker is { } open)
            {
                if (owner._places is null && to.Given is null)
                {
                    // Without the placement host, nothing else names it; with it, the host names it at the return check.
                    await owner.UnderstandAsync(graph, to, after, null, marker, null, tag, token).ConfigureAwait(false);
                }
                var cancelled = await owner.CancelPickerAsync(modes, after, inWindow ? before : null, inWindow ? to.Panel : null, open, marker,
                    tag, token).ConfigureAwait(false);
                if (cancelled.Problem is null)
                {
                    Unconfirmed = (to, AndroidNavigationMethod.Back, "Back", null);
                    // The picker is cancelled by whatever closes it, not always Back in its window, so no window is kept.
                    BackWindow = null;
                }
                return cancelled;
            }
            if ((inWindow || screen.Relation == AndroidScreenRelation.Slide) && ReferenceEquals(to, screen))
            {
                staying = edge;
                return new(null, $"Its content changed in the same window, but the tree matched {screen.Name} again by its " +
                    "signature, so no return input was needed.")
                {
                    Way = "sent no return input",
                    Then = "No return input was needed",
                    Same = true
                };
            }
            if (!ReferenceEquals(to, screen))
            {
                // What the tap did, as found now: an overlay's tap that put the phone on the screen the overlay is over closed
                // the overlay; any other place found is one the tap opened, even when the tap also closed the panel it was on.
                Arrival = screen is { Relation: AndroidScreenRelation.Overlay, Parent: { } under } && ReferenceEquals(to, under) ?
                    (AndroidTouchOutcome.ClosedPanel, $"the tap closed {screen.Name}: the placement then took the phone to be on " +
                        $"{to.Name}, which {screen.Name} is over (inference from the placement)") :
                    (AndroidTouchOutcome.LeftScreen, $"the tap opened {to.Name}" + (to.Kind == AndroidScreenKind.OutsideApp ? "" :
                        $", as the placement took the phone to be there (inference from the placement)"));
            }
            if (arrival is { Relation: AndroidScreenRelation.Tab, ReturnControl: { } tab } && !ReferenceEquals(to, screen))
            {
                // Back on a tab leaves the screen the tabs are on; a person taps the tab that was selected instead. This
                // tap's own trees say which that was, so it holds for a tab found before, as one tab reached from another,
                // and for a tab on the way here, such as the first tab, which Back cannot return from.
                if (Locate(after, tab) is not { } box || !TryPoint(after, box, out var point))
                {
                    return new($"It showed another tab, {to.Name}, and the tab selected before, \"{tab.Label}\", was not found " +
                        "again, so the recorder did not return.", "");
                }
                var reply = await owner.SendAsync(after, point, AndroidInvestigationInput.Tap, new AndroidInputDecision(
                    AndroidExplorerRecords.Returning, $"to return from {to.Name} to {screen.Name}", AndroidExplorerRules.TabTappedBack,
                    new AndroidPlannedTarget(tab.Label, box, "the tab the tree showed selected before the tap")), token).ConfigureAwait(false);
                if (reply.Status != "dispatched" || reply.Started <= 0)
                {
                    return new(InputProblem(reply.Status), "");
                }
                await owner._settle(token).ConfigureAwait(false);
                Unconfirmed = (to, AndroidNavigationMethod.Touch, tab.Label, tab);
                return new(null, "Android accepted the tap.")
                {
                    Way = $"tapped \"{tab.Label}\", the tab selected before",
                    Then = $"\"{tab.Label}\", the tab selected before, was then tapped"
                };
            }
            if (to.Kind == AndroidScreenKind.OutsideApp)
            {
                // Back when the app opened the other app's screen inside its own task, else the launcher entry.
                var reopened = await owner.LeaveOtherAppAsync(modes, package, after, token).ConfigureAwait(false);
                if (reopened.Problem is null)
                {
                    Unconfirmed = reopened.ByBack ? (to, AndroidNavigationMethod.Back, "Back", null) :
                        (to, AndroidNavigationMethod.Launcher, "Launcher entry", null);
                }
                return reopened;
            }
            if (ReferenceEquals(screen, graph.Home) && graph.Rehome(to))
            {
                // The dialog the exploration started on closed onto a screen; Back there could end the app, and
                // nothing can bring the dialog back, so that screen is home now.
                stack.Clear();
                stack.Add(to);
                ResumesLater = true;
                Closed = "the dialog that was open when exploration started";
                ClosedOnto = to;
                marker($"Recorder app exploration {tag}: {screen.Name}, open when exploration started, closed onto {to.Name}, " +
                    "which is home now.");
                return new($"It closed {screen.Name}, the dialog open when exploration started, onto {to.Name}. A dialog cannot " +
                    $"be brought back on request, so {to.Name} was taken as home and Back was not sent there.", "");
            }
            if (dialogGone && screen.Appeared is not null && screen.FoundBy is null)
            {
                // A dialog that appeared by itself has closed: Android no longer lists its window. Nothing brings it back,
                // so Back has nothing to return to, and on the screen below it, Back can end the app.
                stack.Remove(screen);
                ResumesLater = true;
                Closed = "the dialog that appeared without input";
                ClosedOnto = to;
                graph.Closed(screen, to, Sign(after, package));
                marker($"Recorder app exploration {tag}: {screen.Name}, which appeared without input, closed onto {to.Name}; " +
                    "Back was not sent.");
                return new($"It closed {screen.Name}, which appeared without input, onto {to.Name}. A dialog cannot be brought " +
                    "back on request, so Back was not sent there.", "");
            }
            var below = stack.IndexOf(to);
            if (ReferenceEquals(to, graph.Home) || below >= 0 && below < stack.Count - 1)
            {
                // Back from a screen on the way here would go further back, or end the app on home.
                ResumesLater = true;
                return new($"It went to {to.Name}, a screen on the way to {screen.Name}, and Back cannot return from there.", "");
            }
            if (await modes.BackAsync(Decide(AndroidExplorerRecords.Returning, AndroidExplorerRules.ReturnByBack,
                $"to return from {to.Name} to {screen.Name}"), token).ConfigureAwait(false) is { } problem)
            {
                return new(problem, "");
            }
            Unconfirmed = (to, AndroidNavigationMethod.Back, "Back", null);
            BackWindow = (after.App.Window.Id, after.App.Window.DisplayId);
            backStates.Clear();
            backStates.Add(owner._places?.Facts(after) ?? "");
            backTree = after;
            return new(null, "Android accepted the Back key.")
            {
                Way = "sent Back on the screen the tap opened",
                Then = "Back was then sent on the screen the tap opened",
                ByBack = true
            };
        }

        public bool Places => owner._places?.PlaceOf(AndroidNavigationGraph.Shown(screen)) is not null;

        public bool SharesWindowBelow => screen.Relation == AndroidScreenRelation.Overlay;

        public async Task<string?> ReturnedAsync(AndroidInteractionSnapshot start, AndroidInteractionSnapshot current, CancellationToken token)
        {
            var shown = AndroidNavigationGraph.Shown(screen);
            var at = await owner.FindAsync(graph, current, package, $"the check that the return reached {shown.Name}", token).ConfigureAwait(false);
            lastCheck = (current, at);
            if (!ReferenceEquals(at, shown))
            {
                return ClosedUnder(at) ?? $"the placement took the phone to be on {at?.Name ?? "no known screen"}, not {shown.Name}: " +
                    (owner._places?.LastReason ?? "no placement was made");
            }
            return owner._places!.SameTabs(start, current) is { } other ?
                $"the phone was on {shown.Name}, but with {other} selected, not the tab selected when testing began" : null;
        }

        public async Task<string?> ClosedUnderAsync(AndroidInteractionSnapshot current, CancellationToken token)
        {
            if (Unconfirmed is not { Method: AndroidNavigationMethod.Back } || screen is not { Relation: AndroidScreenRelation.Overlay })
            {
                return null;
            }
            var at = await owner.FindAsync(graph, current, package, $"the check where Back on {Unconfirmed.Value.From.Name} left the phone",
                token).ConfigureAwait(false);
            return ClosedUnder(at);
        }

        /// <summary>
        /// When Back on the place a tap opened put the phone on the screen the overlay under test is over, and that screen is
        /// on the way here: the overlay closed as the tap opened the place. The remaining taps wait for a later visit, and
        /// the Back is recorded as going where it should. Null otherwise.
        /// </summary>
        private string? ClosedUnder(AndroidScreenNode? at)
        {
            if (Unconfirmed is not { Method: AndroidNavigationMethod.Back } sent ||
                screen is not { Relation: AndroidScreenRelation.Overlay, Parent: { } under } || !ReferenceEquals(at, under) ||
                stack.IndexOf(under) is var below && (below < 0 || below >= stack.IndexOf(screen)))
            {
                return null;
            }
            ResumesLater = true;
            ExpectedBack = under;
            return $"Back on {sent.From.Name} returned to {under.Name}, which {screen.Name} is over: {screen.Name} closed when the tap " +
                $"opened {sent.From.Name}, as a panel such as a navigation drawer does once an item is chosen (inference from the " +
                $"placement), so {screen.Name} is opened again by its route";
        }

        // The state facts of the trees each Back of the return not yet confirmed was sent on, in order, by the placement's
        // tree channel; and the last check of where a return left the phone, so the same tree is not placed twice.
        private readonly List<string> backStates = [];
        private (AndroidInteractionSnapshot Tree, AndroidScreenNode? At)? lastCheck;

        // The tree the last Back of the return not yet confirmed was sent on, for the tab it showed selected (L14); the tab
        // tapped back after that Back, with what to take up again should the tap not put the tab back; and whether a tab
        // was tapped back in this return, so it is tried once.
        private AndroidInteractionSnapshot? backTree;
        private TabTap? tabTap;
        private bool tabTried;

        private sealed record TabTap(
            (AndroidScreenNode From, AndroidNavigationMethod Method, string Action, AndroidNavigationControl? Control) Back,
            AndroidInteractionSnapshot SentOn, AndroidNavigationControl Tab, AndroidScreenNode At, AndroidNavigationEdge Stayed,
            string[] States, (int Id, int DisplayId)? Window);

        /// <summary>
        /// Whether the tab tapped back after Back left the selection still moved, with the phone still on the place Back was
        /// sent on. Then the tap is recorded as staying there, the Back is taken up again as the return not yet confirmed,
        /// and the change is treated as any other state Back only changed (J11).
        /// </summary>
        private async Task<bool> TabStillMovedAsync(TabTap tried, AndroidInteractionSnapshot current, AndroidExplorerPlaces places,
            CancellationToken token)
        {
            tabTap = null;
            var at = await owner.FindAsync(graph, current, package, $"the check where the tap on \"{tried.Tab.Label}\" left the phone",
                token).ConfigureAwait(false);
            lastCheck = (current, at);
            if (at is null || !ReferenceEquals(places.PlaceOf(at), places.PlaceOf(tried.At)) || AndroidInWindow.TabLeft(tried.SentOn, current) is null)
            {
                return false;
            }
            graph.Record(tried.At, tried.Tab.Label, AndroidNavigationMethod.Touch, at, control: tried.Tab);
            graph.Withdraw(tried.Stayed);
            Unconfirmed = tried.Back;
            BackWindow = tried.Window;
            backStates.Clear();
            backStates.AddRange(tried.States);
            backTree = current;
            marker($"Recorder app exploration {tag}: the tap on \"{tried.Tab.Label}\" left the tab selected under {tried.Back.From.Name} " +
                "still moved (observation from the trees), so the change is treated as any other state Back only changed.");
            return true;
        }

        public async Task<AndroidReopenResult?> BackAgainAsync(IAndroidExplorerInputs modes, AndroidInteractionSnapshot current,
            CancellationToken token)
        {
            if (tabTap is { } tried && Unconfirmed is { Method: AndroidNavigationMethod.Touch } && owner._places is { } known &&
                !await TabStillMovedAsync(tried, current, known, token).ConfigureAwait(false))
            {
                // The tab tap put the tab back, or left the place: Back is not sent again for the change.
                return null;
            }
            if (Unconfirmed is not { Method: AndroidNavigationMethod.Back } sent || backStates.Count == 0 || owner._places is not { } places)
            {
                return null;
            }
            var at = lastCheck is { } check && ReferenceEquals(check.Tree, current) ? check.At :
                await owner.FindAsync(graph, current, package, $"the check where Back on {sent.From.Name} left the phone", token)
                    .ConfigureAwait(false);
            var on = at is null ? null : places.PlaceOf(at);
            var from = places.PlaceOf(sent.From);
            if (at is null || !(on is not null && ReferenceEquals(on, from) || ReferenceEquals(at, sent.From)))
            {
                // The phone is elsewhere: Back left the place it was sent on, so the return is judged as it is.
                return null;
            }
            if (backTree is { } sentOn && !tabTried && AndroidInWindow.TabLeft(sentOn, current) is { } tab &&
                await TabBackAsync(sent, at, tab, current, token).ConfigureAwait(false) is { } tapped)
            {
                // Back moved the selected tab (J4, conflict 5): a tab change is undone by tapping the tab selected before,
                // not by Back, which moved it and may move it further or only toggle it back by chance.
                return tapped;
            }
            var state = places.Facts(current);
            var was = backStates[^1];
            if (backStates.Contains(state))
            {
                // A Back that leaves the place and its state as a Back of this return already found them changed nothing new.
                marker($"Recorder app exploration {tag}: Back on {sent.From.Name} left the phone there in a state a Back of this " +
                    $"return was already sent in ({StateWords(state)}), so Back was not sent again.");
                return null;
            }
            if (await modes.BackAsync(Decide(AndroidExplorerRecords.Returning, AndroidExplorerRules.BackAgain,
                $"to return from {sent.From.Name} to {screen.Name}, as Back there changed only its state"), token).ConfigureAwait(false) is { } problem)
            {
                return new(problem, "");
            }
            backStates.Add(state);
            backTree = current;
            BackWindow = (current.App.Window.Id, current.App.Window.DisplayId);
            var why = $"the Back before it left the phone on {sent.From.Name}, with only its state changed, from {StateWords(was)} to " +
                $"{StateWords(state)} (observation from the placement), so that Back closed something inside the place, not the place";
            marker($"Recorder app exploration {tag}: Back sent again on {sent.From.Name}, as {why}.");
            return new(null, "Android accepted the Back key.")
            {
                Way = $"sent Back again on {sent.From.Name}, as {why}",
                Then = $"Back was then sent again on {sent.From.Name}, as {why}",
                ByBack = true
            };
        }

        /// <summary>
        /// After Back on the place a tap opened left the phone on it with the selected tab moved, taps the tab selected
        /// before, so the place is left as testing found it, and Back is not sent again for the change (L14). The Back is
        /// recorded at once as staying on the place, as observed, and the tab tap becomes the return not yet confirmed, so
        /// the check that follows records where the tap went, the screen under test included when the tap also closed the
        /// panel. Only a tab a person can see and tap is tapped: one found once in the tree, enabled, inside the app's window
        /// and under no other window, outside the panel Back was sent on, not drawn under the item on top at its middle, not
        /// on a drawing surface, with a control there that declares a touch, and with no tap restriction there (H9). For any
        /// other, nothing is sent and null is returned, and the state change is treated as any other state Back only
        /// changed (J11).
        /// </summary>
        private async Task<AndroidReopenResult?> TabBackAsync(
            (AndroidScreenNode From, AndroidNavigationMethod Method, string Action, AndroidNavigationControl? Control) sent,
            AndroidScreenNode at, AndroidNavigationControl tab, AndroidInteractionSnapshot current, CancellationToken token)
        {
            var changed = $"Back on {sent.From.Name} left the phone there with the tab selected under it moved from \"{tab.Label}\" " +
                "(observation from the trees)";
            var nodes = current.App.Items?.Nodes ?? [];
            var node = tab.NodeIn(nodes);
            var box = node is null ? null : Locate(current, tab);
            var point = default(AndroidInteractionPoint);
            var hidden = node is null || box is null ? "it was not found once in the tree" :
                !node.Enabled ? "Android reports it disabled" :
                !TryPoint(current, box, out point) ? "its middle is outside the app's window or under another window" :
                sent.From.Panel is { } panel && point.X >= panel.Left && point.X < panel.Right && point.Y >= panel.Top &&
                    point.Y < panel.Bottom ? $"its middle is inside the panel of {sent.From.Name}, which covers it" :
                DrawnUnderAt(nodes, point.X, point.Y).Contains(node.Index) ? "the tree shows it drawn under the item on top at its middle" :
                DrawnTapProblem(current, point) is not null ? "its middle is on a drawing surface" :
                !TouchDeclaredAt(current, (point.X, point.Y)) ? "no control at its middle declares a touch" :
                TreeTapRestriction(current, (point.X, point.Y)) is { } restriction ? restriction.Reason : null;
            if (hidden is not null)
            {
                marker($"Recorder app exploration {tag}: {changed}. That tab was not tapped, as a person cannot see or tap it there: " +
                    $"{hidden}. The change is treated as any other state Back only changed.");
                return null;
            }
            var windowKept = BackWindow is { } sentIn && current.App.Window.Id == sentIn.Id && current.App.Window.DisplayId == sentIn.DisplayId;
            var stayed = graph.Record(sent.From, sent.Action, sent.Method, at, expected: ExpectedBack ?? screen, windowKept: windowKept);
            // Back is not sent again for a tab it moved and that the tap puts back.
            tabTried = true;
            tabTap = new(sent, backTree!, tab, at, stayed, [.. backStates], BackWindow);
            backTree = null;
            backStates.Clear();
            var reply = await owner.SendAsync(current, point, AndroidInvestigationInput.Tap, new AndroidInputDecision(
                AndroidExplorerRecords.Returning, $"to undo the tab change Back made on {at.Name}", AndroidExplorerRules.TabTappedBack,
                AndroidPlannedTarget.Of(node!, "the tab the tree showed selected before Back")), token).ConfigureAwait(false);
            if (reply.Status != "dispatched" || reply.Started <= 0)
            {
                Unconfirmed = null;
                return new(InputProblem(reply.Status), "");
            }
            await owner._settle(token).ConfigureAwait(false);
            Unconfirmed = (at, AndroidNavigationMethod.Touch, tab.Label, tab);
            BackWindow = null;
            var why = $"{changed}, and a tab change is undone by tapping the tab selected before, not by Back";
            marker($"Recorder app exploration {tag}: tapped \"{tab.Label}\" on {at.Name}, as {why}.");
            return new(null, "Android accepted the tap.")
            {
                Way = $"tapped \"{tab.Label}\", the tab selected before, as {why}",
                Then = $"\"{tab.Label}\", the tab selected before, was then tapped, as {why}"
            };
        }

        private static string StateWords(string facts) => facts.Length == 0 ? "no state facts" : facts;

        public bool AsksModel => owner._placeWith is not null && Places;

        public async Task<string?> LeftAsync(AndroidInteractionSnapshot current, CancellationToken token)
        {
            var shown = AndroidNavigationGraph.Shown(screen);
            var at = await owner.FindAsync(graph, current, package, $"the check whether a tap left {shown.Name}", token).ConfigureAwait(false);
            return ReferenceEquals(at, shown) ? null :
                $"the placement took the phone to be on {at?.Name ?? "a place not known before"}, not {shown.Name}: " +
                    (owner._places?.LastReason ?? "no placement was made");
        }

        /// <summary>Takes on a return sent while a slide of this screen was investigated, for the exploration to check.</summary>
        public void Unconfirm((AndroidScreenNode From, AndroidNavigationMethod Method, string Action, AndroidNavigationControl? Control)? sent)
        {
            Unconfirmed ??= sent;
        }

        public void Confirmed()
        {
            // The steps from now on are on the screen under test, whatever place the way back was sent from (L80).
            var shown = AndroidNavigationGraph.Shown(screen);
            owner.Returned(owner._places?.PlaceOf(shown), shown.Name);
            if (Unconfirmed is { } sent)
            {
                graph.Record(sent.From, sent.Action, sent.Method, screen, expected: screen, control: sent.Control);
                Unconfirmed = null;
                BackWindow = null;
                backStates.Clear();
                backTree = null;
                tabTap = null;
                tabTried = false;
            }
        }
    }
}
