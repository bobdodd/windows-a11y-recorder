using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// The model's judgement on focus order departures (plan: explorer on the timeline and focus order, feature 2): one
/// question for a screen covering both passes, each pass's stops numbered on the screen's picture, an answer held to
/// one judgement for each departure, and a report that keeps every departure a failure of WCAG 2.4.3 whatever the
/// model says.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    private static AndroidFocusStop Shown(int number, int left, int top, int right, int bottom) =>
        new(number, $"Fixture stop {number}", new(left, top, right, bottom), 0, null, Shown: new(left, top, right, bottom));

    // The app's part of a 300 by 500 display with a 60 pixel bar on top, at half size.
    private static AndroidFocusPicture FocusPicture() =>
        new(new AndroidLivePreviewFrame(1, 150, 220, new byte[150 * 220 * 3]), (60, 500, 300, 500), "Fixture tree");

    /// <summary>Swipe down two columns, so one stop is out of the rows' order, and Tab along the rows, but for one stop.</summary>
    private static (AndroidFocusOrderResult Swipe, AndroidFocusOrderResult Tab) FocusOrdersWithDepartures()
    {
        var swipe = AndroidFocusOrder.Measure("Swipe", [Shown(1, 0, 100, 100, 150), Shown(2, 0, 200, 100, 250), Shown(3, 150, 100, 250, 150),
            Shown(4, 150, 200, 250, 250)], rightToLeft: false) with { Picture = FocusPicture() };
        var tab = AndroidFocusOrder.Measure("Tab", [Shown(1, 0, 100, 100, 150), Shown(2, 0, 200, 100, 250), Shown(3, 150, 200, 250, 250),
            Shown(4, 150, 100, 250, 150)], rightToLeft: false) with { Picture = FocusPicture() };
        return (swipe, tab);
    }

    [Fact]
    public void FocusQuestionNumbersEachPassesStopsOnThePictureAndAsksAboutEveryDeparture()
    {
        var rig = new Rig();
        rig.Publish(1, nodes: [Node(0, Viewport)]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(service.Capture()!, PackageName), "Home");
        var (swipe, tab) = FocusOrdersWithDepartures();
        Assert.Single(swipe.Departures);
        Assert.Single(tab.Departures);

        var question = service.FocusQuestion(graph.Home, [swipe, tab])!;

        Assert.Equal(["Swipe", "Tab"], question.Pictures.Select(picture => picture.Pass));
        Assert.Equal([("Swipe", swipe.Departures[0].Stop.Number), ("Tab", tab.Departures[0].Stop.Number)], question.Asked);
        Assert.Contains("Pass \"Swipe\"", question.Passes, StringComparison.Ordinal);
        Assert.Contains("Picture 1 shows its stops numbered in focus order", question.Passes, StringComparison.Ordinal);
        Assert.Contains(swipe.Departures[0].Words, question.Passes, StringComparison.Ordinal);
        Assert.Contains("; out of the visual order", question.Passes, StringComparison.Ordinal);
        Assert.Equal("Fixture tree", question.Tree);
        // Each stop's number is in a tab at its top left corner: magenta for the departure, dark blue for the others, with
        // white digits; the picture given is not changed.
        var marked = question.Pictures[0].Picture.Rgb.ToArray();
        byte[] At(int x, int y) => [marked[(y * 150 + x) * 3], marked[(y * 150 + x) * 3 + 1], marked[(y * 150 + x) * 3 + 2]];
        foreach (var stop in swipe.Order)
        {
            var (x, y) = (stop.Shown!.Left / 2, (stop.Shown.Top - 60) / 2);
            var departs = stop.Number == swipe.Departures[0].Stop.Number;
            Assert.Equal(departs ? new byte[] { 255, 0, 255 } : [0, 40, 160], At(x, y));
            // The digits are 5 by 7 dots, each 2 pixels here, a dot's width in from the tab's edge: the bottom row of every
            // digit 1 to 4 has a dot in the fourth column.
            Assert.Equal(new byte[] { 255, 255, 255 }, At(x + 8, y + 14));
        }
        Assert.All(swipe.Picture!.Picture.Rgb.ToArray(), value => Assert.Equal(0, value));
    }

    [Fact]
    public async Task FocusJudgementIsAskedOnceForBothPassesAndRecordedWithoutChangingAnyDeparture()
    {
        var rig = new Rig();
        rig.Publish(1, nodes: [Node(0, Viewport)]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(service.Capture()!, PackageName), "Home");
        var (swipe, tab) = FocusOrdersWithDepartures();
        var report = new AndroidInvestigationReport("Fixture", "Fixture", "Fixture", "Fixture", "Fixture", [], null, null, null)
            { FocusOrders = [swipe, tab] };
        var questions = new List<AndroidFocusQuestion>();
        var (swipeStop, tabStop) = (swipe.Departures[0].Stop.Number, tab.Departures[0].Stop.Number);
        service.JudgeFocusWith((question, _) =>
        {
            questions.Add(question);
            var content = $$"""{"departures":[{"pass":"Swipe","stop":{{swipeStop}},"judgement":"meaning_kept","confidence":"high","evidence":"The fixture's columns."},""" +
                $$"""{"pass":"Tab","stop":{{tabStop}},"judgement":"harms_meaning","confidence":"medium","evidence":"The fixture's cue."}],"hidden":[],"unreached":[]}""";
            return Task.FromResult(new AndroidFocusReply(null, "fixture")
                { Answer = AndroidFocusAnswer.Parse(content, question.Asked).Answer, Content = content });
        });

        await service.JudgeFocusAsync(graph.Home, report, rig.Marker, null, "fixture", TestContext.Current.CancellationToken);
        await service.JudgeFocusAsync(graph.Home, report, rig.Marker, null, "fixture", TestContext.Current.CancellationToken);

        Assert.Single(questions);
        Assert.Equal("meaning_kept", swipe.VerdictOf(swipe.Departures[0])?.Judgement);
        Assert.Equal("harms_meaning", tab.VerdictOf(tab.Departures[0])?.Judgement);
        Assert.Single(swipe.Departures);
        Assert.Contains(rig.Markers, marker => marker.Contains(": asked the model about the focus on ", StringComparison.Ordinal) &&
            marker.Contains("Swipe stop", StringComparison.Ordinal) &&
            marker.Contains("(inference from the model). Every departure stays a failure of WCAG 2.4.3 Focus Order. Reply: {", StringComparison.Ordinal));
        var kept = AndroidFocusOrderReport.Finding(swipe, swipe.Departures[0]);
        Assert.StartsWith("Failure of WCAG 2.4.3 Focus Order: Swipe stop", kept, StringComparison.Ordinal);
        Assert.Contains("(measurement from the trees). The model judged that meaning is kept for someone who sees the whole screen (high " +
            "confidence): The fixture's columns (inferred by the model). It stays a failure: it still moves the focus away from where someone " +
            "using magnification expects it.", kept, StringComparison.Ordinal);
        Assert.Contains("The model judged that it harms meaning (medium confidence): The fixture's cue (inferred by the model).",
            AndroidFocusOrderReport.Finding(tab, tab.Departures[0]), StringComparison.Ordinal);
        Assert.Equal("Focus order: 2 failures of WCAG 2.4.3 Focus Order on 1 screen of the 1 whose order was measured (measurement from the " +
            "trees). The model judged 1 to harm meaning, 1 to keep meaning for someone who sees the whole screen, and 0 unclear (inferred by " +
            "the model). Every one stays a failure.", AndroidFocusOrderReport.RunSummary([[swipe, tab]]));
    }

    [Fact]
    public async Task FocusJudgementWithNoUsableAnswerLeavesEachDepartureOnTheMeasurement()
    {
        var rig = new Rig();
        rig.Publish(1, nodes: [Node(0, Viewport)]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(service.Capture()!, PackageName), "Home");
        var (swipe, _) = FocusOrdersWithDepartures();
        var unpictured = swipe with { Picture = null };
        var report = new AndroidInvestigationReport("Fixture", "Fixture", "Fixture", "Fixture", "Fixture", [], null, null, null)
            { FocusOrders = [swipe] };
        Assert.Contains("The model was not asked whether it harms meaning.", AndroidFocusOrderReport.Finding(swipe, swipe.Departures[0]),
            StringComparison.Ordinal);
        service.JudgeFocusWith((_, _) => Task.FromResult(new AndroidFocusReply("its answer was not JSON", "fixture")));

        await service.JudgeFocusAsync(graph.Home, report, rig.Marker, null, "fixture", TestContext.Current.CancellationToken);

        Assert.Equal("its answer was not JSON", swipe.Judging?.Problem);
        Assert.Single(swipe.Departures);
        Assert.Contains("The model gave no usable answer on whether it harms meaning (its answer was not JSON); the failure stands on the " +
            "measurement.", AndroidFocusOrderReport.Finding(swipe, swipe.Departures[0]), StringComparison.Ordinal);
        Assert.EndsWith("; 1 failure has no judgement from the model. Every one stays a failure.", AndroidFocusOrderReport.RunSummary([[swipe]]),
            StringComparison.Ordinal);
        // With no picture kept the model is not asked, and the report says why.
        var plain = new AndroidInvestigationReport("Fixture", "Fixture", "Fixture", "Fixture", "Fixture", [], null, null, null)
            { FocusOrders = [unpictured] };
        await service.JudgeFocusAsync(graph.Home, plain, rig.Marker, null, "fixture", TestContext.Current.CancellationToken);
        Assert.Equal("no picture of the screen was kept as testing began, so the model was not asked", unpictured.Judging?.Problem);
    }

    [Fact]
    public void FocusAnswerIsHeldToOneJudgementForEachDepartureAsked()
    {
        IReadOnlyList<(string, int)> asked = [("Swipe", 2), ("Tab", 4)];
        const string swipe = """{"pass":"Swipe","stop":2,"judgement":"unclear","confidence":"low","evidence":"x"}""";
        const string tab = """{"pass":"Tab","stop":4,"judgement":"harms_meaning","confidence":"high","evidence":"y"}""";
        const string rest = ""","hidden":[],"unreached":[]}""";
        var (answer, problem) = AndroidFocusAnswer.Parse($$"""{"departures":[{{swipe}},{{tab}}]{{rest}}""", asked);
        Assert.Null(problem);
        Assert.Equal(["unclear", "harms_meaning"], answer!.Verdicts.Select(verdict => verdict.Judgement));
        string[] wrong =
        [
            "not json",
            $$"""{"departures":[{{swipe}},{{tab}}]}""",
            $$"""{"departures":[{{swipe}}]{{rest}}""",
            $$"""{"departures":[{{swipe}},{{tab}},{{swipe}}]{{rest}}""",
            $$"""{"departures":[{{swipe}},{{tab}}],"extra":1{{rest}}""",
            $$"""{"departures":[{{swipe}},{{tab.Replace("\"Tab\"", "\"Explore\"", StringComparison.Ordinal)}}]{{rest}}""",
            $$"""{"departures":[{{swipe}},{{tab.Replace("4", "5", StringComparison.Ordinal)}}]{{rest}}""",
            $$"""{"departures":[{{swipe}},{{tab.Replace("harms_meaning", "fine", StringComparison.Ordinal)}}]{{rest}}""",
            $$"""{"departures":[{{swipe}},{{tab.Replace("\"y\"", "\"\"", StringComparison.Ordinal)}}]{{rest}}""",
            $$"""{"departures":[{{swipe}},{{tab.Replace("}", ",\"more\":1}", StringComparison.Ordinal)}}]{{rest}}""",
        ];
        Assert.All(wrong, content => Assert.NotNull(AndroidFocusAnswer.Parse(content, asked).Problem));
    }
}
