using System.Collections;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// The state an exploration saves at its end, however it ends, reads back with every field it held, its visits too; a
/// state that cannot be read whole is refused with the reason; and a run in a later recording carries the same
/// exploration on: it does no finished work again, a stopped screen does only what it had not reached, and the report
/// holds every recording's results, each later visit naming its recording.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    private static string RecordingFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "recorder-continue-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static FakeApp ThreeScreens(FakeApp app)
    {
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"), ("other", "Fixture open other", "other"));
        app.Add("detail", 30, Viewport, null, "home", ("stay", "Fixture detail stays", null), ("up", "Fixture return home", "home"));
        app.Add("other", 32, Viewport, null, "home", ("still", "Fixture other stays", null));
        app.Show("home");
        return app;
    }

    [Fact]
    public async Task AFinishedRunSavesItsStateAndTheStateReadsBackWithEveryField()
    {
        var (_, app, service, _) = ExplorationRig();
        ThreeScreens(app);
        var recording = RecordingFolder();
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken, saveIn: recording);

        Assert.StartsWith("Exploration finished", report.Status, StringComparison.Ordinal);
        Assert.Contains("saved", report.Status, StringComparison.Ordinal);
        Assert.True(AndroidSavedExploration.IsSavedIn(recording));
        var held = service.Saved!;
        Assert.Same(report.Graph, held.Graph);
        Assert.Null(held.Interrupted);
        var loaded = AndroidSavedExploration.Load(recording);
        Assert.Equal(Path.GetFileName(recording), loaded.Recording);
        Same(held, loaded, "state", new Dictionary<object, object>(ReferenceEqualityComparer.Instance));
        Assert.Empty(loaded.TestedAgain());
        // Every visit is saved, in the report's order, each naming the recording it was made in.
        Assert.Equal(report.Screens.Select(visit => visit.Screen.Number), loaded.Order.Select(node => node.Number));
        Assert.All(loaded.Visits.Values, visit => Assert.Equal(Path.GetFileName(recording), visit.Recording));
        Assert.All(loaded.Visits.Values, visit => Assert.NotNull(visit.Input));
        Assert.Equal([Path.GetFileName(recording)], loaded.Recordings);
    }

    [Fact]
    public void PicturesTuplesDictionariesAndSetsReadBackAsTheyWere()
    {
        var graph = new AndroidNavigationGraph(Signature("home"), "Fixture home");
        var detail = graph.Make(Signature("detail"), "Fixture detail");
        detail.Progress = AndroidScreenProgress.PartlyInvestigated;
        var rgb = new byte[7 * 5 * 3];
        new Random(4).NextBytes(rgb);
        var picture = new AndroidLivePreviewFrame(3, 7, 5, rgb) { PhoneNanoseconds = Started };
        var place = new AndroidPlace { Number = 1, Kind = AndroidPlaceKind.Screen, KindReason = "Fixture reason", Picture = picture };
        var second = new AndroidPlace { Number = 2, Kind = AndroidPlaceKind.Screen, KindReason = "Fixture reason", Picture = picture };
        var held = new AndroidSavedExploration
        {
            Package = "fixture.app", Recording = "fixture-recording", Recordings = ["fixture-earlier", "fixture-recording"], Ended = "stopped",
            Graph = graph, Interrupted = detail,
            Failures = new() { [detail] = 2 }, Places = [place, second], LastScreen = second,
            PlaceNodes = new() { [place] = (graph.Home, null), [second] = (detail, "Fixture tab") },
            PlaceTabs = new() { [(second, "Fixture tab")] = detail },
            NodePlaces = new() { [graph.Home] = place, [detail] = second },
            PutBack = [(detail, "Fixture content", AndroidScreenProgress.Investigated, AndroidInvestigationPasses.None)],
            PutBackFailed = [(graph.Home, "Fixture content")],
            ValueControls = new(StringComparer.OrdinalIgnoreCase) { "Fixture control" }
        };
        var recording = RecordingFolder();
        AndroidSavedExploration.Save(recording, held);

        // One picture shared by two places is written once and read back as one picture.
        Assert.Single(Directory.GetFiles(Path.Combine(AndroidSavedExploration.FolderOf(recording), "pictures")));
        var loaded = AndroidSavedExploration.Load(recording);
        Same(held, loaded, "state", new Dictionary<object, object>(ReferenceEqualityComparer.Instance));
        Assert.Same(loaded.Places[0].Picture, loaded.Places[1].Picture);
        Assert.Same(loaded.ValueControls.Comparer, StringComparer.OrdinalIgnoreCase);
        Assert.Equal([detail.Number], loaded.TestedAgain().Select(node => node.Number));
    }

    private sealed record ReadOnlyViews(IReadOnlyList<string> List, IReadOnlyDictionary<string, int> Map, IReadOnlySet<string> Set);

    [Fact]
    public void ReadOnlyViewsOverCollectionsReadBackAsTheyWere()
    {
        // A read-only view, as List.AsReadOnly makes, is saved as what it shows and read back as the same kind of view,
        // comparing as the collection it showed did.
        var held = new ReadOnlyViews(new List<string> { "Fixture first", "Fixture second" }.AsReadOnly(),
            new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["Fixture key"] = 3 }),
            new ReadOnlySet<string>(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Fixture member" }));
        var written = new AndroidSavedFields.Writer(_ => throw new InvalidOperationException("no pictures")).Write(held);
        var saved = JsonNode.Parse(written.ToJsonString())!.AsObject();
        var loaded = new AndroidSavedFields.Reader(saved, _ => throw new InvalidOperationException("no pictures")).Read<ReadOnlyViews>();

        Same(held, loaded, "views", new Dictionary<object, object>(ReferenceEqualityComparer.Instance));
        Assert.IsType<ReadOnlyCollection<string>>(loaded.List);
        Assert.IsType<ReadOnlyDictionary<string, int>>(loaded.Map);
        Assert.IsType<ReadOnlySet<string>>(loaded.Set);
        Assert.Equal(3, loaded.Map["FIXTURE KEY"]);
        Assert.Contains("FIXTURE MEMBER", loaded.Set);
    }

    [Fact]
    public async Task AScreenThatScrollsSavesItsStateAndTheStateReadsBack()
    {
        // Mapping a screen keeps each scroll step's tree as the live feed gave it, in read-only views; the state still
        // saves and reads back whole, as the explorer's state does for a screen that does not scroll.
        var list = new ScrollingList(items: 30) { Offset = 380 };
        var service = list.Build();
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started)),
            () => modes, _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        var recording = RecordingFolder();

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (_, _) => Task.FromResult(new AndroidScreenDiscovery([], null, null)),
            (_, _, _) => Task.FromResult<AndroidProposalTreeReport?>(null), (_, _) => Task.FromResult(false), list.Rig.Marker, null,
            TestContext.Current.CancellationToken, saveIn: recording));

        var map = Assert.IsType<AndroidScreenMap>(Assert.Single(report.Screens).Map);
        Assert.Contains(map.Pieces, piece => piece.Shot?.Tree.Windows is ReadOnlyCollection<AndroidLiveWindowSnapshot>);
        Assert.True(AndroidSavedExploration.IsSavedIn(recording), report.Status);
        Assert.Contains("saved", report.Status, StringComparison.Ordinal);
        var loaded = AndroidSavedExploration.Load(recording);
        Same(service.Saved!, loaded, "state", new Dictionary<object, object>(ReferenceEqualityComparer.Instance));
    }

    [Fact]
    public void APictureReadsBackFromItsPngAsItWasWritten()
    {
        var rgb = new byte[33 * 17 * 3];
        new Random(9).NextBytes(rgb);
        var png = PngWriter.Encode(33, 17, rgb);
        var (width, height, back) = PngReader.Decode(png);

        Assert.Equal((33, 17), (width, height));
        Assert.Equal(rgb, back);
    }

    [Fact]
    public void EveryFieldOfThePlacesIsSavedOrNamedAsLeftOut()
    {
        // A field added to these types must be saved with the state or named here as left out of it, on purpose.
        AssertFields(typeof(AndroidExplorerPlaces),
        [
            "nodes", "tabs", "places", // saved, as PlaceNodes, PlaceTabs and NodePlaces
            "<Host>k__BackingField", // its resolver's places are saved, below
            "graph", "package", "marker", "tag", "observe", "name", "placed", "capture", // given again by the continued run
            "unnamed", "latest", "<Last>k__BackingField" // left out: this run's waiting names and last placement
        ]);
        AssertFields(typeof(AndroidPlacementResolver),
        [
            "places", "lastScreen", // saved, as Places and LastScreen
            "<appPackage>P", "<settings>P" // given again by the continued run
        ]);
        AssertFields(typeof(AndroidPlacementHost),
        [
            "resolver", // saved, above
            "<appPackage>P", "<settings>P", "<senses>P", "<Report>k__BackingField", // given again by the continued run
            "last", "<Asked>k__BackingField", "<Reused>k__BackingField" // left out: this run's last answer and counts
        ]);
    }

    [Fact]
    public void EveryFieldOfTheExplorerThatOutlivesAScreenIsSavedOrNamedAsLeftOut()
    {
        // A field added to the explorer must be saved with the state, given again by the run that carries the exploration
        // on, or named here as that run's own, on purpose; a field kept across screens and not saved would be lost.
        AssertFields(typeof(AndroidInteractionExploration),
        [
            // Saved: values put back or not, content moves back left, value controls, slide shows' runs and notes, and the
            // places (above).
            "_putBack", "_putBackFailed", "_movedBackTo", "_valueControls", "_slideRuns", "_noted", "_places",
            // Given again by the run that carries on: the phone, the model's questions, the timeline and the settings.
            "_exploreModes", "_exploreRematch", "_judgeFocusWith", "_judgeMovingWith", "_judgePickerWith", "_placeWith", "_placementSettings",
            "_placementWait", "_findControlWith", "_explorerNow", "_explorerWrite", "_requestTrees", "_preview", "_tree",
            "_signals", "_ready", "_input", "_displayAt", "_dispatch", "_settle", "_investigationDispatch", "_investigationSwipe",
            "_investigationModes", "_investigationSupported", "_modeSettle", "_motionSettle", "_quietWatch", "_watchWait",
            "_toastWait", "_messageTimeout", "_toastWaitCap", "_speech", "_talkBackActions", "_scroll", "_drag", "_softKeyboard", "_askList",
            "_readTouch", "_understand", "_unknownGate", "_placementSkew", "<RelocationSettings>k__BackingField",
            // That run's own: whether a run is going, the state it saved, its recording's name and timeline, the latest
            // reading its steps name and each place's last one, and what it tells the tester first, given again when a new
            // recording starts on the first screen.
            "_exploring", "<Saved>k__BackingField", "_recordingName", "_explorerSteps", "_explorerPlace", "_explorerReading", "_explorerSeen",
            "_explorerByPlace", "_unknownActivity",
            "_setupWindow",
            // That run's own: the ways off places that failed, tried again once by a run that carries on, and whether one
            // turned TalkBack off.
            "_waysOffFailed", "_waysOffTouchedModes",
            // That run's own: the phone's touch timing, read again once by each run.
            "_touch", "_touchRead",
            // Each investigation's own, cleared as it begins: its taps, TalkBack spans, input times, values and keyboard.
            "_probing", "_investigating", "_activating", "_lastInputAt", "_pass", "_talkBackOn", "_taps", "_tapControls",
            "_lastTap", "_tapBeforeStop", "_inputTimes", "_lastAction", "_lastWay", "_values", "_recheckedTree",
            "_keyboardModes", "_keyboardWindows", "_keyboardAtStart", "_keyboardNotes", "_keyboardHandled",
            "_keyboardHidden", "_keyboardHiddenNote", "_windowGapsAtStart",
            // Each mapping's own: its steps, panels, drags, the reading its last drag start was checked with, and the screen
            // shown as it began.
            "_layoutCheck", "_parts", "_unlisted", "_panelCheck", "_stepBefore", "_lastRead", "_openedPanel", "_firstSeen",
            "_panelAxis", "_heldDrags", "_dragReading", "_listReturnSteps", "_setupStep", "_shownAtStart", "_dragsOff", "_measuredOff",
            // Each put back's or slide show visit's own: the value being put back and the parent's watch.
            "_puttingBack", "_valueRestored", "_lastWatch"
        ]);
    }

    private static void AssertFields(Type type, string[] known)
    {
        var names = AndroidSavedFields.Fields(type).Select(field => field.Name).Order(StringComparer.Ordinal);
        Assert.Equal(string.Join(", ", known.Order(StringComparer.Ordinal)), string.Join(", ", names));
    }

    [Fact]
    public void ADelegateIsNotSavedAndItsPlaceIsNamed()
    {
        var writer = new AndroidSavedFields.Writer(_ => "picture");
        var error = Assert.Throws<NotSupportedException>(() => writer.Write(new HoldsADelegate()));
        Assert.Contains(nameof(HoldsADelegate.Called), error.Message, StringComparison.Ordinal);
    }

    private sealed class HoldsADelegate
    {
        public Action Called { get; } = () => { };
    }

    [Fact]
    public void AStateThatCannotBeReadWholeIsRefusedWithTheReason()
    {
        var empty = RecordingFolder();
        Assert.Contains("no saved exploration state", Refused(empty), StringComparison.Ordinal);

        var recording = SavedTwoScreens();
        var folder = AndroidSavedExploration.FolderOf(recording);
        var state = Path.Combine(folder, "state.json");
        var text = File.ReadAllText(state);

        File.WriteAllText(state, text[..(text.Length / 2)]);
        Assert.Contains("not whole JSON", Refused(recording), StringComparison.Ordinal);

        var other = JsonNode.Parse(text)!.AsObject();
        other["format"] = AndroidSavedExploration.Format + 1;
        File.WriteAllText(state, other.ToJsonString());
        Assert.Contains($"form {AndroidSavedExploration.Format + 1}", Refused(recording), StringComparison.Ordinal);

        // A state saved before visits were kept is refused with that reason, so its screens are not reported as untested.
        other["format"] = 1;
        File.WriteAllText(state, other.ToJsonString());
        Assert.Contains("kept no screen's results", Refused(recording), StringComparison.Ordinal);

        // So is one saved before screens kept whether their testing was cut short, so none is marked investigated wrongly.
        other["format"] = 2;
        File.WriteAllText(state, other.ToJsonString());
        Assert.Contains("did not keep which screens had testing cut short", Refused(recording), StringComparison.Ordinal);

        File.WriteAllText(state, text.Replace("\"Investigated\"", "\"Fixture progress\"", StringComparison.Ordinal));
        Assert.Contains("Fixture progress", Refused(recording), StringComparison.Ordinal);

        File.WriteAllText(state, text);
        Assert.NotNull(AndroidSavedExploration.Load(recording));
        File.Delete(Directory.GetFiles(Path.Combine(folder, "pictures"))[0]);
        Assert.Contains("picture", Refused(recording), StringComparison.Ordinal);
    }

    private static string SavedTwoScreens()
    {
        var graph = new AndroidNavigationGraph(Signature("home"), "Fixture home");
        graph.Make(Signature("detail"), "Fixture detail");
        graph.Home.Progress = AndroidScreenProgress.Investigated;
        var picture = new AndroidLivePreviewFrame(1, 4, 4, new byte[4 * 4 * 3]);
        var recording = RecordingFolder();
        AndroidSavedExploration.Save(recording, new()
        {
            Package = "fixture.app", Recording = Path.GetFileName(recording), Recordings = [Path.GetFileName(recording)], Ended = "finished",
            Graph = graph,
            Places = [new AndroidPlace { Number = 1, Kind = AndroidPlaceKind.Screen, KindReason = "Fixture reason", Picture = picture }]
        });
        return recording;
    }

    [Fact]
    public void AStateWithTestingLeftOnAScreenWhoseVisitItLacksIsRefused()
    {
        var graph = new AndroidNavigationGraph(Signature("home"), "Fixture home");
        var detail = graph.Make(Signature("detail"), "Fixture detail");
        detail.Progress = AndroidScreenProgress.PartlyInvestigated;
        detail.Pending = new HashSet<int> { 1 };
        var recording = RecordingFolder();
        AndroidSavedExploration.Save(recording, new()
        {
            Package = "fixture.app", Recording = Path.GetFileName(recording), Recordings = [Path.GetFileName(recording)], Ended = "stopped",
            Graph = graph
        });

        var reason = Refused(recording);
        Assert.Contains("not whole", reason, StringComparison.Ordinal);
        Assert.Contains(detail.Name, reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNewestRecordingThatSavedAStateIsTheOneCarriedOn()
    {
        var oldest = SavedTwoScreens();
        var newer = SavedTwoScreens();
        var unsaved = RecordingFolder();
        var missing = Path.Combine(Path.GetTempPath(), "recorder-continue-" + Guid.NewGuid().ToString("N"));

        Assert.Equal(newer, AndroidSavedExploration.NewestIn([oldest, newer, unsaved, missing]));
        Assert.Equal(oldest, AndroidSavedExploration.NewestIn([newer, oldest]));
        Assert.Null(AndroidSavedExploration.NewestIn([unsaved, missing]));
        Assert.Null(AndroidSavedExploration.NewestIn([]));
    }

    [Fact]
    public void TheLookupNamesTheProjectAndWhatEachRecordingHeld()
    {
        var saved = SavedTwoScreens();
        var removed = SavedTwoScreens();
        AndroidSavedExploration.Remove(removed, DateTimeOffset.UnixEpoch);
        var unsaved = RecordingFolder();
        var missing = Path.Combine(Path.GetTempPath(), "recorder-continue-" + Guid.NewGuid().ToString("N"));
        var current = RecordingFolder();
        static string Name(string folder) => Path.GetFileName(folder);

        var lookup = AndroidSavedExploration.Lookup("Fixture project", [saved, removed, unsaved, missing, current], current);

        Assert.StartsWith("Explore app looked for a saved exploration in project \"Fixture project\", whose catalog lists 5 recordings, " +
            "in the order they were made: ", lookup, StringComparison.Ordinal);
        Assert.Contains($"{Name(saved)}: a saved state;", lookup, StringComparison.Ordinal);
        Assert.Contains($"{Name(removed)}: a saved state, removed from the exploration;", lookup, StringComparison.Ordinal);
        Assert.Contains($"{Name(unsaved)}: no saved exploration state;", lookup, StringComparison.Ordinal);
        Assert.Contains($"{Name(missing)}: its folder is not in the recordings folder, so it could not be looked in;", lookup,
            StringComparison.Ordinal);
        Assert.EndsWith($"{Name(current)}: the recording in progress, left out.", lookup, StringComparison.Ordinal);
        Assert.Equal("Explore app looked for a saved exploration in this project, whose catalog lists no recordings.",
            AndroidSavedExploration.Lookup(null, [], current));
        Assert.Contains("lists 1 recording, in", AndroidSavedExploration.Lookup(null, [saved], null), StringComparison.Ordinal);
    }

    private static string Refused(string recording) =>
        Assert.Throws<AndroidSavedStateException>(() => AndroidSavedExploration.Load(recording)).Message;

    [Fact]
    public async Task AStoppedScreenKeepsWhatItTestedAndTheNextRecordingDoesOnlyWhatWasLeft()
    {
        var token = TestContext.Current.CancellationToken;
        var (_, app, service, _) = ExplorationRig();
        ThreeScreens(app);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        // Stop is pressed as the second screen's second tap is sent, after its first tap's result and before the third
        // screen is reached, so the second tap has no result.
        app.Tapped = label =>
        {
            if (label == "Fixture return home")
            {
                stop.Cancel();
            }
        };
        var first = RecordingFolder();
        var stopped = await app.ExploreAsync(service, stop.Token, saveIn: first);

        Assert.Contains("saved", stopped.Status, StringComparison.Ordinal);
        Assert.Contains("keeps what it tested", stopped.Status, StringComparison.Ordinal);
        var state = AndroidSavedExploration.Load(first);
        Assert.Null(state.Interrupted);
        Assert.Empty(state.TestedAgain());
        var detail = state.Graph.Screens.Single(node => node.Name == "Screen 2");
        Assert.Equal(AndroidScreenProgress.Investigated, state.Graph.Home.Progress);
        Assert.Equal(AndroidScreenProgress.PartlyInvestigated, detail.Progress);
        // Its tap with no result is left, and every method had begun, so none is left.
        Assert.Equal([1], detail.Pending);
        Assert.Equal(AndroidInvestigationPasses.None, detail.PendingPasses);
        Assert.Contains("the 1 tap with no result continue on a later visit", detail.Note, StringComparison.Ordinal);
        Assert.Equal(["Screen 1", "Screen 2"], state.Order.Select(node => node.Name));
        var kept = state.Visits[detail].Input!;
        Assert.Contains(kept.Findings, finding => finding.TouchOutcome != AndroidTouchOutcome.NotRun);
        var keptHome = state.Visits[state.Graph.Home].Input!;

        // A new recording, with the phone on the app's first screen, carries the exploration on.
        var (rig2, app2, service2, _) = ExplorationRig();
        ThreeScreens(app2);
        var tapped = new List<string>();
        app2.Tapped = tapped.Add;
        var second = RecordingFolder();
        var continued = await app2.ExploreAsync(service2, token, state, second);

        Assert.StartsWith("Exploration finished", continued.Status, StringComparison.Ordinal);
        Assert.Equal(Path.GetFileName(first), continued.ContinuedFrom);
        Assert.Equal([Path.GetFileName(first), Path.GetFileName(second)], continued.Recordings);
        // One report: every screen, the first recording's too, each naming the recording its first visit was made in.
        Assert.Equal(["Screen 1", "Screen 2", "Screen 3"], continued.Screens.Select(visit => visit.Screen.Name));
        Assert.Equal([Path.GetFileName(first), Path.GetFileName(first), Path.GetFileName(second)],
            continued.Screens.Select(visit => visit.Recording));
        Assert.All(continued.Graph!.Screens, screen => Assert.Equal(AndroidScreenProgress.Investigated, screen.Progress));
        // No finished work is done again: the first screen's results are as they were, and the stopped screen only sends the
        // tap it had not sent, on a later visit that names this recording.
        Assert.Equal(keptHome.Status, continued.Screens[0].Input!.Status);
        Assert.Equal(keptHome.DirectTouch, continued.Screens[0].Input!.DirectTouch);
        Assert.DoesNotContain("Fixture detail stays", tapped);
        Assert.Contains("Fixture return home", tapped);
        Assert.Contains(rig2.Markers, marker => marker.EndsWith("investigating Screen 2, remaining taps only.", StringComparison.Ordinal));
        Assert.DoesNotContain(rig2.Markers, marker => marker.EndsWith("investigating Screen 1.", StringComparison.Ordinal));
        var merged = continued.Screens[1].Input!;
        Assert.StartsWith(kept.Status, merged.Status, StringComparison.Ordinal);
        Assert.Contains($"Later visit, in recording {Path.GetFileName(second)}: ", merged.Status, StringComparison.Ordinal);
        Assert.Contains(merged.Findings, finding => finding.DirectTouch.Any(line =>
            line.StartsWith($"Later visit, in recording {Path.GetFileName(second)}. ", StringComparison.Ordinal)));
        Assert.Contains(rig2.Markers, marker => marker.Contains(Path.GetFileName(first), StringComparison.Ordinal));
        Assert.All(rig2.Markers, marker => Assert.DoesNotContain("Fixture", marker));
        var saved = AndroidSavedExploration.Load(second);
        Assert.Equal(Path.GetFileName(first), saved.ContinuedFrom);
        Assert.Equal([Path.GetFileName(first), Path.GetFileName(second)], saved.Recordings);
        Assert.Equal(["Screen 1", "Screen 2", "Screen 3"], saved.Order.Select(node => node.Name));
    }

    [Fact]
    public void RemovingTheLastRecordingMakesTheOneBeforeItTheLastAndKeepsItsFiles()
    {
        var first = SavedTwoScreens();
        var second = SavedTwoScreens();
        var third = SavedTwoScreens();
        var project = new[] { first, second, third };
        var files = Directory.GetFiles(AndroidSavedExploration.FolderOf(third), "*", SearchOption.AllDirectories);

        AndroidSavedExploration.Remove(third, DateTimeOffset.UnixEpoch);

        Assert.Equal(second, AndroidSavedExploration.NewestIn(project));
        Assert.Equal(1, AndroidSavedExploration.RemovedAfter(project, second));
        Assert.Contains("removed from the project's exploration", Refused(third), StringComparison.Ordinal);
        // The recording's state is kept, as it was, so the run can still be looked into.
        Assert.True(AndroidSavedExploration.IsSavedIn(third));
        Assert.All(files, file => Assert.True(File.Exists(file)));

        // Removing again steps back one more recording.
        AndroidSavedExploration.Remove(second, DateTimeOffset.UnixEpoch);
        Assert.Equal(first, AndroidSavedExploration.NewestIn(project));
        Assert.Equal(2, AndroidSavedExploration.RemovedAfter(project, first));
        Assert.Equal(0, AndroidSavedExploration.RemovedAfter(project, third));
    }

    [Fact]
    public void WithNothingLeftToRemoveNothingChanges()
    {
        var unsaved = RecordingFolder();
        Assert.Null(AndroidSavedExploration.NewestIn([unsaved]));
        var error = Assert.Throws<AndroidSavedStateException>(() => AndroidSavedExploration.Remove(unsaved, DateTimeOffset.UnixEpoch));
        Assert.Contains("holds no saved exploration state", error.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(AndroidSavedExploration.FolderOf(unsaved)));

        var only = SavedTwoScreens();
        AndroidSavedExploration.Remove(only, DateTimeOffset.UnixEpoch);
        Assert.Null(AndroidSavedExploration.NewestIn([unsaved, only]));
    }

    [Fact]
    public void ARefusedStateCanBeRemovedAndTheOneBeforeItIsCarriedOn()
    {
        var first = SavedTwoScreens();
        var refused = SavedTwoScreens();
        var state = Path.Combine(AndroidSavedExploration.FolderOf(refused), "state.json");
        var saved = JsonNode.Parse(File.ReadAllText(state))!.AsObject();
        saved["format"] = 1;
        File.WriteAllText(state, saved.ToJsonString());
        Assert.Equal(refused, AndroidSavedExploration.NewestIn([first, refused]));

        AndroidSavedExploration.Remove(refused, DateTimeOffset.UnixEpoch);

        Assert.Equal(first, AndroidSavedExploration.NewestIn([first, refused]));
        Assert.Equal("fixture.app", AndroidSavedExploration.Load(first).Package);
    }

    [Fact]
    public async Task AfterTheLastRecordingIsRemovedTheNextCarriesOnWithoutItsResults()
    {
        var token = TestContext.Current.CancellationToken;
        var (_, app, service, _) = ExplorationRig();
        ThreeScreens(app);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        app.Tapped = label =>
        {
            if (label == "Fixture return home")
            {
                stop.Cancel();
            }
        };
        var first = RecordingFolder();
        await app.ExploreAsync(service, stop.Token, saveIn: first);

        // The second recording carries on and finishes, but its run is taken to have gone wrong and is removed.
        var (_, app2, service2, _) = ExplorationRig();
        ThreeScreens(app2);
        var second = RecordingFolder();
        await app2.ExploreAsync(service2, token, AndroidSavedExploration.Load(first), second);
        AndroidSavedExploration.Remove(second, DateTimeOffset.UnixEpoch);
        Assert.Equal(first, AndroidSavedExploration.NewestIn([first, second]));

        var (rig3, app3, service3, _) = ExplorationRig();
        ThreeScreens(app3);
        var third = RecordingFolder();
        var continued = await app3.ExploreAsync(service3, token, AndroidSavedExploration.Load(first), third);

        var names = (First: Path.GetFileName(first), Second: Path.GetFileName(second), Third: Path.GetFileName(third));
        Assert.StartsWith("Exploration finished", continued.Status, StringComparison.Ordinal);
        Assert.Equal([names.First, names.Third], continued.Recordings);
        Assert.Equal(["Screen 1", "Screen 2", "Screen 3"], continued.Screens.Select(visit => visit.Screen.Name));
        Assert.Equal([names.First, names.First, names.Third], continued.Screens.Select(visit => visit.Recording));
        Assert.Contains($"Later visit, in recording {names.Third}: ", continued.Screens[1].Input!.Status, StringComparison.Ordinal);
        // Nothing of the removed recording is in the report or the markers.
        Assert.All(continued.Screens, visit => Assert.DoesNotContain(names.Second, visit.Input!.Status, StringComparison.Ordinal));
        Assert.All(continued.Screens.SelectMany(visit => visit.Input!.Findings).SelectMany(finding => finding.DirectTouch),
            line => Assert.DoesNotContain(names.Second, line, StringComparison.Ordinal));
        Assert.All(rig3.Markers, marker => Assert.DoesNotContain(names.Second, marker, StringComparison.Ordinal));
        Assert.Equal([names.First, names.Third], AndroidSavedExploration.Load(third).Recordings);
    }

    [Fact]
    public async Task AStopBeforeAnyMethodBeganLeavesEveryMethodForTheNextRecording()
    {
        var token = TestContext.Current.CancellationToken;
        var (_, app, service, _) = ExplorationRig();
        ThreeScreens(app);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        // Stop is pressed while the model reads the second screen, so its testing has not begun when the reading returns.
        app.Fails = screen =>
        {
            if (screen == "detail")
            {
                stop.Cancel();
            }
            return null;
        };
        var first = RecordingFolder();
        await app.ExploreAsync(service, stop.Token, saveIn: first);

        var state = AndroidSavedExploration.Load(first);
        var detail = state.Graph.Screens.Single(node => node.Name == "Screen 2");
        Assert.Null(state.Interrupted);
        Assert.True(state.Visits.ContainsKey(detail));
        Assert.Equal(AndroidInvestigationPasses.None, state.Visits[detail].Input!.PassesBegun);
        // Direct touch had not begun, so it is among the methods left, and no tap is kept apart from it.
        Assert.Equal(AndroidInvestigationPasses.All, detail.PendingPasses);
        Assert.Empty(detail.Pending);

        var (rig2, app2, service2, _) = ExplorationRig();
        ThreeScreens(app2);
        var asked = 0;
        app2.Fails = _ =>
        {
            asked++;
            return null;
        };
        var tapped = new List<string>();
        app2.Tapped = tapped.Add;
        var continued = await app2.ExploreAsync(service2, token, state, RecordingFolder());

        Assert.StartsWith("Exploration finished", continued.Status, StringComparison.Ordinal);
        Assert.Contains(rig2.Markers, marker => marker.EndsWith("investigating Screen 2, remaining methods only.", StringComparison.Ordinal));
        // The model read the second screen in the first recording; only the third screen is read in this one.
        Assert.Equal(1, asked);
        Assert.Contains("Fixture detail stays", tapped);
        Assert.Equal(["Screen 1", "Screen 2", "Screen 3"], continued.Screens.Select(visit => visit.Screen.Name));
        // Nothing was cut short by the stop, so the second screen is tested in full once every method has run.
        Assert.All(continued.Graph!.Screens, screen => Assert.Equal(AndroidScreenProgress.Investigated, screen.Progress));
        Assert.StartsWith("testing was stopped before any method began; the methods that had not begun then ran on a later visit",
            continued.Graph.Screens.Single(node => node.Name == "Screen 2").Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARunThatEndsInAnErrorSavesItsStateWithTheScreenUnderTestToBeTestedAgain()
    {
        var (_, app, service, _) = ExplorationRig();
        ThreeScreens(app);
        app.Fails = screen => screen == "detail" ? new InvalidOperationException("Fixture fault.") : null;
        var recording = RecordingFolder();
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken, saveIn: recording);

        Assert.Contains("saved", report.Status, StringComparison.Ordinal);
        Assert.Contains("tested again from the start", report.Status, StringComparison.Ordinal);
        var state = AndroidSavedExploration.Load(recording);
        Assert.Equal("Screen 2", state.Interrupted?.Name);
        // The error came as the model read the screen, before its testing began, so there is nothing to test again: it is
        // tested in full on the next run, as an untested screen is.
        Assert.Equal(AndroidScreenProgress.NotInvestigated, state.Interrupted!.Progress);
        Assert.Empty(state.TestedAgain());
        Assert.DoesNotContain(state.Interrupted!, state.Visits.Keys);
        Assert.Equal(["Screen 1"], state.Order.Select(node => node.Name));
    }

    [Fact]
    public async Task AStateOfAnotherAppIsRefused()
    {
        var recording = SavedTwoScreens();
        var state = AndroidSavedExploration.Load(recording);
        var (_, app, service, _) = ExplorationRig();
        ThreeScreens(app);
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken, state, RecordingFolder());

        Assert.Contains("another app", report.Status, StringComparison.Ordinal);
        Assert.Empty(report.Screens);
    }

    private static AndroidScreenSignature Signature(string shape) =>
        new("fixture.app", AndroidScreenKind.Screen, "application", null, shape, false);

    /// <summary>Compares two objects field by field, as the saver walks them; shared objects must pair one to one.</summary>
    private static void Same(object? a, object? b, string path, Dictionary<object, object> pairs)
    {
        if (a is null || b is null)
        {
            Assert.True(a is null && b is null, $"{path}: one is null");
            return;
        }
        var type = a.GetType();
        Assert.True(type == b.GetType(), $"{path}: {type} against {b.GetType()}");
        if (!type.IsValueType && a is not string)
        {
            if (pairs.TryGetValue(a, out var paired))
            {
                if (AndroidSavedFields.Shared.Contains(type))
                {
                    Assert.True(ReferenceEquals(paired, b), $"{path}: a shared object read back as another");
                }
                return;
            }
            pairs[a] = b;
        }
        switch (a)
        {
            case string or decimal or TimeSpan or DateTime or DateTimeOffset or Guid:
            case var _ when type.IsPrimitive || type.IsEnum:
                Assert.True(Equals(a, b), $"{path}: {a} against {b}");
                return;
            case JsonElement element:
                Assert.Equal(element.GetRawText(), ((JsonElement)b).GetRawText());
                return;
            case ReadOnlyMemory<byte> bytes:
                Assert.True(bytes.Span.SequenceEqual(((ReadOnlyMemory<byte>)b).Span), $"{path}: bytes differ");
                return;
            case IDictionary map:
                var other = (IDictionary)b;
                Assert.True(map.Count == other.Count, $"{path}: {map.Count} entries against {other.Count}");
                SameComparer(a, b, path);
                var keys = map.Keys.Cast<object>().Zip(other.Keys.Cast<object>()).ToArray();
                foreach (var (key, otherKey) in keys)
                {
                    Same(key, otherKey, path + "[key]", pairs);
                    Same(map[key], other[otherKey], path + "[value]", pairs);
                }
                return;
            case IEnumerable items:
                var left = items.Cast<object?>().ToArray();
                var right = ((IEnumerable)b).Cast<object?>().ToArray();
                Assert.True(left.Length == right.Length, $"{path}: {left.Length} items against {right.Length}");
                SameComparer(a, b, path);
                for (var at = 0; at < left.Length; at++)
                {
                    Same(left[at], right[at], $"{path}[{at}]", pairs);
                }
                return;
        }
        foreach (var (name, field) in AndroidSavedFields.Fields(type))
        {
            Same(field.GetValue(a), field.GetValue(b), path + "." + name, pairs);
        }
    }

    private static void SameComparer(object a, object b, string path)
    {
        var property = a.GetType().GetProperty("Comparer");
        if (property is not null)
        {
            Assert.True(property.GetValue(a)?.GetType() == property.GetValue(b)?.GetType(), $"{path}: another comparer");
        }
    }
}
