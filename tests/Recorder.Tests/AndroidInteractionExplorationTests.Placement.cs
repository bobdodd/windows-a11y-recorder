using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Step 3 part 4c: the explorer's checks and arrivals ask the placement host, with a scripted model. Everything here is
// synthetic.
public sealed partial class AndroidInteractionExplorationTests
{
    private static string PlacementAnswer(string answer, int place = 0, int over = 0, string newKind = "none") =>
        $$"""{"answer":"{{answer}}","place":{{place}},"over":{{over}},"new_kind":"{{newKind}}","overlays_open":[],"state":[],"differs":"","runner_up":0,"confidence":"high","evidence":"Scripted for the test.","waiting":"none","indicator":"","indicator_box":[]}""";

    /// <summary>
    /// A scripted model: the first question whose tree holds <paramref name="word"/> is answered with
    /// <paramref name="content"/>; every other question has no usable answer, so the tree channel decides there.
    /// </summary>
    private static Action<AndroidInteractionExploration> ModelAnswersOnce(string word, string content, List<AndroidPlacementQuestion> questions) =>
        service => service.PlaceScreensWith((question, _) =>
        {
            questions.Add(question);
            if (question.Tree.Contains(word, StringComparison.Ordinal) && !questions.SkipLast(1).Any(asked => asked.Tree.Contains(word, StringComparison.Ordinal)))
            {
                var (answer, problem) = AndroidPlacementModelAnswer.Parse(content, question.Numbers);
                return Task.FromResult(new AndroidPlacementModelReply(problem, "scripted") { Answer = answer, Content = content });
            }
            return Task.FromResult(new AndroidPlacementModelReply("not scripted", "scripted"));
        });

