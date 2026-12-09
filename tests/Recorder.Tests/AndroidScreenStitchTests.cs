using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3, step 4 of docs/architecture/android-screen-understanding-plan.md:
// placing a mapped screen's segments by the items matched across the steps, or
// by Android's scroll distance where none matched, and joining their trees.
public sealed class AndroidScreenStitchTests
{
    private const string PackageName = "org.example.synthetic";
    private const int WindowId = 11;
    private static readonly AndroidNodeBounds Page = new(0, 100, 300, 900);

    [Fact]
    public void BarsThatStayAreKeptOnceAndFollowTheContentWhileABarThatChangedIsKeptAsFirstSeen()
    {
        var items = Items(11, start: 0);
        var first = Screen(0, "Ready", items);
        var second = Screen(250, "Loading", items);

        var stitch = Build(Piece(1, first), Piece(2, second));

        Assert.Equal(AndroidSegmentPlacing.Items, stitch.Segments[1].PlacedBy);
        Assert.Equal((0, 250), (stitch.Segments[1].OffsetX!.Value, stitch.Segments[1].OffsetY!.Value));
        Assert.Equal(250, stitch.Extra);
        var title = Single(stitch, "Title");
        Assert.Equal((AndroidStitchedRole.Fixed, new AndroidNodeBounds(0, 0, 300, 100)), (title.Role, title.Bounds));
        // Below the list, the tab bar moves on by the stitched length.
        var tabs = Single(stitch, "Tabs");
        Assert.Equal((AndroidStitchedRole.Fixed, new AndroidNodeBounds(0, 1200, 300, 1250)), (tabs.Role, tabs.Bounds));
        var status = Single(stitch, "Ready");
        Assert.Equal((AndroidStitchedRole.Changed, 1), (status.Role, status.Segment));
        Assert.DoesNotContain(stitch.Nodes, node => node.Node.Text == "Loading");
        // The list and the window that holds it grow by the stitched length.
        Assert.Equal(new AndroidNodeBounds(0, 100, 300, 1150),
            stitch.Nodes.Single(node => node.Node.Index == 1 && node.Role == AndroidStitchedRole.Frame).Bounds);
        Assert.Equal(new AndroidNodeBounds(0, 0, 300, 1250),
            stitch.Nodes.Single(node => node.Node.Index == 0 && node.Role == AndroidStitchedRole.Frame).Bounds);
    }

    [Fact]
    public void ABarWithTheSameWordsThatMovedIsChanged()
    {
        var items = Items(11, start: 0);
        var second = Screen(250, "Ready", items).Select(node => node.Text == "Title" ? node with { Bounds = new(0, 0, 300, 60) } : node).ToArray();

        var stitch = Build(Piece(1, Screen(0, "Ready", items)), Piece(2, second));

        var title = Single(stitch, "Title");
        Assert.Equal((AndroidStitchedRole.Changed, new AndroidNodeBounds(0, 0, 300, 100)), (title.Role, title.Bounds));
    }

    [Fact]
    public void TwoButtonsWithTheSameWordsSideBySideInARowStayTwo()
    {
        AndroidTreeNode[] WithButtons(AndroidTreeNode[] nodes) =>
        [
            .. nodes,
            .. nodes.Where(node => node.Parent == 1).SelectMany((row, at) => new[] { 100, 200 }.Select((left, which) =>
                Node(nodes.Length + at * 2 + which, row.Index, new(left, row.Bounds.Top, left + 90, row.Bounds.Bottom)) with
                {
                    ClassName = "android.widget.Button", Text = "Read"
                }))
        ];
        var items = Items(11, start: 0);

        var stitch = Build(Piece(1, WithButtons(Screen(0, "Ready", items))), Piece(2, WithButtons(Screen(250, "Ready", items))));

        // Each row's two buttons share its top and bottom but not its span across, so each row keeps both.
        var buttons = stitch.Nodes.Where(node => node.Node.Text == "Read").ToArray();
        Assert.Equal(22, buttons.Length);
        Assert.Equal(11, buttons.Count(node => node.Bounds.Left == 100));
    }

    [Fact]
    public void AnItemCutInOneSegmentAndWholeInAnotherIsKeptOnceFromTheWholeOne()
    {
        var items = Items(11, start: 0);

        var stitch = Build(Piece(1, Screen(0, "Ready", items)), Piece(2, Screen(250, "Ready", items)));

        var content = stitch.Nodes.Where(node => node.Role == AndroidStitchedRole.Content).ToArray();
        Assert.Equal(Enumerable.Range(0, 11).Select(item => $"Item {item}"), content.Select(node => node.Node.Text));
        // Item 2 was whole in segment 1 and cut by the list's top in segment 2.
        var item2 = content.Single(node => node.Node.Text == "Item 2");
        Assert.Equal((1, new AndroidNodeBounds(0, 300, 300, 400)), (item2.Segment, item2.Bounds));
        // Item 10 was only seen cut by the list's bottom, so only that part is known.
        Assert.Equal(new AndroidNodeBounds(0, 1100, 300, 1150), content.Single(node => node.Node.Text == "Item 10").Bounds);
        Assert.Equal(new[] { "Ready", "Tabs", "Title" },
            stitch.Nodes.Where(node => node.Role is AndroidStitchedRole.Fixed).Select(node => node.Node.Text).Order());
    }

    [Fact]
    public void TheTwoPartsOfAnItemCutByEachEdgeAreOneNodeButTwoWholeItemsWithTheSameWordsStayTwo()
    {
        // Items 100 pixels tall from 50 down the content, with two items that say "Again" one after the other.
        var items = Items(15, start: 50).Select(item => item.Text is "Item 1" or "Item 2" ? item with { Text = "Again" } : item).ToArray();
        var first = Screen(0, "Ready", items);
        var second = Screen(800, "Ready", items);

        // No item is whole in both, so the segment is placed by Android's distance.
        var stitch = Build(Piece(1, first), Piece(2, second, Scrolled(800)));

        Assert.Equal(AndroidSegmentPlacing.Android, stitch.Segments[1].PlacedBy);
        Assert.Equal(800, stitch.Segments[1].OffsetY);
        var content = stitch.Nodes.Where(node => node.Role == AndroidStitchedRole.Content).ToArray();
        // Item 7 runs from 750 to 850: segment 1 showed its top half, segment 2 its bottom half.
        var item7 = content.Single(node => node.Node.Text == "Item 7");
        Assert.Equal(new AndroidNodeBounds(0, 850, 300, 950), item7.Bounds);
        Assert.Equal(2, content.Count(node => node.Node.Text == "Again"));
        Assert.Equal(15, content.Length);
    }

