using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Step 3 part 4b: the placement host, with a scripted phone and model. Everything here is synthetic.
public sealed partial class AndroidPlacementTests
{
    [Fact]
    public void APlacementReasonInTheReportNamesPlacesByTheirScreensAndEndsOnce()
    {
        // The placement numbers its places for the model; the report names screens. A place with a screen bound is named by
        // it, one with none stays as written, and the reason's closing full stop is left to the sentence it ends up in.
        string? Name(int number) => number == 1 ? "Screen 1, Fixture map" : null;

        var words = AndroidExplorerPlaces.InNames("the model found a new overlay over Place 1 (high confidence) (inference); the tree " +
            "channel says Place 1.", Name);

        Assert.Equal("the model found a new overlay over Screen 1, Fixture map (high confidence) (inference); the tree channel says " +
            "Screen 1, Fixture map", words);
        Assert.Equal("the model placed it on Place 7 (inference); the tree channel says another app",
            AndroidExplorerPlaces.InNames("the model placed it on Place 7 (inference); the tree channel says another app.", Name));
        Assert.Equal("Screen 1, Fixture map", AndroidExplorerPlaces.InNames("Place 1 (another app)", Name));
        Assert.Equal("Place 12 is not Place 1x", AndroidExplorerPlaces.InNames("Place 12 is not Place 1x", Name));
    }

