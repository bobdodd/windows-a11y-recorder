using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3a, slice 1 of docs/architecture/android-screen-understanding-plan.md: mapping stops on a touch and hold and
// lists the input that caused it, times and places its drags for the phone's touch rules, learns a control that holds a
// value from a scroll step that changed it and puts the value back, and closes a window a setup input opened.
public sealed partial class AndroidInteractionExplorationTests
{
    private static readonly AndroidNodeBounds Choices = new(150, 100, 300, 300);

    [Fact]
    public async Task MappingStopsWhenAndroidReportsATouchAndHoldAndListsTheInputThatCausedIt()
    {
        var list = new ScrollingList(items: 30)
        {
            Before = (list, count) =>
            {
                if (count == 3)
                {
                    list.Rig.Event("TYPE_VIEW_LONG_CLICKED", Node(1, ListBox) with { ClassName = "android.widget.Spinner" },
                        className: "android.widget.Spinner", text: ["First"]);
                }
            }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LongPressed, map.End);
        Assert.Equal((1, 3), (list.Actions, list.Drags.Count));
        // Every input sent is listed, the last with what stopped mapping before it was judged.
        Assert.Equal(list.Actions + list.Drags.Count, map.Steps.Count);
        Assert.Equal(AndroidScrollOutcome.Stopped, map.Steps[^1].Outcome);
        Assert.Contains("TYPE_VIEW_LONG_CLICKED", map.Steps[^1].Stop);
        Assert.Contains("the Spinner \"First\"", map.Summary);
        Assert.Contains("touch and hold", map.Summary);
    }

    [Fact]
    public async Task ATouchAndHoldReportedByAnotherAppDoesNotStopMapping()
    {
        var list = new ScrollingList(items: 30)
        {
            // Android's scroll events, so the other app's event is not taken for a change of layout.
            ScrollEvents = true,
            Before = (list, count) =>
            {
                if (count == 3)
                {
                    list.Rig.Event("TYPE_VIEW_LONG_CLICKED", Node(0, new(0, 0, 10, 10)) with { PackageName = "org.example.other", WindowId = 40 },
                        windowId: 40, package: "org.example.other");
                }
            }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
    }

    [Fact]
    public async Task TheInputAfterWhichAnotherWindowCameToTheFrontIsListed()
    {
        var list = new ScrollingList(items: 30) { Before = (list, count) => { if (count == 3) list.OpenPopup(Choices); } };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LeftScreen, map.End);
        Assert.Equal(list.Actions + list.Drags.Count, map.Steps.Count);
        Assert.NotNull(map.Steps[^1].Stop);
        Assert.Contains("Mapping stopped before what the step did could be judged", Assert.Single(map.Lines(), line =>
            line.StartsWith($"Step {map.Steps.Count}", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task SetupDragsAreTimedAndPlacedForThePhonesTouchRules()
    {
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        var timing = AndroidTouchTiming.Parse("@press\n500\n@density\nPhysical density: 160\n");
        service.ConfigureTouch(_ => Task.FromResult(timing));

        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.NotEmpty(list.Drags);
        Assert.All(list.Drags.Zip(list.Durations), drag =>
        {
            var ((from, to), length) = drag;
            var travel = Math.Abs(to.Y - from.Y);
            Assert.True(travel >= timing.Shortest, $"{travel} pixels");
            Assert.True(length.TotalMilliseconds <= travel * 500.0 / (4 * timing.Slop), $"{length.TotalMilliseconds} ms for {travel} pixels");
            Assert.All(new[] { from, to }, point =>
            {
                Assert.InRange(point.X, timing.Side, 300 - timing.Side);
                Assert.InRange(point.Y, timing.End, 500 - timing.End);
            });
        });
        Assert.Contains("touch slop of 8 pixels", map.Summary);
        Assert.Contains("500 ms (the phone's touch and hold delay setting)", map.Summary);
    }

    [Fact]
    public async Task WithoutTheTouchRulesReadNoTimingIsReported()
    {
        var (map, _) = await new ScrollingList(items: 30).MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.DoesNotContain("touch slop", map.Summary);
    }

    [Fact]
    public async Task AScrollStepThatChangesAControlsValueIsUndoneAndTheControlIsLeftOutFromThen()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { HoldsValue = true, Draggable = false };
        var service = list.Build();

        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ValueControl, map.End);
        Assert.Equal(5, list.Value);
        Assert.Contains("its state description went from", map.Summary);
        Assert.Contains("the value was back as it was", map.Summary);
        Assert.Contains(map.Steps, step => step.Method.Contains("to put back the value", StringComparison.Ordinal));
        var actions = list.Actions;
        var (again, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.NotNull(again);
        Assert.Equal(AndroidMapEnd.NoContainer, again.End);
        Assert.Contains("a scroll step changed its value while nothing moved", again.Summary);
        Assert.Equal(actions, list.Actions);
    }

    [Fact]
    public async Task AScrollStepThatMovesTheListIsNotTakenForAValueChange()
    {
        // The list's own state description changes as it moves, as a pager's "page 2 of 5" does: it scrolled.
        var list = new ScrollingList(items: 30) { Before = (list, _) => list.Value++ };
        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.NotEqual(AndroidMapEnd.ValueControl, map.End);
    }

    [Fact]
    public async Task AppExplorationMapsTheScreenAgainWithoutAControlLearntToHoldAValue()
    {
        var list = new ScrollingList(items: 30) { HoldsValue = true, Draggable = false };
        var service = list.Build();
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started)),
            () => modes, _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (_, _) => Task.FromResult(new AndroidScreenDiscovery([], null, null)),
            (_, _, _) => Task.FromResult<AndroidProposalTreeReport?>(null), (_, _) => Task.FromResult(false), list.Rig.Marker, null,
            TestContext.Current.CancellationToken));

