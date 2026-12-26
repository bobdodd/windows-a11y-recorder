using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// Stage 2 change 5 of android-screen-understanding-plan.md: every slide of a slide show is a child screen of the
/// screen it is shown on. After a screen's own investigation, each slide its quiet watch kept is shown in the show's
/// area and investigated on its own, with the model's proposals inside the area only; what lies outside the area
/// belongs to the parent screen, which was investigated already. A slide is shown by the controls the parent's direct
/// taps were seen to step the slides with, checked by the picture, or by waiting for the show to come round to it.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    /// <summary>A slide show of a screen whose slides are investigated as children.</summary>
    internal sealed class SlideShowRun(int number, AndroidSelfChange item, AndroidSlideShowReport show, AndroidNodeBounds region,
        AndroidQuietWatch? watch = null, string parent = "")
    {
        /// <summary>The parent screen's quiet watch, which each slide takes instead of watching again.</summary>
        public AndroidQuietWatch? Watch { get; } = watch;
        public string Parent { get; } = parent;
        public InheritedWatch? Inherited => Watch is null ? null : new(Watch, Parent, Paused ? Region : null);
        public int Number { get; } = number;
        public AndroidSelfChange Item { get; } = item;
        public AndroidSlideShowReport Show { get; } = show;
        public AndroidNodeBounds Region { get; } = region;
        public IReadOnlyList<AndroidLivePreviewFrame?> Pictures { get; } = show.Slides.Select(slide => slide.Picture).ToArray();
        /// <summary>The controls still taken to step the slides; one that changes nothing when tapped is dropped.</summary>
        public List<AndroidNavigationControl> Steps { get; } = [.. show.Steps];
        public List<string> Notes { get; } = [];
        public HashSet<string> Used { get; } = [];
        /// <summary>True while the recorder's tap on the show's pause control holds it still.</summary>
        public bool Paused { get; set; }
        public bool Waited { get; set; }
        /// <summary>Set when the last slide shown had no Android tree read taken while it was still in the area.</summary>
        public bool NoFreshTree { get; set; }
        public double Period => Item.PeriodSeconds ?? 4;
        public int Kept => Pictures.Count;
        /// <summary>
        /// The phone time the area was last seen to leave a kept slide, or the show was last started again by a tap on its
        /// pause control: the moment the show's own timing counts from. Zero until seen.
        /// </summary>
        public long LastMove { get; set; }
        /// <summary>The kept slide the area showed at the last look, or null when it showed none clearly.</summary>
        public int? LastShown { get; set; }
        /// <summary>The step controls whose tap was followed by a change the show's own timing would have made anyway.</summary>
        public HashSet<string> Unclear { get; } = [];
        /// <summary>Set once a step control was tapped to check it after all the show's slides were investigated.</summary>
        public bool Checked { get; set; }
    }

    private readonly Dictionary<AndroidScreenNode, SlideShowRun> _slideRuns = [];

    /// <summary>
    /// Each show run whose notes were written, in order, with its parent screen, its slides and the parent's
    /// investigation: a later route onto one of its slides goes on with the same run, so its notes are written again from
    /// the run's final state when the exploration ends.
    /// </summary>
    private readonly List<(AndroidScreenNode Parent, SlideShowRun Run, AndroidScreenNode[] Slides, AndroidInvestigationReport Input)> _noted = [];

    /// <summary>
    /// Writes each parent screen's slide show notes again from its runs' final state, once no further tap of the
    /// exploration's can change them (fix after run 211916: a step control's later taps were left out of the report).
    /// </summary>
    private void RewriteSlideShowNotes()
    {
        foreach (var group in _noted.GroupBy(entry => entry.Parent))
        {
            group.Key.SlideShowNotes = group.SelectMany(entry => ShowNotes(entry.Parent, entry.Run, entry.Slides, entry.Input)).ToArray();
        }
    }

    /// <summary>The quiet watch of the last screen investigated with its own watch, for its slides to take.</summary>
    private AndroidQuietWatch? _lastWatch;

    /// <summary>
    /// A parent screen's quiet watch taken by a child slide instead of watching again: the slide is shown in the same
    /// window, with the same content changing by itself round it, so watching again would only find the same show
    /// again, from a shorter look, and say again what the parent's report says. <paramref name="Held"/> is the show's
    /// area while the recorder's tap holds it still; picture changes there are then the slide's own responses, so the
    /// area is not left out of picture comparisons.
    /// </summary>
    internal sealed record InheritedWatch(AndroidQuietWatch Watch, string From, AndroidNodeBounds? Held);

    /// <summary>
    /// Takes a parent's quiet watch for a child slide, and follows its slide shows as the parent did. Nothing followed
    /// them between the watch's last look and this slide's start, as while the model looked at the slide, so how long
    /// each has been still is not known: its quiet is counted from now, and it is not taken to have stopped until it has
    /// been followed still for as long as a stopped show is. The show the recorder's tap holds still is not counted from
    /// now, as the recorder saw it stay still. Each item's last change is kept as seen, so the tracker's settle time is
    /// not lengthened by a change that was not seen.
    /// </summary>
    private void Inherit(InvestigationViewport viewport, AndroidInteractionSnapshot start, InheritedWatch inherited)
    {
        viewport.SetWatch(inherited.Watch, inherited.Held);
        if (start.Frame is { } frame)
        {
            viewport.FollowedFrom(_preview.Current.Frame?.ShownPhoneNanoseconds ?? frame.ShownPhoneNanoseconds ?? frame.PhoneNanoseconds ?? 0,
                inherited.Held);
            _preview.TrackSlides(inherited.Watch.SlideItems(frame.Width, frame.Height,
                start.App.Items?.Nodes.Where(node => node.VisibleToUser).Select(node => node.Bounds)),
                () => InputMoves(inherited.Watch, frame.Width, frame.Height), region => CoveredNow(inherited.Watch, region));
        }
    }

    private AndroidQuietWatchReport InheritedReport(InheritedWatch inherited)
    {
        _preview.StopSlides();
        return new(inherited.Watch.Length.TotalSeconds, [],
            $"Not watched again: this slide is shown on {inherited.From}, whose quiet watch applies here. What changes by itself " +
            $"there, including this slide show and whether it can be stopped, is reported once, on {inherited.From}.")
        {
            InheritedFrom = inherited.From
        };
    }

    /// <summary>Whether at least half of <paramref name="area"/> lies inside <paramref name="region"/>.</summary>
    internal static bool HeldInside(AndroidNodeBounds area, AndroidNodeBounds region)
    {
        var size = (long)Math.Max(0, area.Right - area.Left) * Math.Max(0, area.Bottom - area.Top);
        return size > 0 && AndroidInteractionInventory.Intersection(area, region) is { } inside &&
            2L * (inside.Right - inside.Left) * (inside.Bottom - inside.Top) >= size;
    }

    /// <summary>
    /// How soon after a tap on a step control the show's area must start to change for the change to be the tap's, as
    /// on the parent screen (<see cref="AndroidInvestigationPicture.InputLead"/>).
    /// </summary>
    private const long StepResponse = AndroidInvestigationPicture.InputLead;

    /// <summary>
    /// The slide shows of a screen's investigation whose slides can be investigated as children: two or more different
    /// slides were kept, it did not change all the time, its area is known, and it is named a slide show
    /// (<see cref="AndroidSlideShowReport.Named"/>).
    /// </summary>
    private static IReadOnlyList<(AndroidSelfChange Item, AndroidSlideShowReport Show, AndroidNodeBounds Region)> SlideShowsOf(
        AndroidInvestigationReport? report) =>
        (report?.QuietWatch?.Items ?? []).Where(item => item.Moving && item.SlideShow is { Continuous: false, Region: not null, Named: true } show &&
                show.Slides.Count(slide => slide.Picture is not null) >= 2 && show.Slides.All(slide => slide.Picture is not null))
            .Select(item => (item, item.SlideShow!, item.SlideShow!.Region!)).ToArray();

    /// <summary>
    /// Investigates every kept slide of each of the screen's slide shows as a child of the screen. Returns a window that
    /// appeared without input during it, or a return that went elsewhere, for the exploration to handle as it does for
    /// any screen; null for both when the phone was left on the screen.
    /// </summary>
    private async Task<(AndroidWindowAppearance? Appeared, (AndroidScreenNode From, AndroidNavigationMethod Method, string Action,
        AndroidNavigationControl? Control)? Unconfirmed)> SlidesAsync(AndroidNavigationGraph graph, AndroidScreenNode parent,
        AndroidScreenVisit visit, List<AndroidScreenNode> stack, Dictionary<AndroidScreenNode, AndroidScreenVisit> visits,
        List<AndroidScreenNode> order, IAndroidExplorerInputs modes,
        Func<AndroidInteractionSnapshot, CancellationToken, Task<AndroidScreenDiscovery>> discover, string package,
        Func<string, bool> marker, IProgress<string>? progress, string tag, Action touched, CancellationToken token)
    {
        await JudgeMovingAsync(parent, visit.Input, _lastWatch, marker, progress, tag, token).ConfigureAwait(false);
        var shows = SlideShowsOf(visit.Input);
        if (shows.Count == 0)
        {
            return (null, null);
        }
        var notes = new List<string>();
        var watch = _lastWatch;
        try
        {
            for (var at = 0; at < shows.Count; at++)
            {
                var (item, show, region) = shows[at];
                var run = new SlideShowRun(at + 1, item, show, region, watch, parent.Name);
                var slides = show.Slides.Select(slide => graph.Slide(parent, run.Number, region, slide.Number, slide.Picture)).ToArray();
                foreach (var slide in slides)
                {
                    _slideRuns[slide] = run;
                }
                var outcome = await ShowRunAsync(graph, parent, run, slides, visit, stack, visits, order, modes, discover, package,
                    marker, progress, tag, touched, token).ConfigureAwait(false);
                notes.AddRange(ShowNotes(parent, run, slides, visit.Input!));
                _noted.Add((parent, run, slides, visit.Input!));
                if (outcome.Appeared is not null || outcome.Unconfirmed is not null || outcome.Left)
                {
                    return (outcome.Appeared, outcome.Unconfirmed);
                }
            }
            return (null, null);
        }
        finally
        {
            parent.SlideShowNotes = parent.SlideShowNotes.Concat(notes).ToArray();
        }
    }

    private async Task<(AndroidWindowAppearance? Appeared, (AndroidScreenNode From, AndroidNavigationMethod Method, string Action,
        AndroidNavigationControl? Control)? Unconfirmed, bool Left)> ShowRunAsync(AndroidNavigationGraph graph, AndroidScreenNode parent,
        SlideShowRun run, IReadOnlyList<AndroidScreenNode> slides, AndroidScreenVisit visit, List<AndroidScreenNode> stack,
        Dictionary<AndroidScreenNode, AndroidScreenVisit> visits, List<AndroidScreenNode> order, IAndroidExplorerInputs modes,
        Func<AndroidInteractionSnapshot, CancellationToken, Task<AndroidScreenDiscovery>> discover, string package,
        Func<string, bool> marker, IProgress<string>? progress, string tag, Action touched, CancellationToken token)
    {
        var name = $"slide show {run.Number} of {parent.Name}";
        progress?.Report($"Investigating the {slides.Count} slides of {name}, each as a child screen.");
        marker($"Recorder app exploration {tag}: investigating the {slides.Count} slides of {name} as child screens.");
        if (!await OnParentAsync(graph, parent, modes, package, touched, token).ConfigureAwait(false))
        {
            foreach (var slide in slides)
            {
                Unshown(graph, visits, order, slide, $"the phone was no longer on {parent.Name} when its slides were to be investigated");
            }
            return (null, null, true);
        }
        if (run.Show.Pause is { } pause)
        {
            // Whatever Android's click said, a tap that was sent may have stopped the show, so the picture decides whether it
            // is held, and a held show is started again once its slides are done.
            var tap = await PauseShowAsync(run, pause, token).ConfigureAwait(false);
            run.Paused = tap != ShowTap.NotSent && await HeldAsync(run, Math.Min(2 * run.Period + 1, 12), token).ConfigureAwait(false);
            run.Notes.Add(tap == ShowTap.NotSent ?
                $"The recorder could not tap {Quoted(pause.Label)} to stop it, so each slide was investigated while the show was free to move." :
                run.Paused ?
                    $"The recorder tapped {Quoted(pause.Label)} to stop it while its slides were investigated, and its area then stayed still " +
                        "(observation from the picture)." +
                        (tap == ShowTap.Other ? " Android's click was not tied to that control, but the picture shows the show held still, so it " +
                            "is started again once its slides are done." : "") :
                    $"The recorder tapped {Quoted(pause.Label)} to stop it while its slides were investigated, but its area went on changing, " +
                        "so each slide was investigated while the show was free to move (observation from the picture).");
        }
        try
        {
            for (var index = 0; index < slides.Count; index++)
            {
                var slide = slides[index];
                token.ThrowIfCancellationRequested();
                if (!await OnParentAsync(graph, parent, modes, package, touched, token).ConfigureAwait(false))
                {
                    foreach (var rest in slides.Skip(index))
                    {
                        Unshown(graph, visits, order, rest, $"the phone was no longer on {parent.Name}");
                    }
                    return (null, null, true);
                }
                var shown = await ShowSlideAsync(run, slide, token).ConfigureAwait(false);
                if (shown is null || await FindAsync(graph, shown, package, $"the check that {slide.Name} is shown on {parent.Name}", token)
                    .ConfigureAwait(false) is not { } where || !ReferenceEquals(where, parent))
                {
                    Unshown(graph, visits, order, slide, shown is null && run.NoFreshTree ?
                        "it was shown in the picture, but no Android tree read was taken while it was still in its area, so its " +
                            "Android items could not be told from another slide's; review it by hand" :
                        shown is null ?
                        "it could not be shown again to test it: no control was seen to step the slides to it, and it did not come round " +
                            "again while the recorder waited; review it by hand and against WCAG 2.2.2 Pause, Stop, Hide" :
                        $"the phone was no longer on {parent.Name} once it was shown");
                    continue;
                }
                progress?.Report($"Investigating {slide.Name}.");
                marker($"Recorder app exploration {tag}: investigating {slide.Name}.");
                var found = await discover(shown, token).ConfigureAwait(false);
                var (discovery, outside) = InsideArea(found with { Frame = shown.Frame }, shown.Frame, run.Region);
                var slideVisit = new AndroidScreenVisit(slide, discovery) { OutsideArea = outside, Arrival = ArrivalOf(slide) };
                if (!visits.ContainsKey(slide))
                {
                    order.Add(slide);
                }
                if (discovery.Proposals is not { Count: > 0 } proposals || discovery.Tree is null)
                {
                    var problem = found.Problem;
                    graph.Finish(slide, partly: problem is not null, note: problem is null ? null : "model discovery did not complete");
                    visits[slide] = slideVisit with
                    {
                        InputUnavailable = (problem ?? (found.Proposals is { Count: > 0 } ?
                            $"No targets found inside the slide show's area; the model's {Plural(outside, "proposal")} outside it belong to {parent.Name}." :
                            "No targets found: the model proposed none.")) + " No phone input was sent."
                    };
                    continue;
                }
                var plan = AndroidProposalInputPlan.Build(shown, proposals, discovery.Tree) with { ProposalFrame = shown.Frame };
                if (plan.Candidates.Count == 0)
                {
                    graph.Finish(slide, partly: true, note: "no input could be planned");
                    visits[slide] = slideVisit with { InputUnavailable = plan.Coverage + " No phone input was sent." };
                    continue;
                }
                var navigator = new Navigator(this, graph, stack, slide, package, tag, marker);
                var report = await InvestigateFromAsync(shown, (_, _) => Task.FromResult(plan), marker, progress, token, host: navigator,
                    inherited: run.Inherited, list: AndroidTestedList.Of(visit.Map)).ConfigureAwait(false);
                visits[slide] = slideVisit with { Input = report };
                await JudgeFocusAsync(slide, report, marker, progress, tag, token).ConfigureAwait(false);
                var finished = report.Status == "Investigation finished on the selected viewport.";
                if (report.Appeared is not null)
                {
                    graph.Finish(slide, partly: true, note: "a window that appeared without input interrupted its testing");
                    foreach (var rest in slides.Skip(index + 1))
                    {
                        Unshown(graph, visits, order, rest, "a window that appeared without input interrupted the slide show's testing");
                    }
                    return (report.Appeared, null, true);
                }
                var navigated = navigator.ResumesLater || navigator.Unconfirmed is not null;
                graph.Finish(slide, partly: !finished || navigator.ResumesLater, note: navigator.ResumesLater ?
                    "a tap went to a screen on the way here, so its remaining taps were not sent" :
                    !finished && !navigated ? token.IsCancellationRequested ? "testing was stopped manually; see its section" :
                        "testing stopped early; see its section" : null);
                if (navigated)
                {
                    foreach (var rest in slides.Skip(index + 1))
                    {
                        Unshown(graph, visits, order, rest, $"a tap on {slide.Name} left {parent.Name} before it was shown");
                    }
                    return (null, navigator.Unconfirmed, true);
                }
            }
            if (!token.IsCancellationRequested && run.Steps.Any(step => !run.Used.Contains(step.Label)))
            {
                if (!await OnParentAsync(graph, parent, modes, package, touched, token).ConfigureAwait(false))
                {
                    run.Notes.Add($"Its step controls were not checked once its slides were investigated: the phone was no longer on {parent.Name}.");
                    return (null, null, true);
                }
                await ConfirmStepsAsync(run, token).ConfigureAwait(false);
                if (await SettledAsync(token).ConfigureAwait(false) is not { } after ||
                    !ReferenceEquals(await FindAsync(graph, after, package, $"the check after the step controls of {parent.Name} were tapped", token)
                        .ConfigureAwait(false), parent))
                {
                    run.Notes.Add($"After the recorder tapped its step controls to check them, the phone was no longer on {parent.Name}.");
                    return (null, null, true);
                }
            }
        }
        finally
        {
            if (run.Paused && run.Show.Pause is { } again && !token.IsCancellationRequested)
            {
                await RestartShowAsync(run, again, modes, touched, token).ConfigureAwait(false);
            }
        }
        return (null, null, false);
    }

    /// <summary>A slide that was not investigated: partly investigated, with the reason, and listed in the report.</summary>
    private static void Unshown(AndroidNavigationGraph graph, Dictionary<AndroidScreenNode, AndroidScreenVisit> visits,
        List<AndroidScreenNode> order, AndroidScreenNode slide, string reason)
    {
        graph.Finish(slide, partly: true, note: reason);
        if (!visits.ContainsKey(slide))
        {
            order.Add(slide);
            visits[slide] = new(slide, new(null, null, null)) { InputUnavailable = $"Not investigated: {reason}. No phone input was sent." };
        }
    }

    /// <summary>With TalkBack off, whether the phone is still on the screen the slides are shown on.</summary>
    private async Task<bool> OnParentAsync(AndroidNavigationGraph graph, AndroidScreenNode parent, IAndroidExplorerInputs modes,
        string package, Action touched, CancellationToken token)
    {
        touched();
        if (await modes.SetTalkBackAsync(false, Decide(AndroidExplorerRecords.FindingPlace, AndroidExplorerRules.ModesForRoute,
                "to check the phone is still on the screen the slides are shown on"), token).ConfigureAwait(false) is { } off)
        {
            throw new InvestigationStop(off + " The exploration needs TalkBack off to show each slide.");
        }
        var snapshot = await SettledAsync(token).ConfigureAwait(false);
        return snapshot is not null &&
            ReferenceEquals(await FindAsync(graph, snapshot, package, $"the check that the phone is on {parent.Name}", token).ConfigureAwait(false), parent);
    }

    /// <summary>
    /// The model's discovery with only the proposals whose centre lies inside the show's area, and how many lay outside.
    /// Proposals and tree matches are kept in step, one match for each proposal.
    /// </summary>
    internal static (AndroidScreenDiscovery Discovery, int Outside) InsideArea(AndroidScreenDiscovery found, AndroidLivePreviewFrame? frame,
        AndroidNodeBounds area)
    {
        if (found.Proposals is not { } proposals || frame is null)
        {
            return (found, 0);
        }
        var keep = proposals.Select(proposal =>
        {
            var box = proposal.ImageBounds(frame.Width, frame.Height);
            var (x, y) = ((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
            return x >= area.Left && x < area.Right && y >= area.Top && y < area.Bottom;
        }).ToArray();
        var inside = proposals.Where((_, index) => keep[index]).ToArray();
        var tree = found.Tree is { } matched && matched.Matches.Count == proposals.Count ?
            matched with { Matches = matched.Matches.Where((_, index) => keep[index]).ToArray() } : found.Tree is null ? null : found.Tree;
        if (found.Tree is not null && found.Tree.Matches.Count != proposals.Count)
        {
            tree = null;
        }
        return (found with { Proposals = inside, Tree = tree }, proposals.Count - inside.Length);
    }

    /// <summary>
    /// Shows <paramref name="slide"/> in its show's area and returns the screen once the area is still on it, or null
    /// when it could not be shown. Step controls are tapped first, each checked by the picture: a tap steps the show only
    /// when the area starts to change within 1 s of it, the show's own timing does not explain the change, and the area
    /// then shows a different kept slide; one whose tap changes nothing within 1 s, or leaves the same slide, is dropped. Without one, the recorder waits for the show to come round to the
    /// slide, starting it again with its pause control first when the recorder had stopped it, and stopping it again there.
    /// </summary>
    private async Task<AndroidInteractionSnapshot?> ShowSlideAsync(SlideShowRun run, AndroidScreenNode slide, CancellationToken token)
    {
        // The picture shows the slide; the tree is then read again while the area is still on it, as a page turn can end
        // with no Android event and leave the last read on the slide before (fixes after run 115204, E and F).
        run.NoFreshTree = false;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (await ShowSlidePictureAsync(run, slide, token).ConfigureAwait(false) is not { } shown)
            {
                return null;
            }
            if (_requestTrees is null)
            {
                return shown;
            }
            if (await FreshTreeAsync(run.Region, token).ConfigureAwait(false) is { Frame: { } frame } fresh &&
                AndroidSlideShow.ShownSlide(frame, run.Region, run.Pictures) == slide.SlideNumber - 1)
            {
                return fresh;
            }
        }
        run.NoFreshTree = true;
        return null;
    }

    /// <summary>Shows <paramref name="slide"/> in the picture; see <see cref="ShowSlideAsync"/>.</summary>
    private async Task<AndroidInteractionSnapshot?> ShowSlidePictureAsync(SlideShowRun run, AndroidScreenNode slide, CancellationToken token)
    {
        var target = slide.SlideNumber - 1;
        var (snapshot, shown) = await StillSlideAsync(run, 3, token).ConfigureAwait(false);
        if (shown == target)
        {
            return snapshot;
        }
        var taps = 0;
        while (run.Steps.Count > 0 && taps < 2 * run.Kept + 2)
        {
            var (outcome, after, now) = await StepOnceAsync(run, run.Steps[0], snapshot, shown, $"to show {slide.Name}",
                Decide(AndroidExplorerRecords.FollowingRoute, AndroidExplorerRules.SlideShown, "to show a slide to test"), token)
                .ConfigureAwait(false);
            taps += outcome == StepOutcome.NotSent ? 0 : 1;
            (snapshot, shown) = (after, now);
            if (shown == target)
            {
                return snapshot;
            }
        }
        run.Waited = true;
        var wait = Math.Min(run.Period * run.Kept + 3, 30);
        if (run.Paused && run.Show.Pause is { } pause)
        {
            // Held still by the recorder's own tap: start it again, wait for the slide, then stop it again there.
            if (!await TapShowControlAsync(run, pause, Decide(AndroidExplorerRecords.FollowingRoute, AndroidExplorerRules.SlideShowRestarted,
                    "to let the slide show move on to the slide to test"), token).ConfigureAwait(false))
            {
                return null;
            }
            run.Paused = false;
            (snapshot, shown) = await WaitForSlideAsync(run, target, wait, token).ConfigureAwait(false);
            if (shown != target)
            {
                return null;
            }
            run.Paused = await TapShowControlAsync(run, pause, Decide(AndroidExplorerRecords.FollowingRoute, AndroidExplorerRules.SlideShowPaused,
                "to stop the slide show on the slide to test"), token).ConfigureAwait(false);
            (snapshot, shown) = await StillSlideAsync(run, 3, token).ConfigureAwait(false);
            if (run.Paused && shown == target)
            {
                return snapshot;
            }
            (snapshot, shown) = await WaitForSlideAsync(run, target, wait, token).ConfigureAwait(false);
            return shown == target ? snapshot : null;
        }
        (snapshot, shown) = await WaitForSlideAsync(run, target, wait, token).ConfigureAwait(false);
        return shown == target ? snapshot : null;
    }

    /// <summary>
    /// Once all a show's slides were investigated, taps each step control that no tap of the recorder's has yet been seen
    /// to step the show with, so whether it steps the slides is checked even when no slide needed it: a show free to move
    /// can come round to each slide by itself while the recorder gets ready to look. A show that is held is tapped at
    /// once. A show free to move whose own timing is known is tapped just after its own move, so a change within 1 s of
    /// the tap comes too soon to be its own timing. Each control is tapped at most twice, the second time only when the
    /// first left it unclear.
    /// </summary>
    private async Task ConfirmStepsAsync(SlideShowRun run, CancellationToken token)
    {
        var check = Decide(AndroidExplorerRecords.MappingScreen, AndroidExplorerRules.SlideControlCheck,
            "to check whether a control of the slide show steps its slides");
        foreach (var step in run.Steps.Where(step => !run.Used.Contains(step.Label)).ToArray())
        {
            for (var attempt = 0; attempt < 2 && run.Steps.Contains(step) && !run.Used.Contains(step.Label); attempt++)
            {
                token.ThrowIfCancellationRequested();
                var (snapshot, shown) = await AfterOwnMoveAsync(run, token).ConfigureAwait(false);
                if (attempt == 0)
                {
                    run.Notes.Add($"Once its slides were investigated, the recorder tapped {Quoted(step.Label)} to check whether it steps them, " +
                        "as no tap of the recorder's had yet been seen to do so" + (run.Paused ? ", while the show was held." :
                            run.Show.Rhythm is null ? "." : ", just after the show's own move, so a change soon after the tap is too soon for its " +
                                "own timing."));
                }
                run.Checked = true;
                await StepOnceAsync(run, step, snapshot, shown, "to check whether it steps the slides", check, token).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// For a show free to move whose own timing is known, waits for its next own move and for the area to settle on a kept
    /// slide after it; otherwise only for the area to settle. Returns the screen and the slide shown as last checked.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot? Snapshot, int? Shown)> AfterOwnMoveAsync(SlideShowRun run, CancellationToken token)
    {
        var (snapshot, shown) = await StillSlideAsync(run, 3, token).ConfigureAwait(false);
        if (run.Paused || run.Show.Rhythm is not { } rhythm || snapshot?.Frame is not { } frame)
        {
            return (snapshot, shown);
        }
        var span = Math.Min(rhythm.Period + rhythm.Tolerance + 1, AndroidSlideShow.EndWaitSeconds);
        if (await ChangeTimeAsync(run, AndroidInvestigationPictures.Pixels(frame, run.Region), span, token).ConfigureAwait(false) is null)
        {
            return (snapshot, shown);
        }
        return await StillSlideAsync(run, 3, token).ConfigureAwait(false);
    }

    /// <summary>What became of one tap on a step control (see <see cref="StepOnceAsync"/>).</summary>
    private enum StepOutcome
    {
        /// <summary>The control was not found again or the tap could not be sent; the control is dropped.</summary>
        NotSent,
        /// <summary>Android reported a click on another control; the control is dropped.</summary>
        Other,
        /// <summary>Whether the tap moved the show is not known; the control is kept, to be tried again.</summary>
        Unclear,
        /// <summary>Nothing in the area changed within 1 s of the tap; the control is dropped.</summary>
        Nothing,
        /// <summary>The area changed but showed the same slide again; the control is dropped.</summary>
        Same,
        /// <summary>The tap moved the show to a different kept slide.</summary>
        Stepped
    }

    /// <summary>
    /// Taps <paramref name="step"/> once and judges by the picture whether it stepped the show: the area must start to
    /// change within 1 s of the tap, the show's own timing must not explain the change, and the area must then show a
    /// different kept slide from <paramref name="shown"/>, the one it showed before. A control whose tap does not do so is
    /// dropped, with a note; one whose result is not known is kept. Returns the screen and the slide shown as last
    /// checked, which are <paramref name="snapshot"/> and <paramref name="shown"/> when the area was not looked at again.
    /// </summary>
    private async Task<(StepOutcome Outcome, AndroidInteractionSnapshot? Snapshot, int? Shown)> StepOnceAsync(SlideShowRun run,
        AndroidNavigationControl step, AndroidInteractionSnapshot? snapshot, int? shown, string purpose, AndroidInputDecision decision,
        CancellationToken token)
    {
        var before = Capture();
        if (before?.Frame is not { } frame || LocateShowControl(before, step) is not { } box || !TryPoint(before, box, out var point))
        {
            run.Steps.Remove(step);
            run.Notes.Add($"{Quoted(step.Label)} was not found again, so it was not used to step the slides.");
            return (StepOutcome.NotSent, snapshot, shown);
        }
        var crop = AndroidInvestigationPictures.Pixels(frame, run.Region);
        var was = shown;
        var reply = await SendAsync(before, point, AndroidInvestigationInput.Tap,
            decision.Aimed(new AndroidPlannedTarget(step.Label, box, ShowControlBy)), token).ConfigureAwait(false);
        if (reply.Status != "dispatched" || reply.Started <= 0)
        {
            run.Steps.Remove(step);
            run.Notes.Add($"A tap on {Quoted(step.Label)} could not be sent: {InputProblem(reply.Status).TrimEnd('.')}.");
            return (StepOutcome.NotSent, snapshot, shown);
        }
        _lastAction = $"the tap on {Quoted(step.Label)}, {purpose}";
        // A tap's change starts soon after the tap, as on the parent screen, so the area is watched from the tap
        // itself, before the settle wait, which is longer than that.
        var since = run.LastMove;
        var changed = await ChangeTimeAsync(run, crop, reply.Started, StepResponse, token).ConfigureAwait(false);
        await _settle(token).ConfigureAwait(false);
        if (OtherClick(before, reply.Started, step) is { } other)
        {
            run.Steps.Remove(step);
            run.Notes.Add(OtherClickNote(step, other) + " It was not used again to step the slides.");
            if (changed is not null)
            {
                // The other control's tap changed the area, so the slide shown before it may no longer be shown.
                (snapshot, shown) = await StillSlideAsync(run, 3, token).ConfigureAwait(false);
            }
            return (StepOutcome.Other, snapshot, shown);
        }
        if (changed is { } at && !run.Paused && run.Show.Rhythm is { } rhythm && (since <= 0 || (at - since) / 1e9 >= rhythm.TooSoon))
        {
            // The show was free to move, and either it was due to by its own timing or when it last moved is not
            // known, so the change may be its own move, not the tap's: the control is neither dropped nor counted as
            // working, and is tried again, by then with the show's last move known.
            if (run.Unclear.Add(step.Label))
            {
                run.Notes.Add(since <= 0 ?
                    $"After a tap on {Quoted(step.Label)}, its area changed before the recorder had seen when the show last moved, " +
                        $"so whether its own timing (about every {AndroidWindowAppearance.Seconds(rhythm.Period)}) moved it is not known, " +
                        "and that change was not taken as the tap's." :
                    $"After a tap on {Quoted(step.Label)}, its area changed {AndroidWindowAppearance.Seconds((at - since) / 1e9)} " +
                        $"after the show last moved, when its own timing (about every {AndroidWindowAppearance.Seconds(rhythm.Period)}) would move " +
                        "it anyway, so that change was not taken as the tap's (inference from the timing).");
            }
            (snapshot, shown) = await StillSlideAsync(run, 3, token).ConfigureAwait(false);
            return (StepOutcome.Unclear, snapshot, shown);
        }
        if (changed is null)
        {
            run.Steps.Remove(step);
            run.Notes.Add($"A tap on {Quoted(step.Label)} changed nothing in its area within {AndroidWindowAppearance.Seconds(StepResponse / 1e9)} " +
                "after the tap, so it was not used again to step the slides (observation from the picture).");
            return (StepOutcome.Nothing, snapshot, shown);
        }
        // Stepping the show is showing a different slide: a change that leaves the slide shown before, such as a
        // press or a focus highlight inside the area, is not a step.
        (snapshot, shown) = await StillSlideAsync(run, 3, token).ConfigureAwait(false);
        if (was is { } from && shown is { } to && to != from)
        {
            run.Used.Add(step.Label);
            return (StepOutcome.Stepped, snapshot, shown);
        }
        if (was is not null && shown == was)
        {
            run.Steps.Remove(step);
            run.Notes.Add($"After a tap on {Quoted(step.Label)}, its area changed but then showed the same slide as before, so it was " +
                "not used again to step the slides (observation from the picture).");
            return (StepOutcome.Same, snapshot, shown);
        }
        if (run.Unclear.Add(step.Label))
        {
            run.Notes.Add($"After a tap on {Quoted(step.Label)}, its area changed, but it did not show one of the kept slides clearly " +
                (was is null ? "before the tap" : "after it") + ", so whether the tap moved it to another slide is not known, and that " +
                "change was not taken as the tap's (observation from the picture).");
        }
        return (StepOutcome.Unclear, snapshot, shown);
    }

    /// <summary>Waits up to <paramref name="seconds"/> of phone time for the area to be still on slide <paramref name="target"/>.</summary>
    private async Task<(AndroidInteractionSnapshot? Snapshot, int? Shown)> WaitForSlideAsync(SlideShowRun run, int target, double seconds,
        CancellationToken token)
    {
        var start = Capture()?.Frame?.ShownPhoneNanoseconds ?? 0;
        (AndroidInteractionSnapshot? Snapshot, int? Shown) last = (null, null);
        for (var poll = 0; poll < (int)(seconds * 8) + 16; poll++)
        {
            last = await StillSlideAsync(run, 3, token).ConfigureAwait(false);
            var now = last.Snapshot?.Frame?.ShownPhoneNanoseconds ?? Capture()?.Frame?.ShownPhoneNanoseconds ?? 0;
            if (last.Shown == target || (now - start) / 1e9 >= seconds)
            {
                return last;
            }
        }
        return last;
    }

    /// <summary>
    /// Waits up to <paramref name="seconds"/> of phone time until two pictures at least 0.3 s apart show the same kept
    /// slide in the show's area with nothing changed between them, and returns the later screen and the slide's index;
    /// the index is null when the area did not settle on a kept slide.
    /// </summary>
    private async Task<(AndroidInteractionSnapshot? Snapshot, int? Shown)> StillSlideAsync(SlideShowRun run, double seconds, CancellationToken token)
    {
        AndroidInteractionSnapshot? previous = null;
        int? previousShown = null;
        long start = 0;
        for (var poll = 0; poll < (int)(seconds * 8) + 8; poll++)
        {
            var snapshot = Capture();
            if (snapshot?.Frame is { ShownPhoneNanoseconds: { } time } frame)
            {
                start = start == 0 ? time : start;
                var shown = AndroidSlideShow.ShownSlide(frame, run.Region, run.Pictures);
                // The area leaving the kept slide it showed is a move of the show, by itself or by a tap.
                if (run.LastShown is not null && shown != run.LastShown)
                {
                    run.LastMove = Math.Max(run.LastMove, time);
                }
                run.LastShown = shown;
                if (previous?.Frame is { ShownPhoneNanoseconds: { } before } earlier && shown is not null && shown == previousShown)
                {
                    if (time - before >= 300_000_000)
                    {
                        if (AndroidSlideShow.Differs(AndroidInvestigationPictures.Pixels(earlier, run.Region),
                            AndroidInvestigationPictures.Pixels(frame, run.Region)) is <= 0.05)
                        {
                            return (snapshot, shown);
                        }
                        previous = snapshot;
                    }
                }
                else
                {
                    previous = snapshot;
                    previousShown = shown;
                }
                if ((time - start) / 1e9 >= seconds)
                {
                    return (snapshot, null);
                }
            }
            await _watchWait(token).ConfigureAwait(false);
        }
        return (previous, null);
    }

    /// <summary>Whether the show's area changes from <paramref name="crop"/> within <paramref name="seconds"/> of phone time.</summary>
    private async Task<bool> ChangedAsync(SlideShowRun run, AndroidLivePreviewFrame crop, double seconds, CancellationToken token) =>
        await ChangeTimeAsync(run, crop, seconds, token).ConfigureAwait(false) is not null;

    /// <summary>
    /// The phone time of the first picture whose show area differs from <paramref name="crop"/>, within
    /// <paramref name="seconds"/> of phone time, or null when none did.
    /// </summary>
    private Task<long?> ChangeTimeAsync(SlideShowRun run, AndroidLivePreviewFrame crop, double seconds, CancellationToken token) =>
        ChangeTimeAsync(run, crop, 0, (long)(seconds * 1e9), token);

    /// <summary>
    /// The phone time of the first picture shown after <paramref name="from"/> (phone time; zero for the first picture
    /// seen) whose show area differs from <paramref name="crop"/>, within <paramref name="span"/> nanoseconds of phone
    /// time from then, or null when none did.
    /// </summary>
    private async Task<long?> ChangeTimeAsync(SlideShowRun run, AndroidLivePreviewFrame crop, long from, long span, CancellationToken token)
    {
        var start = from;
        for (var poll = 0; poll < (int)(span / 125_000_000) + 8; poll++)
        {
            if (_preview.Current.Frame is { ShownPhoneNanoseconds: { } time } frame && time > from)
            {
                start = start == 0 ? time : start;
                if (time - start <= span && AndroidSlideShow.Differs(crop, AndroidInvestigationPictures.Pixels(frame, run.Region)) is > 0.1)
                {
                    run.LastMove = Math.Max(run.LastMove, time);
                    return time;
                }
                if (time - start >= span)
                {
                    return null;
                }
            }
            await _watchWait(token).ConfigureAwait(false);
        }
        return null;
    }

    /// <summary>
    /// Whether the show's area stays as it is 1.5 s after the call, while a transition under way finishes, for
    /// <paramref name="seconds"/> more of phone time.
    /// </summary>
    private async Task<bool> HeldAsync(SlideShowRun run, double seconds, CancellationToken token)
    {
        var (snapshot, _) = await StillSlideAsync(run, 3, token).ConfigureAwait(false);
        if (snapshot?.Frame is not { } frame)
        {
            return false;
        }
        return !await ChangedAsync(run, AndroidInvestigationPictures.Pixels(frame, run.Region), seconds, token).ConfigureAwait(false);
    }

    /// <summary>
    /// A slide show control found again: as a route finds a control, or, since a pause control often changes its words
    /// when tapped (Pause to Play), the one visible node of the same class and view id still at the same place. The
    /// control's box is where it was tapped, often the model's box clipped to the node, so it lies inside the node's bounds
    /// rather than on them: the node counts when its bounds, clipped to the window, contain that box. Of several such
    /// nodes nested in one another, the innermost is the one a tap at the box reaches; two apart from each other are
    /// ambiguous, and none is taken.
    /// </summary>
    internal static AndroidNodeBounds? LocateShowControl(AndroidInteractionSnapshot snapshot, AndroidNavigationControl control)
    {
        if (Locate(snapshot, control) is { } box)
        {
            return box;
        }
        if (!control.HasNode)
        {
            return null;
        }
        var same = (snapshot.App.Items?.Nodes ?? []).Where(node => node.VisibleToUser && node.ClassName == control.ClassName &&
                node.ViewId == control.ViewId)
            .Select(node => AndroidInteractionInventory.Intersection(node.Bounds, snapshot.App.Window.Bounds))
            .OfType<AndroidNodeBounds>().Where(bounds => AndroidInteractionInventory.Contains(bounds, control.Box)).Distinct().ToArray();
        var innermost = same.Where(bounds => !same.Any(other => other != bounds && AndroidInteractionInventory.Contains(bounds, other)))
            .Take(2).ToArray();
        return innermost.Length == 1 ? control.Box : null;
    }

    /// <summary>What became of a tap on one of the show's controls.</summary>
    private enum ShowTap
    {
        /// <summary>The control was not found again or the tap could not be sent.</summary>
        NotSent,
        /// <summary>Sent, and Android's click, if any, was not on another control.</summary>
        Control,
        /// <summary>Sent, but Android reported a click on another control.</summary>
        Other
    }

    /// <summary>Taps the show's pause control so its slides hold still while they are investigated.</summary>
    private async Task<ShowTap> PauseShowAsync(SlideShowRun run, AndroidNavigationControl pause, CancellationToken token)
    {
        return await ShowControlTapAsync(run, pause, Decide(AndroidExplorerRecords.FollowingRoute, AndroidExplorerRules.SlideShowPaused,
            "to stop the slide show while its slides are investigated"), token).ConfigureAwait(false);
    }

    /// <summary>Taps one of the show's controls, found again as a route finds a control; false when it was not sent.</summary>
    private async Task<bool> TapShowControlAsync(SlideShowRun run, AndroidNavigationControl control, AndroidInputDecision decision,
        CancellationToken token) =>
        await ShowControlTapAsync(run, control, decision, token).ConfigureAwait(false) == ShowTap.Control;

    private const string ShowControlBy = "a control of the slide show, found again as a route finds a control";

    /// <summary>Taps one of the show's controls, found again as a route finds a control, and says what became of it.</summary>
    private async Task<ShowTap> ShowControlTapAsync(SlideShowRun run, AndroidNavigationControl control, AndroidInputDecision decision,
        CancellationToken token)
    {
        var snapshot = Capture();
        if (snapshot?.Frame is null || LocateShowControl(snapshot, control) is not { } box || !TryPoint(snapshot, box, out var point))
        {
            run.Notes.Add($"{Quoted(control.Label)} was not found again, so it was not tapped.");
            return ShowTap.NotSent;
        }
        var reply = await SendAsync(snapshot, point, AndroidInvestigationInput.Tap,
            decision.Aimed(new AndroidPlannedTarget(control.Label, box, ShowControlBy)), token).ConfigureAwait(false);
        if (reply.Status != "dispatched" || reply.Started <= 0)
        {
            run.Notes.Add($"A tap on {Quoted(control.Label)} could not be sent: {InputProblem(reply.Status).TrimEnd('.')}.");
            return ShowTap.NotSent;
        }
        _lastAction = $"the tap on {Quoted(control.Label)}, for the slide show";
        if (ReferenceEquals(control, run.Show.Pause))
        {
            // Stopped or started again here: the show's own timing counts from this tap.
            run.LastMove = Math.Max(run.LastMove, reply.Started);
        }
        await _settle(token).ConfigureAwait(false);
        if (OtherClick(snapshot, reply.Started, control) is { } other)
        {
            run.Notes.Add(OtherClickNote(control, other));
            return ShowTap.Other;
        }
        return ShowTap.Control;
    }

    /// <summary>
    /// The app's Android click after <paramref name="started"/> on a node other than <paramref name="control"/>, when no
    /// click on the control itself came: the tap meant for the control went to another one. A click counts as the
    /// control's when its node holds the control's box, and is of the control's class where both are known, or when its
    /// text or description is the control's text, description or label. The box is the place tapped, the model's box
    /// trimmed to the control's node, so it lies inside the node's bounds without equalling them; and a toggle's click
    /// carries its words after the tap (Pause to Play), so its words alone cannot identify it. Null when no click came
    /// or one was the control's.
    /// </summary>
    private AndroidAccessibilityEvent? OtherClick(AndroidInteractionSnapshot before, long started, AndroidNavigationControl control)
    {
        var clicks = _signals.After(before.Cursor).Events.OfType<AndroidAccessibilityEvent>().Where(entry =>
            entry.EventTypeName == "TYPE_VIEW_CLICKED" && entry.PackageName == before.PackageName && entry.ReceivedPhoneNanoseconds >= started)
            .ToArray();
        return clicks.Length == 0 || clicks.Any(entry => IsControl(entry, control, before.App.Window.Bounds)) ? null : clicks[0];
    }

    internal static bool IsControl(AndroidAccessibilityEvent click, AndroidNavigationControl control, AndroidNodeBounds window)
    {
        bool Same(string? words) => words is { Length: > 0 } && new[] { control.Text, control.Description, control.Label }
            .Any(known => string.Equals(known?.Trim(), words.Trim(), StringComparison.OrdinalIgnoreCase));
        var source = click.Source;
        return (source is not null && AndroidInteractionInventory.Intersection(source.Bounds, window) is { } bounds &&
                AndroidInteractionInventory.Intersection(bounds, control.Box) == control.Box &&
                (control.ClassName is null || source.ClassName is null || source.ClassName == control.ClassName)) ||
            Same(source?.Text) || Same(source?.ContentDescription) || Same(string.Join(" ", click.Text)) || Same(click.ContentDescription);
    }

    internal static string OtherClickNote(AndroidNavigationControl control, AndroidAccessibilityEvent other)
    {
        var words = other.Source?.Text ?? other.Source?.ContentDescription ?? (other.Text.Count > 0 ? string.Join(" ", other.Text) : null) ??
            other.ContentDescription;
        var name = words is { Length: > 0 } ? $"\"{words.Trim()}\"" : "another control";
        return $"The tap meant for {Quoted(control.Label)} was sent, but Android reported a click on {name} (event {other.Index}), " +
            "not on that control, so it was not taken as a tap on it (observation from Android's click event).";
    }

    /// <summary>Taps the pause control again, as the screen was found, and checks by the picture that the show moves again.</summary>
    private async Task RestartShowAsync(SlideShowRun run, AndroidNavigationControl pause, IAndroidExplorerInputs modes, Action touched,
        CancellationToken token)
    {
        var restart = Decide(AndroidExplorerRecords.PuttingContentBack, AndroidExplorerRules.SlideShowRestarted, "to start the slide show again");
        touched();
        if (await modes.SetTalkBackAsync(false, Decide(AndroidExplorerRecords.PuttingContentBack, AndroidExplorerRules.ModesForRoute,
                "to start the slide show again with TalkBack off"), token).ConfigureAwait(false) is not null || Capture()?.Frame is not { } frame)
        {
            run.Notes.Add($"The recorder could not tap {Quoted(pause.Label)} again to start it moving again.");
            return;
        }
        var crop = AndroidInvestigationPictures.Pixels(frame, run.Region);
        // The picture, not Android's click, says whether the show moves again.
        if (await ShowControlTapAsync(run, pause, restart, token).ConfigureAwait(false) == ShowTap.NotSent)
        {
            return;
        }
        run.Paused = false;
        var wait = Math.Min(2 * run.Period + 1, 12);
        run.Notes.Add(await ChangedAsync(run, crop, wait, token).ConfigureAwait(false) ?
            $"Once its slides were investigated, the recorder tapped {Quoted(pause.Label)} again, and it moved again within " +
                $"{AndroidWindowAppearance.Seconds(wait)} (observation from the picture)." :
            $"Once its slides were investigated, the recorder tapped {Quoted(pause.Label)} again, but it had not moved again " +
                $"{AndroidWindowAppearance.Seconds(wait)} later (observation from the picture).");
    }

    /// <summary>The report's lines on one show's slides, for its parent screen's line in the navigation section.</summary>
    private static IReadOnlyList<string> ShowNotes(AndroidScreenNode parent, SlideShowRun run, IReadOnlyList<AndroidScreenNode> slides,
        AndroidInvestigationReport parentReport)
    {
        var investigated = slides.Count(slide => slide.Progress == AndroidScreenProgress.Investigated);
        var lines = new List<string>
        {
            $"{parent.Name}, slide show {run.Number} ({run.Item.Name}): each of its {slides.Count} slides is a child of {parent.Name}, " +
                $"investigated in the show's area with the model's proposals inside the area only; {investigated} of {slides.Count} " +
                "investigated (inference from the picture)."
        };
        if (run.Show.Steps.Count > 0)
        {
            var steps = run.Show.Steps.Select(step =>
            {
                var finding = parentReport.Findings.FirstOrDefault(entry => entry.Item.Boxes.Contains(step.Box) || entry.Item.Label == step.Label);
                var reach = finding is null ? "" : $" (on {parent.Name}: TalkBack swipe {Reach(finding.SwipeOutcome)}, Tab {Reach(finding.TabOutcome)})";
                return Quoted(step.Label) + reach;
            });
            lines.Add($"Controls taken to step its slides, because {parent.Name}'s direct tap on each was followed within 1 s by a slide " +
                $"change (observation; inference that they step it): {string.Join("; ", steps)}.");
            // What the recorder's own taps showed, once all its slides were shown: a control is said to step the slides only
            // when a tap of the recorder's moved the show to another slide.
            var labels = run.Show.Steps.Select(step => step.Label).Distinct().ToArray();
            var kept = run.Steps.Select(step => step.Label).ToHashSet();
            string Names(IEnumerable<string> names) => string.Join(" and ", names.Select(Quoted));
            var stepped = labels.Where(run.Used.Contains).ToArray();
            var then = stepped.Where(label => !kept.Contains(label)).ToArray();
            var dropped = labels.Where(label => !run.Used.Contains(label) && !kept.Contains(label)).ToArray();
            var open = labels.Where(label => !run.Used.Contains(label) && kept.Contains(label)).ToArray();
            var when = run.Checked ? "When the recorder showed its slides, or tapped its step controls once they were investigated," :
                "When the recorder showed its slides,";
            if (stepped.Length > 0)
            {
                lines.Add($"{when} a tap on {Names(stepped)} moved it to another slide (observation from the " +
                    "picture)" + (then.Length > 0 ? $"; a later tap on {Names(then)} did not, as noted below." : "."));
            }
            if (dropped.Length > 0)
            {
                lines.Add($"{when} {Names(dropped)} {(dropped.Length == 1 ? "was" : "were")} not seen to move " +
                    "it to another slide, so not taken to step it, as noted below.");
            }
            if (open.Length > 0)
            {
                lines.Add($"Whether {Names(open)} {(open.Length == 1 ? "steps" : "step")} its slides was not confirmed by a tap of the " +
                    "recorder's while its slides were shown" + (run.Checked ? " or when it tapped them once they were investigated." : "."));
            }
        }
        else
        {
            lines.Add("No control was seen to step its slides, so the recorder waited for the show to come round to each slide " +
                "(observation from the picture). Moving on a slide by swiping across it was not tried: the recorder has no swipe input.");
        }
        if (run.Waited && run.Show.Steps.Count > 0)
        {
            lines.Add("For some slides the step controls did not reach them, so the recorder waited for the show to come round.");
        }
        lines.AddRange(run.Notes);
        return lines;

        static string Reach(AndroidReachOutcome outcome) => outcome switch
        {
            AndroidReachOutcome.Reached => "reached it",
            AndroidReachOutcome.NotReached => "did not reach it",
            AndroidReachOutcome.ReachedHidden => "reached it only while not shown",
            AndroidReachOutcome.NotRun or AndroidReachOutcome.Skipped => "not run",
            _ => "unclear"
        };
    }

    private static string Quoted(string label) => $"\"{label}\"";

    private static string Plural(int count, string word) => count == 1 ? $"1 {word}" : $"{count} {word}s";
}