    [Fact]
    public void AHeaderThatStaysAtTheTopOfTheListWhileItsItemsMoveIsKeptOnceAsSticky()
    {
        var items = Items(11, start: 0);
        var first = Screen(0, "Ready", items, ("Section A", 100, 140));
        var second = Screen(250, "Ready", items, ("Section A", 100, 140));

        var stitch = Build(Piece(1, first), Piece(2, second));

        var header = Single(stitch, "Section A");
        Assert.Equal((AndroidStitchedRole.Sticky, new AndroidNodeBounds(0, 100, 300, 140), 1), (header.Role, header.Bounds, header.Segment));
        Assert.Contains("1 node in the container that stayed at the same place on the screen while its content moved",
            stitch.Lines().Single(line => line.StartsWith("The stitched tree holds", StringComparison.Ordinal)));
    }

    [Fact]
    public void AHeaderOnlyOnOneSideOfTheStepOrWithWordsUsedTwiceIsNotSticky()
    {
        var items = Items(11, start: 0);
        var first = Screen(0, "Ready", items, ("Section A", 100, 140), ("Section B", 100, 140));
        var second = Screen(250, "Ready", items, ("Section B", 100, 140), ("Section B", 140, 180));

        var stitch = Build(Piece(1, first), Piece(2, second));

        Assert.DoesNotContain(stitch.Nodes, node => node.Role == AndroidStitchedRole.Sticky);
        Assert.Equal(AndroidStitchedRole.Content, Single(stitch, "Section A").Role);
    }

    // One event that gives -1 makes the sum unknown; events that come to 0 say only that Android gave no distance.
    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    public void WithNoItemMatchedAndNoDistanceFromAndroidTheSegmentAndThoseAfterItAreNotPlaced(int delta)
    {
        var items = Items(30, start: 50);

        var stitch = Build(Piece(1, Screen(0, "Ready", items)), Piece(2, Screen(800, "Ready", items), delta == -1 ? Scrolled(400, -1) : Scrolled(0, 0)),
            Piece(3, Screen(1050, "Ready", items), Scrolled(250)));

        Assert.Equal(new[] { AndroidSegmentPlacing.Start, AndroidSegmentPlacing.NotPlaced, AndroidSegmentPlacing.NotPlaced },
            stitch.Segments.Select(segment => segment.PlacedBy));
        Assert.All(stitch.Nodes, node => Assert.Equal(1, node.Segment));
        var lines = stitch.Lines();
        Assert.Equal("Segment 2 was not placed: no item was in view whole in it and in the segment before, and Android's scroll events gave " +
            "no distance. Its nodes are left out of the stitched tree.", lines[1]);
        Assert.Equal("Segment 3 was not placed: the segment before it was not placed. Its nodes are left out of the stitched tree.", lines[2]);
    }

    [Fact]
    public void AScrollPositionWithARangeGivesTheDistanceWhereTheEventsGiveNone()
    {
        var items = Items(30, start: 50);
        var ranged = (int at) => new AndroidAccessibilityEvent[] { Event(-1) with { ScrollY = at, MaxScrollY = 3000 } };

        var stitch = Build(Piece(1, Screen(0, "Ready", items), ranged(0)), Piece(2, Screen(800, "Ready", items), ranged(800)),
            Piece(3, Screen(1600, "Ready", items), ranged(1600)));

        Assert.Equal(new int?[] { 0, 800, 1600 }, stitch.Segments.Select(segment => segment.OffsetY));
        // A step whose events give no scroll range leaves the position after it unknown, so the next has no distance.
        var gap = Build(Piece(1, Screen(0, "Ready", items), ranged(0)), Piece(2, Screen(800, "Ready", items), Event(800)),
            Piece(3, Screen(1600, "Ready", items), ranged(1600)));
        Assert.Equal(new[] { AndroidSegmentPlacing.Start, AndroidSegmentPlacing.Android, AndroidSegmentPlacing.NotPlaced },
            gap.Segments.Select(segment => segment.PlacedBy));
        Assert.Equal(new[] { AndroidSegmentPlacing.Start, AndroidSegmentPlacing.Android, AndroidSegmentPlacing.Android },
            stitch.Segments.Select(segment => segment.PlacedBy));
        Assert.Equal("Segment 2 is placed 800 pixels down the content by the distance Android's scroll events from the container gave since " +
            "the segment before, as no item was in view whole in both (inference from Android's report).", stitch.Lines()[1]);
    }

    [Fact]
    public void AScrollPositionKnownOnlyAfterTheStepGivesNoDistanceSoTheDeltasAreUsed()
    {
        var items = Items(30, start: 50);

        var stitch = Build(Piece(1, Screen(0, "Ready", items)),
            Piece(2, Screen(800, "Ready", items), Event(300) with { ScrollY = 2000, MaxScrollY = 3000 }, Event(500)));

        Assert.Equal(800, stitch.Segments[1].OffsetY);
    }

    [Fact]
    public void AStepPlacedByItemsSaysWhetherAndroidsDistanceAgreed()
    {
        var items = Items(11, start: 0);

        var agreed = Build(Piece(1, Screen(0, "Ready", items)), Piece(2, Screen(250, "Ready", items), Scrolled(250)));
        var disagreed = Build(Piece(1, Screen(0, "Ready", items)), Piece(2, Screen(250, "Ready", items), Scrolled(200)));

        Assert.EndsWith("from the segment before (observation from the tree); Android's scroll events gave the same distance, 250 pixels " +
            "(observation from the events).", agreed.Lines()[1]);
        Assert.Equal(250, disagreed.Segments[1].OffsetY);
        Assert.EndsWith("from the segment before (observation from the tree); Android's scroll events gave 200 pixels, which does not agree, " +
            "so the items' shift of 250 pixels was used (observation from the events).", disagreed.Lines()[1]);
    }

