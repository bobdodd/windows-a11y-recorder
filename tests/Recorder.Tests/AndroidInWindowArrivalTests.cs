using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A tap that keeps the app in the same Android window can still reach another screen there, as single-activity apps,
/// in-window panels and tabs do. The trees and pictures here are synthetic, in the form the recorder reads them.
/// </summary>
public sealed class AndroidInWindowArrivalTests
{
    private const string PackageName = "org.example.synthetic";
    private static readonly AndroidNodeBounds Window = new(0, 0, 360, 800);
    private static readonly AndroidNodeBounds Card = new(24, 300, 336, 500);

    [Fact]
    public void APanelWithANewPaneTitleIsAnOverlayAndTheHiddenScreenBehindItIsNotInTheTree()
    {
        var before = Snapshot(Screen(), Plain(200));
        var after = Snapshot([.. Screen(hidden: true), .. Panel(paneTitle: "Synthetic panel")], Dimmed(200, 0.4));
        Assert.True(AndroidInWindow.Changed(before, after, []));
        var arrival = AndroidInWindow.Classify(before, after, Control(Screen()[2]));
        Assert.Equal(AndroidScreenRelation.Overlay, arrival.Relation);
        Assert.Equal(Card, arrival.Panel);
        Assert.Contains(arrival.Signals, signal => signal.Contains("pane title", StringComparison.Ordinal));
        Assert.Equal(Card, AndroidScrollContainers.Locate(after.App.Items!.Nodes, arrival.PanelNode!, exactBounds: false)?.Bounds);
        Assert.Equal(0, arrival.BehindInTree);
        Assert.Equal(60, arrival.Darkened);
    }

    [Fact]
    public void APanelWithoutAPaneTitleIsFoundByItsNewLayerAndTheEvenlyDarkerPictureAndTheScreenBehindStaysInTheTree()
    {
        var before = Snapshot(Screen(), Plain(200));
        var after = Snapshot([.. Screen(), .. Panel()], Dimmed(200, 0.4));
        var arrival = AndroidInWindow.Classify(before, after, Control(Screen()[2]));
        Assert.Equal(AndroidScreenRelation.Overlay, arrival.Relation);
        Assert.Equal(Card, arrival.Panel);
        Assert.Contains(arrival.Signals, signal => signal.Contains("covering", StringComparison.Ordinal));
        Assert.Equal(Card, AndroidScrollContainers.Locate(after.App.Items!.Nodes, arrival.PanelNode!, exactBounds: false)?.Bounds);
        Assert.Contains(arrival.Signals, signal => signal.Contains("darker", StringComparison.Ordinal) &&
            signal.Contains("measurement", StringComparison.Ordinal));
        Assert.True(arrival.BehindInTree > 0);
    }

    [Fact]
    public void APictureThatChangedUnevenlyIsNotADarkenedBackground()
    {
        var before = Plain(200);
        var uneven = Frame((x, y) => x < 180 ? (byte)80 : (byte)200);
        Assert.Null(AndroidInWindow.Darker(before, uneven, Window, Card));
        Assert.Equal(60, AndroidInWindow.Darker(before, Dimmed(200, 0.4), Window, Card));
    }

    [Fact]
    public void SystemBarsAboveTheAppAreLeftOutOfTheDarkeningMeasurement()
    {
        // The status bar and navigation bar are windows above the app's, so a layer drawn in the app's window does not
        // darken them. Counted, they keep an evenly darkened screen under the share of darker points needed.
        AndroidNodeBounds status = new(0, 0, 360, 96), navigation = new(0, 704, 360, 800);
        var before = Plain(200);
        var after = Frame((x, y) => y < status.Bottom || y >= navigation.Top ? (byte)200 : (byte)80);
        Assert.Null(AndroidInWindow.Darker(before, after, Window, Card));
        Assert.Equal(60, AndroidInWindow.Darker(before, after, Window, Card, [status, navigation]));
    }

    [Fact]
    public void ATabThatBecomesSelectedIsATabBesideTheOneSelectedBeforeWhichIsTheWayBack()
    {
        var before = Snapshot(Tabs(first: true, Button(7, "Count visits", 6)), Plain(200));
        var after = Snapshot(Tabs(first: false, Button(7, "Show tip", 6), Button(8, "Show second tip", 6)), Plain(200));
        Assert.True(AndroidInWindow.Changed(before, after, []));
        var details = Tabs(first: true)[5];
        var arrival = AndroidInWindow.Classify(before, after, Control(details));
        Assert.Equal(AndroidScreenRelation.Tab, arrival.Relation);
        Assert.Equal("Summary", arrival.ReturnControl!.Text);
        Assert.Equal("Summary", arrival.ReturnControl.Label);
        Assert.Contains(arrival.Signals, signal => signal.Contains("\"Details\" became selected", StringComparison.Ordinal));
    }

    [Fact]
    public void TheTabSelectedBeforeAnInputThatMovedTheSelectionIsFoundFromTheTwoTreesAlone()
    {
        // Back, not a tap, moved the selection, so no tapped control says which row it is: the row is found from the trees.
        var left = AndroidInWindow.TabLeft(Snapshot(Tabs(first: true), Plain(200)), Snapshot(Tabs(first: false), Plain(200)));
        Assert.Equal("Summary", left!.Text);
        Assert.Equal("android.app.ActionBar$Tab", left.ClassName);
        // Nothing moved, so there is nothing to put back.
        Assert.Null(AndroidInWindow.TabLeft(Snapshot(Tabs(first: true), Plain(200)), Snapshot(Tabs(first: true), Plain(200))));
        // Two selected before: which was the tab shown is not guessed.
        var both = Tabs(first: true).Select(node => node.Index == 5 ? node with { Selected = true } : node).ToArray();
        Assert.Null(AndroidInWindow.TabLeft(Snapshot(both, Plain(200)), Snapshot(Tabs(first: false), Plain(200))));
        // The row moved, so it is not shown to be the same row.
        var moved = Tabs(first: false).Select(node => node.Index == 3 ? node with { Bounds = new(0, 300, 360, 348) } : node).ToArray();
        Assert.Null(AndroidInWindow.TabLeft(Snapshot(Tabs(first: true), Plain(200)), Snapshot(moved, Plain(200))));
        // The tab selected before is no longer shown to a person, so it is not given as a tab to tap.
        var gone = Tabs(first: false).Select(node => node.Index == 4 ? node with { VisibleToUser = false } : node).ToArray();
        Assert.Null(AndroidInWindow.TabLeft(Snapshot(Tabs(first: true), Plain(200)), Snapshot(gone, Plain(200))));
        // A lone selected item with no row of its kind beside it is not a tab.
        var lone = Tabs(first: true).Where(node => node.Index != 5).ToArray();
        var loneAfter = lone.Select(node => node.Index == 4 ? node with { Selected = false } : node).ToArray();
        Assert.Null(AndroidInWindow.TabLeft(Snapshot(lone, Plain(200)), Snapshot(loneAfter, Plain(200))));
        // A row of radio buttons used as tabs is read by its checked state.
        AndroidTreeNode[] Row(int chosen) =>
        [
            Root(), Column(), Node(3, 1, "android.view.ViewGroup") with { Bounds = new(0, 200, 360, 248) },
            Choice(4, "First", chosen == 4, false) with { Bounds = new(0, 200, 180, 248) },
            Choice(5, "Second", chosen == 5, false) with { Bounds = new(180, 200, 360, 248) }
        ];
        Assert.Equal("First", AndroidInWindow.TabLeft(Snapshot(Row(4), Plain(200)), Snapshot(Row(5), Plain(200)))!.Text);
    }

    [Fact]
    public void OtherContentInTheSameWindowIsAScreenOfItsOwnAndContentThatOnlyGrewIsNot()
    {
        var before = Snapshot(Screen(), Plain(200));
        var replaced = Snapshot([Root(), Column(), Heading(2, "Synthetic list"), Node(3, 1, "android.widget.ListView") with { Scrollable = true },
            Button(4, "Row", 3)], Plain(200));
        Assert.True(AndroidInWindow.Changed(before, replaced, []));
        Assert.Equal(AndroidScreenRelation.None, AndroidInWindow.Classify(before, replaced, Control(Screen()[2])).Relation);
        Assert.False(AndroidInWindow.Grew(before, replaced, []));

        // More text under the same content, with nothing removed and no panel, grew in place.
        var grown = Snapshot([.. Screen(), Node(9, 1, "android.widget.TextView") with { Text = "More detail" }], Plain(200));
        Assert.True(AndroidInWindow.Changed(before, grown, []));
        Assert.Equal(AndroidScreenRelation.None, AndroidInWindow.Classify(before, grown, Control(Screen()[2])).Relation);
        Assert.True(AndroidInWindow.Grew(before, grown, []));
    }

    [Fact]
    public void NewWordsOrChangesInsideAMovingAreaAreNotAnInWindowChange()
    {
        var before = Snapshot(Screen(), Plain(200));
        var words = Snapshot(Screen().Select(node => node.Index == 6 ? node with { Text = "Taps counted: 3" } : node).ToArray(), Plain(200));
        Assert.False(AndroidInWindow.Changed(before, words, []));
        var moving = new AndroidNodeBounds(0, 580, 360, 700);
        var slide = Snapshot([.. Screen(), Button(9, "Join", 1) with { Bounds = new(20, 600, 340, 680) }], Plain(200));
        Assert.True(AndroidInWindow.Changed(before, slide, []));
        Assert.False(AndroidInWindow.Changed(before, slide, [moving]));
    }