    [Fact]
    public async Task TheHostLearnsANewPlaceAndJudgesSettlingOnlyWhenItCouldKeepSomething()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]"), Answer("known", 1, state: "[]"));
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        var screen = Screen("alpha", "Alpha points");

        var first = await host.PlaceAsync(Seen(screen, 10), arrive: true, "first", CancellationToken.None);
        Assert.Equal(AndroidPlacementVerdict.New, first.Decision.Verdict);
        Assert.Equal("model", first.Decision.By);
        Assert.Equal(AndroidPlaceKind.Screen, first.Place!.Kind);
        Assert.Equal("a new place, with this tree as its first reference.", first.Kept);
        Assert.True(first.Settled);
        Assert.Equal(1, phone.Settles);
        Assert.Equal(1, phone.Understands);
        Assert.Equal("Named 1", first.Place.Name);

        // The same state again, with a still picture held: nothing depends on settling, so the host does not wait.
        var again = await host.PlaceAsync(Seen(screen, 11), arrive: true, "again", CancellationToken.None);
        Assert.True(again.On(first.Place));
        Assert.Null(again.Settled);
        Assert.Equal(1, phone.Settles);
        Assert.Equal("no reference: the place already holds this state.", again.Kept);
    }

    [Fact]
    public async Task TheModelsReadingOfThePlaceIsKeptWithTheDecisionInPhonePixelsAndInItsLine()
    {
        // Phase 1, step 1: the reading the placement answer carries is the decision's record for later inputs.
        var answer = System.Text.Json.Nodes.JsonNode.Parse(Answer("new", 0, 0, "screen", state: "[]"))!.AsObject();
        answer["layers"] = System.Text.Json.Nodes.JsonNode.Parse("""[{"kind":"sheet","name":"Nearby stops","box":[0,500,1000,1000],"modal":"not_modal"}]""");
        answer["drawing_areas"] = System.Text.Json.Nodes.JsonNode.Parse("""[{"name":"Street map","box":[0,0,1000,1000],"layer":0,"map":"map"}]""");
        var phone = new ScriptedPhone(answer.ToJsonString(), Answer("known", 1, state: "[]"));
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None);

        var reading = outcome.Reading!;
        Assert.Equal("Nearby stops", reading.At(540, 2000).Layer!.Name);
        Assert.True(reading.At(540, 300).OnMap);
        Assert.Contains("; the model read 1 layer, top first: sheet \"Nearby stops\" [0,1200,1080,2400], not modal; 1 drawing area: " +
            "\"Street map\" [0,0,1080,2400] on the content under every layer, a map", outcome.Line, StringComparison.Ordinal);

        // An answer to the question in the order before caching carries no reading, and its line is as it was.
        var old = await new AndroidPlacementHost(PackageName, new(), new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]")))
            .PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None);
        Assert.Null(old.Reading);
        Assert.DoesNotContain("the model read", old.Line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSameQuestionAsTheLastHasTheLastAnswer()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]"), Answer("known", 1, state: "[]"));
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        var screen = Screen("alpha", "Alpha points");
        await host.PlaceAsync(Seen(screen, 10), arrive: true, "first", CancellationToken.None);
        await host.PlaceAsync(Seen(screen, 10), arrive: true, "second", CancellationToken.None);
        var third = await host.PlaceAsync(Seen(screen, 10), arrive: true, "third", CancellationToken.None);
        Assert.Equal(2, phone.Asks);
        Assert.Equal(1, host.Reused);
        Assert.Equal(AndroidPlacementVerdict.Known, third.Decision.Verdict);
    }

    [Fact]
    public async Task AskingAgainStopsWhenTheModelRepeatsItselfOverTheSameTreeVerdictEvenAsThePictureMoves()
    {
        // The picture changes at every read, the tree does not, and the model keeps answering unclear.
        var phone = new ScriptedPhone(Answer("unclear", 0, state: "[]"));
        var screen = Screen("alpha", "Alpha points");
        for (byte shade = 20; shade < 30; shade++)
        {
            phone.Reads.Enqueue(Seen(screen, shade));
        }
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(screen, 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(2, outcome.Asks);
        Assert.Equal("tree", outcome.Decision.By);
        Assert.Equal("no progress", outcome.Decision.Agreement);
        Assert.Equal(AndroidPlacementVerdict.New, outcome.Decision.Verdict);
        Assert.Contains("unclear", outcome.Decision.Reason, StringComparison.Ordinal);
        Assert.Null(outcome.Wait);
        Assert.Single(host.Places);
    }

    [Fact]
    public async Task ACapOnAskingAgainLeavesTheDecisionOpen()
    {
        var phone = new ScriptedPhone(Answer("unclear", 0, state: "[]"));
        phone.Reads.Enqueue(Seen(Screen("alpha", "Alpha points", items: ["Another stop"]), 20));
        var host = new AndroidPlacementHost(PackageName, new() { AskAgainCap = 1 }, phone);

        var outcome = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(1, outcome.Asks);
        Assert.Equal(AndroidPlacementVerdict.Undecided, outcome.Decision.Verdict);
        Assert.Contains("the cap set for asking again", outcome.Decision.Reason, StringComparison.Ordinal);
        Assert.Single(phone.Reads);
    }

    [Fact]
    public async Task ASpinnerOnlyThePictureShowsIsWaitedOutWithoutAskingAgainUntilThePlaceLoads()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]", waiting: "loading", indicator: "A spinner in the middle",
            box: "[400,400,600,600]"), Answer("new", 0, 0, "screen", state: "[]"));
        var loading = Screen("alpha", "Alpha points", items: []);
        var loaded = Screen("alpha", "Alpha points", items: ["First stop", "Second stop", "Third stop"]);
        // The spinner turns in its own area: the tree is the same and the rest of the picture is the same.
        foreach (var phase in new byte[] { 1, 2, 3 })
        {
            phone.Reads.Enqueue(Seen(loading, Spinner(phase), time: phase * Tick));
        }
        phone.Reads.Enqueue(Seen(loaded, Frame(10, 10, 10), time: 4 * Tick));
        var said = new List<string>();
        var host = new AndroidPlacementHost(PackageName, new(), phone) { Report = said.Add };

        var outcome = await host.PlaceAsync(Seen(loading, Spinner(0)), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(2, outcome.Asks);
        Assert.Equal(AndroidPlacementVerdict.New, outcome.Decision.Verdict);
        Assert.Null(outcome.Decision.Waiting);
        Assert.Equal(("loading", 4, "it loaded"), (outcome.Wait!.Kind, outcome.Wait.Reads, outcome.Wait.Ended));
        Assert.Equal(TimeSpan.FromTicks(4 * Tick), outcome.Wait.Lasted);
        Assert.Equal(4, said.Count);
        Assert.All(said, words => Assert.StartsWith("Waiting for the new screen to finish loading, ", words, StringComparison.Ordinal));
        // The place is named and held from the loaded reading; its loading state is kept apart from its references.
        var place = outcome.Place!;
        Assert.Same(outcome.Seen.Evidence.Words, place.References.Single().Evidence.Words);
        Assert.Equal(1, phone.Understands);
        var kept = Assert.Single(place.Loadings);
        Assert.Equal(("A spinner in the middle", "model", "it loaded"), (kept.Indicator, kept.By, kept.Ended));
        Assert.Equal([400, 400, 600, 600], kept.IndicatorBox);
        Assert.Equal((0L, 4 * Tick), (kept.From, kept.To));
        Assert.Contains("for it to finish loading, until it loaded, its loading state kept", outcome.Line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASpinnerTheModelGivesNoAreaForIsAskedAboutOnceMoreAndThenLearntFromItsMovement()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]", waiting: "loading", indicator: "A spinner"),
            Answer("new", 0, 0, "screen", state: "[]", waiting: "loading", indicator: "A spinner"), Answer("new", 0, 0, "screen", state: "[]"));
        var loading = Screen("alpha", "Alpha points", items: []);
        foreach (var phase in new byte[] { 1, 2, 3, 4 })
        {
            phone.Reads.Enqueue(Seen(loading, Spinner(phase), time: phase * Tick));
        }
        phone.Reads.Enqueue(Seen(Screen("alpha", "Alpha points"), Frame(10, 10, 10), time: 5 * Tick));
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(loading, Spinner(0)), arrive: true, "arrive", CancellationToken.None);
        // The first change could have been anything, so it was asked about; after that the spinner's own area is known.
        Assert.Equal(3, outcome.Asks);
        Assert.Equal(("loading", 5, "it loaded"), (outcome.Wait!.Kind, outcome.Wait.Reads, outcome.Wait.Ended));
    }

    [Fact]
    public async Task ALoadingMessageStandingStillIsNotAskedAboutAgainUntilThePlaceLoads()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]", waiting: "loading", indicator: "Loading message",
            box: "[300,450,700,550]"), Answer("new", 0, 0, "screen", state: "[]"));
        var loading = Screen("alpha", "Alpha points", items: []);
        foreach (var read in Enumerable.Range(1, 4))
        {
            phone.Reads.Enqueue(Seen(loading, 10, time: read * Tick));
        }
        phone.Reads.Enqueue(Seen(Screen("alpha", "Alpha points"), 10, time: 5 * Tick));
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(loading, 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(2, outcome.Asks);
        Assert.Equal("it loaded", outcome.Wait!.Ended);
    }

    [Fact]
    public async Task ALoadingAnimationTheTreeDoesNotShowEndsWhenThePictureChangesOutsideIt()
    {
        // The tree is the same before and after loading, as when the content is drawn without nodes.
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]", waiting: "loading", indicator: "An animated logo",
            box: "[400,400,600,600]"), Answer("new", 0, 0, "screen", state: "[]"));
        var screen = Screen("alpha", "Alpha points");
        phone.Reads.Enqueue(Seen(screen, Spinner(1), time: Tick));
        phone.Reads.Enqueue(Seen(screen, Spinner(2), time: 2 * Tick));
        phone.Reads.Enqueue(Seen(screen, Frame(90, 10, 10), time: 3 * Tick));
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(screen, Spinner(0)), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(2, outcome.Asks);
        Assert.Equal("it loaded", outcome.Wait!.Ended);
        Assert.Equal("An animated logo", Assert.Single(outcome.Place!.Loadings).Indicator);
    }

    [Fact]
    public async Task ASpinnerTheTreeShowsIsWaitedOutWithNoModelAndItsProgressBarKept()
    {
        var phone = new ScriptedPhone { NoModel = true };
        var loading = Spinning(Screen("alpha", "Alpha points", items: []));
        phone.Reads.Enqueue(Seen(loading, 10, time: Tick));
        phone.Reads.Enqueue(Seen(loading, 10, time: 2 * Tick));
        phone.Reads.Enqueue(Seen(Screen("alpha", "Alpha points"), 10, time: 3 * Tick));
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(loading, 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal("tree", outcome.Decision.By);
        Assert.Equal(("loading", 3), (outcome.Wait!.Kind, outcome.Wait.Reads));
        var kept = Assert.Single(outcome.Place!.Loadings);
        Assert.Equal("tree", kept.By);
        Assert.Equal([99], kept.ProgressBars);
        Assert.Contains(kept.Evidence.Facts, fact => fact.Type == "loading");
        Assert.DoesNotContain(outcome.Place.References.Single().Evidence.Facts, fact => fact.Type == "loading");
    }

    [Fact]
    public async Task ADrawerMovingIntoPlaceIsWaitedOutAndKeptAsNoState()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "overlay", state: "[]", waiting: "transition", indicator: "A drawer sliding in"),
            Answer("new", 0, 0, "overlay", state: "[]"));
        var screen = Screen("alpha", "Alpha points", behindPanel: true);
        phone.Reads.Enqueue(Seen(screen, 90, time: Tick));
        phone.Reads.Enqueue(Seen(screen, 90, time: 2 * Tick));
        var said = new List<string>();
        var host = new AndroidPlacementHost(PackageName, new(), phone) { Report = said.Add };

        var outcome = await host.PlaceAsync(Seen(screen, 10), arrive: true, "arrive", CancellationToken.None);
        // Asked again only once the view was still.
        Assert.Equal(2, outcome.Asks);
        Assert.Equal(AndroidPlaceKind.Overlay, outcome.Place!.Kind);
        Assert.Equal(("transition", "the view was in place"), (outcome.Wait!.Kind, outcome.Wait.Ended));
        Assert.Null(outcome.Wait.Loading);
        Assert.Empty(outcome.Place.Loadings);
        Assert.All(said, words => Assert.Equal("Waiting for the new overlay to finish moving into place.", words));
    }

    [Fact]
    public async Task AViewTheModelStillSeesMovingIsTakenAsInPlaceOnceTheTreeAndPictureAreStill()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "overlay", state: "[]", waiting: "transition", indicator: "A sheet rising"));
        var screen = Screen("alpha", "Alpha points", behindPanel: true);
        phone.Reads.Enqueue(Seen(screen, 90, time: Tick));
        phone.Reads.Enqueue(Seen(screen, 90, time: 2 * Tick));
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(screen, 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(2, outcome.Asks);
        Assert.Null(outcome.Decision.Waiting);
        Assert.Contains("taken as in place", outcome.Decision.Reason, StringComparison.Ordinal);
        Assert.Equal("the view was still", outcome.Wait!.Ended);
        Assert.Single(host.Places);
    }

    [Fact]
    public async Task APageSlidingInWithASpinnerIsWaitedOutAsLoadingAndItsLoadingStateKept()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]", waiting: "transition", indicator: "A page sliding in"),
            Answer("new", 0, 0, "screen", state: "[]", waiting: "loading", indicator: "A spinner on the page"),
            Answer("new", 0, 0, "screen", state: "[]"));
        var loading = Screen("alpha", "Alpha points", items: []);
        phone.Reads.Enqueue(Seen(loading, 90, time: Tick));
        phone.Reads.Enqueue(Seen(loading, 90, time: 2 * Tick));
        phone.Reads.Enqueue(Seen(Screen("alpha", "Alpha points"), 90, time: 3 * Tick));
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(loading, 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(3, outcome.Asks);
        Assert.Equal(("loading", "it loaded"), (outcome.Wait!.Kind, outcome.Wait.Ended));
        var kept = Assert.Single(outcome.Place!.Loadings);
        Assert.Equal("A spinner on the page", kept.Indicator);
        // Its time is from the first reading that showed loading, not from the start of the transition.
        Assert.Equal((2 * Tick, 3 * Tick), (kept.From, kept.To));
    }

    [Fact]
    public async Task StoppingTheRunEndsALoadingWaitThatHasNoCap()
    {
        using var stop = new CancellationTokenSource();
        var screen = Screen("alpha", "Alpha points", items: []);
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]", waiting: "loading", indicator: "Loading words"))
        {
            Repeat = Seen(screen, 10),
            OnAgain = reads => { if (reads == 6) { stop.Cancel(); } }
        };
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        Assert.Null(host.Resolver.Settings.LoadingWaitCap);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            host.PlaceAsync(Seen(screen, 10), arrive: true, "arrive", stop.Token));
        // A still loading message asks the model nothing new while it waits.
        Assert.Equal(1, phone.Asks);
        Assert.Equal(6, phone.Again);
    }

    [Fact]
    public async Task ACapOnTheLoadingWaitEndsItWithThePlaceKeptAndSaysSo()
    {
        var screen = Screen("alpha", "Alpha points", items: []);
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]", waiting: "loading", indicator: "Loading words"));
        for (var read = 1; read <= 10; read++)
        {
            phone.Reads.Enqueue(Seen(screen, 10, time: read * Tick));
        }
        var host = new AndroidPlacementHost(PackageName, new() { LoadingWaitCap = TimeSpan.FromTicks(3 * Tick) }, phone);

        var outcome = await host.PlaceAsync(Seen(screen, 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(AndroidPlacementVerdict.New, outcome.Decision.Verdict);
        Assert.Equal("loading", outcome.Decision.Waiting);
        Assert.Contains("the cap set for the loading wait", outcome.Decision.Reason, StringComparison.Ordinal);
        Assert.Equal(("the loading wait's cap", 4), (outcome.Wait!.Ended, outcome.Wait.Reads));
        Assert.Equal("the loading wait's cap", Assert.Single(outcome.Place!.Loadings).Ended);
        Assert.Equal(7, phone.Reads.Count);
    }

    [Fact]
    public async Task WithNoModelTheTreeChannelDecides()
    {
        var phone = new ScriptedPhone { NoModel = true };
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        var outcome = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal("tree", outcome.Decision.By);
        Assert.Equal("no model answer", outcome.Decision.Agreement);
        Assert.Equal(0, host.Asked);
        Assert.Single(host.Places);
        Assert.Contains("the model was not asked", outcome.Line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACheckLearnsOnlyFromAKnownPlaceAndIsAnsweredInAnyState()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]"),
            Answer("known", 1, state: """[{"fact":"Open tab","value":"Saved"}]"""));
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        var first = Screen("alpha", "Alpha points", tabs: ["Near", "Saved"], chosen: 0);

        var check = await host.PlaceAsync(Seen(first, 10), arrive: false, "check", CancellationToken.None);
        Assert.Null(check.Place);
        Assert.Empty(host.Places);
        Assert.Equal(0, phone.Settles);

        // The same question as the check's has its answer.
        var arrived = await host.PlaceAsync(Seen(first, 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(1, phone.Asks);
        var other = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points", tabs: ["Near", "Saved"], chosen: 1, panelWords: "Saved words"), 11),
            arrive: false, "check", CancellationToken.None);
        Assert.True(other.On(arrived.Place!));
        // Another tab is a state of the same place, which a check may learn as a reference.
        Assert.Equal(2, arrived.Place!.References.Count);
    }

    [Fact]
    public void AnObservationReadsTheAppWindowInFrontAndTheAppsPartOfThePicture()
    {
        var screen = Screen("alpha", "Alpha points");
        screen = screen with { Window = screen.Window with { Active = true } };
        var bar = new AndroidLiveWindowSnapshot(new AndroidAccessibilityWindow
        {
            Id = 2, Type = AndroidPictureArea.SystemWindowType, TypeName = "TYPE_SYSTEM", Bounds = new(0, 0, 1080, 100), Layer = 2
        }, null);
        var tree = new AndroidLiveTreeSnapshot(AndroidLiveTreeState.Observed, 7, 0, [screen, bar], null, EarlierUpdateMissing: false);
        var seen = AndroidPlacementObservation.Of(7, tree, Frame(10, 1080, 2400), 5);
        Assert.Same(screen, seen.Front);
        Assert.Equal(PackageName, seen.Evidence.Package);
        Assert.False(seen.Evidence.Settled);
        Assert.Equal(2300, seen.Picture!.Height);
        Assert.Equal(5, seen.Time);
    }

    [Fact]
    public void AStillPictureIsAddedToAReferenceOnlyOnceTheDecisionIsFinal()
    {
        var resolver = Resolver();
        var tree = Evidence(Screen("alpha", "Alpha points"));
        var place = resolver.Learn(tree, null, decided: true, 0, "first");
        Assert.Null(place.References[0].Picture);
        resolver.Learn(tree, place, decided: false, 1, "open", null, Frame(10), pictureStill: true);
        Assert.Null(place.References[0].Picture);
        resolver.Learn(tree, place, decided: true, 2, "final", null, Frame(10), pictureStill: true);
        Assert.NotNull(place.References[0].Picture);
    }

    [Fact]
    public async Task WithNoModelAnswerThePanelTheTreesShowIsANewOverlayOverTheirPlace()
    {
        var phone = new ScriptedPhone { NoModel = true };
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        var screen = (await host.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None)).Place!;

        // A panel with one control over the screen, its content left important: the tree channel alone puts it on the screen.
        var panel = Seen(Screen("alpha", "Alpha points", extra: "Close panel"), 11);
        Assert.True(host.Resolver.TreeOnlyChoice(host.Resolver.Place(panel.Evidence)) == screen ||
            host.Resolver.Place(panel.Evidence).Place == screen);
        var outcome = await host.PlaceAsync(panel, arrive: true, "tap", CancellationToken.None,
            new AndroidPlacementTrees(screen, Tab: false, "a panel opened"));
        Assert.Equal(AndroidPlacementVerdict.New, outcome.Decision.Verdict);
        Assert.Equal(("trees", "panel"), (outcome.Decision.By, outcome.Decision.Agreement));
        Assert.Equal(AndroidPlaceKind.Overlay, outcome.Place!.Kind);
        Assert.Equal(screen.Number, outcome.Place.Over);
        Assert.Contains("observation from the trees", outcome.Place.KindReason, StringComparison.Ordinal);

        // Read again without the trees' evidence, the same tree is the overlay, not the screen.
        var again = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points", extra: "Close panel"), 12), arrive: false, "check",
            CancellationToken.None);
        Assert.True(again.On(outcome.Place));
    }

    [Fact]
    public async Task WithNoModelAnswerTheTabTheTreesShowIsTheirPlaceInAnotherStateAndIsLearnt()
    {
        var phone = new ScriptedPhone { NoModel = true };
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        string[] tabs = ["First", "Second", "Third"];
        var screen = (await host.PlaceAsync(Seen(Screen("alpha", "Alpha points", tabs, chosen: 0, panelWords: "Upcoming entries"), 10),
            arrive: true, "first", CancellationToken.None)).Place!;

        var second = Seen(Screen("alpha", "Alpha points", tabs, chosen: 1, panel: "other", panelWords: "Saved entries",
            items: ["First entry", "Second entry"]), 11);
        var outcome = await host.PlaceAsync(second, arrive: true, "tap", CancellationToken.None,
            new AndroidPlacementTrees(screen, Tab: true, "another tab was selected"));
        Assert.True(outcome.On(screen));
        Assert.Equal(("trees", "tab"), (outcome.Decision.By, outcome.Decision.Agreement));
        Assert.Equal(2, screen.References.Count);
        Assert.Single(host.Places);
    }

    [Fact]
    public async Task TheTreesEvidenceNeitherOverridesAModelAnswerNorAnotherPlaceTheTreeChannelChose()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]"), Answer("new", 0, 0, "screen", state: "[]"),
            Answer("new", 0, 0, "screen", state: "[]"));
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        var alpha = (await host.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None)).Place!;
        var modelSays = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points", extra: "Close panel"), 11), arrive: true, "tap",
            CancellationToken.None, new AndroidPlacementTrees(alpha, Tab: false, "a panel opened"));
        Assert.Equal("model", modelSays.Decision.By);
        Assert.Equal(AndroidPlaceKind.Screen, modelSays.Place!.Kind);

        var quiet = new AndroidPlacementHost(PackageName, new(), new ScriptedPhone { NoModel = true });
        var first = (await quiet.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None)).Place!;
        // Another screen of the app, with nothing of the first one's layout or words.
        var settings = Window(1, "Fixture app", [Node(0, null, "android.widget.LinearLayout", Display),
            Node(1, 0, "android.widget.TextView", new(40, 100, 1040, 200)) with { Text = "Preferences", ViewId = PackageName + ":id/heading" },
            Node(2, 0, "android.widget.Switch", new(40, 300, 1040, 400)) with { Text = "Dark theme", Checkable = true, Clickable = true,
                ViewId = PackageName + ":id/theme" }]);
        var other = (await quiet.PlaceAsync(Seen(settings, 11), arrive: true, "second", CancellationToken.None)).Place!;
        Assert.NotSame(first, other);
        // The tree is the first place again; the trees say a panel opened over the other: the tree channel's choice stands.
        var stays = await quiet.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 12), arrive: true, "tap", CancellationToken.None,
            new AndroidPlacementTrees(other, Tab: false, "a panel opened"));
        Assert.True(stays.On(first));
        Assert.Equal("tree", stays.Decision.By);
    }

    [Theory]
    [InlineData("activity-page", "full_screen_overlay")]
    [InlineData("activity-page", "screen")]
    [InlineData("dialog", "screen")]
    [InlineData("dialog", "full_screen_overlay")]
    [InlineData("same-window", "screen")]
    [InlineData("unsaid", "full_screen_overlay")]
    public async Task AndroidDecidesWhetherANewWindowIsAScreenOrAnOverlayWhereItSays(string kind, string modelKind)
    {
        // Android names the class of each window it shows: an activity's own class for an activity, which its activity
        // manager then lists as resumed, and another class, such as a dialog's, for a window shown over the activity. Where
        // Android says nothing, or the new place is in a window a known place is in, the model's kind stands.
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]"), Answer("new", 0, 0, modelKind, state: "[]"))
        {
            Origins = new()
            {
                [1] = new("org.example.fixture.MainActivity", "org.example.fixture.MainActivity"),
                [2] = kind switch
                {
                    "activity-page" => new("org.example.fixture.PageActivity", "org.example.fixture.PageActivity"),
                    "dialog" => new("android.app.Dialog", "org.example.fixture.MainActivity"),
                    _ => null
                }
            }
        };
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        var home = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None);
        Assert.Equal(AndroidPlaceKind.Screen, home.Place!.Kind);
        var page = Window(kind == "same-window" ? 1 : 2, "Fixture page", [
            Node(0, null, "android.widget.FrameLayout", Display, window: kind == "same-window" ? 1 : 2),
            Node(1, 0, "android.widget.TextView", new(40, 200, 1040, 300), window: kind == "same-window" ? 1 : 2) with { Text = "Fixture page" },
            Node(2, 0, "android.widget.Button", new(40, 400, 400, 500), window: kind == "same-window" ? 1 : 2) with { Text = "Return", Clickable = true }]);

        var next = await host.PlaceAsync(Seen(page, 20), arrive: true, "tap", CancellationToken.None);

        Assert.Equal(AndroidPlacementVerdict.New, next.Decision.Verdict);
        var expected = kind switch
        {
            "activity-page" => AndroidPlaceKind.Screen,
            "dialog" => AndroidPlaceKind.Overlay,
            _ => modelKind == "screen" ? AndroidPlaceKind.Screen : AndroidPlaceKind.Overlay
        };
        Assert.Equal(expected, next.Decision.NewKind);
        Assert.Equal(expected, next.Place!.Kind);
        if (kind == "activity-page")
        {
            Assert.Contains("Android showed it in a new window of the activity org.example.fixture.PageActivity, which its activity " +
                "manager lists as resumed in front (observation), so it is a new screen", next.Decision.Reason);
            Assert.Null(next.Place.Over);
        }
        else if (kind == "dialog")
        {
            Assert.Contains("Android showed it in a new window of android.app.Dialog, not of org.example.fixture.MainActivity, the " +
                "activity its activity manager lists as resumed in front (observation), so it is a new overlay", next.Decision.Reason);
            Assert.Equal(home.Place.Number, next.Place.Over);
        }
        else
        {
            Assert.DoesNotContain("Android showed it", next.Decision.Reason);
        }
        Assert.Contains(modelKind == "screen" ? "the model found a new screen" : "the model found a new full screen overlay", next.Decision.Reason);
        Assert.Equal(kind is "activity-page" or "dialog" ? "android" : "model", next.Decision.KindBy);
    }

    private static AndroidPlacementObservation Seen(AndroidLiveWindowSnapshot window, byte shade, long time = 0) =>
        Seen(window, Frame(shade), time);

    private static AndroidPlacementObservation Seen(AndroidLiveWindowSnapshot window, AndroidLivePreviewFrame picture, long time = 0) => new()
    {
        Evidence = AndroidPlaceEvidence.Of(1, window, PackageName, [window], settled: false),
        Content = AndroidSettle.ContentOf(window.Items!.Nodes),
        Front = window,
        Windows = [window],
        Whole = picture,
        Picture = picture,
        Time = time
    };

    // One settle wait in ticks.
    private const long Tick = 15_000_000;

    // A picture of one shade with a spinner turning in its own area, in a phase of its turn.
    private static AndroidLivePreviewFrame Spinner(byte phase)
    {
        var frame = Frame(10, 10, 10);
        var rgb = frame.Rgb.ToArray();
        for (var y = 4; y < 6; y++)
        {
            for (var x = 4; x < 6; x++)
            {
                var i = (y * 10 + x) * 3;
                rgb[i] = rgb[i + 1] = rgb[i + 2] = (byte)(60 + ((x + y + phase) % 4) * 40);
            }
        }
        return frame with { Rgb = rgb };
    }

    // The window with a progress bar Android reports as visible, as a spinner in the tree.
    private static AndroidLiveWindowSnapshot Spinning(AndroidLiveWindowSnapshot window) => window with
    {
        Items = window.Items! with { Nodes = [.. window.Items.Nodes, Node(99, 0, "android.widget.ProgressBar", new(490, 1600, 590, 1700))] }
    };

    private static AndroidLivePreviewFrame Frame(byte shade, int width = 4, int height = 4) =>
        new(0, width, height, Enumerable.Repeat(shade, width * height * 3).ToArray());

    // A scripted answer that stands for a model that could not be used, with no answer at all.
    private const string Unavailable = "(unavailable)";

    /// <summary>
    /// A phone and model that answer from a script: each question takes the next answer, the last one repeating; reading
    /// again takes the next observation queued, or none; every tree settles and every picture is still.
    /// </summary>
    private sealed class ScriptedPhone(params string[] answers) : IAndroidPlacementSenses
    {
        public Queue<string> Answers { get; } = new(answers);
        public Queue<AndroidPlacementObservation> Reads { get; } = new();
        public bool NoModel { get; init; }
        public int Asks { get; private set; }
        public List<AndroidPlacementQuestion> Questions { get; } = [];
        public int Settles { get; private set; }
        public int Understands { get; private set; }

        public Task<AndroidPlacementModelReply?> AskAsync(AndroidPlacementQuestion question, AndroidPlacementObservation seen, CancellationToken token)
        {
            if (NoModel)
            {
                return Task.FromResult<AndroidPlacementModelReply?>(null);
            }
            Asks++;
            Questions.Add(question);
            var content = Answers.Count > 1 ? Answers.Dequeue() : Answers.Peek();
            if (content == Unavailable)
            {
                return Task.FromResult<AndroidPlacementModelReply?>(new("the selected image model could not be used", "scripted"));
            }
            // A scripted answer with the model's reading of the place answers the question in the caching order.
            var (answer, problem) = AndroidPlacementModelAnswer.Parse(content, question.Numbers, layers: content.Contains("\"layers\"", StringComparison.Ordinal));
            return Task.FromResult<AndroidPlacementModelReply?>(new(problem, "scripted") { Answer = answer, Content = content, Malformed = answer is null });
        }

        public Task<(bool Settled, bool? Still)> SettleAsync(AndroidPlacementObservation seen, CancellationToken token)
        {
            Settles++;
            return Task.FromResult((true, seen.Picture is null ? (bool?)null : true));
        }

        /// <summary>The reading taken again once the queue is empty, or null for none.</summary>
        public AndroidPlacementObservation? Repeat { get; init; }

        /// <summary>Called with the number of readings taken again so far, as each is taken.</summary>
        public Action<int>? OnAgain { get; init; }

        public int Again { get; private set; }

        public Task<AndroidPlacementObservation?> AgainAsync(AndroidPlacementObservation seen, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Again++;
            OnAgain?.Invoke(Again);
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Reads.Count > 0 ? Reads.Dequeue() : Repeat);
        }

        /// <summary>What Android says of each window, by its id: its class and the activity resumed in front.</summary>
        public Dictionary<int, AndroidWindowOrigin?> Origins { get; init; } = [];

        public Task<AndroidWindowOrigin?> OriginAsync(AndroidPlacementObservation seen, CancellationToken token) =>
            Task.FromResult(seen.Evidence.WindowId is { } id ? Origins.GetValueOrDefault(id) : null);

        public Task UnderstandAsync(AndroidPlace place, AndroidPlacementObservation seen, IReadOnlyList<AndroidPlace> places, CancellationToken token)
        {
            Understands++;
            place.Name = $"Named {place.Number}";
            return Task.CompletedTask;
        }
    }
}
