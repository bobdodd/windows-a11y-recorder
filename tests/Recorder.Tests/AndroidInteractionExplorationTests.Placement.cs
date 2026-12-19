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
}