    [Fact]
    public void ASidewaysListIsPlacedAlongItsWidth()
    {
        AndroidTreeNode[] Strip(int offset) =>
        [
            Node(0, null, new(0, 0, 1000, 400)),
            Node(1, 0, new(100, 100, 900, 300)) with { ClassName = "android.widget.HorizontalScrollView", Scrollable = true },
            Node(2, 0, new(900, 100, 1000, 300)) with { ClassName = "android.widget.Button", Text = "More" },
            .. Enumerable.Range(0, 11).Select(item => (Item: item, Left: 100 + item * 100 - offset))
                .Where(entry => entry.Left + 100 > 100 && entry.Left < 900)
                .Select((entry, place) => Node(place + 3, 1, new(Math.Max(100, entry.Left), 100, Math.Min(900, entry.Left + 100), 300)) with
                {
                    ClassName = "android.widget.TextView", Text = $"Card {entry.Item}"
                })
        ];
        var (first, second) = (Strip(0), Strip(250));

        var stitch = AndroidScreenStitch.Build([Piece(1, first), Piece(2, second, Event(0) with { ScrollDeltaX = 250 })],
            AndroidScrollAxis.Horizontal);

        Assert.Equal((250, 0), (stitch.Segments[1].OffsetX!.Value, stitch.Segments[1].OffsetY!.Value));
        Assert.Equal(new AndroidNodeBounds(1100, 100, 1150, 300), Single(stitch, "Card 10").Bounds);
        Assert.Equal(new AndroidNodeBounds(300, 100, 400, 300), Single(stitch, "Card 2").Bounds);
        Assert.Equal(11, stitch.Nodes.Count(node => node.Role == AndroidStitchedRole.Content));
        // Right of the list, the button moves on by the stitched length.
        Assert.Equal(new AndroidNodeBounds(1150, 100, 1250, 300), Single(stitch, "More").Bounds);
        Assert.Contains("250 pixels right along the content", stitch.Lines()[1]);
    }

    [Fact]
    public void ThePicturesAreJoinedAtFullLengthWithEachOverlapDrawnOnceAndCompared()
    {
        var items = Items(11, start: 0);

        var stitch = Build(Piece(1, Screen(0, "Ready", items), Picture(1, 0)), Piece(2, Screen(250, "Ready", items), Picture(2, 250)));

        var picture = Assert.IsType<AndroidStitchedPicture>(stitch.Picture);
        Assert.Equal((300, 1250, false, 1000), (picture.Width, picture.Height, picture.Sideways, picture.ScreenLength));
        Assert.Equal(Title, Pixel(picture, 10, 50));
        Assert.Equal(Status("Ready"), Pixel(picture, 10, 1175));
        Assert.Equal(Tabs, Pixel(picture, 10, 1225));
        Assert.All(new[] { 100, 349, 899, 900, 1149 }, y => Assert.Equal(Content(y - 100), Pixel(picture, 150, y)));
        Assert.Equal(new AndroidPictureSeam(1, 1, 100, 900, 0, null), picture.Seams[0]);
        Assert.Equal(new AndroidPictureSeam(2, 2, 900, 1150, 550, 0), picture.Seams[1]);
        Assert.True(picture.Seams[1].Agrees);
        Assert.Equal(0, picture.Unseen);
        Assert.Equal(new[] { (0, 1000), (1000, 1250) }, picture.Parts());
        var part = picture.Part(1000, 1250);
        Assert.Equal((300, 250), (part.Width, part.Height));
        Assert.Equal(Content(900), (part.Rgb.Span[150 * 3], part.Rgb.Span[150 * 3 + 1], part.Rgb.Span[150 * 3 + 2]));
        var lines = stitch.Lines();
        Assert.Contains("The segments' pictures were joined into one picture of 300 by 1250 pixels, in 2 parts one screen long " +
            "(measurement from the pictures).", lines);
        Assert.Contains("Segment 1's picture, from recording frame 1, is the stitched picture's start: the screen as first seen, with its " +
            "parts outside the container placed around the content.", lines);
        Assert.Contains("Segment 2's picture, from recording frame 2, adds pixels 900 to 1150 down the stitched picture; where it overlaps " +
            "them, for 550 pixels, 0% of the points compared differ, so the pictures agree with its placing (measurement from the pictures).", lines);
    }

