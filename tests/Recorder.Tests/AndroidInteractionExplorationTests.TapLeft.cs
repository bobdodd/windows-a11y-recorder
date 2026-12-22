using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3a slice 14: a tap that replaces a list's content in the same window, keeping its rows' classes and view ids, is
// judged by the placement model, not by the tree's shape alone; a stop check that fires just after a tap asks whether the
// tap left; and the explorer returns by Back from a place the model judges new after a test tap. Everything is synthetic.
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>
    /// A scripted model that knows two states by a word in the tree: a place for each state is answered new until the
    /// host has learnt one, then known by the number the host gave it. A number not seen before belongs to the last state
    /// answered new.
    /// </summary>
    private static Action<AndroidInteractionExploration> ModelKnowsStates(Func<string, string> stateOf, List<AndroidPlacementQuestion> questions) =>
        service =>
        {
            var numbers = new Dictionary<string, int>();
            string? lastNew = null;
            service.PlaceScreensWith((question, _) =>
            {
                questions.Add(question);
                var fresh = question.Numbers.Where(number => !numbers.ContainsValue(number)).ToArray();
                if (lastNew is not null && fresh.Length == 1)
                {
                    numbers[lastNew] = fresh[0];
                    lastNew = null;
                }
                var state = stateOf(question.Tree);
                string content;
                if (numbers.TryGetValue(state, out var known) && question.Numbers.Contains(known))
                {
                    content = PlacementAnswer("known", place: known);
                }
                else
                {
                    lastNew = state;
                    content = PlacementAnswer("new", newKind: "screen");
                }
                var (answer, problem) = AndroidPlacementModelAnswer.Parse(content, question.Numbers);
                return Task.FromResult(new AndroidPlacementModelReply(problem, "scripted") { Answer = answer, Content = content });
            });
        };

    /// <summary>A list of rows that share one class and view id, as a drill-down list does at each level.</summary>
    private static AndroidTreeNode[] Rows(InWindowApp app, params string[] words) =>
        words.Select((word, row) => app.Button(1 + row, "row", word, new(10, 20 + row * 60, 290, 70 + row * 60))).ToArray();

    [Fact]
    public async Task ATapThatReplacesAListsWordsInTheSameWindowIsANewScreenWhenTheModelSaysSoAndIsLeftByBack()
    {
        // The second level keeps every row's class and view id and adds one row, so the tree's own rules take the tap as
        // content growing in place. Only the words show another screen; the model is asked and judges it new.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        app.Add("first", null, Rows(app, "Fixture alpha", "Fixture beta"));
        app.Add("second", "first", Rows(app, "Fixture gamma", "Fixture delta", "Fixture epsilon"));
        app.Opens("first", "row", "second");
        app.Show("first");
        var questions = new List<AndroidPlacementQuestion>();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++,
            configure: ModelKnowsStates(tree => tree.Contains("Fixture gamma", StringComparison.Ordinal) ? "second" : "first", questions));

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(asked == 0, status);
        Assert.True(graph.Screens.Count == 2, status);
        Assert.True(app.BackOnHome == 0, status);
        Assert.Contains(rig.Markers, marker => marker.Contains("which the tree's rules take as staying on the screen (the tree only grew",
            StringComparison.Ordinal) && marker.Contains(", but ", StringComparison.Ordinal));
        Assert.Contains(graph.Edges, edge => ReferenceEquals(edge.From, graph.Home) && ReferenceEquals(edge.To, graph.Screens[1]) &&
            edge.Method == AndroidNavigationMethod.Touch);
        Assert.All(graph.Screens, screen => Assert.True(screen.Progress == AndroidScreenProgress.Investigated, status));
    }

    [Fact]
    public async Task WithNoModelATapThatOnlyGrowsAListStaysOnTheScreenAsBefore()
    {
        // The tree's own rules decide without the model, as before slice 14: growing in place is staying.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        app.Add("first", null, Rows(app, "Fixture alpha", "Fixture beta"));
        app.Add("second", "first", Rows(app, "Fixture gamma", "Fixture delta", "Fixture epsilon"));
        app.Opens("first", "row", "second");
        app.Show("first");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { });

        var status = string.Join(" | ", report.Graph!.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.DoesNotContain(rig.Markers, marker => marker.Contains("which the tree's rules take as staying", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Markers, marker => marker.Contains("a tap on Screen 1 led to", StringComparison.Ordinal) &&
            marker.Contains("found now", StringComparison.Ordinal) && marker.Contains("Fixture gamma", StringComparison.Ordinal));
        Assert.True(report.Graph!.Screens.Count >= 1, status);
    }

    [Fact]
    public async Task ATapWhoseRowsKeepTheirShapeButShowOtherWordsIsPlacedByTheModel()
    {
        // The same rows with other words: the shape is the same, so only the words show the change.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        app.Add("first", null, Rows(app, "Fixture alpha", "Fixture beta"));
        app.Add("second", "first", Rows(app, "Fixture gamma", "Fixture delta"));
        app.Opens("first", "row", "second");
        app.Show("first");
        var questions = new List<AndroidPlacementQuestion>();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++,
            configure: ModelKnowsStates(tree => tree.Contains("Fixture gamma", StringComparison.Ordinal) ? "second" : "first", questions));

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(asked == 0, status);
        Assert.True(graph.Screens.Count == 2, status);
        Assert.Contains(rig.Markers, marker => marker.Contains("the tree kept its shape and only the words shown changed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AStopJustAfterATapWhoseResponseCameLateIsTakenAsTheTapLeavingWhenTheModelSaysSo()
    {
        // The app answers the tap after the first read and after the tree is read again once motion settles, and its list
        // sends a scroll event as it lays out the next level: the scope check stops testing, and the screen read again once
        // the phone settles is the new level.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var listBox = new AndroidNodeBounds(0, 0, 300, 500);
        app.Add("first", null, Rows(app, "Fixture alpha", "Fixture beta"));
        app.Add("second", "first", Rows(app, "Fixture gamma", "Fixture delta", "Fixture epsilon"));
        app.OpensLate("first", "row", "second", () => rig.Event("TYPE_VIEW_SCROLLED", Node(30, listBox) with
        {
            WindowId = 11, ClassName = "androidx.recyclerview.widget.RecyclerView", Scrollable = true
        }, scrollDeltaY: 10), settles: 2);
        app.Show("first");
        var questions = new List<AndroidPlacementQuestion>();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++,
            configure: ModelKnowsStates(tree => tree.Contains("Fixture gamma", StringComparison.Ordinal) ? "second" : "first", questions));

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(asked == 0, status);
        Assert.True(graph.Screens.Count == 2, status);
        Assert.Contains(rig.Markers, marker => marker.Contains("a check stopped input just after the tap (Android reported", StringComparison.Ordinal) &&
            marker.Contains("so the tap is taken as leaving the screen", StringComparison.Ordinal));
        Assert.Contains(graph.Edges, edge => ReferenceEquals(edge.From, graph.Home) && ReferenceEquals(edge.To, graph.Screens[1]) &&
            edge.Method == AndroidNavigationMethod.Touch);
    }

    [Fact]
    public async Task WithNoModelAStopJustAfterATapStillEndsTestingAsBefore()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var listBox = new AndroidNodeBounds(0, 0, 300, 500);
        app.Add("first", null, Rows(app, "Fixture alpha", "Fixture beta"));
        app.Add("second", "first", Rows(app, "Fixture gamma", "Fixture delta", "Fixture epsilon"));
        app.OpensLate("first", "row", "second", () => rig.Event("TYPE_VIEW_SCROLLED", Node(30, listBox) with
        {
            WindowId = 11, ClassName = "androidx.recyclerview.widget.RecyclerView", Scrollable = true
        }, scrollDeltaY: 10));
        app.Show("first");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { });

        var status = string.Join(" | ", report.Graph!.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.DoesNotContain(rig.Markers, marker => marker.Contains("a check stopped input just after the tap", StringComparison.Ordinal));
        Assert.Contains(rig.Markers, marker => marker.Contains("Android reported an app view", StringComparison.Ordinal) ||
            marker.Contains("Android reported a view covering the whole app window", StringComparison.Ordinal));
        _ = status;
    }

    [Fact]
    public async Task APlaceTheModelJudgesNewAfterTestingStoppedOnATapIsRecordedAsReachedByThatTapAndLeftByBack()
    {
        // The app answers the tap later still: when the screen is read again after the stop it has not changed, so testing
        // ends there, and only the explorer's next read shows the new level. That place is recorded as reached by the tap,
        // and Back returns to the screen under test, without moving content back or asking the tester.
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var listBox = new AndroidNodeBounds(0, 0, 300, 500);
        app.Add("first", null, Rows(app, "Fixture alpha", "Fixture beta"));
        app.Add("second", "first", Rows(app, "Fixture gamma", "Fixture delta", "Fixture epsilon"));
        app.OpensLate("first", "row", "second", () => rig.Event("TYPE_VIEW_SCROLLED", Node(30, listBox) with
        {
            WindowId = 11, ClassName = "androidx.recyclerview.widget.RecyclerView", Scrollable = true
        }, scrollDeltaY: 10), settles: 3);
        app.Show("first");
        var questions = new List<AndroidPlacementQuestion>();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++,
            configure: ModelKnowsStates(tree => tree.Contains("Fixture gamma", StringComparison.Ordinal) ? "second" : "first", questions));

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(asked == 0, status);
        Assert.True(graph.Screens.Count == 2, status);
        Assert.Contains(rig.Markers, marker => marker.Contains("testing on Screen 1", StringComparison.Ordinal) &&
            marker.Contains("ended with the phone on a place not known before", StringComparison.Ordinal) &&
            marker.Contains("sending Back on it to return", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Markers, marker => marker.Contains("moving it back to where it was", StringComparison.Ordinal));
        Assert.Contains(graph.Edges, edge => ReferenceEquals(edge.From, graph.Home) && ReferenceEquals(edge.To, graph.Screens[1]) &&
            edge.Method == AndroidNavigationMethod.Touch && edge.Control is not null);
        Assert.Contains(graph.Edges, edge => ReferenceEquals(edge.From, graph.Screens[1]) && ReferenceEquals(edge.To, graph.Home) &&
            edge.Method == AndroidNavigationMethod.Back);
    }
}
