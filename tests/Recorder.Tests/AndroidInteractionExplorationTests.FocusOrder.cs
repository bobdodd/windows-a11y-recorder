using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// The focus order check (WCAG 2.4.3, Focus Order): the swipe and Tab orders measured against the screen's visual order,
/// top to bottom and, within a row, in the reading direction. Every departure is a failure; the measurement does not
/// judge whether it harms meaning.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    private static AndroidFocusStop At(int number, int left, int top, int right, int bottom, int region = 0) =>
        new(number, $"Fixture stop {number}", new(left, top, right, bottom), region, null);

    [Fact]
    public void FocusOrderThatFollowsRowsLeftToRightHasNoDepartures()
    {
        // Two rows of two, an icon and a taller label sharing the second row.
        AndroidFocusStop[] order = [At(1, 0, 0, 100, 50), At(2, 120, 0, 220, 50), At(3, 0, 100, 40, 140), At(4, 60, 90, 220, 150)];

        var result = AndroidFocusOrder.Measure("Swipe", order, rightToLeft: false);

        Assert.Equal(4, result.Compared);
        Assert.Empty(result.Departures);
        Assert.Contains("matched the visual order (top to bottom, left to right) over 4 stops (measurement from the trees)", result.Summary);
    }

    [Fact]
    public void FocusOrderDownColumnsDepartsFromRowsAndSaysWhereEachStopLies()
    {
        // A two by two grid reached down the columns: the fewest stops to move is one, the top right stop reached third.
        AndroidFocusStop[] order = [At(1, 0, 0, 100, 50), At(2, 0, 100, 100, 150), At(3, 120, 0, 220, 50), At(4, 120, 100, 220, 150)];

        var result = AndroidFocusOrder.Measure("Tab", order, rightToLeft: false);

        var departure = Assert.Single(result.Departures);
        Assert.Equal(2, departure.VisualPlace);
        Assert.Contains("is reached", departure.Words);
        Assert.Contains("in visual order (top to bottom, left to right): on the screen it lies after \"Fixture stop 1\" (stop 1) and before",
            departure.Words);
        Assert.EndsWith("(measurement from the trees).", departure.Words);
        Assert.Contains("1 stop is out of the visual order", result.Summary);
        Assert.Contains("Each is a failure of WCAG 2.4.3 Focus Order.", result.Summary);
    }

    [Fact]
    public void FocusOrderReadsRowsRightToLeftForARightToLeftScreen()
    {
        AndroidFocusStop[] order = [At(1, 120, 0, 220, 50), At(2, 0, 0, 100, 50), At(3, 120, 100, 220, 150)];

        Assert.Empty(AndroidFocusOrder.Measure("Swipe", order, rightToLeft: true).Departures);
        Assert.Single(AndroidFocusOrder.Measure("Swipe", order, rightToLeft: false).Departures);
        Assert.True(AndroidFocusOrder.RightToLeft(["\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD", "OK"]));
        Assert.False(AndroidFocusOrder.RightToLeft(["Fixture words", "\u05E9"]));
    }

    [Fact]
    public void FocusOrderLeavesOutAStopThatHoldsOthersAndPlacesAStopBesideStackedRowsAsTheRowsAreRead()
    {
        // A list holding two items, reached after them; then a panel down the left beside two rows.
        AndroidFocusStop[] list = [At(1, 10, 10, 190, 40), At(2, 10, 60, 190, 90), At(3, 0, 0, 200, 100)];
        var held = AndroidFocusOrder.Measure("Swipe", list, rightToLeft: false);
        Assert.Empty(held.Departures);
        Assert.Equal("holding other stops, so it has no place of its own in the visual order", Assert.Single(held.NotCompared).NotCompared);

        AndroidFocusStop[] panel = [At(1, 0, 0, 50, 300), At(2, 60, 0, 200, 40), At(3, 210, 0, 300, 40), At(4, 60, 100, 200, 140),
            At(5, 210, 100, 300, 140)];
        Assert.Empty(AndroidFocusOrder.Measure("Swipe", panel, rightToLeft: false).Departures);

        // A switch beside a label above its description goes after them, as a row is read; the same switch on the left
        // goes before them.
        AndroidFocusStop[] setting = [At(1, 0, 0, 800, 90), At(2, 0, 90, 800, 210), At(3, 880, 40, 1000, 160)];
        Assert.Empty(AndroidFocusOrder.Measure("Swipe", setting, rightToLeft: false).Departures);
        AndroidFocusStop[] leading = [At(1, 0, 40, 100, 160), At(2, 200, 0, 1000, 90), At(3, 200, 90, 1000, 210)];
        Assert.Empty(AndroidFocusOrder.Measure("Swipe", leading, rightToLeft: false).Departures);
        Assert.Single(AndroidFocusOrder.Measure("Swipe", [setting[2] with { Number = 1 }, setting[0] with { Number = 2 },
            setting[1] with { Number = 3 }], rightToLeft: false).Departures);
    }

    [Fact]
    public void FocusOrderLeavesOutStopsItCannotCompareAndSaysWhy()
    {
        AndroidFocusStop[] order = [At(1, 0, 0, 100, 50), new(2, "Fixture hidden", null, 0, "on content Android reported as not visible on screen"),
            At(3, 0, 100, 100, 150) with { Recovered = true }];

        var result = AndroidFocusOrder.Measure("Swipe", order, rightToLeft: false);

        Assert.Equal(2, result.Compared);
        Assert.Empty(result.Departures);
        Assert.Contains("1 stop was not compared: 1 on content Android reported as not visible on screen.", result.Summary);
        Assert.Contains("1 stop was reached after the recorder put the focus back", result.Summary);
        Assert.Contains("fewer than 2 stops could be compared",
            AndroidFocusOrder.Measure("Tab", [order[0], order[1]], rightToLeft: false).Summary);
    }

    [Fact]
    public void FocusOrderPlacesStopsInAScrolledListAlongTheJoinedListAndOthersAboveOrBelowIt()
    {
        AndroidNodeBounds list = new(0, 100, 300, 500);
        AndroidFocusCapture Capture(string label, int top, bool forward, bool inList, bool scrolled, int? view) =>
            new(AndroidInvestigationPasses.Swipe, label, new(0, top, 300, top + 40), forward, false, null, inList, list, scrolled, view);
        // A left swipe reached the heading first; then right: two items, an item read after a scroll of 400 that is now
        // at the top of the list, and a bar below the list.
        AndroidFocusCapture[] captures =
        [
            Capture("Fixture heading", 20, false, false, false, null), Capture("Fixture item 1", 120, true, true, false, null),
            Capture("Fixture item 2", 420, true, true, false, null), Capture("Fixture item 3", 120, true, true, true, 0),
            Capture("Fixture bar", 520, true, false, true, 0)
        ];

        var result = AndroidFocusOrder.FromCaptures("Swipe", captures, [(0, 400)], AndroidScrollAxis.Vertical, rightToLeft: false);

        Assert.Equal(["Fixture heading", "Fixture item 1", "Fixture item 2", "Fixture item 3", "Fixture bar"], result.Order.Select(stop => stop.Label));
        Assert.Equal(520, result.Order[3].Frame!.Top);
        Assert.Equal([0, 1, 1, 1, 2], result.Order.Select(stop => stop.Region));
        Assert.Empty(result.Departures);

        var unknown = AndroidFocusOrder.FromCaptures("Swipe", captures, [null], AndroidScrollAxis.Vertical, rightToLeft: false);
        Assert.Equal("read after the list had scrolled to a place the recorder could not work out", Assert.Single(unknown.NotCompared).NotCompared);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SwipePassMeasuresItsOrderAgainstTheScreensLayout(bool departs)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        AndroidTreeNode Stop(int index, string label, AndroidNodeBounds box) => Node(index, box) with
        {
            Text = label, Clickable = true, Focusable = true
        };
        var heading = Node(1, new(20, 100, 280, 140)) with { Text = "Fixture heading" };
        var first = Stop(2, "Fixture item 1", new(20, 150, 280, 190));
        var second = Stop(3, "Fixture item 2", new(20, 200, 280, 240));
        // TalkBack goes to sort before filter; laid out with filter first, sort is out of the visual order.
        var sort = Stop(4, "Fixture sort", departs ? new(160, 300, 280, 340) : new(20, 300, 140, 340));
        var filter = Stop(5, "Fixture filter", departs ? new(20, 300, 140, 340) : new(160, 300, 280, 340));
        AndroidTreeNode[] nodes = [root, heading, first, second, sort, filter];
        var left = new Dictionary<AndroidTreeNode, AndroidTreeNode> { [filter] = sort, [sort] = second, [second] = first, [first] = heading };
        var right = new Dictionary<AndroidTreeNode, AndroidTreeNode> { [heading] = first, [first] = second, [second] = sort, [sort] = filter };
        int tree = 2;
        long started = Started;
        AndroidTreeNode? focused = null;
        rig.Publish(tree, nodes: nodes);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start,
            [Proposal(first.Text!, first.Bounds), Proposal(second.Text!, second.Bounds), Proposal(sort.Text!, sort.Bounds),
                Proposal(filter.Text!, filter.Bounds)],
            new("Fixture tree", [Match(first), Match(second), Match(sort), Match(filter)]));
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, point, input, _) =>
        {
            started += 2_000_000_000;
            if (input == AndroidInvestigationInput.Explore)
            {
                var under = nodes.Skip(1).FirstOrDefault(node => point.X >= node.Bounds.Left && point.X < node.Bounds.Right &&
                    point.Y >= node.Bounds.Top && point.Y < node.Bounds.Bottom);
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                if (under is not null)
                {
                    Focus(under);
                }
                rig.Event(AndroidInteractionExploration.ExploreEnd, null, started);
            }
            return Task.FromResult(new CompanionNavigationReply(1, input == AndroidInvestigationInput.Tab ? "ready" : "dispatched", started));
        }, () => modes, _ =>
        {
            rig.Publish(++tree, nodes: nodes, layer: modes.Changes[^1] == "on" ? 2 : 0);
            rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, started, windowChanges: 0x90);
            return Task.CompletedTask;
        }, (toRight, _, _) =>
        {
            started += 2_000_000_000;
            if (focused is { } from && (toRight ? right : left).TryGetValue(from, out var next))
            {
                Focus(next);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        var swipe = Assert.Single(report.FocusOrders, order => order.Method == "Swipe");
        Assert.Equal(["Fixture heading", "Fixture item 1", "Fixture item 2", "Fixture sort", "Fixture filter"],
            swipe.Order.Select(stop => stop.Label.Split(" (")[0]));
        Assert.Equal(5, swipe.Compared);
        if (departs)
        {
            var departure = Assert.Single(swipe.Departures);
            Assert.Contains("Swipe stop", departure.Words);
            Assert.Contains("1 stop is out of the visual order", swipe.Summary);
            // The screen as testing began is kept for the model's question, with each stop where it lay then.
            Assert.NotNull(swipe.Picture);
            Assert.All(swipe.Order, stop => Assert.Equal(stop.Frame, stop.Shown));
        }
        else
        {
            Assert.Empty(swipe.Departures);
            Assert.Null(swipe.Picture);
        }

        void Focus(AndroidTreeNode target)
        {
            focused = target;
            rig.Event(AndroidTalkBackSignals.Focus, target, started);
            rig.Publish(++tree, nodes: nodes.Select(node => node with { AccessibilityFocused = node.Bounds == target.Bounds }).ToArray(),
                at: started + 70_000_000, accessibilityFocused: true, layer: 2);
        }
    }
}
