using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// L83, under Rule A of docs/architecture/android-exploration-pre-retest-plan.md: a layer the model read is followed to
// where it is now by the picture, and the tree only supports the picture, never decides alone. The picture looks for the
// layer's top band; where that band is not shown as it was anywhere, it looks for shorter bands from the layer's top edge,
// so a sheet lowered until only its heading shows is still found by its heading. Where the picture finds more than one
// place that looks the same, the tree's words may choose among them. Where the picture cannot place the layer, or there is
// no picture, the layer is left out of the reading the drag is placed from, which refuses more starts, not fewer, whatever
// the tree shows.
//
// The readings here are synthetic: a 300 by 500 phone whose picture is read in thousandths, with a title bar, a map drawn
// under every layer from y 60 to 440 and a sheet over it, and a tab bar of the screen itself from y 440 to 500.
public sealed class AndroidDragStartFollowTests
{
    private const int Width = 300;
    private const int Height = 500;
    private const int TabBar = 440;
    private static readonly AndroidRelocationSettings Settings = new();

    private static AndroidPlacementModelAnswer.Layer Layer(string kind, string name, params int[] box) =>
        new(kind, name, box, "not_modal");

    private static readonly AndroidPlacementModelAnswer.DrawingArea Map = new("Map", [0, 120, 1000, 880], 0, "map");

    // The sheet read fully open, from y 60 to the tab bar.
    private static AndroidPlaceReading Open() =>
        new([Layer("sheet", "Nearby stops", 0, 120, 1000, 880), Layer("other", "Title bar", 0, 0, 1000, 120)], [Map], 0, Height, Width);

    // The sheet read half open, from y 250 to the tab bar.
    private static AndroidPlaceReading Half() =>
        new([Layer("sheet", "Nearby stops", 0, 500, 1000, 880), Layer("other", "Title bar", 0, 0, 1000, 120)], [Map], 0, Height, Width);

    private static AndroidTreeNode Node(int index, string? text, AndroidNodeBounds bounds) =>
        new() { Index = index, Bounds = bounds, Text = text, VisibleToUser = true, ClassName = "android.widget.TextView", Checked = "unchecked" };

    // The map's own view, under the sheet, with words of its own and a box that fills the sheet's container, as a map
    // view a transit app draws its sheet over is in the tree.
    private static AndroidTreeNode MapView(int index) =>
        new() { Index = index, Bounds = new(0, 60, 300, TabBar), ContentDescription = "Map", VisibleToUser = true, ClassName = "android.view.View", Checked = "unchecked" };

    private static (int Top, int Bottom)? Edges(AndroidPlaceReading reading)
    {
        var sheet = reading.Layers.SingleOrDefault(layer => layer.Kind == "sheet");
        if (sheet is null)
        {
            return null;
        }
        var box = reading.PhoneBox(sheet.Box);
        return (box.Top, box.Bottom);
    }

