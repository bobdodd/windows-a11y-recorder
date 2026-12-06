using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3, step 2 of docs/architecture/android-screen-understanding-plan.md: mapping a screen by scrolling its main
// container to its start, then to its end, then back, before it is tested. Each step is judged by what the trees show.
public sealed partial class AndroidInteractionExplorationTests
{
    private static readonly AndroidNodeBounds ListBox = new(0, 60, 300, 440);

    [Fact]
    public async Task ALongListIsMappedToItsEndAndBackToItsStart()
    {
        var list = new ScrollingList(items: 30);

        var (map, current) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        // 30 items of 50 pixels in a 380 pixel box: offsets 0, 380, 760 and the end at 1120.
        Assert.Equal(4, map.Segments.Count);
        Assert.Equal(0, map.Rewound);
        Assert.False(map.NoStart);
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
        Assert.Contains("Item 1", Texts(current));
        // At the top and at the end, Android refuses the action and the slow drag is tried and does not move.
        Assert.Equal(2, list.Drags.Count);
        Assert.All(map.Steps.Where(step => step.Method.StartsWith("slow drag", StringComparison.Ordinal)),
            step => Assert.Equal(AndroidScrollOutcome.AcceptedNotMoved, step.Outcome));
        Assert.Equal(3, map.Steps.Count(step => step.Purpose == "forward" && step.Moved));
        Assert.Equal(3, map.Steps.Count(step => step.Purpose == "back to the start" && step.Moved));
        Assert.Contains("Mapped in 4 segments", map.Summary);
        Assert.Contains("Mapping input is setup for testing, not test evidence.", map.Summary);
        Assert.Contains(map.Lines(), line => line.Contains("Android refused the action.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AContainerThatAcceptsTheActionButDoesNotMoveIsMappedByTheSlowDrag()
    {
        var list = new ScrollingList(items: 30) { Moves = false };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
        Assert.Contains(map.Steps, step => step.Method == "scroll action forward" && step.Outcome == AndroidScrollOutcome.AcceptedNotMoved);
        Assert.Contains(map.Steps, step => step.Method == "slow drag up" && step.Outcome == AndroidScrollOutcome.Scrolled);
        Assert.Contains(map.Steps, step => step.Method == "slow drag down" && step.Outcome == AndroidScrollOutcome.Scrolled);
        // The drag up moves the content up, and the drag down moves it down.
        Assert.Contains(map.Lines(), line => line.Contains("slow drag up.", StringComparison.Ordinal) &&
            line.Contains("matched items shifted 190 pixels up.", StringComparison.Ordinal));
        Assert.Contains(map.Lines(), line => line.Contains("slow drag down.", StringComparison.Ordinal) &&
            line.Contains("matched items shifted 190 pixels down.", StringComparison.Ordinal));
        Assert.DoesNotContain(map.Lines(), line => line.Contains("-", StringComparison.Ordinal));
        // The drag runs from three quarters to one quarter of the box, beside the button that sits in the middle.
        var (from, to) = list.Drags.First(drag => drag.From.Y > drag.To.Y);
        Assert.Equal((345, 155), (from.Y, to.Y));
        Assert.NotEqual(150, from.X);
    }

    [Fact]
    public async Task AListThatComesRoundEndsWhenAStepBringsNothingNew()
    {
        var list = new ScrollingList(items: 1_000_000, labels: 12) { Offset = 12 * 50 * 1000 };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.NothingNew, map.End);
        Assert.True(map.NoStart);
        Assert.Contains("no start was found", map.Summary);
        Assert.InRange(map.Steps.Count, 3, 20);
        Assert.True(map.BackAtStart);
    }

    [Fact]
    public async Task AScreenFirstSeenPartWayDownIsMappedFromItsStart()
    {
        var list = new ScrollingList(items: 30) { Offset = 760 };

        var (map, current) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.Equal(2, map.Rewound);
        Assert.False(map.NoStart);
        Assert.Equal(4, map.Segments.Count);
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
        Assert.Contains("Item 1", Texts(current));
        Assert.Contains("2 steps back reached its start", map.Summary);
    }

    [Fact]
    public async Task AScreenWithNothingThatScrollsIsNotMapped()
    {
        var list = new ScrollingList(items: 30) { Container = false };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.NoContainer, map.End);
        Assert.Empty(map.Steps);
        Assert.Equal((0, 0), (list.Actions, list.Drags.Count));
    }

    [Fact]
    public async Task MappingStopsWhenAnotherAppComesToTheFront()
    {
        var list = new ScrollingList(items: 30) { Before = (list, count) => { if (count == 3) list.Leave(); } };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LeftScreen, map.End);
        Assert.Contains("another app came to the front", map.Summary);
        Assert.Equal(3, list.Actions);
    }

