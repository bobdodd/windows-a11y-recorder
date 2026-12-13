using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A swipe right from the first left stop. TalkBack's order going right need not be its order going left reversed: from
/// a list's last item it can go to a heading bar drawn over the list, and from there round the list again, so the right
/// swipes come back to where the left swipes ended without reaching the starting focus. The recorder then puts the focus
/// by touch on the first stop the left swipes reached and swipes right once from there.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Theory]
    [InlineData("reaches")]
    [InlineData("elsewhere")]
    [InlineData("no-move")]
    [InlineData("touch-misses")]
    [InlineData("returns")]
    [InlineData("past-start")]
    public async Task RightSwipesThatDoNotReturnToTheStartAreFollowedByOneSwipeRightFromTheFirstLeftStop(string kind)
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
        var sort = Stop(4, "Fixture sort", new(20, 300, 140, 340));
        var filter = Stop(5, "Fixture filter", new(160, 300, 280, 340));
        var footer = Node(6, new(20, 400, 280, 440)) with { Text = "Fixture footer" };
        AndroidTreeNode[] nodes = [root, heading, first, second, sort, filter, footer];
        // TalkBack's order, as seen on the phone: going left, filter, sort, the items from the last, the heading; going
        // right, the heading, the items, and from the last item back to the heading, unless the order is consistent.
        var left = new Dictionary<AndroidTreeNode, AndroidTreeNode>
        {
            [filter] = sort, [sort] = second, [second] = first, [first] = heading
        };
        var right = kind == "returns" ?
            new Dictionary<AndroidTreeNode, AndroidTreeNode> { [heading] = first, [first] = second, [second] = sort, [sort] = filter } :
            new Dictionary<AndroidTreeNode, AndroidTreeNode> { [heading] = first, [first] = second, [second] = heading };
        if (kind == "reaches" || kind == "touch-misses")
        {
            right[sort] = filter;
        }
        else if (kind == "past-start")
        {
            // The first right swipe moves on to a footer, and going left from there TalkBack skips filter: the first left
            // stop is sort, not the footer the right swipes reached first.
            right[filter] = footer;
            right[sort] = filter;
            left[footer] = sort;
        }
        else if (kind == "elsewhere")
        {
            right[sort] = heading;
        }
        int tree = 2;
        long started = Started;
        AndroidTreeNode? focused = null;
        var sortTouches = 0;
        rig.Publish(tree, nodes: nodes);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start,
            [Proposal(first.Text!, first.Bounds), Proposal(second.Text!, second.Bounds), Proposal(sort.Text!, sort.Bounds),
                Proposal(filter.Text!, filter.Bounds)],
            new("Fixture tree", [Match(first), Match(second), Match(sort), Match(filter)]));
        var modes = new ModeRig();
        var directions = new List<bool>();
        service.ConfigureInvestigation((_, point, input, _) =>
        {
            started += 2_000_000_000;
            if (input == AndroidInvestigationInput.Explore)
            {
                // Explore by Touch focuses the stop under the finger; the last point tested, filter, keeps the focus.
                var under = nodes.Skip(1).FirstOrDefault(node => point.X >= node.Bounds.Left && point.X < node.Bounds.Right &&
                    point.Y >= node.Bounds.Top && point.Y < node.Bounds.Bottom);
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                sortTouches += under == sort && directions.Count > 0 ? 1 : 0;
                if (under is not null && !(kind == "touch-misses" && under == sort && directions.Count > 0))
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
            directions.Add(toRight);
            if (focused is { } from && (toRight ? right : left).TryGetValue(from, out var next))
            {
                Focus(next);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        var filterRow = report.Findings.Single(finding => finding.Item.Label == filter.Text);
        switch (kind)
        {
            case "reaches":
                // Right from filter, no stop; left to the heading and one more; right round to the heading; then the check.
                Assert.Equal([true, false, false, false, false, false, true, true, true, true], directions);
                Assert.Equal(1, sortTouches);
                Assert.Equal(AndroidReachOutcome.Reached, filterRow.SwipeOutcome);
                Assert.Contains(filterRow.Swipe, line => line.StartsWith("Matched Android node reached on the swipe right after the pass " +
                    "from Fixture sort", StringComparison.Ordinal) && line.Contains("The touch that put the focus there is not counted",
                    StringComparison.Ordinal));
                Assert.Contains("and right swipes did not return to it. This is not proof of a traversal boundary. After the pass, " +
                    "Explore by Touch at (", report.Swipe);
                Assert.Contains("put TalkBack's focus on Fixture sort", report.Swipe);
                Assert.Contains("the first stop the left swipes reached, and a swipe right from there moved it to Fixture filter", report.Swipe);
                Assert.Contains("so a swipe reached it", report.Swipe);
                break;
            case "elsewhere":
                Assert.Equal(1, sortTouches);
                Assert.NotEqual(AndroidReachOutcome.Reached, filterRow.SwipeOutcome);
                Assert.Contains("and a swipe right from there moved it to Fixture heading", report.Swipe);
                Assert.Contains("not to the starting focus", report.Swipe);
                break;
            case "past-start":
                Assert.Equal(1, sortTouches);
                Assert.Equal(AndroidReachOutcome.Reached, filterRow.SwipeOutcome);
                Assert.Contains("put TalkBack's focus on Fixture sort (item), the first stop the left swipes reached, and a swipe " +
                    "right from there moved it to Fixture filter (item), the starting focus", report.Swipe);
                break;
            case "no-move":
                Assert.Equal(1, sortTouches);
                Assert.NotEqual(AndroidReachOutcome.Reached, filterRow.SwipeOutcome);
                Assert.Contains("and a swipe right from there moved the focus to no other item", report.Swipe);
                break;
            case "touch-misses":
                Assert.Equal(1, sortTouches);
                Assert.Equal(9, directions.Count);
                Assert.NotEqual(AndroidReachOutcome.Reached, filterRow.SwipeOutcome);
                Assert.Contains("did not verifiably put the focus there, so no swipe was sent", report.Swipe);
                break;
            case "returns":
                // A consistent order brings the right swipes back to filter, so no check is needed.
                Assert.Equal(0, sortTouches);
                Assert.Equal(AndroidReachOutcome.Reached, filterRow.SwipeOutcome);
                Assert.DoesNotContain("After the pass", report.Swipe);
                Assert.Contains("so right swipes returned to it.", report.Swipe);
                break;
        }
        // The pass's total counts every swipe sent, the swipe right after the pass among them.
        Assert.StartsWith($"{directions.Count} swipes completed;", report.Swipe);

        void Focus(AndroidTreeNode target)
        {
            focused = target;
            rig.Event(AndroidTalkBackSignals.Focus, target, started);
            rig.Publish(++tree, nodes: nodes.Select(node => node with { AccessibilityFocused = node.Bounds == target.Bounds }).ToArray(),
                at: started + 70_000_000, accessibilityFocused: true, layer: 2);
        }
    }
}