    /// <summary>
    /// A pager that keeps its other pages in the tree, marked not visible, with bounds of no width at its left and right
    /// edges, and turns by itself. The moving areas are its visible page's text and the picture region round its
    /// button, apart, as a quiet watch can find them. Which hidden page sits at which edge depends on the page shown, so
    /// with only the nodes inside the areas left out the shape changed at each turn and a tap that turned it was taken
    /// as leaving the screen. The pager is left out whole; a change outside it is still a change.
    /// </summary>
    [Fact]
    public void APagerThatKeepsItsHiddenPagesInTheTreeIsNotAnInWindowChangeWhenItTurns()
    {
        var pager = new AndroidNodeBounds(24, 520, 336, 700);
        AndroidTreeNode[] Turned(int shown, bool extra = false)
        {
            var nodes = new List<AndroidTreeNode>
            {
                Node(0, null, "android.widget.FrameLayout") with { Bounds = Window },
                Node(1, 0, "android.widget.TextView") with { Text = "Synthetic screen", Heading = true },
                Node(2, 0, "android.widget.FrameLayout") with { Bounds = pager }
            };
            for (var page = 0; page < 3; page++)
            {
                // The page after the one shown waits at the right edge, the one before it at the left edge.
                int? edge = page == shown ? null : page == (shown + 1) % 3 ? pager.Right : pager.Left;
                AndroidNodeBounds At(AndroidNodeBounds box) => edge is { } x ? new(x, box.Top, x, box.Bottom) : box;
                nodes.Add(Node(3 + page * 3, 2, "android.widget.FrameLayout") with { Bounds = At(pager), VisibleToUser = edge is null });
                nodes.Add(Node(4 + page * 3, 3 + page * 3, "android.widget.TextView") with
                {
                    Bounds = At(new(24, 530, 336, 560)), Text = $"Page {page + 1} of 3", VisibleToUser = edge is null
                });
                nodes.Add(Button(5 + page * 3, $"Open page {page + 1}", 3 + page * 3) with
                {
                    Bounds = At(new(100, 620, 260, 690)), VisibleToUser = edge is null
                });
            }
            if (extra)
            {
                nodes.Add(Button(20, "More", 0) with { Bounds = new(24, 720, 336, 780) });
            }
            return nodes.ToArray();
        }
        AndroidNodeBounds[] moving = [new(24, 530, 336, 560), new(0, 610, 360, 700)];
        var before = Snapshot(Turned(2), Plain(200));
        foreach (var shown in new[] { 0, 1 })
        {
            Assert.False(AndroidInWindow.Changed(before, Snapshot(Turned(shown), Plain(200)), moving));
        }
        Assert.True(AndroidInWindow.Changed(before, Snapshot(Turned(0, extra: true), Plain(200)), moving));
        // A visible item in the pager outside the moving areas keeps the pager in the shape, so its arrival is a change.
        Assert.True(AndroidInWindow.Changed(before,
            Snapshot([.. Turned(2), Node(21, 2, "android.widget.ImageView") with { Bounds = new(24, 565, 336, 605) }], Plain(200)), moving));
    }

    [Fact]
    public void ANodeThatDeclaresExpandingOrCollapsingDisclosesContentInPlace()
    {
        Assert.True(AndroidInWindow.Discloses(Button(3, "More") with { ExpandedState = 1 }));
        Assert.True(AndroidInWindow.Discloses(Button(3, "More") with { Actions = [new(262144, null)] }));
        Assert.False(AndroidInWindow.Discloses(Button(3, "More") with { Actions = [new(16, null)] }));
    }

    [Fact]
    public void TheTapOutsideAPanelAvoidsThePanelAndTheControlsBehindItButNotALayerThatHoldsThePanel()
    {
        var open = Snapshot([.. Screen(), .. Panel(layerClickable: true)], Dimmed(200, 0.4));
        var point = AndroidInWindow.OutsidePoint(open, Card)!;
        var (x, y) = ((point.Left + point.Right) / 2, (point.Top + point.Bottom) / 2);
        Assert.False(x >= Card.Left - 48 && x < Card.Right + 48 && y >= Card.Top - 48 && y < Card.Bottom + 48);
        foreach (var button in Screen().Where(node => node.Clickable))
        {
            Assert.False(x >= button.Bounds.Left && x < button.Bounds.Right && y >= button.Bounds.Top && y < button.Bounds.Bottom);
        }
        Assert.True(x >= Window.Left && x < Window.Right && y >= Window.Top && y < Window.Bottom);
    }

    [Fact]
    public void TheTapOutsideAPanelIsNotOnABarDrawnAboveTheLayerThatHoldsThePanel()
    {
        // A bar drawn after the layer's branch, as an app bar or bottom bar can be, takes a tap at its place first, so a
        // tap there would not reach the layer. It declares no touch action, and it is the farthest place from the controls.
        AndroidNodeBounds bar = new(0, 640, 360, 800);
        var nodes = Screen().Concat(Panel(layerClickable: true).Select(node => node.Index == 10 ? node with { DrawingOrder = 1 } : node))
            .Append(Node(20, 0, "android.widget.FrameLayout") with { Bounds = bar, DrawingOrder = 2, ImportantForAccessibility = false })
            .ToArray();
        var point = AndroidInWindow.OutsidePoint(Snapshot(nodes, Dimmed(200, 0.4)), Card)!;
        var (x, y) = ((point.Left + point.Right) / 2, (point.Top + point.Bottom) / 2);
        Assert.False(x >= bar.Left && x < bar.Right && y >= bar.Top && y < bar.Bottom, $"({x}, {y}) is on the bar");
        Assert.False(x >= Card.Left - 48 && x < Card.Right + 48 && y >= Card.Top - 48 && y < Card.Bottom + 48);
        Assert.Equal([bar], AndroidInWindow.DrawnAbove(nodes, Window, Card));
    }

    [Fact]
    public void TheTapOutsideAPanelIsNotOnAMapBehindItWhenThePanelIsFoundAPixelOff()
    {
        // The panel was stored at its first visit and is found a pixel lower now. A clickable map drawn under it in another
        // branch covers the panel's place but does not hold it in the tree, so it is the screen behind, not a layer.
        AndroidNodeBounds map = new(0, 0, 360, 600);
        var nodes = new[]
        {
            Root(),
            Column(),
            Node(7, 1, "android.view.TextureView") with { ContentDescription = "Fixture map", Bounds = map, Clickable = true },
            Node(11, 0, "android.widget.LinearLayout") with { Bounds = Card with { Top = Card.Top + 1, Bottom = Card.Bottom + 1 }, DrawingOrder = 1 },
            Button(14, "Close panel", 11) with { Bounds = new(40, 421, 320, 481) }
        };
        var point = AndroidInWindow.OutsidePoint(Snapshot(nodes, Plain(200)), Card)!;
        var (x, y) = ((point.Left + point.Right) / 2, (point.Top + point.Bottom) / 2);
        Assert.False(x >= map.Left && x < map.Right && y >= map.Top && y < map.Bottom, $"({x}, {y}) is on the map");
        Assert.True(AndroidInWindow.Holds(nodes, Window, Card, 11));
        Assert.True(AndroidInWindow.Holds(nodes, Window, Card, 0));
        Assert.False(AndroidInWindow.Holds(nodes, Window, Card, 7));
    }

    [Fact]
    public void ThePanelsOwnNodeIsFoundWithinAPixelAtEachEdgeButNotTwo()
    {
        AndroidTreeNode[] Off(int by) => [.. Screen(), .. Panel(layerClickable: true).Select(node => node.Index == 11 ?
            node with { Bounds = new(Card.Left - by, Card.Top + by, Card.Right + by, Card.Bottom - by) } : node)];
        Assert.True(AndroidInWindow.Holds(Off(1), Window, Card, 10));
        Assert.False(AndroidInWindow.Holds(Off(2), Window, Card, 10));
        // An exact match comes first, ahead of an earlier node a pixel off.
        var both = new[] { Node(9, 0, "android.widget.FrameLayout") with { Bounds = Card with { Left = Card.Left + 1 } } }
            .Concat(Off(0)).ToArray();
        Assert.False(AndroidInWindow.Holds(both, Window, Card, 9));
        Assert.True(AndroidInWindow.Holds(both, Window, Card, 10));
    }

    [Fact]
    public void WithoutThePanelsOwnNodeALayerHoldingItIsLetThroughButADrawingSurfaceIsNot()
    {
        // The panel's node is found five pixels off, too far to be its own, so a node whose box holds the panel may be its
        // layer. A full-screen clickable layer is let through; a full-screen drawing surface is content drawn behind, and
        // no point is on one.
        AndroidTreeNode[] With(string layerClass) => [.. Screen(), .. Panel(layerClickable: true).Select(node =>
            node.Index == 10 ? node with { ClassName = layerClass } :
            node.Index == 11 ? node with { Bounds = Card with { Top = Card.Top + 5, Bottom = Card.Bottom + 5 } } : node)];
        Assert.NotNull(AndroidInWindow.OutsidePoint(Snapshot(With("android.widget.FrameLayout"), Dimmed(200, 0.4)), Card));
        Assert.Null(AndroidInWindow.OutsidePoint(Snapshot(With("android.view.TextureView"), Dimmed(200, 0.4)), Card));
    }

