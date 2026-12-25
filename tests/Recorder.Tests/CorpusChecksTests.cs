using Recorder.Collectors.Android;
using Recorder.Contracts;
using Recorder.ExploreReplay;

namespace Recorder.Tests;

/// <summary>
/// The corpus checks' own touch routing, layout measure and step checks, on made-up trees with numbered nodes only.
/// The routing is Android's: into the children drawn last first, to the deepest node shown at the point that takes the
/// touch.
/// </summary>
public sealed class CorpusChecksTests
{
    private const int Window = 7;

    private static AndroidTreeNode Node(int index, int? parent, int left, int top, int right, int bottom, int drawing = 0,
        bool clickable = false, bool scrollable = false, string? text = null, string className = "android.widget.FrameLayout") => new()
    {
        Index = index, Parent = parent, Bounds = new(left, top, right, bottom), DrawingOrder = drawing, Clickable = clickable,
        Scrollable = scrollable, Text = text, ClassName = className, VisibleToUser = true, Enabled = true, Checked = "unchecked",
        WindowId = Window
    };

    // A screen with a scrolling list under an open drawer: the backdrop covers the window and takes taps; the drawer's
    // panel, drawn last, covers the left part and holds a clickable row.
    private static List<AndroidTreeNode> Drawer() =>
    [
        Node(0, null, 0, 0, 1000, 2000),
        Node(1, 0, 0, 0, 1000, 2000, drawing: 1, scrollable: true),
        Node(2, 1, 0, 400, 1000, 500, clickable: true, text: "Row 1", className: "android.widget.LinearLayout"),
        Node(3, 0, 0, 0, 1000, 2000, drawing: 2, clickable: true, className: "android.view.View"),
        Node(4, 0, 0, 0, 700, 2000, drawing: 3),
        Node(5, 4, 20, 300, 680, 420, clickable: true, text: "Item 1", className: "android.widget.LinearLayout"),
    ];

    [Fact]
    public void ATapOrDragBesideAnOpenDrawerReachesItsBackdropNotTheListUnderIt()
    {
        var nodes = Drawer();
        Assert.Equal(3, CorpusChecks.Touched(nodes, 800, 450, drag: false)?.Index);
        Assert.Equal(3, CorpusChecks.Touched(nodes, 800, 450, drag: true)?.Index);
        Assert.Equal(5, CorpusChecks.Touched(nodes, 300, 350, drag: false)?.Index);
    }

    [Fact]
    public void AContainerThatTakesNoTapLetsTheTapThroughToTheButtonDrawnUnderIt()
    {
        List<AndroidTreeNode> nodes =
        [
            Node(0, null, 0, 0, 1000, 2000),
            Node(1, 0, 900, 1000, 1000, 1100, drawing: 1, clickable: true, className: "android.widget.ImageButton"),
            Node(2, 0, 0, 300, 1000, 2000, drawing: 2, scrollable: true),
        ];
        Assert.Equal(1, CorpusChecks.Touched(nodes, 950, 1050, drag: false)?.Index);
        Assert.Equal(2, CorpusChecks.Touched(nodes, 950, 1050, drag: true)?.Index);
        Assert.Null(CorpusChecks.Touched(nodes, 100, 200, drag: false));
    }

    [Fact]
    public void SiblingsWithTheSameDrawingOrderAreOnTopInTheOrderTheyComeLast()
    {
        List<AndroidTreeNode> nodes =
        [
            Node(0, null, 0, 0, 100, 100),
            Node(1, 0, 0, 0, 100, 100, clickable: true),
            Node(2, 0, 0, 0, 100, 100, clickable: true),
        ];
        Assert.Equal(2, CorpusChecks.Touched(nodes, 50, 50, drag: false)?.Index);
    }

    [Fact]
    public void TheOffsetIsTheLargestMoveOfContentInsideScrollingContainersOnly()
    {
        List<AndroidTreeNode> start =
        [
            Node(0, null, 0, 0, 1000, 2000),
            Node(1, 0, 0, 0, 1000, 100, text: "Title"),
            Node(2, 0, 0, 300, 1000, 2000, scrollable: true),
            Node(3, 2, 0, 400, 1000, 500, text: "Row 1"),
            Node(4, 2, 0, 500, 1000, 600, text: "Row 2"),
        ];
        var near = start.Select(node => node.Index is 3 or 4 ? node with { Bounds = node.Bounds with { Top = node.Bounds.Top - 4, Bottom = node.Bounds.Bottom - 4 } } :
            node.Index == 1 ? node with { Bounds = node.Bounds with { Top = 50, Bottom = 150 } } : node).ToList();
        Assert.Equal(0, CorpusChecks.Offset(start, start));
        Assert.Equal(4, CorpusChecks.Offset(start, near));
        var gone = start.Where(node => node.Index is not (3 or 4)).Append(Node(5, 2, 0, 400, 1000, 500, text: "Row 9")).ToList();
        Assert.Null(CorpusChecks.Offset(start, gone));
    }

