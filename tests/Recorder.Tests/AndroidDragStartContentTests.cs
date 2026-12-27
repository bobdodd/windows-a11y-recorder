using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Phase 2b of docs/architecture/android-exploration-pre-retest-plan.md: the positive drag rule (L77, L78). A drag starts
// only where the followed reading has, on top, the layer that holds what the drag moves. The rule is given what moves (the
// container's rows, or the panel), not only the container's box, because a container may span the whole app while what it
// moves lies on one sheet of it. The readings are synthetic: a 300 by 500 phone whose picture is read in thousandths.
public sealed class AndroidDragStartContentTests
{
    private const int Width = 300;
    private const int Height = 500;
    private static readonly AndroidNodeBounds Spanning = new(0, 60, 300, 440);
    private static readonly AndroidRelocationSettings Settings = new();

    private static AndroidPlacementModelAnswer.Layer Layer(string kind, string name, string modal, params int[] box) =>
        new(kind, name, box, modal);

    private static readonly AndroidPlacementModelAnswer.Layer Title = Layer("other", "Title bar", "not_modal", 0, 0, 1000, 120);
    private static readonly AndroidPlacementModelAnswer.Layer Sheet = Layer("sheet", "Nearby stops", "not_modal", 0, 500, 1000, 880);
    private static readonly AndroidPlacementModelAnswer.DrawingArea MapUnderAll = new("Map", [0, 120, 1000, 880], 0, "map");

    private static AndroidPlaceReading Reading(AndroidPlacementModelAnswer.Layer[] layers, params AndroidPlacementModelAnswer.DrawingArea[] areas) =>
        new(layers, areas, 0, Height, Width);

    // The home screen as the tests of part A3 read it: a sheet from y 250 to 440 over a map drawn under every layer.
    private static AndroidPlaceReading Home(params AndroidPlacementModelAnswer.Layer[] over) =>
        Reading([.. over, Sheet, Title], MapUnderAll);

    private static AndroidTreeNode Node(int index, string? text, AndroidNodeBounds bounds) =>
        new() { Index = index, Bounds = bounds, Text = text, VisibleToUser = true, ClassName = "android.widget.TextView", Checked = "unchecked" };

    // Rows of 50 px from top to bottom.
    private static AndroidNodeBounds[] Rows(int top, int bottom)
    {
        var rows = new List<AndroidNodeBounds>();
        for (var y = top; y < bottom; y += 50)
        {
            rows.Add(new(0, y, 300, Math.Min(bottom, y + 50)));
        }
        return [.. rows];
    }

    private static AndroidDragContent On(AndroidNodeBounds box, params AndroidNodeBounds[] moves) => new(box, moves);