    /// <summary>
    /// Fix after run 154954: a view testing scrolled to was read with TalkBack's focus on an item, and Android draws the
    /// focus highlight inside that item's box, so the picture there is not the app's alone. The box is left out of the
    /// comparison, and drawn from the segment only where no other segment's picture showed it.
    /// </summary>
    [Theory]
    [InlineData("Item 5", false)]
    [InlineData("Item 9", true)]
    public void TheBoxOfTheItemAScreenReadersFocusIsOnIsLeftOutOfTheComparisonAndDrawnOnlyWhereNoOtherSegmentShowedIt(string item,
        bool alone)
    {
        var items = Items(11, start: 0);
        var second = Screen(250, "Ready", items).Select(node => node.Text == item ? node with { AccessibilityFocused = true } : node).ToArray();
        var box = second.Single(node => node.Text == item).Bounds;
        // A ring 6 pixels thick, in TalkBack's green, inside the item's box.
        var ring = Paint(2, 300, 1000, (x, y) => y >= box.Top && y < box.Bottom && (y < box.Top + 6 || y >= box.Bottom - 6 || x < 6 ||
            x >= 294) ? Highlight : Colour(y, 250));

        var stitch = Build(Piece(1, Screen(0, "Ready", items), Picture(1, 0)), Piece(2, second, ring));

        var seam = stitch.Picture!.Seams[1];
        Assert.Equal((item, alone), (seam.Highlighted?.Split(' ')[0] + " " + seam.Highlighted?.Split(' ')[1], seam.HighlightDrawn));
        Assert.Equal(0, seam.Differing);
        Assert.Equal((900, 1150), (seam.From, seam.To));
        // The ring's top edge at the stitched line where the box begins: from the other segment where it showed it.
        var at = box.Top + 250 + 2;
        Assert.Equal(alone ? Highlight : Content(at - 100), Pixel(stitch.Picture, 150, at));
        Assert.Contains(stitch.Lines(), line => line.StartsWith("Segment 2's picture, from recording frame 2, adds pixels 900 to 1150 down " +
            "the stitched picture; where it overlaps them, for 550 pixels, 0% of the points compared differ, so the pictures agree with its " +
            $"placing (measurement from the pictures). A screen reader's focus was on {item} ", StringComparison.Ordinal) && line.EndsWith(
            "in this segment's tree, and Android draws the focus highlight inside that node's box, so the box was left out of the " +
            "comparison and " + (alone ? "drawn from this segment only where no other segment's picture showed it, where it may show the " +
                "highlight (observation from the tree)." : "drawn from other segments' pictures, which showed it (observation from the tree)."),
            StringComparison.Ordinal));
        // Without the focus, the same ring is compared and differs, where the box lies in the overlap.
        var unfocused = Build(Piece(1, Screen(0, "Ready", items), Picture(1, 0)), Piece(2, Screen(250, "Ready", items), ring)).Picture!.Seams[1];
        Assert.Null(unfocused.Highlighted);
        Assert.Equal(!alone, unfocused.Differing > 0);
    }

    private static readonly (byte, byte, byte) Highlight = (110, 201, 69);

    [Fact]
    public void APictureThatDoesNotMatchWhereItOverlapsSaysThePlacingMayBeOff()
    {
        var items = Items(11, start: 0);

        // The tree says 250 pixels on, but the picture shows the content 40 pixels further.
        var stitch = Build(Piece(1, Screen(0, "Ready", items), Picture(1, 0)), Piece(2, Screen(250, "Ready", items), Picture(2, 290)));

        var seam = stitch.Picture!.Seams[1];
        Assert.False(seam.Agrees);
        Assert.Contains("Segment 2's picture, from recording frame 2, adds pixels 900 to 1150 down the stitched picture; where it overlaps " +
            "them, for 550 pixels, 100% of the points compared differ, more than 5%: its placing may be off, or the content changed " +
            "between the segments (inference from the pictures).", stitch.Lines());
    }

    [Fact]
    public void ASegmentWithNoPictureOrOneOfAnotherSizeLeavesItsLinesGrey()
    {
        var items = Items(11, start: 0);
        var small = new AndroidLivePreviewFrame(2, 150, 500, new byte[150 * 500 * 3]);

        foreach (var frame in new[] { null, small })
        {
            var stitch = Build(Piece(1, Screen(0, "Ready", items), Picture(1, 0)), Piece(2, Screen(250, "Ready", items), frame));

            var picture = stitch.Picture!;
            Assert.Equal(new AndroidPictureSeam(2, null, null, null, 0, null), picture.Seams[1]);
            Assert.Equal(((byte)128, (byte)128, (byte)128), Pixel(picture, 150, 1000));
            Assert.Equal(250, picture.Unseen);
            Assert.Contains("Segment 2 has no picture that lines up with the phone's screen, so its part of the stitched picture comes from " +
                "other segments, or is grey where none showed it.", stitch.Lines());
            Assert.Contains("250 lines of the stitched picture, down it, were shown by no segment's picture and are grey.", stitch.Lines());
        }
    }

    [Fact]
    public void ContentBeforeTheFirstSegmentsIsNeitherDrawnNorComparedOverThePartsOutsideTheContainer()
    {
        var items = Items(11, start: 0);

        // The second segment shows content from before the first segment's: it would fall on the title's lines.
        var stitch = Build(Piece(1, Screen(300, "Ready", items), Picture(1, 300)), Piece(2, Screen(200, "Ready", items), Picture(2, 200)));

        var picture = stitch.Picture!;
        Assert.Equal(-100, stitch.Segments[1].OffsetY);
        Assert.Equal(Title, Pixel(picture, 150, 50));
        Assert.Equal(new AndroidPictureSeam(2, 2, null, null, 700, 0), picture.Seams[1]);
        Assert.Equal(0, picture.Unseen);
    }

    [Fact]
    public void AnOverlapThatStickyNodesCoverWhollyCannotCheckThePlacing()
    {
        var items = Items(30, start: 50);
        var header = ("Section A", 100, 140);

        // The second segment's only lines over the first's are the sticky header's, which are not compared.
        var stitch = Build(Piece(1, Screen(0, "Ready", items, header), Picture(1, 0, sticky: 40)),
            Piece(2, Screen(760, "Ready", items, header), Picture(2, 760, sticky: 40), Event(760)));

        Assert.Equal(new AndroidPictureSeam(2, 2, 900, 1660, 40, null), stitch.Picture!.Seams[1]);
        Assert.Contains(stitch.Lines(), line => line.EndsWith("; where it overlaps them, for 40 pixels, sticky nodes, nodes drawn over the " +
            "container or a screen reader's focus highlight cover every point, so they cannot check its placing.", StringComparison.Ordinal));
    }

    [Fact]
    public void WithNoPictureForTheFirstSegmentThePicturesAreNotJoined()
    {
        var items = Items(11, start: 0);

        var stitch = Build(Piece(1, Screen(0, "Ready", items)), Piece(2, Screen(250, "Ready", items), Picture(2, 250)));

        Assert.Null(stitch.Picture);
        Assert.Equal("The pictures were not joined: the first segment has no picture that lines up with the phone's screen.", stitch.Lines()[^1]);
    }

