using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Toast checks after run 182222: Android's toast queue and times are applied only to events with the class name
/// Android's own toasts give, the toast time comes from the phone's Time to take action setting, and the project's
/// longest toast wait caps the wait before a direct tap.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    private const string MessageSetting = "secure/accessibility_non_interactive_ui_timeout_ms";

    [Theory]
    [InlineData(false, null, 4_000_000_000L, "was not read")]
    [InlineData(true, null, 4_000_000_000L, "is not set")]
    [InlineData(true, "0", 4_000_000_000L, "is 0, the default")]
    [InlineData(true, "2000", 4_000_000_000L, "is 2.0 s")]
    [InlineData(true, "10000", 10_500_000_000L, "is 10.0 s")]
    [InlineData(true, "120000", 120_500_000_000L, "is 120.0 s")]
    [InlineData(true, "soon", 4_000_000_000L, "not a time in milliseconds")]
    [InlineData(true, "-5", 4_000_000_000L, "not a time in milliseconds")]
    public void TheToastTimeIsTheLongerOfAndroidsToastTimeAndThePhonesSettingAndHalfASecond(bool read, string? value,
        long expected, string words)
    {
        var time = AndroidInteractionExploration.ToastTimeOf(read, value);
        Assert.Equal(expected, time.Nanoseconds);
        Assert.Contains(words, time.Basis, StringComparison.Ordinal);
        Assert.Contains(MessageSetting, time.Basis, StringComparison.Ordinal);
    }

    // Plan of two controls drawn in a picture, each answered by a message and no click; the rig's clock moves 1.2 s a tap.
    private static (Rig Rig, AndroidInteractionExploration Service, AndroidInteractionSnapshot Start, AndroidInvestigationInventory Plan)
        TwoDrawnControls()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var drawn = Node(1, new(15, 35, 285, 75)) with { Text = "Fixture picture" };
        rig.Publish(2, nodes: [root, drawn]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start,
            [Proposal("Fixture join", new(20, 200, 90, 240)), Proposal("Fixture leave", new(110, 200, 180, 240))],
            new("Fixture tree", [NoMatch, NoMatch]));
        return (rig, service, start, plan);
    }

    [Fact]
    public async Task AMessageOfAnotherClassIsReportedButNotWaitedForOrJudgedAgainstAnEarlierOne()
    {
        var (rig, service, start, plan) = TwoDrawnControls();
        var modes = new ModeRig();
        long now = Started;
        var waits = new List<TimeSpan>();
        service.ConfigureToastWait((wait, _) =>
        {
            waits.Add(wait);
            now += wait.Ticks * 100;
            return Task.CompletedTask;
        });
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            var at = now;
            if (kind == AndroidInvestigationInput.Tap)
            {
                // The app's own toast-like message, with a class name of its own, after each tap.
                rig.Event(AndroidTalkBackSignals.Notification, null, at + 10_000_000, className: "com.example.FixtureToast",
                    text: [$"Message at {point.X}"]);
                now += 1_200_000_000;
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", at));
        }, () => modes, _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Equal(2, report.Findings.Count);
        Assert.Empty(waits);
        Assert.All(report.Findings, finding =>
        {
            Assert.Equal(AndroidTouchOutcome.AppMessage, finding.TouchOutcome);
            Assert.Contains(finding.DirectTouch, line => line.Contains("A message from the app followed the tap", StringComparison.Ordinal) &&
                line.Contains("a notification event of class com.example.FixtureToast", StringComparison.Ordinal) &&
                line.Contains("Android's toast queue and times are not known to apply to it", StringComparison.Ordinal));
        });
        Assert.DoesNotContain("waited", report.DirectTouch, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AMessageOfAnotherClassJustAfterAnAndroidToastIsNotJudgedHeldBackByIt()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var drawn = Node(1, new(15, 35, 285, 75)) with { Text = "Fixture picture" };
        rig.Publish(2, nodes: [root, drawn]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal("Fixture join", new(100, 200, 200, 240))],
            new("Fixture tree", [NoMatch]));
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                // An Android toast 1 s before the tap, then the app's own message: Android's queue is not known to hold it.
                rig.Event(AndroidTalkBackSignals.Notification, null, Started - 1_000_000_000, className: AndroidQuietWatch.AndroidToastClass,
                    text: ["Fixture left"]);
                rig.Event(AndroidTalkBackSignals.Notification, null, Started + 10_000_000, className: "com.example.FixtureToast",
                    text: ["Fixture joined"]);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var finding = Assert.Single(report.Findings);
        Assert.Equal(AndroidTouchOutcome.AppMessage, finding.TouchOutcome);
        Assert.DoesNotContain(finding.DirectTouch, line => line.Contains("not tied to this tap", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheWaitBeforeATapLastsAsLongAsThePhonesSettingKeepsTheLastToast()
    {
        var (rig, service, start, plan) = TwoDrawnControls();
        var modes = new ModeRig();
        long now = Started;
        var waits = new List<TimeSpan>();
        service.ConfigureMessageTimeout(() => (true, "10000"));
        service.ConfigureToastWait((wait, _) =>
        {
            waits.Add(wait);
            now += wait.Ticks * 100;
            return Task.CompletedTask;
        });
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            var at = now;
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event(AndroidTalkBackSignals.Notification, null, at + 10_000_000, className: AndroidQuietWatch.AndroidToastClass,
                    text: [$"Toast at {point.X}"]);
                now += 1_200_000_000;
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", at));
        }, () => modes, _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.All(report.Findings, finding => Assert.Equal(AndroidTouchOutcome.AppMessage, finding.TouchOutcome));
        var wait = Assert.Single(waits);
        Assert.True(wait > TimeSpan.FromSeconds(9), $"wait {wait}");
        Assert.Contains("Before 1 tap the recorder waited", report.DirectTouch, StringComparison.Ordinal);
        Assert.Contains($"Android's toasts were taken to stay up to 10.5 s: the phone's Time to take action setting ({MessageSetting}) " +
            "is 10.0 s", report.DirectTouch, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AToastShownWithinThePhonesToastTimeOfAnotherIsNotTiedToTheTap()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var drawn = Node(1, new(15, 35, 285, 75)) with { Text = "Fixture picture" };
        rig.Publish(2, nodes: [root, drawn]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal("Fixture join", new(100, 200, 200, 240))],
            new("Fixture tree", [NoMatch]));
        var modes = new ModeRig();
        service.ConfigureMessageTimeout(() => (true, "10000"));
        var at = Started + 10_000_000_000;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                // A toast 6 s before the tap: past Android's 3.5 s, but within the 10 s the phone's setting keeps it.
                rig.Event(AndroidTalkBackSignals.Notification, null, at - 6_000_000_000, className: AndroidQuietWatch.AndroidToastClass,
                    text: ["Fixture left"]);
                rig.Event(AndroidTalkBackSignals.Notification, null, at + 10_000_000, className: AndroidQuietWatch.AndroidToastClass,
                    text: ["Fixture joined"]);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", at));
        }, () => modes, _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var finding = Assert.Single(report.Findings);
        Assert.Equal(AndroidTouchOutcome.NoResponse, finding.TouchOutcome);
        Assert.Contains(finding.DirectTouch, line => line.Contains("The app had shown another toast 6.0 s before it", StringComparison.Ordinal) &&
            line.Contains("less than the 10.5 s an Android toast can stay on this phone", StringComparison.Ordinal));
        Assert.Contains("Android's toasts were taken to stay up to 10.5 s", report.DirectTouch, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PastTheProjectsLongestToastWaitTheTapIsSentAndTheReportSaysSo()
    {
        var (rig, service, start, plan) = TwoDrawnControls();
        var modes = new ModeRig();
        long now = Started;
        long? shown = null;
        var waits = new List<TimeSpan>();
        service.ConfigureMessageTimeout(() => (true, "30000"));
        service.ConfigureToastWaitCap(_ => Task.FromResult<TimeSpan?>(TimeSpan.FromSeconds(5)));
        service.ConfigureToastWait((wait, _) =>
        {
            waits.Add(wait);
            now += wait.Ticks * 100;
            return Task.CompletedTask;
        });
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            var at = now;
            if (kind == AndroidInvestigationInput.Tap)
            {
                // Android holds each toast until the one before has had its 30 s.
                var toast = Math.Max(at + 10_000_000, (shown ?? long.MinValue / 2) + 30_000_000_000);
                shown = toast;
                rig.Event(AndroidTalkBackSignals.Notification, null, toast, className: AndroidQuietWatch.AndroidToastClass,
                    text: [$"Toast at {point.X}"]);
                now += 1_200_000_000;
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", at));
        }, () => modes, _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Equal(2, report.Findings.Count);
        Assert.Equal([TimeSpan.FromSeconds(5)], waits);
        Assert.DoesNotContain("the recorder waited, with no input", report.DirectTouch, StringComparison.Ordinal);
        Assert.Contains("Before 1 tap the app's last toast could stay longer than the project's longest toast wait, 5 s", report.DirectTouch,
            StringComparison.Ordinal);
        Assert.Contains("Android's toasts were taken to stay up to 30.5 s", report.DirectTouch, StringComparison.Ordinal);
    }
}
