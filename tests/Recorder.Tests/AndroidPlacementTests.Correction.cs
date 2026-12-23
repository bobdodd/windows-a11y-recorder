using Recorder.Analysis;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// An answer not in the form asked is asked again with its answer and the problem named, until it is usable or breaks a
// rule it broke before. Everything here is synthetic.
public sealed partial class AndroidPlacementTests
{
    private static readonly string LongOverlay = "[\"" + new string('a', AndroidPlacementModelAnswer.OverlayWordsLimit + 1) + "\"]";

    [Fact]
    public void AProblemNamesTheRuleAndTheExactFault()
    {
        var (_, overlays) = AndroidPlacementModelAnswer.Parse(Answer("new", 0, 1, "overlay", overlays: LongOverlay), Given);
        Assert.Equal("the overlays open were not a list of at most 10 entries of up to 120 characters: entry 1 was 121 characters long", overlays);
        Assert.Equal("the overlays open were not a list of at most 10 entries of up to 120 characters",
            AndroidPlacementModelAnswer.Rule(overlays!));

        var fact = new string('f', AndroidPlacementModelAnswer.FactLimit + 1);
        var (_, state) = AndroidPlacementModelAnswer.Parse(
            Answer(state: $$"""[{"fact":"Open tab","value":"second"},{"fact":"{{fact}}","value":"x"}]"""), Given);
        Assert.EndsWith(": entry 2 had a fact that was 81 characters long", state, StringComparison.Ordinal);

        var many = "[" + string.Join(",", Enumerable.Repeat("\"A menu\"", AndroidPlacementModelAnswer.OverlayLimit + 1)) + "]";
        Assert.EndsWith(": it had 11 entries", AndroidPlacementModelAnswer.Parse(Answer(overlays: many), Given).Problem, StringComparison.Ordinal);
        Assert.EndsWith(": was 601 characters long", AndroidPlacementModelAnswer.Parse(
            Answer(evidence: new string('e', AndroidPlacementModelAnswer.EvidenceLimit + 1)), Given).Problem, StringComparison.Ordinal);
        Assert.EndsWith(": it was given with nothing waited on",
            AndroidPlacementModelAnswer.Parse(Answer(indicator: "A spinner"), Given).Problem, StringComparison.Ordinal);
        // A rule with no detail is its own rule.
        Assert.Equal("its answer was not JSON", AndroidPlacementModelAnswer.Rule("its answer was not JSON"));
    }

