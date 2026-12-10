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
        // over the full-window list that stayed in the tree, with no pane title and no dismiss declaration.
        var before = Snapshot(Holder(), Plain(200));
        var after = Snapshot([.. Holder(), .. Branch()], Plain(200));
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
    public void ABranchDrawnBeforeTheContentIsUnderItAndNotAPanel()
    {
        var before = Snapshot(Holder(), Plain(200));
        var after = Snapshot([.. Holder(), .. Branch().Select(node => node.Index == 10 ? node with { DrawingOrder = 0 } : node)], Plain(200));
        var arrival = AndroidInWindow.Classify(before, after, null, StateEvent(9));
        Assert.Equal(AndroidScreenRelation.None, arrival.Relation);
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

    private static AndroidInteractionSnapshot Snapshot(AndroidTreeNode[] nodes, AndroidLivePreviewFrame frame)
    {
        var window = new AndroidAccessibilityWindow { Id = 5, TypeName = "TYPE_APPLICATION", Title = "Fixture app", Bounds = Window, Active = true };
        var app = new AndroidLiveWindowSnapshot(window, new AndroidLiveTreeItems(1, 0, nodes, Truncated: false, MissingChildren: 0));
        var tree = new AndroidLiveTreeSnapshot(AndroidLiveTreeState.Observed, 1, 0, [app], null, EarlierUpdateMissing: false);
        return new(tree, app, new AndroidTalkBackScope(window, PackageName),
            new AndroidLivePreviewSnapshot(AndroidLivePreviewState.ShowingFrames, 1, frame),
            new AndroidDisplayState("test", 0, Window.Right, Window.Bottom) { ShownWidth = Window.Right, ShownHeight = Window.Bottom },
            new AndroidTalkBackInput(0, 0, false), 0);
    }
}
