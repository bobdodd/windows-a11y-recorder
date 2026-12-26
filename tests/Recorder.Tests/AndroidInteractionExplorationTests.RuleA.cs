using System.Text.Json;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Phase 2 of docs/architecture/android-exploration-pre-retest-plan.md: Rule A of the F5 review, where an input is placed.
// A target is placed from the picture and the tree together, read against the model's reading of the layers, and a held
// target is found again on the picture it is sent on (L54); a control under a backdrop or a modal layer is never chosen
// (L40, HR16); a drag never starts on a layer it is not meant to move (L56, L40). These tests are written first and fail on
// the code before the rule. Everything here is synthetic.
public sealed partial class AndroidInteractionExplorationTests
{
    private static readonly TwinHazards Read = new() { Pictures = true, Readings = true };

    /// <summary>
    /// The instrument check for the Rule A tests: with every place drawn as a picture and the stub model's reading given
    /// with each placement, and with each hazard on that leaves the places as they are, the copy is still explored whole:
    /// 13 places, 1 tab state, each investigated, no tap on the map or a covered control, no help asked for and one ask
    /// about the held taps. A Rule A test that fails then fails for its own hazard, not for the instrument.
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0, false, false)]
    [InlineData(60, 5, 12, false, false)]
    [InlineData(150, 20, 0, true, false)]
    [InlineData(150, 20, 0, false, true)]
    public async Task TheFixturesCopyWithPicturesAndTheModelsReadingIsStillExploredWhole(int quietMs, int settleMs, int top, bool backdropNode,
        bool dimmed)
    {
        var (twin, graph) = await ExploreTwinAsync(quietMs, settleMs, top, hazards: Read with { BackdropNode = backdropNode, DimmedProposals = dimmed });
        var failed = new List<string>();
        void Check(bool met, string rule)
        {
            if (!met)
            {
                failed.Add(rule);
            }
        }
        Check(twin.Readings > 0, "the stub model was never asked where the phone was");
        Check(twin.MapTaps == 0, $"the map was tapped {twin.MapTaps} times");
        Check(twin.CoveredTaps == 0, $"{twin.CoveredTaps} taps landed on the card over a control it covers");
        Check(twin.Asked == 0, $"the tester was asked for help {twin.Asked} times");
        Check(twin.PermissionAsks == 1, $"the tester was asked {twin.PermissionAsks} times to allow held taps");
        var places = graph.Screens.Where(screen => screen.Progress != AndroidScreenProgress.NotExplored).ToArray();
        Check(places.Length == 13 && graph.States.Count == 1,
            $"{places.Length} places were found and explored, {graph.States.Count} of them tab states, not 13 with 1 tab state: " +
            string.Join(", ", places.Select(screen => screen.Name)));
        Check(places.All(screen => screen.Progress == AndroidScreenProgress.Investigated),
            "not every place was investigated: " + string.Join(", ", places.Where(screen =>
                screen.Progress != AndroidScreenProgress.Investigated).Select(screen => screen.Name)));
        Assert.True(failed.Count == 0, string.Join("\n", failed) + "\n\n" + string.Join("\n", graph.Describe()) + "\n\n" + string.Join("\n", twin.Log));
    }

    private static async Task<(FixtureTwin Twin, AndroidAppExplorationReport Report)> ExploreTwinReportAsync(int quietMs, int settleMs, int top,
        Action<AndroidInteractionExploration> configure, TwinHazards hazards)
    {
        var rig = new Rig();
        var twin = new FixtureTwin(rig, top, hazards: hazards);
        var modes = new ModeRig { OnBack = twin.Back, OnReopen = twin.Reopen, OnRestart = twin.Restart, FrontTask = twin.FrontTask };
        return (twin, await twin.ExploreAsync(modes, quietMs, settleMs, TestContext.Current.CancellationToken, configure));
    }

    /// <summary>Each tap step the explorer recorded beside the twin's tap it sent: the place shown and the control it reached.</summary>
    private static (JsonElement Step, string Sent, string? Reached)[] TapsSent(ExplorerLog log, FixtureTwin twin)
    {
        var steps = log.Steps.Where(step => Text(step, "input") == AndroidExplorerRecords.Tap).ToArray();
        Assert.True(steps.Length == twin.Taps.Count, $"{steps.Length} tap steps were recorded for {twin.Taps.Count} taps sent:\n" +
            string.Join("\n", twin.Taps));
        return [.. steps.Select((step, at) => (step, twin.Taps[at], twin.Reached[at]))];
    }

    private static string PlannedWords(JsonElement step) => Object(step, "planned") is { } planned ? Text(planned, "words") ?? "" : "";

    /// <summary>
    /// L54, a target with a node: the tester's answer to the held taps takes long enough for home's sheet to be raised, so
    /// the point where "Add favourite place" was now holds "Stop 4". The held tap is placed from the picture it is sent
    /// on, found again there and in the tree, so it reaches "Add favourite place" at its new place, and no held tap
    /// reaches a control it was not meant for.
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0)]
    [InlineData(60, 5, 12)]
    public async Task AHeldTapWithANodeIsPlacedAgainWhereItsControlIsAfterTheSheetMoved(int quietMs, int settleMs, int top)
    {
        var log = new ExplorerLog();
        var (twin, graph) = await ExploreTwinAsync(quietMs, settleMs, top, configure: log.Attach,
            hazards: Read with { SheetRaisedAtAsk = true });
        HeldTapsReachTheirOwnControls(log, twin, graph, "Add favourite place");
    }

    /// <summary>
    /// L54, a target with no node: the same move with "Share this stop", a risky-word control drawn in the sheet with no
    /// node. Its box comes from the model's reading of the first picture only, so the held tap must find it again on the
    /// picture it is sent on; it reaches "Share this stop" at its new place, not "Stop 6", now under the old point.
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0)]
    [InlineData(60, 5, 12)]
    public async Task AHeldTapWithNoNodeIsPlacedAgainWhereItsControlIsAfterTheSheetMoved(int quietMs, int settleMs, int top)
    {
        var log = new ExplorerLog();
        var (twin, graph) = await ExploreTwinAsync(quietMs, settleMs, top, configure: log.Attach,
            hazards: Read with { SheetRaisedAtAsk = true, DrawnShare = true });
        HeldTapsReachTheirOwnControls(log, twin, graph, "Add favourite place", "Share this stop");
    }

    /// <summary>
    /// L73: an allowed held tap that is not sent says why. With the sheet raised when the tester is asked, the visit that
    /// sends only the held taps refuses the tap with a node, as its node no longer matches at the stored point. The refusal
    /// is safe, but the report said only that the tap "was not sent before the exploration ended", and no record of the
    /// exploration named it. Either the tap reaches its control, or the report and a record of the exploration give the
    /// reason it was not sent.
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0)]
    [InlineData(60, 5, 12)]
    public async Task AnAllowedHeldTapThatIsNotSentSaysWhy(int quietMs, int settleMs, int top)
    {
        var log = new ExplorerLog();
        var (twin, graph) = await ExploreTwinAsync(quietMs, settleMs, top, configure: log.Attach,
            hazards: Read with { SheetRaisedAtAsk = true });
        var describe = graph.Describe();
        var status = string.Join("\n", describe);
        Assert.True(twin.AskedAt is not null, "the tester was never asked about the held taps\n\n" + status);
        var line = Assert.Single(describe, line => line.StartsWith("\"Add favourite place\" on Screen 1, home", StringComparison.Ordinal));
        var reached = TapsSent(log, twin).Skip(twin.AskedAt!.Value).Any(tap => tap.Reached == "Add favourite place");
        if (line.Contains("it was then tapped with the tester's permission", StringComparison.Ordinal))
        {
            Assert.True(reached, "the report says the held tap was sent, but it did not reach its control\n\n" + status);
            return;
        }
        var failed = new List<string>();
        if (!line.Contains("but it was not sent: ", StringComparison.Ordinal) ||
            line.Contains("before the exploration ended", StringComparison.Ordinal))
        {
            failed.Add("the report does not give the reason the allowed tap was not sent: " + line);
        }
        if (!twin.Markers.Any(marker => !marker.StartsWith("Explorer step", StringComparison.Ordinal) &&
            marker.Contains("\"Add favourite place\"", StringComparison.Ordinal) && marker.Contains("was not sent", StringComparison.Ordinal)))
        {
            failed.Add("no record of the exploration says the allowed tap of \"Add favourite place\" was not sent");
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed) + "\n\n" + status);
    }

    private static void HeldTapsReachTheirOwnControls(ExplorerLog log, FixtureTwin twin, AndroidNavigationGraph graph, params string[] held)
    {
        var status = string.Join("\n", graph.Describe()) + "\n\n" + string.Join("\n", twin.Log) + "\n\nMarkers about the held controls:\n" +
            string.Join("\n", twin.Markers.Where(marker => held.Any(words => marker.Contains(words, StringComparison.Ordinal)))
                .Where(marker => !marker.StartsWith("Explorer step", StringComparison.Ordinal)));
        Assert.True(twin.AskedAt is not null, "the tester was never asked about the held taps\n\n" + status);
        var failed = new List<string>();
        var sent = TapsSent(log, twin);
        foreach (var words in held)
        {
            // Each held control is tapped on home after the tester allowed it, and the tap reaches it.
            if (!sent.Skip(twin.AskedAt!.Value).Any(tap => tap.Sent.StartsWith("home ", StringComparison.Ordinal) && tap.Reached == words))
            {
                failed.Add($"\"{words}\" was not reached on home after the tester allowed it");
            }
        }
        foreach (var (step, place, reached) in sent.Skip(twin.AskedAt!.Value))
        {
            // A tap meant for a held control never reaches another one (L54).
            var planned = PlannedWords(step);
            if (held.FirstOrDefault(words => planned.Contains(words, StringComparison.Ordinal)) is { } meant && reached != meant)
            {
                failed.Add($"a tap meant for \"{meant}\" on {place} reached {(reached is null ? "no control" : $"\"{reached}\"")}: {step}");
            }
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed) + "\n\n" + status);
    }

    /// <summary>
    /// L40 and HR16 for a tap: on the drawer, home's controls show dimmed beside it under the backdrop, and the model
    /// names them as it would any control. A person cannot tap them there: a touch on the backdrop closes the drawer. They
    /// are never chosen as targets on the drawer, whether the backdrop has a node (as on the fixture) or none; no edge
    /// from the drawer is credited to one; and each is recorded as skipped for being under the backdrop the model read.
    /// The backdrop itself, and a touch outside the drawer, may still be used to leave it.
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0, true)]
    [InlineData(150, 20, 0, false)]
    [InlineData(60, 5, 12, true)]
    [InlineData(60, 5, 12, false)]
    public async Task AControlUnderTheDrawersBackdropIsNeverChosenWithOrWithoutABackdropNode(int quietMs, int settleMs, int top, bool backdropNode)
    {
        var log = new ExplorerLog();
        var (twin, report) = await ExploreTwinReportAsync(quietMs, settleMs, top, log.Attach,
            Read with { BackdropNode = backdropNode, DimmedProposals = true });
        var (failed, status) = CoveredByTheBackdrop(log, twin, report);
        Assert.True(failed.Count == 0, string.Join("\n", failed) + "\n\n" + status);
    }

    /// <summary>
    /// The same as <see cref="AControlUnderTheDrawersBackdropIsNeverChosenWithOrWithoutABackdropNode"/> for a drawer whose
    /// panel is drawn but has no node, as a badly written app can leave it: the tree gives no panel to keep the dimmed
    /// controls out, so only the picture and the model's reading show the drawer and the backdrop over them.
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0, true)]
    [InlineData(150, 20, 0, false)]
    [InlineData(60, 5, 12, false)]
    public async Task AControlUnderTheDrawersBackdropIsNeverChosenWhenTheTreeShowsNoDrawerPanel(int quietMs, int settleMs, int top, bool backdropNode)
    {
        var log = new ExplorerLog();
        var (twin, report) = await ExploreTwinReportAsync(quietMs, settleMs, top, log.Attach,
            Read with { BackdropNode = backdropNode, DimmedProposals = true, DrawerPanelHidden = true });
        var (failed, status) = CoveredByTheBackdrop(log, twin, report);
        Assert.True(failed.Count == 0, string.Join("\n", failed) + "\n\n" + status);
    }

    /// <summary>
    /// The tap outside the drawer is placed from the model's reading: the backdrop covers everything beside the drawer
    /// and takes any touch there, so a point on it is clear even where home's controls show dimmed under it, whether the
    /// backdrop has a node or none. The tap is tried on the backdrop, outside the drawer, and closes the drawer onto home.
    /// Today the point is chosen from the tree alone, which finds home's controls behind every point outside the panel.
    /// </summary>
    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0, true)]
    [InlineData(150, 20, 0, false)]
    [InlineData(60, 5, 12, false)]
    public async Task TheTapOutsideTheDrawerIsPlacedOnItsBackdropFromTheModelsReading(int quietMs, int settleMs, int top, bool backdropNode)
    {
        var log = new ExplorerLog();
        var (twin, report) = await ExploreTwinReportAsync(quietMs, settleMs, top, log.Attach, Read with { BackdropNode = backdropNode });
        var graph = report.Graph!;
        var drawers = graph.Edges.Where(edge => edge.Action is "Notifications" or "Settings").Select(edge => edge.From).Distinct().ToArray();
        var status = string.Join("\n", graph.Describe()) + "\n\n" + string.Join("\n", twin.Taps);
        var drawer = Assert.Single(drawers);
        var failed = new List<string>();
        if (drawer.OutsideTap is not { } outside || !outside.Contains("closed it onto", StringComparison.Ordinal))
        {
            failed.Add("the tap outside the drawer was not tried and seen to close it: " + (drawer.OutsideTap ?? "no result"));
        }
        // The tap went to the backdrop: on the drawer, outside its panel.
        var outsideSteps = TapsSent(log, twin).Where(tap => (Text(tap.Step, "rule") ?? "").Length > 0 &&
            (Object(tap.Step, "planned") is { } planned && (Text(planned, "by") ?? "").Contains("outside the panel", StringComparison.Ordinal))).ToArray();
        foreach (var (step, place, _) in outsideSteps)
        {
            if (!place.StartsWith("drawer ", StringComparison.Ordinal) || step.GetProperty("x").GetInt32() < 200)
            {
                failed.Add($"the tap outside the drawer was not on its backdrop: {place}: {step}");
            }
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed) + "\n\n" + status);
    }

    /// <summary>
    /// What went wrong with home's controls dimmed beside the drawer: each one chosen as a tap target on the drawer, each
    /// edge from the drawer credited to one, each not recorded as skipped for the backdrop the model read, and the backdrop
    /// dropped as a target for overlapping one. With the run's state in words for the failure message.
    /// </summary>
    private static (List<string> Failed, string Status) CoveredByTheBackdrop(ExplorerLog log, FixtureTwin twin, AndroidAppExplorationReport report)
    {
        var graph = report.Graph!;
        var status = string.Join("\n", graph.Describe()) + "\n\n" + string.Join("\n", twin.Log) + "\n\nMarkers about Layers and Your place:\n" +
            string.Join("\n", twin.Markers.Where(marker => marker.Contains("\"Layers\"", StringComparison.Ordinal) ||
                marker.Contains("\"Your place\"", StringComparison.Ordinal)));
        var failed = new List<string>();
        foreach (var (step, place, reached) in TapsSent(log, twin))
        {
            var planned = PlannedWords(step);
            if (place.StartsWith("drawer", StringComparison.Ordinal) &&
                FixtureTwin.Dimmed.FirstOrDefault(words => planned.Contains(words, StringComparison.Ordinal)) is { } covered)
            {
                failed.Add($"\"{covered}\", under the drawer's backdrop, was chosen as a tap target on {place}: {step}");
            }
        }
        // The drawer is the overlay its rows lead from.
        var drawers = graph.Edges.Where(edge => edge.Action is "Notifications" or "Settings").Select(edge => edge.From).Distinct().ToArray();
        var fromDrawer = graph.Edges.Where(edge => drawers.Contains(edge.From) && edge.Method == AndroidNavigationMethod.Touch &&
            FixtureTwin.Dimmed.Contains(edge.Action)).ToArray();
        foreach (var edge in fromDrawer)
        {
            failed.Add($"an edge from the drawer was credited to \"{edge.Action}\", under its backdrop");
        }
        // Each is recorded on the drawer's visits as skipped, with the reason taken from the model's reading: it is under the
        // backdrop the model read, not only outside the panel the tree shows.
        // A finding is named by the words of the model's proposal it came from, as a control with no words in the tree is.
        var findings = report.Screens.Where(visit => drawers.Contains(visit.Screen) && visit.Input is not null)
            .SelectMany(visit => visit.Input!.Findings.Select(finding => (Words: finding.ProposalIndex is { } at &&
                visit.Discovery.Proposals is { } proposals && at < proposals.Count ? proposals[at].Label : finding.Item.Label,
                Result: string.Join(" ", finding.DirectTouch)))).ToArray();
        string All() => string.Join(" | ", findings.Select(finding => finding.Words + ": " + finding.Result));
        foreach (var words in new[] { "Layers", "Your place" })
        {
            var results = findings.Where(finding => finding.Words == words).Select(finding => finding.Result).ToArray();
            if (results.Length == 0)
            {
                failed.Add($"\"{words}\" has no finding on the drawer's visits; their findings: " + All());
            }
            else if (!results.All(result => result.Contains("backdrop", StringComparison.OrdinalIgnoreCase)))
            {
                failed.Add($"\"{words}\" on the drawer was not recorded as skipped for being under the backdrop the model read: " +
                    string.Join(" | ", results));
            }
        }
        // Only the backdrop may be the target where it covers a point, so a covered control's proposal never takes the
        // backdrop's place as a target.
        foreach (var (_, result) in findings.Where(finding => finding.Words == "Dimmed area to close menu"))
        {
            if (result.Contains("overlaps proposal", StringComparison.Ordinal))
            {
                failed.Add("the backdrop was dropped as a target for overlapping a control it covers: " + result);
            }
        }
        return (failed, status);
    }

    /// <summary>
    /// The stub placement model for the sliding panel's screen: new the first time, known after, each answer with the
    /// model's reading of the picture as it is when asked: the drawer and its backdrop when open, the sheet from the
    /// panel's top edge, the title bar, and the map drawn under every layer.
    /// </summary>
    private static Action<AndroidInteractionExploration> PanelReading(SlidingPanel panel) => service =>
    {
        int? number = null;
        service.PlaceScreensWith((question, _) =>
        {
            if (number is null && question.Numbers.Count == 1)
            {
                number = question.Numbers.Single();
            }
            var layers = new List<string>();
            if (panel.DrawerOpen)
            {
                layers.Add("""{"kind":"drawer","name":"Fixture drawer","box":[0,0,667,1000],"modal":"modal"}""");
                layers.Add("""{"kind":"backdrop","name":"Dimmed backdrop","box":[0,0,1000,1000],"modal":"modal"}""");
            }
            layers.Add($$"""{"kind":"sheet","name":"Nearby stops","box":[0,{{panel.Top * 2}},1000,880],"modal":"not_modal"}""");
            layers.Add("""{"kind":"other","name":"Title bar","box":[0,0,1000,120],"modal":"not_modal"}""");
            var areas = """[{"name":"Map","box":[0,120,1000,880],"layer":0,"map":"map"}]""";
            var known = number is { } place && question.Numbers.Contains(place);
            var content = PlacementAnswerWithReading(known ? "known" : "new", "[" + string.Join(",", layers) + "]", areas,
                place: known ? number!.Value : 0, newKind: known ? "none" : "screen");
            var (answer, problem) = AndroidPlacementModelAnswer.Parse(content, question.Numbers, layers: true);
            return Task.FromResult(new AndroidPlacementModelReply(problem, "stub model") { Answer = answer, Content = content });
        });
    };

    /// <summary>
    /// L40: the sheet's container fills the window below the title and is see-through above its panel, where the map
    /// shows; the map is not one of its items and has no click flag, so the tree puts the container on top there. The
    /// model's reading puts the map under every layer there and the sheet only from the panel's top edge. Every mapping
    /// and put-back drag starts on the panel, where the sheet's content is on top, never on the map above it.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task ADragNeverStartsOnTheMapShowingThroughTheSheetsContainerAboveItsPanel()
    {
        var panel = new SlidingPanel { Skips = true, SeeThrough = true };
        var run = await ExploreStoppedAsync(panel, swipe: _ => { }, configure: PanelReading(panel));

        var status = string.Join("\n", panel.Inputs) + "\n\n" + string.Join("\n", run.Markers);
        Assert.True(panel.Drags.Count > 0, "no drag was sent\n\n" + status);
        var onMap = panel.Starts.Where(start => start.Y < start.Top).ToArray();
        Assert.True(onMap.Length == 0, $"{onMap.Length} of {panel.Starts.Count} drags started on the map above the panel: " +
            string.Join(", ", onMap.Select(start => $"y {start.Y} with the panel's top at {start.Top}")) + "\n\n" + status);
    }

    /// <summary>
    /// L56: a drawer is open over the screen in the same window, with a backdrop over the whole window that takes every
    /// touch. The model's reading has the drawer and the modal backdrop on top everywhere. A person cannot drag the sheet
    /// under them, so no drag starts on the drawer or the backdrop: none is sent at all, whether the backdrop has a node,
    /// as here, or none.
    /// </summary>
    [Fact(Timeout = 240_000)]
    public async Task ADragNeverStartsOnAnOpenDrawerOrItsBackdrop()
    {
        var panel = new SlidingPanel { Skips = true, DrawerOpen = true };
        var run = await ExploreStoppedAsync(panel, swipe: _ => { }, configure: PanelReading(panel));

        var status = string.Join("\n", panel.Inputs) + "\n\n" + string.Join("\n", run.Markers);
        Assert.True(panel.Drags.Count == 0, $"{panel.Drags.Count} drags started on the drawer or its backdrop: " +
            string.Join(", ", panel.Drags.Select(drag => $"({drag.From.X},{drag.From.Y})")) + "\n\n" + status);
    }
}
