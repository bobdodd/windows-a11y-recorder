using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Checks behind a slide show's control taps and its child slides: a click Android reports on another control is not
/// taken as the tap meant for the show's control, and a child slide's inherited watch keeps only the areas outside the
/// held slide area.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    private static AndroidAccessibilityEvent Click(AndroidAccessibilityNode source, long index = 9) => new()
    {
        Index = index, EventType = 1, EventTypeName = "TYPE_VIEW_CLICKED", EventTimeMilliseconds = 1, ReceivedPhoneNanoseconds = 1,
        HandledPhoneNanoseconds = 1, WindowId = App.Id, Source = source
    };

    [Fact]
    public void AClickOnAnotherControlIsNotTheShowControlsTapButAPauseControlWhoseWordsChangedIs()
    {
        var pause = new AndroidNavigationControl("Pause slides", new(100, 400, 200, 440)) { Text = "Pause slides" };
        // The node index the control was found at points at a different control in a later tree, so the tap went there.
        var next = Click(Node(4, new(210, 400, 290, 440)) with { Text = "Next slide" });
        Assert.False(AndroidInteractionExploration.IsControl(next, pause, App.Bounds));
        Assert.Equal("The tap meant for \"Pause slides\" was sent, but Android reported a click on \"Next slide\" (event 9), not on " +
            "that control, so it was not taken as a tap on it (observation from Android's click event).",
            AndroidInteractionExploration.OtherClickNote(pause, next));
        // A toggle's click carries its new words; the control's box still identifies it.
        Assert.True(AndroidInteractionExploration.IsControl(Click(Node(2, pause.Box) with { Text = "Play slides" }), pause, App.Bounds));
        // Its words identify it when its box moved, in any case.
        Assert.True(AndroidInteractionExploration.IsControl(Click(Node(2, new(100, 300, 200, 340)) with { Text = "PAUSE SLIDES" }),
            pause, App.Bounds));
        Assert.False(AndroidInteractionExploration.IsControl(Click(Node(2, new(100, 300, 200, 340)) with { Text = "Play slides" }),
            pause, App.Bounds));
    }

    [Fact]
    public void AToggleWhoseTappedBoxIsInsideItsBoundsIsTheShowControlAfterItsWordsChanged()
    {
        // The stored box is the model's box trimmed to the control, so it lies inside the control's bounds without
        // equalling them; the click carries the toggle's words after the tap.
        var pause = new AndroidNavigationControl("PAUSE SLIDES", new(383, 1094, 697, 1183))
        {
            ClassName = "android.widget.Button", Text = "PAUSE SLIDES"
        };
        var window = new AndroidNodeBounds(0, 0, 1080, 2404);
        Assert.True(AndroidInteractionExploration.IsControl(Click(Node(2, new(373, 1082, 707, 1199)) with
        {
            ClassName = "android.widget.Button", Text = "PLAY SLIDES"
        }), pause, window));
        // A container of another class round the same place is not the control.
        Assert.False(AndroidInteractionExploration.IsControl(Click(Node(1, new(39, 1082, 1041, 1199)) with
        {
            ClassName = "android.widget.LinearLayout"
        }), pause, window));
        // A control of the same class beside it does not hold the box.
        Assert.False(AndroidInteractionExploration.IsControl(Click(Node(3, new(707, 1082, 1041, 1199)) with
        {
            ClassName = "android.widget.Button", Text = "NEXT SLIDE"
        }), pause, window));
    }

    [Fact]
    public void AnAreaIsHeldByTheSlideRegionOnlyWhenAtLeastHalfOfItIsInside()
    {
        var region = new AndroidNodeBounds(15, 260, 285, 390);
        Assert.True(AndroidInteractionExploration.HeldInside(new(15, 260, 285, 390), region));
        Assert.True(AndroidInteractionExploration.HeldInside(new(15, 300, 285, 420), region));
        Assert.False(AndroidInteractionExploration.HeldInside(new(15, 350, 285, 480), region));
        Assert.False(AndroidInteractionExploration.HeldInside(new(15, 400, 285, 440), region));
        Assert.False(AndroidInteractionExploration.HeldInside(new(15, 300, 15, 340), region));
    }

    [Fact]
    public void AnAppMessageOutcomeIsNamedAndNotCountedAsAClick()
    {
        Assert.Equal("App message only", AndroidInvestigationSummary.Word(AndroidTouchOutcome.AppMessage));
    }

    [Fact]
    public async Task ATapFollowedOnlyByTheAppsToastIsAnAppMessageForReviewNotNoResponse()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var drawn = Node(1, new(15, 35, 285, 75)) with { Text = "Fixture picture" };
        rig.Publish(2, nodes: [root, drawn]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        // A control drawn in a picture, with no Android node of its own: the tap is answered by a toast and no click.
        var plan = AndroidProposalInputPlan.Build(start, [Proposal("Fixture join", new(100, 200, 200, 240))],
            new("Fixture tree", [NoMatch]));
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event(AndroidTalkBackSignals.Notification, null, Started + 10_000_000, className: "android.widget.Toast",
                    text: ["Fixture joined"]);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var finding = Assert.Single(report.Findings);
        Assert.Equal(AndroidTouchOutcome.AppMessage, finding.TouchOutcome);
        Assert.Contains(finding.DirectTouch, line => line.Contains("A toast from the app followed the tap: \"Fixture joined\"",
            StringComparison.Ordinal));
    }

    // Fix after run 111207: toasts that Android held back behind an earlier one were tied to later taps.
    [Fact]
    public async Task AToastShownJustAfterAnotherFromTheAppIsReportedButNotTiedToTheTap()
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
                // A toast from earlier input was shown 1 s before the tap; the next one Android had held back follows it.
                rig.Event(AndroidTalkBackSignals.Notification, null, Started - 1_000_000_000, className: "android.widget.Toast",
                    text: ["Fixture left"]);
                rig.Event(AndroidTalkBackSignals.Notification, null, Started + 10_000_000, className: "android.widget.Toast",
                    text: ["Fixture joined"]);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var finding = Assert.Single(report.Findings);
        Assert.Equal(AndroidTouchOutcome.NoResponse, finding.TouchOutcome);
        Assert.DoesNotContain(finding.DirectTouch, line => line.Contains("A toast from the app followed the tap", StringComparison.Ordinal));
        Assert.Contains(finding.DirectTouch, line => line.Contains("A toast from the app was shown after the tap: \"Fixture joined\"",
            StringComparison.Ordinal) && line.Contains("The app had shown another toast 1.0 s before it", StringComparison.Ordinal) &&
            line.Contains("It is not tied to this tap (inference from the times).", StringComparison.Ordinal));
    }
    // Fix after run 182222: taps sent while the app's last toast was still showing had their own toasts held back by
    // Android, so those toasts could not be tied to them.
    [Fact]
    public async Task EachDirectTapWaitsForTheAppsLastToastToGoSoItsOwnToastIsTiedToIt()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var drawn = Node(1, new(15, 35, 285, 75)) with { Text = "Fixture picture" };
        rig.Publish(2, nodes: [root, drawn]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        // Three controls drawn in a picture, each answered by a toast and no click.
        var plan = AndroidProposalInputPlan.Build(start,
            [Proposal("Fixture join", new(20, 200, 90, 240)), Proposal("Fixture leave", new(110, 200, 180, 240)),
                Proposal("Fixture stay", new(200, 200, 270, 240))],
            new("Fixture tree", [NoMatch, NoMatch, NoMatch]));
        var modes = new ModeRig();
        // Phone time: each tap takes 1.2 s, and the recorder's waits move it on. Android shows the app's toasts one at a
        // time, 2.6 s apart, holding each until the one before has gone.
        long now = Started;
        long? shown = null;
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
                var toast = Math.Max(at + 10_000_000, (shown ?? long.MinValue / 2) + 2_600_000_000);
                shown = toast;
                rig.Event(AndroidTalkBackSignals.Notification, null, toast, className: "android.widget.Toast",
                    text: [$"Toast at {point.X}"]);
                now += 1_200_000_000;
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", at));
        }, () => modes, _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Equal(3, report.Findings.Count);
        Assert.All(report.Findings, finding =>
        {
            Assert.Equal(AndroidTouchOutcome.AppMessage, finding.TouchOutcome);
            Assert.Contains(finding.DirectTouch, line => line.Contains("A toast from the app followed the tap", StringComparison.Ordinal));
        });
        Assert.Equal(2, waits.Count);
        Assert.Contains("Before 2 taps the recorder waited, with no input, for the app's last toast to have time to go",
            report.DirectTouch, StringComparison.Ordinal);
    }

    // An app that shows toasts with no input shows more toasts than taps; waiting cannot tell them apart, so it stops.
    [Fact]
    public async Task TheRecorderStopsWaitingForToastsWhenTheAppShowsMoreToastsThanTaps()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var drawn = Node(1, new(15, 35, 285, 75)) with { Text = "Fixture picture" };
        rig.Publish(2, nodes: [root, drawn]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start,
            [Proposal("Fixture join", new(20, 200, 90, 240)), Proposal("Fixture leave", new(110, 200, 180, 240)),
                Proposal("Fixture stay", new(200, 200, 270, 240))],
            new("Fixture tree", [NoMatch, NoMatch, NoMatch]));
        var modes = new ModeRig();
        long now = Started;
        var waits = 0;
        service.ConfigureToastWait((wait, _) =>
        {
            // The app shows a toast of its own during every wait.
            waits++;
            now += wait.Ticks * 100;
            rig.Event(AndroidTalkBackSignals.Notification, null, now, className: "android.widget.Toast", text: ["Fixture tip"]);
            return Task.CompletedTask;
        });
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            var at = now;
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event(AndroidTalkBackSignals.Notification, null, at + 10_000_000, className: "android.widget.Toast",
                    text: [$"Toast at {point.X}"]);
                now += 1_200_000_000;
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", at));
        }, () => modes, _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Equal(3, report.Findings.Count);
        Assert.True(waits <= 2, $"waits {waits}");
        Assert.Contains("The app showed more toasts than the taps sent, so it shows toasts without input", report.DirectTouch,
            StringComparison.Ordinal);
    }
}