    [Fact]
    public void AStickyHeaderIsDrawnOnlyFromTheFirstSegmentAndLeftOutOfTheComparison()
    {
        var items = Items(30, start: 50);
        var header = ("Section A", 100, 140);

        var overlapping = Build(Piece(1, Screen(0, "Ready", items, header), Picture(1, 0, sticky: 40)),
            Piece(2, Screen(250, "Ready", items, header), Picture(2, 250, sticky: 40)));
        // No item is whole in both, so the step is placed by Android's distance and the header's lines are new ones.
        var apart = Build(Piece(1, Screen(0, "Ready", items, header), Picture(1, 0, sticky: 40)),
            Piece(2, Screen(800, "Ready", items, header), Picture(2, 800, sticky: 40), Event(800)));

        Assert.Equal(0, overlapping.Picture!.Seams[1].Differing);
        Assert.Equal(Sticky, Pixel(overlapping.Picture, 150, 120));
        Assert.Equal(AndroidSegmentPlacing.Android, apart.Segments[1].PlacedBy);
        Assert.Equal(Sticky, Pixel(apart.Picture!, 150, 120));
        Assert.Equal(((byte)128, (byte)128, (byte)128), Pixel(apart.Picture!, 150, 920));
        Assert.Equal(Content(840), Pixel(apart.Picture!, 150, 940));
        Assert.Contains("does not overlap the pictures before it, so they cannot check its placing.", apart.Lines().Single(line =>
            line.StartsWith("Segment 2's picture", StringComparison.Ordinal)));
    }

    [Fact]
    public void ASidewaysListsPicturesAreJoinedAlongTheirWidth()
    {
        AndroidTreeNode[] Strip(int offset) =>
        [
            Node(0, null, new(0, 0, 1000, 400)),
            Node(1, 0, new(100, 100, 900, 300)) with { ClassName = "android.widget.HorizontalScrollView", Scrollable = true },
            .. Enumerable.Range(0, 11).Select(item => (Item: item, Left: 100 + item * 100 - offset))
                .Where(entry => entry.Left + 100 > 100 && entry.Left < 900)
                .Select((entry, place) => Node(place + 2, 1, new(Math.Max(100, entry.Left), 100, Math.Min(900, entry.Left + 100), 300)) with
                {
                    ClassName = "android.widget.TextView", Text = $"Card {entry.Item}"
                })
        ];
        AndroidLivePreviewFrame Frame(ulong sequence, int offset) => Paint(sequence, 1000, 400, (x, y) =>
            x < 100 ? Title : x >= 900 ? Tabs : Content(x - 100 + offset));

        var stitch = AndroidScreenStitch.Build([Piece(1, Strip(0), Frame(1, 0)), Piece(2, Strip(250), Frame(2, 250))], AndroidScrollAxis.Horizontal);

        var picture = stitch.Picture!;
        Assert.Equal((1250, 400, true), (picture.Width, picture.Height, picture.Sideways));
        Assert.Equal(Tabs, Pixel(picture, 1200, 200));
        Assert.Equal(Content(1000), Pixel(picture, 1100, 200));
        Assert.Equal(new AndroidPictureSeam(2, 2, 900, 1150, 550, 0), picture.Seams[1]);
        var part = picture.Part(1000, 1250);
        Assert.Equal((250, 400), (part.Width, part.Height));
        Assert.Equal(Content(900), (part.Rgb.Span[200 * 250 * 3], part.Rgb.Span[200 * 250 * 3 + 1], part.Rgb.Span[200 * 250 * 3 + 2]));
        Assert.Contains(stitch.Lines(), line => line.Contains("adds pixels 900 to 1150 along the stitched picture"));
    }

    [Fact]
    public void AppBarsDrawnOverTheListAreLeftOutOfEverySegmentAndDrawnOnceAtTheStartAndAfterTheContent()
    {
        var items = Items(11, start: 0);

        var stitch = Build(Piece(1, Barred(Screen(0, "Ready", items)), BarredPicture(1, 0)),
            Piece(2, Barred(Screen(250, "Ready", items)), BarredPicture(2, 250)));

        var picture = stitch.Picture!;
        Assert.Equal(250, stitch.Extra);
        // The top bar once at its place; the bottom bar once, after the content.
        Assert.Equal(TopBar, Pixel(picture, 150, 120));
        Assert.Equal(BottomBar, Pixel(picture, 150, 1120));
        // Where the first segment's bottom bar hid the content, the second segment shows it.
        Assert.All(new[] { 150, 849, 850, 899, 1099 }, y => Assert.Equal(Content(y - 100), Pixel(picture, 150, y)));
        Assert.Equal(Status("Ready"), Pixel(picture, 150, 1175));
        // The bars are neither drawn at the seam nor compared, so the pictures agree.
        Assert.Equal(new AndroidPictureSeam(2, 2, 850, 1100, 500, 0), picture.Seams[1]);
        Assert.Equal(0, picture.Unseen);
        var feed = Single(stitch, "Feed");
        Assert.Equal((AndroidStitchedRole.Overlay, new AndroidNodeBounds(0, 100, 300, 150), 1), (feed.Role, feed.Bounds, feed.Segment));
        Assert.Equal((AndroidStitchedRole.Overlay, new AndroidNodeBounds(0, 1100, 300, 1150)), (Single(stitch, "Newest").Role, Single(stitch, "Newest").Bounds));
        var lines = stitch.Lines();
        Assert.Contains(", 2 nodes outside it drawn over its box, as an app's bars over a list are, such as \"Feed\", \"Newest\", kept once " +
            "as the first segment showed them, at their place where they lie nearer the container's start and after the content where " +
            "nearer its end,", lines.Single(line => line.StartsWith("The stitched tree holds ", StringComparison.Ordinal)));
        Assert.Contains("Where nodes outside the container were drawn over its box, each segment's picture was left out under them, so they " +
            "are neither repeated at each seam nor compared, and they are drawn once from the first segment's picture, where the stitched " +
            "tree places them (measurement from the pictures, placed by the trees).", lines);
    }