    [Fact]
    public void TheTapOutsideAPanelIsNeverOnADrawingSurfaceOrANodeBelowOneEvenWithoutATouchAction()
    {
        // A surface declares no tap, and the marker below it is the app's description of something drawn on it, but a
        // tap there still reaches what is drawn. The farthest place from the controls is on the surface, so it is avoided.
        AndroidNodeBounds chart = new(0, 560, 360, 800), marker = new(150, 700, 210, 760);
        var nodes = Screen().Concat(Panel(layerClickable: true))
            .Append(Node(20, 1, "org.example.FixtureSurfaceView") with { Bounds = chart })
            .Append(Node(21, 20, "android.view.View") with { ContentDescription = "Fixture marker", Bounds = marker })
            .ToArray();
        foreach (var every in new[] { false, true })
        {
            if (AndroidInWindow.OutsidePoint(Snapshot(nodes, Dimmed(200, 0.4)), Card, every) is not { } point)
            {
                continue;
            }
            var (x, y) = ((point.Left + point.Right) / 2, (point.Top + point.Bottom) / 2);
            Assert.False(x >= chart.Left && x < chart.Right && y >= chart.Top && y < chart.Bottom, $"({x}, {y}) is on the surface");
        }
        Assert.NotNull(AndroidInWindow.OutsidePoint(Snapshot(nodes, Dimmed(200, 0.4)), Card));
        Assert.Equal([20, 21], AndroidInWindow.Drawn(nodes).Order());
    }

    [Fact]
    public void OnAPanelATargetOnTheLayerThatHoldsThePanelIsThePanelsOwnAndIsTapped()
    {
        // The model can propose the darkened background as a way to close the panel. Its node is the layer the panel is
        // drawn on, which appeared with the panel, so it is not on the screen behind and its tap is the panel's to test.
        var graph = new AndroidNavigationGraph(Sig("home"), "Home");
        var open = Snapshot([.. Screen(), .. Panel(layerClickable: true)], Dimmed(200, 0.4));
        var plan = new AndroidInvestigationInventory(
        [
            new(new AndroidInteractionCandidate("Show panel", "", [new(20, 100, 340, 160)], true, 2), true, true),
            new(new AndroidInteractionCandidate("Dimmed background", "", [new(0, 520, 360, 800)], true, 10), true, true)
        ], "");
        var panel = AndroidInteractionExploration.OnPanel(plan, Card, graph.Home, open);
        Assert.False(panel.Candidates[0].Tap);
        Assert.Equal("Screen 1", panel.Candidates[0].Behind);
        Assert.True(panel.Candidates[1].Tap);
        Assert.Null(panel.Candidates[1].Behind);
        Assert.True(AndroidInWindow.Holds(open.App.Items!.Nodes, Window, Card, 10));
        Assert.False(AndroidInWindow.Holds(open.App.Items!.Nodes, Window, Card, 1));
    }

