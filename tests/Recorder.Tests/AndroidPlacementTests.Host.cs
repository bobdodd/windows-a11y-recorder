using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Step 3 part 4b: the placement host, with a scripted phone and model. Everything here is synthetic.
public sealed partial class AndroidPlacementTests
{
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
    public async Task LoadingIsAskedAgainAfterTheSettleWaitUntilTheModelDecides()
    {
        var phone = new ScriptedPhone(Answer("loading", 0, state: "[]"), Answer("new", 0, 0, "screen", state: "[]"));
        var loaded = Screen("alpha", "Alpha points", items: ["First stop", "Second stop", "Third stop"]);
        phone.Reads.Enqueue(Seen(loaded, 20));
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points", items: []), 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(2, outcome.Asks);
        Assert.Single(outcome.Again);
        Assert.Equal(AndroidPlacementVerdict.New, outcome.Decision.Verdict);
        Assert.Equal("model", outcome.Decision.By);
        // The place holds the tree read again, which the model decided on.
        Assert.Same(outcome.Seen.Evidence.Words, outcome.Place!.References[0].Evidence.Words);
    }

    [Fact]
    public async Task AskingAgainStopsWhenTheModelRepeatsItselfOverTheSameTreeVerdictEvenAsThePictureMoves()
    {
        // A spinner: the picture changes at every read, the tree does not, and the model keeps answering still loading.
        var phone = new ScriptedPhone(Answer("loading", 0, state: "[]"));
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
        Assert.Contains("still loading", outcome.Decision.Reason, StringComparison.Ordinal);
        Assert.Single(host.Places);
    }

    [Fact]
    public async Task ACapOnAskingAgainLeavesTheDecisionOpen()
    {
        var phone = new ScriptedPhone(Answer("loading", 0, state: "[]"));
        phone.Reads.Enqueue(Seen(Screen("alpha", "Alpha points", items: ["Another stop"]), 20));
        var host = new AndroidPlacementHost(PackageName, new() { AskAgainCap = 1 }, phone);

        var outcome = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "arrive", CancellationToken.None);
        Assert.Equal(1, outcome.Asks);
        Assert.Equal(AndroidPlacementVerdict.Loading, outcome.Decision.Verdict);
        Assert.Contains("the cap set for asking again", outcome.Decision.Reason, StringComparison.Ordinal);
        Assert.Single(phone.Reads);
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

    private static AndroidPlacementObservation Seen(AndroidLiveWindowSnapshot window, byte shade, long time = 0) => new()
    {
        Evidence = AndroidPlaceEvidence.Of(1, window, PackageName, [window], settled: false),
        Content = AndroidSettle.ContentOf(window.Items!.Nodes),
        Front = window,
        Windows = [window],
        Whole = Frame(shade),
        Picture = Frame(shade),
        Time = time
    };

    private static AndroidLivePreviewFrame Frame(byte shade, int width = 4, int height = 4) =>
        new(0, width, height, Enumerable.Repeat(shade, width * height * 3).ToArray());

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
        public int Settles { get; private set; }
        public int Understands { get; private set; }

        public Task<AndroidPlacementModelReply?> AskAsync(AndroidPlacementQuestion question, AndroidPlacementObservation seen, CancellationToken token)
        {
            if (NoModel)
            {
                return Task.FromResult<AndroidPlacementModelReply?>(null);
            }
            Asks++;
            var content = Answers.Count > 1 ? Answers.Dequeue() : Answers.Peek();
            var (answer, problem) = AndroidPlacementModelAnswer.Parse(content, question.Numbers);
            return Task.FromResult<AndroidPlacementModelReply?>(new(problem, "scripted") { Answer = answer, Content = content });
        }

        public Task<(bool Settled, bool? Still)> SettleAsync(AndroidPlacementObservation seen, CancellationToken token)
        {
            Settles++;
            return Task.FromResult((true, seen.Picture is null ? (bool?)null : true));
        }

        public Task<AndroidPlacementObservation?> AgainAsync(AndroidPlacementObservation seen, CancellationToken token) =>
            Task.FromResult(Reads.Count > 0 ? Reads.Dequeue() : null);

        public Task UnderstandAsync(AndroidPlace place, AndroidPlacementObservation seen, IReadOnlyList<AndroidPlace> places, CancellationToken token)
        {
            Understands++;
            place.Name = $"Named {place.Number}";
            return Task.CompletedTask;
        }
    }
}
