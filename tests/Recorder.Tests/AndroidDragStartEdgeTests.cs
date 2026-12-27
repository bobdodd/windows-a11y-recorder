using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// L82, under Rule A of docs/architecture/android-exploration-pre-retest-plan.md: a layer read by the model is followed
// to where it is now by its top edge, and each of its other edges moves by the same shift unless it lies at the edge of
// the app's part of the screen. A sheet that rests on a bar of the screen itself, such as a tab bar, does not move its
// bottom edge when it is raised or lowered: it grows or shrinks. The bottom edge stays where it was when what lies just
// below it, off every drawing area and on no layer, is shown as it was in the picture. Otherwise the layer moves whole, as
// before. Since L83 the tree only supports the picture, so with no pictures a layer that moved is left out.
//
// The readings here are synthetic: a 300 by 500 phone whose picture is read in thousandths, with a title bar, a map drawn
// under every layer from y 60 to 440, a sheet over the map from y 250 to 440, and a tab bar of the screen itself from
// y 440 to 500, which the model did not read as a layer.

public sealed class AndroidDragStartEdgeTests
{
    private const int Width = 300;
    private const int Height = 500;
    private const int TabBar = 440;
    private static readonly AndroidNodeBounds Box = new(0, 60, 300, 440);
    private static readonly AndroidRelocationSettings Settings = new();

    private static AndroidPlacementModelAnswer.Layer Layer(string kind, string name, params int[] box) =>
        new(kind, name, box, "not_modal");

    private static readonly AndroidPlacementModelAnswer.DrawingArea Map = new("Map", [0, 120, 1000, 880], 0, "map");

    private static AndroidPlaceReading Home() =>
        new([Layer("sheet", "Nearby stops", 0, 500, 1000, 880), Layer("other", "Title bar", 0, 0, 1000, 120)], [Map], 0, Height, Width);

    // A card over the map from y 300 to 380, with the map under it and the tab bar further below.
    private static AndroidPlaceReading CardOverMap() =>
        new([Layer("card", "Route card", 0, 600, 1000, 760), Layer("other", "Title bar", 0, 0, 1000, 120)], [Map], 0, Height, Width);

    private static AndroidTreeNode Node(int index, string? text, AndroidNodeBounds bounds) =>
        new() { Index = index, Bounds = bounds, Text = text, VisibleToUser = true, ClassName = "android.widget.TextView", Checked = "unchecked" };

    private static (int Top, int Bottom) Edges(AndroidPlaceReading reading, string kind)
    {
        var box = reading.PhoneBox(reading.Layers.Single(layer => layer.Kind == kind).Box);
        return (box.Top, box.Bottom);
    }

    private static AndroidTreeNode[] Tabs(int from) =>
        [Node(from, "Nearby", new(0, 450, 150, 500)), Node(from + 1, "Lines", new(150, 450, 300, 500))];

