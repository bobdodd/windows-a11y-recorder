using Recorder.Analysis;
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
        // 30 items of 50 pixels in a 380 pixel box, stepped by measured drags of two thirds of it that keep the last item
        // whole in view: offsets 0, 253, 503, 753, 1003 and the end at 1120.
        Assert.Equal(6, map.Segments.Count);
        Assert.Equal(0, map.Rewound);
        Assert.False(map.NoStart);
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
        Assert.Contains("Item 1", Texts(current));
        // Forward, measured drags; at the end the drag moves nothing, and Android refuses the scroll action tried after it,
        // with no second drag. At the top, Android refuses the action and the slow drag is tried and does not move.
        Assert.Equal((7, 5), (list.Drags.Count, list.Actions));
        Assert.Equal([-253, -250, -250, -250, -117], map.Steps.Where(step => step.Purpose == "forward" && step.Moved).Select(step => step.ShiftY));
        Assert.All(map.Steps.Where(step => step.Purpose == "forward" && step.Moved), step => Assert.StartsWith("measured slow drag up ", step.Method));
        var last = map.Steps.Where(step => step.Purpose == "forward").TakeLast(2).ToArray();
        Assert.Equal(("measured slow drag up 233 pixels, so the last item whole in view stays in view whole", AndroidScrollOutcome.AcceptedNotMoved),
            (last[0].Method, last[0].Outcome));
        Assert.Equal(("scroll action forward", AndroidScrollOutcome.Refused), (last[1].Method, last[1].Outcome));
        Assert.All(map.Steps.Where(step => step.Method.StartsWith("slow drag", StringComparison.Ordinal)),
            step => Assert.Equal(AndroidScrollOutcome.AcceptedNotMoved, step.Outcome));
        Assert.Equal(5, map.Steps.Count(step => step.Purpose == "forward" && step.Moved));
        Assert.Equal(3, map.Steps.Count(step => step.Purpose == "back to the start" && step.Moved));
        Assert.Contains("Mapped in 6 segments", map.Summary);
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
        // Forward, mapping steps by measured drags, which move it; back, the action moves nothing and the slow drag follows.
        Assert.All(map.Steps.Where(step => step.Purpose == "forward" && step.Moved),
            step => Assert.StartsWith("measured slow drag up ", step.Method, StringComparison.Ordinal));
        Assert.Contains(map.Steps, step => step.Method == "scroll action backward" && step.Outcome == AndroidScrollOutcome.AcceptedNotMoved);
        Assert.Contains(map.Steps, step => step.Method == "slow drag down" && step.Outcome == AndroidScrollOutcome.Scrolled);
        // The drag down moves the content down.
        // Each drag's line says where it began and ended on the screen.
        Assert.Contains(map.Lines(), line => line.Contains("slow drag down, from (200, 155) to (200, 345) in screen pixels.",
            StringComparison.Ordinal) &&
            line.Contains("matched items shifted 190 pixels down.", StringComparison.Ordinal));
        Assert.DoesNotContain(map.Lines(), line => line.Contains("-", StringComparison.Ordinal));
        // The slow drag runs from one quarter to three quarters of the box, beside the button that sits in the middle.
        var (from, to) = list.Drags.First(drag => drag.From.Y < drag.To.Y && drag.To.Y - drag.From.Y == 190);
        Assert.Equal((155, 345), (from.Y, to.Y));
        Assert.NotEqual(150, from.X);
        // The measured drag forward runs from an eighth of the box in from its bottom, two thirds of its length.
        var (up, upTo) = list.Drags.First(drag => drag.From.Y > drag.To.Y);
        Assert.Equal((393, 140), (up.Y, upTo.Y));
        Assert.NotEqual(150, up.X);
    }

    /// <summary>
    /// A list that takes no drags: the first measured drag forward moves nothing, and the scroll action is sent after it,
    /// with no second drag. As the action moved it, the rest of the list is mapped by the actions, a whole page at a time.
    /// </summary>
    [Fact]
    public async Task WhereTheMeasuredDragMovesNothingTheScrollActionStepsTheList()
    {
        var list = new ScrollingList(items: 30) { Draggable = false };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.Equal(4, map.Segments.Count);
        var forward = map.Steps.Where(step => step.Purpose == "forward").ToArray();
        Assert.StartsWith("measured slow drag up 253 pixels", forward[0].Method, StringComparison.Ordinal);
        Assert.False(forward[0].Moved);
        Assert.Equal(["scroll action forward"], forward.Skip(1).Select(step => step.Method).Distinct());
        Assert.Equal(3, forward.Count(step => step.Moved));
        Assert.DoesNotContain(map.Steps, step => step.Method == "slow drag up");
    }

    /// <summary>
    /// With TalkBack's touch exploration on, a slow drag is not sent: once one was not, no measured drag is tried, and
    /// mapping steps the list by the scroll action. Seen part way down, the list is first scrolled back to its start by the
    /// action, whose refusal there sends a slow drag, which the phone does not send.
    /// </summary>
    [Fact]
    public async Task OnceADragWasNotSentNoMeasuredDragIsTried()
    {
        var list = new ScrollingList(items: 30) { Offset = 760, TouchExploration = true };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.Contains(map.Steps, step => step.Purpose == "to the start" && step.Method == "slow drag down" && step.Answer != "dispatched");
        Assert.DoesNotContain(map.Steps, step => step.Method.StartsWith("measured slow drag", StringComparison.Ordinal));
        Assert.Equal(3, map.Steps.Count(step => step.Purpose == "forward" && step.Moved));
    }

    /// <summary>
    /// A measured drag that the phone does not send: mapping steps the list by the scroll action from then on, with no
    /// other drag tried.
    /// </summary>
    [Fact]
    public async Task AMeasuredDragNotSentIsNotTriedAgain()
    {
        var list = new ScrollingList(items: 30) { Before = (list, count) => list.TouchExploration = count >= 2 };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        var measured = Assert.Single(map.Steps, step => step.Method.StartsWith("measured slow drag", StringComparison.Ordinal));
        Assert.NotEqual("dispatched", measured.Answer);
        Assert.Equal(3, map.Steps.Count(step => step.Purpose == "forward" && step.Moved));
    }

    /// <summary>A list that took no drags in one mapping is tried with a measured drag again in the next.</summary>
    [Fact]
    public async Task EachMappingTriesTheMeasuredDragAfresh()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { Draggable = false };
        var service = list.Build();
        await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        list.Draggable = true;

        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);

        var forward = map!.Steps.First(step => step.Purpose == "forward");
        Assert.StartsWith("measured slow drag up 253 pixels", forward.Method, StringComparison.Ordinal);
        Assert.True(forward.Moved);
    }

    [Fact]
    public async Task AListThatComesRoundEndsWhenAStepBringsItsItemsAgainInOrder()
    {
        var list = new ScrollingList(items: 1_000_000, labels: 12) { Offset = 12 * 50 * 1000 };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.CameRound, map.End);
        Assert.NotNull(map.List?.CameRoundAt);
        Assert.Contains("the list comes round to its start", map.Summary);
        Assert.Contains(map.List!.Lines(), line => line.StartsWith("The list came round", StringComparison.Ordinal));
        Assert.True(map.NoStart);
        Assert.Contains("no start was found", map.Summary);
        Assert.InRange(map.Steps.Count, 3, 20);
        Assert.True(map.BackAtStart);
    }

    /// <summary>
    /// Five labels come round every 250 pixels, fewer than one view holds, so a step never brings an item in an order
    /// not in view before; Android's item positions say the items it brings are further along. Mapping ends saying the
    /// list comes round by those positions, not that the step brought nothing new.
    /// </summary>
    [Fact]
    public async Task AListThatBringsOnlyWordsMappedAlreadyAtPositionsNotSeenBeforeComesRound()
    {
        var list = new ScrollingList(items: 1_000_000, labels: 5) { ItemPositions = true, Rows = true };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.CameRound, map.End);
        Assert.True(map.List!.CameRoundByPositions);
        Assert.StartsWith("Item ", map.List.CameRoundAt);
        Assert.Contains("until a step brought, at positions in the list not mapped before, by Android's row numbers, only items whose " +
            $"words were mapped already, starting with \"{map.List.CameRoundAt}\": the list comes round to items mapped already, so " +
            "every different item in it was mapped once (observation from the tree; that the list goes on repeating them is " +
            "inference).", map.Summary);
        Assert.Contains($"The list came round: a step brought, at positions in the list not mapped before, by Android's row numbers, " +
            $"only items whose words were mapped already, starting with \"{map.List.CameRoundAt}\" (observation from the tree); that " +
            "the list goes on repeating them is inference.", map.List.Lines());
        Assert.DoesNotContain("brought nothing new", map.Summary);
        Assert.Equal("a step brought, at positions in the list not mapped before, only items whose words were mapped already",
            AndroidTestedList.Of(map)!.Repeats);
        Assert.True(map.BackAtStart);
    }

    /// <summary>
    /// The rule for coming round by positions, item by item. Three labels repeat; testing starts with rows 0 to 3 in view,
    /// so every label is in view before the step and the order alone cannot say the list came round. It comes round
    /// only when every whole item after the step has a position from Android, no two share one, none has other words at a
    /// position seen before, positions were trusted until then, and one is at a position not seen before.
    /// </summary>
    [Theory]
    [InlineData("A0 B1 C2 A3", "C2 A3 B4 C5", "B")]
    [InlineData("A0 B0 C2 A3", "C2 A3 B4 C5", null)]
    [InlineData("A0 B1 C2 A3", "C2 B3 B4", null)]
    [InlineData("A0 B1 C2 A3", "C2 A3 B4 C4", null)]
    [InlineData("A0 B1 C2 A3", "C2 A3 B", null)]
    [InlineData("A0 B1 C2 A3", "B1 C2 A3", null)]
    public void AStepComesRoundByPositionsOnlyWhenEveryItemsPositionIsTrustedAndOneIsFurtherAlong(string before, string after,
        string? round)
    {
        static AndroidListItem[] Items(string view) => [.. view.Split(' ').Select((item, index) => new AndroidListItem("row",
            item[..1], new(0, index * 50, 300, index * 50 + 50), Place: item.Length > 1 ? (int.Parse(item[1..]), 0) : null))];
        var watch = new AndroidListWatch();
        watch.Start(Items(before), null);

        var finding = watch.Step(Items(after), null, [], false, 2);

        Assert.Equal(0, finding.Fresh);
        Assert.Equal(round, finding.CameRound);
        Assert.Equal(round is not null, finding.ByPositions);
    }

    /// <summary>
    /// Fix after run 112844: the last item a list had loaded when it was judged to keep loading more counts as shown only
    /// once it has been in view whole, neither cut by the list's edge nor under a node drawn over the list, or once the first
    /// item in view is past it; Android's last position in view alone does not count, as it gives the item the edge cuts.
    /// By Android's item positions from its scroll events, and by the rows it gives the items.
    /// </summary>
    [Theory]
    [InlineData(false, false, false, 4, "showed position 7 of the list in view, the last of the 8 items", "showed position 7 of the list in view")]
    [InlineData(true, false, false, 5, null, "showed position 7 of the list in view, the last of the 8 items")]
    [InlineData(false, true, false, 5, null, "the tree showed that item whole, neither cut by the container's edge nor under anything drawn over it")]
    [InlineData(true, false, false, 8, null, "showed position 8 first in view, past position 7, the last of the 8 items Android gave the list " +
        "when it was judged, so that item has passed through the view (observation from the events)")]
    [InlineData(true, false, true, 5, null, "an item at Android's row 7 was in view whole, neither cut by the container's edge nor under anything " +
        "drawn over it, the last of the 8 rows Android gave the list when it was judged (observation from the tree)")]
    [InlineData(false, true, true, 8, null, "the first item in view was at Android's row 8, past row 7, the last of the 8 rows Android gave " +
        "the list when it was judged, so that row has passed through the view (observation from the tree)")]
    public void TheLastItemLoadedAtTheJudgmentIsShownOnlyOnceSeenWholeAndClearOrPassed(bool cut, bool covered, bool rows, int next,
        string? judged, string then)
    {
        // Four items in view at a time, 50 pixels each; the last in view is the one the edge may cut or a bar may cover.
        AndroidListItem[] View(int from, bool lastCut, bool lastCovered) => [.. Enumerable.Range(from, 4).Select(item => new AndroidListItem(
            "row", $"Item {item}", new(0, (item - from) * 50, 300, (item - from) * 50 + 50), Cut: item == from + 3 && lastCut,
            Place: rows ? (item, 0) : null, Covered: item == from + 3 && lastCovered))];
        var index = 0L;
        AndroidAccessibilityEvent[] Scroll(int from, int count) => rows ? [] : [new()
        {
            Index = ++index, EventType = 4096, EventTypeName = "TYPE_VIEW_SCROLLED", EventTimeMilliseconds = 1, ReceivedPhoneNanoseconds = 1,
            HandledPhoneNanoseconds = 1, WindowId = 1, ItemCount = count, FromIndex = from, ToIndex = from + 3
        }];
        var watch = new AndroidListWatch();
        watch.Start(View(0, false, false), rows ? 8 : null);
        watch.Step(View(4, cut, covered), rows ? 8 : null, Scroll(4, 8), false, 2);
        var loaded = watch.Judge(2);

        Assert.Equal(rows ? (null, 8) : (8, null), (loaded.Items, loaded.Rows));
        var shown = watch.Shown(loaded);
        if (judged is null)
        {
            Assert.Null(shown);
            watch.Step(View(next, false, false), rows ? 12 : null, Scroll(next, 12), false, 3);
            shown = watch.Shown(loaded);
        }
        else
        {
            Assert.Contains(judged, shown);
        }
        Assert.NotNull(shown);
        Assert.Contains(then, shown);
    }

    /// <summary>
    /// An item of the list under a node drawn over the list's box, as an app's bar is, is covered: it was not seen whole on
    /// the screen. A node inside the list, and the nodes that hold it, cover nothing.
    /// </summary>
    [Fact]
    public void AnItemUnderANodeDrawnOverTheListIsCovered()
    {
        AndroidTreeNode[] nodes =
        [
            Node(0, Viewport),
            Node(1, ListBox) with
            {
                Parent = 0, ClassName = "android.widget.ListView", Scrollable = true,
                Actions = [new AndroidNodeAction(AndroidScrollContainers.ScrollForwardId, null)]
            },
            Node(2, new(0, 60, 300, 160)) with { Parent = 1, Text = "Item 1" },
            Node(3, new(200, 70, 290, 100)) with { Parent = 2, Text = "Read story", Clickable = true },
            Node(4, new(0, 160, 300, 260)) with { Parent = 1, Text = "Item 2" },
            Node(5, new(0, 260, 300, 360)) with { Parent = 1, Text = "Item 3" },
            Node(6, new(0, 360, 300, 440)) with { Parent = 1, Text = "Item 4" },
            Node(7, new(100, 300, 200, 340)) with { Parent = 0, Text = "Newest", Clickable = true, ClassName = "android.widget.Button" },
        ];

        var items = AndroidListWatch.Items(nodes, AndroidScrollContainers.TargetOf(nodes, 1));

        Assert.Equal(["Item 1 Read story", "Item 2", "Item 3", "Item 4"], items.Select(item => item.Text));
        Assert.Equal([false, false, true, false], items.Select(item => item.Covered));
        // The edge cuts the last item, which nothing covers.
        Assert.Equal([false, false, false, true], items.Select(item => item.Cut));
    }

    /// <summary>The same list with no item positions from Android, or with positions it gives the rows on screen, which
    /// cannot be trusted to follow the items: nothing says the step went further along, so mapping says it brought nothing new.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task WithoutItemPositionsThatCanBeTrustedAStepBringingOnlyWordsMappedAlreadyBringsNothingNew(bool positions, bool onScreen)
    {
        var list = new ScrollingList(items: 1_000_000, labels: 5) { ItemPositions = positions, PositionsOnScreen = onScreen, Rows = true };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.NothingNew, map.End);
        Assert.False(map.List!.CameRoundByPositions);
        Assert.Contains("brought nothing new", map.Summary);
    }

    /// <summary>
    /// A list of 30 items stepped by measured drags, so each step leaves an item in view whole on both sides: each
    /// segment is placed by their shift, and the stitched tree holds every item once at its place down the content,
    /// with the heading and the button over the list kept once as fixed, and the list grown by the content's length.
    /// </summary>
    [Fact]
    public async Task SegmentsAreStitchedByTheShiftOfItemsMatchedAcrossTheSteps()
    {
        var list = new ScrollingList(items: 30) { ScrollEvents = true, ScrollDeltas = delta => delta };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        var stitch = Assert.IsType<AndroidScreenStitch>(map?.Stitch);
        Assert.Equal([0, 253, 503, 753, 1003, 1120], stitch.Segments.Select(segment => segment.OffsetY!.Value));
        Assert.Equal(AndroidSegmentPlacing.Start, stitch.Segments[0].PlacedBy);
        Assert.All(stitch.Segments.Skip(1), segment => Assert.Equal(AndroidSegmentPlacing.Items, segment.PlacedBy));
        Assert.Equal(1120, stitch.Extra);
        var content = stitch.Nodes.Where(node => node.Role == AndroidStitchedRole.Content).ToArray();
        Assert.Equal(Enumerable.Range(1, 30).Select(item => $"Item {item}"), content.Select(node => node.Node.Text));
        Assert.Equal(Enumerable.Range(0, 30).Select(item => new AndroidNodeBounds(0, 60 + item * 50, 300, 110 + item * 50)),
            content.Select(node => node.Bounds));
        Assert.Equal(["Products"], stitch.Nodes.Where(node => node.Role == AndroidStitchedRole.Fixed).Select(node => node.Node.Text));
        // The button over the list's bottom edge is drawn over it, so it is kept once, after the content.
        var compare = stitch.Nodes.Single(node => node.Node.Text == "Compare");
        Assert.Equal((AndroidStitchedRole.Overlay, new AndroidNodeBounds(100, 320 + 1120, 200, 470 + 1120)), (compare.Role, compare.Bounds));
        var frame = stitch.Nodes.Where(node => node.Role == AndroidStitchedRole.Frame).Select(node => node.Bounds).ToArray();
        Assert.Contains(new AndroidNodeBounds(0, 60, 300, 440 + 1120), frame);
        var lines = stitch.Lines();
        Assert.Equal("Segment 2 is placed 253 pixels down the content by the shift of 3 items matched across the steps from the segment " +
            "before (observation from the tree); Android's scroll events gave the same distance, 253 pixels (observation from the events).",
            lines[1]);
        var tree = lines.Single(line => line.StartsWith("The stitched tree holds ", StringComparison.Ordinal));
        Assert.Contains("30 nodes in the container's content, 1 node outside it that stayed where it was in every segment and is kept " +
            "once, such as \"Products\"", tree);
        Assert.Contains("1 node outside it drawn over its box, as an app's bars over a list are, such as \"Compare\", kept once as the " +
            "first segment showed it, at its place where it lies nearer the container's start", tree);
        Assert.Contains("Where a node outside the container was drawn over its box, each segment's picture was left out under it, so it " +
            "is neither repeated at each seam nor compared, and it is drawn once from the first segment's picture, where the stitched " +
            "tree places it", string.Join("\n", lines));
        // The pictures are joined at the same offsets: each item's shade at its place down the stitched picture.
        var picture = Assert.IsType<AndroidStitchedPicture>(stitch.Picture);
        Assert.Equal((300, 500 + 1120), (picture.Width, picture.Height));
        Assert.All(Enumerable.Range(0, 30), item =>
        {
            var shade = (byte)(40 + item * 37 % 200);
            var at = ((60 + item * 50 + 25) * 300 + 50) * 3;
            Assert.Equal((shade, (byte)(255 - shade), (byte)128), (picture.Rgb.Span[at], picture.Rgb.Span[at + 1], picture.Rgb.Span[at + 2]));
        });
        Assert.All(picture.Seams.Skip(1), seam => Assert.True(seam.Agrees));
        Assert.Equal(0, picture.Unseen);
    }

    [Fact]
    public async Task AScreenWhoseLayoutChangedAfterItScrolledIsNotStitched()
    {
        // The first scroll actions scroll and bring new segments; a later one moves the list with no scroll event, a change
        // of layout, after which the segments' places in one screen are not known.
        var list = new ScrollingList(items: 30) { ScrollEvents = true, LayoutAfter = 2 };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.NotNull(map.LayoutStep);
        Assert.True(map.Segments.Count > 1);
        Assert.Null(map.Stitch);
    }

    /// <summary>
    /// With no drags, the list is stepped a whole page at a time by the scroll action, so no item is in view whole on both
    /// sides of a step: with Android's scroll distances, each segment is placed by them, as inference; without them, the
    /// second is not placed, nor any after it, and only the first segment's nodes are in the stitched tree.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithNoItemMatchedASegmentIsPlacedByAndroidsScrollDistanceOrNotAtAll(bool distances)
    {
        // With TalkBack's touch exploration on, no drag is sent, and the scroll action steps the list a whole page at a time.
        var list = new ScrollingList(items: 30) { ScrollEvents = true, ScrollDeltas = distances ? delta => delta : delta => -1, TouchExploration = true };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        var stitch = Assert.IsType<AndroidScreenStitch>(map?.Stitch);
        Assert.True(stitch.Segments.Count > 2);
        var lines = stitch.Lines();
        if (distances)
        {
            Assert.All(stitch.Segments.Skip(1), segment => Assert.Equal(AndroidSegmentPlacing.Android, segment.PlacedBy));
            Assert.Equal(380, stitch.Segments[1].OffsetY);
            Assert.Equal("Segment 2 is placed 380 pixels down the content by the distance Android's scroll events from the container gave " +
                "since the segment before, as no item was in view whole in both (inference from Android's report).", lines[1]);
            Assert.Equal(30, stitch.Nodes.Count(node => node.Role == AndroidStitchedRole.Content));
        }
        else
        {
            Assert.All(stitch.Segments.Skip(1), segment => Assert.Equal(AndroidSegmentPlacing.NotPlaced, segment.PlacedBy));
            Assert.Equal("Segment 2 was not placed: no item was in view whole in it and in the segment before, and Android's scroll events " +
                "gave no distance. Its nodes are left out of the stitched tree.", lines[1]);
            Assert.Equal("Segment 3 was not placed: the segment before it was not placed. Its nodes are left out of the stitched tree.", lines[2]);
            Assert.All(stitch.Nodes, node => Assert.Equal(1, node.Segment));
        }
    }

    [Fact]
    public async Task AListWhoseLabelsRepeatOnOneScreenIsMeasuredByItsItemPositionsAndMappedBackToItsTrueStart()
    {
        // Five labels come round every 250 pixels and the measured drag forward moves 253, so a label unique on each side of
        // the step is two different items 250 pixels apart; Android's item positions say which item is which.
        var list = new ScrollingList(items: 1_000_000, labels: 5) { ItemPositions = true, Rows = true };

        var (map, current) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        var forward = Assert.Single(map.Steps, step => step.Purpose == "forward");
        Assert.Equal((0, -253, true), (forward.ShiftX, forward.ShiftY, forward.ByPosition));
        // The items cut by the list's edges are matched too, by the edge the list did not cut.
        Assert.Contains(map.Lines(), line => line.Contains("3 items matched by Android's item positions shifted 253 pixels up.",
            StringComparison.Ordinal));
        // The drags back to the start are measured by the positions too.
        Assert.Contains(map.Steps, step => step.Method.Contains("drag", StringComparison.Ordinal));
        Assert.All(map.Steps.Where(step => step.Matched > 0), step => Assert.True(step.ByPosition));
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
        Assert.Contains("Item 1", Texts(current));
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
        Assert.Equal(6, map.Segments.Count);
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
        Assert.Contains("Item 1", Texts(current));
        Assert.Contains("2 steps back reached its start", map.Summary);
    }

    [Fact]
    public async Task AListThatAndroidListsInAnotherPlaceAfterAStepIsFoundAgainAndMappedToItsEnd()
    {
        var list = new ScrollingList(items: 30) { Reorders = true };

        var (map, current) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        // Its child position changed after the first step forward; it is found again by what it is, not lost.
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.Equal(6, map.Segments.Count);
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
        Assert.Contains("Item 1", Texts(current));
        Assert.Equal(5, map.Steps.Count(step => step.Purpose == "forward" && step.Moved));
        Assert.DoesNotContain(map.Lines(), line => line.Contains("Nothing was seen to move", StringComparison.Ordinal) &&
            line.Contains("scroll action", StringComparison.Ordinal) && !line.Contains("refused", StringComparison.Ordinal));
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
        // The step back and the slow drag after it, then two measured drags forward, the second of them before the other app
        // came: no input after it.
        Assert.Equal((1, 3), (list.Actions, list.Drags.Count));
    }

    [Fact]
    public async Task MappingStopsOnPhysicalInput()
    {
        var list = new ScrollingList(items: 30) { Before = (list, count) => { if (count == 3) list.Rig.Input = new(1, Started, false); } };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.PhysicalInput, map.End);
        Assert.Equal((1, 3), (list.Actions, list.Drags.Count));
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

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                discovered.Add(Texts(snapshot));
                return Task.FromResult(new AndroidScreenDiscovery([], null, null));
            },
            (_, _, _) => Task.FromResult<AndroidProposalTreeReport?>(null), (_, _) => Task.FromResult(false), list.Rig.Marker, null,
            TestContext.Current.CancellationToken));

        var visit = Assert.Single(report.Screens);
        Assert.NotNull(visit.Map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, visit.Map.End);
        Assert.Equal(1, visit.Map.Rewound);
        Assert.False(visit.MappingStopped);
        Assert.Contains("Item 1", Assert.Single(discovered));
        Assert.Contains(list.Rig.Markers, marker => marker.Contains("not test evidence", StringComparison.Ordinal));
    }

    /// <summary>
    /// Stage 3, steps 5 and 6: the model reads each mapped segment on mapping's picture there, a target seen on two
    /// segments is tested once, on the one where it was seen largest, and each later segment is tested once the list was
    /// dragged back to exactly where mapping read it, with TalkBack off for the drags; the list is at its start at the end.
    /// </summary>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 150)]
    [InlineData(false, 600)]
    [InlineData(false, -600)]
    [InlineData(false, -150)]
    [InlineData(true, 150)]
    public async Task EachMappedSegmentIsReadByTheModelAndTestedWhereMappingReadIt(bool positions, int tapMoves)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { ItemPositions = positions, ScrollEvents = positions, EventPositions = positions };
        var service = list.Build();
        var modes = new ModeRig { Switched = on => list.TouchExploration = on };
        var inputs = new List<(AndroidInvestigationInput Kind, int Y, int Offset)>();
        var moved = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
            {
                inputs.Add((kind, point.Y, list.Offset));
                // The first tap on the second segment scrolls the list, as a tap that opens an item in place can.
                if (kind == AndroidInvestigationInput.Tap && tapMoves != 0 && list.Offset > 0 && !moved)
                {
                    moved = true;
                    list.Move(tapMoves);
                }
                return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
            }, () => modes, _ => Task.CompletedTask, settleMotion: _ =>
            {
                list.Settle();
                return Task.CompletedTask;
            });
        var read = new List<int>();
        static IReadOnlyList<AndroidTreeNode> Targets(AndroidInteractionSnapshot snapshot) => snapshot.App.Items!.Nodes
            .Where(node => node.Text is "Compare" || node.Text?.StartsWith("Item ", StringComparison.Ordinal) == true).ToArray();

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                read.Add(list.Offset);
                var targets = Targets(snapshot);
                return Task.FromResult(new AndroidScreenDiscovery(targets.Select(node => Proposal(node.Text, node.Bounds)).ToArray(),
                    new("Fixture tree", targets.Select(Match).ToArray()), null));
            },
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree", proposals.Select(proposal =>
                Targets(snapshot).FirstOrDefault(node => node.Text == proposal.Label) is { } node ? Match(node) : NoMatch).ToArray())),
            (_, _) => Task.FromResult(false), list.Rig.Marker, null, token));

        var visit = Assert.Single(report.Screens);
        var map = Assert.IsType<AndroidScreenMap>(visit.Map);
        Assert.True(map.Pieces.Count > 2, $"{map.Pieces.Count} pieces");
        // The model read the first segment where testing began, then each later one on mapping's picture: no more input.
        Assert.Equal(map.Pieces.Count, read.Count);
        Assert.Equal(map.Pieces.Count - 1, visit.Segments.Count);
        Assert.All(visit.Segments, segment => Assert.True(segment.Done));
        Assert.All(visit.Segments, segment => Assert.NotNull(segment.Input));
        Assert.All(visit.Segments, segment => Assert.Contains("were where they were then", Assert.Single(segment.Placing)));
        // Every direct tap landed on the item it was planned for, as the list was where mapping read the segment.
        var taps = inputs.Where(input => input.Kind == AndroidInvestigationInput.Tap).ToArray();
        Assert.NotEmpty(taps);
        var stitch = Assert.IsType<AndroidScreenStitch>(map.Stitch);
        var offsets = stitch.Segments.Where(segment => segment.Found is null).Select(segment => segment.OffsetY).ToHashSet();
        Assert.All(taps, tap => Assert.Contains(tap.Offset, offsets.Select(offset => (int?)offset)));
        Assert.Contains(taps, tap => tap.Offset > 0);
        // Each item is tapped once in the whole screen, and the "Compare" button over the list once, on the first segment.
        var compare = taps.Where(tap => tap.Y == 395).ToArray();
        Assert.Equal(0, Assert.Single(compare).Offset);
        var tapped = taps.Where(tap => tap.Y != 395).Select(tap => (tap.Y - ListBox.Top + tap.Offset) / 50).ToArray();
        Assert.Equal(tapped.Length, tapped.Distinct().Count());
        Assert.Contains(29, tapped);
        Assert.True(tapped.Length >= 25, string.Join(", ", tapped));
        Assert.All(visit.Segments, segment => Assert.Contains(segment.Elsewhere.Keys, index =>
            segment.Discovery.Proposals![index].Label == "Compare"));
        // TalkBack was off for each drag to a segment.
        Assert.Contains("off", modes.Changes);
        Assert.Equal(0, list.Offset);
        Assert.Equal(AndroidScreenProgress.Investigated, visit.Screen.Progress);
        Assert.False(visit.Screen.SegmentsPending);
        // The segments were tested on the screen's one visit, straight after the first segment.
        Assert.Equal(1, visit.Screen.Visits);
        // A later segment's summary gives swipe and Tab as they ran once from the start, and leaves out the targets tested
        // elsewhere. Here no swipe was sent, and no Tab key moved focus, so the Tab pass ran to its end reaching nothing.
        var second = visit.Segments[0];
        var summary = AndroidInvestigationSummary.Build(second.Discovery.Proposals!, second.Rematch, second.Input, second.InputUnavailable,
            second.Elsewhere, AndroidSegmentRuns.SwipeAndTab);
        var compareRow = Assert.Single(summary.Rows, row => row.Target == "Compare");
        Assert.Equal(["On segment 1", "On segment 1", "On segment 1", "On segment 1"], [compareRow.Swipe, compareRow.Explore, compareRow.Tab, compareRow.Touch]);
        Assert.All(summary.Rows.Where(row => !second.Elsewhere.ContainsKey(row.Number - 1)), row =>
            Assert.Equal(("Not tested", "Not reached"), (row.Swipe, row.Tab)));
        Assert.All(second.Input!.Findings.Where(finding => second.Kept.Contains(finding.ProposalIndex!.Value)), finding =>
            Assert.Equal("the Tab pass from the start of the screen ran to its end without reaching it", finding.TabReason));
        Assert.Contains($"{AndroidInvestigationSummary.SwipeMethod} and {AndroidInvestigationSummary.TabMethod}: {AndroidSegmentRuns.SwipeAndTab}",
            summary.Counts);
        Assert.Contains(summary.NeedsReview, group => group.Method == AndroidInvestigationSummary.ElsewhereGroup &&
            group.Targets.Any(target => target.Contains("Compare: the same target was seen more whole on segment 1", StringComparison.Ordinal)));
        // The target's details name the segment it was tested on, for each method, and say nothing so for a target tested here.
        Assert.Equal("Tested on segment 1, where the same target was seen more whole, so its results are given there.",
            AndroidInvestigationSummary.ElsewhereDetail(second.Elsewhere, compareRow.Number - 1));
        Assert.All(second.Kept, index => Assert.Null(AndroidInvestigationSummary.ElsewhereDetail(second.Elsewhere, index)));
        Assert.Null(AndroidInvestigationSummary.ElsewhereDetail(null, compareRow.Number - 1));
        var counted = summary.Rows.Count - second.Elsewhere.Count;
        Assert.Contains($"{AndroidInvestigationSummary.ExploreMethod}: ", summary.Counts.First(line =>
            line.StartsWith(AndroidInvestigationSummary.ExploreMethod, StringComparison.Ordinal)));
        Assert.EndsWith($" of {counted} reached.", summary.Counts.First(line => line.StartsWith(AndroidInvestigationSummary.ExploreMethod, StringComparison.Ordinal)));
        if (tapMoves != 0)
        {
            // The list was brought back to the segment before the next tap, the right way.
            Assert.Contains(visit.Segments[0].Input!.ListScrolling, note => note.Contains(
                "the recorder scrolled the mapped list back to where mapping read segment 2 with ", StringComparison.Ordinal));
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task ASegmentsTapsOnlyRunThatStopsBeforeItsFirstTapFinishesTheSegmentWithoutTappingItAgain()
    {
        // The first tap on a segment further down opens another app, which neither Back nor the first opening of the app
        // from its launcher entry leaves, so the segment's other taps are left for a later visit, once the tester has
        // brought the app back. On that visit, the run that sends only those taps stops before its first one, on
        // Android's report of a window added elsewhere as TalkBack is switched off for the taps. The segment is finished:
        // its direct touch pass is not left as a method to run later, which would send the tap that left again.
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { ItemPositions = true, ScrollEvents = true, EventPositions = true };
        var service = list.Build();
        var reopened = 0;
        var modes = new ModeRig { OnReopen = () => { if (++reopened > 1) list.Return(); } };
        var taps = new List<int>();
        int? leaving = null;
        var reported = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
            {
                if (kind == AndroidInvestigationInput.Tap)
                {
                    var item = (point.Y - ListBox.Top + list.Offset) / 50;
                    taps.Add(item);
                    if (list.Offset > 0 && leaving is null)
                    {
                        leaving = item;
                        list.Leave();
                    }
                }
                return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
            }, () => modes, _ => Task.CompletedTask, settleMotion: _ =>
            {
                list.Settle();
                return Task.CompletedTask;
            });
        modes.Switched = on =>
        {
            list.TouchExploration = on;
            if (!on && !reported && list.Rig.Markers.Any(marker => marker.Contains("remaining segments only", StringComparison.Ordinal)) &&
                list.Rig.Markers[^1].Contains(": started; ", StringComparison.Ordinal))
            {
                reported = true;
                list.Rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, windowChanges: 0x1, windowId: App.Id + 7,
                    package: "org.example.system");
            }
        };
        static IReadOnlyList<AndroidTreeNode> Targets(AndroidInteractionSnapshot snapshot) => snapshot.App.Items!.Nodes
            .Where(node => node.Text?.StartsWith("Item ", StringComparison.Ordinal) == true).ToArray();

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                var targets = Targets(snapshot);
                return Task.FromResult(new AndroidScreenDiscovery(targets.Select(node => Proposal(node.Text, node.Bounds)).ToArray(),
                    new("Fixture tree", targets.Select(Match).ToArray()), null));
            },
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree", proposals.Select(proposal =>
                Targets(snapshot).FirstOrDefault(node => node.Text == proposal.Label) is { } node ? Match(node) : NoMatch).ToArray())),
            (_, _) => { list.Return(); return Task.FromResult(true); }, list.Rig.Marker, null, token));

        var status = string.Join("\n", list.Rig.Markers);
        Assert.True(reported, status);
        Assert.NotNull(leaving);
        Assert.True(taps.Count(item => item == leaving) == 1, status);
        var visit = report.Screens.First(screen => screen.Segments.Count > 0);
        var stopped = Assert.Single(visit.Segments, segment => segment.Input?.Status.Contains("Android reported a window change",
            StringComparison.Ordinal) == true);
        Assert.True(stopped.Done, status);
        Assert.Equal(AndroidInvestigationPasses.None, stopped.PendingPasses);
        Assert.Empty(stopped.Pending);
    }

    /// <summary>
    /// Stage 3, steps 5 and 6: TalkBack swipe and Tab run once, from the start of the screen, scrolling the list as they go,
    /// and their stops are given to the targets of the segments further down: by the item's row in the list where Android
    /// gives it, or by words no other item of the mapped screen has. Where each item has the same button, as a "Read
    /// story" button, and Android gives no rows, a stop could be on another item's button, so it is not given to the
    /// target, which is unclear for the method.
    /// </summary>
    [Theory]
    [InlineData(false, false, null, "Reached", "its words and kind, which no other item of the mapped screen has")]
    [InlineData(false, true, null, "Reached", "its item's place in the list (row ")]
    [InlineData(false, true, "Read story", "Reached", "its item's place in the list (row ")]
    [InlineData(false, false, "Read story", "Unclear", null)]
    [InlineData(true, false, null, "Reached", "its words and kind, which no other item of the mapped screen has")]
    [InlineData(true, true, null, "Reached", "its item's place in the list (row ")]
    [InlineData(true, false, "Read story", "Unclear", null)]
    public async Task SwipeAndTabStopsFromTheStartAreGivenToTheTargetsOfLaterSegments(bool swipe, bool positions, string? button,
        string expected, string? how)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30)
        {
            ItemPositions = positions, ScrollEvents = positions, EventPositions = positions, Button = button, TalkBack = swipe
        };
        var service = list.Build();
        int sent = 0, at = -1;
        var modes = new ModeRig { Switched = on => list.TouchExploration = on };
        if (!swipe)
        {
            modes = new ModeRig { Switched = on => list.TouchExploration = on, OnTab = () => list.FocusOn(Math.Min(sent++, 29)) };
        }
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
                kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            !swipe ? null : (right, _, _) =>
            {
                sent++;
                if ((right && at < 29) || (!right && at > 0))
                {
                    list.FocusOn(at += right ? 1 : -1);
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            },
            settleMotion: _ =>
            {
                list.Settle();
                return Task.CompletedTask;
            });
        IReadOnlyList<AndroidTreeNode> Targets(AndroidInteractionSnapshot snapshot) => snapshot.App.Items!.Nodes
            .Where(node => button is null ? node.Text?.StartsWith("Item ", StringComparison.Ordinal) == true : node.Text == button).ToArray();
        if (swipe)
        {
            // The swipes go on from TalkBack's focus, on the first item.
            list.FocusOn(at = 0);
        }

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                var targets = Targets(snapshot);
                return Task.FromResult(new AndroidScreenDiscovery(targets.Select(node => Proposal(node.Text, node.Bounds)).ToArray(),
                    new("Fixture tree", targets.Select(Match).ToArray()), null));
            },
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree", proposals.Select(proposal =>
                Targets(snapshot).Where(node => node.Text == proposal.Label).ToArray() is { Length: > 0 } nodes ?
                    Match(nodes.MinBy(node => Math.Abs(node.Bounds.Top * 2 - proposal.NormalizedBox.Top))!) : NoMatch).ToArray())),
            (_, _) => Task.FromResult(false), list.Rig.Marker, null, token));

        var visit = Assert.Single(report.Screens);
        Assert.True(visit.Segments.Count > 1, $"{visit.Segments.Count} segments");
        Assert.True(sent > 25, $"{sent} swipes or keys");
        var later = visit.Segments.SelectMany(segment => segment.Input!.Findings.Where(finding =>
            segment.Kept.Contains(finding.ProposalIndex!.Value))).ToArray();
        Assert.NotEmpty(later);
        Assert.All(later, finding => Assert.Equal(expected,
            AndroidInvestigationSummary.Word(swipe ? finding.SwipeOutcome : finding.TabOutcome)));
        if (how is not null)
        {
            // Each target was given the stop on its own item: Tab key n reached item n, counted from 1, which is row n - 1,
            // and right swipe n, from the first item, reached item n + 1.
            Assert.All(later, finding =>
            {
                var line = Assert.Single(swipe ? finding.Swipe : finding.Tab);
                Assert.Contains("The stop is tied to this target by " + how, line);
                var key = int.Parse(System.Text.RegularExpressions.Regex.Match(line, swipe ? @"on swipe (\d+) \(right\)" : @"on Tab (\d+) ")
                    .Groups[1].Value);
                var item = positions ? int.Parse(System.Text.RegularExpressions.Regex.Match(line, @"\(row (\d+),").Groups[1].Value) + 1 :
                    int.Parse(finding.Item.Label[5..]);
                Assert.Equal(item, swipe ? key + 1 : key);
            });
        }
        else
        {
            Assert.All(later, finding => Assert.Contains("other items of the mapped screen have the same words and kind",
                swipe ? finding.SwipeReason : finding.TabReason));
        }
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

    [Theory]
    [InlineData(1, "The content moved: 1 item matched by Android's item positions shifted 300 pixels up.")]
    [InlineData(3, "The content moved: 3 items matched by Android's item positions shifted 300 pixels up.")]
    public void AStepSaysWhenItsItemsWereMatchedByAndroidsItemPositions(int matched, string expected)
    {
        var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled,
            0, -300, matched, 0, 4, 5, true) { ByPosition = true };
        var map = new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "the main scrolling container (ListView)", [], [step]);

        Assert.Contains(expected, Assert.Single(map.Lines()));
    }

    [Fact]
    public void AStepWithNoItemInViewWholeOnBothSidesSaysItsShiftIsNotKnown()
    {
        var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled,
            0, 0, 0, 9, 4, 5, true) { ByPosition = true };
        var map = new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "the main scrolling container (ListView)", [], [step]);

        Assert.Contains("The content moved: 9 new items by Android's item positions appeared, and no item was in view whole both " +
            "before and after, so how far it moved is not known.", Assert.Single(map.Lines()));
    }

    // Stage 3, step 6: testing a mapped screen whose list input scrolls.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InputThatScrollsTheMappedListGoesOnAndTheListIsScrolledBackBeforeTheNextPass(bool stuck)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.NotNull(map);
        Assert.True(map.Scrolls);
        Assert.Equal(0, list.Offset);
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                // The first key scrolls the list, as moving focus to an item past the bottom does.
                if (++tabs == 1)
                {
                    list.Move(200);
                    list.Stuck = stuck;
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.StartsWith("Tab 1 scrolled the mapped list (Android's scroll event ", Assert.Single(report.ListScrolling));
        Assert.DoesNotContain("Android reported an app view scrolling", report.Status);
        if (stuck)
        {
            Assert.Contains("the recorder could not return to the start", report.Status);
            Assert.Equal("Not run.", report.DirectTouch);
            Assert.Equal(200, list.Offset);
        }
        else
        {
            Assert.Equal("Investigation finished on the selected viewport.", report.Status);
            var note = Assert.Single(report.ListScrolling);
            Assert.Contains("Before direct touch, the recorder scrolled the mapped list back to the start with 1 input", note);
            Assert.EndsWith("not test evidence.", note);
            Assert.StartsWith("1 completed taps", report.DirectTouch);
            Assert.Equal(0, list.Offset);
        }
    }

    [Fact]
    public async Task OnAFeedJudgedToKeepLoadingTheTabPassEndsAtTheFirstItemMappingNeverSaw()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.LoadsMore, map!.End);
        Assert.Equal(0, list.Offset);
        var tabs = 0;
        var modes = new ModeRig { OnTab = () => list.FocusOn(tabs++) };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains("in an item of the mapped list that mapping never saw", report.Tab);
        Assert.Contains("so the pass ended there", report.Tab);
        // Every item the keys reached before it was one mapping saw, so the pass did not end early.
        Assert.True(tabs > 8, $"{tabs} keys");
        Assert.Contains("Before direct touch, the recorder scrolled the mapped list back", Assert.Single(report.ListScrolling));
        Assert.Equal(0, list.Offset);
    }

    /// <summary>
    /// On a feed judged to keep loading, the Tab pass scrolls the list to items mapping never saw. The stitched screen in
    /// the exploration's report holds that view too, as a segment testing found, placed against the screen as testing began
    /// or the view before it, and says so.
    /// </summary>
    [Fact]
    public async Task AViewTestingScrolledAFeedToPastWhatMappingSawIsStitchedOnToTheScreen()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var tabs = 0;
        var modes = new ModeRig { OnTab = () => list.FocusOn(tabs++) };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                var compare = snapshot.App.Items!.Nodes.Single(node => node.Text == "Compare");
                return Task.FromResult(new AndroidScreenDiscovery([Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]), null));
            },
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree",
                [Match(snapshot.App.Items!.Nodes.Single(node => node.Text == "Compare"))])),
            (_, _) => Task.FromResult(false), list.Rig.Marker, null, token));

        var map = Assert.IsType<AndroidScreenMap>(report.Screens[0].Map);
        Assert.Equal(AndroidMapEnd.LoadsMore, map.End);
        Assert.Contains("so the pass ended there", report.Screens[0].Input!.Tab);
        var stitch = Assert.IsType<AndroidScreenStitch>(map.Stitch);
        var found = stitch.Segments.Where(segment => segment.Found is not null).ToArray();
        Assert.NotEmpty(found);
        Assert.All(found, segment => Assert.StartsWith("Tab ", segment.Found!, StringComparison.Ordinal));
        Assert.All(found, segment => Assert.True(segment.Placed));
        Assert.Equal(map.Segments.Count + found.Length, stitch.Segments.Count);
        // The stitched tree reaches past every item mapping saw.
        var mapped = map.MappedItems.Count;
        Assert.True(stitch.Nodes.Count(node => node.Node.Text?.StartsWith("Item ", StringComparison.Ordinal) == true) > mapped,
            $"{mapped} mapped");
        Assert.True(stitch.Tested >= found.Length);
        Assert.Contains(stitch.Lines(), line => line.StartsWith($"Segment {found[0].Number} is a view testing scrolled the list to, the last " +
            $"tree read after {found[0].Found}: it is placed ", StringComparison.Ordinal));
        Assert.Contains(stitch.Lines(), line => line.StartsWith("Testing input scrolled the list to ", StringComparison.Ordinal));
        // Fix after run 154954: the summary's count agrees with the stitched screen's, naming the segments testing added.
        var placed = stitch.Segments.Count(segment => segment.Placed);
        Assert.Equal($"{map.Segments.Count} segments, and testing scrolled the list further, adding " +
            $"{(found.Length == 1 ? "1 segment" : $"{found.Length} segments")}, so the stitched screen has {placed} placed segments",
            map.SegmentCount);
        Assert.Equal($"{map.Segments.Count} segments", (map with { Stitch = AndroidScreenStitch.Build(map.Pieces, map.Axis) }).SegmentCount);
        // A segment that could not be placed is not counted in the stitched screen.
        var unplaced = stitch with
        {
            Segments = [.. stitch.Segments.Select(segment => segment.Number == 2 ? segment with { PlacedBy = AndroidSegmentPlacing.NotPlaced } : segment)]
        };
        Assert.EndsWith($"so the stitched screen has {placed - 1} placed segments", (map with { Stitch = unplaced }).SegmentCount);
    }

    /// <summary>
    /// A list whose labels come round, so mapping ended where a step brought, at positions not seen before, only words
    /// mapped already: each Tab moves input focus one
    /// item on. Every key before it reaches an item at a position mapping saw; the first at a position mapping never saw,
    /// with words it saw already, ends the pass, as further keys would reach only items with those words.
    /// </summary>
    [Fact]
    public async Task OnAListWhoseContentComesRoundTheTabPassEndsAtTheFirstItemPositionMappingNeverSaw()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 1_000_000, labels: 5) { ItemPositions = true, Rows = true };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.CameRound, map!.End);
        Assert.NotEmpty(map.MappedPlaces);
        var last = map.MappedPlaces.Max(place => place.Row);
        Assert.Equal(last + 1, map.MappedPlaces.Count);
        var tabs = 0;
        // A cap for the rig alone, so a pass that would not end stops on a key that moves nothing.
        var modes = new ModeRig { OnTab = () => list.FocusOn(Math.Min(tabs++, 200)) };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains($"Tab {last + 2} moved input focus to Item {(last + 1) % 5 + 1} ", report.Tab);
        Assert.Contains($"an item at Android's item position {last + 1} in the mapped list, which mapping never reached, with the " +
            "words of an item mapping saw at another position, on a list where ", report.Tab);
        Assert.Contains("on a list where a step brought, at positions in the list not mapped before, only items whose words were " +
            "mapped already.", report.Tab);
        Assert.Contains("so the pass ended there", report.Tab);
        Assert.Contains("(inference from the map and Android's item positions)", report.Tab);
        Assert.Equal(last + 2, tabs);
        Assert.Equal(0, list.Offset);
    }

    /// <summary>
    /// The same list with TalkBack: right swipes end at the first item position mapping never saw, and the left swipes go
    /// back to the starting focus.
    /// </summary>
    [Fact]
    public async Task OnAListWhoseContentComesRoundRightSwipesEndAtTheFirstItemPositionMappingNeverSaw()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 1_000_000, labels: 5) { ItemPositions = true, Rows = true, TalkBack = true };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        var last = map!.MappedPlaces.Max(place => place.Row);
        list.FocusOn(0);
        var current = service.Capture()!;
        var at = 0;
        var rights = 0;
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            (right, _, _) =>
            {
                rights += right ? 1 : 0;
                if ((right && at < 200) || (!right && at > 0))
                {
                    list.FocusOn(at += right ? 1 : -1);
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        Assert.Contains($"Swipe {last + 1} (right) reached Item {(last + 1) % 5 + 1} ", report.Swipe);
        Assert.Contains($"an item at Android's item position {last + 1} in the mapped list, which mapping never reached", report.Swipe);
        Assert.Contains("Right swipes on from there would reach only items with the words mapped already", report.Swipe);
        Assert.Equal(last + 1, rights);
        Assert.Equal(0, at);
    }

    /// <summary>
    /// A list whose labels come round, a pixel from where testing began once the first key moved it, so no stop has a
    /// starting item's bounds: each Tab is credited to the starting item at the same Android item position, so items whose
    /// labels show twice on the first screen are credited, and an item further on with the same label as a starting one is
    /// credited to none.
    /// </summary>
    [Fact]
    public async Task OnAListWhoseLabelsComeRoundTabStopsAreCreditedByAndroidsItemPositions()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 1_000_000, labels: 5) { ItemPositions = true, Rows = true };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (tabs == 0)
                {
                    list.Move(1);
                }
                list.FocusOn(++tabs);
            }
        };
        var (plan, rows) = WholeItems(current, list);
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        string[] Tabs(int row) => [.. report.Findings.Single(finding => finding.Item.NodeIndex == rows[row].Index).Tab
            .Where(line => line.Contains(" on Tab ", StringComparison.Ordinal))];
        // Mapping stepped five rows and three pixels and came round at row 12, so Tab 13 ends the pass.
        Assert.Equal(13, tabs);
        Assert.Contains("Tab 13 moved input focus to Item 4", report.Tab);
        Assert.Contains("which mapping never reached", report.Tab);
        // Item 2 shows on rows 1 and 6, Item 1 on rows 0 and 5; Item 4 only on row 3, and again on row 8.
        Assert.StartsWith("Matched Android node reached on Tab 1; ", Assert.Single(Tabs(1)));
        Assert.StartsWith("Matched Android node reached on Tab 6; ", Assert.Single(Tabs(6)));
        Assert.StartsWith("Matched Android node reached on Tab 5; ", Assert.Single(Tabs(5)));
        Assert.StartsWith("Matched Android node reached on Tab 3; ", Assert.Single(Tabs(3)));
        Assert.Empty(Tabs(0));
    }

    /// <summary>
    /// The same list with TalkBack: each right swipe is credited to the starting item at the same Android item position,
    /// not to a starting item with the same label.
    /// </summary>
    [Fact]
    public async Task OnAListWhoseLabelsComeRoundSwipeStopsAreCreditedByAndroidsItemPositions()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 1_000_000, labels: 5) { ItemPositions = true, Rows = true, TalkBack = true };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        list.FocusOn(0);
        var current = service.Capture()!;
        var at = 0;
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            (right, _, _) =>
            {
                if (right && at == 0)
                {
                    list.Move(1);
                }
                if (right || at > 0)
                {
                    list.FocusOn(at += right ? 1 : -1);
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, settleMotion: _ => Task.CompletedTask);
        var (plan, rows) = WholeItems(current, list);

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        string[] Rights(int row) => [.. report.Findings.Single(finding => finding.Item.NodeIndex == rows[row].Index).Swipe
            .Where(line => line.Contains(" (right); ", StringComparison.Ordinal))];
        Assert.StartsWith("Matched Android node reached on swipe 1 (right); ", Assert.Single(Rights(1)));
        Assert.StartsWith("Matched Android node reached on swipe 5 (right); ", Assert.Single(Rights(5)));
        Assert.StartsWith("Matched Android node reached on swipe 6 (right); ", Assert.Single(Rights(6)));
        Assert.StartsWith("Matched Android node reached on swipe 3 (right); ", Assert.Single(Rights(3)));
    }

    /// <summary>
    /// The same list with TalkBack, the swipes starting from the last item in view: the first right swipe scrolls the list
    /// on, and the right swipes end where mapping stopped. Going back, an item whose label shows only once on the screen
    /// of the moment is not taken for the item further along with that label that a left swipe reached earlier, so the
    /// left swipes go on to the list's first item and each starting item is credited to a left swipe.
    /// </summary>
    [Fact]
    public async Task OnAListWhoseLabelsComeRoundLeftSwipesAreNotEndedByLabelsReachedFurtherAlong()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 1_000_000, labels: 7) { ItemPositions = true, Rows = true, TalkBack = true };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        var last = map!.MappedPlaces.Max(place => place.Row);
        list.FocusOn(6);
        var current = service.Capture()!;
        var at = 6;
        var lowest = at;
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            (right, _, _) =>
            {
                if ((right && at < 200) || (!right && at > 0))
                {
                    list.FocusOn(at += right ? 1 : -1);
                    lowest = Math.Min(lowest, at);
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, settleMotion: _ => Task.CompletedTask);
        var (plan, rows) = WholeItems(current, list);

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        string[] Lefts(int row) => [.. report.Findings.Single(finding => finding.Item.NodeIndex == rows[row].Index).Swipe
            .Where(line => line.Contains(" (left); ", StringComparison.Ordinal))];
        // Mapping stepped five rows and three pixels and came round at row 12, where the right swipes end.
        Assert.Equal(12, last);
        Assert.Equal(0, lowest);
        for (var row = 0; row < 6; row++)
        {
            Assert.StartsWith("Matched Android node reached on swipe ", Assert.Single(Lefts(row)));
        }
    }

    /// <summary>
    /// An app that numbers the rows it shows: mapping did not trust the positions, so a stop is not credited by them. The
    /// first key scrolls the list six rows and a pixel, so the row on screen of the item focused, Item 2, is the one Item 2
    /// had at the start, while the item is another; Item 2 shows twice on the first screen, so its words do not say which.
    /// </summary>
    [Fact]
    public async Task ItemPositionsMappingDidNotTrustDoNotCreditStops()
    {
        var token = TestContext.Current.CancellationToken;
        // Six labels, so the labels do not come round in the five rows a measured drag steps the list: each row on screen
        // shows other words after a step, which shows the positions do not follow the items.
        var list = new ScrollingList(items: 1_000_000, labels: 6) { ItemPositions = true, PositionsOnScreen = true, Rows = true };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Empty(map!.MappedPlaces);
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (tabs++ == 0)
                {
                    list.Move(301);
                }
                list.FocusOn(6 + tabs);
            }
        };
        var (plan, rows) = WholeItems(current, list);
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.DoesNotContain(report.Findings.SelectMany(finding => finding.Tab), line => line.Contains(" on Tab 1; ", StringComparison.Ordinal));
    }

    /// <summary>
    /// An app that numbers the rows it shows, not its items: the same position comes with other words as the list moves,
    /// so the positions do not follow the items and are not used, and the Tab pass is not ended by them.
    /// </summary>
    [Fact]
    public async Task ItemPositionsThatDoNotFollowTheItemsDoNotEndTheTabPass()
    {
        var token = TestContext.Current.CancellationToken;
        // Six labels, so the labels do not come round in the five rows a measured drag steps the list: each row on screen
        // shows other words after a step, which shows the positions do not follow the items.
        var list = new ScrollingList(items: 1_000_000, labels: 6) { ItemPositions = true, PositionsOnScreen = true, Rows = true };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Empty(map!.MappedPlaces);
        var tabs = 0;
        var modes = new ModeRig { OnTab = () => list.FocusOn(Math.Min(tabs++, 40)) };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        Assert.DoesNotContain("which mapping never reached", report.Tab);
        Assert.DoesNotContain("so the pass ended there", report.Tab);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async Task AScrollEventFromTheMappedListCountsAsAScrollOnlyWhenATreeReadAfterItShowsTheItemsMoved(bool treesBefore, bool requests)
    {
        // Tab keys move focus through the items in view, and the list sends a scroll event each time though nothing moved,
        // as Android's list view does when it lays out its rows again; later keys reach items past the bottom and scroll it.
        // With treesBefore, every tree the phone sends by itself was read before the event; with requests, the recorder can
        // ask for a fresh read, which starts after it.
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true, LaysOutOnFocus = true, TreesBeforeEvents = treesBefore,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.LoadsMore, map!.End);
        var asked = 0;
        if (requests)
        {
            service.ConfigureTreeRequests(_ =>
            {
                asked++;
                list.Reread();
                return Task.CompletedTask;
            });
        }
        var tabs = 0;
        var modes = new ModeRig { OnTab = () => list.FocusOn(tabs++) };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        var episode = Assert.Single(report.ListScrolling, note => note.Contains("scrolled the mapped list (Android's scroll event"));
        if (treesBefore && !requests)
        {
            // A tree read before the event cannot show the list unmoved, and no fresh read could be asked for, so the
            // event counts as a scroll.
            Assert.StartsWith("From Tab 1 to ", episode);
            Assert.DoesNotContain(report.ListScrolling, note => note.Contains("not taken as scrolls"));
        }
        else
        {
            Assert.StartsWith("From Tab ", episode);
            Assert.DoesNotContain("From Tab 1 to ", episode);
            var still = Assert.Single(report.ListScrolling, note => note.Contains("not taken as scrolls"));
            Assert.Matches(@"^\d+ of Android's scroll events, event \d+ first, came from the mapped list with no scroll distance, and a " +
                "tree read after each showed the list's items where they were, so they were not taken as scrolls and the list's " +
                @"area stayed in the screen-change check \(observation from the events and the tree\)\.$", still);
        }
        Assert.Equal(treesBefore && requests, asked > 0);
    }

    [Fact]
    public async Task TheRecordersScrollBackToTheStartOfTheMappedListIsNotTakenForVideoOrAnimation()
    {
        // Tab keys scroll the list, and the recorder scrolls it back to the start before direct touch. Its scroll bar still
        // shows at the list's edge once it is back, as Android's lists show theirs for a while after they moved.
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true, Timed = true, ScrollBar = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.LoadsMore, map!.End);
        // The phone shows the screen still for a while after mapping, as while the model is asked about it.
        list.Still(15);
        current = service.Capture()!;
        var tabs = 0;
        var modes = new ModeRig { OnTab = () => list.FocusOn(tabs++) };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains(report.ListScrolling, note => note.Contains("Before direct touch, the recorder scrolled the mapped list back"));
        Assert.Null(report.MotionNotice);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TabStopsWithTheSameWordsInDifferentItemsOfAScrollingListAreToldApartByTheirItem(bool positions)
    {
        // Each item holds a "Read story" button. The keys scroll the list, so later items' buttons come to the very place on
        // screen an earlier one had: they are new stops, not one already reached. The items are told apart by Android's
        // item positions or, where it gives none, by their own words.
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { Button = "Read story", ItemPositions = positions, ScrollEvents = true };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(0, list.Offset);
        var tabs = 0;
        var modes = new ModeRig { OnTab = () => list.FocusOn(tabs++ % 30) };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        // Every item's button was a stop of its own: the first stop already reached was the first item's, once the keys
        // came round to it.
        Assert.Contains("30 items verified.", report.Tab);
        var first = report.Tab!.IndexOf(", a stop already reached", StringComparison.Ordinal);
        Assert.True(first < 0 || report.Tab[..first].EndsWith("After Tab 31, input focus was on Read story (Button)", StringComparison.Ordinal),
            report.Tab);
        Assert.Contains("A previous stop was revisited.", report.Tab);
        // Coming round to the first item, the key itself scrolled the list back to it: the order went round once, and the
        // keys did not go on for another round.
        Assert.Contains("31 Tab keys sent;", report.Tab);
        Assert.Contains("the key scrolled the mapped list back to the earlier stop, which came into view above or to the left of the " +
            "place the other had (observation from Android's scroll event", report.Tab);
        Assert.DoesNotContain("was not taken as the end of the traversal", report.Tab);
        Assert.DoesNotContain("changes by itself", report.Tab);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Read story")]
    public async Task ATabStopOnAnotherItemThatScrolledToATargetsPlaceIsNotCreditedToTheTarget(string? button)
    {
        // The keys go past "Item 7" and on down the list, which scrolls by whole items, so "Item 9" and later items come
        // to the very place "Item 7" had. Android gives no item positions, and "Item 9" was not in the starting tree, so
        // only its place could tie it to a target; with a "Read story" button in each item, the later buttons have the
        // target's words and its very place. Once the list's content has moved, a place says nothing of which item is
        // there.
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { ScrollEvents = true, Button = button };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        var order = Enumerable.Range(0, 30).Where(item => item != 6).ToArray();
        var tabs = 0;
        var modes = new ModeRig { OnTab = () => list.FocusOn(order[tabs++ % order.Length]) };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var item = current.App.Items!.Nodes.Single(node => node.Text == "Item 7");
        var target = button is null ? item : current.App.Items.Nodes.Single(node => node.Parent == item.Index && node.Text == button);
        var plan = AndroidProposalInputPlan.Build(current, [Proposal(target.Text, target.Bounds)], new("Fixture tree", [Match(target)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        var finding = Assert.Single(report.Findings);
        Assert.True(finding.TabOutcome != AndroidReachOutcome.Reached, string.Join(" | ", finding.Tab));
        // Every item but "Item 7" was a stop of its own, and the keys went round the order once.
        Assert.Contains("29 items verified.", report.Tab, StringComparison.Ordinal);
        Assert.Contains("30 Tab keys sent;", report.Tab, StringComparison.Ordinal);
        Assert.Contains("the key scrolled the mapped list back to the earlier stop", report.Tab, StringComparison.Ordinal);
        Assert.DoesNotContain("was not taken as the end of the traversal", report.Tab, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEarlierStopShownByAListThatJumpedBackWithNoScrollFromTheKeyIsNotTakenAsTheOrderGoingRound()
    {
        // At Tab 30 the list's content goes back to its start with no scroll event, as an app that replaces its list's
        // content does, and input focus is on the first item. The scroll events seen were from earlier keys, so this key
        // is not shown to have scrolled the list back: the keys go on, as when a slide takes the focused item away.
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { ScrollEvents = true };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (tabs++ % 30 == 29)
                {
                    list.Offset = 0;
                }
                list.FocusOn(tabs % 30 == 0 ? 0 : tabs - 1);
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        Assert.Contains("was not taken as the end of the traversal", report.Tab, StringComparison.Ordinal);
        Assert.DoesNotContain("the key scrolled the mapped list back to the earlier stop", report.Tab, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0, 100, 50, 0, 60, 100, 110, true)]
    [InlineData(0, 0, 100, 50, 110, 0, 210, 50, true)]
    [InlineData(0, 60, 100, 110, 0, 0, 100, 50, false)]
    [InlineData(110, 0, 210, 50, 0, 0, 100, 50, false)]
    [InlineData(0, 0, 100, 50, 0, 30, 100, 80, false)]
    [InlineData(0, 0, 100, 50, 110, 60, 210, 110, true)]
    [InlineData(0, 60, 100, 110, 110, 0, 210, 50, false)]
    public void AStopComesBeforeAnotherWhenItLiesWhollyAboveItOrBesideItOnItsLeft(int left, int top, int right, int bottom,
        int otherLeft, int otherTop, int otherRight, int otherBottom, bool earlier)
    {
        // A list of rows brings an earlier item in above; a list of columns, beside it on its left.
        Assert.Equal(earlier, AndroidInteractionExploration.Earlier(new(left, top, right, bottom),
            new(otherLeft, otherTop, otherRight, otherBottom)));
    }

    [Fact]
    public async Task ATabThatGoesBackToAStopShownAllAlongAsTheListMovesOnIsNotTakenAsTheOrderGoingRound()
    {
        // The list moves back by itself as Tab 16 is sent, taking the item Tab 15 reached off the bottom of the screen, and
        // input focus goes back to an item above it that was shown all along. The key brought no stop into view, so this
        // is not the Tab order going round: as when a slide takes the focused item away, the keys go on.
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { ScrollEvents = true };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs == 16)
                {
                    list.Move(-100);
                    list.FocusOn(9);
                }
                else
                {
                    list.FocusOn(Math.Min(tabs < 16 ? tabs - 1 : tabs - 2, 29));
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        Assert.Contains("After Tab 16, input focus was on Item 10 (item), a stop already reached, while Item 15 (item), reached on " +
            "Tab 15, was no longer shown", report.Tab, StringComparison.Ordinal);
        Assert.Contains("was not taken as the end of the traversal", report.Tab, StringComparison.Ordinal);
        Assert.DoesNotContain("the key scrolled the mapped list back to the earlier stop", report.Tab, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnAFeedJudgedToKeepLoadingRightSwipesEndAtTheFirstItemMappingNeverSawAndLeftSwipesGoBack()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true, TalkBack = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.LoadsMore, map!.End);
        // TalkBack's focus starts on the first item.
        list.FocusOn(0);
        var current = service.Capture()!;
        var at = 0;
        var rights = 0;
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            (right, _, _) =>
            {
                rights += right ? 1 : 0;
                if (right || at > 0)
                {
                    list.FocusOn(at += right ? 1 : -1);
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Contains("in an item of the mapped list that mapping never saw", report.Swipe);
        Assert.Contains("Right swipes on from there would reach only more items of the kinds mapped already", report.Swipe);
        Assert.True(rights > 8, $"{rights} right swipes");
        // The left swipes went back to the first item, the starting focus.
        Assert.Equal(0, at);
        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        // The left swipes scrolled the list back themselves, so the recorder sent nothing more.
        var note = Assert.Single(report.ListScrolling);
        Assert.StartsWith("From TalkBack swipe ", note);
        Assert.Contains("Before keyboard testing, the items shown at the start of testing were back where they were, so the recorder " +
            "sent no input to scroll the list back", note);
        Assert.Equal(0, list.Offset);
    }

    /// <summary>
    /// Fix after run 112844: right swipes that end in a feed judged to keep loading never reach a target after the list in
    /// TalkBack's order, so once the pass is over, the target, shown on screen, is checked as one on a slide is: Explore by
    /// Touch on it, a swipe left to the stop before it, and a swipe right back, which credits it.
    /// </summary>
    [Fact]
    public async Task OnAFeedJudgedToKeepLoadingATargetAfterTheListTheRightSwipesNeverReachedIsCheckedByExploreByTouchAndASwipeBack()
    {
        var token = TestContext.Current.CancellationToken;
        // Android gives each item its position, so a stop on another item scrolled into the second item's place is not
        // taken for it.
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true, ItemPositions = true, TalkBack = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.LoadsMore, map!.End);
        list.FocusOn(0);
        var current = service.Capture()!;
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var (at, rights, checks) = (0, 0, 0);
        var fromCompare = false;
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            // Explore by Touch puts TalkBack's focus on the button once the swipes have begun, so the pass before them
            // leaves the swipes' start where it was.
            if (kind == AndroidInvestigationInput.Explore && rights > 0 && point.X >= compare.Bounds.Left && point.X < compare.Bounds.Right &&
                point.Y >= compare.Bounds.Top && point.Y < compare.Bounds.Bottom)
            {
                checks++;
                list.Rig.Event(AndroidInteractionExploration.ExploreStart, null, Started + 5_000_000);
                list.FocusCompare();
                list.Rig.Event(AndroidInteractionExploration.ExploreEnd, null, Started + 20_000_000);
                list.Reread();
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask,
            (right, _, _) =>
            {
                if (list.OnCompare)
                {
                    // The button comes after the list: a swipe left from it goes to the last item in view whole.
                    if (!right)
                    {
                        fromCompare = true;
                        list.FocusOn(list.Offset / 50 + 6);
                    }
                }
                else if (right && fromCompare)
                {
                    fromCompare = false;
                    list.FocusCompare();
                }
                else
                {
                    rights += right ? 1 : 0;
                    if (right || at > 0)
                    {
                        // TalkBack passes over the second item, so a target in the list goes unreached too; it is in the
                        // list, not after it, so it is not checked after the pass.
                        at += right ? 1 : -1;
                        at += at == 1 ? (right ? 1 : -1) : 0;
                        list.FocusOn(at);
                    }
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, settleMotion: _ => Task.CompletedTask);
        var skipped = current.App.Items!.Nodes.Single(node => node.Text == "Item 2");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds), Proposal("Item 2", skipped.Bounds)],
            new("Fixture tree", [Match(compare), Match(skipped)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Contains("in an item of the mapped list that mapping never saw", report.Swipe);
        Assert.Equal(1, checks);
        Assert.Contains("The one target outside the list that the swipes did not reach was checked after the pass by Explore by Touch, a swipe left and a " +
            "swipe right back, and was reached by that swipe right; see its details.", report.Swipe);
        var target = report.Findings.Single(finding => finding.Item.Label == "Compare");
        Assert.Equal(AndroidReachOutcome.Reached, target.SwipeOutcome);
        var inList = report.Findings.Single(finding => finding.Item.Label == "Item 2");
        Assert.Equal(AndroidReachOutcome.NotReached, inList.SwipeOutcome);
        Assert.DoesNotContain(inList.Swipe, line => line.StartsWith("Checked after the pass", StringComparison.Ordinal));
        Assert.Contains(target.Swipe, line => line.StartsWith("Checked after the pass, as the right swipes ended in a list mapping judged " +
            "to keep loading more before reaching it: Explore by Touch at (", StringComparison.Ordinal) &&
            line.Contains("and a swipe right moved it back to the matched Android node", StringComparison.Ordinal));
        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
    }

    /// <summary>
    /// Fix after run 182457: the swipes began on a target after a feed judged to keep loading, so the first swipe right gave
    /// no stop, the left swipes went back through the list, and the right swipes, going back to the start, ended past the
    /// mapped part of the list. The summary says they ended in the list before they could come back to the starting focus,
    /// not that they did not return to it, and does not say that no swipe reached it, as the check after the pass does.
    /// </summary>
    [Fact]
    public async Task RightSwipesThatEndInAFeedBeforeComingBackToTheStartingFocusSayThatAndTheCheckAfterThePassReachesIt()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true, ItemPositions = true, TalkBack = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.LoadsMore, map!.End);
        list.FocusCompare();
        var current = service.Capture()!;
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var (at, rights, checks) = (0, 0, 0);
        var fromCompare = false;
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Explore && rights > 1 && point.X >= compare.Bounds.Left && point.X < compare.Bounds.Right &&
                point.Y >= compare.Bounds.Top && point.Y < compare.Bounds.Bottom)
            {
                checks++;
                list.Rig.Event(AndroidInteractionExploration.ExploreStart, null, Started + 5_000_000);
                list.FocusCompare();
                list.Rig.Event(AndroidInteractionExploration.ExploreEnd, null, Started + 20_000_000);
                list.Reread();
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask,
            (right, _, _) =>
            {
                rights += right ? 1 : 0;
                if (list.OnCompare)
                {
                    // The button is last in TalkBack's order: a swipe right from it gives no stop, and a swipe left goes
                    // to the last item in view whole.
                    if (!right)
                    {
                        fromCompare = true;
                        at = list.Offset / 50 + 6;
                        list.FocusOn(at);
                    }
                }
                else if (right && fromCompare && checks > 0)
                {
                    fromCompare = false;
                    list.FocusCompare();
                }
                else if (right || at > 0)
                {
                    at += right ? 1 : -1;
                    list.FocusOn(at);
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, settleMotion: _ => Task.CompletedTask);
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Contains("in an item of the mapped list that mapping never saw", report.Swipe);
        Assert.Matches(@"The left swipes ended without reaching the starting TalkBack focus, Compare \(\w+\), and the right swipes ended " +
            @"in the list, as said, before they could come back to it\.", report.Swipe);
        Assert.DoesNotContain("did not return to it", report.Swipe);
        Assert.DoesNotContain("no swipe reached it", report.Swipe);
        Assert.DoesNotContain("This is not proof of a traversal boundary", report.Swipe);
        Assert.Equal(1, checks);
        Assert.Contains("The one target outside the list that the swipes did not reach was checked after the pass by Explore by Touch, " +
            "a swipe left and a swipe right back, and was reached by that swipe right; see its details.", report.Swipe);
        Assert.Equal(AndroidReachOutcome.Reached, report.Findings.Single(finding => finding.Item.Label == "Compare").SwipeOutcome);
        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
    }

    /// <summary>
    /// Fix after run 165735: a swipe right moved TalkBack's focus to the next stop, the list's content then changed, as a
    /// feed's does when it loads more items, and Android's next focus event put the focus back where it was before the swipe,
    /// so the tree read after it showed no move. The swipe's stop is counted and the swipes go on from where the focus was
    /// put back, so they still reach past the mapped part and the target after the list is checked after the pass. When the
    /// same undone move comes again on a stop already reached, the swipe brought no new stop, so the right swipes end there
    /// rather than going round it. With no content change between the two focus events, nothing shows the app laid its
    /// content out again, so the swipe is not counted as reaching the first.
    /// </summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task ASwipeWhoseMoveTheAppUndidAfterItsContentChangedIsCountedAndTheSwipesGoOnFromWhereTheFocusWasPutBack(bool repeats,
        bool changes)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true, ItemPositions = true, TalkBack = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.LoadsMore, map!.End);
        list.FocusOn(0);
        var current = service.Capture()!;
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var (at, rights, checks, undone) = (0, 0, 0, 0);
        var fromCompare = false;
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Explore && rights > 0 && point.X >= compare.Bounds.Left && point.X < compare.Bounds.Right &&
                point.Y >= compare.Bounds.Top && point.Y < compare.Bounds.Bottom)
            {
                checks++;
                list.Rig.Event(AndroidInteractionExploration.ExploreStart, null, Started + 5_000_000);
                list.FocusCompare();
                list.Rig.Event(AndroidInteractionExploration.ExploreEnd, null, Started + 20_000_000);
                list.Reread();
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask,
            (right, _, _) =>
            {
                if (list.OnCompare)
                {
                    if (!right)
                    {
                        fromCompare = true;
                        list.FocusOn(list.Offset / 50 + 6);
                    }
                }
                else if (right && fromCompare)
                {
                    fromCompare = false;
                    list.FocusCompare();
                }
                else
                {
                    rights += right ? 1 : 0;
                    if (right && at == 3 && (repeats || undone == 0))
                    {
                        // The swipe moves the focus to the next item, the list's content changes, and the focus goes back.
                        undone++;
                        list.FocusOn(4);
                        if (changes)
                        {
                            list.Rig.Event(AndroidTalkBackSignals.ContentChanged, Node(1, ListBox) with { ClassName = "android.widget.ListView" },
                                Started + 10_000_000, contentChanges: 1);
                        }
                        list.FocusOn(3);
                    }
                    else if (right || at > 0)
                    {
                        at += right ? 1 : -1;
                        list.FocusOn(at);
                    }
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, settleMotion: _ => Task.CompletedTask);
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        var target = report.Findings.Single(finding => finding.Item.Label == "Compare");
        if (!changes)
        {
            Assert.DoesNotContain("moved TalkBack's focus to Item 5", report.Swipe);
            Assert.DoesNotContain("in an item of the mapped list that mapping never saw", report.Swipe);
            Assert.Equal(0, checks);
            Assert.Equal(AndroidReachOutcome.NotReached, target.SwipeOutcome);
            return;
        }
        Assert.Matches(@"Swipe \d+ \(right\) moved TalkBack's focus to Item 5 \(\w+\) \(event \d+\), and after the screen's content " +
            @"changed \(event \d+\), Android's next focus event put it back on Item 4 \(\w+\), where it was before the swipe \(event \d+, " +
            @"tree \d+\) \(observation from the events and the tree\)\. The app moved the focus back as it laid out its content again", report.Swipe);
        if (repeats)
        {
            Assert.Equal(2, undone);
            Assert.Contains("That was a stop these swipes had reached already, so the swipe brought no new stop and the right swipes " +
                "ended there.", report.Swipe);
            Assert.DoesNotContain("in an item of the mapped list that mapping never saw", report.Swipe);
            Assert.Equal(0, checks);
            Assert.Equal(AndroidReachOutcome.NotReached, target.SwipeOutcome);
        }
        else
        {
            Assert.Equal(1, undone);
            Assert.Contains("The swipes went on from there, passing again the stops after it.", report.Swipe);
            Assert.Contains("in an item of the mapped list that mapping never saw", report.Swipe);
            Assert.Equal(1, checks);
            Assert.Contains("The one target outside the list that the swipes did not reach was checked after the pass by Explore by Touch, " +
                "a swipe left and a swipe right back, and was reached by that swipe right; see its details.", report.Swipe);
            Assert.Equal(AndroidReachOutcome.Reached, target.SwipeOutcome);
        }
        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
    }

    /// <summary>
    /// Fix after run 124852: Tab keys that end in a feed judged to keep loading never reach a target after the list that
    /// can take input focus, so after the pass, with the list back at its start, Shift+Tab keys go back round the Tab order
    /// to its end. The target is reached when they reach it; not reached when they come back to the stops the Tab pass
    /// reached without it; and not tested by Tab, with the reason, when the phone cannot send Shift+Tab or the keys move
    /// forwards, as when the phone takes no notice of Shift.
    /// </summary>
    [Theory]
    [InlineData("reached")]
    [InlineData("round")]
    [InlineData("unsupported")]
    [InlineData("forwards")]
    [InlineData("through the list")]
    [InlineData("not focusable")]
    [InlineData("held")]
    [InlineData("never moved")]
    public async Task OnAFeedJudgedToKeepLoadingAFocusableTargetAfterTheListTheTabKeysNeverReachedIsCheckedByShiftTab(string sweep)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true, CompareFocusable = sweep != "not focusable",
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.LoadsMore, map!.End);
        var tabs = 0;
        // Each Shift+Tab key's stop: the first stop of the Tab order, then the end of the order or, for "round", the last item
        // in view whole, a stop the Tab pass reached; for "forwards", the stop after the first, as Tab gives.
        var shifts = new Queue<Action>(sweep switch
        {
            "reached" => [() => list.FocusOn(0), list.FocusCompare, () => list.FocusOn(6)],
            "round" => [() => list.FocusOn(0), () => list.FocusOn(6)],
            "forwards" => [() => list.FocusOn(0), () => list.FocusOn(1)],
            // An item past the last one the Tab pass reached: the keys were moving through the list, not round the order.
            "through the list" => [() => list.FocusOn(tabs + 1)],
            // Fix after run 154954: a list that keeps Shift+Tab to itself moves up through its items, and at its first item
            // takes input focus and hands it straight back, so focus stays where it was, key after key.
            "held" => [() => list.FocusOn(3), () => list.FocusOn(0), () => list.FocusOn(0), () => list.FocusOn(0)],
            // Keys that never gave a stop say nothing of the app: the first key's tree shows focus with no focus event.
            "never moved" => [() => { list.Focus = 0; list.Reread(); }, () => list.FocusOn(0), () => list.FocusOn(0)],
            _ => Array.Empty<Action>()
        });
        // How far down the list was when the Tab keys left it, and when each Shift+Tab key was sent.
        var (tabbedTo, shiftedAt) = (0, new List<int>());
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                list.FocusOn(tabs++);
                tabbedTo = list.Offset;
            },
            OnShiftTab = () =>
            {
                shiftedAt.Add(list.Offset);
                if (shifts.TryDequeue(out var next))
                {
                    next();
                }
            },
            ShiftTabUnsupported = sweep == "unsupported" ? "the phone's Android (API level 32) sends a key combination with no Shift " +
                "state on the Tab key, as Android does before Android 13, so Shift+Tab was not sent" : null
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains("in an item of the mapped list that mapping never saw", report.Tab);
        var target = Assert.Single(report.Findings);
        if (sweep is not ("not focusable" or "unsupported"))
        {
            // The Tab keys left the list scrolled down, and it was put back at its start before the first Shift+Tab key, as
            // the keys go back round from the start of the Tab order.
            Assert.True(tabbedTo > 0, $"The Tab keys left the list at {tabbedTo}.");
            Assert.Equal(0, shiftedAt[0]);
        }
        var gap = "the Tab keys ended in a list mapping judged to keep loading more before reaching it";
        var keys = "Shift+Tab keys sent with the list back at its start, to go back through the Tab order";
        if (sweep is not ("not focusable" or "unsupported"))
        {
            // Going round is not stated as fact: the summary says why it may not happen and lists each key's stop.
            Assert.DoesNotContain("round from its start to its end", report.Tab);
            Assert.Contains("Where Android's own focus search moves input focus, Shift+Tab from the first stop goes round to the last " +
                "(from Android's source), but a view can handle the key itself, as a list does by moving its selection, so whether the " +
                "keys went round is judged from their stops: Shift+Tab 1 ", report.Tab);
            Assert.Contains(" (observation from the events and trees). The keys ended when ", report.Tab);
        }
        switch (sweep)
        {
            case "not focusable":
                // A control Android reports cannot take input focus is not one the Tab keys could reach anywhere, so no
                // Shift+Tab key is sent for it, and the list is not given as the reason.
                Assert.Equal(0, modes.ShiftTabs);
                Assert.DoesNotContain("Shift+Tab", report.Tab);
                Assert.DoesNotContain("list", target.TabReason ?? "");
                break;
            case "reached":
                Assert.Equal(2, modes.ShiftTabs);
                Assert.Equal(AndroidReachOutcome.Reached, target.TabOutcome);
                Assert.Contains(target.Tab, line => line.StartsWith($"Checked after the pass, as {gap}: the matched Android node was reached on Shift+Tab 2, one of the " +
                    $"{keys}; input focus (event ", StringComparison.Ordinal));
                Assert.Contains("The one target outside the list that Android reports can take input focus, and that the keys did not reach, " +
                    $"was checked after the pass by 2 {keys}. ", report.Tab);
                Assert.Contains("The keys ended when every target checked was reached: 1 reached; see each target's details.", report.Tab);
                break;
            case "round":
                Assert.Equal(2, modes.ShiftTabs);
                Assert.Equal(AndroidReachOutcome.NotReached, target.TabOutcome);
                Assert.Null(target.TabReason);
                Assert.Contains(target.Tab, line => line.StartsWith($"Checked after the pass, as {gap}: the {keys}, went round, from the " +
                    "start of the Tab order to its end (inference from the keys' stops), and on until Shift+Tab 2 went back to ",
                    StringComparison.Ordinal) && line.EndsWith(", a stop the Tab pass had reached, in the list, " +
                    "without reaching it, so it is in neither part of the Tab order outside the list (inference from the keys' stops).",
                    StringComparison.Ordinal));
                Assert.Contains(": 0 reached, and 1 not reached, as the keys went round all of the Tab order outside the list (inference " +
                    "from the keys' stops); see each target's details.", report.Tab);
                break;
            case "unsupported":
                Assert.Equal(0, modes.ShiftTabs);
                Assert.Equal(AndroidReachOutcome.NotRun, target.TabOutcome);
                Assert.Equal($"{gap}, and the phone's Android (API level 32) sends a key combination with no Shift state on the Tab key, " +
                    "as Android does before Android 13, so Shift+Tab was not sent", target.TabReason);
                Assert.Contains("and that the keys did not reach, was not tested by Tab, as the phone's Android (API level 32)", report.Tab);
                break;
            case "forwards":
                Assert.Equal(2, modes.ShiftTabs);
                Assert.Equal(AndroidReachOutcome.NotRun, target.TabOutcome);
                Assert.StartsWith($"{gap}, and the {keys}, did not reach it before Shift+Tab 2 moved input focus forwards, to ", target.TabReason);
                Assert.EndsWith(", the stop after the one before it in the order the Tab pass found, as Tab does", target.TabReason);
                Assert.Contains("and 1 not tested by Tab, as the keys ended before going round all of the Tab order outside the list", report.Tab);
                break;
            case "held":
                Assert.Equal(4, modes.ShiftTabs);
                Assert.Equal(AndroidReachOutcome.NotReached, target.TabOutcome);
                Assert.Null(target.TabReason);
                Assert.Contains(": Shift+Tab 1 moved input focus to Item 4 (", report.Tab);
                Assert.Contains("; Shift+Tab 2 moved input focus to Item 1 (", report.Tab);
                Assert.Matches(@"; Shift\+Tab 3 left input focus on Item 1 \(\w+\), where it was before the key \(tree \d+\), after " +
                    @"Android's input-focus events on Item 1 \(\w+\) \(event \d+\); Shift\+Tab 4 left input focus on Item 1", report.Tab);
                Assert.Contains("The keys ended when Shift+Tab 3 and Shift+Tab 4 each left input focus on Item 1", report.Tab);
                Assert.Contains("where it was before them, so the keys could not go back past it: 0 reached, and 1 not reached, as Shift+Tab " +
                    "could not go back past Item 1", report.Tab);
                Assert.Contains(target.Tab, line => line.StartsWith($"Checked after the pass, as {gap}: the {keys}, did not reach it before " +
                    "Shift+Tab 3 and Shift+Tab 4 each left input focus on Item 1", StringComparison.Ordinal) && line.EndsWith(
                    "so the keys could not go back past it (observation from the trees). With the Tab keys going on through the list and " +
                    "Shift+Tab held there, keys from the list reached it in neither direction, so it may not be reachable by keyboard " +
                    "(inference from the keys' stops).", StringComparison.Ordinal));
                break;
            case "never moved":
                Assert.Equal(AndroidReachOutcome.NotRun, target.TabOutcome);
                Assert.Equal(3, modes.ShiftTabs);
                Assert.Contains(": Shift+Tab 1 established no input-focus or list-selection stop (tree ", report.Tab);
                Assert.EndsWith("Shift+Tab 2 and Shift+Tab 3 each left input focus on Item 1 (item), where it was before them, and no key " +
                    "had yet given a stop, so whether the keys were acted on is not known", target.TabReason);
                break;
            case "through the list":
                Assert.Equal(1, modes.ShiftTabs);
                Assert.Equal(AndroidReachOutcome.NotRun, target.TabOutcome);
                Assert.EndsWith(", an item of the list the Tab pass had not reached, so the keys were going through the list, not round the " +
                    "Tab order", target.TabReason);
                break;
        }
    }

    // Fix after run 134303: the return comes after TalkBack is switched off, when the slow drag can be used.
    [Fact]
    public async Task AListLeftLessThanAStepFromTheStartWithTalkBackOnIsReturnedByDragsOnceTalkBackIsOff()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { ScrollEvents = true, TalkBack = true };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.True(map!.BackAtStart);
        list.FocusOn(0);
        var current = service.Capture()!;
        var drags = list.Drags.Count;
        var swipes = 0;
        // While TalkBack is on its touch exploration is on, so the phone app cannot send a drag.
        var modes = new ModeRig { Switched = on => list.TouchExploration = on };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            (right, _, _) =>
            {
                // The first swipe scrolls the list less than a step, and focus goes nowhere new.
                if (++swipes == 1)
                {
                    list.Move(190);
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Equal(["on", "off", "restored"], modes.Changes);
        // Half a step down, the way back is a measured slow drag, sent once TalkBack was off: not a scroll step, which
        // would go past the start, and not a drag while touch exploration would refuse it.
        var note = Assert.Single(report.ListScrolling);
        Assert.Contains("Before keyboard testing, the recorder scrolled the mapped list back to the start with 1 input, and the items " +
            "shown at the start of testing were where they were", note);
        Assert.Equal(drags + 1, list.Drags.Count);
        Assert.Equal(0, list.Offset);
    }

    // Stage 3, step 3: endless lists, by content pattern.
    private static readonly Func<int, string?> FeedKinds = item => (item % 3) switch { 0 => "story", 1 => "photo", _ => "tip" };

    [Fact]
    public async Task AFeedThatKeepsLoadingIsMappedUntilTheTreeAndTheModelAgree()
    {
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "About this feed" }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LoadsMore, map.End);
        Assert.NotNull(map.List);
        Assert.True(map.List.HasWords);
        Assert.NotEmpty(map.List.Growth);
        Assert.Contains(map.List.Growth, growth => growth.Contains("collection information for the container rose", StringComparison.Ordinal));
        var answer = Assert.Single(map.List.Answers);
        // Judged once, then mapped on past the judgment: Android gives no item positions here, so until the list grew again.
        var judged = Assert.IsType<AndroidMapLoaded>(map.Loaded);
        Assert.Equal(judged.JudgedAt, answer.Segments);
        Assert.True(map.Segments.Count > judged.JudgedAt);
        Assert.True(judged.WentOn);
        var question = Assert.Single(list.Questions);
        Assert.Equal(judged.JudgedAt, question.Views);
        Assert.Contains("judged a list that loads more", map.Summary);
        Assert.Contains("(inference from the model)", map.Summary);
        Assert.Contains($"That judgment came after {judged.JudgedAt} segments; mapping went on until every item the list had loaded " +
            "then had been in view: the list grew again", map.Summary);
        Assert.Contains("which is taken to show that the end of what it had loaded then was reached (inference)", map.Summary);
        Assert.Contains(map.List.Lines(), line => line.Contains("\"About this feed\"", StringComparison.Ordinal) &&
            line.Contains("review it by hand", StringComparison.Ordinal));
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
    }

    [Fact]
    public async Task AFeedJudgedToKeepLoadingIsMappedOnUntilAndroidShowsTheLastItemItHadLoadedThen()
    {
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, ScrollEvents = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"] }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LoadsMore, map.End);
        var judged = Assert.IsType<AndroidMapLoaded>(map.Loaded);
        Assert.True(judged.WentOn);
        Assert.True(map.Segments.Count > judged.JudgedAt);
        // Android's scroll events give the item count and the positions in view: mapping goes on until the last of the
        // items counted at the judgment has been in view whole, not cut by the list's edge, and no further.
        var counted = System.Text.RegularExpressions.Regex.Match(judged.Reached!, @"the last of the (\d+) items Android gave it when it was judged");
        Assert.True(counted.Success, judged.Reached);
        var items = int.Parse(counted.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var position = System.Text.RegularExpressions.Regex.Match(judged.Reached!, @"showed position (\d+) of the list in view");
        Assert.True(position.Success, judged.Reached);
        Assert.True(int.Parse(position.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) >= items - 1, judged.Reached);
        // The list had grown past its first items when it was judged, so the count is the one at the judgment.
        Assert.True(items > 12, $"{items} items when judged");
        Assert.Contains("and the tree showed that item whole, neither cut by the container's edge nor under anything drawn over it " +
            "(observation from the events and the tree)", judged.Reached);
        Assert.Contains($"That judgment came after {judged.JudgedAt} segments; mapping went on until every item the list had loaded then " +
            "had been in view: Android's scroll event", map.Summary);
        // The items it loaded after the judgment are not mapped, and testing ends at the first of them it reaches.
        Assert.Contains("those are not mapped. A TalkBack swipe or Tab pass that scrolls the list ends at the first of them it reaches; " +
            "no others are tested.", map.Summary);
        Assert.DoesNotContain("not mapped or tested", map.Summary);
        // Every item Android counted then was mapped whole, the last of them too.
        Assert.True(map.MappedItems.Count >= items, $"{map.MappedItems.Count} of {items}");
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
    }

    [Fact]
    public async Task AFeedJudgedToKeepLoadingWithNoMeasureOfWhatItHadLoadedStopsAtTheJudgment()
    {
        var list = new ScrollingList(items: 12)
        {
            More = 10, Words = false, Ask = _ => new(null, "test model") { LoadsMore = true }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LoadsMore, map.End);
        var judged = Assert.IsType<AndroidMapLoaded>(map.Loaded);
        Assert.False(judged.WentOn);
        Assert.Null(judged.Reached);
        Assert.Equal(judged.JudgedAt, map.Segments.Count);
        Assert.Contains($"That judgment came after {judged.JudgedAt} segments; nothing in the Android tree or events showed how much the " +
            "list had loaded, so mapping stopped there. Items past the mapped part are not mapped. A TalkBack swipe or Tab pass that " +
            "scrolls the list ends at the first of them it reaches; no others are tested.", map.Summary);
        Assert.True(map.BackAtStart);
    }

    [Fact]
    public async Task WhenTheModelSaysAGrowingListEndsMappingGoesOnAndBothAreReported()
    {
        var list = new ScrollingList(items: 12)
        {
            More = 10, Limit = 52, Kinds = FeedKinds, Rows = true, ScrollEvents = true,
            Ask = _ => new(null, "test model") { LoadsMore = false }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.True(map.Segments.Count > 4);
        // Asked again only once the map has doubled since the last question.
        Assert.Equal(list.Questions.Select(question => question.Views), map.List!.Answers.Select(answer => answer.Segments));
        Assert.True(list.Questions.Count >= 2);
        Assert.All(list.Questions.Zip(list.Questions.Skip(1)), pair => Assert.True(pair.Second.Views >= pair.First.Views * 2));
        Assert.Contains(map.List.Growth, growth => growth.Contains("scroll event", StringComparison.Ordinal));
        Assert.Contains(map.List.Lines(), line => line.Contains("it comes to an end (inference from the model)", StringComparison.Ordinal));
        Assert.True(map.BackAtStart);
    }

    [Fact]
    public async Task ALoadingRowThatGivesWayInPlaceIsGrowthAndMappingGoesOn()
    {
        var list = new ScrollingList(items: 12) { More = 10, Limit = 32, Kinds = FeedKinds };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        // A measured step brings the loading row only part way into view: it gives way while the edge cuts it.
        Assert.Contains(map.List!.Growth, growth => growth.Contains("cut by the container's edge, \"Loading more\", gave way to new items",
            StringComparison.Ordinal));
        Assert.Contains(map.List.Lines(), line => line.Contains("no model question was available in this run", StringComparison.Ordinal));
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
    }

    [Fact]
    public async Task AFixedListOfOneKindIsMappedToItsEndWithoutAskingTheModel()
    {
        var list = new ScrollingList(items: 30) { Ask = _ => throw new InvalidOperationException("The model is not asked.") };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.Empty(list.Questions);
        Assert.Empty(map.List!.Growth);
        Assert.Equal(1, map.List.Kinds);
        Assert.Equal(5, map.List.SameKindSteps);
        Assert.Contains(map.List.Lines(), line => line.Contains("5 steps brought only more items of kinds mapped already", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ItemsWithNoWordsCallForTheModelWhichIsAskedAgainEachTimeTheMapDoubles()
    {
        var list = new ScrollingList(items: 60) { Words = false, Ask = _ => new(null, null) { LoadsMore = null } };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.False(map.List!.HasWords);
        Assert.Equal([2, 4, 8], list.Questions.Select(question => question.Views));
        Assert.Contains(map.List.Lines(), line => line.Contains("have no words in the Android tree", StringComparison.Ordinal));
        Assert.Contains(map.List.Lines(), line => line.Contains("could not tell", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AModelQuestionThatFailsIsReportedAndMappingGoesOn()
    {
        var list = new ScrollingList(items: 30) { Words = false, Ask = _ => throw new HttpRequestException("no server") };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.Contains(map.List!.Lines(), line => line.EndsWith("but no answer could be used: the model question failed.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnEndlessFeedWithNoModelIsMappedUntilStopAndSaysWhy()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var list = new ScrollingList(items: 12) { More = 10, Kinds = FeedKinds, Rows = true, Before = (_, count) => { if (count == 12) stop.Cancel(); } };

        var (map, _) = await list.MapAsync(stop.Token);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.StoppedManually, map.End);
        Assert.Contains(map.List!.Lines(), line => line.Contains("no model question was available in this run", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{"loads_more":"yes","kinds":["story","photo post"],"after_list":"About this feed"}""", true, "story|photo post", "About this feed")]
    [InlineData("""{"loads_more":"no","kinds":[],"after_list":""}""", false, "", null)]
    [InlineData("""{"loads_more":"unclear","kinds":["card"],"after_list":"  "}""", null, "card", null)]
    public void TheModelsAnswerAboutAListIsRead(string content, bool? loadsMore, string kinds, string? after)
    {
        var answer = AndroidListAnswer.Parse(content, "test model");

        Assert.Null(answer.Problem);
        Assert.Equal(loadsMore, answer.LoadsMore);
        Assert.Equal(kinds.Length == 0 ? [] : kinds.Split('|'), answer.Kinds);
        Assert.Equal(after, answer.After);
        Assert.Equal("test model", answer.Model);
    }

    [Theory]
    [InlineData("not json", "its answer was not JSON")]
    [InlineData("""{"loads_more":"maybe","kinds":[],"after_list":""}""", "its answer gave loads_more as something other than yes, no or unclear")]
    [InlineData("""{"loads_more":true,"kinds":[],"after_list":""}""", "its answer did not have the form asked for")]
    [InlineData("""{"loads_more":"yes","kinds":[""],"after_list":""}""", "its answer gave a kind of item with no letters or digits")]
    [InlineData("""{"loads_more":"yes","kinds":[1],"after_list":""}""", "its answer gave a kind of item that was not words")]
    [InlineData("""{"loads_more":"yes","kinds":["two\nlines"],"after_list":""}""", "its answer gave a kind of item on more than one line")]
    [InlineData("""{"loads_more":"yes","kinds":[],"after_list":"","extra":1}""", "its answer did not have the form asked for")]
    [InlineData("""{"loads_more":"yes","kinds":[]}""", "its answer did not have the form asked for")]
    [InlineData("""{"loads_more":"yes","kinds":[],"after_list":"a footer\nwith a button"}""",
        "its words for the content after the list were on more than one line")]
    public void AnAnswerAboutAListOfAnyOtherFormIsNotUsedAndTheProblemSaysWhatWasWrong(string content, string problem)
    {
        var answer = AndroidListAnswer.Parse(content, "test model");

        Assert.StartsWith(problem, answer.Problem);
        Assert.Null(answer.LoadsMore);
    }

    [Fact]
    public void AnAnswerAboutAListPastTheLimitsItWasAskedForIsNotUsedAndTheProblemGivesTheLimit()
    {
        var kinds = string.Join(",", Enumerable.Range(1, AndroidListAnswer.KindLimit + 1).Select(kind => $"\"kind {kind}\""));
        var many = AndroidListAnswer.Parse($$"""{"loads_more":"yes","kinds":[{{kinds}}],"after_list":""}""", "test model");
        var footer = new string('w', AndroidListAnswer.WordsLimit + 1);
        var longAfter = AndroidListAnswer.Parse($$"""{"loads_more":"yes","kinds":[],"after_list":"{{footer}}"}""", "test model");
        var longKind = AndroidListAnswer.Parse($$"""{"loads_more":"yes","kinds":["{{footer}}"],"after_list":""}""", "test model");
        var atLimit = AndroidListAnswer.Parse($$"""{"loads_more":"yes","kinds":[],"after_list":"{{footer[1..]}}"}""", "test model");

        // The rule comes before the colon and the exact fault after it (L50).
        Assert.Equal("its answer named more kinds of item than the 12 it was asked for at most: it named 13", many.Problem);
        Assert.Equal("its words for the content after the list were longer than the 120 characters they were asked for at most: " +
            "they were 121 characters long", longAfter.Problem);
        Assert.Equal("its answer gave a kind of item longer than the 120 characters it was asked for at most: entry 1 was 121 characters long",
            longKind.Problem);
        Assert.Null(atLimit.Problem);
        Assert.Equal(footer[1..], atLimit.After);
    }

    [Fact]
    public void TheListQuestionTellsTheModelTheLimitsItsAnswerIsHeldTo()
    {
        var profile = AnthropicSettings.ProjectProfile(AnthropicSettings.Models[0], "fixture");
        var request = AndroidListVision.Build(profile, [1, 2, 3], 3, 3, AndroidListAnswer.KindLimit, AndroidListAnswer.WordsLimit);

        Assert.Contains("Name at most 12 kinds. Keep each name, and after_list, to 120 characters or fewer, on one line.",
            System.Text.Json.Nodes.JsonNode.Parse(request)!.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    [Fact]
    public void TheModelIsShownEverySegmentInOrderInOneSheet()
    {
        var views = Enumerable.Range(0, 5).Select(at =>
        {
            var rgb = new byte[160 * 120 * 3];
            Array.Fill(rgb, (byte)(at * 50));
            return new AndroidLivePreviewFrame((ulong)at, 160, 120, rgb);
        }).ToArray();

        var sheet = AndroidListWatch.Sheet(views);

        // Near square: 2 columns of 3 rows, left to right and then top to bottom, with grey gaps.
        Assert.Equal((5, 2), (sheet.Views, sheet.Columns));
        Assert.Equal((2 * 160 + 3 * 8, 3 * 120 + 4 * 8), (sheet.Sheet.Width, sheet.Sheet.Height));
        byte At(int x, int y) => sheet.Sheet.Rgb.Span[(y * sheet.Sheet.Width + x) * 3];
        Assert.Equal(128, At(0, 0));
        Assert.Equal([0, 50, 100, 150, 200], new[] { At(8, 8), At(176, 8), At(8, 136), At(176, 136), At(8, 264) });
        Assert.Equal(128, At(176, 264));
        var large = AndroidListWatch.Sheet(Enumerable.Repeat(views[0], 200).ToArray());
        Assert.Equal(200, large.Views);
        Assert.True(Math.Max(large.Sheet.Width, large.Sheet.Height) <= 1280);
    }

    // Fix for the f5aac07 phone run: a radio group cut by the bottom of the screen showed one choice, and once the step
    // brought all of it into view it was taken for a new item and the cut one for an item that gave way.
    [Fact]
    public void AGroupCutByTheEdgeIsNotTakenForAnItemThatGaveWay()
    {
        AndroidTreeNode[] Page(int shift, bool atEnd, params (string? Text, int Top, int Bottom, int Parent)[] rows)
        {
            var page = new AndroidNodeBounds(0, 0, 300, 500);
            var nodes = new List<AndroidTreeNode>
            {
                Node(0, Viewport),
                Node(1, page) with
                {
                    Parent = 0, ClassName = "android.widget.ScrollView", Scrollable = true,
                    Actions = [.. atEnd ? Array.Empty<AndroidNodeAction>() : [new AndroidNodeAction(AndroidScrollContainers.ScrollForwardId, null)],
                        new AndroidNodeAction(AndroidScrollContainers.ScrollBackwardId, null)]
                },
                Node(2, page) with { Parent = 1, ClassName = "android.widget.LinearLayout" },
            };
            foreach (var (text, top, bottom, parent) in rows)
            {
                var bounds = new AndroidNodeBounds(0, Math.Max(0, top - shift), 300, Math.Min(500, bottom - shift));
                nodes.Add(Node(nodes.Count, bounds) with
                {
                    Parent = parent, Text = text,
                    ClassName = text is null ? "android.widget.RadioGroup" : parent == 2 ? "android.widget.TextView" : "android.widget.RadioButton"
                });
            }
            return [.. nodes];
        }
        // Before the step only the first choice of the group is in view; after it the whole group is.
        var before = Page(0, false, ("Recent orders", 300, 380, 2), ("Delivery", 400, 440, 2), (null, 440, 590, 2),
            ("Standard delivery", 440, 490, 5));
        var after = Page(300, true, ("Recent orders", 300, 380, 2), ("Delivery", 400, 440, 2), (null, 440, 590, 2),
            ("Standard delivery", 440, 490, 5),
            ("Express delivery", 490, 540, 5), ("Collect in store", 540, 590, 5), ("Text size", 590, 640, 2));
        var target = AndroidScrollContainers.TargetOf(before, 1);
        var watch = new AndroidListWatch();

        var first = AndroidListWatch.Items(before, target);
        watch.Start(first, null);
        var finding = watch.Step(AndroidListWatch.Items(after, target), null, [], false, 2);

        Assert.True(first[^1].Cut);
        Assert.Equal("Standard delivery", first[^1].Text);
        // The list is at its end, so nothing is cut at the bottom; the heading that the top edge cuts is left out.
        Assert.Equal([true, false, false, false], AndroidListWatch.Items(after, target).Select(item => item.Cut));
        Assert.False(watch.Grew);
        Assert.Equal(2, finding.Fresh);
        Assert.Empty(watch.Findings([], null, null).Growth);
    }

    /// <summary>
    /// A loading row that the bottom edge cut before a step gave way to new items when, after it, the last whole item is
    /// still in view, followed by a new item, and no item has the loading row's words; not when an item after the step
    /// has all its words, as the rest of a cut item coming into view does, nor when the cut item has no words, nor when
    /// the step took the last whole item out of view, so nothing shows what took the cut item's place.
    /// </summary>
    [Theory]
    [InlineData("Loading more", "Item 13", true, true)]
    [InlineData("Loading more", "Loading more items", true, false)]
    [InlineData("Item 13", "Item 13 photo", true, false)]
    [InlineData(null, "Item 13", true, false)]
    [InlineData("Loading more", "Item 13", false, false)]
    public void AnItemCutByTheEdgeGaveWayOnlyWhenNoItemHasItsWords(string? cut, string next, bool lastStays, bool grew)
    {
        var box = new AndroidNodeBounds(0, 0, 300, 500);
        AndroidTreeNode[] Nodes(params (string? Text, int Top, int Bottom)[] rows) =>
        [
            Node(0, Viewport),
            Node(1, box) with
            {
                Parent = 0, ClassName = "android.widget.ListView", Scrollable = true,
                Actions = [new AndroidNodeAction(AndroidScrollContainers.ScrollForwardId, null), new AndroidNodeAction(AndroidScrollContainers.ScrollBackwardId, null)]
            },
            .. rows.Select((row, at) => Node(at + 2, new(0, row.Top, 300, row.Bottom)) with
            {
                Parent = 1, Text = row.Text, ClassName = "android.widget.TextView"
            })
        ];
        var before = Nodes(("Item 10", 200, 300), ("Item 11", 300, 400), ("Item 12", 400, 480), (cut, 480, 500));
        var after = lastStays ? Nodes(("Item 11", 0, 100), ("Item 12", 100, 180), (next, 180, 280), ("Item 14", 280, 380)) :
            Nodes((next, 0, 100), ("Item 14", 100, 200), ("Item 15", 200, 300), ("Item 16", 300, 400));
        var target = AndroidScrollContainers.TargetOf(before, 1);
        var watch = new AndroidListWatch();
        watch.Start(AndroidListWatch.Items(before, target), null);

        watch.Step(AndroidListWatch.Items(after, target), null, [], false, 2);

        Assert.Equal(grew, watch.Grew);
        if (grew)
        {
            Assert.Equal($"on the step to segment 2, the item at the end, cut by the container's edge, \"{cut}\", gave way to new items, " +
                "as a loading indicator does", Assert.Single(watch.Findings([], null, null).Growth));
        }
    }

    [Fact]
    public void AnItemAtTheEdgeIsWholeWhereTheContainerCannotScrollThatWay()
    {
        var box = new AndroidNodeBounds(0, 0, 300, 500);
        AndroidTreeNode[] Nodes(params int[] actions) =>
        [
            Node(0, Viewport),
            Node(1, box) with { Parent = 0, ClassName = "android.widget.ListView", Scrollable = true, Actions = [.. actions.Select(id => new AndroidNodeAction(id, null))] },
            Node(2, new(0, 0, 300, 100)) with { Parent = 1, Text = "First" },
            Node(3, new(0, 200, 300, 300)) with { Parent = 1, Text = "Middle" },
            Node(4, new(0, 400, 300, 500)) with { Parent = 1, Text = "Loading more" },
        ];
        bool[] Cuts(AndroidTreeNode[] nodes) => [.. AndroidListWatch.Items(nodes, AndroidScrollContainers.TargetOf(nodes, 1)).Select(item => item.Cut)];

        // With no scroll action offered, either edge may cut.
        Assert.Equal([true, false, true], Cuts(Nodes()));
        Assert.Equal([false, false, true], Cuts(Nodes(AndroidScrollContainers.ScrollForwardId)));
        Assert.Equal([true, false, false], Cuts(Nodes(AndroidScrollContainers.ScrollBackwardId)));
        Assert.Equal([true, false, false], Cuts(Nodes(AndroidScrollContainers.ScrollUpId)));
    }

    [Fact]
    public void ItemsAreTheContainersChildrenOrThoseOfTheWrapperItHolds()
    {
        var container = Node(1, ListBox) with { Parent = 0, ClassName = "android.widget.ScrollView", Scrollable = true };
        var column = Node(2, new(0, 60, 300, 900)) with { Parent = 1, ClassName = "android.widget.LinearLayout" };
        var card = Node(3, new(0, 60, 300, 160)) with { Parent = 2, ClassName = "android.widget.FrameLayout", ViewId = "app:id/card" };
        var title = Node(4, new(0, 60, 300, 100)) with { Parent = 3, ClassName = "android.widget.TextView", Text = "Story one" };
        var gone = Node(5, new(0, 500, 300, 560)) with { Parent = 2, ClassName = "android.widget.TextView", Text = "Below the box" };
        AndroidTreeNode[] nodes = [Node(0, Viewport), container, column, card, title, gone];

        var items = AndroidListWatch.Items(nodes, AndroidScrollContainers.TargetOf(nodes, 1));

        // The column covers the scroll view and is looked through; the card alone in view does not cover it and is the item.
        var item = Assert.Single(items);
        Assert.Equal("FrameLayout#app:id/card(TextView#())", item.Shape);
        Assert.Equal("Story one", item.Text);
    }

    private static IReadOnlyList<string> Texts(AndroidInteractionSnapshot snapshot) =>
        snapshot.App.Items!.Nodes.Select(node => node.Text).OfType<string>().ToArray();

    /// <summary>
    /// A list of 50 pixel items in a 380 pixel box under a title bar, with a button over its middle, as a phone app
    /// would show it: items cut by the box are clipped, the scroll action moves one box length and is refused at the
    /// ends, and a drag moves the content by the finger's travel.
    /// </summary>
    // Fixes after run 092252: a stretch at an edge, growth after the end, the wrong way, a list that runs on, a tree read
    // mid-scroll and a stop while the list is scrolled.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AStepBackThatPullsTheListAtItsStartFindsTheStartFromTheTreeReadOnceItSettles(bool releases)
    {
        var list = new ScrollingList(items: 30) { PullAtStart = 127, ScrollEvents = true, Releases = releases };
        var service = list.Build();
        var first = service.Capture()!;

        var (map, current) = await service.MapAsync(first, null, "the screen", null, TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        var pulled = map.Steps[0];
        Assert.True(pulled.Edge);
        Assert.Contains("gave the list a scroll position of -14", pulled.Android);
        Assert.Contains("the step reached the edge (observation from the event)", pulled.Android);
        Assert.Contains(map.Lines(), line => line.Contains("The tree was read again once the motion settled, and the step was judged from it",
            StringComparison.Ordinal));
        Assert.False(map.NoStart);
        // The step is judged from the tree once settled: a pull that springs back did not move the content; one that
        // stays is where the list rests, so the content moved there.
        Assert.Equal(!releases, pulled.Moved);
        Assert.Equal(releases ? 0 : 1, map.Rewound);
        // The start is the tree read once the motion settled, not the one before the step or the one read mid-pull.
        Assert.Equal(pulled.Tree, map.Segments[0].Tree);
        Assert.NotEqual(first.App.Items!.SnapshotIndex, map.Segments[0].Tree);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.True(map.BackAtStart);
        // A start left pulled past the edge cannot be reached again without another step past the edge, which is not
        // sent: the way back ends at the list's own start, with how far the items are from where they were.
        Assert.Equal(releases ? null : (0, -127), map.BackShift);
        Assert.Equal(0, list.Offset);
        Assert.Contains("Item 1", Texts(current));
    }

    // Fixes after run 111207: a list that rests past its range, and a way back that ends with the items shifted.
    [Fact]
    public async Task AListThatRestsPastItsRangeIsNotTakenAsPulledOnLaterStepsAndItsStartIsTheSettledTree()
    {
        // First seen 30 pixels in, with the first item cut by the list's top; once at its start, Android gives a scroll
        // position of -15 on every later event, as the phone's list view did in run 111207.
        var list = new ScrollingList(items: 30) { ScrollEvents = true, RestsAt = -15, Offset = 30 };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        var first = map.Steps[0];
        Assert.True(first.Edge);
        Assert.True(first.Moved);
        Assert.Equal(1, map.Rewound);
        // A position past the range that the list already gave before a step is not a pull by that step.
        Assert.All(map.Steps.Skip(1), step => Assert.False(step.Edge));
        // The first item, whole at the start, was mapped.
        Assert.Contains(map.MappedItems, key => key.EndsWith("\nItem 1", StringComparison.Ordinal));
        Assert.True(map.BackAtStart);
        Assert.Null(map.BackShift);
        Assert.Contains("the first segment's items were where they were", map.Summary);
    }

    [Fact]
    public async Task AWayBackThatEndsAtTheEdgeWithTheItemsShiftedSaysHowFarNotThatTheyWereWhereTheyWere()
    {
        // The first pull at the start rests 60 pixels down, so the start is past the list's own start.
        var list = new ScrollingList(items: 30) { PullAtStart = 60, LaterPull = 127, ScrollEvents = true, Releases = false };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.True(map.BackAtStart);
        Assert.Equal((0, -60), map.BackShift);
        Assert.Contains("showed the list at its edge, but the first segment's items were 60 pixels up from where they were", map.Summary);
        Assert.DoesNotContain("items were where they were", map.Summary);
        // Once the list showed it was at its own start, no input was sent towards that edge: not the step back that
        // pulled it, nor another drag. The way back ends on the drag that brought it there.
        Assert.Equal(0, list.Offset);
        Assert.DoesNotContain(map.Steps.Skip(1), step => step.Edge);
        Assert.True(map.Steps[^1].Moved);
        Assert.StartsWith("measured slow drag", map.Steps[^1].Method, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AListThatLoadsMoreOnlyAfterItsEndIsShownIsWatchedAndMappingGoesOn()
    {
        var list = new ScrollingList(items: 12) { More = 10, Limit = 22, ScrollEvents = true, LoadsWhenIdle = true };
        var service = list.Build();
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(300), async token =>
        {
            list.Tick();
            await Task.Delay(5, token);
        });

        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Contains(map.List!.Growth, growth => growth.Contains("while the recorder watched the end of the list with no input", StringComparison.Ordinal) &&
            growth.Contains("gave the container 22 items, up from 13", StringComparison.Ordinal));
        Assert.Contains(map.MappedItems, key => key.EndsWith("Item 22", StringComparison.Ordinal));
        // At the end of all 22 the watch saw no more, so mapping ended there.
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.True(map.BackAtStart);
    }

    [Fact]
    public async Task AStepBackThatMovesTheListTheOtherWayStopsTheWayBackAndSaysWhatAndroidDid()
    {
        var list = new ScrollingList(items: 30) { ScrollEvents = true, RunsOnBack = 2 };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        var last = map.Steps[^1];
        Assert.True(last.WrongWay);
        Assert.Equal("back to the start", last.Purpose);
        Assert.Contains("first item in view going from position 14 to position 22 in its item order, the other way from the step", last.Android);
        Assert.False(map.BackAtStart);
        Assert.Contains($"Step {map.Steps.Count}, back to the start, moved the list the other way", map.Summary);
        Assert.Contains("so the way back stopped there.", map.Summary);
        // The list moving on after the recorder's own setup scroll is listed for manual review, with the events.
        var ranOn = Assert.Single(map.RanOn);
        Assert.StartsWith($"After the recorder's setup scroll back to the start (mapping step {map.Steps.Count}), the list moved on: " +
            "Android's scroll events ", ranOn);
        Assert.Contains("going from position 14 to position 22 in its item order, the other way from the step.", ranOn);
        Assert.Contains("the input was the recorder's setup scroll, not test input", ranOn);
        Assert.Equal(ranOn, Assert.Single(AndroidTestedList.Of(map)!.RanOn));
    }

    [Fact]
    public async Task AWayBackThatEndsWhereTheListWasAtItsStartAddsNoRunOn()
    {
        var list = new ScrollingList(items: 30) { ScrollEvents = true };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.True(map!.BackAtStart);
        Assert.Empty(map.RanOn);
    }

    /// <summary>
    /// Testing began with the list part way down, and input scrolled it back to its top: the recorder returns forward,
    /// by Android's first item in view, to where testing began.
    /// </summary>
    [Fact]
    public async Task WhenInputScrolledTheListBackPastWhereTestingBeganTheReturnGoesForward()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { ScrollEvents = true };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(0, list.Offset);
        // Testing begins one page down, as when the way back after mapping did not reach the top.
        list.Move(380);
        var current = service.Capture()!;
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs == 1)
                {
                    list.Move(-380);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        // Android's item positions put where testing began 7 items on, fewer than the 8 in view: less than a whole step
        // may be left, so a half-length slow drag goes first and a measured one lands on the start, not a scroll step.
        var scrolled = Assert.Single(report.ListScrolling);
        Assert.Contains("Before direct touch, the recorder scrolled the mapped list back to the start with 2 inputs", scrolled);
        Assert.Contains("the items shown at the start of testing were where they were", scrolled);
        Assert.Equal(380, list.Offset);
        Assert.Empty(report.ListRanOn);
    }

    /// <summary>
    /// Testing began at the top of a list whose labels come round, and input scrolled it far down, so none of the items
    /// shown at the start of testing is in view, though their labels are: the return goes by Android's item positions
    /// to the items themselves, not to others with the same labels.
    /// </summary>
    [Theory]
    [InlineData(2000)]
    [InlineData(2120)]
    public async Task WhenInputScrolledAListWhoseLabelsComeRoundFarFromWhereTestingBeganTheReturnReachesTheItemsThemselves(int by)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 1_000_000, labels: 5) { ItemPositions = true, Rows = true, ScrollEvents = true, Overshoot = 7 };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(0, list.Offset);
        var current = service.Capture()!;
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs == 1)
                {
                    list.Move(by);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains("the items shown at the start of testing were where they were", Assert.Single(report.ListScrolling));
        Assert.Equal(0, list.Offset);
    }

    /// <summary>
    /// A list whose labels come round, with no scroll events: input scrolled it four pages down, and the return's second
    /// step back runs it a page forward instead, silently, to items the return has seen already, though not where it
    /// began. The words are no help, as every label was seen; the item positions show nothing new, so the return stops
    /// there rather than going on through items it has been to.
    /// </summary>
    [Fact]
    public async Task AReturnStepThatBringsBackOnlyItemPositionsSeenOnTheWayEndsTheReturn()
    {
        var token = TestContext.Current.CancellationToken;
        // The mapping's own way back sends the first backward action while the list is not at its start, so the third is
        // the return's second.
        var list = new ScrollingList(items: 1_000_000, labels: 5) { ItemPositions = true, Rows = true, RunsOnBack = 3 };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(0, list.Offset);
        var current = service.Capture()!;
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs == 1)
                {
                    list.Move(1520);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));
        var actions = list.Actions;

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        Assert.Contains("after 3 setup steps to return it the items shown at the start of testing were not where they were", report.Status);
        // Back to 1140 and 760, then run on to 1140 again, where the return stopped.
        Assert.Equal(1140, list.Offset);
        Assert.Equal(3, list.Actions - actions);
    }

    /// <summary>
    /// Every drag carries the list 30 pixels past where the finger left it: the first drag back goes past where testing
    /// began, and the recorder learns from it by how much, so the drags after it allow for that and the return reaches
    /// where testing began.
    /// </summary>
    [Fact]
    public async Task DragsThatGoPastWhereTestingBeganTeachTheReturnByHowMuch()
    {
        var list = new ScrollingList(items: 30)
        {
            ScrollEvents = true, Overshoot = 30,
            Before = (list, _) => Assert.True(list.Drags.Count < 40, "The drags went on.")
        };
        var before = 0;

        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: false, () => before = list.Drags.Count);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains("the items shown at the start of testing were where they were", Assert.Single(report.ListScrolling));
        // Testing began 200 pixels down. A drag 200 pixels up carries the list to 230, 30 past; then one away from where
        // testing began, and one back by what is left less the 30 learnt.
        Assert.Equal(200, list.Offset);
        Assert.Equal(3, list.Drags.Count - before);
    }

    /// <summary>
    /// Testing began 60 pixels before the list's end, and every drag carries the list 30 pixels past where the finger left
    /// it. The first drag back goes past where testing began, and the drag further from it that follows meets the list's
    /// end and is cut short. That drag does not undo what the first taught, so the drags after it still allow for the 30
    /// pixels, and the return reaches where testing began. The list shows it is at its end: it no longer offers the scroll
    /// action forward.
    /// </summary>
    [Fact]
    public async Task ADragTheListsEndCutShortDoesNotUndoWhatTheDragsTaughtAboutGoingPast()
    {
        var list = new ScrollingList(items: 30)
        {
            ScrollEvents = true, Overshoot = 30,
            Before = (list, _) => Assert.True(list.Drags.Count < 40, "The drags went on.")
        };
        var before = 0;

        // The list's end is 1120 pixels down: 30 items of 50 pixels in a list 380 pixels long.
        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: false, () => before = list.Drags.Count, at: 1060);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains("the items shown at the start of testing were where they were", Assert.Single(report.ListScrolling));
        // Up 200 to 1090, 30 past; up 47 further, cut to 30 by the end at 1120; down 47, the shortest drag, though 60 less
        // the 30 learnt is 30, to 1043, 17 short; down 47 away to 966; up 64, 94 less the 30, to 1060.
        Assert.Equal(1060, list.Offset);
        Assert.Equal(5, list.Drags.Count - before);
    }

    /// <summary>
    /// Each drag carries the list past where the finger left it by a different amount, so what one drag teaches does not
    /// hold for the next: the drags go past where testing began one way and then the other, none closer than the closest
    /// yet, and the return ends after two of them rather than going on.
    /// </summary>
    [Fact]
    public async Task DragsThatGoPastWhereTestingBeganOneWayAndThenTheOtherEndOnceTwoComeNoCloserThanTheClosestYet()
    {
        var list = new ScrollingList(items: 30)
        {
            ScrollEvents = true, Overshoots = [30, 60, 90, 120],
            Before = (list, _) => Assert.True(list.Drags.Count < 40, "The drags went on.")
        };
        var before = 0;

        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: false, () => before = list.Drags.Count);

        Assert.Contains("the items shown at the start of testing were not where they were", report.Status);
        // Each drag carries on by a different amount whichever way it goes, so neither way's learning holds. The first drag
        // back ends 30 past where testing began, and each drag back after one away ends 30 short of it, so the last two came
        // no closer than the closest yet.
        Assert.Equal(170, list.Offset);
        Assert.Equal(5, list.Drags.Count - before);
        // The stop lists each setup step, with where each drag began and ended.
        Assert.Contains("Remaining input was not sent. Step 1, to the start of testing: measured slow drag up 200 pixels, for the start's " +
            "items 200 pixels away, from (200, 393) to (200, 193) in screen pixels.", report.Status);
    }

    /// <summary>
    /// The tester stops the run while the recorder is scrolling the mapped list back to the start before direct touch: the
    /// status says the return was under way, and before what, so the passes not run are not left unexplained.
    /// </summary>
    [Fact]
    public async Task AManualStopDuringTheReturnSaysTheListWasBeingScrolledBack()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        int? before = null;
        var list = new ScrollingList(items: 30)
        {
            ItemPositions = true,
            ScrollEvents = true,
            Before = (current, _) =>
            {
                // The tester presses stop as the first drag of the return is about to be sent.
                if (before is { } drags && current.Drags.Count >= drags)
                {
                    stop.Cancel();
                }
            }
        };

        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: false, () => before = list.Drags.Count, stop.Token);

        Assert.Equal("Investigation stopped manually while the recorder was scrolling the mapped list back to the start before " +
            "direct touch, which is setup, not test evidence. The results below cover what was tested until then.", report.Status);
        Assert.Equal("Not run.", report.DirectTouch);
    }

    /// <summary>
    /// Testing began with the list less than a step down, input scrolled it back to its top, and no drag could be sent,
    /// as while TalkBack's touch exploration is on, and the items have no words to measure by: a whole step forward goes
    /// past where testing began, the way turns, and the stop says the setup steps went past rather than calling them
    /// inputs back.
    /// </summary>
    [Fact]
    public async Task WhenTheReturnStepsGoPastWhereTestingBeganTheStopSaysTheWayTurned()
    {
        var report = await ReturnFromLessThanAStepAsync(new ScrollingList(items: 30) { ScrollEvents = true, Words = false },
            touchExploration: true);

        Assert.Contains("Input scrolled the mapped list, and after 1 setup step to return it the items shown at the start of testing " +
            "were not where they were (observation from the tree); the steps went past where testing began", report.Status);
        Assert.Contains("so the way turned (observation from Android's item positions)", report.Status);
        Assert.DoesNotContain("inputs back", report.Status);
    }

    // Fixes after run 134303: no step past an edge the list shows it is at, measured drags for the rest of the way, the
    // return after TalkBack is off, and a run-on after a step that reached the edge said with what it fits.
    [Fact]
    public async Task AReturnFromLessThanAStepAwayLandsOnTheStartByMeasuredDrags()
    {
        // The content follows the finger 12 pixels late, as Android's touch slop makes it.
        var list = new ScrollingList(items: 30) { ScrollEvents = true, Slop = 12 };
        var actions = 0;

        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: false, () => actions = list.Actions);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Equal(200, list.Offset);
        // No scroll action was sent: a whole step would have gone past where testing began.
        Assert.Equal(actions, list.Actions);
        Assert.Contains("Before direct touch, the recorder scrolled the mapped list back to the start with", Assert.Single(report.ListScrolling));
    }

    /// <summary>
    /// Testing began with the list at its top, and the first Tab scrolled it 200 pixels down. Every drag stops the list a
    /// pixel short of where the finger left it, as a held finger can. A drag sent the distance would leave the list a pixel
    /// from its top, within the pixel the items are allowed to be off, but input planned on the screen as testing began
    /// needs it exactly there. As testing began at the list's own start, the drag back is sent past it, and the list's
    /// edge stops it exactly where it was. The list shows it is at its top as Android lists do: its first item in view by
    /// the item positions in the tree, and the scroll action forward offered but not back.
    /// </summary>
    [Fact]
    public async Task AReturnToAListsStartEndsAgainstItsEdgeRatherThanAPixelShort()
    {
        var list = new ScrollingList(items: 30)
        {
            ItemPositions = true, ScrollEvents = true, Overshoot = -1,
            Before = (list, _) => Assert.True(list.Drags.Count < 40, "The drags went on.")
        };
        var before = 0;

        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: false, () => before = list.Drags.Count, at: 0,
            tabMove: 200);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains("the items shown at the start of testing were where they were", Assert.Single(report.ListScrolling));
        Assert.Equal(0, list.Offset);
        // One drag, 200 pixels and a shortest drag of 47 more, which the list's top cuts short.
        Assert.Equal(1, list.Drags.Count - before);
        Assert.Equal(247, list.Drags[^1].To.Y - list.Drags[^1].From.Y);
    }

    /// <summary>
    /// Testing began with the list at its top, and the first Tab scrolled it a single pixel. That is within the pixel the
    /// items are allowed to be off, but the list now offers to scroll back, so it is not at its start: it is brought back
    /// against its edge before direct touch.
    /// </summary>
    [Fact]
    public async Task AListInputLeftAPixelFromItsStartIsBroughtBackAgainstItsEdge()
    {
        var list = new ScrollingList(items: 30) { ItemPositions = true, ScrollEvents = true };
        var before = 0;

        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: false, () => before = list.Drags.Count, at: 0,
            tabMove: 1);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Equal(0, list.Offset);
        Assert.Equal(1, list.Drags.Count - before);
        // A pixel and a shortest drag of 47 more.
        Assert.Equal(48, list.Drags[^1].To.Y - list.Drags[^1].From.Y);
    }

    /// <summary>
    /// Mapping's own way back to the screen as first seen, with the list at its top, ends against the list's edge too, so
    /// testing begins with the items exactly where they were first seen, not a pixel short.
    /// </summary>
    [Fact]
    public async Task MappingsWayBackToAListsStartEndsAgainstItsEdge()
    {
        var list = new ScrollingList(items: 30) { ItemPositions = true, ScrollEvents = true, Overshoot = -1 };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Contains(map.Steps, step => step.Purpose == "back to the start" &&
            step.Method.Contains("measured slow drag past the start into the list's edge", StringComparison.Ordinal));
        Assert.Equal(0, list.Offset);
    }

    /// <summary>
    /// As above, but testing began 100 pixels down, away from the list's start: the drag back is sent the distance, not
    /// past it, and the list is left the pixel short, which is within what is allowed.
    /// </summary>
    [Fact]
    public async Task AReturnToPartWayDownAListIsNotSentPastIt()
    {
        var list = new ScrollingList(items: 30)
        {
            ItemPositions = true, ScrollEvents = true, Overshoot = -1,
            Before = (list, _) => Assert.True(list.Drags.Count < 40, "The drags went on.")
        };
        var before = 0;

        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: false, () => before = list.Drags.Count, at: 100,
            tabMove: 200);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains("the items shown at the start of testing were where they were", Assert.Single(report.ListScrolling));
        Assert.Equal(101, list.Offset);
        Assert.Equal(1, list.Drags.Count - before);
        Assert.Equal(200, list.Drags[^1].To.Y - list.Drags[^1].From.Y);
    }

    /// <summary>
    /// Testing began with the list at its end, and the first Tab scrolled it 200 pixels back up. Every drag stops the list
    /// a pixel short. As testing began at the list's own end, shown as Android lists show it, its last item in view by the
    /// item positions and the list's row count and the scroll action back offered but not forward, the drag back is sent
    /// past it, and the list's end stops it exactly where it was; with no drags, a whole step is sent, which the end stops
    /// too. Without the row count, or 20 pixels short of the end, with its last item part in view and the action forward
    /// still offered, the list does not show it was at its end, so the drag is sent the distance and leaves it the pixel
    /// short, as before.
    /// </summary>
    [Theory]
    [InlineData("end")]
    [InlineData("no-rows")]
    [InlineData("short-of-end")]
    [InlineData("no-drag")]
    public async Task AReturnToAListsEndEndsAgainstItsEdgeWhenTheListShowsItWasAtItsEnd(string kind)
    {
        ScrollingList List() => new(items: 30)
        {
            ItemPositions = true, ScrollEvents = true, Overshoot = -1, Rows = kind != "no-rows",
            Before = (list, _) => Assert.True(list.Drags.Count < 40, "The drags went on.")
        };
        var probe = List();
        probe.Move(10_000);
        var list = List();
        var (before, actions, end) = (0, 0, -1);

        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: kind == "no-drag",
            () => (before, actions, end) = (list.Drags.Count, list.Actions, list.Offset),
            at: kind == "short-of-end" ? probe.Offset - 20 : 10_000, tabMove: -200);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains("the items shown at the start of testing were where they were", Assert.Single(report.ListScrolling));
        switch (kind)
        {
            case "end":
                // One drag up, 200 pixels and a shortest drag of 47 more, which the list's end cuts short.
                Assert.Equal(probe.Offset, end);
                Assert.Equal(end, list.Offset);
                Assert.Equal(1, list.Drags.Count - before);
                Assert.Equal(-247, list.Drags[^1].To.Y - list.Drags[^1].From.Y);
                break;
            case "no-drag":
                // The scroll action forward, a whole step, which the list's end stops where testing began.
                Assert.Equal(end, list.Offset);
                Assert.Equal(0, list.Drags.Count - before);
                Assert.Equal(1, list.Actions - actions);
                break;
            default:
                Assert.Equal(end - 1, list.Offset);
                Assert.Equal(1, list.Drags.Count - before);
                Assert.Equal(-200, list.Drags[^1].To.Y - list.Drags[^1].From.Y);
                break;
        }
    }

    [Fact]
    public async Task WhenTheRestOfTheWayIsLessThanAStepAndNoDragCanBeSentTheStopSaysWhy()
    {
        var list = new ScrollingList(items: 30) { ScrollEvents = true };
        var actions = 0;

        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: true, () => actions = list.Actions);

        Assert.Contains("the start's items were in view, so less than a whole scroll step was left, which a scroll action would go past, " +
            "and the slow drag that moves the list by the distance left could not be used (Not sent: TalkBack's touch exploration was " +
            "on, where one finger explores rather than drags) (observation from the tree and the phone app's answer)", report.Status);
        Assert.Contains("after 0 setup steps", report.Status);
        Assert.Equal(actions, list.Actions);
        Assert.Equal(0, list.Offset);
    }

    /// <summary>
    /// Maps the list, begins testing <paramref name="at"/> pixels down, 200 by default, less than a step, and lets the first
    /// Tab scroll it by <paramref name="tabMove"/>, by default back to its top;
    /// with <paramref name="touchExploration"/>, no drag can be sent. <paramref name="tested"/> is called as testing
    /// begins.
    /// </summary>
    private static async Task<AndroidInvestigationReport> ReturnFromLessThanAStepAsync(ScrollingList list, bool touchExploration,
        Action? tested = null, CancellationToken? stop = null, int at = 200, int tabMove = -200)
    {
        var token = stop ?? TestContext.Current.CancellationToken;
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        list.Move(at);
        list.TouchExploration = touchExploration;
        var current = service.Capture()!;
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs == 1)
                {
                    list.Move(tabMove);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));
        tested?.Invoke();
        return await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);
    }

    [Fact]
    public async Task AListThatShowsItIsAtItsStartIsNotSteppedBackToFindIt()
    {
        // At its start, offering to scroll forward but not back, with its items' places in the tree. A step back would
        // pull it 15 pixels past its edge, where it would rest, as the phone's list view did in run 134303.
        var list = new ScrollingList(items: 30) { ItemPositions = true, ScrollEvents = true, PullAtStart = 15, Releases = false };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal("forward", map.Steps[0].Purpose);
        Assert.Equal("the tree", map.ShownAtStart);
        Assert.Contains("showed it was at its start, so no step back was sent to find it: its first item was in view, from the tree, " +
            "and it offered to scroll forward but not back (observation).", map.Summary);
        Assert.True(map.BackAtStart);
        Assert.Null(map.BackShift);
        Assert.Equal(0, list.Offset);
    }

    [Fact]
    public async Task AListFirstSeenWithItsFirstItemInViewIsDraggedToItsStartNotSteppedPastIt()
    {
        // First seen 30 pixels down, with its first item in view by the tree's item places: a step back would reach the
        // edge with distance to go and throw the list forward a step, as Android's list view does.
        var list = new ScrollingList(items: 30) { ItemPositions = true, ScrollEvents = true, Overfling = true, Offset = 30 };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal("slow drag down, as the list's first item was in view", map.Steps[0].Method);
        Assert.True(map.Steps[0].Moved);
        Assert.Equal(1, map.Rewound);
        // The drag brought nothing new, but the list then showed it was at its start: that is the start found, not a list
        // that comes round.
        Assert.False(map.NoStart);
        Assert.DoesNotContain(map.Lines(), line => line.Contains("comes round", StringComparison.Ordinal));
        Assert.Contains(map.MappedItems, key => key.EndsWith("\nItem 1", StringComparison.Ordinal));
        Assert.Empty(map.RanOn);
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
    }

    [Fact]
    public async Task TheWayBackAfterMappingEndsWithMeasuredDragsNotAStepThatReachesTheEdgeWithDistanceToGo()
    {
        // A step back that reaches the start with distance to go throws the list forward a step, as Android's list view does.
        var list = new ScrollingList(items: 30) { ScrollEvents = true, Overfling = true, Slop = 12 };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.True(map.BackAtStart);
        Assert.Null(map.BackShift);
        Assert.Equal(0, list.Offset);
        Assert.Empty(map.RanOn);
        Assert.Contains(map.Lines(), line => line.Contains("back to the start: measured slow drag down", StringComparison.Ordinal));
        Assert.DoesNotContain(map.Steps, step => step.Edge);
    }

    [Fact]
    public async Task AListThrownBackAfterAStepThatReachedItsEdgeIsSaidToFitAndroidsListCode()
    {
        // No drag can be sent, so the way back steps from less than a step above the start, which throws the list forward.
        var list = new ScrollingList(items: 30) { ScrollEvents = true, Overfling = true, TouchExploration = true };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        var ranOn = Assert.Single(map!.RanOn);
        Assert.Contains("The step was a scroll action, and it reached the list's edge: Android's scroll event", ranOn);
        Assert.Contains("gave the list a scroll position of -15", ranOn);
        Assert.Contains("This list is an Android ListView. Android's list code for it, when a scroll action reaches the edge with " +
            "distance still to go, carries the list past the edge and then throws it back the other way, which fits these events " +
            "(inference from Android's AbsListView source, not checked on this phone).", ranOn);
        Assert.Contains("as TalkBack's scroll commands and Switch Access do, may meet the same jump and lose their place (inference)", ranOn);
        Assert.DoesNotContain("is not known", ranOn);
    }

    /// <summary>
    /// Testing a feed judged to keep loading scrolled its list past the mapped part, and the return failed. Items seen
    /// whole in trees that passed the scope checks are the screen's own, so home is found there. When the feed then moves
    /// on by itself past every item seen, the screen has home's shape but is not confirmed as home: exploration scrolls
    /// the list back to its start and finds home without asking the tester, or, when the list cannot be scrolled, asks
    /// once and says what it saw.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task AScreenLeftWithItsListScrolledPastWhatWasSeenIsScrolledBackOnce(bool movesOn, bool scrolls)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true, ScrollEvents = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" },
            // The list cannot be scrolled until testing has ended, as when the return during testing failed.
            Before = (list, _) =>
            {
                if (scrolls && list.Stuck && list.Rig.Markers.Any(marker => marker.StartsWith("Recorder screen investigation", StringComparison.Ordinal) &&
                    marker.Contains(": ended.", StringComparison.Ordinal)))
                {
                    list.Stuck = false;
                }
            }
        };
        var service = list.Build();
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs == 1)
                {
                    // Well past the mapped part, as the feed loads more on the way.
                    for (var page = 0; page < 12; page++)
                    {
                        list.Move(380);
                    }
                    // Off the loading row, which mapping saw too, so only items mapping never saw are shown.
                    list.Move(-60);
                    list.Stuck = true;
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ =>
            {
                list.Settle();
                return Task.CompletedTask;
            });
        var asked = new List<string>();
        var movedOn = false;

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                var compare = snapshot.App.Items!.Nodes.Single(node => node.Text == "Compare");
                return Task.FromResult(new AndroidScreenDiscovery([Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]), null));
            },
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree",
                [Match(snapshot.App.Items!.Nodes.Single(node => node.Text == "Compare"))])),
            (message, _) =>
            {
                asked.Add(message);
                return Task.FromResult(false);
            }, marker =>
            {
                var kept = list.Rig.Marker(marker);
                // The feed moves on by itself once the first testing has ended, past every item seen. Testing stopped at
                // the first Tab, so a later visit runs direct touch, which had not begun.
                if (movesOn && !movedOn && marker.StartsWith("Recorder screen investigation", StringComparison.Ordinal) &&
                    marker.Contains(": ended.", StringComparison.Ordinal))
                {
                    movedOn = true;
                    for (var page = 0; page < 3; page++)
                    {
                        list.Move(380);
                    }
                    // One item short of where that leaves it, so the kinds of item in view do not begin as they did at the
                    // start: a tree with the start's shape is the start's screen by the graph's rule, whatever its items say.
                    list.Move(-50);
                }
                return kept;
            }, null, token));

        Assert.Contains("the recorder could not return to the start", report.Screens[0].Input!.Status);
        if (!movesOn)
        {
            // The items the list was left showing passed the scope checks during testing, so they are the screen's own.
            Assert.DoesNotContain(list.Rig.Markers, marker => marker.Contains("scrolling the list back", StringComparison.Ordinal));
            Assert.Empty(asked);
            Assert.Single(report.Graph!.Screens);
            return;
        }
        Assert.Contains(list.Rig.Markers, marker => marker.Contains("the app is on a screen with the shape of Screen 1 and its list " +
            "scrolled to items not seen before; scrolling the list back to the start", StringComparison.Ordinal));
        if (scrolls)
        {
            Assert.Contains(list.Rig.Markers, marker => marker.Contains("the scroll back ended. The app is on Screen 1.", StringComparison.Ordinal));
            Assert.Empty(asked);
            Assert.Equal(0, list.Offset);
            Assert.Contains(list.Rig.Markers, marker => marker.Contains("investigating Screen 1, remaining methods only.", StringComparison.Ordinal));
            return;
        }
        // A list that still cannot be scrolled: the scroll back is tried once, and the placement host places the phone on
        // Screen 1 with its list where it was left, as a state of it, so the tester is not asked and the remaining methods
        // run there.
        Assert.Single(list.Rig.Markers, marker => marker.Contains("putting it back as it was when investigated", StringComparison.Ordinal));
        Assert.Contains(list.Rig.Markers, marker => marker.Contains("the scroll back ended. The app is on Screen 1.", StringComparison.Ordinal));
        Assert.Empty(asked);
        Assert.Contains(list.Rig.Markers, marker => marker.Contains("investigating Screen 1, remaining methods only.", StringComparison.Ordinal));
    }

    [Fact]
    public void ScrollEventsShowAPullPastTheRangeOnlyWhereTheListCannotBeThere()
    {
        static AndroidAccessibilityEvent Scroll(int y, int max, int items) =>
            new()
            {
                Index = 5, EventType = 4096, EventTypeName = "TYPE_VIEW_SCROLLED", EventTimeMilliseconds = 1, ReceivedPhoneNanoseconds = 1,
                HandledPhoneNanoseconds = 1, WindowId = 11, ScrollY = y, MaxScrollY = max, ItemCount = items, FromIndex = 0
            };

        // A list view at its start pulled either way; a scroll view past its range.
        Assert.True(AndroidListMotion.IsPulled(Scroll(-14, 0, 12), AndroidScrollAxis.Vertical));
        Assert.True(AndroidListMotion.IsPulled(Scroll(15, 0, 12), AndroidScrollAxis.Vertical));
        Assert.True(AndroidListMotion.IsPulled(Scroll(1210, 1200, 0), AndroidScrollAxis.Vertical));
        // A scroll view within its range, and a view that gives neither a range nor item positions.
        Assert.False(AndroidListMotion.IsPulled(Scroll(600, 1200, 0), AndroidScrollAxis.Vertical));
        Assert.False(AndroidListMotion.IsPulled(Scroll(600, 0, 0), AndroidScrollAxis.Vertical));
        Assert.False(AndroidListMotion.IsPulled(Scroll(0, 0, 12), AndroidScrollAxis.Vertical));
    }

    [Theory]
    [InlineData("long-click")]
    [InlineData("touch")]
    public async Task WhenTestingStopsWhileTheListIsScrolledItIsScrolledBackUnlessThePhoneWasTouched(string stop)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                list.Move(200);
                if (stop == "long-click")
                {
                    list.Rig.Event("TYPE_VIEW_LONG_CLICKED", Node(3, new(100, 320, 200, 470)));
                }
                else
                {
                    list.Rig.Input = new(1, 0, false);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        if (stop == "long-click")
        {
            Assert.Contains("Android reported an unexpected action (TYPE_VIEW_LONG_CLICKED).", report.Status);
            Assert.Contains("After testing stopped, the recorder scrolled the mapped list back to the start with 1 input, and the items " +
                "shown at the start of testing were where they were (observation from the tree).", report.Status);
            Assert.Equal(0, list.Offset);
        }
        else
        {
            Assert.Contains("Physical phone input was detected.", report.Status);
            Assert.DoesNotContain("After testing stopped", report.Status);
            Assert.Equal(200, list.Offset);
        }
    }

    [Fact]
    public async Task AnInputAfterWhichTheListRunsOnPastAPageIsListedForManualReview()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 40);
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                // The first key scrolls the list one item, then it runs on by itself far past a page.
                if (++tabs == 1)
                {
                    list.Move(50);
                    list.Move(1000);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        var ran = Assert.Single(report.ListRanOn);
        Assert.StartsWith("After Tab 1, the mapped list moved on: Android's scroll events ", ran);
        Assert.Contains("going from position 1 to position 21 in its item order, more than the 8 items Android reported in view as it began", ran);
        Assert.EndsWith("Listed for manual review (observation from the events; what in the app moved the list is not known).", ran);
        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATreeReadWhileTheListScrollsIsReadAgainOnceItSettles(bool completes)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs == 1)
                {
                    list.Incomplete = true;
                    list.Move(200);
                }
            }
        };
        var settles = 0;
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ =>
            {
                // The list scrolls on a little and then stops; its tree is read whole once it has.
                if (list.Incomplete && ++settles <= 2)
                {
                    list.Incomplete = !completes || settles < 2;
                    list.Move(20);
                }
                return Task.CompletedTask;
            });
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        if (completes)
        {
            Assert.Equal("Investigation finished on the selected viewport.", report.Status);
            Assert.Equal(0, list.Offset);
        }
        else
        {
            // Once the list stopped sending scroll events, an incomplete tree still stops testing.
            Assert.StartsWith("The live Android tree was incomplete.", report.Status);
        }
    }

    /// <summary>A plan with a proposal for each item of the list in view whole, and those items in order, top first.</summary>
    private static (AndroidInvestigationInventory Plan, AndroidTreeNode[] Rows) WholeItems(AndroidInteractionSnapshot current, ScrollingList list)
    {
        var rows = current.App.Items!.Nodes.Where(node => node.Parent == 1 && node.Text is not null &&
            node.Bounds.Bottom - node.Bounds.Top == 50).OrderBy(node => node.Bounds.Top).ToArray();
        var plan = AndroidProposalInputPlan.Build(current, [.. rows.Select(node => Proposal(node.Text, node.Bounds))],
            new("Fixture tree", [.. rows.Select(Match)]));
        return (plan, rows);
    }

    private sealed class ScrollingList
    {
        internal readonly Rig Rig = new();
        internal readonly List<(AndroidInteractionPoint From, AndroidInteractionPoint To)> Drags = [];
        internal readonly List<TimeSpan> Durations = [];
        internal readonly List<AndroidListQuestion> Questions = [];

        /// <summary>
        /// When true, the list is a control that holds a value: each scroll action it accepts changes the value its state
        /// description gives by one, the other way for the other way, and moves nothing, as a seek bar does.
        /// </summary>
        internal bool HoldsValue { get; init; }

        /// <summary>The value a <see cref="HoldsValue"/> list gives.</summary>
        internal int Value { get; set; } = 5;

        /// <summary>The bounds of a window of the app open in front of the screen, as a selector's list; null for none.</summary>
        internal AndroidNodeBounds? Popup { get; private set; }

        /// <summary>Opens a window of the app in front of the screen, as a selector's list opens on a touch and hold.</summary>
        internal void OpenPopup(AndroidNodeBounds bounds)
        {
            Popup = bounds;
            Show();
        }

        /// <summary>Closes the window of the app in front, as Back or a tap outside it does.</summary>
        internal void ClosePopup()
        {
            Popup = null;
            Show();
        }

        /// <summary>
        /// The bounds of a panel open in the screen's own window, holding one option row; null for none. Inside the list it
        /// is part of the list's content with a class naming a dialog, as a web page's dropdown in a web view is; with
        /// <see cref="PanelOutside"/> it is beside the list, over the screen, declared dismissable.
        /// </summary>
        internal AndroidNodeBounds? Panel { get; private set; }

        /// <summary>When true, <see cref="Panel"/> is over the screen outside the list rather than in the list's content.</summary>
        internal bool PanelOutside { get; init; }

        /// <summary>
        /// When true, the screen has a layer of its own over the whole window, holding a part at its top, as a search bar's
        /// layer over a map can be: shown while the list is at its start, and still in the tree but shrunk and reported as
        /// not visible to the user while the list is scrolled, as when content moved over it hides it.
        /// </summary>
        internal bool HidingLayer { get; init; }

        /// <summary>When true, the <see cref="HidingLayer"/> holds one more part once the list has been scrolled and comes back.</summary>
        internal bool LayerGains { get; init; }

        private bool _layerHidden;

        /// <summary>When true, the panel's node is in the tree but Android reports it as not visible to the user.</summary>
        internal bool PanelHidden { get; init; }

        /// <summary>When true, the open panel hides the list's items from the tree, as a web page's dropdown list can.</summary>
        internal bool PanelHides { get; init; }

        /// <summary>
        /// The bounds of a control over the list that responds to a touch, child of the screen rather than of the list, as a
        /// web page's large button can be; null for none.
        /// </summary>
        internal AndroidNodeBounds? Cover { get; set; }

        /// <summary>Opens a panel in the screen's own window, as a tap on a dropdown does.</summary>
        internal void OpenPanel(AndroidNodeBounds bounds)
        {
            Panel = bounds;
            Show();
        }

        /// <summary>Closes the panel in the screen's own window, as a tap outside it or Back does.</summary>
        internal void ClosePanel()
        {
            Panel = null;
            Show();
        }

        /// <summary>The class of each item; null for Android's default.</summary>
        internal Func<int, string?>? Classes { get; init; }

        /// <summary>Called each time the recorder waits for motion to settle.</summary>
        internal Action<ScrollingList>? Settled { get; set; }
        private int _items;
        private readonly int _labels;
        private long _tree = 2;
        private ulong _frame = 1;
        private bool _left;
        private bool _loaderShown;

        internal ScrollingList(int items, int labels = 0)
        {
            _items = items;
            _labels = labels;
        }

        internal int Offset { get; set; }
        internal int Actions { get; private set; }

        /// <summary>The item that has input focus, as after a Tab key; null for none.</summary>
        internal int? Focus { get; set; }

        /// <summary>When the phone app took each tree, in phone time.</summary>
        internal long At { get; set; } = Started - 30_000_000;

        /// <summary>
        /// Moves input focus to the item, scrolling it into view whole when it is not, with Android's focus event, as a Tab
        /// key does.
        /// </summary>
        internal void FocusOn(int item)
        {
            Focus = item;
            OnCompare = false;
            At = TreesBeforeEvents ? Started + 40_000_000 : Started + 100_000_000;
            var top = item * 50;
            if (top < Offset || top + 50 > Offset + Length - 20)
            {
                Move(Math.Max(0, top - 300) - Offset);
            }
            else
            {
                Show();
                if (LaysOutOnFocus)
                {
                    Scrolled();
                }
            }
            Rig.Event(TalkBack ? AndroidTalkBackSignals.Focus : "TYPE_VIEW_FOCUSED", FocusedNode!, Started + 10_000_000);
        }

        /// <summary>
        /// Moves focus to the "Compare" button, drawn over the list and after it in the window's order, with Android's focus
        /// event, as Explore by Touch on it or a swipe to it does with TalkBack.
        /// </summary>
        internal void FocusCompare()
        {
            (Focus, OnCompare) = (null, true);
            At = Started + 100_000_000;
            Show();
            Rig.Event(TalkBack ? AndroidTalkBackSignals.Focus : "TYPE_VIEW_FOCUSED", FocusedNode!, Started + 10_000_000);
        }

        /// <summary>True while focus is on the "Compare" button.</summary>
        internal bool OnCompare { get; private set; }

        /// <summary>When true, Android reports that the "Compare" button can take input focus.</summary>
        internal bool CompareFocusable { get; init; }

        /// <summary>
        /// When true, moving focus to an item in view sends Android's scroll event from the list though nothing moved, as a
        /// list view does when it lays out its rows again.
        /// </summary>
        internal bool LaysOutOnFocus { get; init; }

        /// <summary>When true, the trees taken after a focus move were read before the list's scroll event reached the recorder.</summary>
        internal bool TreesBeforeEvents { get; init; }

        /// <summary>
        /// When true, each picture is shown 0.18 s after the one before, in phone time, as a phone's video gives them, so
        /// the recorder can tell motion from them, and the picture after a scroll action or drag 0.45 s after, as the list
        /// animates the scroll; otherwise every picture has the same time.
        /// </summary>
        internal bool Timed { get; init; }

        private long _shownAt = Started - 40_000_000;
        private bool _scrolling;

        /// <summary>When true, the picture shows a scroll bar at the list's edge in the first picture after the list moved.</summary>
        internal bool ScrollBar { get; init; }

        private int _drawnAt;

        /// <summary>Shows the same screen in this many more pictures, as a phone left alone does.</summary>
        internal void Still(int pictures)
        {
            for (var picture = 0; picture < pictures; picture++)
            {
                Show();
            }
        }

        /// <summary>A fresh tree read the recorder asked for, which starts after the events sent so far.</summary>
        internal void Reread()
        {
            At = Started + 100_000_000;
            Show();
        }

        internal AndroidTreeNode? FocusedNode { get; private set; }

        /// <summary>When true, <see cref="Focus"/> is TalkBack's accessibility focus, as after a swipe, not input focus.</summary>
        internal bool TalkBack { get; init; }

        /// <summary>
        /// How far a drag's finger moves before the content follows it, as Android's touch slop: the content moves by the
        /// finger's travel less this, and not at all for less; 0 for none.
        /// </summary>
        internal int Slop { get; init; }

        /// <summary>
        /// How much further than the finger's travel the content moves after a drag that moved it, as a list that carries
        /// on a little after the finger lifts; 0 for none.
        /// </summary>
        internal int Overshoot { get; init; }

        /// <summary>
        /// The overshoot of each drag in turn, counted from the first drag sent, round again after the last, as a list
        /// whose carry after the finger lifts varies does; null for <see cref="Overshoot"/> every time.
        /// </summary>
        internal int[]? Overshoots { get; init; }

        /// <summary>When true, a drag is not sent, as while TalkBack's touch exploration is on.</summary>
        internal bool TouchExploration { get; set; }

        /// <summary>
        /// When true, a backward scroll action that reaches the start with distance still to go carries the list past it,
        /// with Android's scroll position at -15, and throws it forward a whole step, with Android's scroll events, as
        /// Android's list view does.
        /// </summary>
        internal bool Overfling { get; init; }

        /// <summary>When true, each item gives its place in the list in Android's collection item information.</summary>
        internal bool ItemPositions { get; init; }

        /// <summary>
        /// With <see cref="ItemPositions"/>, the place given is the item's row on screen, counted from the first in view, not
        /// its place in the list, as an app that numbers the rows it shows does.
        /// </summary>
        internal bool PositionsOnScreen { get; init; }

        /// <summary>
        /// How far a scroll action moves the list, in pixels; null for the list's height. Less leaves part of the last
        /// view in view, as a list view does when it scrolls by its height less its padding.
        /// </summary>
        internal int? ActionStep { get; init; }

        /// <summary>When true, the list can no longer be scrolled: the action is refused and a drag does not move it.</summary>
        internal bool Stuck { get; set; }

        /// <summary>When false, Android's scroll events give no item positions, as from a view that is not a list of items.</summary>
        internal bool EventPositions { get; set; } = true;

        /// <summary>Scrolls the list by itself, as input under test can, with Android's scroll event.</summary>
        internal void Move(int by)
        {
            Offset = Math.Clamp(Offset + by, 0, End);
            Show();
            Scrolled();
        }

        /// <summary>Android's scroll event from the list, with its item positions as a list view gives them.</summary>
        private void Scrolled(int scrollY = 0)
        {
            Rig.Event("TYPE_VIEW_SCROLLED", Node(1, ListBox) with { ClassName = "android.widget.ListView" }, itemCount: EventPositions ? Shown : -1,
                fromIndex: EventPositions ? Offset / 50 : -1, toIndex: EventPositions ? Math.Min(Shown, (Offset + Length + 49) / 50) - 1 : -1, scrollY: scrollY != 0 ? scrollY : _rest,
                scrollDeltaY: ScrollDeltas is { } delta ? delta(Offset - _reported) : 0);
            _reported = Offset;
        }

        /// <summary>
        /// When set, each scroll event gives a scroll distance: what the function makes of how far the list moved since the
        /// last event, as Android's getScrollDeltaY does where the view sets it; Android's -1 for a distance it does not know.
        /// </summary>
        internal Func<int, int>? ScrollDeltas { get; init; }

        /// <summary>
        /// When set, once this many scroll actions or drags, either way, have moved the list, each later one sends a content change
        /// event from the list and no scroll event, as a list moved by its layout does.
        /// </summary>
        internal int? LayoutAfter { get; set; }

        /// <summary>When false, a drag is sent but does not move the list, as in a list that takes no drags; actions still do.</summary>
        internal bool Draggable { get; set; } = true;

        private int _forwards;

        private int _reported;

        /// <summary>
        /// The scroll position Android gives on every scroll event once the list has been scrolled to its start, past its
        /// range, as a list view that rests there does; 0 for none.
        /// </summary>
        internal int RestsAt { get; init; }

        private int _rest;

        /// <summary>The pull for each pull at the start after the first; null for the same as <see cref="PullAtStart"/>.</summary>
        internal int? LaterPull { get; init; }

        private int _pulls;

        /// <summary>
        /// Pixels the list is pulled down by a scroll action back at its start, as a list that stretches at its edge is,
        /// with Android's scroll position at -14; 0 for none. The pull is released by the second motion settle after it.
        /// </summary>
        internal int PullAtStart { get; init; }

        /// <summary>When false, the pull is never released, so every tree read after it shows the list pulled.</summary>
        internal bool Releases { get; init; } = true;

        private int _pull;
        private int _settles;

        /// <summary>The recorder waited for motion to settle.</summary>
        internal void Settle()
        {
            Settled?.Invoke(this);
            if (_pull != 0 && Releases && ++_settles >= 2)
            {
                _pull = 0;
                Show();
            }
        }

        /// <summary>
        /// When true, the loading row gives way to more items only once the phone has been left alone for 3 watch waits,
        /// as a feed's does when its next items take a while to load; the items load with Android's scroll event.
        /// </summary>
        internal bool LoadsWhenIdle { get; init; }

        private int _idle;

        /// <summary>One watch wait passed.</summary>
        internal void Tick()
        {
            if (LoadsWhenIdle && _loaderShown && Growing && ++_idle >= 3)
            {
                _items = Limit is { } limit ? Math.Min(limit, _items + More) : _items + More;
                Show();
                Scrolled();
            }
        }

        /// <summary>
        /// The backward scroll action, counted from 1 among those sent while the list was not at its start, that instead
        /// runs the list forward a page, with Android's scroll events where <see cref="ScrollEvents"/>, as a list that
        /// moves on by itself does; 0 for none.
        /// </summary>
        internal int RunsOnBack { get; init; }

        private int _backs;

        /// <summary>When true, each tree published says Android listed children it could not read, as mid-scroll.</summary>
        internal bool Incomplete { get; set; }

        /// <summary>When false, the scroll action is accepted but does not move the content.</summary>
        internal bool Moves { get; init; } = true;

        /// <summary>When false, the box neither scrolls nor offers scroll actions.</summary>
        internal bool Container { get; init; } = true;

        /// <summary>
        /// When true, once the list has moved from its start Android lists it after the heading beside it rather than
        /// before, as a parent can list its children in another order after a layout, so its child position changes.
        /// </summary>
        internal bool Reorders { get; init; }

        /// <summary>Called before each action or drag with how many have been sent.</summary>
        internal Action<ScrollingList, int>? Before { get; init; }

        /// <summary>Called before each scroll action, after <see cref="Before"/>, with how many actions have been sent.</summary>
        internal Action<ScrollingList, int>? BeforeAction { get; init; }

        /// <summary>
        /// How many items load each time the loading row at the end has been shown, as a feed does; 0 for a list that
        /// does not grow. The loading row is a row of its own kind, and the new items take its place.
        /// </summary>
        internal int More { get; init; }

        /// <summary>The most items a growing list loads; null for one that never ends.</summary>
        internal int? Limit { get; init; }

        /// <summary>When true, the list gives its row count in Android's collection information.</summary>
        internal bool Rows { get; init; }

        /// <summary>
        /// When set, each item holds a button with these words, at the same place in every item, and focus goes to the
        /// button rather than the item, as a feed's "Read story" buttons do; null for none.
        /// </summary>
        internal string? Button { get; init; }

        /// <summary>When true, each accepted scroll action sends Android's scroll event with the item count.</summary>
        internal bool ScrollEvents { get; init; }

        /// <summary>When false, the items have no words in the tree, as in a canvas: only the picture shows them.</summary>
        internal bool Words { get; init; } = true;

        /// <summary>The view id of each item, which gives its kind by shape; null for one kind.</summary>
        internal Func<int, string?>? Kinds { get; init; }

        /// <summary>The model's answer about the list; null when no model question is configured.</summary>
        internal Func<AndroidListQuestion, AndroidListAnswer>? Ask { get; init; }

        private bool Growing => More > 0 && (Limit is null || _items < Limit);
        private int Shown => _items + (Growing ? 1 : 0);

        private int Length => ListBox.Bottom - ListBox.Top;
        private int End => Math.Max(0, Shown * 50 - Length);

        internal void Leave()
        {
            _left = true;
            Rig.PublishInFront(++_tree, 40, "org.example.other", Started - 30_000_000);
        }

        /// <summary>Shows the list again after <see cref="Leave"/>, where it was, as the app opened again from its launcher entry.</summary>
        internal void Return()
        {
            _left = false;
            Show();
        }

        internal AndroidInteractionExploration Build(bool scrolling = true)
        {
            Show();
            var service = Rig.Service(() => throw new InvalidOperationException("No tap is sent while mapping."));
            service.ConfigureQuietWatch(TimeSpan.Zero, _ => Task.CompletedTask);
            service.ConfigureInvestigation((_, _, _, _) => throw new InvalidOperationException("No input is sent while mapping."),
                () => new ModeRig(), _ => Task.CompletedTask, settleMotion: _ =>
                {
                    Settle();
                    return Task.CompletedTask;
                });
            if (scrolling)
            {
                service.ConfigureScrolling(Scroll, Drag);
            }
            if (Ask is { } ask)
            {
                service.AskAboutListsWith((question, _) =>
                {
                    Questions.Add(question);
                    return Task.FromResult(ask(question));
                });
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
            BeforeAction?.Invoke(this, Actions);
            token.ThrowIfCancellationRequested();
            Actions++;
            _scrolling = true;
            _idle = 0;
            Assert.Equal(ListBox, target.Bounds);
            if (Stuck)
            {
                return Reply("refused");
            }
            var back = action != AndroidScrollAction.Forward;
            if (back && Offset == 0 && PullAtStart > 0 && _pull == 0)
            {
                (_pull, _settles) = (_pulls++ == 0 ? PullAtStart : LaterPull ?? PullAtStart, 0);
                Show();
                Scrolled(scrollY: -14);
                return Reply("accepted");
            }
            _pull = 0;
            if (back && Offset > 0 && Overfling && Offset < Length)
            {
                Offset = 0;
                Show();
                Scrolled(scrollY: -15);
                Offset = Math.Min(End, Length);
                Show();
                Scrolled();
                return Reply("accepted");
            }
            if (back && Offset > 0 && ++_backs == RunsOnBack)
            {
                if (ScrollEvents)
                {
                    Scrolled();
                }
                Offset = Math.Clamp(Offset + Length, 0, End);
                Show();
                if (ScrollEvents)
                {
                    Scrolled();
                }
                return Reply("accepted");
            }
            if (HoldsValue)
            {
                Value += action == AndroidScrollAction.Forward ? 1 : -1;
                Show();
                return Reply("accepted");
            }
            if (!Moves)
            {
                return Reply("accepted");
            }
            var step = ActionStep ?? Length;
            var to = Math.Clamp(Offset + (action == AndroidScrollAction.Forward ? step : -step), 0, End);
            if (to == Offset)
            {
                return Reply("refused");
            }
            Offset = to;
            if (Offset == 0 && RestsAt != 0)
            {
                _rest = RestsAt;
            }
            Show();
            if (LayoutAfter is { } after && ++_forwards > after)
            {
                // Moved by its layout, as a panel is: content change events from the list and no scroll event.
                Rig.Event(AndroidTalkBackSignals.ContentChanged, Node(1, ListBox) with { ClassName = "android.widget.ListView" }, contentChanges: 1);
            }
            else if (ScrollEvents)
            {
                Scrolled();
            }
            return Reply("accepted");
        }

        private Task<CompanionNavigationReply> Drag(AndroidTalkBackScope scope, AndroidInteractionPoint from, AndroidInteractionPoint to,
            TimeSpan length, CancellationToken token)
        {
            Before?.Invoke(this, Actions + Drags.Count);
            token.ThrowIfCancellationRequested();
            if (TouchExploration)
            {
                return Reply("direct-touch-unavailable");
            }
            _scrolling = true;
            Drags.Add((from, to));
            Durations.Add(length);
            _idle = 0;
            _pull = 0;
            if (Stuck || !Draggable)
            {
                return Reply("dispatched");
            }
            var travel = to.Y - from.Y;
            var was = Offset;
            var past = Overshoots is { Length: > 0 } each ? each[(Drags.Count - 1) % each.Length] : Overshoot;
            var carried = Math.Abs(travel) > Slop ? Math.Abs(travel) - Slop + past : 0;
            Offset = Math.Clamp(Offset - Math.Sign(travel) * carried, 0, End);
            Show();
            if (Offset != was && LayoutAfter is { } after && ++_forwards > after)
            {
                Rig.Event(AndroidTalkBackSignals.ContentChanged, Node(1, ListBox) with { ClassName = "android.widget.ListView" }, contentChanges: 1);
            }
            // As Android does, a list that a drag moved sends its scroll event.
            else if (ScrollEvents && Offset != was)
            {
                Scrolled();
            }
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
            // A loading row that was shown gives way to the next items, as a feed's does once they have loaded.
            if (_loaderShown && Growing && !LoadsWhenIdle)
            {
                _items = Limit is { } limit ? Math.Min(limit, _items + More) : _items + More;
            }
            var nodes = new List<AndroidTreeNode>
            {
                Node(0, Viewport),
                Container
                    ? Node(1, ListBox) with
                    {
                        Parent = 0, ClassName = "android.widget.ListView", Scrollable = true,
                        // As Android does, the list offers to scroll only the ways it still can.
                        Actions = [.. Offset < End ? [new AndroidNodeAction(AndroidScrollContainers.ScrollForwardId, null)] : Array.Empty<AndroidNodeAction>(),
                            .. Offset > 0 ? [new AndroidNodeAction(AndroidScrollContainers.ScrollBackwardId, null)] : Array.Empty<AndroidNodeAction>()],
                        CollectionInfo = Rows ? new(Shown, 1, false, 0) : null,
                        StateDescription = HoldsValue ? $"{Value} of 10" : null
                    }
                    : Node(1, ListBox) with { Parent = 0, ClassName = "android.widget.LinearLayout" },
                Node(2, new(0, 0, 300, 60)) with { Parent = 0, Text = "Products", Heading = true },
                Node(3, new(100, 320, 200, 470)) with
                {
                    Parent = 0, Text = "Compare", Clickable = true, ClassName = "android.widget.Button", Focusable = CompareFocusable,
                    Focused = !TalkBack && OnCompare, AccessibilityFocused = TalkBack && OnCompare
                },
            };
            if (OnCompare)
            {
                FocusedNode = nodes[^1];
            }
            var picture = Paint();
            _loaderShown = false;
            var first = Offset / 50;
            for (var item = first; !(PanelHides && Panel is not null) && item < Shown && item * 50 - Offset + _pull < Length; item++)
            {
                var top = ListBox.Top + item * 50 - Offset + _pull;
                var box = new AndroidNodeBounds(0, Math.Max(ListBox.Top, top), 300, Math.Min(ListBox.Bottom, top + 50));
                var label = _labels > 0 ? item % _labels : item;
                if (item == _items)
                {
                    _loaderShown = true;
                    nodes.Add(Node(nodes.Count, box) with { Parent = 1, Text = Words ? "Loading more" : null, ViewId = "loading" });
                    continue;
                }
                var onItem = Button is null && item == Focus;
                nodes.Add(Node(nodes.Count, box) with
                {
                    Parent = 1, Text = Words ? $"Item {label + 1}" : null, Clickable = Button is null, ViewId = Kinds?.Invoke(item),
                    ClassName = Classes?.Invoke(item),
                    CollectionItemInfo = ItemPositions ? new(PositionsOnScreen ? item - first : item, 1, 0, 1, false, null, null) : null,
                    Focusable = onItem, Focused = !TalkBack && onItem, AccessibilityFocused = TalkBack && onItem
                });
                if (onItem)
                {
                    FocusedNode = nodes[^1];
                }
                if (Button is { } button && top + 40 > ListBox.Top && top + 10 < ListBox.Bottom)
                {
                    var onButton = item == Focus;
                    nodes.Add(Node(nodes.Count, new(200, Math.Max(ListBox.Top, top + 10), 290, Math.Min(ListBox.Bottom, top + 40))) with
                    {
                        Parent = nodes.Count - 1, Text = button, Clickable = true, ClassName = "android.widget.Button",
                        Focusable = true, Focused = !TalkBack && onButton, AccessibilityFocused = TalkBack && onButton
                    });
                    if (onButton)
                    {
                        FocusedNode = nodes[^1];
                    }
                }
                // Each item is drawn in a shade of its own, with a dark line at its top, so the picture shows the content move.
                var shade = (byte)(40 + label * 37 % 200);
                Colour(picture, box, shade, (byte)(255 - shade), 128);
                if (top >= ListBox.Top)
                {
                    Colour(picture, new(0, top, 300, Math.Min(ListBox.Bottom, top + 2)), 0, 0, 0);
                }
            }
            if (Reorders && Offset > 0)
            {
                // The list and the heading swap places in the window's list, and the list's items follow it.
                static int Swap(int index) => index switch { 1 => 2, 2 => 1, _ => index };
                nodes = nodes.Select(node => node with { Index = Swap(node.Index), Parent = node.Parent is { } up ? Swap(up) : null })
                    .OrderBy(node => node.Index).ToList();
                FocusedNode = FocusedNode is { } focused ? nodes.First(node => node.Bounds == focused.Bounds && node.Text == focused.Text) : null;
            }
            if (Panel is { } panel)
            {
                nodes.Add(Node(nodes.Count, panel) with
                {
                    Parent = PanelOutside ? 0 : 1, ClassName = PanelOutside ? "android.widget.FrameLayout" : "android.app.AlertDialog",
                    Dismissable = PanelOutside, VisibleToUser = !PanelHidden
                });
                nodes.Add(Node(nodes.Count, new(panel.Left, panel.Top, panel.Right, panel.Top + 40)) with
                {
                    Parent = nodes.Count - 1, Text = "Option", Clickable = true
                });
            }
            if (HidingLayer)
            {
                var shown = Offset == 0;
                _layerHidden |= !shown;
                var layer = nodes.Count;
                nodes.Add(Node(layer, shown ? Viewport : new(0, 0, 300, 300)) with
                {
                    Parent = 0, ClassName = "android.widget.FrameLayout", ViewId = "layer", VisibleToUser = shown
                });
                nodes.Add(Node(layer + 1, shown ? new(0, 0, 300, 100) : new(0, 0, 300, 10)) with
                {
                    Parent = layer, ClassName = "android.view.ViewGroup", ViewId = "layer_top", VisibleToUser = shown
                });
                if (LayerGains && shown && _layerHidden)
                {
                    nodes.Add(Node(layer + 2, new(20, 20, 280, 80)) with
                    {
                        Parent = layer + 1, Text = "Suggestion", Clickable = true, VisibleToUser = true
                    });
                }
            }
            if (Cover is { } cover)
            {
                nodes.Add(Node(nodes.Count, cover) with { Parent = 0, Text = "Choose", Clickable = true, ClassName = "android.widget.Button" });
            }
            if (Popup is { } popup)
            {
                // A window of the app in front, as a selector's list: the screen's window behind it is no longer active.
                Rig.PublishWindows(++_tree, [
                    App with { Active = false, Focused = false, Items = nodes },
                    App with { Id = 41, Layer = 1, Bounds = popup, Focused = true, Title = "Choices",
                        Items = [Node(0, popup) with { WindowId = 41, ClassName = "android.widget.ListView" }] }]);
            }
            else
            {
                Rig.Publish(++_tree, nodes: nodes, at: At, accessibilityFocused: TalkBack && (Focus is not null || OnCompare), missingChildren: Incomplete ? 1 : 0);
            }
            if (ScrollBar && Offset != _drawnAt)
            {
                // As Android's lists do, a scroll bar shows at the list's edge for a while after it moved, then fades.
                Colour(picture, new(290, ListBox.Top, 300, ListBox.Top + 140), 20, 20, 20);
            }
            _drawnAt = Offset;
            _shownAt += _scrolling ? 450_000_000 : 180_000_000;
            _scrolling = false;
            Rig.Preview.Publish(1, ++_frame, 300, 500, picture, Timed ? _shownAt : Started - 40_000_000);
        }
    }
}
