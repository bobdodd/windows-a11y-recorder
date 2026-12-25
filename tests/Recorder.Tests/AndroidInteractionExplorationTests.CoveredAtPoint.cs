using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// A tap reaches the item drawn on top at its point and the items that hold it, not a control the tree shows drawn under
// another item. The checks made at a tap's point (a risky word, a disabled control, whether Android declared a touch there)
// were made over every control Android lists at the point, so a control a panel covers decided for the control on the panel.
// Found by the fixture copy: the drawer's Account row lay over home's Add favourite place row, which the drawer covers, and
// Account was held back for the word "favourite".
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>
    /// A panel in the same window, drawn after a control of the screen under it, holds a row with no words of its own and a
    /// text child. The row's point lies over the covered control. Covered: a risky word or a disabled state of the covered
    /// control does not stop the row's tap. Not covered: when the tree does not show the panel drawn after the control (the
    /// same drawing order, or no shared parent), the control may get the tap, so its word still stops it. The row's own
    /// words, and those of the control that holds the item on top, still stop it.
    /// </summary>
    [Theory]
    [InlineData("covered risky", true, null)]
    [InlineData("covered disabled", true, null)]
    [InlineData("same drawing order", false, "Android control at the point suggests a consequential action (the word \"save\")")]
    [InlineData("no shared parent", false, "Android control at the point suggests a consequential action (the word \"save\")")]
    [InlineData("holder's own word", false, "Android control at the point suggests a consequential action (the word \"Delete\")")]
    public async Task AControlDrawnUnderAPanelDoesNotDecideATapOnThePanel(string kind, bool tapped, string? reason)
    {
        var rig = new Rig();
        var shared = kind != "no shared parent";
        var below = Node(1, new(0, 300, 300, 360)) with
        {
            Parent = shared ? 0 : null, DrawingOrder = 1, Clickable = true, ViewId = "fixture:id/sheet_row",
            Text = kind == "covered disabled" ? "Fixture sheet row" : "Fixture save row", Enabled = kind != "covered disabled"
        };
        var panel = Node(2, new(0, 0, 200, 500)) with
        {
            Parent = shared ? 0 : null, DrawingOrder = kind == "same drawing order" ? 1 : 2, ClassName = "android.widget.LinearLayout"
        };
        var row = Node(3, new(0, 300, 200, 350)) with
        {
            Parent = 2, Clickable = true, ViewId = "fixture:id/drawer_row", ClassName = "android.widget.LinearLayout",
            Actions = kind == "holder's own word" ? [new(16, "Delete")] : []
        };
        var words = Node(4, row.Bounds) with { Parent = 3, Text = "Fixture menu row" };
        rig.Publish(2, nodes: [Node(0, Viewport), below, panel, row, words]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal("Fixture menu row", row.Bounds)], new("Fixture tree", [Match(row)]));
        var taps = 0;
        service.ConfigureInvestigation((_, _, input, _) =>
        {
            taps += input == AndroidInvestigationInput.Tap ? 1 : 0;
            return Task.FromResult(new CompanionNavigationReply(1, input == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => new ModeRig(), _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        var touch = string.Join(" | ", report.Findings[0].DirectTouch);
        Assert.True(taps == (tapped ? 1 : 0), touch);
        if (reason is not null)
        {
            Assert.Contains(reason, touch, StringComparison.Ordinal);
            Assert.Equal(AndroidTouchOutcome.Skipped, report.Findings[0].TouchOutcome);
        }
    }

    /// <summary>
    /// A tap on a panel's heading, which declares no touch, lies over a control of the screen under the panel that does. The
    /// tap reaches the heading's panel, not the covered control, so Android declared no touch at the tap; with the heading's
    /// panel sharing no parent with the control, the control may get the tap, so the touch is declared.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task WhetherATouchWasDeclaredAtATapIsTakenFromWhatTheTapReaches(bool shared, bool declared)
    {
        var rig = new Rig();
        var below = Node(1, new(0, 0, 300, 120)) with
        {
            Parent = shared ? 0 : null, DrawingOrder = 1, Clickable = true, ViewId = "fixture:id/top_bar", Text = "Fixture top bar"
        };
        var panel = Node(2, new(0, 0, 200, 500)) with { Parent = shared ? 0 : null, DrawingOrder = 2, ClassName = "android.widget.LinearLayout" };
        var heading = Node(3, new(10, 20, 190, 70)) with { Parent = 2, Text = "Fixture menu" };
        rig.Publish(2, nodes: [Node(0, Viewport), below, panel, heading]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal("Fixture menu", heading.Bounds)], new("Fixture tree", [NoMatch]));
        var taps = 0;
        service.ConfigureInvestigation((_, _, input, _) =>
        {
            taps += input == AndroidInvestigationInput.Tap ? 1 : 0;
            return Task.FromResult(new CompanionNavigationReply(1, input == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => new ModeRig(), _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.True(taps == 1, string.Join(" | ", report.Findings[0].DirectTouch));
        Assert.Equal(declared, report.Findings[0].TouchDeclaredAtTap);
    }

    /// <summary>
    /// In an investigation led by the tree's controls, a control the panel covers is a target of its own, and its box holds
    /// the point of the panel's row. Its risky word holds its own tap back, but not the row's, which the tree shows drawn
    /// over it.
    /// </summary>
    [Fact]
    public async Task ACoveredTargetsRiskyWordHoldsItsOwnTapButNotTheTapOfTheRowDrawnOverIt()
    {
        var rig = new Rig();
        var below = Node(1, new(0, 300, 300, 360)) with
        {
            Parent = 0, DrawingOrder = 1, Clickable = true, ViewId = "fixture:id/sheet_row", Text = "Fixture save row"
        };
        var panel = Node(2, new(0, 0, 200, 500)) with { Parent = 0, DrawingOrder = 2, ClassName = "android.widget.LinearLayout" };
        var row = Node(3, new(0, 300, 200, 350)) with
        {
            Parent = 2, Clickable = true, ViewId = "fixture:id/drawer_row", ClassName = "android.widget.LinearLayout"
        };
        var words = Node(4, row.Bounds) with { Parent = 3, Text = "Fixture menu row" };
        rig.Publish(2, nodes: [Node(0, Viewport), below, panel, row, words]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var taps = new List<AndroidInteractionPoint>();
        service.ConfigureInvestigation((_, point, input, _) =>
        {
            if (input == AndroidInvestigationInput.Tap)
            {
                taps.Add(point);
            }
            return Task.FromResult(new CompanionNavigationReply(1, input == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => new ModeRig(), _ => Task.CompletedTask);

        var report = await service.InvestigateAsync((_, _) => Task.FromResult(new AndroidInvestigationInventory(
            [new(new("Fixture save row", "Activate", [below.Bounds], true, 1), true, true),
                new(new("Fixture menu row", "Activate", [row.Bounds], true, 3), true, true)], "")),
            rig.Marker, null, TestContext.Current.CancellationToken);

        var status = string.Join(" | ", report.Findings.SelectMany(finding => finding.DirectTouch));
        var tap = Assert.Single(taps);
        Assert.True(tap.X < 200 && tap.Y is >= 300 and < 350, status);
        Assert.Equal(AndroidTouchOutcome.Skipped, report.Findings[0].TouchOutcome);
        Assert.Contains("the word \"save\"", string.Join(" ", report.Findings[0].DirectTouch), StringComparison.Ordinal);
        Assert.NotEqual(AndroidTouchOutcome.Skipped, report.Findings[1].TouchOutcome);
    }
}