    [Fact]
    public void MovedIsFalseOnlyWhenEveryShownNodeIsWhereItWas()
    {
        var nodes = Drawer();
        Assert.False(CorpusChecks.Moved(nodes, nodes));
        var moved = nodes.Select(node => node.Index == 2 ? node with { Bounds = new(0, 380, 1000, 480) } : node).ToList();
        Assert.True(CorpusChecks.Moved(nodes, moved));
        Assert.Null(CorpusChecks.Moved(nodes, []));
    }

    [Theory]
    [InlineData("\"Item 1\" (LinearLayout)", 5)]
    [InlineData("\"Item 1\" (TextView)", null)]
    [InlineData("Unlabelled LinearLayout (row)", null)]
    public void ATargetIsFoundByTheLabelAndClassTheExplorerNamesItBy(string target, int? expected)
    {
        var found = CorpusChecks.TargetNodes(Drawer(), target);
        Assert.Equal(expected, found.SingleOrDefault()?.Index);
    }

    private static AndroidLiveTreeSnapshot Snapshot(IReadOnlyList<AndroidTreeNode> nodes, long index = 1) =>
        new(AndroidLiveTreeState.Observed, index, 0,
        [
            new(new AndroidAccessibilityWindow
            {
                Id = Window, Type = 1, TypeName = "TYPE_APPLICATION", Layer = 1, Bounds = new(0, 0, 1000, 2000), Active = true
            }, new AndroidLiveTreeItems(index, 0, nodes, false, 0))
        ], null, false);

    private static CorpusChecks.Step Step(int number, string input, string? activity, AndroidLiveTreeSnapshot? before, int? x = null, int? y = null,
        bool evidence = false, bool inInvestigation = true, bool returning = false, string? intent = null) =>
        new(number, number, input, activity, evidence, intent, "Screen 1", null, x, y, number * 1_000_000_000L, inInvestigation, "a1",
            returning, before);

    private static CorpusChecks.Recording Recording(IReadOnlyList<CorpusChecks.Step> steps, AndroidLiveTreeSnapshot? start = null) =>
        new(steps, [], [], start is null ? new Dictionary<string, AndroidLiveTreeSnapshot>() : new() { ["a1"] = start });

    [Fact]
    public void ADragOnTheBackdropIsFoundAsReachingNothingThatScrollsAndMovingNothing()
    {
        var shown = Snapshot(Drawer());
        var findings = CorpusChecks.Check(Recording(
        [
            Step(1, "drag", AndroidExplorerRecords.PuttingContentBack, shown, 800, 450),
            Step(2, "back", AndroidExplorerRecords.Returning, shown),
        ]), 8);
        Assert.Contains(findings, finding => finding is { Check: "K1", Kind: "drag-reaches-unscrollable", Step: 1 });
        Assert.Contains(findings, finding => finding is { Check: "K2", Kind: "drag-moved-nothing", Step: 1 });
    }

    [Fact]
    public void ADragOnAListThatMovedItIsNotFound()
    {
        List<AndroidTreeNode> list =
        [
            Node(0, null, 0, 0, 1000, 2000),
            Node(1, 0, 0, 0, 1000, 2000, scrollable: true),
            Node(2, 1, 0, 400, 1000, 500, clickable: true, text: "Row 1"),
        ];
        var after = list.Select(node => node.Index == 2 ? node with { Bounds = new(0, 200, 1000, 300) } : node).ToList();
        var findings = CorpusChecks.Check(Recording(
        [
            Step(1, "drag", AndroidExplorerRecords.MappingScreen, Snapshot(list), 500, 450),
            Step(2, "back", AndroidExplorerRecords.Returning, Snapshot(after, 2)),
        ]), 8);
        Assert.DoesNotContain(findings, finding => finding.Check is "K1" or "K2");
    }