    // Test 1 (L77, fails before the rule): the sheet was read raised, so the map was read only as the strip above it. The
    // sheet then went down. The part between the map strip and the sheet's new top was never read; a drag there is refused,
    // and the reason names the sheet that holds what the drag moves.
    [Fact]
    public void ADragDoesNotStartWhereTheFollowedReadingHasNotTheContentsLayerOnTopThoughNothingWasReadThere()
    {
        var raised = Reading([Layer("sheet", "Nearby stops", "not_modal", 0, 240, 1000, 880), Title],
            new AndroidPlacementModelAnswer.DrawingArea("Map", [0, 120, 1000, 240], 0, "map"));
        var then = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 120, 300, 160)), Node(2, "Stop 1", new(0, 160, 300, 210)) };
        var now = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 400, 300, 440)) };
        // Followed by the picture: the tree only supports it (L83), so with no pictures the sheet would be left out.
        var (followed, lost) = AndroidDragStarts.Followed(raised, then, AndroidDragStartFollowTests.Picture(120), now,
            AndroidDragStartFollowTests.Picture(400, 2), Settings);
        Assert.Empty(lost);
        var content = On(Spanning, new AndroidNodeBounds(0, 400, 300, 440));

        var refused = AndroidDragStarts.Refused(followed, content, 150, 250);
        Assert.NotNull(refused);
        Assert.Contains("sheet \"Nearby stops\"", refused, StringComparison.Ordinal);
        Assert.Null(AndroidDragStarts.Refused(followed, content, 150, 425));
    }

    // Test 2 (L78, fails before the rule): a card the model could not call modal or not lies over the sheet. A drag that
    // starts on the card would move the card or nothing, not the sheet's rows.
    [Fact]
    public void ADragDoesNotStartOnACardOverTheContentWhoseModalityIsUnclear()
    {
        var reading = Home(Layer("card", "Map layers", "unclear", 100, 300, 900, 700));
        var content = On(Spanning, Rows(290, 440));

        var refused = AndroidDragStarts.Refused(reading, content, 150, 320);
        Assert.NotNull(refused);
        Assert.Contains("card \"Map layers\"", refused, StringComparison.Ordinal);
    }

    // Test 3 (fails before the rule): a floating bar that does not block the screen lies over a list on the screen. A drag
    // that starts on the bar is the bar's, not the list's.
    [Fact]
    public void ADragDoesNotStartOnAFloatingBarThatIsNotModalOverTheContent()
    {
        var reading = Reading([Layer("other", "Search bar", "not_modal", 0, 240, 1000, 320), Title]);
        var content = On(Spanning, Rows(60, 440));

        var refused = AndroidDragStarts.Refused(reading, content, 150, 140);
        Assert.NotNull(refused);
        Assert.Contains("\"Search bar\"", refused, StringComparison.Ordinal);
        Assert.Null(AndroidDragStarts.Refused(reading, content, 150, 300));
    }

    // Test 4 (fails before the rule): the container spans the app, so its box says nothing of its layer. The layer is the
    // one that holds what moves. Rows on the sheet: the sheet is the content's, and the bare screen is not. Rows on the
    // screen, under a sheet that covers part of the list: the sheet is not the content's.
    [Fact]
    public void TheContentsLayerIsTheOneThatHoldsWhatMovesNotTheOneThatHoldsTheContainer()
    {
        var onSheet = On(Spanning, Rows(290, 440));
        var bare = Reading([Sheet, Title]);
        Assert.Null(AndroidDragStarts.Refused(bare, onSheet, 150, 330));
        Assert.NotNull(AndroidDragStarts.Refused(bare, onSheet, 150, 150));

        var onScreen = On(Spanning, Rows(60, 250));
        var refused = AndroidDragStarts.Refused(bare, onScreen, 150, 330);
        Assert.NotNull(refused);
        Assert.Contains("sheet \"Nearby stops\"", refused, StringComparison.Ordinal);
        Assert.Null(AndroidDragStarts.Refused(bare, onScreen, 150, 150));
    }

    // Test 5 (guard, passes before and after): a drag on the content's own sheet, 12 px or more inside its edges, starts.
    [Fact]
    public void ADragStartsOnTheContentsOwnSheetInsideItsEdges()
    {
        var content = On(Spanning, Rows(290, 440));
        Assert.Null(AndroidDragStarts.Refused(Home(), content, 150, 330));
        Assert.Null(AndroidDragStarts.Refused(Home(), content, 150, 262));
        Assert.NotNull(AndroidDragStarts.Refused(Home(), content, 150, 258));
    }

    // Test 6 (guard, passes before and after): a list on the screen with no layer over the start starts.
    [Fact]
    public void ADragStartsOnAListOnTheScreenWithNoLayerOverIt()
    {
        var reading = Reading([Title]);
        Assert.Null(AndroidDragStarts.Refused(reading, On(Spanning, Rows(60, 440)), 150, 300));
    }

    // Test 8 (fails before the rule): the reading left out the sheet, so what the drag moves lies, by the reading, on the
    // map. No layer of the reading holds it. The drag is refused, and the reason says so, not only that the start is on a
    // drawing area: the fault is in the reading.
    [Fact]
    public void ADragIsRefusedWithItsReasonWhenTheReadingHasNoLayerForWhatItMoves()
    {
        var reading = Reading([Title], MapUnderAll);
        var content = On(Spanning, Rows(290, 440));

        var refused = AndroidDragStarts.Refused(reading, content, 150, 330);
        Assert.NotNull(refused);
        Assert.Contains("no layer for what the drag moves", refused, StringComparison.Ordinal);
    }
}