    [Fact]
    public void OnAPanelTargetsBehindItAreNotTappedButItsOwnAre()
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Home");
        var plan = new AndroidInvestigationInventory(
        [
            new(new AndroidInteractionCandidate("Show panel", "", [new(20, 100, 340, 160)], true, 3), true, true),
            new(new AndroidInteractionCandidate("Close panel", "", [new(40, 420, 320, 480)], true, 12), true, true)
        ], "");
        var panel = AndroidInteractionExploration.OnPanel(plan, Card, graph.Home);
        Assert.Equal(Card, panel.Panel);
        Assert.False(panel.Candidates[0].Tap);
        Assert.Contains("outside the panel, on Screen 1 behind it", panel.Candidates[0].TapSkipReason, StringComparison.Ordinal);
        Assert.True(panel.Candidates[1].Tap);
        Assert.Null(panel.Candidates[1].TapSkipReason);
    }

    [Fact]
    public void AnOverlayIsNamedAndPlacedUnderItsScreenAndATabRouteReturnsByTappingTheTabSelectedBefore()
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Home");
        var tabs = graph.Arrive(Sig("summary"), "Tabs").Screen;
        graph.Record(graph.Home, "Open tabs", AndroidNavigationMethod.Touch, tabs, control: new("Open tabs", new(0, 0, 10, 10)));
        var details = graph.Arrive(Sig("details"), "Tabs").Screen;
        var summary = new AndroidNavigationControl("Summary", new(0, 200, 180, 248)) { ClassName = "android.app.ActionBar$Tab", Text = "Summary" };
        graph.Record(tabs, "Details", AndroidNavigationMethod.Touch, details, control: new("Details", new(180, 200, 360, 248)));
        graph.InWindow(details, tabs, new(AndroidScreenRelation.Tab, ["a tab became selected (observation from the trees)"])
        {
            ReturnControl = summary
        });
        var panel = graph.Arrive(Sig("panel"), "Overlays").Screen;
        graph.Record(tabs, "Show panel", AndroidNavigationMethod.Touch, panel, control: new("Show panel", new(0, 300, 360, 360)));
        graph.InWindow(panel, tabs, new(AndroidScreenRelation.Overlay, ["a pane title appeared (observation from the tree)"])
        {
            Panel = Card,
            Darkened = 60,
            BehindInTree = 4
        });
        panel.ReachedBehind = ["TalkBack swipe", "Tab"];
        Assert.Equal($"Overlay {panel.Number}", panel.Name);
        Assert.Equal(AndroidScreenRelation.Tab, details.Relation);
        Assert.Same(tabs, details.Parent);

        foreach (var done in new[] { graph.Home, tabs, details })
        {
            graph.Finish(done);
        }
        var route = graph.NextRoute([graph.Home, tabs, details])!;
        Assert.Same(panel, route.Target);
        Assert.Equal(AndroidNavigationMethod.Touch, route.Steps[0].Method);
        Assert.Same(summary, route.Steps[0].Control);
        Assert.Same(tabs, route.Steps[0].Expected);
        Assert.Equal("Show panel", route.Steps[1].Action);

        var hierarchy = graph.Hierarchy();
        Assert.Contains(hierarchy, line => line.StartsWith($"Screen 1 > Screen 2 > Overlay {panel.Number}: a panel over Screen 2",
            StringComparison.Ordinal));
        Assert.Contains(hierarchy, line => line.StartsWith("Screen 1 > Screen 2 > Screen 3: a tab beside Screen 2", StringComparison.Ordinal));
        var described = string.Join("\n", graph.Describe());
        Assert.Contains("looks like a panel drawn inside Screen 2's window", described, StringComparison.Ordinal);
        Assert.Contains("TalkBack swipe and Tab reached Screen 2 behind the panel", described, StringComparison.Ordinal);
        Assert.Contains("The background is darkened", described, StringComparison.Ordinal);
        Assert.Contains("would return to Screen 2 by tapping \"Summary\", the tab selected before", described, StringComparison.Ordinal);
        Assert.Contains("that tap was not observed", described, StringComparison.Ordinal);
    }

    [Fact]
    public void AnItemScreenOpenedBySeveralItemsAndConfirmedByBackIsAChildOfItsList()
    {
        var graph = new AndroidNavigationGraph(Sig("home"), "Home");
        var item = graph.Arrive(Sig("item"), "Item").Screen;
        graph.Record(graph.Home, "Item 1", AndroidNavigationMethod.Touch, item, control: new("Item 1", new(0, 0, 10, 10)));
        graph.Record(graph.Home, "Item 2", AndroidNavigationMethod.Touch, item, control: new("Item 2", new(0, 20, 10, 30)));
        graph.Record(item, "Back", AndroidNavigationMethod.Back, graph.Home, expected: graph.Home);
        var line = Assert.Single(graph.Hierarchy(), entry => entry.StartsWith("Screen 1 > Screen 2:", StringComparison.Ordinal));
        Assert.Contains("a child of Screen 1; 2 different items there open it, so it is an item screen of a list on Screen 1", line,
            StringComparison.Ordinal);
        Assert.Contains("Back on it returned to Screen 1, as expected", line, StringComparison.Ordinal);
    }

    [Fact]
    public void ANewBranchThatOffersOnlyAndroidsDismissActionIsAPanel()
    {
        // Android's dismiss action is a declaration a drawer or sheet can make without the dismissable flag.
        var before = Snapshot(Holder(), Plain(200));
        var after = Snapshot([.. Holder(), .. Branch(dismissAction: true)], Plain(200));
        var arrival = AndroidInWindow.Classify(before, after, null);
        Assert.Equal(AndroidScreenRelation.Overlay, arrival.Relation);
        Assert.Equal(BranchBounds, arrival.Panel);
        Assert.Contains(arrival.Signals, signal => signal.Contains("offers Android's dismiss action", StringComparison.Ordinal));
        // The panel's node is the one that offers the action, so mapping looks for containers under it.
        var nodes = after.App.Items!.Nodes;
        Assert.Equal(10, AndroidScrollContainers.Locate(nodes, arrival.PanelNode!, exactBounds: false)?.Index);
    }

    [Fact]
    public void ABranchDrawnOverContentThatStayedIsAPanelOnlyWhenTheAppReportsAWindowStateChangeInItsOwnWindow()
    {
        // A branch over 86% of the width, too wide for a panel by size alone and too narrow to cover the screen, drawn
        // over the full-window list that stayed in the tree, with no pane title and no dismiss declaration. The menu
        // button is beside the branch, so no control that stayed is wholly covered.
        AndroidTreeNode[] Beside() => [.. Holder().Select(node => node.Index == 4 ? node with { Bounds = new(316, 100, 356, 160) } : node)];
        var before = Snapshot(Beside(), Plain(200));
        var after = Snapshot([.. Beside(), .. Branch()], Plain(200));
        Assert.True(AndroidInWindow.Grew(before, after, []));
        Assert.Equal(AndroidScreenRelation.None, AndroidInWindow.Classify(before, after, null).Relation);

        var change = AndroidInWindow.StateChange(before, [StateEvent(9)]);
        Assert.NotNull(change);
        var arrival = AndroidInWindow.Classify(before, after, null, change);
        Assert.Equal(AndroidScreenRelation.Overlay, arrival.Relation);
        Assert.Equal(BranchBounds, arrival.Panel);
        Assert.Contains(arrival.Signals, signal => signal.Contains("window state change", StringComparison.Ordinal) &&
            signal.Contains("event 9", StringComparison.Ordinal));
        Assert.Contains(arrival.Signals, signal => signal.Contains("drawn over", StringComparison.Ordinal));
        Assert.Equal(10, AndroidScrollContainers.Locate(after.App.Items!.Nodes, arrival.PanelNode!, exactBounds: false)?.Index);
    }

    [Fact]
    public void ABranchThatWhollyCoversAControlThatStayedIsAPanelWithoutAWindowStateChange()
    {
        // The branch is drawn after the menu button that stayed, and the button lies wholly inside it: what the tap
        // opened covers a control a person could act on, as a panel covers what it was opened over.
        var before = Snapshot(Holder(), Plain(200));
        var after = Snapshot([.. Holder(), .. Branch()], Plain(200));
        var arrival = AndroidInWindow.Classify(before, after, null);
        Assert.Equal(AndroidScreenRelation.Overlay, arrival.Relation);
        Assert.Equal(BranchBounds, arrival.Panel);
        Assert.Contains(arrival.Signals, signal => signal.Contains("the Button \"Menu\" that stayed in the tree", StringComparison.Ordinal) &&
            signal.Contains("covering it wholly", StringComparison.Ordinal));
        Assert.DoesNotContain(arrival.Signals, signal => signal.Contains("window state change", StringComparison.Ordinal));
        Assert.Equal(10, AndroidScrollContainers.Locate(after.App.Items!.Nodes, arrival.PanelNode!, exactBounds: false)?.Index);
        // A control without words is named by its id.
        AndroidTreeNode[] Bare() => [.. Holder().Select(node => node.Index == 4 ? node with { Text = null, ViewId = "org.example.synthetic:id/menu" } : node)];
        var bare = AndroidInWindow.Classify(Snapshot(Bare(), Plain(200)), Snapshot([.. Bare(), .. Branch()], Plain(200)), null);
        Assert.Contains(bare.Signals, signal => signal.Contains("the Button (menu) that stayed", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("partly covered")]
    [InlineData("not a control")]
    [InlineData("changed")]
    [InlineData("not visible")]
    [InlineData("drawn over the branch")]
    [InlineData("an ancestor")]
    public void ABranchThatCoversNoControlThatStayedWhollyNeedsAWindowStateChange(string kind)
    {
        // Each case changes one thing about the menu button, or the holder, so that no control that stayed and that a
        // person could act on lies wholly under the new branch.
        AndroidTreeNode Changed(AndroidTreeNode node) => (kind, node.Index) switch
        {
            ("partly covered", 4) => node with { Bounds = new(290, 100, 350, 160) },
            ("not a control", 4) => node with { Clickable = false },
            ("not visible", 4) => node with { VisibleToUser = false },
            ("drawn over the branch", 4) => node with { DrawingOrder = 4 },
            ("an ancestor", 4) => node with { Bounds = new(316, 100, 356, 160) },
            ("an ancestor", 1) => node with { Bounds = BranchBounds, Clickable = true },
            _ => node
        };
        var was = Holder().Select(node => kind == "an ancestor" ? Changed(node) : node).ToArray();
        var now = Holder().Select(node => kind == "changed" && node.Index == 4 ? node with { Text = "Close" } : Changed(node)).ToArray();
        var arrival = AndroidInWindow.Classify(Snapshot(was, Plain(200)), Snapshot([.. now, .. Branch()], Plain(200)), null);
        Assert.Equal(AndroidScreenRelation.None, arrival.Relation);
        Assert.DoesNotContain(arrival.Signals, signal => signal.Contains("covering it wholly", StringComparison.Ordinal));
    }

    [Fact]
    public void AStateChangeFromAnotherWindowOrAppOrAClosingPaneOrAPaneAlreadyThereIsNotTheAppsReport()
    {
        var pane = Node(9, 1, "android.widget.LinearLayout") with { Bounds = new(0, 600, 360, 700), PaneTitle = "Synthetic pane", DrawingOrder = 3 };
        var before = Snapshot([.. Holder(), pane], Plain(200));
        Assert.Null(AndroidInWindow.StateChange(before, [StateEvent(9) with { WindowId = 6 }]));
        Assert.Null(AndroidInWindow.StateChange(before, [StateEvent(9) with { PackageName = "org.example.other" }]));
        Assert.Null(AndroidInWindow.StateChange(before, [StateEvent(9) with { ContentChangeTypes = 0x20 }]));
        Assert.Null(AndroidInWindow.StateChange(before, [StateEvent(9) with { Source = pane }]));
        Assert.Null(AndroidInWindow.StateChange(before, [StateEvent(9) with { EventTypeName = "TYPE_WINDOW_CONTENT_CHANGED" }]));
        // The same pane saying it appeared again is a report.
        Assert.NotNull(AndroidInWindow.StateChange(before, [StateEvent(9) with { Source = pane, ContentChangeTypes = 0x10 }]));
    }

    [Fact]
    public void ANewNodeBesideTheContentIsNotDrawnOverItEvenWithAStateChange()
    {
        // A short list, with a new item added under its last one, inside the holder's free space and over nothing.
        var before = Snapshot([Root(), Node(1, 0, "android.widget.FrameLayout") with { Bounds = Window },
            Node(2, 1, "android.widget.LinearLayout") with { Bounds = new(0, 0, 360, 300), DrawingOrder = 1 }], Plain(200));
        var after = Snapshot([.. before.App.Items!.Nodes,
            Node(3, 1, "android.widget.LinearLayout") with { Bounds = new(0, 300, 310, 800), DrawingOrder = 2 }], Plain(200));
        var arrival = AndroidInWindow.Classify(before, after, null, StateEvent(9));
        Assert.DoesNotContain(arrival.Signals, signal => signal.Contains("drawn over", StringComparison.Ordinal));
    }

    [Fact]
    public void ALoneNewControlDrawnOverContentThatStayedIsAControlThatChangedNotAPanel()
    {
        // A menu item that closes its menu can swap the button that opened it for another, drawn over the same list: a
        // new node over content that stayed, after a window state change, but with nothing of its own below it.
        AndroidTreeNode[] Swapped(AndroidTreeNode button) => [.. Holder().Where(node => node.Index != 4), button];
        var before = Snapshot(Holder(), Plain(200));
        var home = Button(5, "Home", 1) with { Bounds = new(20, 100, 80, 160), DrawingOrder = 2 };
        var after = Snapshot(Swapped(home), Plain(200));
        var arrival = AndroidInWindow.Classify(before, after, null, StateEvent(9));
        Assert.Equal(AndroidScreenRelation.None, arrival.Relation);
        Assert.DoesNotContain(arrival.Signals, signal => signal.Contains("drawn over", StringComparison.Ordinal));
        // However large it is: a lone new node as wide as the branch is still one node.
        var wide = Snapshot(Swapped(Branch()[0] with { ImportantForAccessibility = true }), Plain(200));
        Assert.Equal(AndroidScreenRelation.None, AndroidInWindow.Classify(before, wide, null, StateEvent(9)).Relation);
        // The same new button with a node of its own below it is a branch, and a branch over the list is a panel.
        var holding = Snapshot([.. Swapped(home), Node(6, 5, "android.widget.ImageView") with { Bounds = new(30, 110, 70, 150) }], Plain(200));
        Assert.Equal(AndroidScreenRelation.Overlay, AndroidInWindow.Classify(before, holding, null, StateEvent(9)).Relation);
    }

    [Fact]
    public void AScreenReachedFromAPanelThatTheTapClosedIsOverTheScreenThePanelWasOver()
    {
        var home = Snapshot(Holder(), Plain(200));
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Drawer");
        var open = Snapshot([.. Holder(), .. Branch(dismissAction: true)], Plain(200));
        var menu = graph.Arrive(AndroidInteractionExploration.Sign(open, PackageName), "Drawer").Screen;
        graph.InWindow(menu, graph.Home, AndroidInWindow.Classify(home, open, Control(Holder()[4])));
        Assert.Equal(AndroidScreenRelation.Overlay, menu.Relation);
        Assert.NotNull(menu.PanelNode);

        // A menu item that closed the menu and opened a sheet of its own: the menu's branch left the tree.
        AndroidTreeNode[] Sheet(int first) =>
        [
            Node(first, 0, "android.widget.FrameLayout") with { Bounds = new(0, 500, 360, 800), PaneTitle = "Synthetic sheet" },
            Button(first + 1, "Sheet choice", first) with { Bounds = new(20, 560, 340, 620) }
        ];
        var closed = Snapshot([.. Holder(), .. Sheet(20)], Plain(200));
        var sheet = graph.Arrive(AndroidInteractionExploration.Sign(closed, PackageName), "Drawer").Screen;
        graph.InWindow(sheet, menu, AndroidInWindow.Classify(open, closed, Control(Branch()[2])));
        Assert.Equal(AndroidScreenRelation.Overlay, sheet.Relation);
        Assert.Same(graph.Home, sheet.Parent);
        Assert.Contains(sheet.RelationSignals, signal => signal.Contains($"{menu.Name}'s panel, which the tap was on, was no longer shown",
            StringComparison.Ordinal) && signal.Contains($"over {graph.Home.Name}, not {menu.Name}", StringComparison.Ordinal));

        // The same sheet opened while the menu stayed open is over the menu.
        var both = Snapshot([.. Holder(), .. Branch(dismissAction: true), .. Sheet(30)], Plain(200));
        var over = graph.Arrive(AndroidInteractionExploration.Sign(both, PackageName), "Drawer").Screen;
        graph.InWindow(over, menu, AndroidInWindow.Classify(open, both, Control(Branch()[2])));
        Assert.Same(menu, over.Parent);
        Assert.DoesNotContain(over.RelationSignals, signal => signal.Contains("no longer shown", StringComparison.Ordinal));

        // A screen with no tree of its own recorded says nothing about the panel, so it stays over the menu.
        var unknown = graph.Arrive(Sig("unknown"), "Drawer").Screen;
        graph.InWindow(unknown, menu, new(AndroidScreenRelation.Overlay, ["a pane title appeared (observation from the tree)"]));
        Assert.Same(menu, unknown.Parent);
    }

    [Fact]
    public void RowsAlikeButForTheWordsBelowThemAreToldApartByThoseWords()
    {
        // Clickable rows with no id, text or description of their own, whose words are on a child, as list rows often are.
        AndroidTreeNode Row(int index, int top) => Node(index, 1, "android.view.ViewGroup") with
        {
            Clickable = true, Bounds = new(0, top, 360, top + 60)
        };
        AndroidTreeNode Line(int index, int row, string text, int top) =>
            Node(index, row, "android.widget.TextView") with { Text = text, Bounds = new(20, top + 10, 340, top + 50) };
        AndroidTreeNode[] Rows(string first, string second, string third) =>
        [
            Root(), Column(),
            Row(2, 100), Line(3, 2, first, 100),
            Row(4, 200), Line(5, 4, second, 200), Node(6, 4, "android.widget.ImageView") with { ContentDescription = "Arrow", Bounds = new(300, 210, 340, 250) },
            Row(7, 300), Line(8, 7, third, 300)
        ];
        var nodes = Rows("First line", "Second line", "Third line");
        Assert.Equal("Second line Arrow", AndroidNavigationControl.WordsBelow(nodes[4], nodes));
        Assert.Null(AndroidNavigationControl.WordsBelow(nodes[3], nodes));
        // Words further down, inside a group in the row, are the row's too; a row with words of its own keeps those.
        AndroidTreeNode[] Nested =
        [
            Root(), Column(), Row(2, 100), Node(3, 2, "android.widget.LinearLayout") with { Bounds = new(20, 110, 340, 150) },
            Line(4, 3, "Nested line", 100)
        ];
        Assert.Equal("Nested line", AndroidNavigationControl.WordsBelow(Nested[2], Nested));
        var described = Nested.Select(node => node.Index == 2 ? node with { ContentDescription = "Own words" } : node).ToArray();
        Assert.Null(AndroidNavigationControl.WordsBelow(described[2], described));
        var control = AndroidInteractionExploration.ControlOf(
            new AndroidInvestigationCandidate(new AndroidInteractionCandidate("Second line", "Click", [nodes[4].Bounds], true, 4), true, true),
            new AndroidLiveTreeItems(1, 0, nodes, Truncated: false, MissingChildren: 0), nodes[4].Bounds);
        Assert.Equal("Second line Arrow", control.Words);

        // On the screen again, with the rows in another order, the row is the one with its words.
        var moved = Snapshot(Rows("Third line", "First line", "Second line").Select(node => node.Index switch
        {
            6 => node with { Index = 9, Parent = 7, Bounds = new(300, 310, 340, 350) },
            _ => node
        }).ToArray(), Plain(200));
        Assert.Equal(new AndroidNodeBounds(0, 300, 360, 360), AndroidInteractionExploration.Locate(moved, control with { Words = "Second line Arrow" }));
        Assert.Equal(7, AndroidInWindow.NodeOf(moved, control with { Words = "Second line Arrow" })?.Index);
        // Without words, or with words no row has, or two rows with the same words, it is not guessed.
        Assert.Null(AndroidInteractionExploration.Locate(moved, control with { Words = null }));
        Assert.Null(AndroidInteractionExploration.Locate(moved, control with { Words = "Fourth line" }));
        var twins = Snapshot(Rows("Same line", "Same line", "Other line").Where(node => node.Index != 6).ToArray(), Plain(200));
        Assert.Null(AndroidInteractionExploration.Locate(twins, control with { Words = "Same line" }));
        // A row that is the only one of its kind is found as before, even when its words have changed.
        var alone = Snapshot([Root(), Column(), Row(2, 100), Line(3, 2, "Changed line", 100)], Plain(200));
        Assert.Equal(new AndroidNodeBounds(0, 100, 360, 160), AndroidInteractionExploration.Locate(alone, control));
    }

    [Theory]
    [InlineData("worded", "android.view.View", "Close", 0)]
    [InlineData("unworded", "android.widget.Button", null, null)]
    [InlineData("only one", "android.widget.Button", null, 10)]
    [InlineData("bare responds", "android.widget.Button", null, null)]
    [InlineData("long press area", "android.view.View", "Close", 0)]
    [InlineData("click action area", "android.view.View", "Close", 0)]
    [InlineData("button past area", "android.widget.Button", null, null)]
    [InlineData("area not shown", "android.widget.Button", null, null)]
    [InlineData("wrapped", "android.view.View", "Close", 0)]
    public void ABareNodeThatCannotBeToldApartIsKeptByTheClickableAreaHoldingIt(string change, string kept, string? words, int? foundLeft)
    {
        // A dialog's close area responds to a touch and holds a description and a bare button that does not, as do its
        // other buttons' areas, so the bare buttons are alike. The tap matched the close area's bare button; it is kept by
        // the area, which its words tell apart, whether the area responds to a click, a long press or only the click
        // action. Without the words the area is not told apart either, and a bare button that is the only one of its kind
        // is kept as it is. So is one that responds to a touch itself, one reaching past the area, which a tap there
        // would not reach through it, and one whose area Android reports as not visible, which the area is not found by. A
        // layout between the button and the area that does not respond to a touch is passed over.
        AndroidTreeNode Area(int index, int top) => Node(index, 1, "android.view.View") with
        {
            Clickable = !(index == 2 && change is "long press area" or "click action area"),
            LongClickable = index == 2 && change == "long press area",
            Actions = index == 2 && change == "click action area" ? [new AndroidNodeAction(16, null)] : [],
            VisibleToUser = !(index == 2 && change == "area not shown"),
            Bounds = new(0, top, 360, top + 60)
        };
        AndroidTreeNode Bare(int index, int area, int top) => Node(index, area, "android.widget.Button") with
        {
            Clickable = change == "bare responds", Bounds = new(10, top + 5, 350, top + (index == 4 && change == "button past area" ? 75 : 55))
        };
        AndroidTreeNode[] nodes =
        [
            Root(), Column(),
            Area(2, 100), .. change != "unworded" ?
                [Node(3, 2, "android.view.View") with { ContentDescription = "Close", Bounds = new(20, 110, 60, 150) }] :
                Array.Empty<AndroidTreeNode>(),
            .. change == "wrapped" ?
                new[] { Node(8, 2, "android.widget.FrameLayout") with { Bounds = new(5, 102, 355, 158) }, Bare(4, 8, 100) } :
                [Bare(4, 2, 100)],
            Area(5, 200), Node(6, 5, "android.widget.TextView") with { Text = "Continue", Bounds = new(20, 210, 340, 250) },
            .. change != "only one" ? [Bare(7, 5, 200)] : Array.Empty<AndroidTreeNode>()
        ];
        var control = AndroidInteractionExploration.ControlOf(
            new AndroidInvestigationCandidate(new AndroidInteractionCandidate("Close X", "Click", [nodes.First(node => node.Index == 4).Bounds], true, 4),
                true, true),
            new AndroidLiveTreeItems(1, 0, nodes, Truncated: false, MissingChildren: 0), new(10, 105, 350, 155));

        Assert.Equal(kept, control.ClassName);
        Assert.Equal(words, control.Words);
        // Found again: the area, or the button where it is the only one of its kind; nothing where neither is told apart.
        Assert.Equal(foundLeft, AndroidInteractionExploration.Locate(Snapshot(nodes, Plain(200)), control)?.Left);
    }

    [Fact]
    public void ABranchDrawnBeforeTheContentIsUnderItAndNotAPanel()
    {
        var before = Snapshot(Holder(), Plain(200));
        var after = Snapshot([.. Holder(), .. Branch().Select(node => node.Index == 10 ? node with { DrawingOrder = 0 } : node)], Plain(200));
        var arrival = AndroidInWindow.Classify(before, after, null, StateEvent(9));
        Assert.Equal(AndroidScreenRelation.None, arrival.Relation);
    }

    [Fact]
    public void NodesBelowADrawingSurfaceSuchAsAMapsMarkersAreLeftOutOfTheScreensShape()
    {
        // A drawing surface cannot hold child views, so a node below it describes something drawn on it, as a pin a tap
        // drops on a map. The screen with the pin is the same screen.
        AndroidTreeNode[] Map(string surface, bool pin) =>
        [
            Root(), Column(), Heading(2, "Synthetic map"),
            Node(3, 1, surface) with { ContentDescription = "Synthetic map", Bounds = new(0, 100, 360, 700) },
            .. pin ? [Node(4, 3, "android.view.View") with { ContentDescription = "Marker", ImportantForAccessibility = false, Bounds = new(40, 300, 80, 340) },
                Node(5, 4, "android.widget.TextView") with { Text = "Marker label", Bounds = new(40, 340, 120, 360) }]
                : Array.Empty<AndroidTreeNode>()
        ];
        foreach (var surface in new[] { "android.view.TextureView", "android.view.SurfaceView", "android.opengl.GLSurfaceView" })
        {
            var without = Snapshot(Map(surface, pin: false), Plain(200));
            var with = Snapshot(Map(surface, pin: true), Plain(200));
            Assert.Equal(AndroidInteractionExploration.Sign(without, PackageName).Key, AndroidInteractionExploration.Sign(with, PackageName).Key);
            Assert.False(AndroidInWindow.Changed(without, with, []));
            var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(without, PackageName), "Map");
            Assert.Same(graph.Home, graph.Find(AndroidInteractionExploration.Sign(with, PackageName)));
            Assert.Same(graph.Home, graph.Find(AndroidInteractionExploration.Sign(with, PackageName) with { Nodes = with.App.Items!.Nodes }));
        }
        // The surface itself is part of the screen.
        Assert.NotEqual(AndroidInteractionExploration.Sign(Snapshot(Map("android.view.TextureView", pin: false), Plain(200)), PackageName).Key,
            AndroidInteractionExploration.Sign(Snapshot(Map("android.view.TextureView", pin: false).Take(3).ToArray(), Plain(200)), PackageName).Key);
        // The same node below an ordinary view is part of the screen, and a node beside the surface still counts.
        var plain = Snapshot(Map("android.widget.FrameLayout", pin: false), Plain(200));
        Assert.NotEqual(AndroidInteractionExploration.Sign(plain, PackageName).Key,
            AndroidInteractionExploration.Sign(Snapshot(Map("android.widget.FrameLayout", pin: true), Plain(200)), PackageName).Key);
        var beside = Snapshot([.. Map("android.view.TextureView", pin: false), Button(6, "New button")], Plain(200));
        Assert.True(AndroidInWindow.Changed(Snapshot(Map("android.view.TextureView", pin: false), Plain(200)), beside, []));
    }

    [Fact]
    public void AnEmptyListAndTheNodesThatHoldOnlyItAreLeftOutOfTheScreensShape()
    {
        // An area for notices, kept as an empty list in a frame while there are none, which the app drops on some visits.
        AndroidTreeNode[] Bare() => [Root(), Column(), Heading(2, "Synthetic home"), Button(3, "Show panel")];
        AndroidTreeNode EmptyList(int index, int parent) => Node(index, parent, "androidx.recyclerview.widget.RecyclerView") with
        {
            CollectionInfo = new AndroidCollectionInfo(0, 1, false, 0), ChildCount = 0, Bounds = new(0, 700, 360, 800)
        };
        AndroidTreeNode Frame(int index, int parent) => Node(index, parent, "android.widget.FrameLayout") with
        {
            ImportantForAccessibility = false, ChildCount = 1, Bounds = new(0, 700, 360, 800)
        };
        string Key(AndroidTreeNode[] nodes) => AndroidInteractionExploration.Sign(Snapshot(nodes, Plain(200)), PackageName).Key;
        var without = Snapshot(Bare(), Plain(200));
        AndroidTreeNode[] Notices() => [.. Bare(), Frame(4, 0), EmptyList(5, 4)];
        var with = Snapshot(Notices(), Plain(200));
        Assert.Equal(Key(Bare()), Key(Notices()));
        Assert.False(AndroidInWindow.Changed(without, with, []));
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(with, PackageName), "Home");
        Assert.Same(graph.Home, graph.Find(AndroidInteractionExploration.Sign(without, PackageName)));
        // Two holders deep, and a scrolling container with nothing in it, are left out the same way.
        Assert.Equal(Key(Bare()), Key([.. Bare(), Frame(4, 0), Frame(5, 4), EmptyList(6, 5) with { CollectionInfo = null, Scrollable = true }]));
        // A holder with something else in it stays, without the empty list.
        AndroidTreeNode[] Holding(bool list) => [.. Bare(), Frame(4, 0), Button(5, "Dismiss notices", 4), .. list ? [EmptyList(6, 4)] : Array.Empty<AndroidTreeNode>()];
        Assert.Equal(Key(Holding(list: false)), Key(Holding(list: true)));
        Assert.NotEqual(Key(Bare()), Key(Holding(list: false)));

        // These show or offer something, so they stay: a list with an item, a list Android says has children the tree
        // does not hold, a list with words, a holder with words, a holder that can be tapped, and a list at the top.
        Assert.NotEqual(Key(Bare()), Key([.. Notices(), Node(6, 5, "android.widget.TextView") with { Text = "Notice" }]));
        Assert.NotEqual(Key(Bare()), Key([.. Bare(), Frame(4, 0), EmptyList(5, 4) with { ChildCount = 2 }]));
        Assert.NotEqual(Key(Bare()), Key([.. Bare(), Frame(4, 0), EmptyList(5, 4) with { ContentDescription = "No notices" }]));
        Assert.NotEqual(Key(Bare()), Key([.. Bare(), Frame(4, 0) with { ContentDescription = "Notices" }, EmptyList(5, 4)]));
        Assert.NotEqual(Key(Bare()), Key([.. Bare(), Frame(4, 0) with { Clickable = true }, EmptyList(5, 4)]));
        Assert.NotEqual(Key(Bare()), Key([.. Bare(), Frame(4, 0), EmptyList(5, 4) with { Checkable = true }]));
        Assert.NotEqual("", AndroidScreenSignature.ShapeOf([EmptyList(0, 0) with { Parent = null }]));
        // A node with nothing below it that is not a list, such as a picture with no description, stays.
        Assert.NotEqual(Key(Bare()), Key([.. Bare(), Frame(4, 0), Node(5, 4, "android.widget.ImageView")]));
    }

    [Fact]
    public void ARowOfRadioButtonsWhoseCheckMovesIsATabRowAndTheOneCheckedBeforeIsTheWayBack()
    {
        // Android leaves such a row's items all selected or none, so the checked state is what says which is shown.
        AndroidTreeNode[] Row(int chosen, bool allSelected, params AndroidTreeNode[] content) =>
        [
            Root(), Column(), Heading(2, "Synthetic choices"),
            Node(3, 1, "android.view.ViewGroup") with { Bounds = new(0, 200, 360, 248) },
            Choice(4, "First", chosen == 4, allSelected) with { Bounds = new(0, 200, 120, 248) },
            Choice(5, "Second", chosen == 5, allSelected) with { Bounds = new(120, 200, 240, 248) },
            Choice(6, "Third", chosen == 6, allSelected) with { Bounds = new(240, 200, 360, 248) },
            Node(7, 1, "android.widget.FrameLayout") with { Bounds = new(0, 260, 360, 600) },
            .. content
        ];
        foreach (var allSelected in new[] { false, true })
        {
            var before = Snapshot(Row(4, allSelected, Button(8, "Count visits", 7)), Plain(200));
            var after = Snapshot(Row(5, allSelected, Button(8, "Show tip", 7), Button(9, "Show second tip", 7)), Plain(200));
            Assert.True(AndroidInWindow.Changed(before, after, []));
            var arrival = AndroidInWindow.Classify(before, after, Control(Row(4, allSelected)[5]));
            Assert.Equal(AndroidScreenRelation.Tab, arrival.Relation);
            Assert.Equal("First", arrival.ReturnControl!.Text);
            Assert.Contains(arrival.Signals, signal => signal.Contains("\"Second\" became checked", StringComparison.Ordinal));
        }
        // Check boxes that stay checked together are choices, not tabs.
        var boxes = Snapshot(Row(4, false, Button(8, "Count visits", 7)), Plain(200));
        var both = Snapshot(Row(5, false, Button(8, "Show tip", 7), Button(9, "Show second tip", 7))
            .Select(node => node.Index == 4 ? node with { Checked = "checked" } : node).ToArray(), Plain(200));
        Assert.NotEqual(AndroidScreenRelation.Tab, AndroidInWindow.Classify(boxes, both, Control(Row(4, false)[5])).Relation);
        // Tapping the one checked already is not a move to another tab, whatever else changed.
        var twice = Snapshot(Row(4, false, Button(8, "Count visits", 7)).Select(node => node.Index == 5 ? node with { Checked = "checked" } : node)
            .ToArray(), Plain(200));
        Assert.NotEqual(AndroidScreenRelation.Tab, AndroidInWindow.Classify(twice, Snapshot(Row(4, false, Button(8, "Show tip", 7),
            Button(9, "Show second tip", 7)), Plain(200)), Control(Row(4, false)[4])).Relation);
        // A checked state Android does not report as checkable says nothing.
        AndroidTreeNode[] Uncheckable(int chosen, params AndroidTreeNode[] content) =>
            Row(chosen, false, content).Select(node => node.Index is 4 or 5 or 6 ? node with { Checkable = false } : node).ToArray();
        Assert.NotEqual(AndroidScreenRelation.Tab, AndroidInWindow.Classify(Snapshot(Uncheckable(4, Button(8, "Count visits", 7)), Plain(200)),
            Snapshot(Uncheckable(5, Button(8, "Show tip", 7), Button(9, "Show second tip", 7)), Plain(200)), Control(Uncheckable(4)[5])).Relation);
    }

    [Fact]
    public void TheSamePanelOverAnotherScreenIsTheOverlayFoundBeforeAndIsNotInvestigatedAgain()
    {
        AndroidTreeNode[] Other() => [.. Screen(), Button(7, "Another control")];
        var home = Snapshot(Screen(), Plain(200));
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Overlays");
        var overHome = Snapshot([.. Screen(), .. Panel(paneTitle: "Synthetic panel")], Plain(200));
        var first = graph.Arrive(AndroidInteractionExploration.Sign(overHome, PackageName), "Overlays").Screen;
        graph.Record(graph.Home, "Show panel", AndroidNavigationMethod.Touch, first, control: Control(Screen()[2]));
        graph.InWindow(first, graph.Home, AndroidInWindow.Classify(home, overHome, Control(Screen()[2])));
        Assert.Equal("Overlay 2", first.Name);
        Assert.Null(first.SameAs);

        var other = Snapshot(Other(), Plain(200));
        var second = graph.Arrive(AndroidInteractionExploration.Sign(other, PackageName), "Other").Screen;
        graph.Record(graph.Home, "Count taps", AndroidNavigationMethod.Touch, second, control: Control(Screen()[4]));
        Assert.Equal("Screen 3", second.Name);
        var overOther = Snapshot([.. Other(), .. Panel(paneTitle: "Synthetic panel")], Plain(200));
        var again = graph.Arrive(AndroidInteractionExploration.Sign(overOther, PackageName), "Other").Screen;
        Assert.NotSame(first, again);
        graph.Record(second, "Show panel", AndroidNavigationMethod.Touch, again, control: Control(Screen()[2]));
        graph.InWindow(again, second, AndroidInWindow.Classify(other, overOther, Control(Screen()[2])));
        Assert.Same(first, again.SameAs);
        Assert.Equal(2, again.Number);
        Assert.Equal("Overlay 2 over Screen 3", again.Name);
        Assert.Equal(AndroidScreenProgress.NotExplored, again.Progress);
        Assert.False(again.OutsidePending);

        // The next screen takes the next number; the copy is not counted.
        Assert.Equal("Screen 4", graph.Arrive(Sig("next"), "Next").Screen.Name);
        // Found a third time, it is still the first overlay, not a copy of the copy.
        AndroidTreeNode[] Third() => [.. Screen(), Button(7, "Another control"), Button(8, "Third control")];
        var third = Snapshot(Third(), Plain(200));
        var overThird = Snapshot([.. Third(), .. Panel(paneTitle: "Synthetic panel")], Plain(200));
        var thrice = graph.Arrive(AndroidInteractionExploration.Sign(overThird, PackageName), "Third").Screen;
        graph.InWindow(thrice, second, AndroidInWindow.Classify(third, overThird, Control(Screen()[2])));
        Assert.Same(first, thrice.SameAs);
        Assert.Equal("Overlay 2 over Screen 3", thrice.Name);
        Assert.Equal("Screen 5", graph.Arrive(Sig("after"), "After").Screen.Name);
        foreach (var done in new[] { graph.Home, first, second })
        {
            graph.Finish(done);
        }
        Assert.NotSame(again, graph.NextRoute([graph.Home])?.Target);
        var described = string.Join("\n", graph.Describe());
        Assert.Contains("2 overlays were also found again over other screens", described, StringComparison.Ordinal);
        Assert.Contains("Overlay 2 over Screen 3, Other: first reached from Screen 3 by Show panel", described, StringComparison.Ordinal);
        Assert.Contains("taken as the same panel, opened over Screen 3", described, StringComparison.Ordinal);
        Assert.Contains("Found 5 screens", described, StringComparison.Ordinal);
        Assert.Contains(graph.Hierarchy(), line => line.StartsWith("Screen 1 > Screen 3 > Overlay 2 over Screen 3: the same panel as Overlay 2, over Screen 3",
            StringComparison.Ordinal));
    }

    [Fact]
    public void APanelWithAnotherShapeOverAnotherScreenIsAnOverlayOfItsOwn()
    {
        AndroidTreeNode[] Other() => [.. Screen(), Button(7, "Another control")];
        var home = Snapshot(Screen(), Plain(200));
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Overlays");
        var overHome = Snapshot([.. Screen(), .. Panel(paneTitle: "Synthetic panel")], Plain(200));
        var first = graph.Arrive(AndroidInteractionExploration.Sign(overHome, PackageName), "Overlays").Screen;
        graph.InWindow(first, graph.Home, AndroidInWindow.Classify(home, overHome, Control(Screen()[2])));
        var other = Snapshot(Other(), Plain(200));
        var second = graph.Arrive(AndroidInteractionExploration.Sign(other, PackageName), "Other").Screen;
        AndroidTreeNode[] Longer() => [.. Panel(paneTitle: "Synthetic panel"), Button(15, "Another choice", 11) with { Bounds = new(40, 485, 320, 499) }];
        var overOther = Snapshot([.. Other(), .. Longer()], Plain(200));
        var own = graph.Arrive(AndroidInteractionExploration.Sign(overOther, PackageName), "Other").Screen;
        graph.InWindow(own, second, AndroidInWindow.Classify(other, overOther, Control(Screen()[2])));
        Assert.Null(own.SameAs);
        Assert.Equal("Overlay 4", own.Name);
        Assert.Equal(AndroidScreenProgress.NotInvestigated, own.Progress);

        // The same panel in a window with another title is not the same window, so it is an overlay of its own.
        AndroidTreeNode[] Titled() => [.. Screen(), Button(7, "Another control"), Button(8, "Third control")];
        var titled = Snapshot(Titled(), Plain(200), "Other window");
        var overTitled = Snapshot([.. Titled(), .. Panel(paneTitle: "Synthetic panel")], Plain(200), "Other window");
        var elsewhere = graph.Arrive(AndroidInteractionExploration.Sign(overTitled, PackageName), "Other window").Screen;
        graph.InWindow(elsewhere, second, AndroidInWindow.Classify(titled, overTitled, Control(Screen()[2])));
        Assert.Null(elsewhere.SameAs);
        Assert.Equal("Overlay 5", elsewhere.Name);
    }

    [Fact]
    public void APanelRecognisedByALoneNodeIsNotMatchedToAnotherByItsRoleAlone()
    {
        // A lone node's role says too little: two different panels can each be one node of the same class.
        AndroidTreeNode[] Other() => [.. Screen(), Button(7, "Another control")];
        AndroidTreeNode[] Lone(string text) => [Node(10, 0, "android.widget.TextView") with { Text = text, Bounds = Card }];
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(Snapshot(Screen(), Plain(200)), PackageName), "Overlays");
        AndroidScreenNode Over(AndroidTreeNode[] behind, string text, AndroidScreenNode from)
        {
            var nodes = (AndroidTreeNode[])[.. behind, .. Lone(text)];
            var screen = graph.Arrive(AndroidInteractionExploration.Sign(Snapshot(nodes, Plain(200)), PackageName), text).Screen;
            graph.InWindow(screen, from, new(AndroidScreenRelation.Overlay, ["a new node appeared (observation from the tree)"])
            {
                Panel = Card, PanelNode = AndroidScrollContainers.TargetOf(nodes, 10)
            });
            return screen;
        }
        Over(Screen(), "First note", graph.Home);
        var second = graph.Arrive(AndroidInteractionExploration.Sign(Snapshot(Other(), Plain(200)), PackageName), "Other").Screen;
        var other = Over(Other(), "Second note", second);
        Assert.Null(other.SameAs);
        Assert.Equal(AndroidScreenProgress.NotInvestigated, other.Progress);
    }

    // Stage 3a, slice 2: a panel a mapping step opened, told from content the step scrolled into a list from 100 to 700.
    private static readonly AndroidNodeBounds ListArea = new(0, 100, 360, 700);

    private static AndroidTreeNode[] Listed(params AndroidTreeNode[] added) =>
        [Root(), Column(), Node(7, 1, "android.widget.ListView") with { Bounds = ListArea, Scrollable = true }, .. added];

    private static (AndroidNodeBounds Panel, AndroidTreeNode Key, IReadOnlyList<string> Signals)? Opens(AndroidScrollAxis? axis,
        bool dimmed, params AndroidTreeNode[] added)
    {
        var before = Snapshot(Listed(), Plain(200));
        var after = Snapshot(Listed(added), dimmed ? Dimmed(200, 0.4) : Plain(200));
        return AndroidInWindow.Opened(before, after, AndroidScrollContainers.TargetOf(after.App.Items!.Nodes, 7), 50, null, axis);
    }

    private static AndroidTreeNode Added(int parent, string className, AndroidNodeBounds bounds) =>
        Node(20, parent, className) with { Bounds = bounds };

    [Theory]
    [InlineData(100, 110, 260, 690, "across", true)]
    [InlineData(100, 110, 260, 690, "down", false)]
    [InlineData(40, 110, 320, 300, "down", false)]
    [InlineData(40, 200, 320, 690, "down", false)]
    [InlineData(40, 200, 400, 300, "down", false)]
    [InlineData(40, 200, 320, 300, "down", true)]
    [InlineData(60, 200, 300, 300, "unknown", true)]
    [InlineData(10, 200, 320, 300, "unknown", false)]
    public void ANewDialogInAListIsAPanelOnlyFurtherFromTheListsEdgesThanTheStepMovedItTheWayItScrolls(int left, int top, int right,
        int bottom, string way, bool panel)
    {
        AndroidScrollAxis? axis = way switch { "across" => AndroidScrollAxis.Horizontal, "down" => AndroidScrollAxis.Vertical, _ => null };
        var opened = Opens(axis, false, Added(7, "android.app.AlertDialog", new(left, top, right, bottom)));

        Assert.Equal(panel, opened is not null);
        if (opened is { } found)
        {
            Assert.Equal(new AndroidNodeBounds(left, top, right, bottom), found.Panel);
            Assert.Contains(found.Signals, signal => signal.Contains("names a dialog", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void ANewNodeInAListWhoseClassNamesNoDialogOrThatIsNotVisibleIsNotAPanel()
    {
        Assert.Null(Opens(AndroidScrollAxis.Vertical, false, Added(7, "android.widget.FrameLayout", new(40, 200, 320, 300))));
        Assert.Null(Opens(AndroidScrollAxis.Vertical, false, Added(7, "android.app.AlertDialog", new(40, 200, 320, 300)) with { VisibleToUser = false }));
    }

    [Theory]
    [InlineData(7, 110, false)]
    [InlineData(7, 200, true)]
    [InlineData(1, 110, true)]
    public void ADismissablePanelIsAPanelOutsideTheListOrDeepInIt(int parent, int top, bool panel)
    {
        var opened = Opens(AndroidScrollAxis.Vertical, false,
            Added(parent, "android.widget.FrameLayout", new(40, top, 320, top + 100)) with { Dismissable = true });

        Assert.Equal(panel, opened is not null);
        if (opened is { } found && parent == 7)
        {
            Assert.Contains(found.Signals, signal => signal.Contains("more than 50 pixels from its edges", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(7, false)]
    [InlineData(1, true)]
    public void AnAreaFoundByTheDarkerPictureIsAPanelWhenItsNewNodesAreOutsideTheList(int parent, bool panel)
    {
        // No node declares the panel: it is found by the new nodes' area and the picture outside it going darker.
        var opened = Opens(AndroidScrollAxis.Vertical, true,
            Added(parent, "android.widget.TextView", new(Card.Left, Card.Top, Card.Right, 380)) with { Text = "First" },
            Node(21, parent, "android.widget.TextView") with { Bounds = new(Card.Left, 380, Card.Right, Card.Bottom), Text = "Second" });

        Assert.Equal(panel, opened is not null);
        if (opened is { } found)
        {
            Assert.Equal(Card, found.Panel);
            // The largest new node in it is the one it is known again by.
            Assert.Equal(380, found.Key.Bounds.Top);
        }
    }

    private static readonly AndroidNodeBounds BranchBounds = new(0, 0, 310, 800);

    /// <summary>A holder with a full-window list drawn first and a menu button drawn over it.</summary>
    private static AndroidTreeNode[] Holder() =>
    [
        Root(),
        Node(1, 0, "android.widget.FrameLayout") with { Bounds = Window },
        Node(2, 1, "android.widget.ScrollView") with { Bounds = Window, DrawingOrder = 1, Scrollable = true },
        Heading(3, "Synthetic list") with { Parent = 2, Bounds = new(20, 200, 340, 250) },
        Button(4, "Menu", 1) with { Bounds = new(20, 100, 80, 160), DrawingOrder = 2 }
    ];

    /// <summary>A new branch under the holder, drawn after its list, over 86% of the window's width.</summary>
    private static AndroidTreeNode[] Branch(bool dismissAction = false) =>
    [
        Node(10, 1, "android.widget.LinearLayout") with
        {
            Bounds = BranchBounds, DrawingOrder = 3, ImportantForAccessibility = false,
            Actions = dismissAction ? [new AndroidNodeAction(0x00100000, null)] : []
        },
        Heading(11, "Synthetic menu") with { Parent = 10, Bounds = new(20, 40, 290, 90) },
        Button(12, "First choice", 10) with { Bounds = new(20, 120, 290, 180) },
        Button(13, "Second choice", 10) with { Bounds = new(20, 200, 290, 260) }
    ];

    private static AndroidAccessibilityEvent StateEvent(long index) => new()
    {
        Index = index, EventType = 32, EventTypeName = AndroidAccessibilityRecords.WindowStateChangedName, EventTimeMilliseconds = 1,
        ReceivedPhoneNanoseconds = 1, HandledPhoneNanoseconds = 1, WindowId = 5, PackageName = PackageName,
        ClassName = "android.widget.FrameLayout"
    };

    private static AndroidScreenSignature Sig(string shape) =>
        new(PackageName, AndroidScreenKind.Screen, "TYPE_APPLICATION", "Fixture app", shape, Partial: false);

    private static AndroidNavigationControl Control(AndroidTreeNode node) => new(node.Text ?? "", node.Bounds)
    {
        ClassName = node.ClassName,
        ViewId = node.ViewId,
        Text = node.Text,
        Description = node.ContentDescription
    };

    private static AndroidTreeNode[] Screen(bool hidden = false) =>
    [
        Root(),
        Column() with { ImportantForAccessibility = !hidden },
        Button(2, "Show panel", 1) with { Bounds = new(20, 100, 340, 160), ImportantForAccessibility = !hidden },
        Button(3, "Show sheet", 1) with { Bounds = new(20, 180, 340, 240), ImportantForAccessibility = !hidden },
        Button(4, "Count taps", 1) with { Bounds = new(20, 260, 340, 320), ImportantForAccessibility = !hidden },
        Heading(5, "Synthetic overlays") with { Bounds = new(20, 40, 340, 90), ImportantForAccessibility = !hidden },
        Node(6, 1, "android.widget.TextView") with { Text = "Taps counted: 0", Bounds = new(20, 330, 340, 370), ImportantForAccessibility = !hidden }
    ];

    private static AndroidTreeNode[] Panel(string? paneTitle = null, bool layerClickable = false) =>
    [
        Node(10, 0, "android.widget.FrameLayout") with { Bounds = Window, Clickable = layerClickable, ImportantForAccessibility = false },
        Node(11, 10, "android.widget.LinearLayout") with { Bounds = Card, PaneTitle = paneTitle, Clickable = true },
        Heading(12, "Synthetic panel") with { Parent = 11, Bounds = new(40, 310, 320, 350) },
        Node(13, 11, "android.widget.TextView") with { Text = "Words in the panel.", Bounds = new(40, 355, 320, 400) },
        Button(14, "Close panel", 11) with { Bounds = new(40, 420, 320, 480) }
    ];

    private static AndroidTreeNode[] Tabs(bool first, params AndroidTreeNode[] content) =>
    [
        Root(),
        Column(),
        Heading(2, "Synthetic tabs") with { Bounds = new(20, 40, 340, 90) },
        Node(3, 1, "android.widget.LinearLayout") with { Bounds = new(0, 200, 360, 248) },
        Tab(4, "Summary", first) with { Bounds = new(0, 200, 180, 248) },
        Tab(5, "Details", !first) with { Bounds = new(180, 200, 360, 248) },
        Node(6, 1, "android.widget.FrameLayout") with { Bounds = new(0, 260, 360, 600) },
        .. content
    ];

    private static AndroidTreeNode Choice(int index, string text, bool chosen, bool selected) =>
        Node(index, 3, "android.widget.RadioButton") with
        {
            Text = text, Checkable = true, Checked = chosen ? "checked" : "unchecked", Selected = selected, Clickable = true
        };

    private static AndroidTreeNode Tab(int index, string text, bool selected) =>
        Node(index, 3, "android.app.ActionBar$Tab") with { Text = text, Selected = selected, Clickable = true };

    private static AndroidTreeNode Root() => Node(0, null, "android.widget.FrameLayout") with { Bounds = Window };

    private static AndroidTreeNode Column() => Node(1, 0, "android.widget.LinearLayout") with { Bounds = Window };

    private static AndroidTreeNode Heading(int index, string text) =>
        Node(index, 1, "android.widget.TextView") with { Text = text, Heading = true };

    private static AndroidTreeNode Button(int index, string text, int parent = 1) =>
        Node(index, parent, "android.widget.Button") with { Text = text, Clickable = true, Enabled = true,
            Bounds = new(20, 260 + (index - 6) * 70, 340, 320 + (index - 6) * 70) };

    private static AndroidTreeNode Node(int index, int? parent, string className) => new()
    {
        Index = index,
        Parent = parent,
        Depth = parent is null ? 0 : 1,
        WindowId = 5,
        PackageName = PackageName,
        ClassName = className,
        Bounds = new(0, index * 40, 360, index * 40 + 36),
        Checked = "unchecked",
        VisibleToUser = true,
        ImportantForAccessibility = true
    };

    private static AndroidLivePreviewFrame Plain(byte grey) => Frame((_, _) => grey);

    /// <summary>The same picture with everything outside the card darker by one ratio, and the card white.</summary>
    private static AndroidLivePreviewFrame Dimmed(byte grey, double ratio) => Frame((x, y) =>
        x >= Card.Left && x < Card.Right && y >= Card.Top && y < Card.Bottom ? (byte)255 : (byte)Math.Round(grey * ratio));

    private static AndroidLivePreviewFrame Frame(Func<int, int, byte> grey)
    {
        var rgb = new byte[Window.Right * Window.Bottom * 3];
        for (var y = 0; y < Window.Bottom; y++)
        {
            for (var x = 0; x < Window.Right; x++)
            {
                var value = grey(x, y);
                var i = (y * Window.Right + x) * 3;
                rgb[i] = rgb[i + 1] = rgb[i + 2] = value;
            }
        }
        return new(1, Window.Right, Window.Bottom, rgb) { PhoneNanoseconds = 1_000_000_000 };
    }

    private static AndroidInteractionSnapshot Snapshot(AndroidTreeNode[] nodes, AndroidLivePreviewFrame frame, string title = "Fixture app")
    {
        var window = new AndroidAccessibilityWindow { Id = 5, TypeName = "TYPE_APPLICATION", Title = title, Bounds = Window, Active = true };
        var app = new AndroidLiveWindowSnapshot(window, new AndroidLiveTreeItems(1, 0, nodes, Truncated: false, MissingChildren: 0));
        var tree = new AndroidLiveTreeSnapshot(AndroidLiveTreeState.Observed, 1, 0, [app], null, EarlierUpdateMissing: false);
        return new(tree, app, new AndroidTalkBackScope(window, PackageName),
            new AndroidLivePreviewSnapshot(AndroidLivePreviewState.ShowingFrames, 1, frame),
            new AndroidDisplayState("test", 0, Window.Right, Window.Bottom) { ShownWidth = Window.Right, ShownHeight = Window.Bottom },
            new AndroidTalkBackInput(0, 0, false), 0);
    }
}