    [Fact]
    public async Task MappingStopsOnPhysicalInput()
    {
        var list = new ScrollingList(items: 30) { Before = (list, count) => { if (count == 3) list.Rig.Input = new(1, Started, false); } };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.PhysicalInput, map.End);
        Assert.Equal(3, list.Actions);
    }

    [Fact]
    public async Task MappingStoppedByTheTesterIsReportedAsPartlyMapped()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var list = new ScrollingList(items: 30) { Before = (_, count) => { if (count == 3) stop.Cancel(); } };

        var (map, _) = await list.MapAsync(stop.Token);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.StoppedManually, map.End);
        Assert.Contains("partly mapped", map.Summary);
    }

    [Fact]
    public async Task WithoutScrollingConfiguredNothingIsMapped()
    {
        var list = new ScrollingList(items: 30);
        var service = list.Build(scrolling: false);

        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, TestContext.Current.CancellationToken);

        Assert.Null(map);
        Assert.Equal(0, list.Actions);
    }

    [Fact]
    public async Task AppExplorationMapsAScreenAndTestsItFromItsStart()
    {
        var list = new ScrollingList(items: 30) { Offset = 380 };
        var service = list.Build();
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started)),
            () => modes, _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        var discovered = new List<IReadOnlyList<string>>();

        var report = await service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                discovered.Add(Texts(snapshot));
                return Task.FromResult(new AndroidScreenDiscovery([], null, null));
            },
            (_, _, _) => Task.FromResult<AndroidProposalTreeReport?>(null), (_, _) => Task.FromResult(false), list.Rig.Marker, null,
            TestContext.Current.CancellationToken);

        var visit = Assert.Single(report.Screens);
        Assert.NotNull(visit.Map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, visit.Map.End);
        Assert.Equal(1, visit.Map.Rewound);
        Assert.False(visit.MappingStopped);
        Assert.Contains("Item 1", Assert.Single(discovered));
        Assert.Contains(list.Rig.Markers, marker => marker.Contains("not test evidence", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, -1793, 5, 0, "The content moved: 5 matched items shifted 1793 pixels up.")]
    [InlineData(0, 1793, 1, 0, "The content moved: 1 matched item shifted 1793 pixels down.")]
    [InlineData(-240, 0, 2, 0, "The content moved: 2 matched items shifted 240 pixels left.")]
    [InlineData(1, -3, 3, 0, "The content moved: 3 matched items shifted 1 pixel right and 3 pixels up.")]
    [InlineData(0, 0, 0, 1, "The content moved: 1 new item appeared and none of the earlier ones stayed.")]
    [InlineData(0, 0, 0, 18, "The content moved: 18 new items appeared and none of the earlier ones stayed.")]
    public void AStepSaysHowFarAndWhichWayTheContentMovedInPlainWords(int shiftX, int shiftY, int matched, int arrived, string expected)
    {
        var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled,
            shiftX, shiftY, matched, arrived, 4, 5, true);
        var map = new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "the main scrolling container (ScrollView)", [], [step]);

        Assert.Contains(expected, Assert.Single(map.Lines()));
    }

    private static IReadOnlyList<string> Texts(AndroidInteractionSnapshot snapshot) =>
        snapshot.App.Items!.Nodes.Select(node => node.Text).OfType<string>().ToArray();

    /// <summary>
    /// A list of 50 pixel items in a 380 pixel box under a title bar, with a button over its middle, as a phone app
    /// would show it: items cut by the box are clipped, the scroll action moves one box length and is refused at the
    /// ends, and a drag moves the content by the finger's travel.
    /// </summary>
    private sealed class ScrollingList
    {
        internal readonly Rig Rig = new();
        internal readonly List<(AndroidInteractionPoint From, AndroidInteractionPoint To)> Drags = [];
        private readonly int _items;
        private readonly int _labels;
        private long _tree = 2;
        private bool _left;

        internal ScrollingList(int items, int labels = 0)
        {
            _items = items;
            _labels = labels;
        }

        internal int Offset { get; set; }
        internal int Actions { get; private set; }

        /// <summary>When false, the scroll action is accepted but does not move the content.</summary>
        internal bool Moves { get; init; } = true;

        /// <summary>When false, the box neither scrolls nor offers scroll actions.</summary>
        internal bool Container { get; init; } = true;

        /// <summary>Called before each action or drag with how many have been sent.</summary>
        internal Action<ScrollingList, int>? Before { get; init; }

        private int Length => ListBox.Bottom - ListBox.Top;
        private int End => Math.Max(0, _items * 50 - Length);

        internal void Leave()
        {
            _left = true;
            Rig.PublishInFront(++_tree, 40, "org.example.other", Started - 30_000_000);
        }

        internal AndroidInteractionExploration Build(bool scrolling = true)
        {
            Show();
            var service = Rig.Service(() => throw new InvalidOperationException("No tap is sent while mapping."));
            service.ConfigureQuietWatch(TimeSpan.Zero, _ => Task.CompletedTask);
            service.ConfigureInvestigation((_, _, _, _) => throw new InvalidOperationException("No input is sent while mapping."),
                () => new ModeRig(), _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
            if (scrolling)
            {
                service.ConfigureScrolling(Scroll, Drag);
            }
            return service;
        }

        internal Task<(AndroidScreenMap? Map, AndroidInteractionSnapshot Current)> MapAsync(CancellationToken token)
        {
            var service = Build();
            return service.MapAsync(service.Capture()!, null, "the screen", null, token);
        }

        private Task<CompanionNavigationReply> Scroll(AndroidTalkBackScope scope, AndroidScrollTarget target, AndroidScrollAction action,
            CancellationToken token)
        {
            Before?.Invoke(this, Actions + Drags.Count);
            token.ThrowIfCancellationRequested();
            Actions++;
            Assert.Equal(ListBox, target.Bounds);
            if (!Moves)
            {
                return Reply("accepted");
            }
            var to = Math.Clamp(Offset + (action == AndroidScrollAction.Forward ? Length : -Length), 0, End);
            if (to == Offset)
            {
                return Reply("refused");
            }
            Offset = to;
            Show();
            return Reply("accepted");
        }

        private Task<CompanionNavigationReply> Drag(AndroidTalkBackScope scope, AndroidInteractionPoint from, AndroidInteractionPoint to,
            TimeSpan length, CancellationToken token)
        {
            Before?.Invoke(this, Actions + Drags.Count);
            token.ThrowIfCancellationRequested();
            Drags.Add((from, to));
            Offset = Math.Clamp(Offset + from.Y - to.Y, 0, End);
            Show();
            return Reply("dispatched");
        }

        private static Task<CompanionNavigationReply> Reply(string status) =>
            Task.FromResult(new CompanionNavigationReply(1, status, Started));

        private void Show()
        {
            if (_left)
            {
                return;
            }
            var nodes = new List<AndroidTreeNode>
            {
                Node(0, Viewport),
                Container
                    ? Node(1, ListBox) with
                    {
                        Parent = 0, ClassName = "android.widget.ListView", Scrollable = true,
                        Actions = [new(AndroidScrollContainers.ScrollForwardId, null), new(AndroidScrollContainers.ScrollBackwardId, null)]
                    }
                    : Node(1, ListBox) with { Parent = 0, ClassName = "android.widget.LinearLayout" },
                Node(2, new(0, 0, 300, 60)) with { Parent = 0, Text = "Products", Heading = true },
                Node(3, new(100, 320, 200, 470)) with { Parent = 0, Text = "Compare", Clickable = true, ClassName = "android.widget.Button" },
            };
            var first = Offset / 50;
            for (var item = first; item < _items && item * 50 - Offset < Length; item++)
            {
                var top = ListBox.Top + item * 50 - Offset;
                var label = _labels > 0 ? item % _labels : item;
                nodes.Add(Node(nodes.Count, new(0, Math.Max(ListBox.Top, top), 300, Math.Min(ListBox.Bottom, top + 50))) with
                {
                    Parent = 1, Text = $"Item {label + 1}", Clickable = true
                });
            }
            Rig.Publish(++_tree, nodes: nodes);
        }
    }
}
