using System.Text.Json;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3, steps 1 and 2 of docs/architecture/android-screen-understanding-plan.md:
// finding the containers that scroll, naming one so the companion can act on
// it, and judging a scroll step by what the trees show, not by Android's answer.
public sealed class AndroidScrollContainersTests
{
    private const string PackageName = "org.example.synthetic";
    private static readonly AndroidAccessibilityWindow App = new()
    {
        Id = 11, DisplayId = 0, Type = 1, TypeName = "TYPE_APPLICATION", Active = true, Bounds = new(0, 0, 300, 1000)
    };
    private static readonly AndroidNodeBounds Page = new(0, 100, 300, 900);

    [Fact]
    public void ContainersAreFoundWithTheirAxisTheMainOneAndWhatTheyAreInside()
    {
        var containers = AndroidScrollContainers.Find(LongPage());

        Assert.Equal(new[] { 1, 4, 7 }, containers.Select(container => container.Node));
        var page = containers[0];
        Assert.True(page.Main);
        Assert.Equal(AndroidScrollAxis.Vertical, page.Axis);
        Assert.Null(page.Parent);
        Assert.Equal(AndroidScrollAction.Forward, page.Forward);
        Assert.Equal(AndroidScrollAction.Up, page.Backward);
        // The cards offer only forward and backward; their layout says sideways.
        var cards = containers[1];
        Assert.False(cards.Main);
        Assert.Equal(AndroidScrollAxis.Horizontal, cards.Axis);
        Assert.Equal(1, cards.Parent);
        var list = containers[2];
        Assert.Equal((50, 1), (list.Rows, list.Columns));
        Assert.Equal(AndroidScrollAxis.Vertical, list.Axis);
        Assert.Equal(1, list.Parent);
    }

    [Fact]
    public void AContainerOffTheScreenIsNotFound()
    {
        var nodes = LongPage().Select(node => node.Index == 4 ? node with { VisibleToUser = false } : node).ToArray();

        Assert.DoesNotContain(4, AndroidScrollContainers.Find(nodes).Select(container => container.Node));
    }

    [Fact]
    public void AContainerIsNamedByItsChildPositionsAndFoundAgainOnlyUnchanged()
    {
        var nodes = LongPage();
        var target = AndroidScrollContainers.TargetOf(nodes, 4);

        Assert.Equal(new[] { 0, 0, 1 }, target.Path);
        Assert.Equal(4, AndroidScrollContainers.Locate(nodes, target)?.Index);
        var moved = nodes.Select(node => node.Index == 4 ? node with { Bounds = new(0, 400, 300, 600) } : node).ToArray();
        Assert.Null(AndroidScrollContainers.Locate(moved, target));
        var renamed = nodes.Select(node => node.Index == 4 ? node with { ViewId = "other:id/cards" } : node).ToArray();
        Assert.Null(AndroidScrollContainers.Locate(renamed, target));
    }

    [Fact]
    public void AContainerListedInAnotherPlaceIsFoundAgainByItsViewIdWhenOnlyOneNodeHasIt()
    {
        var nodes = Reordered(LongPage().Select(node => node.Index == 4 ? node with { ViewId = "org.example:id/cards" } : node).ToArray());
        var target = AndroidScrollContainers.TargetOf(LongPage().Select(node =>
            node.Index == 4 ? node with { ViewId = "org.example:id/cards" } : node).ToArray(), 4);

        // The path now leads to the heading, so the cards are found by their class and view id, and named by their new path.
        var found = AndroidScrollContainers.Locate(nodes, target, exactBounds: false);
        Assert.Equal(4, found?.Index);
        Assert.Equal(new[] { 0, 0, 0 }, AndroidScrollContainers.TargetOf(nodes, found!.Index).Path);
        // With exact bounds asked for, bounds that differ are still not the target.
        var moved = nodes.Select(node => node.Index == 4 ? node with { Bounds = new(0, 400, 300, 600) } : node).ToArray();
        Assert.Null(AndroidScrollContainers.Locate(moved, target));
        Assert.Equal(4, AndroidScrollContainers.Locate(moved, target, exactBounds: false)?.Index);
        // A view id used twice in the window names neither.
        var twice = nodes.Select(node => node.Index == 9 ? node with { ClassName = "android.widget.HorizontalScrollView",
            ViewId = "org.example:id/cards" } : node).ToArray();
        Assert.Null(AndroidScrollContainers.Locate(twice, target, exactBounds: false));
    }

