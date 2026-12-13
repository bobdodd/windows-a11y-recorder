using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A fresh tree read before a point is skipped. Android can give one read, just after another for the same change, that
/// places the app's content far below the screen and marks it not visible while the picture has not moved. A skipped
/// point sends no input, so that read stays the latest; the recorder asks for the app to be read again before skipping.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Theory]
    [InlineData("recovers")]
    [InlineData("stays")]
    [InlineData("cannot-ask")]
    [InlineData("tap")]
    [InlineData("no-read")]
    public async Task APointJudgedOnABadTreeReadIsJudgedAgainOnAFreshReadBeforeItIsSkipped(string kind)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var title = Node(1, new(20, 100, 280, 140)) with { Text = "Fixture screen" };
        AndroidTreeNode Button(int index, string label, AndroidNodeBounds box) => Node(index, box) with
        {
            Text = label, Clickable = true, Focusable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/button_" + index
        };
        var first = Button(2, "First action", new(20, 260, 280, 300));
        var second = Button(3, "Second action", new(20, 330, 280, 370));
        var third = Button(4, "Third action", new(20, 400, 280, 440));
        AndroidTreeNode[] order = [title, first, second, third];
        AndroidTreeNode[] targets = [first, second, third];
        int tree = 2, explored = 0, at = -1, tabbed = 0, requests = 0, tapped = 0;
        ulong frame = 1;
        long started = Started;
        var bad = false;
        rig.Publish(tree, nodes: Nodes());
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var proposals = targets.Select(target => Proposal(target.Text, target.Bounds)).ToArray();
        var matching = new AndroidProposalTreeReport("Fixture tree", targets.Select(Match).ToArray());
        var plan = AndroidProposalInputPlan.Build(start, proposals, matching);
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabbed < order.Length)
                {
                    Focus(order[tabbed], AndroidInteractionExploration.InputFocus, false);
                }
            }
        };
        service.ConfigureInvestigation((_, _, input, _) =>
        {
            started += 2_000_000_000;
            if (input == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                var target = targets[explored++ % targets.Length];
                at = Array.IndexOf(order, target);
                Focus(target, AndroidTalkBackSignals.Focus, true);
                rig.Event(AndroidInteractionExploration.ExploreEnd, null, started);
                if (explored == 1 && kind != "tap")
                {
                    // Just after the read for the first point's focus, one more read for the same change has every node of
                    // the window but its root below the screen and not visible; the picture does not move.
                    bad = true;
                    rig.Publish(++tree, nodes: Nodes(target.Index, true), at: started + 80_000_000, accessibilityFocused: true, layer: 2);
                    bad = kind is "stays" or "no-read";
                }
            }
            if (input == AndroidInvestigationInput.Tap && ++tapped == 1 && kind == "tap")
            {
                // The same bad read, just after the read that followed the first tap.
                rig.Publish(++tree, nodes: Nodes(), at: started + 60_000_000);
                bad = true;
                rig.Publish(++tree, nodes: Nodes(), at: started + 80_000_000);
                bad = false;
            }
            return Task.FromResult(new CompanionNavigationReply(1, input == AndroidInvestigationInput.Tab ? "ready" : "dispatched", started));
        }, () => modes, _ =>
        {
            rig.Publish(++tree, nodes: Nodes(), layer: modes.Changes[^1] == "on" ? 2 : 0);
            rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, started, windowChanges: 0x90);
            return Task.CompletedTask;
        }, (right, _, _) =>
        {
            started += 2_000_000_000;
            var to = at + (right ? 1 : -1);
            if (to >= 0 && to < order.Length)
            {
                Focus(order[at = to], AndroidTalkBackSignals.Focus, true);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });
        if (kind != "cannot-ask")
        {
            // The companion reads every window again when asked, and a picture is shown after the read.
            service.ConfigureTreeRequests(_ =>
            {
                requests++;
                started += 100_000_000;
                if (kind == "no-read")
                {
                    // The companion was asked, but no new read came: only a later picture.
                    rig.Preview.Publish(1, ++frame, 300, 500, Paint(), started + 20_000_000);
                    return Task.CompletedTask;
                }
                rig.Publish(++tree, nodes: Nodes(at >= 0 ? order[at].Index : null, true), at: started, accessibilityFocused: true,
                    layer: modes.Changes.Count > 0 && modes.Changes[^1] == "on" ? 2 : 0);
                rig.Preview.Publish(1, ++frame, 300, 500, Paint(), started + 20_000_000);
                return Task.CompletedTask;
            });
        }

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var status = report.TalkBack + " | " + string.Join(" | ", report.Findings.SelectMany(finding => finding.ExploreByTouch));
        Assert.True(explored >= 1, status);
        var later = report.Findings.Where(finding => finding.Item.Label != first.Text).ToArray();
        switch (kind)
        {
            case "recovers":
                // One fresh read is asked for, before the second point would be skipped; the third is judged on it.
                Assert.True(requests == 1, $"{requests} requests | {status}");
                Assert.All(report.Findings, finding => Assert.True(finding.ExploreOutcome == AndroidReachOutcome.Reached, status));
                var noted = Assert.Single(later, finding => finding.ExploreByTouch.Any(line => line.StartsWith("The tree read in use (tree ",
                    StringComparison.Ordinal)));
                Assert.Equal(second.Text, noted.Item.Label);
                Assert.Contains(noted.ExploreByTouch, line => line.Contains("did agree, so the point was judged on it (observation from the trees).",
                    StringComparison.Ordinal));
                break;
            case "stays":
                // The fresh read disagrees too: the point is skipped, said so, and the fresh read is not rechecked again.
                Assert.True(requests >= 1, $"{requests} requests | {status}");
                Assert.DoesNotContain(later[1].ExploreByTouch, line => line.Contains("read the app again", StringComparison.Ordinal));
                Assert.All(later, finding => Assert.True(finding.ExploreOutcome == AndroidReachOutcome.Skipped, status));
                Assert.Contains(later[0].ExploreByTouch, line => line.Contains("did not agree with the start at this point either",
                    StringComparison.Ordinal));
                Assert.Contains(later[0].ExploreByTouch, line => line == $"Skipped: {InvestigationViewportNotReverified}.");
                break;
            case "tap":
                Assert.True(tapped == 3, $"{tapped} taps | {report.DirectTouch} | " +
                    string.Join(" | ", report.Findings.SelectMany(finding => finding.DirectTouch)));
                Assert.Contains(later[0].DirectTouch, line => line.StartsWith("The tree read in use (tree ", StringComparison.Ordinal) &&
                    line.Contains("did agree, so the point was judged on it", StringComparison.Ordinal));
                break;
            default:
                // With no way to ask for a read, or no new read after asking, the points are skipped as before.
                Assert.All(later, finding => Assert.True(finding.ExploreOutcome == AndroidReachOutcome.Skipped, status));
                Assert.DoesNotContain(later.SelectMany(finding => finding.ExploreByTouch), line => line.Contains("read the app again",
                    StringComparison.Ordinal));
                break;
        }

        AndroidTreeNode[] Nodes(int? focusedIndex = null, bool accessibility = false) => new[] { root }.Concat(order)
            .Select(node => (bad && node != root ?
                    node with { VisibleToUser = false, Bounds = node.Bounds with { Top = node.Bounds.Top + 500, Bottom = node.Bounds.Bottom + 500 } } :
                    node) with
            {
                Parent = node == root ? null : 0,
                AccessibilityFocused = accessibility && node.Index == focusedIndex,
                Focused = !accessibility && node.Index == focusedIndex
            }).ToArray();
        void Focus(AndroidTreeNode target, string eventName, bool accessibility)
        {
            rig.Event(eventName, target, started);
            rig.Publish(++tree, nodes: Nodes(target.Index, accessibility), at: started + 70_000_000,
                accessibilityFocused: accessibility, layer: accessibility ? 2 : 0);
        }
    }

    private const string InvestigationViewportNotReverified = "the starting Android match could not be uniquely reverified at this point";
}
