using System.Text.Json.Nodes;
using Recorder.Collectors.Android;

namespace Recorder.Tests;

// Phase 1, step 1 of docs/architecture/android-exploration-pre-retest-plan.md: each visit keeps the model's reading of the
// place from the placement the visit began from, so what is done on the screen can be decided from it. Everything here is
// synthetic.
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>A placement answer to the question in the caching order, with the model's reading of the place.</summary>
    private static string PlacementAnswerWithReading(string answer, string layers, string areas, int place = 0, string newKind = "none") =>
        $$"""{"answer":"{{answer}}","place":{{place}},"over":0,"new_kind":"{{newKind}}","overlays_open":[],"state":[],"differs":"","runner_up":0,"confidence":"high","evidence":"Scripted for the test.","waiting":"none","indicator":"","indicator_box":[],"layers":{{layers}},"drawing_areas":{{areas}}}""";

    /// <summary>
    /// A scripted model that answers only the first question, the one the exploration starts with, with
    /// <paramref name="content"/>; every later question has no usable answer, so the tree channel decides there.
    /// </summary>
    private static Action<AndroidInteractionExploration> ModelAnswersFirst(string content, List<AndroidPlacementQuestion> questions) =>
        service => service.PlaceScreensWith((question, _) =>
        {
            questions.Add(question);
            if (questions.Count == 1)
            {
                var (answer, problem) = AndroidPlacementModelAnswer.Parse(content, question.Numbers, layers: content.Contains("\"layers\"", StringComparison.Ordinal));
                return Task.FromResult(new AndroidPlacementModelReply(problem, "scripted") { Answer = answer, Content = content });
            }
            return Task.FromResult(new AndroidPlacementModelReply("not scripted", "scripted"));
        });

    private static (InWindowApp App, Rig Rig) StayAndPanelApp()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var stay = app.Button(1, "stay", "Fixture stay", new(10, 20, 290, 70));
        var open = app.Button(2, "open", "Fixture open panel", new(10, 80, 290, 130));
        var card = Node(3, new(30, 200, 270, 400)) with { WindowId = 11, ClassName = "android.widget.FrameLayout", PaneTitle = "Fixture panel" };
        var close = app.Button(4, "close", "Fixture close", new(50, 300, 250, 350)) with { Parent = 3 };
        app.Add("home", null, stay, open);
        app.Add("panel", "home", stay, open, card, close);
        app.Opens("home", "open", "panel");
        app.Opens("panel", "close", "home");
        app.Show("home");
        return (app, rig);
    }

    [Fact]
    public async Task AVisitKeepsTheModelsReadingFromThePlacementItBeganFromAndAScreenWithoutOneGetsNone()
    {
        // The exploration starts on home with a placement the model answers with its reading: a banner over the place's own
        // content and a map drawn on that content. Home's visit begins from that placement, so it keeps that reading. The
        // panel's placements have no usable answer: its visit keeps no reading, and none is carried over from home's.
        var (app, rig) = StayAndPanelApp();
        var questions = new List<AndroidPlacementQuestion>();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var content = PlacementAnswerWithReading("new",
            """[{"kind":"banner","name":"Offline notice","box":[0,0,1000,100],"modal":"not_modal"}]""",
            """[{"name":"Route map","box":[0,100,1000,1000],"layer":0,"map":"map"}]""", newKind: "screen");
        var report = await app.ExploreAsync(modes, () => { }, configure: ModelAnswersFirst(content, questions));

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(graph.Screens.Count == 2, status);
        var home = Assert.Single(report.Screens, visit => ReferenceEquals(visit.Screen, graph.Home));
        var reading = Assert.IsType<AndroidPlaceReading>(home.Arrival);
        var banner = Assert.Single(reading.Layers);
        Assert.Equal(("banner", "Offline notice", "not_modal"), (banner.Kind, banner.Name, banner.Modal));
        var map = Assert.Single(reading.DrawingAreas);
        Assert.Equal(("Route map", 0, "map"), (map.Name, map.On, map.Map));
        // The reading is in phone pixels over the app's rows, so a point below the banner is on the map.
        var (left, top, right, bottom) = reading.PhoneBox(map.Box);
        Assert.True(reading.At((left + right) / 2, (top + bottom) / 2).OnMap, status);
        var panel = Assert.Single(report.Screens, visit => ReferenceEquals(visit.Screen, graph.Screens[1]));
        Assert.Null(panel.Arrival);
    }

    [Fact]
    public async Task AVisitBegunFromAnAnswerToTheOldQuestionKeepsNoReading()
    {
        // An answer in the order before caching carries no reading; the visit keeps none rather than one made up.
        var (app, _) = StayAndPanelApp();
        var questions = new List<AndroidPlacementQuestion>();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { },
            configure: ModelAnswersFirst(PlacementAnswer("new", newKind: "screen"), questions));

        var home = Assert.Single(report.Screens, visit => ReferenceEquals(visit.Screen, report.Graph!.Home));
        Assert.Null(home.Arrival);
    }

    [Fact]
    public void AReadingIsSavedWithTheExplorationAndReadsBackAsItWas()
    {
        // A visit's reading is kept for an exploration carried on in a later recording.
        var (answer, problem) = AndroidPlacementModelAnswer.Parse(PlacementAnswerWithReading("new",
            """[{"kind":"sheet","name":"Nearby stops","box":[0,600,1000,1000],"modal":"not_modal"}]""",
            """[{"name":"Street map","box":[0,0,1000,1000],"layer":0,"map":"map"}]""", newKind: "screen"), new HashSet<int> { 1 }, layers: true);
        Assert.True(problem is null, problem);
        var held = AndroidPlaceReading.Of(answer!, (100, 2100, 1000))!;
        var written = new AndroidSavedFields.Writer(_ => throw new InvalidOperationException("no pictures")).Write(held);
        var saved = JsonNode.Parse(written.ToJsonString())!.AsObject();
        var loaded = new AndroidSavedFields.Reader(saved, _ => throw new InvalidOperationException("no pictures")).Read<AndroidPlaceReading>();

        Same(held, loaded, "reading", new Dictionary<object, object>(ReferenceEqualityComparer.Instance));
        Assert.Equal(held.Line, loaded.Line);
    }
}