    [Fact]
    public void AContainerWithNoViewIdListedInAnotherPlaceIsFoundAgainOnlyAtItsDepthAndBounds()
    {
        var target = AndroidScrollContainers.TargetOf(LongPage(), 4);
        var nodes = Reordered(LongPage());

        Assert.Equal(4, AndroidScrollContainers.Locate(nodes, target, exactBounds: false)?.Index);
        var moved = nodes.Select(node => node.Index == 4 ? node with { Bounds = new(0, 400, 300, 600) } : node).ToArray();
        Assert.Null(AndroidScrollContainers.Locate(moved, target, exactBounds: false));
    }

    // The long page with the heading listed last among its parent's children, as when Android lists a parent's
    // children in another order after a layout: the cards are now the first child, and the list is where they were.
    private static AndroidTreeNode[] Reordered(AndroidTreeNode[] nodes) =>
        nodes.Select(node => node.Index == 3 ? node with { Index = 10 } : node).OrderBy(node => node.Index).ToArray();

    [Fact]
    public void MatchedItemsThatMoveTogetherAreAScroll()
    {
        var before = List(("Alpha", 200), ("Beta", 300), ("Gamma", 400), ("Delta", 500));
        var after = List(("Beta", 200), ("Gamma", 300), ("Delta", 400), ("Epsilon", 500));

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.True(movement.Found);
        Assert.Equal((3, 3, 0, -100), (movement.Matched, movement.Agreeing, movement.ShiftX, movement.ShiftY));
        Assert.Equal((1, 1), (movement.Arrived, movement.Left));
        Assert.True(movement.Moved);
    }

    [Fact]
    public void AnItemAtTheListsBottomEdgeBeforeAndItsTopEdgeAfterIsNotMatchedThoughItsSizeIsTheSame()
    {
        // Android gives bounds cut to the screen, so "Tall" at 850 to 900 before and 100 to 150 after may be the bottom and
        // then the top of one item, with no shift to say. The rows are the list's width, which says nothing across it.
        var before = List(("Alpha", 200), ("Tall", 850), ("Edge", 100));
        var after = List(("Alpha", 150), ("Tall", 100), ("Edge", 850));

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal((1, 1, 0, -50), (movement.Matched, movement.Agreeing, movement.ShiftX, movement.ShiftY));
        // Meeting the same edge on both sides, or no edge on one, is still matched.
        var still = List(("Alpha", 200), ("Tall", 850));
        var moved = List(("Alpha", 150), ("Tall", 800));
        Assert.Equal((2, -50), (AndroidScrollMovement.Compare(still, moved, AndroidScrollContainers.TargetOf(still, 1)).Matched,
            AndroidScrollMovement.Compare(still, moved, AndroidScrollContainers.TargetOf(still, 1)).ShiftY));
    }

    [Fact]
    public void RepeatedWordsAndItemsCutByTheContainerAreNotMatched()
    {
        // Two "Read story" buttons cannot say which moved where, and an item
        // cut by the container's top has a different height on each side.
        var before = List(("Read story", 200), ("Read story", 400), ("Cut", 98));
        var after = List(("Read story", 150), ("Read story", 350), ("Cut", 120));

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal(0, movement.Matched);
        Assert.False(movement.Moved);
    }