    [Fact]
    public void ANodeOverAllOfTheListsBoxHoldsTheScreensPartsAndOnlyWhatItHoldsIsLeftOut()
    {
        var items = Items(11, start: 0);
        AndroidTreeNode[] Held(AndroidTreeNode[] nodes) =>
        [
            .. nodes,
            Node(nodes.Length, 0, new(0, 0, 300, 1000)) with { ClassName = "android.widget.FrameLayout" },
            Node(nodes.Length + 1, nodes.Length, new(200, 800, 280, 880)) with { ClassName = "android.widget.ImageButton", ContentDescription = "Add" },
        ];
        AndroidLivePreviewFrame Floating(ulong sequence, int offset) => Paint(sequence, 300, 1000, (x, y) =>
            x >= 200 && x < 280 && y >= 800 && y < 880 ? TopBar : Colour(y, offset));

        var stitch = Build(Piece(1, Held(Screen(0, "Ready", items)), Floating(1, 0)), Piece(2, Held(Screen(250, "Ready", items)), Floating(2, 250)));

        var picture = stitch.Picture!;
        Assert.Equal(AndroidStitchedRole.Overlay, stitch.Nodes.Single(node => node.Node.ContentDescription == "Add").Role);
        Assert.DoesNotContain(stitch.Nodes, node => node.Node.ClassName == "android.widget.FrameLayout" && node.Role == AndroidStitchedRole.Overlay);
        Assert.Equal(Content(400), Pixel(picture, 100, 500));
        // Beside the button the content is drawn and compared; under it the second segment shows the content.
        Assert.Equal(Content(740), Pixel(picture, 240, 840));
        Assert.Equal(TopBar, Pixel(picture, 240, 1090));
        Assert.Equal(0, picture.Seams[1].Differing);
    }

    [Fact]
    public void ANodeInAnotherWindowOrNotShownIsNotLeftOut()
    {
        var items = Items(11, start: 0);
        AndroidTreeNode[] Other(AndroidTreeNode[] nodes) =>
        [
            .. nodes,
            Node(nodes.Length, null, new(0, 850, 300, 900)) with { WindowId = WindowId + 1, ClassName = "android.widget.TextView", Text = "Elsewhere" },
            Node(nodes.Length + 1, 0, new(0, 850, 300, 900)) with { ClassName = "android.widget.TextView", Text = "Hidden", VisibleToUser = false },
        ];

        var stitch = Build(Piece(1, Other(Screen(0, "Ready", items)), Picture(1, 0)), Piece(2, Other(Screen(250, "Ready", items)), Picture(2, 250)));

        Assert.DoesNotContain(stitch.Nodes, node => node.Role == AndroidStitchedRole.Overlay);
        Assert.Equal(AndroidStitchedRole.Fixed, Single(stitch, "Title").Role);
        Assert.Equal(new AndroidPictureSeam(2, 2, 900, 1150, 550, 0), stitch.Picture!.Seams[1]);
    }

    [Fact]
    public void ASidewaysListsBarsAreDrawnOnceAtItsStartAndAfterItsContent()
    {
        AndroidTreeNode[] Strip(int offset) =>
        [
            Node(0, null, new(0, 0, 1000, 400)),
            Node(1, 0, new(100, 100, 900, 300)) with { ClassName = "android.widget.HorizontalScrollView", Scrollable = true },
            Node(2, 0, new(100, 100, 150, 300)) with { ClassName = "android.widget.TextView", Text = "Feed" },
            Node(3, 0, new(850, 100, 900, 300)) with { ClassName = "android.widget.TextView", Text = "Newest" },
            .. Enumerable.Range(0, 11).Select(item => (Item: item, Left: 100 + item * 100 - offset))
                .Where(entry => entry.Left + 100 > 100 && entry.Left < 900)
                .Select((entry, place) => Node(place + 4, 1, new(Math.Max(100, entry.Left), 100, Math.Min(900, entry.Left + 100), 300)) with
                {
                    ClassName = "android.widget.TextView", Text = $"Card {entry.Item}"
                })
        ];
        AndroidLivePreviewFrame Frame(ulong sequence, int offset) => Paint(sequence, 1000, 400, (x, y) =>
            x < 100 ? Title : x >= 900 ? Tabs : y < 100 || y >= 300 ? Content(x - 100 + offset) : x < 150 ? TopBar : x >= 850 ? BottomBar :
            Content(x - 100 + offset));

        var stitch = AndroidScreenStitch.Build([Piece(1, Strip(0), Frame(1, 0)), Piece(2, Strip(250), Frame(2, 250))], AndroidScrollAxis.Horizontal);

        var picture = stitch.Picture!;
        Assert.Equal(TopBar, Pixel(picture, 120, 200));
        Assert.Equal(Content(770), Pixel(picture, 870, 200));
        Assert.Equal(BottomBar, Pixel(picture, 1120, 200));
        Assert.Equal(0, picture.Seams[1].Differing);
        Assert.Equal(new AndroidNodeBounds(1100, 100, 1150, 300), Single(stitch, "Newest").Bounds);
    }

