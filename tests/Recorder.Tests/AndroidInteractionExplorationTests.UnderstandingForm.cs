using Recorder.Collectors.Android;

namespace Recorder.Tests;

// L50: an understanding answer that breaks a rule of its form is asked again at once, with that answer and the rule it
// broke with the exact fault named, as the placement question is, until the model gives one in the form asked or breaks a
// rule it broke before, which is no progress. The place then keeps its number and the report says why. Nothing in an
// answer is repaired.
public sealed partial class AndroidInteractionExplorationTests
{
    private static string WithStateValue(string content, string value) =>
        content.Replace("\"value\":\"top\"", $"\"value\":\"{value}\"", StringComparison.Ordinal);

    public static TheoryData<string, string> FormFaults()
    {
        var good = Understood("Trip planner");
        return new()
        {
            { WithStateValue(good, new string('v', 163)), "its states were not a list of at most 20 facts, each with a fact of up to 80 characters, " +
                "a value of up to 120 and how it was seen in up to 200: entry 1 had a value that was 163 characters long" },
            { Understood(new string('n', 61)), "its name was empty, not on one line, or longer than 60 characters: it was 61 characters long" },
            { good.Replace("\"purpose\":\"Shows the Trip planner.\"", "\"purpose\":\"  \"", StringComparison.Ordinal),
                "its purpose was empty, not on one line, or longer than 400 characters: it was empty" },
            { good.Replace("\"role\":\"content\"", "\"role\":\"" + new string('r', 41) + "\"", StringComparison.Ordinal),
                "its parts were not a list of at most 40 parts, each with a name of up to 80 characters, a role of up to 40, a picture " +
                "number from 0 to 0, a box from 0 to 1000 and whether it is in the tree: entry 1 had a role that was 41 characters long" },
            { good.Replace("\"picture\":0,\"box\":[0,100", "\"picture\":3,\"box\":[0,100", StringComparison.Ordinal),
                "its parts were not a list of at most 40 parts, each with a name of up to 80 characters, a role of up to 40, a picture " +
                "number from 0 to 0, a box from 0 to 1000 and whether it is in the tree: entry 1 had a picture number that was not from 0 to 0" },
            { good.Replace("[\"A menu button opens a menu\"]", "[\"A menu button opens a menu\",\"\"]", StringComparison.Ordinal),
                "the controls that open overlays were not a list of at most 20 entries of up to 160 characters: entry 2 was empty" },
        };
    }

    [Theory]
    [MemberData(nameof(FormFaults))]
    public void AnUnderstandingAnswerOutOfFormNamesTheRuleAndTheExactFault(string content, string problem)
    {
        var (understanding, said) = AndroidScreenUnderstanding.Parse(content, 1);

        Assert.Null(understanding);
        Assert.Equal(problem, said);
        // The rule is the words before the exact fault, so a second answer breaking it again is seen as no progress.
        Assert.Equal(problem[..problem.IndexOf(": ", StringComparison.Ordinal)], AndroidPlacementModelAnswer.Rule(said!));
    }

    [Theory]
    [InlineData("fixed")]
    [InlineData("same fault")]
    [InlineData("other fault, then fixed")]
    [InlineData("other fault, then the first again")]
    public async Task AnUnderstandingAnswerOutOfFormIsAskedAgainWithTheFaultNamedUntilItIsInFormOrMakesNoProgress(string model)
    {
        var (_, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"));
        app.Show("home");
        var longValue = WithStateValue(Understood("Trip details"), new string('v', 163));
        var longName = Understood(new string('n', 61));
        var questions = new List<AndroidUnderstandingQuestion>();
        service.UnderstandScreensWith((question, _) =>
        {
            questions.Add(question);
            var asked = questions.Count(earlier => earlier.Place == question.Place);
            var content = question.Place == "Screen 1" ? Understood("Trip planner") : (model, asked) switch
            {
                (_, 1) => longValue,
                ("fixed", _) or ("other fault, then fixed", 3) => Understood("Trip details"),
                ("same fault", _) => longValue,
                (_, 2) => longName,
                _ => longValue
            };
            var (understanding, problem) = AndroidScreenUnderstanding.Parse(content, question.Pictures.Count);
            return Task.FromResult(new AndroidUnderstandingAnswer(problem, "test model")
                { Understanding = understanding, Content = content, Malformed = understanding is null });
        });
        var report = await NoInputWithoutActivity(app.ExploreAsync(service, TestContext.Current.CancellationToken));

        var detail = report.Graph!.Screens[1];
        var asks = questions.Where(question => question.Place == "Screen 2").ToArray();
        Assert.Equal(model is "fixed" or "same fault" ? 2 : 3, asks.Length);
        Assert.Null(asks[0].Correction);
        // Each question asked again carries the answer before it and the rule it broke with the exact fault.
        Assert.Equal(longValue, asks[1].Correction!.Value.Content);
        Assert.EndsWith(": entry 1 had a value that was 163 characters long", asks[1].Correction!.Value.Problem, StringComparison.Ordinal);
        if (asks.Length == 3)
        {
            Assert.Equal(longName, asks[2].Correction!.Value.Content);
            Assert.EndsWith(": it was 61 characters long", asks[2].Correction!.Value.Problem, StringComparison.Ordinal);
        }
        if (model is "fixed" or "other fault, then fixed")
        {
            Assert.Equal("Screen 2, Trip details", detail.Name);
            Assert.Null(detail.UnderstandingProblem);
        }
        else
        {
            // No progress: the place keeps its number, and the report says what was wrong and that it was asked again.
            Assert.Equal("Screen 2", detail.Name);
            Assert.StartsWith("its states were not a list", detail.UnderstandingProblem, StringComparison.Ordinal);
            Assert.EndsWith("; asked again with its answer and the problem named, it broke the same rule again, which is no progress",
                detail.UnderstandingProblem, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AnAnswerThatIsNotOutOfFormIsNotAskedAgain()
    {
        // A failed question, or an answer with no content, is not a form fault: asking again with it named cannot help.
        var (_, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"));
        app.Show("home");
        var asked = 0;
        service.UnderstandScreensWith((question, _) =>
        {
            asked++;
            return Task.FromResult(new AndroidUnderstandingAnswer("its answer was empty, cut off, refused, or longer than the project's answer cap",
                "test model"));
        });
        var report = await NoInputWithoutActivity(app.ExploreAsync(service, TestContext.Current.CancellationToken));

        Assert.Equal(2, asked);
        Assert.All(report.Graph!.Screens, screen => Assert.StartsWith("its answer was empty", screen.UnderstandingProblem, StringComparison.Ordinal));
    }
}
