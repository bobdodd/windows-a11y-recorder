using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Where the Tab pass starts in a list. A list chooses the item the first key goes to from its own state, as Android's
/// ListView does from an item remembered from earlier use, so Tab 1 can land partway into the list; the report says where
/// it started, what had input focus before the key, and which items shown before the start the keys did not reach.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Theory]
    [InlineData("remembered")]
    [InlineData("first")]
    [InlineData("came-round")]
    [InlineData("unverified-first")]
    [InlineData("focus-row")]
    [InlineData("outside")]
    public async Task TheReportSaysWhereTabStartedWhenTab1WentPartwayIntoAList(string kind)
    {
        var rig = new Rig();
        var focusRows = kind == "focus-row";
        var root = Node(0, Viewport);
        var list = Node(1, new(20, 80, 280, 260)) with
        {
            Parent = 0, ClassName = focusRows ? "androidx.recyclerview.widget.RecyclerView" : "android.widget.ListView",
            Focusable = !focusRows, Scrollable = focusRows, Focused = kind == "remembered"
        };
        AndroidTreeNode Item(int index) => Node(index + 2, new(20, 100 + index * 50, 280, 150 + index * 50)) with
        {
            Parent = 1, ClassName = "android.widget.TextView", Text = $"Fixture item {index + 1}", Clickable = true,
            Focusable = focusRows
        };
        AndroidTreeNode[] items = [Item(0), Item(1), Item(2)];
        // A button outside the list, which a first key may reach instead.
        var button = Node(5, new(20, 300, 280, 350)) with
            { Parent = 0, ClassName = "android.widget.Button", Text = "Fixture button", Clickable = true, Focusable = true };
        // In the list that takes input focus on its rows, a heading row that cannot take it is not an item Tab could stop on.
        AndroidTreeNode[] heading = focusRows ?
            [Node(6, new(20, 80, 280, 100)) with { Parent = 1, ClassName = "android.widget.TextView", Text = "Fixture heading" }] : [];
        rig.Publish(2, nodes: [root, list, .. heading, .. items, button]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        AndroidTreeNode[] targets = [.. items, button];
        var plan = AndroidProposalInputPlan.Build(start, targets.Select(item => Proposal(item.Text, item.Bounds)).ToArray(),
            new("Fixture tree", targets.Select(Match).ToArray()));
        // The item each key selects or focuses, by its place in the list, or -1 for the button; null for none.
        int?[] order = kind switch
        {
            "remembered" => [2],
            "first" => [0, 1, 2],
            "came-round" => [1, 2, 0],
            "unverified-first" => [null, 1, 2],
            "focus-row" => [1, 2],
            _ => [-1, 0, 1, 2],
        };
        var tabs = 0;
        var tree = 2;
        var now = Started;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                tabs++;
                if (tabs > order.Length || order[tabs - 1] is not { } place)
                {
                    return;
                }
                if (place < 0 || focusRows)
                {
                    // Input focus moves to the button, or to a list row that takes input focus itself.
                    var target = place < 0 ? button : items[place];
                    rig.Event(AndroidInteractionExploration.InputFocus, target, now);
                    rig.Publish(++tree, nodes: [root, list with { Focused = false }, .. heading,
                        .. items.Select(item => item with { Focused = item.Index == target.Index }),
                        button with { Focused = button.Index == target.Index }], at: now + 70_000_000);
                    return;
                }
                // The list keeps input focus and moves its selection.
                rig.Publish(++tree, nodes: [root, list with { Focused = true }, .. heading,
                    .. items.Select((item, index) => item with { Selected = index == place }), button], at: now + 100_000_000);
                if (tabs == 1 && kind != "remembered")
                {
                    rig.Event(AndroidInteractionExploration.InputFocus, list, now - 30_000_000);
                }
                rig.Event("TYPE_VIEW_SELECTED", items[place], now);
                rig.Event("TYPE_VIEW_SELECTED", list, now);
            }
        };
        service.ConfigureInvestigation((_, _, input, _) =>
        {
            now += 2_000_000_000;
            return Task.FromResult(new CompanionNavigationReply(1, input == AndroidInvestigationInput.Tab ? "ready" : "dispatched", now));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) =>
            {
                now += 2_000_000_000;
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", now));
            });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        switch (kind)
        {
            case "remembered":
                Assert.Contains("Tab 1 started partway into a list (ListView, node 1): it selected Fixture item 3 (TextView), " +
                    "with 2 of the list's items that Android reported shown on screen before it, Fixture item 1 (TextView) first " +
                    "(observation from event ", report.Tab);
                Assert.Contains(" The list already had input focus before Tab 1 (observation from tree 2), so the keys did not give it focus.",
                    report.Tab);
                Assert.Contains("(inference from Android's list code).", report.Tab);
                Assert.EndsWith(" None of them was reached by these Tab keys: Fixture item 1 (TextView), Fixture item 2 (TextView) " +
                    "(observation from the stops).", report.Tab);
                Assert.Equal(AndroidReachOutcome.Reached, report.Findings[2].TabOutcome);
                Assert.NotEqual(AndroidReachOutcome.Reached, report.Findings[0].TabOutcome);
                break;
            case "came-round":
                Assert.Contains("Tab 1 started partway into a list (ListView, node 1): it selected Fixture item 2 (TextView), " +
                    "with 1 of the list's items that Android reported shown on screen before it, Fixture item 1 (TextView) first", report.Tab);
                Assert.Contains(" Nothing in the app had input focus before Tab 1 (observation from tree 2).", report.Tab);
                Assert.EndsWith(" A later Tab key reached it (observation from the stops).", report.Tab);
                break;
            case "focus-row":
                Assert.Contains("Tab 1 started partway into a list (RecyclerView, node 1): it moved input focus to Fixture item 2 " +
                    "(TextView), with 1 of the list's items that Android reported shown on screen before it, Fixture item 1 (TextView) first",
                    report.Tab);
                Assert.EndsWith(" It was not reached by these Tab keys (observation from the stops).", report.Tab);
                break;
            default:
                // Tab 1 at the list's first item, a first key with no verified stop, whose start is not known, and a first
                // stop outside any list are not a start partway into a list.
                Assert.DoesNotContain("started partway into a list", report.Tab);
                int[] reached = kind switch { "first" => [0, 1, 2], "unverified-first" => [1, 2], _ => [0, 1, 2, 3] };
                Assert.All(reached, at => Assert.Equal(AndroidReachOutcome.Reached, report.Findings[at].TabOutcome));
                break;
        }
    }
}
