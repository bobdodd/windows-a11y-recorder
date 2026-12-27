using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Rule A, part A3, of docs/architecture/android-exploration-pre-retest-plan.md: a drag starts only where the model's
// reading of the place, followed to where its layers are now, has the dragged content's layer on top. The readings here
// are synthetic: a 300 by 500 phone whose picture is read in thousandths, with a title bar, a map drawn under every
// layer and a sheet over the map from y 250 to 440, as a transit app's home screen is drawn.
public sealed class AndroidDragStartTests
{
    private const int Width = 300;
    private const int Height = 500;
    private static readonly AndroidNodeBounds Box = new(0, 60, 300, 440);

    // The sheet's container spans the map above the sheet, as in the tree of a transit app's home screen; what the drag
    // moves is the sheet's rows, from y 290 to 440. Since Phase 2b the rule is given what moves as well as the box.
    private static readonly AndroidDragContent Container = new(Box, [new AndroidNodeBounds(0, 290, 300, 440)]);
    private static readonly AndroidRelocationSettings Settings = new();

    private static AndroidPlacementModelAnswer.Layer Layer(string kind, string name, string modal, params int[] box) =>
        new(kind, name, box, modal);

    private static readonly AndroidPlacementModelAnswer.DrawingArea Map = new("Map", [0, 120, 1000, 880], 0, "map");

    private static AndroidPlaceReading Home(params AndroidPlacementModelAnswer.Layer[] over) =>
        new([.. over, Layer("sheet", "Nearby stops", "not_modal", 0, 500, 1000, 880), Layer("other", "Title bar", "not_modal", 0, 0, 1000, 120)],
            [Map], 0, Height, Width);

    private static AndroidTreeNode Node(int index, string? text, AndroidNodeBounds bounds) =>
        new() { Index = index, Bounds = bounds, Text = text, VisibleToUser = true, ClassName = "android.widget.TextView", Checked = "unchecked" };

    private static int SheetTop(AndroidPlaceReading reading) =>
        reading.PhoneBox(reading.Layers.Single(layer => layer.Kind == "sheet").Box).Top;

    // A picture with the map's texture everywhere and the sheet from its top edge: a dark grip, a heading drawn as columns
    // of their own brightness, and rows of their own shade. Each column and row is told apart by its brightness.
    private static AndroidLivePreviewFrame Picture(int sheetTop, ulong sequence = 1)
    {
        var rgb = new byte[Width * Height * 3];
        void Fill(int left, int top, int right, int bottom, byte r, byte g, byte b)
        {
            for (var y = Math.Max(0, top); y < Math.Min(Height, bottom); y++)
            {
                for (var x = Math.Max(0, left); x < Math.Min(Width, right); x++)
                {
                    var at = (y * Width + x) * 3;
                    (rgb[at], rgb[at + 1], rgb[at + 2]) = (r, g, b);
                }
            }
        }
        var random = new Random(3);
        for (var y = 0; y < Height; y += 20)
        {
            for (var x = 0; x < Width; x += 20)
            {
                var shade = (byte)random.Next(120, 220);
                Fill(x, y, x + 20, y + 20, shade, shade, (byte)(shade - 30));
            }
        }
        Fill(0, sheetTop, Width, 440, 250, 250, 250);
        Fill(120, sheetTop + 4, 180, sheetTop + 10, 40, 40, 40);
        for (var column = 0; column < 40; column++)
        {
            var level = (byte)(40 + column * 53 % 180);
            Fill(20 + column * 4, sheetTop + 16, 24 + column * 4, sheetTop + 34, level, level, level);
        }
        for (var row = 0; sheetTop + 40 + row * 50 < 440; row++)
        {
            var shade = (byte)(60 + row * 37 % 150);
            Fill(0, sheetTop + 40 + row * 50, Width, Math.Min(440, sheetTop + 90 + row * 50), shade, (byte)(255 - shade), 128);
        }
        return new(sequence, Width, Height, rgb);
    }

    [Fact]
    public void ADragDoesNotStartOnTheMapUnderNoLayerOrNearTheSheetsEdgeButMayStartOnTheSheet()
    {
        var reading = Home();
        Assert.Contains("drawing area \"Map\"", AndroidDragStarts.Refused(reading, Container, 150, 200), StringComparison.Ordinal);
        Assert.Contains("edge of the sheet \"Nearby stops\"", AndroidDragStarts.Refused(reading, Container, 150, 245), StringComparison.Ordinal);
        Assert.Contains("edge of the sheet \"Nearby stops\"", AndroidDragStarts.Refused(reading, Container, 150, 258), StringComparison.Ordinal);
        Assert.Null(AndroidDragStarts.Refused(reading, Container, 150, 330));
    }