        var map = Assert.Single(report.Screens).Map;
        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.NoContainer, map.End);
        Assert.Equal(AndroidMapEnd.ValueControl, Assert.Single(map.Earlier).End);
        Assert.StartsWith("Mapping was run again after a scroll step showed a control that holds a value", map.Summary);
        Assert.Equal(5, list.Value);
    }

    [Fact]
    public async Task OnHomeAWindowMappingOpenedIsClosedByATapOutsideItClearOfEveryControl()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30)
        {
            Before = (list, count) =>
            {
                if (count == 3)
                {
                    list.Rig.Event("TYPE_VIEW_LONG_CLICKED", Node(1, ListBox) with { ClassName = "android.widget.Spinner" });
                    list.OpenPopup(Choices);
                }
            }
        };
        var service = list.Build();
        var modes = new ModeRig();
        var taps = new List<AndroidInteractionPoint>();
        service.ConfigureInvestigation((_, point, kind, _) =>
            {
                if (kind == AndroidInvestigationInput.Tap && list.Popup is { } popup)
                {
                    taps.Add(point);
                    if (point.X < popup.Left || point.X >= popup.Right || point.Y < popup.Top || point.Y >= popup.Bottom)
                    {
                        list.ClosePopup();
                    }
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, () => modes, _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        var asked = new List<string>();

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (_, _) => Task.FromResult(new AndroidScreenDiscovery([], null, null)),
            (_, _, _) => Task.FromResult<AndroidProposalTreeReport?>(null), (message, _) =>
            {
                asked.Add(message);
                return Task.FromResult(false);
            }, list.Rig.Marker, null, token));

        var map = Assert.Single(report.Screens).Map;
        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LongPressed, map.End);
        var tap = Assert.Single(taps);
        // The tap is clear of the list's items and the button, as read before mapping, and Back was not sent on home.
        Assert.True(tap.Y < ListBox.Top || tap.Y >= ListBox.Bottom, $"tap at {tap.Y}");
        Assert.Equal(0, modes.Backs);
        Assert.Contains("off", modes.Changes);
        Assert.Null(list.Popup);
        Assert.True(map.Undo?.Contains("A tap outside it at (", StringComparison.Ordinal), map.Undo);
        Assert.Contains("at (150, 100) to (300, 300)", map.Undo);
        Assert.Contains("\"Choices\"", map.Undo);
        Assert.Contains("every control's value as before mapping", map.Summary);
        Assert.DoesNotContain(asked, message => message.Contains("could not close it", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("closes", true)]
    [InlineData("stays", false)]
    [InlineData("value", false)]
    [InlineData("elsewhere", false)]
    public async Task OffHomeAWindowMappingOpenedIsClosedByBackAndTheControlsChecked(string back, bool undone)
    {
        var token = TestContext.Current.CancellationToken;
        // Where Back goes on to another screen, the list holds no value, so only finding the screen again can tell.
        var list = new ScrollingList(items: 30) { HoldsValue = back != "elsewhere" };
        // Another screen of the app, home, read first.
        list.Rig.Publish(2, nodes: [Node(0, Viewport) with { Text = "Elsewhere" }]);
        var home = list.Rig.Service(() => throw new InvalidOperationException("No tap is sent.")).Capture()!;
        var service = list.Build();
        var before = service.Capture()!;
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Elsewhere");
        var screen = graph.Arrive(AndroidInteractionExploration.Sign(before, PackageName), "The list").Screen;
        Assert.NotSame(graph.Home, screen);
        var modes = new ModeRig
        {
            OnBack = () =>
            {
                if (back == "value")
                {
                    list.Value = 7;
                }
                if (back != "stays")
                {
                    list.ClosePopup();
                }
                if (back == "elsewhere")
                {
                    // Back closed the window and went on to another screen of the app.
                    list.Rig.Publish(100_000, nodes: [Node(0, Viewport) with { Text = "Elsewhere" }]);
                }
            }
        };
        service.ConfigureInvestigation((_, _, _, _) => throw new InvalidOperationException("No tap is sent off home."), () => modes,
            _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        list.OpenPopup(Choices);
        var map = new AndroidScreenMap(AndroidMapEnd.LongPressed, "the list", [], [new("to scroll forward", "slow drag up", "dispatched",
            AndroidScrollOutcome.Stopped, 0, 0, 0, 0, null, null, true)]);

        var undo = await service.UndoSetupWindowAsync(graph, screen, before, map, service.Recorded(modes), PackageName, () => { }, token);

        Assert.Equal(1, modes.Backs);
        Assert.Equal(undone, undo is not null);
        if (undo is not null)
        {
            Assert.Contains("Back was sent", undo);
            Assert.Contains("step 1 of the mapping (to scroll forward, by slow drag up)", undo);
        }
    }

    [Fact]
    public async Task NoWindowIsClosedWhenTheScreenItselfIsStillInFront()
    {
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        var before = service.Capture()!;
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(before, PackageName), "The list");
        var modes = new ModeRig();
        var map = new AndroidScreenMap(AndroidMapEnd.LeftScreen, "the list", [], []);

        Assert.Null(await service.UndoSetupWindowAsync(graph, graph.Home, before, map, service.Recorded(modes), PackageName, () => { },
            TestContext.Current.CancellationToken));
        Assert.Equal(0, modes.Backs);
    }
    [Fact]
    public async Task OffHomeNoBackIsSentWhenTheScreenItselfIsStillInFront()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30);
        list.Rig.Publish(2, nodes: [Node(0, Viewport) with { Text = "Elsewhere" }]);
        var home = list.Rig.Service(() => throw new InvalidOperationException("No tap is sent.")).Capture()!;
        var service = list.Build();
        var before = service.Capture()!;
        var graph = new AndroidNavigationGraph(AndroidInteractionExploration.Sign(home, PackageName), "Elsewhere");
        var screen = graph.Arrive(AndroidInteractionExploration.Sign(before, PackageName), "The list").Screen;
        var modes = new ModeRig();
        var map = new AndroidScreenMap(AndroidMapEnd.LeftScreen, "the list", [], []);

        Assert.Null(await service.UndoSetupWindowAsync(graph, screen, before, map, service.Recorded(modes), PackageName, () => { }, token));
        Assert.Equal(0, modes.Backs);
    }

    [Fact]
    public void ADragsPlaceAcrossANarrowContainerKeepsClearOfTheScreensSide()
    {
        var current = new ScrollingList(items: 30).Build().Capture()!;
        var timing = AndroidTouchTiming.Parse("@press\n500\n@density\nPhysical density: 160\n");
        // 60 pixels wide at the left edge: the middle, x 30, is inside the 50 pixel side band; x 50 is the nearest place clear of it.
        var narrow = new AndroidScrollTarget([], "android.widget.ScrollView", null, new(0, 0, 60, 500));

        var free = AndroidInteractionExploration.DragPoints(current, narrow, AndroidScrollAxis.Vertical, forward: true);
        var held = AndroidInteractionExploration.DragPoints(current, narrow, AndroidScrollAxis.Vertical, forward: true, touch: timing);

        Assert.Equal(30, free!.Value.From.X);
        Assert.NotNull(held);
        Assert.All(new[] { held.Value.From, held.Value.To }, point => Assert.InRange(point.X, timing.Side, 300 - timing.Side));
    }

    [Fact]
    public void AMeasuredDragShorterThanTwiceTheTouchSlopIsNotSent()
    {
        var current = new ScrollingList(items: 30).Build().Capture()!;
        var timing = AndroidTouchTiming.Parse("@press\n500\n@density\nPhysical density: 160\n");
        var list = new AndroidScrollTarget([], "android.widget.ScrollView", null, new(0, 0, 300, 500));

        Assert.NotNull(AndroidInteractionExploration.MeasuredDragPoints(current, list, AndroidScrollAxis.Vertical, finger: 10));
        Assert.Null(AndroidInteractionExploration.MeasuredDragPoints(current, list, AndroidScrollAxis.Vertical, finger: 10, touch: timing));
        Assert.NotNull(AndroidInteractionExploration.MeasuredDragPoints(current, list, AndroidScrollAxis.Vertical, finger: timing.Shortest, touch: timing));
    }
    [Fact]
    public void ATapOutsideAWindowOnTheTreeReadBeforeItOpenedIsClearOfControlsThatHoldItsPlace()
    {
        var rig = new Rig();
        // A card that responds to a touch fills the screen behind where the window later opens.
        rig.Publish(5, nodes: [Node(0, Viewport), Node(1, new(0, 0, 300, 500)) with { Parent = 0, Text = "Card", Clickable = true }]);
        var before = rig.Service(() => throw new InvalidOperationException("No tap is sent.")).Capture()!;
        var window = new AndroidNodeBounds(100, 150, 200, 250);

        Assert.NotNull(AndroidInWindow.OutsidePoint(before, window));
        Assert.Null(AndroidInWindow.OutsidePoint(before, window, everyControl: true));
    }

    [Fact]
    public async Task SetupDragsAreCutToPassTheSlopWithinAQuarterOfAShortTouchAndHoldDelay()
    {
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        // 40 ms: the slop of 8 pixels is to be passed within 10 ms, so every drag takes at most 1.25 ms a pixel.
        var timing = AndroidTouchTiming.Parse("@press\n40\n@density\nPhysical density: 160\n");
        service.ConfigureTouch(_ => Task.FromResult(timing));

        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.NotEmpty(list.Durations);
        Assert.All(list.Drags.Zip(list.Durations), drag =>
        {
            var ((from, to), length) = drag;
            var travel = Math.Abs(to.Y - from.Y);
            Assert.True(length.TotalMilliseconds <= travel * 40.0 / (4 * timing.Slop), $"{length.TotalMilliseconds} ms for {travel} pixels");
        });
    }
    [Fact]
    public void ADragNearTheScreensTopIsMovedClearOfItsEdge()
    {
        var current = new ScrollingList(items: 30).Build().Capture()!;
        var timing = AndroidTouchTiming.Parse("@press\n500\n@density\nPhysical density: 160\n");
        // 120 pixels tall at the top: a quarter in is y 30, inside the 48 pixel band Android's own gestures start in.
        var strip = new AndroidScrollTarget([], "android.widget.ScrollView", null, new(0, 0, 300, 120));

        var free = AndroidInteractionExploration.DragPoints(current, strip, AndroidScrollAxis.Vertical, forward: true);
        var held = AndroidInteractionExploration.DragPoints(current, strip, AndroidScrollAxis.Vertical, forward: true, touch: timing);

        Assert.Equal((90, 30), (free!.Value.From.Y, free.Value.To.Y));
        Assert.NotNull(held);
        Assert.Equal((108, 48), (held.Value.From.Y, held.Value.To.Y));
    }
}