    // A picture with the map's texture everywhere above the tab bar; a white sheet from its top edge down to the tab bar,
    // with a dark grip, a heading drawn as columns of their own brightness and rows of their own shade down to the tab
    // bar's edge; and the tab bar, two tabs drawn as blocks of their own brightness. With the tabs swapped, the tab bar
    // looks different, as when another tab is chosen.
    private static AndroidLivePreviewFrame Picture(int? sheetTop, ulong sequence = 1, (int Top, int Bottom)? card = null,
        bool tabsSwapped = false)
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
            Fill(120, top + 4, 180, top + 10, 40, 40, 40);
            for (var column = 0; column < 40; column++)
            {
                var level = (byte)(40 + column * 53 % 180);
                Fill(20 + column * 4, top + 16, 24 + column * 4, top + 34, level, level, level);
            }
            for (var row = 0; top + 40 + row * 50 < TabBar; row++)
            {
                var shade = (byte)(60 + row * 37 % 150);
                Fill(0, top + 40 + row * 50, Width, Math.Min(TabBar, top + 90 + row * 50), shade, (byte)(255 - shade), 128);
            }
        }
        if (card is var (cardTop, cardBottom))
        {
            Fill(0, cardTop, Width, cardBottom, 245, 245, 245);
            for (var column = 0; column < 30; column++)
            {
                var level = (byte)(30 + column * 41 % 190);
                Fill(10 + column * 5, cardTop + 10, 14 + column * 5, cardTop + 30, level, level, level);
            }
        }
        var (first, second) = tabsSwapped ? ((byte)90, (byte)230) : ((byte)230, (byte)90);
        Fill(0, TabBar, 150, Height, first, first, first);
        Fill(150, TabBar, Width, Height, second, second, second);
        Fill(60, 460, 90, 480, 30, 30, 200);
        Fill(210, 460, 240, 480, 200, 30, 30);
        return new(sequence, Width, Height, rgb);
    }

    [Fact]
    public void ASheetRaisedOverATabBarThatLooksAsItWasKeepsItsBottomEdgeAndGrows()
    {
        var (followed, lost) = AndroidDragStarts.Followed(Home(), [], Picture(250), [], Picture(100, 2), Settings);

        Assert.Empty(lost);
        Assert.Equal((100, 440), Edges(followed, "sheet"));
        // The raised sheet's rows, from y 140 to the tab bar, lie on the sheet, so a start on them is the sheet's.
        var raised = new AndroidDragContent(Box, [new AndroidNodeBounds(0, 140, 300, 440)]);
        Assert.Null(AndroidDragStarts.Refused(followed, raised, 150, 400));
    }

    [Fact]
    public void ASheetLoweredOverATabBarThatLooksAsItWasKeepsItsBottomEdgeAndShrinks()
    {
        var (followed, lost) = AndroidDragStarts.Followed(Home(), [], Picture(250), [], Picture(350, 2), Settings);

        Assert.Empty(lost);
        Assert.Equal((350, 440), Edges(followed, "sheet"));
        // The tab bar is not the sheet's: a start on it is refused.
        var lowered = new AndroidDragContent(Box, [new AndroidNodeBounds(0, 390, 300, 440)]);
        Assert.NotNull(AndroidDragStarts.Refused(followed, lowered, 150, 470));
        Assert.Null(AndroidDragStarts.Refused(followed, lowered, 150, 410));
    }


    [Fact]
    public void ACardOverTheMapMovesWholeThoughTheMapUnderItLooksAsItWas()
    {
        // What lies just below the card is the map, a drawing area, which says nothing of whether the card rests on it.
        var (followed, lost) = AndroidDragStarts.Followed(CardOverMap(), [], Picture(null, 1, (300, 380)), [],
            Picture(null, 2, (200, 280)), Settings);

        Assert.Empty(lost);
        Assert.Equal((200, 280), Edges(followed, "card"));
    }


    [Fact]
    public void ASheetRaisedOverATabBarThatLooksDifferentNowMovesWhole()
    {
        // Another tab was chosen as the sheet rose, so the picture cannot say the sheet still rests on the bar.
        var (followed, lost) = AndroidDragStarts.Followed(Home(), [], Picture(250), [], Picture(100, 2, tabsSwapped: true), Settings);

        Assert.Empty(lost);
        Assert.Equal((100, 290), Edges(followed, "sheet"));
    }

    private static AndroidTreeNode[] TabsFrom(int from, int top) =>
        [Node(from, "Nearby", new(0, top, 150, 500)), Node(from + 1, "Lines", new(150, top, 300, 500))];

    // Until L83, six tests here followed a layer with no pictures, by the tree's words alone: a sheet raised or lowered over
    // tabs found again at the same place, with the tabs starting at, just above or further above its edge as read, a sheet
    // whose own clipped row lay past its edge, and a card over the map whose words moved. The tree now only supports the
    // picture (L83): with no pictures, a layer that moved is left out, whatever the words show, so the bottom edge check by
    // the tree's words is gone with it. Each case is kept, with that expectation.
    public static TheoryData<string, int, int, int, int> WordsAlone => new()
    {
        { "sheet raised, tabs at the edge", 250, 100, 450, 0 },
        { "sheet raised, tabs 2 px above the edge", 250, 100, 438, 0 },
        { "sheet lowered, tabs 1 px above the edge", 250, 350, 439, 0 },
        { "sheet raised, tabs 13 px above the edge", 250, 100, 427, 0 },
        { "sheet raised, its own row clipped past the edge", 250, 100, 0, 1 },
        { "card over the map moved by its words", 300, 200, 450, 2 },
    };

    [Theory]
    [MemberData(nameof(WordsAlone))]
    public void WithNoPicturesALayerThatMovedIsLeftOutWhateverTheTreesWordsShow(string name, int thenTop, int nowTop, int tabsTop, int shape)
    {
        var heading = shape == 2 ? "Route 51" : "Nearby stops";
        var height = shape == 2 ? 30 : 40;
        var below = shape switch
        {
            1 => new[] { Node(5, "Stop 4", new(10, 430, 290, 442)), Node(6, "Stop 5", new(10, 440, 290, 442)) },
            2 => [Node(9, "Stop marker", new(100, 390, 200, 410)), .. TabsFrom(2, tabsTop)],
            _ => TabsFrom(2, tabsTop),
        };
        var then = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, heading, new(0, thenTop, 300, thenTop + height)) }.Concat(below).ToArray();
        var now = new[] { Node(0, "Trips", new(0, 0, 300, 60)), Node(1, heading, new(0, nowTop, 300, nowTop + height)) }.Concat(below).ToArray();
        var reading = shape == 2 ? CardOverMap() : Home();
        var kind = shape == 2 ? "card" : "sheet";
        var (followed, lost) = AndroidDragStarts.Followed(reading, then, null, now, null, Settings);

        Assert.True(lost.Any(line => line.Contains($"{kind} \"", StringComparison.Ordinal)), name);
        Assert.DoesNotContain(followed.Layers, layer => layer.Kind == kind);
    }
}
