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

    [Theory]
    [InlineData(0x2, 270, 0, 300, 24, null)]
    [InlineData(0x1, 270, 0, 300, 24, null)]
    [InlineData(0x2, 100, 200, 200, 260, WindowChangeStop)]
    [InlineData(0x2, 270, 0, 300, 30, WindowChangeStop)]
    public async Task ASystemWindowInsideTheStatusBarComingOrGoingDoesNotStopTheInvestigation(int changes, int left, int top, int right,
        int bottom, string? reason)
    {
        // Android adds or removes a small system window inside the status bar, as the chip saying a location is in use,
        // with no input; the event names no package. One over the app's content, or reaching past the bar, still stops it.
        var rig = new Rig();
        var first = Node(1, new(15, 35, 103, 75)) with { Text = "First switch", Clickable = true };
        var second = Node(2, Canvas) with { Text = "Second switch", Clickable = true };
        var app = App with { Focused = true, Items = [Node(0, Viewport), first, second] };
        var bar = new AndroidAccessibilityWindow { Id = 21, Type = 3, TypeName = "TYPE_SYSTEM", Layer = 1, Bounds = new(0, 0, 300, 24) };
        var chip = bar with { Id = 22, Layer = 2, Bounds = new(left, top, right, bottom) };
        var added = changes == 0x1;
        rig.PublishWindows(2, added ? [bar, app] : [chip, bar, app]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(first.Text, first.Bounds), Proposal(second.Text, second.Bounds)],
            new("Fixture tree", [NoMatch, NoMatch]));
        var tabs = 0;
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tab)
            {
                if (++tabs == 1)
                {
                    rig.PublishWindows(3, added ? [chip, bar, app] : [bar, app]);
                    rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, windowChanges: changes, windowId: chip.Id, package: null!);
                }
                return Task.FromResult(new CompanionNavigationReply(1, "ready", Started));
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
        }, () => new ModeRig(), _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        if (reason is null)
        {
            Assert.Contains("Investigation finished", report.Status);
            Assert.Equal(2, tabs);
        }
        else
        {
            Assert.Contains(reason, report.Status);
            Assert.Equal(1, tabs);
        }
    }

    [Theory]
    [InlineData("chip", true)]
    [InlineData("content event", false)]
    [InlineData("app window", false)]
    [InlineData("active", false)]
    [InlineData("focused", false)]
    [InlineData("application type", false)]
    [InlineData("inside itself", false)]
    [InlineData("inside an application window", false)]
    [InlineData("other display", false)]
    [InlineData("bar moved", false)]
    [InlineData("bar gone", false)]
    [InlineData("past the bar", false)]
    public void OnlyASystemWindowInsideABarThatStaysPutIsTakenAsABarWindow(string change, bool bar)
    {
        var rig = new Rig();
        var app = App with { Focused = true, Items = [Node(0, Viewport)] };
        var status = new AndroidAccessibilityWindow { Id = 21, Type = change == "inside an application window" ? 1 : 3,
            TypeName = "TYPE_SYSTEM", Layer = 1, Bounds = new(0, 0, 300, 24) };
        var chip = status with
        {
            Id = 22, Type = change == "application type" ? 1 : 3, Layer = 2, Active = change == "active", Focused = change == "focused",
            DisplayId = change == "other display" ? 1 : 0, Bounds = change == "past the bar" ? new(270, 0, 300, 30) : new(270, 0, 300, 24)
        };
        rig.PublishWindows(2, change == "inside itself" ? [chip, app] : [chip, status, app]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        // Inside itself: the chip is listed alone both times, and no other window holds it.
        rig.PublishWindows(3, change == "bar gone" ? [app] : change == "bar moved" ? [status with { Bounds = new(0, 0, 300, 40) }, app] :
            change == "inside itself" ? [chip, app] : [status, app]);
        var current = service.Capture()!;
        var entry = new AndroidAccessibilityEvent
        {
            Index = 1, EventType = change == "content event" ? 2048 : 4194304,
            EventTypeName = change == "content event" ? "TYPE_WINDOW_CONTENT_CHANGED" : AndroidAccessibilityRecords.WindowsChangedName,
            EventTimeMilliseconds = 1, ReceivedPhoneNanoseconds = 1, HandledPhoneNanoseconds = 1,
            WindowId = change == "app window" ? app.Id : chip.Id, WindowChanges = 0x2
        };
        Assert.Equal(bar, AndroidInteractionExploration.BarWindow(entry, start, current));
    }
}
