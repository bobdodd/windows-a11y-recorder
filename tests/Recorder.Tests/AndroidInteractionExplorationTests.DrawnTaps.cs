using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// No tap is sent where the item drawn on top is a drawing surface or below one, as a map or a marker on it: a tap there
/// acts on what the app draws, not on a control. The trees are synthetic.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public void ThePointIsOnDrawnContentWhenTheItemOnTopIsASurfaceOrBelowOne()
    {
        AndroidNodeBounds whole = new(0, 0, 300, 500);
        var nodes = new[]
        {
            Node(0, whole) with { ClassName = "android.widget.FrameLayout" },
            Node(1, whole) with { Parent = 0, ClassName = "android.view.TextureView", ContentDescription = "Fixture map" },
            Node(2, new(20, 20, 60, 60)) with { Parent = 1, ClassName = "android.view.View", ContentDescription = "Fixture marker" },
            Node(3, new(200, 400, 280, 480)) with { Parent = 0, DrawingOrder = 1, ClassName = "android.widget.ImageButton",
                Clickable = true, ViewId = "fixture:id/fab_layers" }
        };
        Assert.True(AndroidInteractionExploration.DrawnAt(nodes, 100, 200));
        Assert.True(AndroidInteractionExploration.DrawnAt(nodes, 30, 30));
        Assert.Equal(2, AndroidInteractionExploration.TopAt(nodes, 30, 30)!.Index);
        Assert.False(AndroidInteractionExploration.DrawnAt(nodes, 240, 440));
        Assert.Equal(3, AndroidInteractionExploration.TopAt(nodes, 240, 440)!.Index);
        // Nothing with words or an action covers a point outside the window's nodes.
        Assert.False(AndroidInteractionExploration.DrawnAt(nodes, 310, 510));
        // The button's branch drawn first puts the map on top at the button's place.
        var under = nodes.Select(node => node.Index == 1 ? node with { DrawingOrder = 2 } : node).ToArray();
        Assert.True(AndroidInteractionExploration.DrawnAt(under, 240, 440));
    }

    /// <summary>
    /// A menu whose map comes in front of its buttons once the first page is opened: its touch pass does not tap the
    /// second page's button, now under the map, and the route to the first page sends no tap there and gives up the
    /// page with the reason, as a tap would reach the map.
    /// </summary>
    [Fact(Timeout = 120_000)]
    public async Task NoDirectTapOrRouteTapIsSentWhereTheMapIsDrawnOnTop()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("menu", "Fixture open menu", "menu"));
        app.Add("menu", 31, Viewport, null, "home", ("first", "Fixture open first page", "first"),
            ("second", "Fixture open second page", "second"));
        app.Add("first", 32, Viewport, null, "menu", ("stay_first", "Fixture stay first", null));
        app.Add("second", 33, Viewport, null, "menu", ("stay_second", "Fixture stay second", null));
        app.AddSurface("menu", "Fixture map");
        var taps = new List<string>();
        app.Tapped = label =>
        {
            taps.Add(label);
            if (label == "Fixture open first page")
            {
                app.Raise("menu");
            }
        };
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var status = string.Join("\n", rig.Markers);
        Assert.True(app.Asked == 0, status);
        Assert.DoesNotContain("Fixture open second page", taps);
        Assert.Equal(1, taps.Count(label => label == "Fixture open first page"));
        Assert.DoesNotContain(graph.Screens, screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture stay second"));
        var first = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture stay first"));
        var menu = graph.Screens.Single(screen => screen.Signature.Nodes.Any(node => node.Text == "Fixture open second page"));
        Assert.True(first.Progress == AndroidScreenProgress.NotExplored, status);
        Assert.Equal($"the control on {menu.Name} that leads to it was not tapped: {AndroidInteractionExploration.DrawnTap}", first.Note);
        Assert.Contains(rig.Markers, marker => marker.Contains("Fixture open first page on", StringComparison.Ordinal) &&
            marker.EndsWith($"was not tapped: {AndroidInteractionExploration.DrawnTap}.", StringComparison.Ordinal));
    }
}
