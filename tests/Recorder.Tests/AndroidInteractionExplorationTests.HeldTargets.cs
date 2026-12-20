using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Rows that TalkBack and Tab focus as one item each, holding the text and the icon the model's proposals are matched to.
/// A stop on a row reaches what it holds with no stop of its own; a control inside the row that can be focused or tapped
/// on its own is a stop of its own, so the row's stop does not reach it.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public async Task AStopOnARowReachesTheTargetsItHoldsWithNoStopOfTheirOwn()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        AndroidTreeNode Row(int index, AndroidNodeBounds box) => Node(index, box) with { Parent = 0, Clickable = true, Focusable = true };
        var first = Row(1, new(20, 100, 280, 140));
        var firstText = Node(2, new(30, 105, 200, 135)) with { Parent = 1, Text = "Fixture account" };
        var second = Row(3, new(20, 150, 280, 190));
        var closeIcon = Node(4, new(240, 155, 270, 185)) with { Parent = 3, ClassName = "android.widget.Button" };
        var secondText = Node(5, new(30, 155, 200, 185)) with { Parent = 3, Text = "Close" };
        var third = Row(6, new(20, 200, 280, 240));
        var thirdText = Node(7, new(30, 205, 200, 235)) with { Parent = 6, Text = "Fixture partner" };
        var login = Node(8, new(210, 205, 270, 235)) with { Parent = 6, Text = "Login", Clickable = true, Focusable = true };
        AndroidTreeNode[] nodes = [root, first, firstText, second, closeIcon, secondText, third, thirdText, login];
        AndroidTreeNode[] order = [first, second, third, login];
        int tree = 2;
        long started = Started;
        AndroidTreeNode? focused = null;
        AndroidTreeNode? inputFocused = null;
        rig.Publish(tree, nodes: nodes);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        static AndroidProposalTreeMatch Inner(AndroidTreeNode node) =>
            new(AndroidProposalTreeMatchKind.Matched, [new(new(node.Text ?? "", "Activate", [node.Bounds], node.Enabled, node.Index), node.Bounds)]);
        var plan = AndroidProposalInputPlan.Build(start,
            [Proposal("Fixture account", firstText.Bounds), Proposal("Close X", closeIcon.Bounds), Proposal("Login", login.Bounds)],
            new("Fixture tree", [Inner(firstText), Inner(closeIcon), Inner(login)]));
        ModeRig? modes = null;
        modes = new ModeRig
        {
            OnTab = () =>
            {
                var next = inputFocused is null ? order[0] : order.SkipWhile(node => node != inputFocused).Skip(1).FirstOrDefault();
                if (next is not null)
                {
                    inputFocused = next;
                    rig.Event(AndroidInteractionExploration.InputFocus, next, started);
                    Publish();
                }
            }
        };
        service.ConfigureInvestigation((_, point, input, _) =>
        {
            started += 2_000_000_000;
            if (input == AndroidInvestigationInput.Explore)
            {
                // Explore by Touch focuses the innermost item under the finger that is a stop: a row, or the login button.
                var under = order.LastOrDefault(node => point.X >= node.Bounds.Left && point.X < node.Bounds.Right &&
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
            var at = focused is null ? -1 : Array.IndexOf(order, focused);
            var next = at + (toRight ? 1 : -1);
            if (next >= 0 && next < order.Length)
            {
                Focus(order[next]);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        var account = report.Findings.Single(finding => finding.Item.Label == "Fixture account");
        var close = report.Findings.Single(finding => finding.Item.NodeIndex == closeIcon.Index);
        var loginRow = report.Findings.Single(finding => finding.Item.Label == "Login");
        // The rows' stops reach the text and the icon they hold, by swipe, by Tab and by Explore by Touch, and say how.
        foreach (var held in new[] { account, close })
        {
            Assert.Equal(AndroidReachOutcome.Reached, held.SwipeOutcome);
            Assert.Equal(AndroidReachOutcome.Reached, held.TabOutcome);
            Assert.Equal(AndroidReachOutcome.Reached, held.ExploreOutcome);
            Assert.Contains(held.Swipe, line => line.StartsWith("Matched Android node reached on swipe ", StringComparison.Ordinal) &&
                line.Contains("which holds the matched node, and the matched node can be neither focused nor tapped on its own, so it " +
                    "is reached with the item that holds it (measurement from the tree).", StringComparison.Ordinal));
            Assert.Contains(held.Tab, line => line.StartsWith("Matched Android node reached on Tab ", StringComparison.Ordinal) &&
                line.Contains("which holds the matched node", StringComparison.Ordinal));
        }
        // The login button is a stop of its own: reached on its own stop, not on its row's, and with no note of a holder.
        Assert.Equal(AndroidReachOutcome.Reached, loginRow.SwipeOutcome);
        Assert.Single(loginRow.Swipe, line => line.StartsWith("Matched Android node reached on swipe ", StringComparison.Ordinal));
        Assert.DoesNotContain(loginRow.Swipe, line => line.Contains("which holds the matched node", StringComparison.Ordinal));

        void Focus(AndroidTreeNode target)
        {
            focused = target;
            rig.Event(AndroidTalkBackSignals.Focus, target, started);
            Publish();
        }

        void Publish() => rig.Publish(++tree, nodes: nodes.Select(node => node with
        {
            AccessibilityFocused = node.Index == focused?.Index,
            Focused = node.Index == inputFocused?.Index
        }).ToArray(), at: started + 70_000_000, accessibilityFocused: focused is not null, layer: modes is { Changes.Count: > 0 } &&
            modes.Changes[^1] == "off" ? 0 : 2);
    }
}