    [Fact]
    public void ADragDoesNotStartOnABackdropOrOnAModalDrawerTheContentIsNotOn()
    {
        var reading = Home(Layer("drawer", "Menu", "modal", 0, 0, 667, 1000), Layer("backdrop", "Dimmed backdrop", "modal", 0, 0, 1000, 1000));
        Assert.Contains("backdrop \"Dimmed backdrop\"", AndroidDragStarts.Refused(reading, Container, 250, 330), StringComparison.Ordinal);
        Assert.Contains("drawer \"Menu\"", AndroidDragStarts.Refused(reading, Container, 100, 330), StringComparison.Ordinal);
        // The drawer's own list lies on the drawer, so a drag on it is the drawer's.
        Assert.Null(AndroidDragStarts.Refused(reading, new AndroidDragContent(Box, [new AndroidNodeBounds(10, 100, 190, 400)]), 100, 330));
    }

    // Until L83 this test followed the sheet by the tree's words alone, with no pictures; the tree now only supports the
    // picture (L83), so the sheet is followed by the picture of its top edge, and what a drag may start on is unchanged.
    [Fact]
    public void TheSheetLoweredUntilOnlyItsHeadingShowsIsFollowedByThePicture()
    {
        var then = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 250, 300, 290)), Node(2, "Stop 1", new(0, 290, 300, 340)) };
        var now = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 400, 300, 440)) };
        var (followed, lost) = AndroidDragStarts.Followed(Home(), then, Picture(250), now, Picture(400, 2), Settings);

        Assert.Empty(lost);
        Assert.Equal(400, SheetTop(followed));
        // The sheet's rows moved down with it: what the drag moves is now from y 400 to 440.
        var lowered = new AndroidDragContent(Box, [new AndroidNodeBounds(0, 400, 300, 440)]);
        Assert.Contains("drawing area \"Map\"", AndroidDragStarts.Refused(followed, lowered, 150, 380), StringComparison.Ordinal);
        Assert.Contains("edge of the sheet", AndroidDragStarts.Refused(followed, lowered, 150, 393), StringComparison.Ordinal);
        Assert.Null(AndroidDragStarts.Refused(followed, lowered, 150, 420));
    }

    [Fact]
    public void TheSheetIsFollowedByThePictureOfItsTopEdgeWhereTheTreeHasNothingInIt()
    {
        var (followed, lost) = AndroidDragStarts.Followed(Home(), [], Picture(250), [], Picture(150, 2), Settings);

        Assert.Empty(lost);
        Assert.Equal(150, SheetTop(followed));
    }

    [Fact]
    public void ASheetWhoseTopEdgeLooksAsItWasHasNotMovedThoughItsRowsScrolledInTheTree()
    {
        // The rows scrolled inside the sheet; the sheet itself stayed where it was.
        var then = new[] { Node(1, "Stop 1", new(0, 290, 300, 340)), Node(2, "Stop 2", new(0, 340, 300, 390)) };
        var now = new[] { Node(2, "Stop 2", new(0, 290, 300, 340)), Node(3, "Stop 3", new(0, 340, 300, 390)) };
        var (followed, lost) = AndroidDragStarts.Followed(Home(), then, Picture(250), now, Picture(250, 2), Settings);

        Assert.Empty(lost);
        Assert.Equal(250, SheetTop(followed));
    }

    [Fact]
    public void ASheetThatMovedAndCannotBeFoundAgainIsLeftOutAndSaidToBeLost()
    {
        // Nothing of the sheet is in either tree, and the picture no longer shows its top edge anywhere.
        var flat = new AndroidLivePreviewFrame(2, Width, Height, new byte[Width * Height * 3]);
        var (followed, lost) = AndroidDragStarts.Followed(Home(), [], Picture(250), [], flat, Settings);

        Assert.Contains(lost, line => line.Contains("sheet \"Nearby stops\"", StringComparison.Ordinal));
        Assert.DoesNotContain(followed.Layers, layer => layer.Kind == "sheet");
        // Left out, its place is judged by what is under it: the map, so no drag starts there.
        Assert.NotNull(AndroidDragStarts.Refused(followed, Container, 150, 330));
    }
}
