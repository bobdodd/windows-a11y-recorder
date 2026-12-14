using System.Diagnostics;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A screen with hundreds of nodes that share one identity, as the markers of a map do, all in one item of a scrolling
/// container. Telling the swipe pass's stops apart compares each node with the others that share its identity, and a
/// stop's key was worked out again for every comparison: on a recorded screen of this kind one pass would have taken
/// about 44 minutes, and Stop was not heeded while it ran. Each stop key is now worked out once per tree read.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>
    /// The swipe pass on the screen of alike nodes ends, with the same result as on the screen without them: the right
    /// swipes do not return to the start, so the recorder puts the focus back by touch, which tells every node on screen
    /// apart. A generous wait stands in for the tester's Stop, so a slow pass fails here rather than holding the run.
    /// With <c>swipe</c>, the tester presses Stop during the pass; with <c>soon</c>, a little after the start, whatever the
    /// recorder is doing then, telling the stops apart among it: either way the stop is heeded and the report made.
    /// </summary>
    [Theory]
    [InlineData("none")]
    [InlineData("swipe")]
    [InlineData("soon")]
    public async Task ASwipePassOnAScreenOfHundredsOfAlikeNodesInOneItemEnds(string stopping)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        stop.CancelAfter(stopping == "soon" ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(60));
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
        // A scrolling container below the stops holding one item, and in it, a few layers down as in a map's view, 600
        // nodes with the same description, each in its own small box, as a map's markers are.
        var area = Node(6, new(0, 355, 300, 500)) with { Scrollable = true };
        var item = Node(7, new(0, 360, 300, 500)) with { Parent = 6 };
        // Layers of the map's view, one of them taking taps, so the item is told apart from the nodes in it.
        var layers = Enumerable.Range(8, 5).Select(index => Node(index, new(0, 360, 300, 500)) with
        {
            Parent = index - 1, Clickable = index == 10, Focusable = index == 10,
            ContentDescription = index == 12 ? "Fixture map" : null
        }).ToArray();
        var alike = Enumerable.Range(0, 600).Select(each => Node(13 + each,
            new(each % 40 * 7, 362 + each / 40 * 9, each % 40 * 7 + 6, 362 + each / 40 * 9 + 6)) with
        {
            Parent = 12, ContentDescription = "Fixture pin", Clickable = true, Focusable = true
        }).ToArray();
        AndroidTreeNode[] nodes = [root, heading, first, second, sort, filter, area, item, .. layers, .. alike];
        var left = new Dictionary<AndroidTreeNode, AndroidTreeNode>
        {
            [filter] = sort, [sort] = second, [second] = first, [first] = heading
        };
        // Going right, from the last item back to the heading: the right swipes do not return to the starting focus.
        var right = new Dictionary<AndroidTreeNode, AndroidTreeNode>
        {
            [heading] = first, [first] = second, [second] = heading, [sort] = filter
        };
        int tree = 2;
        long started = Started;
        rig.Publish(tree, nodes: nodes);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start,
            [Proposal(first.Text!, first.Bounds), Proposal(second.Text!, second.Bounds), Proposal(sort.Text!, sort.Bounds),
                Proposal(filter.Text!, filter.Bounds)],
            new("Fixture tree", [Match(first), Match(second), Match(sort), Match(filter)]));
        var modes = new ModeRig();
        var directions = new List<bool>();
        AndroidTreeNode? focused = null;
        service.ConfigureInvestigation((_, point, input, _) =>
        {
            started += 2_000_000_000;
            if (input == AndroidInvestigationInput.Explore)
            {
                var under = nodes.Skip(1).Take(5).FirstOrDefault(node => point.X >= node.Bounds.Left && point.X < node.Bounds.Right &&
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
            directions.Add(toRight);
            if (focused is { } from && (toRight ? right : left).TryGetValue(from, out var next))
            {
                Focus(next);
            }
            // The tester presses Stop as the right swipes come back round to the heading, before the focus is put back.
            if (stopping == "swipe" && toRight && directions.Count(each => each) == 3)
            {
                stop.Cancel();
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });
        var timer = Stopwatch.StartNew();

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, stop.Token);

        timer.Stop();
        var filterRow = report.Findings.Single(finding => finding.Item.Label == filter.Text);
        if (stopping == "swipe" || stopping == "soon" && report.Status.StartsWith("Investigation stopped manually", StringComparison.Ordinal))
        {
            // Stop is heeded, and the report of what was tested until then is still made.
            Assert.StartsWith("Investigation stopped manually", report.Status);
            Assert.Equal(4, report.Findings.Count);
            Assert.True(timer.Elapsed < TimeSpan.FromSeconds(30), $"Stopping took {timer.Elapsed}.");
            return;
        }
        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Equal([true, false, false, false, false, false, true, true, true, true], directions);
        Assert.Equal(AndroidReachOutcome.Reached, filterRow.SwipeOutcome);
        Assert.Contains("put TalkBack's focus on Fixture sort", report.Swipe);
        Assert.Contains("the first stop the left swipes reached, and a swipe right from there moved it to Fixture filter", report.Swipe);

        void Focus(AndroidTreeNode target)
        {
            focused = target;
            rig.Event(AndroidTalkBackSignals.Focus, target, started);
            rig.Publish(++tree, nodes: nodes.Select(node => node with { AccessibilityFocused = node.Bounds == target.Bounds }).ToArray(),
                at: started + 70_000_000, accessibilityFocused: true, layer: 2);
        }
    }

    /// <summary>
    /// Stopping a recording waits for a stopped exploration to end, but not for ever: one held up past the grace is left
    /// to end by itself, and a fault it ends with later is observed rather than left unobserved.
    /// </summary>
    [Fact]
    public async Task StoppingARecordingWaitsForAStoppedExplorationOnlyForTheGrace()
    {
        var ended = Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(await AndroidExplorationEnd.EndedWithinAsync(ended, TimeSpan.FromSeconds(30)));

        var timer = Stopwatch.StartNew();
        var unobserved = 0;
        EventHandler<UnobservedTaskExceptionEventArgs> count = (_, _) => Interlocked.Increment(ref unobserved);
        TaskScheduler.UnobservedTaskException += count;
        try
        {
            Assert.False(await HeldThenFaultedAsync());
            Assert.True(timer.Elapsed < TimeSpan.FromSeconds(10), $"The wait took {timer.Elapsed}.");
            for (var round = 0; round < 3; round++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
            Assert.Equal(0, unobserved);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= count;
        }

        // A fault within the grace is thrown to the caller as before.
        var faulted = Task.FromException(new InvalidOperationException("Fixture fault"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => AndroidExplorationEnd.EndedWithinAsync(faulted, TimeSpan.FromSeconds(30)));
    }

    // An exploration held past the grace that then ends with a fault, with nothing else keeping hold of it.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<bool> HeldThenFaultedAsync()
    {
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // A wait that never ends fails here rather than holding the tests.
        var ended = await AndroidExplorationEnd.EndedWithinAsync(held.Task, TimeSpan.FromMilliseconds(200)).WaitAsync(TimeSpan.FromSeconds(10));
        held.SetException(new InvalidOperationException("Fixture fault after the grace"));
        await Task.Delay(50);
        return ended;
    }
}
