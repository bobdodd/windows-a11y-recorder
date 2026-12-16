using Recorder.Collectors.Android;

namespace Recorder.Tests;

/// <summary>
/// Placing the phone on a screen not found before tries each way of setting it up once: a list left scrolled is scrolled
/// back, and content a container moved is moved back, so a scroll back that finds no known screen still leaves the move
/// back to be tried before the tester is asked.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Theory(Timeout = 60_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AScrollBackThatFindsNoKnownScreenStillLeavesTheMoveBackToBeTried(bool fromTesting)
    {
        var token = TestContext.Current.CancellationToken;
        var panel = new SlidingPanel();
        var service = panel.Build();
        var home = service.Capture()!;
        var target = AndroidScrollContainers.TargetOf(home.App.Items!.Nodes, 3);
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Home");
        if (!fromTesting)
        {
            // Mapping found the panel's steps change the layout.
            graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "x", [], [])
                { LayoutTarget = target, Axis = AndroidScrollAxis.Vertical });
        }
        // Another screen in the same window, with a list of its own where the panel is and the same frame round it, so a
        // tree of the window with the panel's content not seen before has its shape.
        var other = home.App with
        {
            Items = home.App.Items with
            {
                Nodes = [.. home.App.Items.Nodes, Node(20, new(200, 260, 290, 280)) with
                    { Parent = 3, ClassName = "android.widget.ImageButton", ContentDescription = "Filter", Clickable = true }]
            }
        };
        var (screen, _) = graph.Arrive(AndroidScreenSignature.Of(other, PackageName, home.Tree.Windows), "Other");
        var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled, 0, -100, 2, 1, 2, 2, true);
        graph.Mapped(screen, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "x", [], [step])
            { Target = AndroidScrollContainers.TargetOf(other.Items.Nodes, 3), MappedItems = new HashSet<string> { "none\nseen" } });

        // Testing leaves the panel closed, so the app is on a screen not found before, with the shape of both.
        panel.Slide(SlidingPanel.Closed);
        var here = service.Capture()!;
        var signature = AndroidInteractionExploration.Sign(here, PackageName);
        Assert.Null(graph.Find(signature));
        Assert.Same(screen, graph.ScrolledLike(signature));
        var stopped = fromTesting ? (graph.Home, new AndroidLayoutMove(new(target, AndroidScrollAxis.Vertical, SlidingPanel.Closed -
            SlidingPanel.Half, "the panel"), home.App.Items.Nodes)) : ((AndroidScreenNode, AndroidLayoutMove)?)null;
        var asked = new List<string>();

        await service.PlaceAsync(graph, [graph.Home], here, null, PackageName, (message, _) =>
            {
                asked.Add(message);
                return Task.FromResult(false);
            }, panel.Rig.Marker, null, "fixture", token, stopped: stopped);

        // The scroll back of the other screen's list moved nothing, and the panel was moved back once, without the tester.
        Assert.Single(panel.Rig.Markers, marker => marker.Contains("the scroll back ended.", StringComparison.Ordinal));
        Assert.Single(panel.Rig.Markers, marker => marker.Contains("the move back ended after", StringComparison.Ordinal) &&
            marker.Contains("The app is on Screen 1.", StringComparison.Ordinal));
        Assert.Empty(asked);
        Assert.Equal(SlidingPanel.Half, panel.Top);
    }

    [Theory(Timeout = 60_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EachWayOfSettingUpIsTriedOnceInOnePlacing(bool mapped)
    {
        // The panel cannot be moved, so neither the scroll back nor the move back finds a known screen: each is tried once,
        // then the tester is asked.
        var token = TestContext.Current.CancellationToken;
        var panel = new SlidingPanel();
        var service = panel.Build();
        var home = service.Capture()!;
        var target = AndroidScrollContainers.TargetOf(home.App.Items!.Nodes, 3);
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Home");
        if (mapped)
        {
            // Mapping found the panel's steps change the layout; otherwise only the stop of testing names it.
            graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "x", [], [])
                { LayoutTarget = target, Axis = AndroidScrollAxis.Vertical });
        }
        var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled, 0, -100, 2, 1, 2, 2, true);
        // The screen's own list is the panel too, as a sheet whose list scrolls.
        graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "x", [], [step])
            { Target = target, MappedItems = new HashSet<string> { "none\nseen" } });
        panel.Slide(SlidingPanel.Closed);
        panel.Locked = true;
        var here = service.Capture()!;
        var signature = AndroidInteractionExploration.Sign(here, PackageName);
        Assert.Null(graph.Find(signature));
        Assert.Same(graph.Home, graph.ScrolledLike(signature));
        var asked = new List<string>();

        // The tester, asked, does not put the app on home, which ends the exploration.
        await Assert.ThrowsAnyAsync<Exception>(() => service.PlaceAsync(graph, [graph.Home], here, null, PackageName, (message, _) =>
            {
                asked.Add(message);
                return Task.FromResult(false);
            }, panel.Rig.Marker, null, "fixture", token,
            stopped: (graph.Home, new AndroidLayoutMove(new(target, AndroidScrollAxis.Vertical, 150, "the panel"), home.App.Items.Nodes))));

        Assert.Single(panel.Rig.Markers, marker => marker.Contains("the scroll back ended.", StringComparison.Ordinal));
        Assert.Single(panel.Rig.Markers, marker => marker.Contains("the move back ended after", StringComparison.Ordinal));
        Assert.Single(asked);
        Assert.Equal(SlidingPanel.Closed, panel.Top);
    }

    [Theory(Timeout = 60_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMoveBackThatFindsNoKnownScreenStillLeavesTheScrollBackToBeTried(bool mapped)
    {
        // The panel cannot be moved, so the move back comes first and finds no known screen, then the scroll back, each
        // once, then the tester is asked.
        var token = TestContext.Current.CancellationToken;
        var panel = new SlidingPanel();
        var service = panel.Build();
        var home = service.Capture()!;
        var target = AndroidScrollContainers.TargetOf(home.App.Items!.Nodes, 3);
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Home");
        if (mapped)
        {
            graph.Mapped(graph.Home, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "x", [], [])
                { LayoutTarget = target, Axis = AndroidScrollAxis.Vertical });
        }
        panel.Slide(SlidingPanel.Closed);
        panel.Locked = true;
        var here = service.Capture()!;
        var signature = AndroidInteractionExploration.Sign(here, PackageName);
        Assert.Null(graph.Find(signature));
        Assert.Null(graph.ScrolledLike(signature));
        // Another screen in the same window, with a list of its own where the panel is, joins the graph as the move back
        // begins. It stands for a move back that leaves a tree with the shape of a screen whose list was left scrolled.
        var other = home.App with
        {
            Items = home.App.Items with
            {
                Nodes = [.. home.App.Items.Nodes, Node(20, new(200, 260, 290, 280)) with
                    { Parent = 3, ClassName = "android.widget.ImageButton", ContentDescription = "Filter", Clickable = true }]
            }
        };
        AndroidScreenNode? screen = null;
        bool Marker(string message)
        {
            if (screen is null && message.Contains("moving it back", StringComparison.Ordinal))
            {
                (screen, _) = graph.Arrive(AndroidScreenSignature.Of(other, PackageName, home.Tree.Windows), "Other");
                var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled, 0, -100, 2, 1, 2, 2,
                    true);
                graph.Mapped(screen, new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "x", [], [step])
                    { Target = AndroidScrollContainers.TargetOf(other.Items.Nodes, 3), MappedItems = new HashSet<string> { "none\nseen" } });
            }
            return panel.Rig.Marker(message);
        }
        var asked = new List<string>();

        await Assert.ThrowsAnyAsync<Exception>(() => service.PlaceAsync(graph, [graph.Home], here, null, PackageName, (message, _) =>
            {
                asked.Add(message);
                return Task.FromResult(false);
            }, Marker, null, "fixture", token, stopped: mapped ? null :
            (graph.Home, new AndroidLayoutMove(new(target, AndroidScrollAxis.Vertical, 150, "the panel"), home.App.Items.Nodes))));

        Assert.NotNull(screen);
        Assert.Single(panel.Rig.Markers, marker => marker.Contains("the move back ended after", StringComparison.Ordinal));
        Assert.Single(panel.Rig.Markers, marker => marker.Contains("the scroll back ended.", StringComparison.Ordinal));
        Assert.Single(asked);
        Assert.Equal(SlidingPanel.Closed, panel.Top);
    }
}
