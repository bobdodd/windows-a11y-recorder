using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Conflict 1 of docs/architecture/android-exploration-rules.md: one rule for which node is the control. A node that does
// not respond to a touch belongs to the control that holds it, so a click Android reports on that control is the matched
// node's own click, and a click on any other control is still elsewhere.
public sealed partial class AndroidInteractionExplorationTests
{
    [Theory]
    [InlineData("holding row", AndroidTouchOutcome.Click, "the control that holds the matched node")]
    [InlineData("container", AndroidTouchOutcome.ClickElsewhere, "click on another starting node")]
    public async Task AClickOnTheRowThatHoldsTheMatchedTextIsTheMatchedControlsClick(string source, AndroidTouchOutcome outcome,
        string expected)
    {
        // The proposal matched the words inside a row, which do not respond to a touch, and Android gives the tap to the
        // row, which reports the click. A click from the container round every row is on another control.
        var rig = new Rig();
        var root = Node(0, Viewport);
        var row = Node(1, new(10, 100, 290, 160)) with { Parent = 0, ClassName = "android.view.ViewGroup", Clickable = true, Focusable = true };
        var words = Node(2, new(20, 110, 200, 150)) with { Parent = 1, Text = "Fixture row" };
        var below = Node(3, new(10, 170, 290, 230)) with { Parent = 0, ClassName = "android.view.ViewGroup", Clickable = true, Focusable = true };
        var belowWords = Node(4, new(20, 180, 200, 220)) with { Parent = 3, Text = "Fixture other row" };
        rig.Publish(2, nodes: [root with { Clickable = true }, row, words, below, belowWords]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(words.Text, words.Bounds)], new("Fixture tree", [Match(words)]));
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event("TYPE_VIEW_CLICKED", source == "holding row" ? row : root with { Clickable = true }, Started);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => new ModeRig(), _ => Task.CompletedTask, (_, _, _) => throw new InvalidOperationException("No starting TalkBack focus"));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        var finding = Assert.Single(report.Findings);
        var touch = Assert.Single(finding.DirectTouch);
        Assert.Contains(expected, touch, StringComparison.Ordinal);
        Assert.Equal(outcome, finding.TouchOutcome);
    }
}
