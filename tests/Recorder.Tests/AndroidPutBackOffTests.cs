using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A move back whose drags stopped improving a few pixels off: the shift every item that moved agrees on, with drawn
/// content left out, and whether every target is wholly on screen with nothing drawn over it there. Everything here is
/// synthetic.
/// </summary>
public sealed class AndroidPutBackOffTests
{
    private static readonly AndroidNodeBounds Window = new(0, 0, 300, 500);
    private static readonly AndroidScrollTarget Page = new([0], "android.widget.ScrollView", "fixture:id/page", new(0, 0, 300, 500));

    private static AndroidTreeNode Node(int index, int? parent, string type, AndroidNodeBounds bounds, string? text = null) => new()
    {
        Index = index, Parent = parent, WindowId = 1, ClassName = type, Bounds = bounds, Text = text, PackageName = "fixture.app",
        VisibleToUser = true, Enabled = true, Checked = "unchecked", ViewId = index == 1 ? "fixture:id/page" : null
    };

    /// <summary>A page holding three rows of words, each moved down by its own amount, and the extra nodes given.</summary>
    private static AndroidTreeNode[] Page3(int first, int second, int third, params AndroidTreeNode[] more) =>
    [
        Node(0, null, "android.widget.FrameLayout", Window),
        Node(1, 0, "android.widget.ScrollView", new(0, 0, 300, 500)),
        Node(2, 1, "android.widget.TextView", new(0, 100 + first, 300, 150 + first), "Fixture row one"),
        Node(3, 1, "android.widget.TextView", new(0, 200 + second, 300, 250 + second), "Fixture row two"),
        Node(4, 1, "android.widget.TextView", new(0, 300 + third, 300, 350 + third), "Fixture row three"),
        .. more
    ];

    [Fact]
    public void ItemsOffAlikeGiveTheirShiftAndItemsOffByDifferentAmountsGiveNone()
    {
        var start = Page3(0, 0, 0);
        Assert.Equal((0, 10, 3), AndroidScrollMovement.Uniform(start, Page3(10, 11, 9), Page));
        Assert.Null(AndroidScrollMovement.Uniform(start, Page3(10, 10, 20), Page));
        // Nothing moved: no shift to keep.
        Assert.Null(AndroidScrollMovement.Uniform(start, Page3(0, 1, 0), Page));
    }

    [Fact]
    public void DrawnContentThatMovesOtherwiseIsLeftOut()
    {
        AndroidTreeNode[] Map(int marker) =>
        [
            Node(5, 1, "android.view.TextureView", new(0, 400, 300, 480), "Fixture map"),
            Node(6, 5, "android.view.View", new(10, 410 + marker, 40, 440 + marker), "Fixture marker")
        ];
        var start = Page3(0, 0, 0, Map(0));
        Assert.Equal((0, 10, 3), AndroidScrollMovement.Uniform(start, Page3(10, 10, 10, Map(30)), Page));
    }

    [Fact]
    public void TargetsWhollyOnScreenWithNothingOverThemPassAndOneCutOrCoveredIsNamed()
    {
        var start = Page3(0, 0, 0);
        Assert.Null(AndroidInteractionExploration.ShiftedTargetProblem(start, Page3(10, 10, 10), Page, AndroidScrollAxis.Vertical, 10,
            Window, null));
        // The proposals' targets alone are checked when they are given: row two only.
        Assert.Null(AndroidInteractionExploration.ShiftedTargetProblem(start, Page3(10, 10, 40), Page, AndroidScrollAxis.Vertical, 10,
            Window, new HashSet<int> { 3 }));
        // A target not where the shift puts it.
        Assert.Contains("\"Fixture row three\" at (0, 300) to (300, 350) was not found once where that shift puts it",
            AndroidInteractionExploration.ShiftedTargetProblem(start, Page3(10, 10, 40), Page, AndroidScrollAxis.Vertical, 10, Window, null),
            StringComparison.Ordinal);
        // A target the window's edge cuts.
        AndroidTreeNode[] low = [.. Page3(0, 0, 0).Select(node => node.Index == 4 ? node with { Bounds = new(0, 440, 300, 495) } : node)];
        AndroidTreeNode[] lowNow = [.. Page3(10, 10, 10).Select(node => node.Index == 4 ? node with { Bounds = new(0, 450, 300, 505) } : node)];
        Assert.Contains("was not wholly on screen",
            AndroidInteractionExploration.ShiftedTargetProblem(low, lowNow, Page, AndroidScrollAxis.Vertical, 10, Window, null),
            StringComparison.Ordinal);
        // A button drawn over a target's center.
        var over = Node(7, 0, "android.widget.Button", new(100, 200, 200, 240), "Fixture floating button") with { Clickable = true };
        Assert.Contains("\"Fixture row two\" at (0, 210) to (300, 260) had the Button \"Fixture floating button\"",
            AndroidInteractionExploration.ShiftedTargetProblem(start, Page3(10, 10, 10, over), Page, AndroidScrollAxis.Vertical, 10,
                Window, new HashSet<int> { 3 }), StringComparison.Ordinal);
    }