    [Fact]
    public void ViewsTestingScrolledToArePlacedInTurnAndThoseFurtherAlongThanEverySegmentAreAdded()
    {
        var items = Items(40, start: 0);
        var start = Screen(0, "Ready", items);
        AndroidListView View(string input, int episode, int offset, IReadOnlyList<AndroidTreeNode> from, params AndroidAccessibilityEvent[] scrolls)
        {
            var nodes = Screen(offset, "Ready", items);
            return new(input, episode, nodes, AndroidScrollContainers.TargetOf(nodes, 1), null, scrolls, from);
        }
        // A later episode began from a screen that matches nothing stitched, so its view has nothing to be placed against.
        var lost = Screen(3000, "Ready", items);
        AndroidListView[] tested =
        [
            View("Tab 3", 1, 600, start),
            View("Tab 4", 1, 400, start),
            // No item is whole both here and in the view before, so Android's distance places it.
            View("Tab 5", 1, 1200, start, Scrolled(800)),
            View("Swipe 2", 2, 3400, lost),
        ];

        var stitch = AndroidScreenStitch.Build([Piece(1, Screen(0, "Ready", items)), Piece(2, Screen(250, "Ready", items))],
            AndroidScrollAxis.Vertical, tested);

        Assert.Equal(new[] { 1, 2, 3, 4 }, stitch.Segments.Select(segment => segment.Number));
        Assert.Equal(new int?[] { 0, 250, 600, 1200 }, stitch.Segments.Select(segment => segment.OffsetY));
        Assert.Equal(new[] { AndroidSegmentPlacing.Start, AndroidSegmentPlacing.Items, AndroidSegmentPlacing.Items, AndroidSegmentPlacing.Android },
            stitch.Segments.Select(segment => segment.PlacedBy));
        Assert.Equal(new[] { null, null, "Tab 3", "Tab 5" }, stitch.Segments.Select(segment => segment.Found));
        Assert.Equal(new[] { null, null, "the screen as testing began", "the view after Tab 4" }, stitch.Segments.Select(segment => segment.Against));
        Assert.Equal((4, 1, 1), (stitch.Tested, stitch.TestedWithin, stitch.TestedNotPlaced));
        Assert.Equal(1200, stitch.Extra);
        // The stitched tree holds every item the views showed, once, from the first segment that had it whole.
        Assert.Equal(20, stitch.Nodes.Count(node => node.Node.Text?.StartsWith("Item ", StringComparison.Ordinal) == true));
        Assert.Equal(4, Single(stitch, "Item 19").Segment);
        Assert.DoesNotContain(stitch.Nodes, node => node.Node.Text == "Item 30");
        var lines = stitch.Lines();
        Assert.Contains("Segment 3 is a view testing scrolled the list to, the last tree read after Tab 3: it is placed 600 pixels down the " +
            "content by the shift of 2 items matched with the screen as testing began (observation from the tree).", lines);
        Assert.Contains("Segment 4 is a view testing scrolled the list to, the last tree read after Tab 5: it is placed 1200 pixels down the " +
            "content by the distance Android's scroll events from the container gave since the view after Tab 4, as no item was in view " +
            "whole in both (inference from Android's report).", lines);
        Assert.Contains("Testing input scrolled the list to 4 views, each the last tree read after an input that scrolled it: 2 were added as " +
            "segments 3 to 4, as each showed the list further along than every segment before it, 1 showed no part of the list further " +
            "along than the segments before it, and 1 could not be placed, as no item in it matched any other view mapping or testing " +
            "placed, and Android's scroll events gave no distance, so it is left out (observation from the trees, placed as said).", lines);
    }

    [Fact]
    public void AViewWithNoViewBeforeItToFollowIsPlacedAgainstAnySegmentThatSharesItsItems()
    {
        var items = Items(40, start: 0);
        var start = Screen(0, "Ready", items);
        AndroidListView View(string input, int offset)
        {
            var nodes = Screen(offset, "Ready", items);
            return new(input, 1, nodes, AndroidScrollContainers.TargetOf(nodes, 1), null, [], start);
        }

        // The first view matches nothing and Android gave no distance, so it is not placed; the one after it has no view
        // before it to follow, and is placed against the segment it shares items with.
        var stitch = AndroidScreenStitch.Build([Piece(1, Screen(0, "Ready", items)), Piece(2, Screen(500, "Ready", items))],
            AndroidScrollAxis.Vertical, [View("Tab 2", 1500), View("Tab 3", 700)]);

        Assert.Equal(new int?[] { 0, 500, 700 }, stitch.Segments.Select(segment => segment.OffsetY));
        Assert.Equal((2, 0, 1), (stitch.Tested, stitch.TestedWithin, stitch.TestedNotPlaced));
        Assert.Equal(("Tab 3", "segment 2", AndroidSegmentPlacing.Items),
            (stitch.Segments[2].Found, stitch.Segments[2].Against, stitch.Segments[2].PlacedBy));
        Assert.DoesNotContain(stitch.Nodes, node => node.Node.Text == "Item 20");
    }