    [Fact]
    public async Task ANewPlaceTheModelJudgesAnOverlayIsAnOverlayOverTheScreenItOpenedFromWhenTheTreesShowNoPanel()
    {
        // The second screen replaces the first's content in the same window; the trees show no panel, so without the model
        // it is a screen of its own. The model judges it an overlay: it is one, over the whole window.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        app.Add("s1", null, Chain(app, 1, 2));
        app.Add("s2", "s1", Chain(app, 2, 2));
        app.Opens("s1", "next1", "s2");
        app.Show("s1");
        var questions = new List<AndroidPlacementQuestion>();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++,
            configure: ModelAnswersOnce("partc", PlacementAnswer("new", over: 1, newKind: "overlay"), questions));

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(asked == 0, status);
        Assert.True(graph.Screens.Count == 2, status);
        Assert.Equal(AndroidScreenRelation.Overlay, graph.Screens[1].Relation);
        Assert.Same(graph.Home, graph.Screens[1].Parent);
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
        Assert.Contains(rig.Markers, marker => marker.Contains("Recorder placement:", StringComparison.Ordinal) &&
            marker.Contains("by the model", StringComparison.Ordinal));
        Assert.NotEmpty(questions);
    }

    [Fact]
    public async Task ANewPlaceTheModelJudgesAScreenIsAScreenEvenWhereTheTreesShowAPanel()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var stay = app.Button(1, "stay", "Fixture stay", new(10, 20, 290, 70));
        var open = app.Button(2, "open", "Fixture open panel", new(10, 80, 290, 130));
        var card = Node(3, new(30, 200, 270, 400)) with
        {
            WindowId = 11, ClassName = "android.widget.FrameLayout", PaneTitle = "Fixture panel"
        };
        var close = app.Button(4, "close", "Fixture close", new(50, 300, 250, 350)) with { Parent = 3 };
        app.Add("home", null, stay, open);
        app.Add("panel", "home", stay, open, card, close);
        app.Opens("home", "open", "panel");
        app.Opens("panel", "close", "home");
        app.Show("home");
        var questions = new List<AndroidPlacementQuestion>();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++,
            configure: ModelAnswersOnce("Fixture close", PlacementAnswer("new", newKind: "screen"), questions));

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(graph.Screens.Count == 2, status);
        Assert.NotEqual(AndroidScreenRelation.Overlay, graph.Screens[1].Relation);
        Assert.Contains(rig.Markers, marker => marker.Contains("the trees showed a panel over the screen, but the model judged a screen of its own",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithNoModelThePanelTheTreesShowIsAnOverlayOverTheScreenItOpenedFrom()
    {
        // The tree channel alone scores the panel's tree close to the screen it opened over: the trees before and after the
        // tap decide, and the panel is an overlay.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var stay = app.Button(1, "stay", "Fixture stay", new(10, 20, 290, 70));
        var open = app.Button(2, "open", "Fixture open panel", new(10, 80, 290, 130));
        var card = Node(3, new(30, 200, 270, 400)) with
        {
            WindowId = 11, ClassName = "android.widget.FrameLayout", PaneTitle = "Fixture panel"
        };
        var close = app.Button(4, "close", "Fixture close", new(50, 300, 250, 350)) with { Parent = 3 };
        app.Add("home", null, stay, open);
        app.Add("panel", "home", stay, open, card, close);
        app.Opens("home", "open", "panel");
        app.Opens("panel", "close", "home");
        app.Show("home");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { });

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.Equal(AndroidScreenRelation.Overlay, graph.Screens[1].Relation);
        Assert.Contains(rig.Markers, marker => marker.Contains("Recorder placement:", StringComparison.Ordinal) &&
            marker.Contains("the trees show a panel that opened over", StringComparison.Ordinal));
        Assert.True(graph.Screens.Count == 2, status);
    }
    /// <summary>A screen with two buttons, and a panel in its window that the second opens and its close button closes.</summary>
    private static (InWindowApp App, AndroidTreeNode Card) PanelApp(Rig rig)
    {
        var app = new InWindowApp(rig);
        var stay = app.Button(1, "stay", "Fixture stay", new(10, 20, 290, 70));
        var open = app.Button(2, "open", "Fixture open panel", new(10, 80, 290, 130));
        var card = Node(3, new(30, 200, 270, 400)) with
        {
            WindowId = 11, ClassName = "android.widget.FrameLayout", PaneTitle = "Fixture panel"
        };
        var close = app.Button(4, "close", "Fixture close", new(50, 300, 250, 350)) with { Parent = 3 };
        app.Add("home", null, stay, open);
        app.Add("panel", "home", stay, open, card, close);
        app.Opens("panel", "close", "home");
        app.Show("home");
        return (app, card);
    }

    [Fact]
    public async Task APanelATapOpensOnlyAfterTheFirstReadIsSeenWhenTheScreenIsReadAgainAndReturnedFromByBack()
    {
        // The app answers the tap after the first read, with no event and no change to the picture yet: the first read
        // after the tap shows the screen as it was. The screen is read again once motion has settled, and the panel the
        // tap opened is found then, recorded as an overlay reached by that tap and closed with Back.
        var rig = new Rig();
        var (app, _) = PanelApp(rig);
        app.OpensLate("home", "open", "panel", () => { });
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { });

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(graph.Screens.Count == 2, status);
        Assert.Equal(AndroidScreenRelation.Overlay, graph.Screens[1].Relation);
        Assert.Contains(graph.Edges, edge => ReferenceEquals(edge.From, graph.Home) && ReferenceEquals(edge.To, graph.Screens[1]) &&
            edge.Method == AndroidNavigationMethod.Touch && edge.Action.Contains("Fixture open panel", StringComparison.Ordinal));
        Assert.Contains(rig.Markers, marker => marker.Contains("when the screen was read again once motion had settled",
            StringComparison.Ordinal));
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
    }

    [Fact]
    public async Task APanelTheArrivalMatchedToTheScreenButTheReturnCheckFoundIsJudgedAgainAndReturnedFromByBack()
    {
        // The tap changes the window at once, but the panel it opens shows only later: where the tap arrived is read while
        // the window still looks like the screen under test, so no return input is sent, and the check after the return
        // then finds a new overlay. The tap's arrival is judged again on the screen as it is then: the panel is recorded as
        // an overlay reached by that tap, closed with Back, and testing goes on.
        var rig = new Rig();
        var (app, _) = PanelApp(rig);
        app.Add("opening", "home", app.Button(2, "open", "Fixture open panel", new(10, 80, 290, 130)));
        app.OpensLate("home", "open", "panel", () => app.Show("opening"), settles: 2);
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var panel = 0;
        var fresh = false;
        var report = await app.ExploreAsync(modes, () => { }, configure: service => service.PlaceScreensWith((question, _) =>
        {
            // The model knows the panel once it has said it is new; any other tree is left to the tree channel.
            if (fresh && question.Numbers.Where(number => number > 1).ToArray() is [var made])
            {
                (panel, fresh) = (made, false);
            }
            string? content = !question.Tree.Contains("Fixture close", StringComparison.Ordinal) ? null :
                panel > 0 && question.Numbers.Contains(panel) ? PlacementAnswer("known", place: panel) :
                PlacementAnswer("new", over: 1, newKind: "overlay");
            fresh |= content is not null && panel == 0;
            if (content is null)
            {
                return Task.FromResult(new AndroidPlacementModelReply("not scripted", "scripted"));
            }
            var (answer, problem) = AndroidPlacementModelAnswer.Parse(content, question.Numbers);
            return Task.FromResult(new AndroidPlacementModelReply(problem, "scripted") { Answer = answer, Content = content });
        }));

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(graph.Screens.Count == 2, status);
        Assert.Equal(AndroidScreenRelation.Overlay, graph.Screens[1].Relation);
        Assert.Contains(graph.Edges, edge => ReferenceEquals(edge.From, graph.Home) && ReferenceEquals(edge.To, graph.Screens[1]) &&
            edge.Method == AndroidNavigationMethod.Touch);
        Assert.DoesNotContain(graph.Edges, edge => ReferenceEquals(edge.From, graph.Home) && ReferenceEquals(edge.To, graph.Home) &&
            edge.Action.Contains("Fixture open panel", StringComparison.Ordinal));
        Assert.Contains(rig.Markers, marker => marker.Contains("so where the tap arrived is judged again", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Markers, marker => marker.Contains("the starting screen was not confirmed", StringComparison.Ordinal));
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
    }
}
