using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// A Back that leaves the phone on the place it was sent on, with only a state of it changed, is followed by Back again.
// Everything here is synthetic.
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>
    /// A screen with a row of two tabs and a button that opens a panel over it. A tab row whose items take no tap of their
    /// own keeps the tabs out of the walk; they are checkable, so a tap on one is sent, and changes nothing. The panel is
    /// shown with the first tab selected, or with the second.
    /// </summary>
    private static InWindowApp TabbedPanelApp(Rig rig)
    {
        var app = new InWindowApp(rig);
        var open = app.Button(2, "open", "Fixture open panel", new(10, 80, 290, 130));
        var row = Node(20, new(0, 440, 300, 500)) with { WindowId = 11, Parent = 0, ClassName = "android.widget.LinearLayout" };
        AndroidTreeNode Tab(int index, string label, int left, bool chosen) => Node(index, new(left, 440, left + 150, 500)) with
        {
            WindowId = 11, Parent = 20, Text = label, ClassName = "android.widget.TextView", Checkable = true, Selected = chosen
        };
        AndroidTreeNode[] Tabs(bool first) => [row, Tab(21, "Fixture tab one", 0, first), Tab(22, "Fixture tab two", 150, !first)];
        var card = Node(3, new(30, 200, 270, 400)) with
        {
            WindowId = 11, ClassName = "android.widget.FrameLayout", PaneTitle = "Fixture panel"
        };
        var close = app.Button(4, "close", "Fixture close", new(50, 300, 250, 350)) with { Parent = 3 };
        app.Add("home", null, [open, .. Tabs(true)]);
        app.Add("panel", "panel two", [open, .. Tabs(true), card, close]);
        app.Add("panel two", "home", [open, .. Tabs(false), card, close]);
        app.Opens("home", "open", "panel");
        app.Opens("panel", "close", "home");
        app.Opens("panel two", "close", "home");
        app.Show("home");
        return app;
    }

    [Fact]
    public async Task BackThatOnlyChangesTheStateUnderAnOpenPanelIsFollowedByBackAgainAndTheReturnIsConfirmed()
    {
        // The first Back on the panel changes the tab selected under it and leaves the panel open, as an app can; the
        // second closes the panel onto the screen with the first tab selected, where testing began.
        var rig = new Rig();
        var app = TabbedPanelApp(rig);
        var backs = 0;
        var modes = new ModeRig { OnBack = () => { backs++; app.Back(); }, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { });

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        Assert.True(graph.Home.Progress == AndroidScreenProgress.Investigated, status);
        Assert.True(rig.Markers.Any(marker => marker.Contains("Back sent again on", StringComparison.Ordinal) &&
            marker.Contains("with only its state changed, from tab Fixture tab one to tab Fixture tab two", StringComparison.Ordinal)), status);
        var visit = report.Screens.First(entry => ReferenceEquals(entry.Screen, graph.Home));
        Assert.DoesNotContain("The starting screen was not confirmed", visit.Input!.Status ?? "", StringComparison.Ordinal);
        var opening = visit.Input.Findings.Single(finding => finding.Item.Label.Contains("Fixture open panel", StringComparison.Ordinal));
        Assert.Contains(opening.DirectTouch, line => line.Contains("Back was then sent again on", StringComparison.Ordinal));
        Assert.True(backs >= 2, status);
        // The tab selected before is tapped back first (L14); its row ignores the tap, so the change is then any other state.
        Assert.True(rig.Markers.Any(marker => marker.Contains("tapped \"Fixture tab one\" on", StringComparison.Ordinal)), status);
        Assert.True(rig.Markers.Any(marker => marker.Contains("the tap on \"Fixture tab one\" left the tab selected under", StringComparison.Ordinal) &&
            marker.Contains("still moved (observation from the trees), so the change is treated as any other state Back only changed",
                StringComparison.Ordinal)), status);
    }

    [Fact]
    public async Task BackThatChangesNothingNewIsNotSentAgain()
    {
        // Back on the panel changes the tab under it, and Back again changes it back, with the panel still open: the
        // second Back found a state a Back of this return was already sent in, so no third Back is sent, and the return
        // is not confirmed.
        var rig = new Rig();
        var app = TabbedPanelApp(rig);
        app.Add("panel two", "panel", app.States("panel two"));
        var backs = new List<string>();
        var modes = new ModeRig { OnBack = () => { backs.Add(app.Current); app.Back(); }, OnReopen = app.Reshow };
        var report = await app.ExploreAsync(modes, () => { });

        var graph = report.Graph!;
        var status = string.Join(" | ", graph.Describe()) + " | " + string.Join(" | ", rig.Markers);
        var visit = report.Screens.First(entry => ReferenceEquals(entry.Screen, graph.Home));
        Assert.Contains("The starting screen was not confirmed", visit.Input!.Status ?? "", StringComparison.Ordinal);
        Assert.Contains(rig.Markers, marker => marker.Contains("in a state a Back of this return was already sent in", StringComparison.Ordinal));
        // Back on the panel, then once more on the panel with the second tab, and no third time.
        Assert.True(backs.Take(2).SequenceEqual(["panel", "panel two"]), status + " | backs " + string.Join(", ", backs));
        Assert.True(backs.Count < 3 || backs[2] != "panel", status + " | backs " + string.Join(", ", backs));
    }
}