    [Theory]
    // Whole before, cut by the list's top after: its bottom says how far it moved.
    [InlineData(300, 350, 100, 120, -230)]
    // Cut by the list's bottom before, whole after: its top says.
    [InlineData(870, 900, 400, 450, -470)]
    // Cut by the list's top on both sides, by different amounts: its bottom says.
    [InlineData(100, 140, 100, 120, -20)]
    // Cut by the list's top before and its bottom after: no edge was whole on both sides.
    [InlineData(100, 130, 880, 900, null)]
    // Whole on both sides but of another size, as an item that grew: neither edge can say.
    [InlineData(300, 350, 300, 380, null)]
    public void AnItemCutOnOneSideOrBothIsMatchedByTheEdgeTheListCutOnNeither(int top, int bottom, int topAfter, int bottomAfter,
        int? shift)
    {
        AndroidTreeNode[] Tree(int start, int end) =>
            [.. List(("Item", 0)).Select(node => node.Index == 2 ? node with { Bounds = new(0, start, 300, end) } : node)];
        var before = Tree(top, bottom);

        var movement = AndroidScrollMovement.Compare(before, Tree(topAfter, bottomAfter), AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal(shift is null ? (0, 0) : (1, shift.Value), (movement.Matched, movement.ShiftY));
    }

    [Fact]
    public void TheWordsForAMoveFollowTheFirstItemWhoseLeadingEdgeMovedAndOtherwiseNameTheEdgeThatDid()
    {
        AndroidTreeNode[] Tree(params (string Text, AndroidNodeBounds Bounds)[] items) =>
        [
            Node(0, null, new(0, 0, 300, 1000)),
            Node(1, 0, Page) with { ClassName = "android.widget.ListView", Scrollable = true },
            .. items.Select((item, place) => Node(place + 2, 1, item.Bounds) with { ClassName = "android.widget.TextView", Text = item.Text })
        ];

        // An item cut by the list's top keeps its top there as the content moves; the item seen whole is the one named.
        var words = AndroidScrollMovement.Described(Tree(("Top", new(0, 100, 300, 150)), ("Next", new(0, 200, 300, 250))),
            Tree(("Top", new(0, 100, 300, 250)), ("Next", new(0, 300, 300, 350))));
        Assert.EndsWith("is 100 pixels further down: \"Next\" had its top at y 200 and now has it at y 300", words);

        // With every item that moved cut by the list's top, its bottom shows the move, and the words say why.
        words = AndroidScrollMovement.Described(Tree(("Top", new(0, 100, 300, 300))), Tree(("Top", new(0, 100, 300, 600))));
        Assert.EndsWith("is 300 pixels further down: \"Top\" had its bottom at y 300 and now has it at y 600 (its top is at an " +
            "edge of the container, where Android cuts an item's bounds, so its other edge shows the move)", words);

        // Across, the same with the left and right edges.
        words = AndroidScrollMovement.Described(Tree(("Side", new(0, 200, 100, 250))), Tree(("Side", new(0, 200, 250, 250))));
        Assert.EndsWith("is 150 pixels further right: \"Side\" had its right edge at x 100 and now has it at x 250 (its left " +
            "edge is at an edge of the container, where Android cuts an item's bounds, so its other edge shows the move)", words);
        words = AndroidScrollMovement.Described(Tree(("Side", new(0, 200, 100, 250)), ("Far", new(150, 200, 200, 250))),
            Tree(("Side", new(0, 200, 150, 250)), ("Far", new(200, 200, 250, 250))));
        Assert.EndsWith("is 50 pixels further right: \"Far\" had its left edge at x 150 and now has it at x 200", words);
    }

    [Fact]
    public void NewWordsBesideItemsThatStayedPutAreAChangeNotAScroll()
    {
        var before = List(("Alpha", 200), ("Highlight 1 of 4", 300));
        var after = List(("Alpha", 200), ("Highlight 2 of 4", 300));

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal((1, 1), (movement.Arrived, movement.Matched));
        Assert.False(movement.Moved);
        Assert.Equal(AndroidScrollOutcome.AcceptedNotMoved, AndroidScrollStep.Judge("accepted", movement));
    }

    [Fact]
    public void AWholePageOfNewItemsIsAScroll()
    {
        var before = List(("Alpha", 200), ("Beta", 300));
        var after = List(("Gamma", 200), ("Delta", 300));

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal((0, 2), (movement.Matched, movement.Arrived));
        Assert.True(movement.Moved);
    }

    // Five labels that come round every 500 pixels, seven rows in view, before and after a step of 400 pixels up: Blue
    // and Green are unique on each side but are other items after the step.
    private static readonly (string, int)[] BeforeLoop =
        [("Red", 100), ("Orange", 200), ("Yellow", 300), ("Green", 400), ("Blue", 500), ("Red", 600), ("Orange", 700)];
    private static readonly (string, int)[] AfterLoop =
        [("Blue", 100), ("Red", 200), ("Orange", 300), ("Yellow", 400), ("Green", 500), ("Blue", 600), ("Red", 700)];

    [Fact]
    public void ItemsWhoseLabelsComeRoundAreMatchedByAndroidsItemPositions()
    {
        var before = Placed(List(BeforeLoop), 0, 1, 2, 3, 4, 5, 6);
        var after = Placed(List(AfterLoop), 4, 5, 6, 7, 8, 9, 10);

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));
        var byWords = AndroidScrollMovement.Compare(List(BeforeLoop), List(AfterLoop), AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal((3, 3, -400, true), (movement.Matched, movement.Agreeing, movement.ShiftY, movement.ByPosition));
        Assert.True(movement.Moved);
        // By words alone the unique labels pair the wrong items, 500 pixels from where they are.
        Assert.Equal((2, 100, false), (byWords.Matched, byWords.ShiftY, byWords.ByPosition));
    }

