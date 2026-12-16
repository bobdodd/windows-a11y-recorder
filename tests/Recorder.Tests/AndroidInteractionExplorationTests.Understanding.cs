using Recorder.Analysis;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Screen understanding with names (stage 3b, changes 2 and 3): each new screen, overlay and dialog is asked about once, on
// its first visit, and the name the model gives is kept with the place's number. A failed question leaves the number.
public sealed partial class AndroidInteractionExplorationTests
{
    private static string Understood(string name, string kind = "screen", string over = "") =>
        $$"""{"name":"{{name}}","kind":"{{kind}}","over":"{{over}}","purpose":"Shows the {{name}}.","parts":[{"name":"Main area","role":"content","picture":0,"box":[0,100,1000,900],"in_tree":true}],"states":[{"fact":"Scroll position","value":"top","seen":"the first item is shown"}],"opens_overlays":["A menu button opens a menu"],"not_in_tree":[{"description":"An unlabelled icon","picture":0,"box":[10,10,90,60]}]}""";

    [Fact]
    public async Task EachNewPlaceIsUnderstoodOnceAndNamedBesideItsNumber()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"), ("dialog", "Fixture show dialog", "dialog"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"));
        app.Add("dialog", 31, new(30, 150, 270, 350), "home", "home", ("ok", "Fixture dialog OK", "home"));
        app.Show("home");
        var questions = new List<AndroidUnderstandingQuestion>();
        service.UnderstandScreensWith((question, _) =>
        {
            questions.Add(question);
            var name = question.Place switch
            {
                "Screen 1" => "Trip planner",
                "Screen 2" => "Trip details",
                _ => "Leave the trip"
            };
            var content = Understood(name, question.Place.StartsWith("Dialog", StringComparison.Ordinal) ? "overlay" : "screen");
            var (understanding, problem) = AndroidScreenUnderstanding.Parse(content, question.Pictures.Count);
            return Task.FromResult(new AndroidUnderstandingAnswer(problem, "test model")
                { Understanding = understanding, Content = content, Request = "hash" });
        });
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal(["Screen 1", "Screen 2", "Dialog 3"], questions.Select(question => question.Place));
        Assert.Equal(["Screen 1, Trip planner", "Screen 2, Trip details", "Dialog 3, Leave the trip"],
            report.Graph!.Screens.Select(screen => screen.Name));
        Assert.Equal(["Screen 1", "Screen 2", "Dialog 3"], report.Graph.Screens.Select(screen => screen.Numbered));
        Assert.All(questions, question => Assert.Single(question.Pictures));
        // Each later question is told the names given before it, so the model can keep them apart.
        Assert.Equal(["Trip planner"], questions[1].NamesUsed);
        Assert.Contains("Screen 1", questions[1].Reached);
        Assert.Contains("taken as its home", questions[0].Reached);
        Assert.Contains(rig.Markers, marker => marker.Contains("Screen 2 is named \"Trip details\" by the model; this is inference.",
            StringComparison.Ordinal));
        Assert.Single(rig.Markers, marker => marker.Contains("Recorder screen understanding", StringComparison.Ordinal) &&
            marker.Contains("Screen 1:", StringComparison.Ordinal) && marker.Contains("\"request_sha256\":\"hash\"", StringComparison.Ordinal));
        // The report's headings use the names, and say what the model judged each place to be.
        var dialog = report.Graph.Screens[2];
        Assert.Equal("Dialog 3, Leave the trip", AndroidScreenUnderstandingReport.Heading(dialog));
        Assert.StartsWith("The complex vision model, test model, named it \"Leave the trip\" and judged it an overlay over a screen",
            AndroidScreenUnderstandingReport.Opening(dialog), StringComparison.Ordinal);
        Assert.Empty(AndroidScreenUnderstandingReport.Notes(dialog));
        Assert.Equal(["Part: Main area, content.", "Can change: Scroll position; now top; seen from the first item is shown.",
            "Likely opens an overlay: A menu button opens a menu."], AndroidScreenUnderstandingReport.Lines(dialog.Understanding!));
        Assert.Same(dialog.UnderstandingPictures[0], dialog.UnderstandingPictures.Single());
    }

    [Fact]
    public async Task ANameAlreadyGivenIsAskedForOnceMoreAndKeptWhenItStillRepeats()
    {
        foreach (var renames in new[] { true, false })
        {
            var (_, app, service, _) = ExplorationRig();
            app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"));
            app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"));
            app.Show("home");
            var questions = new List<AndroidUnderstandingQuestion>();
            service.UnderstandScreensWith((question, _) =>
            {
                questions.Add(question);
                var name = question.Repeated is not null && renames ? "Trip details" : "Trip planner";
                var content = Understood(name);
                return Task.FromResult(new AndroidUnderstandingAnswer(null, "test model")
                    { Understanding = AndroidScreenUnderstanding.Parse(content, 1).Understanding, Content = content });
            });
            var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

            Assert.Equal(3, questions.Count);
            Assert.Equal(("Trip planner", "Screen 1, Trip planner"), (questions[2].Repeated!.Value.Name, questions[2].Repeated!.Value.Place));
            var detail = report.Graph!.Screens[1];
            Assert.Equal(renames ? "Screen 2, Trip details" : "Screen 2, Trip planner", detail.Name);
            Assert.Equal(renames, detail.RenamedOnce);
            Assert.Equal(renames ? null : report.Graph.Screens[0], detail.NamedLike);
            Assert.Contains(AndroidScreenUnderstandingReport.Notes(detail), note => note.Contains(renames ? "asked once more" : "numbers tell them apart",
                StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task APlaceTheModelCouldNotNameKeepsItsNumberAndTheReportSaysWhy()
    {
        var (_, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"));
        app.Show("home");
        var asked = 0;
        service.UnderstandScreensWith((question, _) =>
        {
            asked++;
            return question.Place == "Screen 1" ? throw new InvalidOperationException("fails") :
                Task.FromResult(new AndroidUnderstandingAnswer("its answer was not JSON", "test model") { Content = "no" });
        });
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal(2, asked);
        Assert.Equal("Exploration finished: every screen found in the app was investigated.", report.Status);
        var (home, detail) = (report.Graph!.Screens[0], report.Graph.Screens[1]);
        Assert.Equal(["Screen 1", "Screen 2"], report.Graph.Screens.Select(screen => screen.Name));
        Assert.Equal("the model question failed", home.UnderstandingProblem);
        Assert.Equal($"Screen 2: {detail.Label}", AndroidScreenUnderstandingReport.Heading(detail));
        Assert.Equal("The model's name is missing: its answer was not JSON. The place is named by its number and its Android titles, as before.",
            AndroidScreenUnderstandingReport.Opening(detail));
    }

    [Fact]
    public async Task WithNoModelQuestionPlacesKeepTheirNumbersAsBefore()
    {
        var (_, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"));
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal(["Screen 1", "Screen 2"], report.Graph!.Screens.Select(screen => screen.Name));
        Assert.All(report.Graph.Screens, screen => Assert.Null(AndroidScreenUnderstandingReport.Opening(screen)));
        Assert.Equal($"Screen 1, {report.Graph.Screens[0].Label}", AndroidScreenUnderstandingReport.SummaryName(report.Graph.Screens[0]));
    }

    [Fact]
    public void TheUnderstandingAnswerIsReadOnlyInItsOwnFormAndWithinItsLimits()
    {
        var (good, none) = AndroidScreenUnderstanding.Parse(Understood("Trip planner"), 2);
        Assert.Null(none);
        Assert.Equal(("Trip planner", "screen", null), (good!.Name, good.Kind, good.Over));
        Assert.Equal(new AndroidNodeBounds(10, 10, 90, 60), Assert.Single(good.NotInTree).Box);
        // Written back in the answer's own form, it reads the same.
        Assert.Equal(good.ToJson(), AndroidScreenUnderstanding.Parse(good.ToJson(), 2).Understanding!.ToJson());

        Assert.Equal("its answer was not JSON", AndroidScreenUnderstanding.Parse("not json", 1).Problem);
        Assert.StartsWith("its answer did not have exactly the fields", AndroidScreenUnderstanding.Parse("""{"name":"x"}""", 1).Problem,
            StringComparison.Ordinal);
        Assert.StartsWith("its name was empty", AndroidScreenUnderstanding.Parse(Understood(new string('n', 61)), 1).Problem,
            StringComparison.Ordinal);
        Assert.Null(AndroidScreenUnderstanding.Parse(Understood(new string('n', 60)), 1).Problem);
        Assert.StartsWith("its kind was not one of", AndroidScreenUnderstanding.Parse(Understood("Trip planner", "page"), 1).Problem,
            StringComparison.Ordinal);
        // A box on a picture the question did not have is not used, and nothing in the answer is repaired.
        var onPicture = Understood("Trip planner").Replace("\"picture\":0,\"box\":[10", "\"picture\":1,\"box\":[10", StringComparison.Ordinal);
        Assert.StartsWith("the controls not in the tree were not", AndroidScreenUnderstanding.Parse(onPicture, 1).Problem, StringComparison.Ordinal);
        Assert.Null(AndroidScreenUnderstanding.Parse(onPicture, 2).Problem);
        var backwards = Understood("Trip planner").Replace("[10,10,90,60]", "[90,10,10,60]", StringComparison.Ordinal);
        Assert.NotNull(AndroidScreenUnderstanding.Parse(backwards, 1).Problem);
        Assert.True(AndroidScreenUnderstanding.SameName("  Trip   planner ", "trip planner"));
        Assert.False(AndroidScreenUnderstanding.SameName(null, "trip planner"));
    }

    [Fact]
    public void TheBriefGivesEveryVisibleNodeButNeverAPasswordFieldsText()
    {
        var rig = new Rig();
        rig.Publish(2, nodes: [
            Node(0, Viewport) with { ClassName = "android.widget.FrameLayout" },
            Node(1, new(0, 0, 300, 40)) with { Parent = 0, Text = "Sign in", Heading = true, PaneTitle = "Account" },
            Node(2, new(0, 50, 300, 90)) with { Parent = 0, ClassName = "android.widget.EditText", Password = true, Text = "hunter2",
                Hint = "hunter2 hint", ViewId = "org.example:id/secret", Editable = true },
            Node(3, new(0, 100, 300, 140)) with { Parent = 0, Clickable = true },
            Node(4, new(0, 150, 300, 190)) with { Parent = 0, Text = "Hidden", VisibleToUser = false }]);
        var app = rig.Service(() => throw new InvalidOperationException()).Capture()!.App!;

        var tree = AndroidScreenBrief.Tree(app);
        var lines = tree.Split('\n');
        Assert.Equal(4, lines.Length);
        Assert.StartsWith("FrameLayout", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("  ", lines[1], StringComparison.Ordinal);
        Assert.Contains("text=\"Sign in\"", lines[1], StringComparison.Ordinal);
        Assert.Contains("id=secret password field", lines[2], StringComparison.Ordinal);
        Assert.DoesNotContain("hunter2", tree, StringComparison.Ordinal);
        // A control the app left unnamed is still given.
        Assert.Contains("flags=c", lines[3], StringComparison.Ordinal);
        Assert.DoesNotContain("Hidden", tree, StringComparison.Ordinal);
        Assert.Equal(["pane title: Account", "first heading: Sign in"], AndroidScreenBrief.Titles(app).Where(title => !title.StartsWith("window", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheUnderstandingRequestHoldsTheDescriptionPicturesAndLimitsButNeverThePassword()
    {
        var profile = AnthropicSettings.ProjectProfile(AnthropicSettings.Models[0], "fixture");
        var description = ProjectDescription.Typed("Plans trips by bus.", "Stops near home.", "Do not buy tickets.", "protected-secret");
        var limits = new AndroidScreenUnderstandingVision.Limits(AndroidScreenUnderstanding.NameLimit, AndroidScreenUnderstanding.OverLimit,
            AndroidScreenUnderstanding.PurposeLimit, AndroidScreenUnderstanding.PartLimit, AndroidScreenUnderstanding.PartWordsLimit,
            AndroidScreenUnderstanding.RoleLimit, AndroidScreenUnderstanding.StateLimit, AndroidScreenUnderstanding.FactLimit,
            AndroidScreenUnderstanding.ValueLimit, AndroidScreenUnderstanding.SeenLimit, AndroidScreenUnderstanding.OpensLimit,
            AndroidScreenUnderstanding.OpensWordsLimit, AndroidScreenUnderstanding.UnexposedLimit, AndroidScreenUnderstanding.UnexposedWordsLimit);
        var request = AndroidScreenUnderstandingVision.Build(profile, description, "Screen 2", "FrameLayout [0,0,10,10]",
            AndroidScreenBrief.FlagKey, ["first heading: Plan"], "It was reached from Screen 1.", ["Trip planner"], [[1], [2], [3]],
            AndroidScreenUnderstanding.Kinds, limits, ("Trip planner", "Screen 1, Trip planner", "{}"));
        var text = System.Text.Json.Nodes.JsonNode.Parse(request)!.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

        Assert.Contains("Purpose: Plans trips by bus.", text, StringComparison.Ordinal);
        Assert.Contains("Pictures 1 to 2 are the place's scrolling content", text, StringComparison.Ordinal);
        Assert.Contains("is an overlay, never a screen", text, StringComparison.Ordinal);
        Assert.Contains("Limits, in characters: name 60,", text, StringComparison.Ordinal);
        Assert.Contains("Names already given to other places: \\\"Trip planner\\\"", text, StringComparison.Ordinal);
        Assert.Contains("that is already the name of Screen 1, Trip planner", text, StringComparison.Ordinal);
        Assert.Contains("\"enum\":[\"screen\",\"overlay\",\"full_screen_overlay\",\"other_app_window\",\"loading\",\"unclear\"]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("protected-secret", text, StringComparison.Ordinal);
        Assert.DoesNotContain("protected-secret", AndroidScreenUnderstandingVision.DescriptionJson(description), StringComparison.Ordinal);
        Assert.Equal("null", AndroidScreenUnderstandingVision.DescriptionJson(null));
        Assert.Throws<ArgumentException>(() => AndroidScreenUnderstandingVision.Build(profile, null, "Screen 2", "", "", [], "", [], [],
            AndroidScreenUnderstanding.Kinds, limits));
    }

    [Fact]
    public void TheModelsBoxesAreDrawnOnlyInsideTheirPicture()
    {
        Assert.Equal(new AndroidNodeBounds(30, 50, 270, 450), AndroidScreenUnderstandingReport.Pixels(new(100, 100, 900, 900), 300, 500));
        Assert.Null(AndroidScreenUnderstandingReport.Pixels(new(100, 100, 1001, 900), 300, 500));
        Assert.Null(AndroidScreenUnderstandingReport.Pixels(new(100, 100, 100, 900), 300, 500));
        Assert.Equal("the screenshot", AndroidScreenUnderstandingReport.PictureWords(0, 3));
        Assert.Equal("part 2 of 2 of the stitched screen", AndroidScreenUnderstandingReport.PictureWords(2, 3));
    }
}
