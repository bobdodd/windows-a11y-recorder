using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A thin strip along a scrolling list's end edge that changes only after Android reported the list scrolled is the
/// list's scrollbar showing and fading, not content that changes by itself. The times and pictures here are synthetic.
/// </summary>
public sealed class AndroidQuietWatchScrollbarTests
{
    private const long Second = 1_000_000_000;
    private const int Width = 300, Height = 500;
    private static readonly AndroidNodeBounds List = new(0, 60, 300, 440);

    private static readonly AndroidScrollContainer Container = new(1,
        new([0], "android.widget.ListView", null, List), AndroidScrollAxis.Vertical, null, true, [], true, null, null);

    private static AndroidAccessibilityEvent Scrolled(long at, AndroidNodeBounds? bounds = null, string className = "android.widget.ListView") => new()
    {
        Index = 5, EventType = 4096, EventTypeName = AndroidTalkBackSignals.Scrolled, EventTimeMilliseconds = 1,
        ReceivedPhoneNanoseconds = at, HandledPhoneNanoseconds = at, WindowId = 11,
        Source = new AndroidAccessibilityNode { WindowId = 11, ClassName = className, Bounds = bounds ?? List, Checked = "false" }
    };

    /// <summary>The tiles in the picture's last column inside the list, from <paramref name="top"/> to <paramref name="bottom"/>.</summary>
    private static int[] EdgeTiles(int top, int bottom) => Enumerable.Range(0, AndroidPreviewSample.Columns * AndroidPreviewSample.Rows)
        .Where(tile => tile % AndroidPreviewSample.Columns == AndroidPreviewSample.Columns - 1 &&
            AndroidQuietWatch.TileBounds(tile, Width, Height) is var box && box.Top >= top && box.Bottom <= bottom).ToArray();

    private static (int, int, long[][]) Picture(int[] tiles, params long[] times)
    {
        var all = new long[AndroidPreviewSample.Columns * AndroidPreviewSample.Rows][];
        for (var tile = 0; tile < all.Length; tile++)
        {
            all[tile] = tiles.Contains(tile) ? times : [];
        }
        return (Width, Height, all);
    }

    [Fact]
    public void AStripThatShowsJustAfterTheListScrolledAndFadesLaterIsTheScrollbar()
    {
        var tiles = EdgeTiles(100, 300);
        // The bar shows as the list scrolls, before the watch, and fades 1.6 s later, during it.
        var picture = Picture(tiles, 15 * Second, 16_600_000_000);
        var strip = AndroidQuietWatch.ScrollbarStrip(tiles, picture, [Container], [Scrolled(15_060_000_000)], 16 * Second, 20 * Second);
        Assert.NotNull(strip);
        Assert.All(tiles, tile => Assert.Contains(tile, strip));
        // Shown during the watch, within half a second of the scroll, with no change before.
        picture = Picture(tiles, 17 * Second);
        Assert.NotNull(AndroidQuietWatch.ScrollbarStrip(tiles, picture, [Container], [Scrolled(17_200_000_000)], 16 * Second, 20 * Second));
    }

    [Fact]
    public void ABarWhosePictureWasSampledJustAfterTheScrollThatShowedItIsStillTheScrollbar()
    {
        var tiles = EdgeTiles(100, 300);
        // The preview keeps pictures at least 150 ms apart, so the bar's appearance is dated 90 ms after the scroll that
        // showed it; its fade comes during the watch.
        var picture = Picture(tiles, 16_700_000_000, 18_140_000_000);
        Assert.NotNull(AndroidQuietWatch.ScrollbarStrip(tiles, picture, [Container], [Scrolled(16_610_000_000)], 17_500_000_000, 20 * Second));
        // A scroll more than half a second before the appearance does not explain the fade.
        Assert.Null(AndroidQuietWatch.ScrollbarStrip(tiles, picture, [Container], [Scrolled(16_100_000_000)], 17_500_000_000, 20 * Second));
    }

    [Fact]
    public void AStripThatChangesWithNoScrollBeforeItIsContentOfItsOwn()
    {
        var tiles = EdgeTiles(100, 300);
        // A second change with no scroll between it and the first: not a scrollbar.
        var picture = Picture(tiles, 15 * Second, 16_600_000_000, 18_600_000_000);
        Assert.Null(AndroidQuietWatch.ScrollbarStrip(tiles, picture, [Container], [Scrolled(15_060_000_000)], 16 * Second, 20 * Second));
        // No scroll event at all.
        Assert.Null(AndroidQuietWatch.ScrollbarStrip(tiles, Picture(tiles, 17 * Second), [Container], [], 16 * Second, 20 * Second));
        // A scroll from another view, which only overlaps the list's place by class.
        Assert.Null(AndroidQuietWatch.ScrollbarStrip(tiles, Picture(tiles, 17 * Second), [Container],
            [Scrolled(17 * Second, className: "android.widget.HorizontalScrollView")], 16 * Second, 20 * Second));
    }

    [Fact]
    public void ARegionWiderThanTheEdgeStripIsNotTheScrollbar()
    {
        var edge = EdgeTiles(100, 300);
        var wider = edge.Concat(edge.Select(tile => tile - 3)).ToArray();
        var picture = Picture(wider, 17 * Second);
        Assert.Null(AndroidQuietWatch.ScrollbarStrip(wider, picture, [Container], [Scrolled(17_100_000_000)], 16 * Second, 20 * Second));
        // A strip outside the list's bounds is not its scrollbar either.
        var outside = EdgeTiles(450, 500);
        Assert.Null(AndroidQuietWatch.ScrollbarStrip(outside, Picture(outside, 17 * Second), [Container], [Scrolled(17_100_000_000)],
            16 * Second, 20 * Second));
    }

    [Fact]
    public void AChangeThatComesWithAMoveCausedByInputOverItIsTheInputs()
    {
        var card = new AndroidNodeBounds(15, 260, 285, 390);
        IReadOnlyList<(long, AndroidNodeBounds)> moves = [(10 * Second, new(0, 250, 300, 400))];
        Assert.True(AndroidSlideTracker.Caused(10_300_000_000, card, moves, [9_500_000_000]));
        // Too long after the move, a move with no input before it, or a move elsewhere: the area's own change.
        Assert.False(AndroidSlideTracker.Caused(10_600_000_000, card, moves, [9_500_000_000]));
        Assert.False(AndroidSlideTracker.Caused(10_300_000_000, card, moves, [8 * Second]));
        Assert.False(AndroidSlideTracker.Caused(10_300_000_000, card, [(10 * Second, new(0, 420, 300, 480))], [9_500_000_000]));
    }
}
