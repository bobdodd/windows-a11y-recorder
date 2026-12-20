using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A route's control found again: the screen is brought back to the state the control was seen in before the control is
/// counted as not found, and, where the tree still does not hold it, the model is asked where it is.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact(Timeout = 60_000)]
    public async Task ARouteControlUnderContentThatMovedIsFoundAgainAfterTheContentIsMovedBack()
    {
        var token = TestContext.Current.CancellationToken;
        var panel = new SlidingPanel();
        var service = panel.Build();
        var home = service.Capture()!;
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Home");
        var row = home.App.Items!.Nodes.Single(node => node.Text == "Stop 1");
        var control = new AndroidNavigationControl("Stop 1", row.Bounds) { ClassName = row.ClassName, ViewId = row.ViewId, Text = row.Text };
        // The panel slid down out of view, so the row the route taps is no longer in the tree.
        panel.Slide(SlidingPanel.Closed);
        var here = service.Capture()!;
        Assert.Null(AndroidInteractionExploration.Locate(here, control));
        var asked = 0;
        service.FindControlsWith((_, _) =>
        {
            asked++;
            return Task.FromResult(new AndroidControlReply("not used", null));
        });

        var again = await service.ControlAgainAsync(graph, graph.Home, control, "Stop 1", here, PackageName, panel.Rig.Marker, null,
            "fixture", token);

        var status = string.Join("\n", panel.Rig.Markers);
        Assert.False(again.Left, status);
        Assert.False(again.ByModel);
        Assert.NotNull(again.Box);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        // The trees found the row again, so the model was not asked.
        Assert.Equal(0, asked);
        Assert.Contains(panel.Rig.Markers, marker => marker.Contains("content moved since", StringComparison.Ordinal) &&
            marker.Contains("this input is setup, not test evidence", StringComparison.Ordinal));
        Assert.Contains(panel.Rig.Markers, marker => marker.Contains("was found again after the content was brought back", StringComparison.Ordinal));
    }

    [Theory(Timeout = 60_000)]
    [InlineData("shown")]
    [InlineData("gone")]
    [InlineData("none")]
    public async Task ARouteControlTheTreeDoesNotHoldIsLocatedByTheModelOrLeftNotFound(string answer)
    {
        var token = TestContext.Current.CancellationToken;
        var panel = new SlidingPanel();
        var service = panel.Build();
        var home = service.Capture()!;
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Home");
        // A control drawn over the map that the tree does not hold, as on a badly built screen; nothing moved.
        var control = new AndroidNavigationControl("Fixture locate", new(200, 70, 290, 110))
            { ClassName = "android.widget.Button", Text = "Fixture locate" };
        var questions = new List<AndroidControlQuestion>();
        if (answer != "none")
        {
            service.FindControlsWith((question, _) =>
            {
                questions.Add(question);
                var said = answer == "shown" ? new AndroidControlAnswer("shown", new(200, 70, 290, 110), "none", "high", "fixture evidence") :
                    new AndroidControlAnswer("gone", null, "none", "medium", "fixture evidence");
                return Task.FromResult(new AndroidControlReply(null, "fixture model") { Answer = said, Content = "{}" });
            });
        }

        var again = await service.ControlAgainAsync(graph, graph.Home, control, "Fixture locate", home, PackageName, panel.Rig.Marker, null,
            "fixture", token);

        Assert.False(again.Left);
        Assert.Equal(answer == "shown", again.ByModel);
        Assert.Equal(answer == "shown" ? new AndroidNodeBounds(200, 70, 290, 110) : null, again.Box);
        // No content moved and no list was left scrolled, so nothing was sent to bring anything back.
        Assert.Empty(panel.Inputs);
        if (answer == "none")
        {
            Assert.DoesNotContain(panel.Rig.Markers, marker => marker.Contains("asked the model", StringComparison.Ordinal));
            return;
        }
        var asked = Assert.Single(questions);
        Assert.Contains("label \"Fixture locate\"", asked.Control, StringComparison.Ordinal);
        Assert.Contains("box [200,70,290,110]", asked.Control, StringComparison.Ordinal);
        Assert.Contains("Nearby stops", asked.Tree, StringComparison.Ordinal);
        Assert.Contains(panel.Rig.Markers, marker => marker.Contains("asked the model where Fixture locate is on", StringComparison.Ordinal) &&
            marker.Contains("(inference from the model)", StringComparison.Ordinal));
        Assert.Equal(answer == "shown", panel.Rig.Markers.Any(marker => marker.Contains("where the model located it", StringComparison.Ordinal)));
    }

    [Fact(Timeout = 60_000)]
    public async Task AModelThatSaysTheControlScrolledAwayHasTheListScrolledBackOnce()
    {
        var token = TestContext.Current.CancellationToken;
        var panel = new SlidingPanel();
        var service = panel.Build();
        var home = service.Capture()!;
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Home");
        var control = new AndroidNavigationControl("Fixture locate", new(200, 70, 290, 110))
            { ClassName = "android.widget.Button", Text = "Fixture locate" };
        var asked = 0;
        service.FindControlsWith((_, _) =>
        {
            asked++;
            return Task.FromResult(new AndroidControlReply(null, "fixture model")
                { Answer = new AndroidControlAnswer("hidden", null, "scrolled_away", "low", "fixture evidence") });
        });

        var again = await service.ControlAgainAsync(graph, graph.Home, control, "Fixture locate", home, PackageName, panel.Rig.Marker, null,
            "fixture", token);

        Assert.Null(again.Box);
        Assert.Equal(1, asked);
        Assert.Single(panel.Rig.Markers, marker => marker.Contains("the scroll back to the start ended.", StringComparison.Ordinal));
        // The panel is the screen's main container, so the scroll back to its start moved it, and the strict match with no
        // placement host no longer takes the phone to be on the screen: nothing is counted here, and the phone is placed again.
        Assert.True(again.Left);
        Assert.Contains(panel.Rig.Markers, marker => marker.Contains("the phone was no longer on", StringComparison.Ordinal));
    }

    /// <summary>
    /// A menu whose button to a page has other words once the page is found, so the tree no longer holds the route's
    /// control by its words. The model, asked, locates it where it is drawn, and the route taps it there: the page is
    /// investigated and nothing is given up.
    /// </summary>
    [Fact(Timeout = 120_000)]
    public async Task ARouteTapsAControlWhereTheModelLocatedItWhenTheTreeNoLongerHoldsIt()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("menu", "Fixture open menu", "menu"));
        app.Add("menu", 31, Viewport, null, "home", ("first", "Fixture open first page", "first"),
            ("second", "Fixture open second page", "second"));
        app.Add("first", 32, Viewport, null, "menu", ("stay_first", "Fixture stay first", null));
        app.Add("second", 33, Viewport, null, "menu", ("stay_second", "Fixture stay second", null));
        app.Tapped = label =>
        {
            if (label == "Fixture open first page")
            {
                app.Relabel("menu", 0, "Fixture open the first page");
            }
        };
        var asked = new List<AndroidControlQuestion>();
        service.FindControlsWith((question, _) =>
        {
            asked.Add(question);
            // The first button of a screen is drawn at [10,20,290,70].
            return Task.FromResult(new AndroidControlReply(null, "fixture model")
                { Answer = new AndroidControlAnswer("shown", new(10, 20, 290, 70), "none", "high", "fixture evidence") });
        });
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        Assert.True(app.Asked == 0, status);
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        Assert.DoesNotContain(rig.Markers, marker => marker.Contains("was not found again", StringComparison.Ordinal));
        Assert.Contains(asked, question => question.Control.Contains("\"Fixture open first page\"", StringComparison.Ordinal));
        Assert.Contains(rig.Markers, marker => marker.Contains("where the model located it", StringComparison.Ordinal));
    }

    [Fact]
    public void AControlAnswerIsReadOnlyInTheFormTheModelIsGiven()
    {
        var window = new AndroidNodeBounds(0, 60, 300, 500);
        var (shown, problem) = AndroidControlAnswer.Parse(
            """{"answer":"shown","where":[10,70,90,110],"hidden_by":"none","confidence":"high","evidence":"a button over the map"}""", window);
        Assert.Null(problem);
        Assert.Equal(new AndroidNodeBounds(10, 70, 90, 110), shown!.Where);
        var (hidden, _) = AndroidControlAnswer.Parse(
            """{"answer":"hidden","where":[],"hidden_by":"moved_content","confidence":"medium","evidence":"the sheet covers it"}""", window);
        Assert.Equal("moved_content", hidden!.HiddenBy);
        Assert.Null(hidden.Where);
        string[] wrong =
        [
            "not json",
            """{"answer":"shown","where":[],"hidden_by":"none","confidence":"high","evidence":"x"}""",
            """{"answer":"gone","where":[1,70,9,80],"hidden_by":"none","confidence":"high","evidence":"x"}""",
            """{"answer":"shown","where":[10,10,90,50],"hidden_by":"none","confidence":"high","evidence":"x"}""",
            """{"answer":"shown","where":[90,70,10,110],"hidden_by":"none","confidence":"high","evidence":"x"}""",
            """{"answer":"hidden","where":[],"hidden_by":"none","confidence":"high","evidence":"x"}""",
            """{"answer":"gone","where":[],"hidden_by":"overlay","confidence":"high","evidence":"x"}""",
            """{"answer":"gone","where":[],"hidden_by":"none","confidence":"sure","evidence":"x"}""",
            """{"answer":"gone","where":[],"hidden_by":"none","confidence":"high","evidence":""}""",
            """{"answer":"gone","where":[],"hidden_by":"none","confidence":"high","evidence":"x","extra":1}""",
        ];
        Assert.All(wrong, content => Assert.NotNull(AndroidControlAnswer.Parse(content, window).Problem));
    }

    [Fact]
    public void AControlIsOutlinedOnTheReferencePictureWhereItWasInPhonePixels()
    {
        // The app's part of a 300 by 500 display with a 60 pixel bar on top, at half size.
        var picture = new AndroidLivePreviewFrame(1, 150, 220, new byte[150 * 220 * 3]);
        var marked = AndroidPictureMark.Outlined(picture, new(100, 160, 200, 260), top: 60, width: 300);
        var rgb = marked.Rgb.ToArray();
        byte[] At(int x, int y) => [rgb[(y * 150 + x) * 3], rgb[(y * 150 + x) * 3 + 1], rgb[(y * 150 + x) * 3 + 2]];
        // The box's top left corner is at (50, 50) in the picture: outlined there, and not inside.
        Assert.Equal(new byte[] { 255, 0, 255 }, At(50, 50));
        Assert.Equal(new byte[] { 255, 0, 255 }, At(100, 75));
        Assert.Equal(new byte[] { 0, 0, 0 }, At(75, 75));
        Assert.Equal(new byte[] { 0, 0, 0 }, At(10, 10));
        // The picture given is not changed.
        Assert.All(picture.Rgb.ToArray(), value => Assert.Equal(0, value));
    }

    /// <summary>
    /// A tap that opens a window of the app's own, which the model judges a full-screen overlay over the screen it opened
    /// from: it is an overlay over that screen, in a window of its own, not a screen, and is named and reported so. Without
    /// the model's judgement the same window is a screen, as before.
    /// </summary>
    [Theory(Timeout = 120_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewWindowTheModelJudgesAnOverlayIsAnOverlayOverTheScreenItOpenedFrom(bool judged)
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("prompt", "Fixture open prompt", "prompt"));
        app.Add("prompt", 40, Viewport, null, "home", ("stay", "Fixture stay prompt", null));
        var answered = false;
        service.PlaceScreensWith((question, _) =>
        {
            if (judged && !answered && question.Tree.Contains("Fixture stay prompt", StringComparison.Ordinal))
            {
                answered = true;
                return Task.FromResult(new AndroidPlacementModelReply(null, "fixture model")
                {
                    Answer = new AndroidPlacementModelAnswer("new", null, 1, "full_screen_overlay", [], [], "", null, "high",
                        "a sign-in prompt with a close control"),
                    Content = "{}"
                });
            }
            return Task.FromResult(new AndroidPlacementModelReply("the fixture gives no answer", "fixture model"));
        });
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        var prompt = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture stay prompt"));
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        if (!judged)
        {
            Assert.Equal(AndroidScreenRelation.None, prompt.Relation);
            Assert.False(prompt.OwnWindow);
            return;
        }
        Assert.True(prompt.Relation == AndroidScreenRelation.Overlay, status);
        Assert.True(prompt.OwnWindow);
        Assert.Same(graph.Home, prompt.Parent);
        Assert.Null(prompt.Panel);
        Assert.StartsWith("Overlay ", prompt.Name, StringComparison.Ordinal);
        Assert.Contains(graph.Hierarchy(), line => line.Contains("an overlay over", StringComparison.Ordinal) &&
            line.Contains("in a window of its own", StringComparison.Ordinal));
        Assert.Contains(graph.Describe(), line => line.Contains("It is an overlay over", StringComparison.Ordinal) &&
            line.Contains("in a window of its own", StringComparison.Ordinal));
    }
    /// <summary>
    /// A close control on an overlay in a window of its own, which the model judged an overlay over the screen it opened
    /// from: the tap that brings that screen to the front closed the overlay, and is counted so, not as opening another
    /// screen.
    /// </summary>
    [Fact(Timeout = 120_000)]
    public async Task ACloseControlThatClosesAnOverlayInItsOwnWindowIsCountedAsClosingIt()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("prompt", "Fixture open prompt", "prompt"));
        app.Add("prompt", 40, Viewport, null, "home", ("close", "Fixture close prompt", "home"));
        var answered = false;
        service.PlaceScreensWith((question, _) =>
        {
            if (!answered && question.Tree.Contains("Fixture close prompt", StringComparison.Ordinal))
            {
                answered = true;
                return Task.FromResult(new AndroidPlacementModelReply(null, "fixture model")
                {
                    Answer = new AndroidPlacementModelAnswer("new", null, 1, "full_screen_overlay", [], [], "", null, "high",
                        "a sign-in prompt with a close control"),
                    Content = "{}"
                });
            }
            return Task.FromResult(new AndroidPlacementModelReply("the fixture gives no answer", "fixture model"));
        });
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        var prompt = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture close prompt"));
        Assert.True(prompt.Relation == AndroidScreenRelation.Overlay, status);
        var visit = report.Screens.First(entry => ReferenceEquals(entry.Screen, prompt));
        var closing = Assert.Single(visit.Input!.Findings);
        Assert.True(closing.TouchOutcome == AndroidTouchOutcome.ClosedPanel, string.Join(" | ", closing.DirectTouch) + "\n" + status);
        Assert.Contains(closing.DirectTouch, line => line.Contains($"the tap closed {prompt.Name}", StringComparison.Ordinal) &&
            line.Contains($"{graph.Home.Name}, which {prompt.Name} is over", StringComparison.Ordinal));
        Assert.Contains("1 closed the panel it was on", AndroidInvestigationSummary.Build(visit.Discovery.Proposals!,
            visit.Rematch ?? visit.Discovery.Tree, visit.Input, null).Counts.Single(line =>
                line.StartsWith(AndroidInvestigationSummary.TouchMethod, StringComparison.Ordinal)), StringComparison.Ordinal);
    }
}