    // A picture with the map's texture above the tab bar; a white sheet from its top edge down to the tab bar, with a dark
    // grip, a heading of 40 pixels drawn as columns of their own brightness and rows of their own shade below it; and the
    // tab bar. With a copy, the sheet's heading and first row are also drawn at that top, as a second sheet of the same
    // design is.
    internal static AndroidLivePreviewFrame Picture(int? sheetTop, ulong sequence = 1, int? copy = null)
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
        void Heading(int top)
        {
            Fill(0, top, Width, Math.Min(TabBar, top + 40), 250, 250, 250);
            Fill(120, top + 4, 180, top + 10, 40, 40, 40);
            for (var column = 0; column < 40; column++)
            {
                var level = (byte)(40 + column * 53 % 180);
                Fill(20 + column * 4, top + 16, 24 + column * 4, top + 34, level, level, level);
            }
        }
        var random = new Random(3);
        for (var y = 0; y < TabBar; y += 20)
        {
            for (var x = 0; x < Width; x += 20)
            {
                var shade = (byte)random.Next(120, 220);
                Fill(x, y, x + 20, y + 20, shade, shade, (byte)(shade - 30));
            }
        }
        if (sheetTop is { } top)
        {
            Fill(0, top, Width, TabBar, 250, 250, 250);
            Heading(top);
            for (var row = 0; top + 40 + row * 50 < TabBar; row++)
            {
                var shade = (byte)(60 + row * 37 % 150);
                Fill(0, top + 40 + row * 50, Width, Math.Min(TabBar, top + 90 + row * 50), shade, (byte)(255 - shade), 128);
            }
        }
        if (copy is { } second)
        {
            Heading(second);
            Fill(0, second + 40, Width, Math.Min(TabBar, second + 90), 60, 195, 128);
        }
        Fill(0, TabBar, 150, Height, 230, 230, 230);
        Fill(150, TabBar, Width, Height, 90, 90, 90);
        return new(sequence, Width, Height, rgb);
    }

    /// <summary>
    /// F6 steps 437, 440 and 442 on the twin: the sheet read fully open was lowered until only its heading shows, 40 pixels,
    /// less than its 64 pixel top band. The picture finds it by a shorter band from its top edge. Before the fix, the picture
    /// found no band, and the tree's words took the map view under the sheet, whose words are nearest the sheet's top edge
    /// and which did not move, so the sheet was taken as not moved.
    /// </summary>
    [Fact]
    public void ASheetLoweredUntilOnlyItsHeadingShowsIsFoundByThePictureNotByTheMapViewUnderIt()
    {
        var then = new[] { Node(0, "Trips", new(0, 0, 300, 60)), MapView(1), Node(2, "Nearby stops", new(0, 60, 300, 100)), Node(3, "Stop 1", new(0, 100, 300, 150)) };
        var now = new[] { Node(0, "Trips", new(0, 0, 300, 60)), MapView(1), Node(2, "Nearby stops", new(0, 400, 300, 440)) };
        var (followed, lost) = AndroidDragStarts.Followed(Open(), then, Picture(60), now, Picture(400, 2), Settings);

        Assert.Empty(lost);
        Assert.Equal(400, Edges(followed)?.Top);
        // A drag that moves the sheet's heading does not start on the map just above it.
        var lowered = new AndroidDragContent(new(0, 60, 300, TabBar), [new AndroidNodeBounds(0, 400, 300, 440)]);
        Assert.NotNull(AndroidDragStarts.Refused(followed, lowered, 150, 393));
        Assert.Null(AndroidDragStarts.Refused(followed, lowered, 150, 420));
    }

    /// <summary>As above, with no words in either tree: the picture alone finds the sheet. Before the fix it was left out.</summary>
    [Fact]
    public void ASheetLoweredUntilOnlyItsHeadingShowsIsFoundByThePictureAloneWhereTheTreeHasNoWords()
    {
        var (followed, lost) = AndroidDragStarts.Followed(Open(), [], Picture(60), [], Picture(400, 2), Settings);

        Assert.Empty(lost);
        Assert.Equal(400, Edges(followed)?.Top);
    }

    /// <summary>
    /// The picture shows the sheet's top band changed and shows the sheet nowhere, as when another layer covers it. The
    /// tree's words say the sheet moved to y 300. The tree does not override the picture: the sheet is left out. Before the
    /// fix it was placed at y 300 by the words alone.
    /// </summary>
    [Fact]
    public void ASheetThePictureShowsNowhereIsLeftOutThoughTheTreesWordsSayWhereItMoved()
    {
        var then = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 250, 300, 290)) };
        var now = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 300, 300, 340)) };
        var (followed, lost) = AndroidDragStarts.Followed(Half(), then, Picture(250), now, Picture(null, 2), Settings);

        Assert.Contains(lost, line => line.Contains("sheet \"Nearby stops\"", StringComparison.Ordinal));
        Assert.Null(Edges(followed));
    }

    /// <summary>
    /// The picture shows the sheet's top band changed and shows nothing like it anywhere, and the tree's words, from the map
    /// view under the sheet, say nothing moved. The tree does not override the picture: the sheet is left out, not kept where
    /// it was. Before the fix it was kept where it was read.
    /// </summary>
    [Fact]
    public void ASheetThePictureShowsChangedIsNotKeptWhereItWasByWordsThatDidNotMove()
    {
        // Read fully open, the sheet's box holds the map view, as it holds the sheet's container.
        var then = new[] { Node(0, "Trips", new(0, 0, 300, 60)), MapView(1) };
        var (followed, lost) = AndroidDragStarts.Followed(Open(), then, Picture(60), then, Picture(null, 2), Settings);

        Assert.Contains(lost, line => line.Contains("sheet \"Nearby stops\"", StringComparison.Ordinal));
        Assert.Null(Edges(followed));
    }

    /// <summary>
    /// With no pictures, the tree's words alone do not place a layer that moved: it is left out, whatever the words show.
    /// Before the fix the words placed it.
    /// </summary>
    [Fact]
    public void WithNoPicturesTheTreesWordsAloneDoNotPlaceASheetThatMoved()
    {
        var then = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 250, 300, 290)) };
        var now = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 100, 300, 140)) };
        var (followed, lost) = AndroidDragStarts.Followed(Half(), then, null, now, null, Settings);

        Assert.Contains(lost, line => line.Contains("sheet \"Nearby stops\"", StringComparison.Ordinal));
        Assert.Null(Edges(followed));
    }

    /// <summary>
    /// The picture shows the sheet's top band at two places that look the same, the sheet at y 300 and a copy of its heading
    /// at y 150, and cannot tell which is the sheet. The tree's words, the heading found again 50 pixels lower, choose the
    /// place at y 300. A guard: the code before the fix gave the same by the words alone.
    /// </summary>
    [Fact]
    public void WhereThePictureShowsTwoPlacesThatLookTheSameTheTreesWordsChooseOne()
    {
        var then = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 250, 300, 290)) };
        var now = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 300, 300, 340)) };
        var (followed, lost) = AndroidDragStarts.Followed(Half(), then, Picture(250), now, Picture(300, 2, copy: 150), Settings);

        Assert.Empty(lost);
        Assert.Equal(300, Edges(followed)?.Top);
    }

    /// <summary>
    /// As above, but the tree's words point to neither place the picture shows: the heading's words are found again at y 200.
    /// The tree cannot place the sheet where the picture does not show it, so the sheet is left out. Before the fix it was
    /// placed at y 200 by the words alone.
    /// </summary>
    [Fact]
    public void WhereThePictureShowsTwoPlacesThatLookTheSameWordsPointingToNeitherDoNotPlaceTheSheet()
    {
        var then = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 250, 300, 290)) };
        var now = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, "Nearby stops", new(0, 200, 300, 240)) };
        var (followed, lost) = AndroidDragStarts.Followed(Half(), then, Picture(250), now, Picture(300, 2, copy: 100), Settings);

        Assert.Contains(lost, line => line.Contains("sheet \"Nearby stops\"", StringComparison.Ordinal));
        Assert.Null(Edges(followed));
    }
}
