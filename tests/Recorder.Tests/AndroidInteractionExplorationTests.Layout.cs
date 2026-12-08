using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3 of docs/architecture/android-screen-understanding-plan.md: a container whose scroll actions move a panel rather
// than scroll it. The tree cannot tell the two apart, since Android clips each node's bounds to what is in view; Android's
// scroll events can, since Android's view system sends one whenever a view scrolls.
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public async Task APanelThatStepsMoveWithoutAScrollEventIsTakenAsAChangeOfLayoutAndDraggedBackToTheScreenAsFirstSeen()
    {
        // Steps go from closed to fully open and back, so only a drag can bring the panel back to half open.
        var panel = new SlidingPanel { Skips = true };

        var (map, current) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.Equal(1, map.LayoutStep);
        Assert.True(map.Restored);
        Assert.False(map.Scrolls);
        Assert.Null(map.Stitch);
        Assert.False(map.NoStart);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Contains("Nearby stops", Texts(current));
        Assert.True(map.Steps[0].Layout);
        Assert.Contains("no scroll event from the container", map.Steps[0].Android);
        Assert.Contains(map.Steps, step => step.Purpose == AndroidScreenMap.RestorePurpose &&
            step.Method.StartsWith("measured slow drag", StringComparison.Ordinal));
        Assert.Contains("Mapping stopped at step 1", map.Summary);
        Assert.Contains("taken as a change of layout", map.Summary);
        Assert.Contains("testing starts from the screen as first seen", map.Summary);
        Assert.DoesNotContain("no start", map.Summary);
        Assert.DoesNotContain("Mapped in", map.Summary);
        Assert.DoesNotContain("\u2014", map.Summary);
    }

    [Fact]
    public async Task APanelTakenAsAChangeOfLayoutIsSteppedBackToTheScreenAsFirstSeenWhenDragsAreNotSent()
    {
        var panel = new SlidingPanel { TouchExploration = true };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.True(map.Restored);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Empty(panel.Drags);
        Assert.Contains(map.Steps, step => step.Purpose == AndroidScreenMap.RestorePurpose && step.Method == "scroll action forward" &&
            step.Moved);
        // While returning, steps are not judged again: the step back is not taken as a second change of layout.
        Assert.Single(map.Steps, step => step.Layout);
        // The drag that was not sent is not counted as input sent.
        Assert.Contains("sent 1 input back to the screen as first seen", map.Summary);
    }

    [Fact]
    public async Task APanelThatCannotBeBroughtBackToTheScreenAsFirstSeenIsReportedSo()
    {
        var panel = new SlidingPanel { Skips = true, TouchExploration = true };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.False(map.Restored);
        Assert.NotEqual(SlidingPanel.Half, panel.Top);
        Assert.Contains("brought back a layout seen already", map.RestoreEnded);
        Assert.Contains("did not reach it", map.Summary);
        Assert.Contains("which is not the screen as first seen", map.Summary);
        // The return ends once it brings nothing new: it does not step the panel back and forth for ever.
        Assert.InRange(map.Steps.Count(step => step.Purpose == AndroidScreenMap.RestorePurpose), 2, 6);
    }

    [Fact]
    public async Task AContainerThatSendsScrollEventsWhenSteppedIsNotTakenAsAChangeOfLayout()
    {
        var panel = new SlidingPanel { ScrollEvents = true };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.NotEqual(AndroidMapEnd.LayoutChanged, map.End);
        Assert.Null(map.LayoutStep);
        Assert.DoesNotContain(map.Steps, step => step.Layout);
    }

    [Fact]
    public async Task AContainerStepWithNoEventsAtAllIsNotTakenAsAChangeOfLayout()
    {
        // With no events at all, as when the event feed is not running, the events say nothing either way.
        var panel = new SlidingPanel { Events = false };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Null(map.LayoutStep);
        Assert.DoesNotContain(map.Steps, step => step.Layout);
    }

    [Fact]
    public async Task AContainerStepWithNoEventBeforeItIsNotJudgedButTheNextIs()
    {
        // Events missed during the step could not be told from their indices without an event before it.
        var panel = new SlidingPanel { EventsBefore = false };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.False(map.Steps[0].Layout);
        // The events of the first step came before the next one, which is judged.
        Assert.Equal(2, map.LayoutStep);
        // A screen whose layout changed is not stitched, though a step before had scrolled.
        Assert.Null(map.Stitch);
    }

    [Fact]
    public async Task AContainerStepAfterMissedEventsIsNotTakenAsAChangeOfLayout()
    {
        // Events were missed during the step, so a scroll event may have been among them.
        var panel = new SlidingPanel { Gaps = true };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Null(map.LayoutStep);
    }

    /// <summary>
    /// A panel over a map that its scroll actions slide between closed, half open and fully open, sending Android's
    /// content change events but, unless asked, no scroll event, as a panel moved by its layout rather than scrolled is.
    /// First seen half open. Its items are clipped to the part of it in view, as Android clips node bounds.
    /// </summary>
    private sealed class SlidingPanel
    {
        internal const int Closed = 400;
        internal const int Half = 250;
        internal const int Full = 60;
        private const int Bottom = 440;
        internal readonly Rig Rig = new();
        internal readonly List<(AndroidInteractionPoint From, AndroidInteractionPoint To)> Drags = [];
        private long _tree = 2;
        private ulong _frame = 1;

        /// <summary>Where the panel's top edge is.</summary>
        internal int Top { get; private set; } = Half;

        /// <summary>When true, a step forward from closed opens the panel fully, and a step back from fully open closes it.</summary>
        internal bool Skips { get; init; }

        /// <summary>When true, a drag is not sent, as while TalkBack's touch exploration is on.</summary>
        internal bool TouchExploration { get; init; }

        /// <summary>When true, each move also sends Android's scroll event from the panel, as a view that scrolls does.</summary>
        internal bool ScrollEvents { get; init; }

        /// <summary>When false, no events are sent at all.</summary>
        internal bool Events { get; init; } = true;

        /// <summary>When false, no event is sent before mapping begins.</summary>
        internal bool EventsBefore { get; init; } = true;

        /// <summary>When true, events are missed during each move: their indices skip.</summary>
        internal bool Gaps { get; init; }

        internal Task<(AndroidScreenMap? Map, AndroidInteractionSnapshot Current)> MapAsync(CancellationToken token)
        {
            Show();
            if (Events && EventsBefore)
            {
                // Android's events arrive before mapping, as they do while an app is in use.
                Rig.Event(AndroidTalkBackSignals.ContentChanged, PanelNode(), contentChanges: 1);
            }
            var service = Rig.Service(() => throw new InvalidOperationException("No tap is sent while mapping."));
            service.ConfigureQuietWatch(TimeSpan.Zero, _ => Task.CompletedTask);
            service.ConfigureInvestigation((_, _, _, _) => throw new InvalidOperationException("No input is sent while mapping."),
                () => new ModeRig(), _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
            service.ConfigureScrolling(Scroll, Drag);
            return service.MapAsync(service.Capture()!, null, "the screen", null, token);
        }

        private Task<CompanionNavigationReply> Scroll(AndroidTalkBackScope scope, AndroidScrollTarget target, AndroidScrollAction action,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var to = action == AndroidScrollAction.Forward
                ? Top == Closed ? Skips ? Full : Half : Top == Half ? Full : Top
                : Top == Full ? Skips ? Closed : Half : Top == Half ? Closed : Top;
            if (to == Top)
            {
                return Reply("refused");
            }
            MoveTo(to);
            return Reply("accepted");
        }

        private Task<CompanionNavigationReply> Drag(AndroidTalkBackScope scope, AndroidInteractionPoint from, AndroidInteractionPoint to,
            TimeSpan length, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (TouchExploration)
            {
                return Reply("direct-touch-unavailable");
            }
            Drags.Add((from, to));
            MoveTo(Math.Clamp(Top + to.Y - from.Y, Full, Closed));
            return Reply("dispatched");
        }

        private void MoveTo(int top)
        {
            var moved = top != Top;
            Top = top;
            Show();
            if (!moved || !Events)
            {
                return;
            }
            if (Gaps)
            {
                // The phone app's event feed lost events during the move.
                Rig.Skip(5);
            }
            for (var change = 0; change < 3; change++)
            {
                Rig.Event(AndroidTalkBackSignals.ContentChanged, PanelNode(), contentChanges: 1);
            }
            if (ScrollEvents)
            {
                Rig.Event(AndroidTalkBackSignals.Scrolled, PanelNode());
            }
        }

        private AndroidTreeNode PanelNode() => Node(3, new(0, Top, 300, Bottom)) with
        {
            Parent = 0, ClassName = "android.widget.FrameLayout", ViewId = "org.example:id/panel", Scrollable = true,
            // As a panel that slides does, it offers to move only the ways it still can.
            Actions = [.. Top > Full ? [new AndroidNodeAction(AndroidScrollContainers.ScrollForwardId, null)] : Array.Empty<AndroidNodeAction>(),
                .. Top < Closed ? [new AndroidNodeAction(AndroidScrollContainers.ScrollBackwardId, null)] : Array.Empty<AndroidNodeAction>()]
        };

        private static Task<CompanionNavigationReply> Reply(string status) =>
            Task.FromResult(new CompanionNavigationReply(1, status, Started));

        private void Show()
        {
            var nodes = new List<AndroidTreeNode>
            {
                Node(0, Viewport),
                Node(1, new(0, 0, 300, 60)) with { Parent = 0, Text = "Trips", Heading = true },
                Node(2, new(0, 60, 300, Bottom)) with { Parent = 0, ContentDescription = "Map", ClassName = "android.view.View" },
                PanelNode(),
                Node(4, new(0, Top, 300, Math.Min(Bottom, Top + 40))) with { Parent = 3, Text = "Nearby stops", Heading = true },
            };
            var picture = Paint(new(0, 60, 300, Bottom), 200, 220, 200);
            Colour(picture, new(0, Top, 300, Bottom), 250, 250, 250);
            Colour(picture, new(0, Top, 300, Math.Min(Bottom, Top + 4)), 0, 0, 0);
            for (var row = 0; Top + 40 + row * 50 < Bottom; row++)
            {
                var top = Top + 40 + row * 50;
                var box = new AndroidNodeBounds(0, top, 300, Math.Min(Bottom, top + 50));
                nodes.Add(Node(nodes.Count, box) with { Parent = 3, Text = $"Stop {row + 1}", Clickable = true });
                var shade = (byte)(40 + row * 37 % 200);
                Colour(picture, box, shade, (byte)(255 - shade), 128);
                Colour(picture, new(0, top, 300, Math.Min(Bottom, top + 2)), 0, 0, 0);
            }
            Rig.Publish(++_tree, nodes: nodes);
            Rig.Preview.Publish(1, ++_frame, 300, 500, picture, Started - 40_000_000);
        }
    }
}