    [Fact]
    public void ATargetFoundWhereItWasStaysAndOneThatMovedFromUnderItIsNamed()
    {
        // A bar drawn over the page from outside it, and a button fixed in it, both where they were.
        var bar = Node(8, 0, "android.widget.TextView", new(20, 10, 280, 40), "Fixture search bar");
        var fixedButton = Node(9, 1, "android.widget.Button", new(200, 420, 280, 480), "Fixture fixed button") with { Clickable = true };
        var start = Page3(0, 0, 0, bar, fixedButton);
        var stayed = new List<AndroidNodeBounds>();
        Assert.Null(AndroidInteractionExploration.ShiftedTargetProblem(start, Page3(10, 10, 10, bar, fixedButton), Page,
            AndroidScrollAxis.Vertical, 10, Window, null, stayed));
        Assert.Equal([bar.Bounds, fixedButton.Bounds], stayed);
        // A row whose center was under the bar that stayed: its point could not be told from the bar's.
        AndroidTreeNode[] under(int shift) => [.. Page3(0, 0, 0, bar).Select(node => node.Index == 2 ?
            node with { Bounds = new(0, 20 + shift, 300, 50 + shift) } : node)];
        Assert.Contains("\"Fixture row one\" at (0, 20) to (300, 50) moved with the content, but its center was inside the TextView " +
            "\"Fixture search bar\"", AndroidInteractionExploration.ShiftedTargetProblem(under(0), under(10), Page,
                AndroidScrollAxis.Vertical, 10, Window, new HashSet<int> { 2, 8 }), StringComparison.Ordinal);
    }

    [Fact]
    public void AnItemAlreadyDrawnOverATargetAtTheStartAndAMapHolderThatChangedSizeDoNotStopIt()
    {
        // A label drawn over a tiny row marker at the start, and still over it once both moved.
        AndroidTreeNode[] marked(int shift) =>
        [
            .. Page3(shift, shift, shift),
            Node(10, 1, "android.view.View", new(10, 210 + shift, 12, 212 + shift), "Fixture marker words"),
            Node(11, 1, "android.widget.TextView", new(10, 210 + shift, 100, 240 + shift), "Fixture marker label")
        ];
        Assert.Null(AndroidInteractionExploration.ShiftedTargetProblem(marked(0), marked(10), Page, AndroidScrollAxis.Vertical, 10,
            Window, null));
        // A tappable holder of a map whose bottom follows the content: its center stays on the map.
        AndroidTreeNode[] mapped(int shift) =>
        [
            Node(0, null, "android.widget.FrameLayout", Window),
            Node(1, 0, "android.widget.ScrollView", new(0, 0, 300, 500)),
            Node(12, 1, "android.widget.FrameLayout", new(0, 0, 300, 200 + shift)) with { Clickable = true },
            Node(13, 12, "android.view.TextureView", new(0, 0, 300, 200 + shift), "Fixture map"),
            Node(2, 1, "android.widget.TextView", new(0, 220 + shift, 300, 270 + shift), "Fixture row one"),
            Node(3, 1, "android.widget.TextView", new(0, 300 + shift, 300, 350 + shift), "Fixture row two")
        ];
        Assert.Null(AndroidInteractionExploration.ShiftedTargetProblem(mapped(0), mapped(10), Page, AndroidScrollAxis.Vertical, 10,
            Window, null));
    }
}