    [Fact]
    public void ItemsWhoseLabelsComeRoundAreNotPairedByWordsWhenNoPositionIsInViewOnBothSides()
    {
        // The same labels twenty rows on: by words, Yellow, Green and Blue are where they were, though every item is
        // another.
        var before = Placed(List(BeforeLoop), 0, 1, 2, 3, 4, 5, 6);
        var after = Placed(List(BeforeLoop), 20, 21, 22, 23, 24, 25, 26);

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));
        var byWords = AndroidScrollMovement.Compare(List(BeforeLoop), List(BeforeLoop), AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal((0, 0, true), (movement.Matched, movement.ShiftY, movement.ByPosition));
        Assert.Equal((7, 7), (movement.Arrived, movement.Left));
        Assert.True(movement.Moved);
        Assert.Equal((3, 0, false), (byWords.Matched, byWords.ShiftY, byWords.ByPosition));
    }

    [Fact]
    public void ItemsWhoseLabelsComeRoundAreNotPairedByWordsWhenTheOnlyPositionOnBothSidesIsCut()
    {
        // A step of nearly the list's length: row 6, whole before, is cut by the list's top after, and rows 7 to 12
        // follow. By words, Green and Blue moved 150 pixels up; by Android's positions, row 6 moved 630, as its bottom,
        // which the list did not cut, says.
        var before = Placed(List(BeforeLoop), 0, 1, 2, 3, 4, 5, 6);
        var after = Placed(List(("Orange", 100), ("Yellow", 150), ("Green", 250), ("Blue", 350), ("Red", 450), ("Orange", 550),
            ("Yellow", 650)), 6, 7, 8, 9, 10, 11, 12).Select(node => node.Index == 2 ? node with { Bounds = new(0, 100, 300, 120) } : node)
            .ToArray();

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal((1, -630, true), (movement.Matched, movement.ShiftY, movement.ByPosition));
        Assert.Equal((6, 6), (movement.Arrived, movement.Left));
        Assert.True(movement.Moved);
    }

    [Fact]
    public void PositionsThatTwoItemsShareAreNotTrusted()
    {
        // Picture cards with no words, every one given position 0: the position cannot say which card is which.
        static AndroidTreeNode[] Cards(params int[] tops) =>
            Placed([.. List(tops.Select(top => ("", top)).ToArray()).Select(node => node.Parent == 1 ? node with { Text = null } : node)],
                [.. tops.Select(_ => 0)]);
        var before = Cards(100, 200);
        var after = Cards(150, 250);

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal((0, false), (movement.Matched, movement.ByPosition));
        Assert.False(movement.Moved);
    }

    [Fact]
    public void PositionsThatStayWithTheirPlaceOnScreenAreNotTrusted()
    {
        // The app numbers its rows on screen, not its items: the same position has other words after the step.
        var before = Placed(List(("Alpha", 200), ("Beta", 300), ("Gamma", 400), ("Delta", 500)), 0, 1, 2, 3);
        var after = Placed(List(("Beta", 200), ("Gamma", 300), ("Delta", 400), ("Epsilon", 500)), 0, 1, 2, 3);

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal((3, -100, false), (movement.Matched, movement.ShiftY, movement.ByPosition));
        Assert.True(movement.Moved);
    }

    [Fact]
    public void PositionsOfItemsInsideTheContainersItemsDoNotCount()
    {
        // Each row holds a part with a position of its own, in a collection of the row's, numbered the same on both
        // sides, and no words to show it is another part after the step.
        static AndroidTreeNode[] WithParts(AndroidTreeNode[] nodes) =>
        [
            .. nodes,
            .. nodes.Where(node => node.Parent == 1).Select((row, place) => Node(nodes.Length + place, row.Index,
                new(10, row.Bounds.Top + 10, 40, row.Bounds.Top + 40)) with { CollectionItemInfo = new(place, 1, 0, 1, false, null, null) })
        ];
        var before = WithParts(List(("Alpha", 200), ("Beta", 300), ("Gamma", 400), ("Delta", 500)));
        var after = WithParts(List(("Beta", 200), ("Gamma", 300), ("Delta", 400), ("Epsilon", 500)));

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal((3, -100, false), (movement.Matched, movement.ShiftY, movement.ByPosition));
    }

    [Fact]
    public void ItemsWithNoWordsAreMatchedByTheirPositionsAndOneCutByTheContainerByTheEdgeItDidNotCut()
    {
        // Two picture cards with no words; after the step the first is cut by the container's top, so its bottom, not
        // its top, says how far it moved.
        static AndroidTreeNode[] Cards(params int[] tops) =>
            Placed([.. List(tops.Select(top => ("", top)).ToArray()).Select(node => node.Parent == 1 ? node with { Text = null } : node)],
                0, 1);
        var before = Cards(100, 150);
        var after = Cards(100, 120).Select(node => node.Index == 2 ? node with { Bounds = new(0, 100, 300, 120) } : node).ToArray();

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal((2, 2, -30, true), (movement.Matched, movement.Agreeing, movement.ShiftY, movement.ByPosition));
        Assert.True(movement.Moved);
    }

    [Theory]
    [InlineData("accepted", true, null, "Scrolled")]
    [InlineData("refused", true, null, "MovedThoughRefused")]
    [InlineData("accepted", false, null, "AcceptedNotMoved")]
    [InlineData("refused", false, null, "Refused")]
    [InlineData("node-changed", true, null, "NotSent")]
    [InlineData("dispatched", true, null, "Scrolled")]
    // With no items in the tree, as in a canvas, the picture says.
    [InlineData("accepted", false, true, "Scrolled")]
    [InlineData("accepted", false, false, "AcceptedNotMoved")]
    public void AStepIsJudgedByWhatMovedNotByAndroidsAnswer(string status, bool treeMoved, bool? pictureMoved,
        string expected)
    {
        var before = List(("Alpha", 200), ("Beta", 300));
        var after = treeMoved ? List(("Alpha", 150), ("Beta", 250)) : before;
        if (pictureMoved is not null)
        {
            before = List();
            after = List();
        }

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.Equal(Enum.Parse<AndroidScrollOutcome>(expected), AndroidScrollStep.Judge(status, movement, pictureMoved));
    }

    [Fact]
    public void AContainerThatCannotBeFoundAgainIsNotAScroll()
    {
        var before = List(("Alpha", 200));
        var after = before.Select(node => node.Index == 1 ? node with { ClassName = "android.widget.GridView" } : node).ToArray();

        var movement = AndroidScrollMovement.Compare(before, after, AndroidScrollContainers.TargetOf(before, 1));

        Assert.False(movement.Found);
        Assert.Equal(AndroidScrollOutcome.AcceptedNotMoved, AndroidScrollStep.Judge("accepted", movement));
    }

    [Fact]
    public void TheScrollAndDragRequestsNameTheirTargetAndScope()
    {
        var target = new AndroidScrollTarget([0, 2], "android.widget.ScrollView", null, Page);
        using var scroll = JsonDocument.Parse(CompanionProtocol.InteractionScrollRequest(7, new(App, PackageName), target,
            AndroidScrollAction.ShowOnScreen));
        var root = scroll.RootElement;
        Assert.Equal("interaction-scroll", root.GetProperty("type").GetString());
        Assert.Equal(7, root.GetProperty("id").GetInt64());
        Assert.Equal(11, root.GetProperty("windowId").GetInt32());
        Assert.Equal(new[] { 0, 2 }, root.GetProperty("path").EnumerateArray().Select(step => step.GetInt32()));
        Assert.Equal("android.widget.ScrollView", root.GetProperty("className").GetString());
        Assert.Equal("", root.GetProperty("viewId").GetString());
        Assert.Equal(900, root.GetProperty("nodeBounds").GetProperty("bottom").GetInt32());
        Assert.Equal("show-on-screen", root.GetProperty("action").GetString());

        using var drag = JsonDocument.Parse(CompanionProtocol.InteractionDragRequest(8, new(App, PackageName),
            new(150, 700, 300, 1000, 0), new(150, 300, 300, 1000, 0), TimeSpan.FromMilliseconds(900)));
        root = drag.RootElement;
        Assert.Equal("interaction-drag", root.GetProperty("type").GetString());
        Assert.Equal((150, 700, 150, 300), (root.GetProperty("x1").GetInt32(), root.GetProperty("y1").GetInt32(),
            root.GetProperty("x2").GetInt32(), root.GetProperty("y2").GetInt32()));
        Assert.Equal(900, root.GetProperty("durationMs").GetInt64());

        foreach (var type in new[] { "interaction-scroll", "interaction-drag" })
        {
            Assert.Equal(new CompanionNavigationReply(7, "accepted", 2),
                CompanionProtocol.Parse(JsonSerializer.Serialize(new { type, id = 7, status = "accepted", started = 2 })));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSoftKeyboardRequestAsksOnlyWhetherTheKeyboardIsHiddenAndItsReplyIsMatchedById(bool hidden)
    {
        using var request = JsonDocument.Parse(CompanionProtocol.SoftKeyboardRequest(9, hidden));
        var root = request.RootElement;
        Assert.Equal("soft-keyboard", root.GetProperty("type").GetString());
        Assert.Equal(9, root.GetProperty("id").GetInt64());
        Assert.Equal(hidden, root.GetProperty("hidden").GetBoolean());
        Assert.Equal(3, root.EnumerateObject().Count());
        Assert.Equal(new CompanionNavigationReply(9, hidden ? "hidden" : "restored", 0), CompanionProtocol.Parse(
            JsonSerializer.Serialize(new { type = "soft-keyboard", id = 9, status = hidden ? "hidden" : "restored", started = 0 })));
    }

    // A window root, a page that scrolls down, its column, a heading, a row of
    // cards side by side, and a list of 50, with a hidden scrolling view.
    private static AndroidTreeNode[] LongPage() =>
    [
        Node(0, null, new(0, 0, 300, 1000)),
        Node(1, 0, Page) with
        {
            ClassName = "android.widget.ScrollView", Scrollable = true,
            Actions = [new(AndroidScrollContainers.ScrollForwardId, null), new(AndroidScrollContainers.ScrollDownId, null),
                new(AndroidScrollContainers.ScrollUpId, null)]
        },
        Node(2, 1, new(0, 100, 300, 900)) with { ClassName = "android.widget.LinearLayout" },
        Node(3, 2, new(0, 100, 300, 150)) with { Text = "Account", Heading = true },
        Node(4, 2, new(0, 200, 300, 400)) with
        {
            ClassName = "android.widget.HorizontalScrollView", Scrollable = true,
            Actions = [new(AndroidScrollContainers.ScrollForwardId, null)]
        },
        Node(5, 4, new(0, 200, 300, 400)) with { ClassName = "android.widget.LinearLayout" },
        Node(6, 5, new(0, 200, 160, 400)) with { Text = "Card 1 of 8" },
        Node(8, 5, new(172, 200, 300, 400)) with { Text = "Card 2 of 8" },
        Node(7, 2, new(0, 450, 300, 900)) with
        {
            ClassName = "android.widget.ListView", Scrollable = true,
            Actions = [new(AndroidScrollContainers.ScrollForwardId, null)], CollectionInfo = new(50, 1, false, 0)
        },
        Node(9, 2, new(0, 0, 0, 0)) with { ClassName = "android.widget.ScrollView", Scrollable = true, VisibleToUser = false },
    ];

    [Fact]
    public void AStopIsCreditedToTheStartingNodeAtTheSameItemPositionAndPlaceInTheItem()
    {
        var start = Buttons(Placed(List(("Red", 100), ("Blue", 150), ("Red", 200)), 0, 1, 2));
        // A pixel up and a row on: the rows at positions 1 to 3.
        var now = Buttons(Placed(List(("Blue", 99), ("Red", 149), ("Red", 199)), 1, 2, 3));
        // The second Read button in the row at position 2.
        var second = now.Last(node => node.Parent == 3);

        var (decided, node) = AndroidInteractionExploration.ByItemPosition(second, now, start);

        Assert.True(decided);
        Assert.Equal(start.Last(each => each.Parent == 4).Index, node?.Index);
        // The item at position 3, with a starting item's words, was not shown at the start: it is credited to none.
        Assert.Equal((true, null), AndroidInteractionExploration.ByItemPosition(now.First(each => each.Parent == 4), now, start));
        Assert.Equal(4, AndroidInteractionExploration.ByItemPosition(now[3], now, start).Node?.Index);
    }

    [Fact]
    public void ItemPositionsDoNotDecideAStopWhenTheyDoNotFollowTheItems()
    {
        var start = Buttons(Placed(List(("Red", 100), ("Blue", 150)), 0, 1));
        var now = Buttons(Placed(List(("Green", 100), ("Blue", 150)), 0, 1));
        var shared = Placed(List(("Red", 100), ("Blue", 150)), 0, 0);
        var none = List(("Red", 100), ("Blue", 150));

        // Other words at the same position, even for a button with the same words inside it, two children with one
        // position, and no positions at all, either now or at the start.
        Assert.False(AndroidInteractionExploration.ByItemPosition(now.First(node => node.Parent == 2), now, start).Decided);
        Assert.False(AndroidInteractionExploration.ByItemPosition(start[2], start, none).Decided);
        Assert.False(AndroidInteractionExploration.ByItemPosition(shared[2], shared, start).Decided);
        Assert.False(AndroidInteractionExploration.ByItemPosition(start[2], start, shared).Decided);
        Assert.False(AndroidInteractionExploration.ByItemPosition(none[2], none, start).Decided);
        Assert.True(AndroidInteractionExploration.ByItemPosition(start[2], start, start).Decided);
    }

    [Fact]
    public void ItemPositionsTellApartOnlyItemsOfTheMappedListAtPositionsMappingSaw()
    {
        var tree = Buttons(Placed(List(("Red", 100), ("Blue", 150), ("Red", 200)), 0, 1, 2));
        var shared = Placed(List(("Red", 100), ("Blue", 150), ("Red", 200)), 0, 1, 1);
        var target = AndroidScrollContainers.TargetOf(tree, 1);
        var trusted = new AndroidTestedList(target, AndroidScrollAxis.Vertical, false, new HashSet<string>())
        {
            Places = new HashSet<(int Row, int Column)> { (0, 0), (1, 0), (2, 0) }
        };
        var twoSeen = trusted with { Places = new HashSet<(int Row, int Column)> { (0, 0), (1, 0) } };
        var untrusted = trusted with { Places = new HashSet<(int Row, int Column)>() };
        var mapped = AndroidInteractionExploration.MappedContainer(tree, trusted);

        Assert.Equal(1, mapped);
        Assert.Equal((2, 0), AndroidInteractionExploration.MappedPosition(tree[4], tree, trusted, mapped));
        // Mapping did not trust the positions, or there was no map.
        Assert.Null(AndroidInteractionExploration.MappedContainer(tree, untrusted));
        Assert.Null(AndroidInteractionExploration.MappedContainer(tree, null));
        Assert.Null(AndroidInteractionExploration.MappedPosition(tree[4], tree, null, mapped));
        // A position mapping never saw, one another child in view gives too, a node inside an item, and another container.
        Assert.Null(AndroidInteractionExploration.MappedPosition(tree[4], tree, twoSeen, mapped));
        Assert.Equal((1, 0), AndroidInteractionExploration.MappedPosition(tree[3], tree, twoSeen, mapped));
        Assert.Null(AndroidInteractionExploration.MappedPosition(shared[3], shared, trusted, mapped));
        Assert.Equal((0, 0), AndroidInteractionExploration.MappedPosition(shared[2], shared, trusted, mapped));
        Assert.Null(AndroidInteractionExploration.MappedPosition(tree.First(node => node.Parent == 2), tree, trusted, mapped));
        Assert.Null(AndroidInteractionExploration.MappedPosition(tree[2], tree, trusted, 0));
        // A button inside an item, giving the position of its place in a collection of its own.
        var button = tree.First(node => node.Parent == 2) with { CollectionItemInfo = new(0, 1, 0, 1, false, null, null) };
        Assert.Null(AndroidInteractionExploration.MappedPosition(button, [.. tree.Where(node => node.Index != button.Index), button], trusted, mapped));
        Assert.Null(AndroidInteractionExploration.MappedPosition(tree[2], tree, trusted, null));
    }

    // Each row of the list with two Read buttons inside it, after the rows.
    private static AndroidTreeNode[] Buttons(AndroidTreeNode[] nodes) =>
    [
        .. nodes,
        .. nodes.Where(node => node.Parent == 1).SelectMany((row, at) => new[] { 100, 200 }.Select((left, which) =>
            Node(nodes.Length + at * 2 + which, row.Index, new(left, row.Bounds.Top + 10, left + 90, row.Bounds.Top + 40)) with
            {
                ClassName = "android.widget.Button", Text = "Read"
            }))
    ];

    // The list's rows given Android's item positions, in the order given: rows down the list, column 0.
    private static AndroidTreeNode[] Placed(AndroidTreeNode[] nodes, params int[] rows) =>
        [.. nodes.Select(node => node.Parent == 1 ? node with { CollectionItemInfo = new(rows[node.Index - 2], 1, 0, 1, false, null, null) } : node)];

    // A list at 100 to 900 with rows of text 50 pixels tall at the tops given.
    /// <summary>
    /// A measured step for a list 800 pixels long: two thirds of it at most, shortened so the furthest item whole in view
    /// that can still land whole lands an eighth of the length in from the edge the content moves to.
    /// </summary>
    [Fact]
    public void AMeasuredStepLandsTheFurthestItemThatStaysWholeAnEighthInFromTheEdge()
    {
        (int, bool) Reach(AndroidTreeNode[] nodes) => AndroidInteractionExploration.Reach(nodes, AndroidScrollContainers.TargetOf(nodes, 1),
            Page, AndroidScrollAxis.Vertical);

        // The item at 700 lands at 200, an eighth in from the top; the one at 850 meets the bottom, so it is cut, and the one
        // at 250 would make the step less than a quarter of the length.
        Assert.Equal((500, true), Reach(List(("Alpha", 250), ("Beta", 500), ("Gamma", 700), ("Delta", 850))));
        // No step goes further than two thirds of the length.
        Assert.Equal((533, true), Reach(List(("Alpha", 300), ("Beta", 800))));
        // With no item that could stay whole, the step is two thirds of the length, and says so.
        Assert.Equal((533, false), Reach(List(("Alpha", 250), ("Delta", 850))));
        Assert.Equal((533, false), Reach(List()));
        // Items with the same words cannot be paired, so they are not kept.
        Assert.Equal((533, false), Reach(List(("Alpha", 600), ("Alpha", 700))));
        // A long item that ends short of the bottom is kept and lands whole; one that meets the bottom is cut.
        var tall = List(("Alpha", 600));
        tall[2] = tall[2] with { Bounds = new(0, 400, 300, 898) };
        Assert.Equal((200, true), Reach(tall));
        tall[2] = tall[2] with { Bounds = new(0, 400, 300, 899) };
        Assert.Equal((533, false), Reach(tall));
    }

    /// <summary>A measured step along a row: only items within the row's height count, and lengths are widths.</summary>
    [Fact]
    public void AMeasuredStepAlongARowMeasuresItsWidth()
    {
        var row = new AndroidNodeBounds(0, 100, 800, 300);
        AndroidTreeNode[] nodes =
        [
            Node(0, null, new(0, 0, 800, 1000)),
            Node(1, 0, row) with { ClassName = "android.widget.HorizontalScrollView", Scrollable = true },
            Node(2, 1, new(500, 100, 600, 300)) with { ClassName = "android.widget.TextView", Text = "Alpha" },
            Node(3, 1, new(700, 50, 780, 300)) with { ClassName = "android.widget.TextView", Text = "Beta" }
        ];

        Assert.Equal((400, true), AndroidInteractionExploration.Reach(nodes, AndroidScrollContainers.TargetOf(nodes, 1), row,
            AndroidScrollAxis.Horizontal));
    }

    /// <summary>
    /// A screen whose whole window scrolls, with a drawer drawn over it under the same holder: the drawer covers 250 of the
    /// window's 300 pixels and holds a list whose bounds stick out past the drawer's own.
    /// </summary>
    private static AndroidTreeNode[] DrawerOverPage(bool drawerList = true) =>
    [
        Node(0, null, new(0, 0, 300, 1000)),
        Node(1, 0, new(0, 0, 300, 1000)) with { ClassName = "android.widget.FrameLayout" },
        Node(2, 1, new(0, 0, 300, 1000)) with { ClassName = "android.widget.ScrollView", Scrollable = true },
        Node(3, 2, new(0, 0, 300, 2000)) with { ClassName = "android.widget.LinearLayout" },
        Node(4, 1, new(0, 0, 250, 1000)) with { ClassName = "android.widget.FrameLayout", ViewId = "fixture:id/panel" },
        .. drawerList ? [Node(5, 4, new(0, 100, 260, 900)) with { ClassName = "android.widget.ListView", Scrollable = true }] :
            Array.Empty<AndroidTreeNode>()
    ];

    private static readonly AndroidNodeBounds DrawerArea = new(0, 0, 250, 1000);

    [Fact]
    public void InAPanelOnlyContainersInThePanelsPartOfTheTreeAreFoundWhereverTheirBoundsLie()
    {
        var nodes = DrawerOverPage();
        var panel = AndroidScrollContainers.TargetOf(nodes, 4);
        var found = AndroidScrollContainers.Find(nodes, DrawerArea, panel);
        var list = Assert.Single(found);
        Assert.Equal(5, list.Node);
        Assert.True(list.Main);
        Assert.Equal(1, AndroidScrollContainers.Behind(nodes, DrawerArea, panel));
        // Without the panel's node the old rule holds: the page's scroll view, mostly under the drawer, is counted.
        Assert.Contains(AndroidScrollContainers.Find(nodes, DrawerArea), container => container.Node == 2);
        Assert.Equal(0, AndroidScrollContainers.Behind(nodes, null, panel));
    }

    [Fact]
    public void WhenThePanelsNodeIsNotFoundOnlyContainersWhollyInsideThePanelAreFound()
    {
        var nodes = DrawerOverPage().Select(node => node.Index == 5 ? node with { Bounds = new(0, 100, 250, 900) } : node).ToArray();
        // A node of another class at the panel's place, as when the panel was replaced, is not the panel's node.
        var gone = AndroidScrollContainers.TargetOf(nodes, 4) with { ClassName = "android.widget.TextView", ViewId = "fixture:id/gone" };
        var found = AndroidScrollContainers.Find(nodes, DrawerArea, gone);
        Assert.Equal([5], found.Select(container => container.Node));
    }

    [Fact]
    public void APanelWithNothingThatScrollsLeavesTheScreensContainersBehindIt()
    {
        var nodes = DrawerOverPage(drawerList: false);
        var panel = AndroidScrollContainers.TargetOf(nodes, 4);
        Assert.Empty(AndroidScrollContainers.Find(nodes, DrawerArea, panel));
        Assert.Equal(1, AndroidScrollContainers.Behind(nodes, DrawerArea, panel));
    }

    private static AndroidTreeNode[] List(params (string Text, int Top)[] rows) =>
    [
        Node(0, null, new(0, 0, 300, 1000)),
        Node(1, 0, Page) with { ClassName = "android.widget.ListView", Scrollable = true },
        .. rows.Select((row, place) => Node(place + 2, 1, new(0, row.Top, 300, row.Top + 50)) with
        {
            ClassName = "android.widget.TextView", Text = row.Text
        })
    ];

    private static AndroidTreeNode Node(int index, int? parent, AndroidNodeBounds bounds) => new()
    {
        Index = index, Parent = parent, WindowId = App.Id, Bounds = bounds, PackageName = PackageName,
        VisibleToUser = true, Checked = "unchecked", Enabled = true
    };
}
