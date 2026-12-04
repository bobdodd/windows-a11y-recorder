using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A tap that changes the screen inside the same Android window, as an in-window panel or a tab does, reaches another
/// screen there. The walk records it under the screen it came from, tests it, comes back without asking the tester,
/// and never sends Back on home.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public async Task APanelThatOpensInTheSameWindowIsAnOverlayOfTheScreenBelowAndATapOutsideIsTried()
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
        app.OutsideCloses("panel", new(30, 200, 270, 400));
        app.Show("home");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe());
        Assert.True(asked == 0, status);
        Assert.True(app.BackOnHome == 0, status);
        Assert.Equal(["Screen 1", "Overlay 2"], graph.Screens.Select(screen => screen.Name));
        var overlay = graph.Screens[1];
        Assert.Equal(AndroidScreenRelation.Overlay, overlay.Relation);
        Assert.Same(graph.Home, overlay.Parent);
        Assert.True(overlay.Progress == AndroidScreenProgress.Investigated, status);
        Assert.True(graph.Home.Progress == AndroidScreenProgress.Investigated, status);
        Assert.True(overlay.OutsideTap?.Contains("closed it onto Screen 1", StringComparison.Ordinal) == true,
            status + " | " + string.Join(" | ", rig.Markers));
        Assert.Contains(graph.Hierarchy(), line => line.StartsWith("Screen 1 > Overlay 2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATabThatChangesTheSameWindowIsATabBesideTheFirstAndIsTestedWithoutAskingTheTester()
    {
        var rig = new Rig();
        var app = new InWindowApp(rig);
        var bar = Node(1, new(0, 0, 300, 60)) with { WindowId = 11, ClassName = "android.widget.LinearLayout" };
        AndroidTreeNode Tab(int index, string id, string label, int left, bool selected) =>
            app.Button(index, id, label, new(left, 0, left + 150, 60)) with
            {
                Parent = 1, Selected = selected, ClassName = "android.app.ActionBar$Tab"
            };
        app.Add("summary", null, bar, Tab(2, "summary", "Summary", 0, true), Tab(3, "details", "Details", 150, false),
            app.Button(4, "count", "Fixture count visits", new(10, 100, 290, 150)));
        app.Add("details", null, bar, Tab(2, "summary", "Summary", 0, false), Tab(3, "details", "Details", 150, true),
            app.Button(4, "tip", "Fixture show tip", new(10, 100, 290, 150)),
            app.Button(5, "second", "Fixture show second tip", new(10, 160, 290, 210)));
        app.Opens("summary", "details", "details");
        app.Opens("details", "summary", "summary");
        app.Show("summary");
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        var asked = 0;
        var report = await app.ExploreAsync(modes, () => asked++);

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe());
        Assert.True(asked == 0, status);
        Assert.True(app.BackOnHome == 0, status);
        Assert.Equal(["Screen 1", "Screen 2"], graph.Screens.Select(screen => screen.Name));
        var details = graph.Screens[1];
        Assert.Equal(AndroidScreenRelation.Tab, details.Relation);
        Assert.Same(graph.Home, details.Parent);
        Assert.True(details.Progress == AndroidScreenProgress.Investigated, status);
        Assert.True(graph.Home.Progress == AndroidScreenProgress.Investigated, status);
        Assert.Contains("Tapping \"Summary\", the tab selected before, showed Screen 1 again (observation from the trees)", status,
            StringComparison.Ordinal);
        Assert.Contains(graph.Hierarchy(), line => line.StartsWith("Screen 1 > Screen 2: a tab beside Screen 1", StringComparison.Ordinal));
    }

    /// <summary>
    /// A small app whose screens are all in one Android window, as a single-activity app is: each state is the full
    /// list of nodes in that window, a tap on a button can show another state, a tap outside a panel can close it, and
    /// Back shows the state named as below, or does nothing on home.
    /// </summary>
    private sealed class InWindowApp(Rig rig)
    {
        private readonly Dictionary<string, (string? Below, AndroidTreeNode[] Nodes)> _states = [];
        private readonly Dictionary<(string State, string Button), string> _opens = [];
        private readonly Dictionary<string, AndroidNodeBounds> _outside = [];
        private long _index = 1;
        public string Current { get; private set; } = "";
        public int BackOnHome { get; private set; }

        public AndroidTreeNode Button(int index, string id, string label, AndroidNodeBounds bounds) => Node(index, bounds) with
        {
            WindowId = 11, Text = label, Clickable = true, ViewId = "fixture:id/" + id, ClassName = "android.widget.Button",
            ImportantForAccessibility = true
        };

        public void Add(string name, string? below, params AndroidTreeNode[] nodes) => _states[name] = (below, nodes);

        public void Opens(string state, string button, string to) => _opens[(state, button)] = to;

        public void OutsideCloses(string state, AndroidNodeBounds panel) => _outside[state] = panel;

        public void Show(string name)
        {
            Current = name;
            rig.PublishWindows(++_index, [App with
            {
                Id = 11, Bounds = Viewport, Layer = 0, Active = true, Focused = true, AccessibilityFocused = true,
                TransitionTimeMilliseconds = 1,
                Items = [Node(0, Viewport) with { WindowId = 11 }, .. _states[name].Nodes]
            }]);
        }

        public void Reshow() => Show(Current);

        public void Tap(AndroidInteractionPoint point)
        {
            static bool Inside(AndroidNodeBounds box, AndroidInteractionPoint at) =>
                at.X >= box.Left && at.X < box.Right && at.Y >= box.Top && at.Y < box.Bottom;
            var hit = _states[Current].Nodes.LastOrDefault(node => node.Clickable && Inside(node.Bounds, point));
            if (hit is not null && _opens.TryGetValue((Current, hit.ViewId!.Split('/')[^1]), out var to))
            {
                Show(to);
            }
            else if (hit is null && _outside.TryGetValue(Current, out var panel) && !Inside(panel, point) &&
                _states[Current].Below is { } below)
            {
                Show(below);
            }
        }

        public void Back()
        {
            if (_states[Current].Below is { } below)
            {
                Show(below);
                return;
            }
            BackOnHome++;
        }

        public Task<AndroidAppExplorationReport> ExploreAsync(ModeRig modes, Action asked)
        {
            var service = rig.Service(() => throw new InvalidOperationException());
            service.ConfigureInvestigation((_, point, kind, _) =>
            {
                if (kind == AndroidInvestigationInput.Tap)
                {
                    Tap(point);
                }
                return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                    Started + 200_000_000));
            }, () => modes, _ => Task.CompletedTask, (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched",
                Started + 50_000_000)), _ => Task.CompletedTask);
            service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(150), token => Task.Delay(20, token));
            return service.ExploreAppAsync(service.Capture(), (snapshot, _) => Task.FromResult(ArrivalApp.Discover(snapshot)),
                (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
                (_, _) =>
                {
                    asked();
                    Show(_states.Keys.First());
                    return Task.FromResult(true);
                }, rig.Marker, null, TestContext.Current.CancellationToken);
        }
    }
}
