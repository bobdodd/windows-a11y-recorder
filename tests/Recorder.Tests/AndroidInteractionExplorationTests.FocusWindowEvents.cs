using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Input moves focus, and Android reports it as a change to the windows: a window becoming active or focused, or
/// gaining or losing accessibility focus. None of these adds, removes, moves or retitles a window, so none stops the
/// investigation, on the app's window or any other. A change that does more than move focus still stops it.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    private const string WindowChangeStop = "Android reported a window change";

    [Theory]
    [InlineData(0x20, false, null)]
    [InlineData(0x40, false, null)]
    [InlineData(0x80, false, null)]
    [InlineData(0x20 | 0x40 | 0x80, false, null)]
    [InlineData(0x20 | 0x40, true, null)]
    [InlineData(0x80, true, null)]
    [InlineData(0x1, false, WindowChangeStop)]
    [InlineData(0x2 | 0x80, false, WindowChangeStop)]
    [InlineData(0x4 | 0x40, false, WindowChangeStop)]
    [InlineData(0x8 | 0x20, false, WindowChangeStop)]
    [InlineData(0x10 | 0x80, false, WindowChangeStop)]
    [InlineData(0x10 | 0x40, true, WindowChangeStop)]
    [InlineData(0, false, WindowChangeStop)]
    public async Task FocusMovingBetweenWindowsDuringATabPassDoesNotStopTheInvestigation(int changes, bool appWindow, string? reason)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var first = Node(1, new(15, 35, 103, 75)) with { Text = "First switch", Clickable = true };
        var second = Node(2, Canvas) with { Text = "Second switch", Clickable = true };
        rig.Publish(2, nodes: [root, first, second]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(first.Text, first.Bounds), Proposal(second.Text, second.Bounds)],
            new("Fixture tree", [NoMatch, NoMatch]));
        var tabs = 0;
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tab)
            {
                tabs++;
                // Focus leaving or reaching a window other than the app's, as the navigation bar's, or the app's own.
                rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, windowChanges: changes,
                    windowId: appWindow ? null : App.Id + 7, package: appWindow ? PackageName : "org.example.system");
                return Task.FromResult(new CompanionNavigationReply(1, "ready", Started));
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
        }, () => new ModeRig(), _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        if (reason is null)
        {
            Assert.Contains("Investigation finished", report.Status);
            Assert.Equal(2, tabs);
            Assert.Contains("2 Tab keys sent", report.Tab);
            Assert.NotEqual("Not run.", report.DirectTouch);
        }
        else
        {
            Assert.Contains(reason, report.Status);
            Assert.Equal(1, tabs);
            Assert.Equal("Not run.", report.DirectTouch);
        }
    }

    [Theory]
    [InlineData(0x40, null)]
    [InlineData(0x20 | 0x80, null)]
    [InlineData(0x1 | 0x40, "interrupted by a window that appeared")]
    public async Task FocusMovingBetweenWindowsDuringATouchPassDoesNotStopTheInvestigation(int changes, string? reason)
    {
        var rig = new Rig();
        var modes = new ModeRig();
        var dispatched = new List<AndroidInvestigationInput>();
        var service = rig.Service(() => throw new InvalidOperationException());
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            dispatched.Add(kind);
            if (kind == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, windowChanges: changes, windowId: App.Id + 7,
                    package: PackageName);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ?
                "direct-touch-unavailable" : "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask);

        var result = await service.InvestigateAsync((_, _) => Task.FromResult(new AndroidInvestigationInventory(
            [new(new("Canvas target", "Outline", [Canvas], null, null), true, true)], "")),
            rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.Equal("restored", modes.Changes[^1]);
        if (reason is null)
        {
            Assert.DoesNotContain(WindowChangeStop, result.Status);
            Assert.Contains(AndroidInvestigationInput.Tab, dispatched);
        }
        else
        {
            Assert.Contains(reason, result.Status);
            Assert.Equal([AndroidInvestigationInput.Explore], dispatched);
        }
    }
}