    /// <summary>
    /// Fix after run 124852: a view the input moved a whole page on from the view before shares no item with any view
    /// placed before it, but does with a view a later input showed. Once the rest are placed, it is placed against that
    /// view, and the view after it then follows it.
    /// </summary>
    [Fact]
    public void AViewSharingItemsOnlyWithViewsReadAfterItIsPlacedOnceTheyAreAndTheViewAfterItFollows()
    {
        var items = Items(40, start: 0);
        var start = Screen(0, "Ready", items);
        AndroidListView View(string input, int episode, int offset)
        {
            var nodes = Screen(offset, "Ready", items);
            return new(input, episode, nodes, AndroidScrollContainers.TargetOf(nodes, 1), null, [], start);
        }

        var stitch = AndroidScreenStitch.Build([Piece(1, Screen(0, "Ready", items)), Piece(2, Screen(250, "Ready", items))],
            AndroidScrollAxis.Vertical,
            [View("Swipe 3", 1, 600), View("Swipe 4", 1, 1500), View("Swipe 5", 1, 1900), View("Tab 9", 2, 1000), View("Tab 10", 2, 1400)]);

        Assert.Equal(new int?[] { 0, 250, 600, 1000, 1400, 1500, 1900 }, stitch.Segments.Select(segment => segment.OffsetY));
        Assert.Equal(new[] { null, null, "Swipe 3", "Tab 9", "Tab 10", "Swipe 4", "Swipe 5" }, stitch.Segments.Select(segment => segment.Found));
        Assert.Equal(new[] { "the view after Tab 10", "the view after Swipe 4" }, stitch.Segments.Skip(5).Select(segment => segment.Against));
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, stitch.Segments.Select(segment => segment.Number));
        Assert.Equal((5, 0, 0), (stitch.Tested, stitch.TestedWithin, stitch.TestedNotPlaced));
        Assert.Equal(7, Single(stitch, "Item 26").Segment);
    }

    private static readonly (byte, byte, byte) TopBar = (240, 240, 20);
    private static readonly (byte, byte, byte) BottomBar = (20, 240, 240);

    // Screen with an app's bars drawn over the top and bottom of the list, outside it, as siblings of it.
    private static AndroidTreeNode[] Barred(AndroidTreeNode[] nodes) =>
    [
        .. nodes,
        Node(nodes.Length, 0, new(0, 100, 300, 150)) with { ClassName = "android.widget.TextView", Text = "Feed", Heading = true },
        Node(nodes.Length + 1, 0, new(0, 850, 300, 900)) with { ClassName = "android.widget.Button", Text = "Newest" },
    ];

    // The picture of Barred at the offset given: the bars over the list's top and bottom.
    private static AndroidLivePreviewFrame BarredPicture(ulong sequence, int offset) => Paint(sequence, 300, 1000, (x, y) =>
        y >= 100 && y < 150 ? TopBar : y >= 850 && y < 900 ? BottomBar : Colour(y, offset));

    private static (byte, byte, byte) Colour(int y, int offset) =>
        y < 100 ? Title : y < 900 ? Content(y - 100 + offset) : y < 950 ? Status("Ready") : Tabs;

    private static readonly (byte, byte, byte) Title = (200, 10, 10);
    private static readonly (byte, byte, byte) Tabs = (10, 10, 200);
    private static readonly (byte, byte, byte) Sticky = (5, 250, 5);

    private static (byte, byte, byte) Status(string status) => status == "Ready" ? ((byte)10, (byte)200, (byte)10) : ((byte)200, (byte)200, (byte)10);

    // Each line of the content its own colour, so a line drawn at the wrong place shows.
    private static (byte, byte, byte) Content(int line) => ((byte)(line % 256), (byte)(line / 256 % 256), 77);

    // The picture of Screen at the offset given: the list's lines show the content from there, sticky lines at its top.
    private static AndroidLivePreviewFrame Picture(ulong sequence, int offset, int sticky = 0) => Paint(sequence, 300, 1000, (x, y) =>
        y < 100 ? Title : y < 100 + sticky ? Sticky : y < 900 ? Content(y - 100 + offset) : y < 950 ? Status("Ready") : Tabs);

    private static AndroidLivePreviewFrame Paint(ulong sequence, int width, int height, Func<int, int, (byte, byte, byte)> colour)
    {
        var pixels = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = colour(x, y);
                (pixels[(y * width + x) * 3], pixels[(y * width + x) * 3 + 1], pixels[(y * width + x) * 3 + 2]) = (r, g, b);
            }
        }
        return new(sequence, width, height, pixels);
    }

    private static (byte, byte, byte) Pixel(AndroidStitchedPicture picture, int x, int y)
    {
        var at = (y * picture.Width + x) * 3;
        return (picture.Rgb.Span[at], picture.Rgb.Span[at + 1], picture.Rgb.Span[at + 2]);
    }

    private static AndroidStitchedNode Single(AndroidScreenStitch stitch, string text) => stitch.Nodes.Single(node => node.Node.Text == text);

    private static AndroidScreenStitch Build(params AndroidScreenStitch.Piece[] pieces) => AndroidScreenStitch.Build(pieces, AndroidScrollAxis.Vertical);

    private static AndroidScreenStitch.Piece Piece(int number, AndroidTreeNode[] nodes, params AndroidAccessibilityEvent[] scrolls) =>
        new(number, nodes, AndroidScrollContainers.TargetOf(nodes, 1), scrolls);

    private static AndroidScreenStitch.Piece Piece(int number, AndroidTreeNode[] nodes, AndroidLivePreviewFrame? frame,
        params AndroidAccessibilityEvent[] scrolls) => new(number, nodes, AndroidScrollContainers.TargetOf(nodes, 1), scrolls, frame);

    private static AndroidAccessibilityEvent[] Scrolled(params int[] deltas) => [.. deltas.Select(Event)];

    private static AndroidAccessibilityEvent Event(int deltaY) => new()
    {
        Index = 0, EventType = 4096, EventTypeName = "TYPE_VIEW_SCROLLED", EventTimeMilliseconds = 0, ReceivedPhoneNanoseconds = 0,
        HandledPhoneNanoseconds = 0, WindowId = WindowId, ScrollDeltaY = deltaY
    };

    // Items 100 pixels tall, one after another down the content from the start given.
    private static (string Text, int Start, int End)[] Items(int count, int start) =>
        [.. Enumerable.Range(0, count).Select(item => ($"Item {item}", start + item * 100, start + item * 100 + 100))];

    // A screen with a title above a list at 100 to 900 and a status line and tab bar below it. The list's content is
    // shown from the offset given, each item cut by the list's edges as Android gives it; stuck nodes are inside the
    // list at the screen places given.
    private static AndroidTreeNode[] Screen(int offset, string status, (string Text, int Start, int End)[] items,
        params (string Text, int Top, int Bottom)[] stuck)
    {
        var nodes = new List<AndroidTreeNode>
        {
            Node(0, null, new(0, 0, 300, 1000)),
            Node(1, 0, Page) with { ClassName = "android.widget.ListView", Scrollable = true },
            Node(2, 0, new(0, 0, 300, 100)) with { ClassName = "android.widget.TextView", Text = "Title", Heading = true },
            Node(3, 0, new(0, 900, 300, 950)) with { ClassName = "android.widget.TextView", Text = status },
            Node(4, 0, new(0, 950, 300, 1000)) with { ClassName = "android.widget.TextView", Text = "Tabs" },
        };
        foreach (var (text, top, bottom) in stuck)
        {
            nodes.Add(Node(nodes.Count, 1, new(0, top, 300, bottom)) with { ClassName = "android.widget.TextView", Text = text });
        }
        foreach (var (text, start, end) in items)
        {
            var (top, bottom) = (Math.Max(Page.Top, Page.Top + start - offset), Math.Min(Page.Bottom, Page.Top + end - offset));
            if (bottom > top)
            {
                nodes.Add(Node(nodes.Count, 1, new(0, top, 300, bottom)) with { ClassName = "android.widget.TextView", Text = text });
            }
        }
        return [.. nodes];
    }

    private static AndroidTreeNode Node(int index, int? parent, AndroidNodeBounds bounds) => new()
    {
        Index = index, Parent = parent, WindowId = WindowId, Bounds = bounds, PackageName = PackageName,
        VisibleToUser = true, Checked = "unchecked", Enabled = true
    };
}