    [Fact]
    public async Task AnAnswerPastALimitIsAskedAgainWithItsAnswerAndProblemAndTheUsableAnswerDecides()
    {
        // A new overlay whose name in overlays_open is one character past the limit, then the same answer within it.
        var broken = Answer("new", 0, 1, "overlay", overlays: LongOverlay, state: "[]");
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", state: "[]"), broken, Answer("new", 0, 1, "overlay", overlays: """["A card"]""", state: "[]"));
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        await host.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None);

        var outcome = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points", tabs: ["One", "Two"]), 30), arrive: false, "check",
            CancellationToken.None);

        Assert.Equal("model", outcome.Decision.By);
        Assert.Equal(AndroidPlacementVerdict.New, outcome.Decision.Verdict);
        Assert.Equal(AndroidPlaceKind.Overlay, outcome.Decision.NewKind);
        Assert.Equal(2, outcome.Asks);
        Assert.Contains("asked 2 times", outcome.Line, StringComparison.Ordinal);
        Assert.Null(phone.Questions[1].Correction);
        var correction = phone.Questions[2].Correction!;
        Assert.Equal(broken, correction.Content);
        Assert.EndsWith("entry 1 was 121 characters long", correction.Problem, StringComparison.Ordinal);
        Assert.NotEqual(AndroidPlacementHost.Key(phone.Questions[1]), AndroidPlacementHost.Key(phone.Questions[2]));
        Assert.Equal(AndroidPlacementHost.Key(phone.Questions[1]), AndroidPlacementHost.Key(phone.Questions[2] with { Correction = null }));
    }

    [Fact]
    public async Task TheSameRuleBrokenAgainIsNoProgressAndTheTreeDecidesSayingWhy()
    {
        var longer = Answer("new", 0, 0, "screen", overlays: "[\"" + new string('b', AndroidPlacementModelAnswer.OverlayWordsLimit + 2) + "\"]", state: "[]");
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", overlays: LongOverlay, state: "[]"), longer, Answer("new", 0, 0, "screen", state: "[]"));
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None);

        // A different length breaks the same rule: no progress, so it is not asked a third time.
        Assert.Equal(2, phone.Asks);
        Assert.Equal("tree", outcome.Decision.By);
        Assert.Contains("entry 1 was 122 characters long; asked again with its answer and the problem named, it broke the same rule again, " +
            "which is no progress", outcome.Line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAnswerThatMendsOneRuleAndBreaksAnotherIsAskedAgain()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", overlays: LongOverlay, state: "[]"),
            Answer("new", 0, 0, "screen", state: "[]", evidence: new string('e', AndroidPlacementModelAnswer.EvidenceLimit + 1)),
            Answer("new", 0, 0, "screen", state: "[]"));
        var host = new AndroidPlacementHost(PackageName, new(), phone);

        var outcome = await host.PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None);

        Assert.Equal(3, outcome.Asks);
        Assert.Equal("model", outcome.Decision.By);
        Assert.Contains("evidence", phone.Questions[2].Correction!.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyAnAnswerNotInTheFormAskedIsAskedAgainAndTheCapHolds()
    {
        // A model that could not be used gave no answer to mend: the tree decides at once.
        var unavailable = new ScriptedPhone(Unavailable);
        var outcome = await new AndroidPlacementHost(PackageName, new(), unavailable)
            .PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None);
        Assert.Equal(1, unavailable.Asks);
        Assert.Equal("tree", outcome.Decision.By);

        var capped = new ScriptedPhone(Answer("new", 0, 0, "screen", overlays: LongOverlay, state: "[]"), Answer("new", 0, 0, "screen", state: "[]"));
        var held = await new AndroidPlacementHost(PackageName, new() { AskAgainCap = 1 }, capped)
            .PlaceAsync(Seen(Screen("alpha", "Alpha points"), 10), arrive: true, "first", CancellationToken.None);
        Assert.Equal(1, capped.Asks);
        Assert.Equal("tree", held.Decision.By);
        Assert.Contains("the model was asked 1 times, the cap set for asking again, so it was not asked again", held.Line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSameReadingAskedAgainLaterHasTheMendedAnswer()
    {
        var phone = new ScriptedPhone(Answer("new", 0, 0, "screen", overlays: LongOverlay, state: "[]"), Answer("new", 0, 0, "screen", state: "[]"),
            Answer("known", 1, state: "[]"));
        var host = new AndroidPlacementHost(PackageName, new(), phone);
        var screen = Screen("alpha", "Alpha points");
        var first = await host.PlaceAsync(Seen(screen, 10), arrive: false, "check", CancellationToken.None);
        var second = await host.PlaceAsync(Seen(screen, 10), arrive: false, "check", CancellationToken.None);

        Assert.Equal(2, phone.Asks);
        Assert.Equal(1, host.Reused);
        Assert.Equal(first.Decision.Verdict, second.Decision.Verdict);
        Assert.Equal("model", second.Decision.By);
    }

    [Fact]
    public void TheQuestionAskedAgainEndsWithTheLastAnswerAndItsProblemAndIsOtherwiseTheSame()
    {
        var limits = new AndroidPlacementVision.Limits(10, 120, 20, 80, 120, 400, 600, 200);
        ModelRequest Ask(string? answer, string? problem) => AndroidPlacementVision.Request(null, [1, 2, 3], "tree", "flags", "windows", [], [],
            AndroidPlacementModelAnswer.Answers, AndroidPlacementModelAnswer.NewKinds, AndroidPlacementModelAnswer.Confidences,
            AndroidPlacementModelAnswer.Waits, limits, answer, problem);
        var first = Ask(null, null);
        var again = Ask("{\"answer\":\"new\"}", "the overlays open were not a list: entry 1 was 121 characters long");

        Assert.Equal(first.Instructions, again.Instructions);
        Assert.StartsWith(first.Input, again.Input, StringComparison.Ordinal);
        Assert.EndsWith("Your last answer to this same question could not be used, because the overlays open were not a list: entry 1 was " +
            "121 characters long. Answer the same question again, in the same JSON, keeping every rule and limit. Your last answer was:\n" +
            "{\"answer\":\"new\"}", again.Input, StringComparison.Ordinal);
        Assert.NotEqual(AndroidPlacementVision.QuestionSha256(first), AndroidPlacementVision.QuestionSha256(again));
        Assert.Equal(AndroidPlacementVision.QuestionSha256(first), AndroidPlacementVision.QuestionSha256(Ask(null, null)));
    }
}