    [Fact]
    public void TestInputWhileReturningOrOutsideAnInvestigationAndInputWithNoActivityAreFound()
    {
        var findings = CorpusChecks.Check(Recording(
        [
            Step(1, "tap", AndroidExplorerRecords.TestingByDirectTouch, null, evidence: true),
            Step(2, "back", AndroidExplorerRecords.TestingByDirectTouch, null, evidence: true, returning: true),
            Step(3, "tap", AndroidExplorerRecords.TestingByDirectTouch, null, evidence: true, inInvestigation: false),
            Step(4, "back", AndroidExplorerRecords.ActivityNotKnown, null),
            Step(5, "back", AndroidExplorerRecords.Returning, null, returning: true),
        ]), 8);
        Assert.Equal([2], findings.Where(finding => finding.Kind == "evidence-while-returning").Select(finding => finding.Step));
        Assert.Equal([3], findings.Where(finding => finding.Kind == "evidence-outside-investigation").Select(finding => finding.Step));
        Assert.Equal([4], findings.Where(finding => finding.Kind == "activity-not-known").Select(finding => finding.Step));
    }

    [Fact]
    public void APutBackThatCameCloseAndWentOnToEndFurtherIsFound()
    {
        List<AndroidTreeNode> Shifted(int by) =>
        [
            Node(0, null, 0, 0, 1000, 2000),
            Node(1, 0, 0, 0, 1000, 2000, scrollable: true),
            Node(2, 1, 0, 400 + by, 1000, 500 + by, text: "Row 1"),
            Node(3, 1, 0, 500 + by, 1000, 600 + by, text: "Row 2"),
        ];
        var start = Snapshot(Shifted(0));
        var findings = CorpusChecks.Check(Recording(
        [
            Step(1, "accessibility-action", AndroidExplorerRecords.PuttingContentBack, Snapshot(Shifted(300))),
            Step(2, "drag", AndroidExplorerRecords.PuttingContentBack, Snapshot(Shifted(4)), 500, 1500),
            Step(3, "accessibility-action", AndroidExplorerRecords.PuttingContentBack, Snapshot(Shifted(220))),
            Step(4, "back", AndroidExplorerRecords.Returning, Snapshot(Shifted(220))),
        ], start), 8);
        Assert.Contains(findings, finding => finding is { Check: "K8", Kind: "went-on-after-close-enough", Step: 1 });
        Assert.Contains(findings, finding => finding is { Check: "K8", Kind: "ended-further-than-closest", Step: 1 });
    }

    [Fact]
    public void APutBackThatStartsWithinTheAllowanceAndGoesOnIsFound()
    {
        List<AndroidTreeNode> Shifted(int by) =>
        [
            Node(0, null, 0, 0, 1000, 2000),
            Node(1, 0, 0, 0, 1000, 2000, scrollable: true),
            Node(2, 1, 0, 400 + by, 1000, 500 + by, text: "Row 1"),
        ];
        var findings = CorpusChecks.Check(Recording(
        [
            Step(1, "drag", AndroidExplorerRecords.PuttingContentBack, Snapshot(Shifted(4)), 500, 1500),
            Step(2, "back", AndroidExplorerRecords.Returning, Snapshot(Shifted(4))),
        ], Snapshot(Shifted(0))), 8);
        var found = Assert.Single(findings, finding => finding.Kind == "went-on-after-close-enough");
        Assert.StartsWith("Within the allowance before the run's first step, then 1 more.", found.Detail);
    }

    [Fact]
    public void APutBackThatEndsBackIsNotFound()
    {
        List<AndroidTreeNode> Shifted(int by) =>
        [
            Node(0, null, 0, 0, 1000, 2000),
            Node(1, 0, 0, 0, 1000, 2000, scrollable: true),
            Node(2, 1, 0, 400 + by, 1000, 500 + by, text: "Row 1"),
        ];
        var findings = CorpusChecks.Check(Recording(
        [
            Step(1, "drag", AndroidExplorerRecords.PuttingContentBack, Snapshot(Shifted(300)), 500, 1500),
            Step(2, "back", AndroidExplorerRecords.Returning, Snapshot(Shifted(0))),
        ], Snapshot(Shifted(0))), 8);
        Assert.DoesNotContain(findings, finding => finding.Kind is "went-on-after-close-enough" or "ended-further-than-closest");
    }
}
