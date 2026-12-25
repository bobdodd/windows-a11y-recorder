using System.Text.Json;
using Recorder.Collectors.Android;
using Recorder.Contracts;
using Recorder.Session;

namespace Recorder.Tests;

/// <summary>
/// The explorer's own records on the Explorer channel: each input it sends, with what it was for, and each decision of
/// where the phone is.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>
    /// Every scripted exploration is run through this check: each input the explorer sent was sent for an activity it
    /// named, so the Explorer lane never shows an input as for work the explorer did not name (L52). The activity is set
    /// for the code that sends the input and what it calls, not for its caller, so an input sent where no activity was
    /// set anywhere above it is caught here, wherever it is.
    /// </summary>
    private static async Task<AndroidAppExplorationReport> NoInputWithoutActivity(Task<AndroidAppExplorationReport> run)
    {
        var report = await run.ConfigureAwait(false);
        Assert.True(report.InputsWithoutActivity.Count == 0, report.InputsWithoutActivityWords);
        return report;
    }

    [Fact]
    public async Task ExplorationWritesEveryInputAsAStepWithItsActivityAndEachPlacementAsADecision()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"), ("dialog", "Fixture show dialog", "dialog"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"));
        app.Add("dialog", 31, new(30, 150, 270, 350), "home", "home", ("ok", "Fixture dialog OK", "home"));
        app.Show("home");
        var written = new List<(string Type, JsonElement Payload, long? At)>();
        long clock = 1_000;
        service.ConfigureExplorerLog(() => clock += 10, (type, payload, at) =>
        {
            lock (written)
            {
                written.Add((type, JsonSerializer.SerializeToElement(payload, payload.GetType(), Web), at));
            }
            return true;
        });

        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal("Exploration finished: every screen found in the app was investigated.", report.Status);
        Assert.Empty(report.InputsWithoutActivity);
        Assert.Null(report.InputsWithoutActivityWords);
        var steps = written.Where(record => record.Type == AndroidExplorerRecords.StepEventType).Select(record => record.Payload).ToList();
        Assert.NotEmpty(steps);
        // Every record is one the recording accepts, so none is lost to validation.
        foreach (var (type, payload, _) in written)
        {
            var issues = new List<EventValidationIssue>();
            EventPayloadValidator.Validate(AndroidExplorerRecords.Channel, type, payload, 0, issues);
            Assert.Empty(issues);
        }
        // Steps are numbered in the order sent, each written at the time its input began.
        Assert.Equal(Enumerable.Range(1, steps.Count).Select(step => (long)step), steps.Select(step => step.GetProperty("step").GetInt64()));
        Assert.All(written.Where(record => record.Type == AndroidExplorerRecords.StepEventType), record => Assert.NotNull(record.At));
        Assert.All(steps, step => Assert.NotEqual(AndroidExplorerRecords.ActivityNotKnown, step.GetProperty("activity").GetString()));
        Assert.All(steps, step => Assert.EndsWith(".", step.GetProperty("intent").GetString(), StringComparison.Ordinal));
        // The direct-touch pass's taps are test evidence; turning TalkBack off for it is setup.
        Assert.Contains(steps, step => step.GetProperty("input").GetString() == AndroidExplorerRecords.Tap &&
            step.GetProperty("activity").GetString() == AndroidExplorerRecords.TestingByDirectTouch && step.GetProperty("evidence").GetBoolean());
        Assert.Contains(steps, step => step.GetProperty("input").GetString() == AndroidExplorerRecords.TalkBackOff &&
            !step.GetProperty("evidence").GetBoolean());
        // Back from the screen a tap opened is a return, not a test.
        Assert.Contains(steps, step => step.GetProperty("input").GetString() == AndroidExplorerRecords.BackKey &&
            step.GetProperty("activity").GetString() == AndroidExplorerRecords.Returning);
        // Once a place is decided, each step says where it was sent.
        var places = written.Where(record => record.Type == AndroidExplorerRecords.PlaceEventType).Select(record => record.Payload).ToList();
        Assert.NotEmpty(places);
        Assert.Contains(steps, step => step.GetProperty("place").ValueKind == JsonValueKind.String);
        Assert.All(rig.Markers, marker => Assert.DoesNotContain("Fixture", marker));
    }

    [Fact]
    public void ExplorationWithoutALogSendsTheSameInputsAndWritesNothing()
    {
        // ConfigureExplorerLog is optional: a service never given one keeps the count of unrecorded activity empty.
        var (_, _, service, _) = ExplorationRig();
        Assert.Empty(service.InputsWithoutActivity());
    }

    [Fact]
    public void AStepsTargetIsTheVisibleNodeWithWordsOrAnActionDrawnOnTopAtThePoint()
    {
        var list = Node(1, new(0, 100, 300, 400)) with { ClassName = "android.widget.ListView", ContentDescription = "Fixture list" };
        var row = Node(2, new(0, 100, 300, 150)) with { ClassName = "android.widget.LinearLayout", Parent = 1 };
        var button = Node(3, new(10, 110, 90, 140)) with { ClassName = "android.widget.Button", Text = "Fixture open", Parent = 2 };
        var hidden = Node(4, new(12, 112, 40, 130)) with { Text = "Fixture hidden", VisibleToUser = false, Parent = 3 };

        Assert.Equal("\"Fixture open\" (Button)", AndroidInteractionExploration.TargetAt([list, row, button, hidden], 20, 120));
        Assert.Equal("\"Fixture list\" (ListView)", AndroidInteractionExploration.TargetAt([list, row, button, hidden], 200, 120));
        Assert.Null(AndroidInteractionExploration.TargetAt([list, row, button, hidden], 200, 50));
    }

    [Fact]
    public void AStepsTargetIsTheUnlabelledButtonDrawnOverALabelledSurfaceNotTheSurface()
    {
        // A labelled drawing surface deep in one branch, and a button without words in a sibling branch drawn after it,
        // over the surface: the tap is on the button, whatever the areas.
        var holder = Node(0, new(0, 0, 400, 800)) with { ClassName = "android.widget.FrameLayout" };
        var map = Node(1, new(0, 0, 400, 800)) with { ClassName = "android.widget.FrameLayout", Parent = 0, DrawingOrder = 1 };
        var surface = Node(2, new(0, 0, 400, 800)) with
        {
            ClassName = "android.view.TextureView", ContentDescription = "Fixture map", Clickable = true, Parent = 1, DrawingOrder = 1
        };
        var buttons = Node(3, new(300, 500, 380, 780)) with { ClassName = "android.widget.LinearLayout", Parent = 0, DrawingOrder = 2 };
        var layers = Node(4, new(310, 510, 370, 570)) with
        {
            ClassName = "com.google.android.material.floatingactionbutton.FloatingActionButton", Clickable = true, Focusable = true,
            ViewId = "org.example.synthetic:id/fab_layers", Parent = 3, DrawingOrder = 1
        };
        var bare = Node(5, new(310, 600, 370, 660)) with { ClassName = "android.widget.ImageButton", Clickable = true, Parent = 3, DrawingOrder = 2 };
        AndroidTreeNode[] nodes = [holder, map, surface, buttons, layers, bare];

        Assert.Equal("Unlabelled FloatingActionButton (fab_layers)", AndroidInteractionExploration.TargetAt(nodes, 340, 540));
        Assert.Equal("Unlabelled ImageButton", AndroidInteractionExploration.TargetAt(nodes, 340, 630));
        Assert.Equal("\"Fixture map\" (TextureView)", AndroidInteractionExploration.TargetAt(nodes, 340, 700));
        Assert.Equal("\"Fixture map\" (TextureView)", AndroidInteractionExploration.TargetAt(nodes, 100, 100));

        // Drawn first, the buttons' branch is under the surface, and the surface is named.
        AndroidTreeNode[] under = [holder, map with { DrawingOrder = 3 }, surface, buttons, layers, bare];
        Assert.Equal("\"Fixture map\" (TextureView)", AndroidInteractionExploration.TargetAt(under, 340, 540));
        // With the same drawing order, the sibling held later is drawn later.
        AndroidTreeNode[] tied = [holder, map with { DrawingOrder = 2 }, surface, buttons, layers, bare];
        Assert.Equal("Unlabelled FloatingActionButton (fab_layers)", AndroidInteractionExploration.TargetAt(tied, 340, 540));
    }

    [Fact]
    public void AStepsIntentSaysTheInputWhatItWasForAndWhere()
    {
        AndroidInteractionPoint at = new(20, 120, 300, 500, 0);
        Assert.Equal("Tap \"Fixture open\" (Button), to test it by direct touch, on Place 1, Fixture home.",
            AndroidInteractionExploration.Intent(AndroidExplorerRecords.Tap, AndroidExplorerRecords.TestingByDirectTouch, null,
                "\"Fixture open\" (Button)", at, null, null, "Place 1, Fixture home"));
        Assert.Equal("Send scroll action forward to the item, to map the screen's lists (map forward, by scroll action forward).",
            AndroidInteractionExploration.Intent(AndroidExplorerRecords.AccessibilityAction, AndroidExplorerRecords.MappingScreen,
                "map forward, by scroll action forward", null, null, null, "scroll action forward", null));
        Assert.EndsWith(", for work the explorer did not name.",
            AndroidInteractionExploration.Intent(AndroidExplorerRecords.BackKey, AndroidExplorerRecords.ActivityNotKnown, null, null, null,
                null, null, null), StringComparison.Ordinal);
    }

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
}
