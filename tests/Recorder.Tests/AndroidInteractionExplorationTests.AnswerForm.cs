using Recorder.Analysis;
using Recorder.Collectors.Android;
using System.Text.Json;
using Recorder.Contracts;

namespace Recorder.Tests;

// L50 swept to every explorer question built as the understanding question was: the picker, moving content, route control
// and focus questions. Each reader names the rule an answer broke and the exact fault, and each question is asked again
// at once with that answer and the fault, until an answer is in form or the same rule is broken again, which is no progress.
public sealed partial class AndroidInteractionExplorationTests
{
    private static readonly string LongEvidence = new('e', 601);

    public static TheoryData<string, string, string> ReaderFaults() => new()
    {
        { "picker", $$"""{"kind":"date","confidence":"high","evidence":"{{LongEvidence}}"}""",
            "its evidence was empty, not on one line, or longer than 600 characters: it was 601 characters long" },
        { "picker", """{"kind":"calendar","confidence":"high","evidence":"A grid of days."}""",
            "its kind was not one of " + string.Join(", ", AndroidPickerAnswer.Kinds) + ": it was \"calendar\"" },
        { "moving", $$"""{"kind":"slide_show","confidence":"high","evidence":"{{LongEvidence}}"}""",
            "its evidence was empty, not on one line, or longer than 600 characters: it was 601 characters long" },
        { "moving", """{"kind":"slide_show","confidence":"sure","evidence":"Slides."}""",
            "its confidence was not one of high, medium, low: it was \"sure\"" },
        { "control", """{"answer":"shown","where":[0,0,5000,10],"hidden_by":"none","confidence":"high","evidence":"There."}""",
            "its box had no area or was not inside the app's window: it was [0,0,5000,10] and the window [0,0,1080,2000]" },
        { "control", """{"answer":"gone","where":[],"hidden_by":"overlay","confidence":"high","evidence":"Not there."}""",
            "its hidden_by was not what hides a hidden control, or none for any other answer: it was \"overlay\" for the answer \"gone\"" },
        { "focus", $$"""{"departures":[{"pass":"Swipe","stop":3,"judgement":"harms_meaning","confidence":"high","evidence":"{{LongEvidence}}"}],"hidden":[],"unreached":[]}""",
            "a departure's evidence was empty, not on one line, or longer than 600 characters: entry 1's evidence was 601 characters long" },
        { "focus", """{"departures":[],"hidden":[],"unreached":[]}""",
            "its answer did not give exactly one judgement for each departure asked about: it gave none for Swipe stop 3" },
    };

    [Theory]
    [MemberData(nameof(ReaderFaults))]
    public void EveryExplorerReaderNamesTheRuleAndTheExactFault(string reader, string content, string problem)
    {
        var said = reader switch
        {
            "picker" => AndroidPickerAnswer.Parse(content).Problem,
            "moving" => AndroidMovingAnswer.Parse(content).Problem,
            "control" => AndroidControlAnswer.Parse(content, new(0, 0, 1080, 2000)).Problem,
            _ => AndroidFocusAnswer.Parse(content, [("Swipe", 3)]).Problem
        };

        Assert.Equal(problem, said);
        Assert.Equal(problem[..problem.IndexOf(": ", StringComparison.Ordinal)], AndroidPlacementModelAnswer.Rule(said!));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFocusAnswerOutOfFormIsAskedAgainWithTheFaultNamedUntilItIsInFormOrMakesNoProgress(bool repeats)
    {
        var rig = new Rig();
        rig.Publish(1, nodes: [Node(0, Viewport)]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(service.Capture()!, PackageName), "Home");
        var (swipe, _) = FocusOrdersWithDepartures();
        var report = new AndroidInvestigationReport("Fixture", "Fixture", "Fixture", "Fixture", "Fixture", [], null, null, null)
            { FocusOrders = [swipe] };
        var stop = swipe.Departures[0].Stop.Number;
        string Answer(string evidence) =>
            $$"""{"departures":[{"pass":"Swipe","stop":{{stop}},"judgement":"harms_meaning","confidence":"high","evidence":"{{evidence}}"}],"hidden":[],"unreached":[]}""";
        var questions = new List<AndroidFocusQuestion>();
        service.JudgeFocusWith((question, _) =>
        {
            questions.Add(question);
            var content = questions.Count == 1 || repeats ? Answer(LongEvidence) : Answer("The fixture's cue.");
            var (answer, problem) = AndroidFocusAnswer.Parse(content, question.Asked, question.AskedHidden, question.AskedUnreached);
            return Task.FromResult(new AndroidFocusReply(problem, "fixture") { Answer = answer, Content = content, Malformed = answer is null });
        });

        await service.JudgeFocusAsync(graph.Home, report, rig.Marker, null, "fixture", TestContext.Current.CancellationToken);

        Assert.Equal(2, questions.Count);
        Assert.Null(questions[0].Correction);
        Assert.Equal(Answer(LongEvidence), questions[1].Correction!.Value.Content);
        Assert.EndsWith(": entry 1's evidence was 601 characters long", questions[1].Correction!.Value.Problem, StringComparison.Ordinal);
        // The answer not used is written to the recording with its fault.
        Assert.Contains(rig.Markers, marker => marker.Contains("the model's answer about the focus on ", StringComparison.Ordinal) &&
            marker.Contains("broke a rule of its form, so it is asked again", StringComparison.Ordinal));
        if (repeats)
        {
            Assert.EndsWith(AndroidInteractionExploration.NoFormProgress, swipe.Judging!.Problem, StringComparison.Ordinal);
            Assert.Null(swipe.VerdictOf(swipe.Departures[0]));
        }
        else
        {
            Assert.Null(swipe.Judging!.Problem);
            Assert.Equal("harms_meaning", swipe.VerdictOf(swipe.Departures[0])?.Judgement);
        }
    }

    [Fact(Timeout = 60_000)]
    public async Task ARouteControlAnswerOutOfFormIsAskedAgainWithTheFaultNamed()
    {
        var token = TestContext.Current.CancellationToken;
        var panel = new SlidingPanel();
        var service = panel.Build();
        var home = service.Capture()!;
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Home");
        var control = new AndroidNavigationControl("Fixture locate", new(200, 70, 290, 110))
            { ClassName = "android.widget.Button", Text = "Fixture locate" };
        var questions = new List<AndroidControlQuestion>();
        service.FindControlsWith((question, _) =>
        {
            questions.Add(question);
            var content = questions.Count == 1
                ? $$"""{"answer":"shown","where":[200,70,290,110],"hidden_by":"none","confidence":"high","evidence":"{{LongEvidence}}"}"""
                : """{"answer":"shown","where":[200,70,290,110],"hidden_by":"none","confidence":"high","evidence":"Drawn over the map."}""";
            var (answer, problem) = AndroidControlAnswer.Parse(content, question.Window);
            return Task.FromResult(new AndroidControlReply(problem, "fixture model") { Answer = answer, Content = content, Malformed = answer is null });
        });

        var again = await service.ControlAgainAsync(graph, graph.Home, control, "Fixture locate", home, PackageName, panel.Rig.Marker, null,
            "fixture", token);

        Assert.Equal(2, questions.Count);
        Assert.EndsWith(": it was 601 characters long", questions[1].Correction!.Value.Problem, StringComparison.Ordinal);
        Assert.True(again.ByModel);
        Assert.Equal(new AndroidNodeBounds(200, 70, 290, 110), again.Box);
    }

    [Fact]
    public void AQuestionAskedAgainEndsWithTheFaultAndTheLastAnswer()
    {
        var request = new ModelRequest("fixture", 1, "Answer in JSON.", "The question.", [], [], new HashSet<string>());

        Assert.Same(request, AndroidAnswerCorrection.Appended(request, null, null));
        var again = AndroidAnswerCorrection.Appended(request, "{\"kind\":\"x\"}", "its kind was not one of a, b: it was \"x\"");
        Assert.Equal("The question.\n\nYour last answer to this same question could not be used, because its kind was not one of a, b: it was " +
            "\"x\". Answer the same question again, in the same JSON, keeping every rule and limit. Your last answer was:\n{\"kind\":\"x\"}", again.Input);
        Assert.Equal(request.Instructions, again.Instructions);
    }

    public static TheoryData<string, string> ProposalFaults() => new()
    {
        { """{"targets":[{"label":"Search","box":[10,10,200,1001]}]}""",
            "a target's box was not four whole numbers from 0 to 1000, left before right and top before bottom: entry 1's box was [10,10,200,1001]" },
        { """{"targets":[{"label":"Map","box":[10,10,200,80]},{"label":"Zoom","box":[300,10,300,80]}]}""",
            "a target's box was not four whole numbers from 0 to 1000, left before right and top before bottom: entry 2's box was [300,10,300,80]" },
        { $$"""{"targets":[{"label":"{{new string('w', 81)}}","box":[10,10,200,80]}]}""",
            "a target's label was empty, not on one line, or longer than 80 characters: entry 1's label was 81 characters long" },
        { """{"targets":[{"label":"Search","box":[10,10,200,80],"kind":"button"}]}""",
            "a target was not an object with only a label and a box: entry 1's did not have exactly the fields label, box" },
        { """{"targets":[{"label":"A","box":[1,1,2,2]},{"label":"B","box":[1,1,2,2]},{"label":"C","box":[1,1,2,2]}]}""",
            "its answer listed more targets than the 2 it was asked for at most: it listed 3" },
        { """{"controls":[]}""", "its answer did not have the form asked for, targets and nothing else: it had the fields controls" },
    };

    [Theory]
    [MemberData(nameof(ProposalFaults))]
    public void ATargetProposalAnswerOutOfFormNamesTheRuleAndTheExactFault(string content, string problem)
    {
        var (proposals, said) = AndroidVisionProposals.Read(content, 2);

        Assert.Null(proposals);
        Assert.Equal(problem, said);
        // The old reader's answer stays as it was: the same answers are used and the same are not.
        Assert.Null(AndroidVisionProposals.Parse(content, 2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATargetProposalAnswerOutOfFormIsAskedAgainUntilItIsInFormOrMakesNoProgress(bool repeats)
    {
        const string bad = """{"targets":[{"label":"Search","box":[10,10,200,1001]}]}""";
        const string good = """{"targets":[{"label":"Search","box":[10,10,200,1000]}]}""";
        var questions = new List<AndroidProposalQuestion>();
        var rejected = new List<string>();

        var reply = await AndroidAnswerForm.AskAsync((AndroidProposalQuestion question, CancellationToken _) =>
        {
            questions.Add(question);
            var content = questions.Count == 1 || repeats ? bad : good;
            var (proposals, problem) = AndroidVisionProposals.Read(content);
            return Task.FromResult(new AndroidProposalReply(problem) { Proposals = proposals, Content = content, Malformed = proposals is null });
        }, new AndroidProposalQuestion(), (_, problem) => rejected.Add(problem), TestContext.Current.CancellationToken);

        Assert.Equal(2, questions.Count);
        Assert.Equal(bad, questions[1].Correction!.Value.Content);
        Assert.EndsWith(": entry 1's box was [10,10,200,1001]", Assert.Single(rejected), StringComparison.Ordinal);
        Assert.Equal(repeats, reply.Proposals is null);
        Assert.Equal(repeats, reply.Problem?.EndsWith(AndroidAnswerForm.NoFormProgress, StringComparison.Ordinal) == true);
    }

    [Fact]
    public void ATargetProposalOrListQuestionAskedAgainEndsWithTheAnswerAndItsFaultAndIsOtherwiseUnchanged()
    {
        var profile = AnthropicSettings.ProjectProfile(AnthropicSettings.Models[0], "fixture");
        var picture = new byte[] { 1, 2, 3 };
        const string fault = "a target's box was not four whole numbers from 0 to 1000, left before right and top before bottom: entry 1's box was [1,1,1,1]";

        var first = AndroidInteractionVision.Build(profile, picture, 40);
        var again = AndroidInteractionVision.Build(profile, picture, 40, "{\"targets\":[]}", fault);
        var list = AndroidListVision.Build(profile, picture, 4, 2, AndroidListAnswer.KindLimit, AndroidListAnswer.WordsLimit);
        var listAgain = AndroidListVision.Build(profile, picture, 4, 2, AndroidListAnswer.KindLimit, AndroidListAnswer.WordsLimit,
            "{\"loads_more\":\"maybe\"}", "its answer gave loads_more as something other than yes, no or unclear: it was \"maybe\"");

        Assert.DoesNotContain("could not be used", first, StringComparison.Ordinal);
        // The request is JSON, so the words are found as JSON gives them.
        Assert.Contains(JsonSerializer.Serialize("Your last answer to this same question could not be used, because " + fault)[1..^1],
            again, StringComparison.Ordinal);
        Assert.DoesNotContain("could not be used", list, StringComparison.Ordinal);
        Assert.Contains(JsonSerializer.Serialize("Your last answer to this same question could not be used, because its answer gave loads_more")[1..^1], listAgain,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AListAnswerOutOfFormIsAskedAgainAndTheAnswerNotUsedIsReported(bool repeats)
    {
        var token = TestContext.Current.CancellationToken;
        var asked = new List<AndroidListQuestion>();
        // With no answer it can use, mapping goes on to the end of the list, as designed, so this list stops growing.
        var list = new ScrollingList(items: 12)
        {
            More = 10, Limit = repeats ? 40 : null, Kinds = FeedKinds, Rows = true,
            Ask = question =>
            {
                asked.Add(question);
                return AndroidListAnswer.Parse(asked.Count == 1 || repeats
                    ? """{"loads_more":"maybe","kinds":["story"],"after_list":""}"""
                    : """{"loads_more":"yes","kinds":["story","photo","tip"],"after_list":""}""", "test model");
            }
        };
        var service = list.Build();

        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);

        Assert.True(asked.Count >= 2, $"{asked.Count} questions");
        Assert.Null(asked[0].Correction);
        Assert.EndsWith(": it was \"maybe\"", asked[1].Correction!.Value.Problem, StringComparison.Ordinal);
        var lines = map!.List!.Lines();
        Assert.Contains(lines, line => line.Contains("was not used because its answer gave loads_more as something other than yes, no or " +
            "unclear: it was \"maybe\", so it was asked again", StringComparison.Ordinal));
        if (repeats)
        {
            Assert.Contains(lines, line => line.Contains("no answer could be used", StringComparison.Ordinal) &&
                line.Contains("which is no progress", StringComparison.Ordinal));
        }
        else
        {
            Assert.Equal(AndroidMapEnd.LoadsMore, map.End);
        }
    }
}
