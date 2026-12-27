using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3 of docs/architecture/android-screen-understanding-plan.md: a container whose scroll actions move a panel rather
// than scroll it. The tree cannot tell the two apart, since Android clips each node's bounds to what is in view; Android's
// scroll events can, since Android's view system sends one whenever a view scrolls.
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public async Task APanelThatStepsMoveWithoutAScrollEventIsTakenAsAChangeOfLayoutAndDraggedBackToTheScreenAsFirstSeen()
    {
        // Steps go from closed to fully open and back, so only a drag can bring the panel back to half open.
        var panel = new SlidingPanel { Skips = true };

        var (map, current) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.Equal(1, map.LayoutStep);
        Assert.True(map.Restored);
        Assert.False(map.Scrolls);
        Assert.Null(map.Stitch);
        Assert.False(map.NoStart);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Contains("Nearby stops", Texts(current));
        Assert.True(map.Steps[0].Layout);
        Assert.Contains("no scroll event from the container", map.Steps[0].Android);
        Assert.Contains(map.Steps, step => step.Purpose == AndroidScreenMap.RestorePurpose &&
            step.Method.StartsWith("measured slow drag", StringComparison.Ordinal));
        Assert.Contains("Mapping stopped at step 1", map.Summary);
        Assert.Contains("taken as a change of layout", map.Summary);
        Assert.Contains("testing starts from the screen as first seen", map.Summary);
        Assert.DoesNotContain("no start", map.Summary);
        Assert.DoesNotContain("Mapped in", map.Summary);
        Assert.DoesNotContain("\u2014", map.Summary);
    }

    [Fact]
    public async Task APanelTakenAsAChangeOfLayoutIsSteppedBackToTheScreenAsFirstSeenWhenDragsAreNotSent()
    {
        var panel = new SlidingPanel { TouchExploration = true };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.True(map.Restored);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Empty(panel.Drags);
        Assert.Contains(map.Steps, step => step.Purpose == AndroidScreenMap.RestorePurpose && step.Method == "scroll action forward" &&
            step.Moved);
        // While returning, steps are not judged again: the step back is not taken as a second change of layout.
        Assert.Single(map.Steps, step => step.Layout);
        // The drag that was not sent is not counted as input sent.
        Assert.Contains("sent 1 input back to the screen as first seen", map.Summary);
    }

    [Fact]
    public async Task APanelThatCannotBeBroughtBackToTheScreenAsFirstSeenIsReportedSo()
    {
        var panel = new SlidingPanel { Skips = true, TouchExploration = true };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.False(map.Restored);
        Assert.NotEqual(SlidingPanel.Half, panel.Top);
        Assert.Contains("brought back a layout seen already", map.RestoreEnded);
        Assert.Contains("did not reach it", map.Summary);
        Assert.Contains("which is not the screen as first seen", map.Summary);
        // The return ends once it brings nothing new: it does not step the panel back and forth for ever.
        Assert.InRange(map.Steps.Count(step => step.Purpose == AndroidScreenMap.RestorePurpose), 2, 6);
    }

    [Fact]
    public async Task AContainerThatSendsScrollEventsWhenSteppedIsNotTakenAsAChangeOfLayout()
    {
        var panel = new SlidingPanel { ScrollEvents = true };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.NotEqual(AndroidMapEnd.LayoutChanged, map.End);
        Assert.Null(map.LayoutStep);
        Assert.DoesNotContain(map.Steps, step => step.Layout);
    }

    [Fact]
    public async Task AContainerStepWithNoEventsAtAllIsNotTakenAsAChangeOfLayout()
    {
        // With no events at all, as when the event feed is not running, the events say nothing either way.
        var panel = new SlidingPanel { Events = false };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Null(map.LayoutStep);
        Assert.DoesNotContain(map.Steps, step => step.Layout);
    }

    [Fact]
    public async Task AContainerStepWithNoEventBeforeItIsJudgedFromTheFirstEventTheConnectionSent()
    {
        // The phone app numbers each connection's events from 1, so a first event numbered 1 says none were missed before it.
        var panel = new SlidingPanel { EventsBefore = false };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.True(map.Steps[0].Layout);
        Assert.Equal(1, map.LayoutStep);
        Assert.Contains("no scroll event from the container", map.Steps[0].Android);
    }

    [Fact]
    public async Task AContainerStepWithNoEventBeforeItIsNotJudgedWhenEventsWereMissedBeforeTheFirstButTheNextIs()
    {
        // The first event observed is not number 1, so events were missed before it: a scroll event may have been among them.
        var panel = new SlidingPanel { EventsBefore = false, MissedFirst = true };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.False(map.Steps[0].Layout);
        // The events of the first step came before the next one, which is judged.
        Assert.Equal(2, map.LayoutStep);
        // A screen whose layout changed is not stitched, though a step before had scrolled.
        Assert.Null(map.Stitch);
    }

    [Fact]
    public void TheStartOfTheEventsIsCompleteOnlyWhenTheFirstThingObservedIsEventNumberOne()
    {
        static AndroidAccessibilityEvent Numbered(long index) => new()
        {
            Index = index, EventType = 2048, EventTypeName = AndroidTalkBackSignals.ContentChanged, EventTimeMilliseconds = index,
            ReceivedPhoneNanoseconds = index, HandledPhoneNanoseconds = index, WindowId = 1
        };
        var none = new AndroidTalkBackSignals();
        Assert.True(none.StartComplete);
        var first = new AndroidTalkBackSignals();
        first.Observe(Numbered(1));
        first.Observe(Numbered(3));
        // A gap after the first event is the gap marker's to say, not the start's.
        Assert.True(first.StartComplete);
        Assert.False(first.ChangesAfter(0).Complete);
        var late = new AndroidTalkBackSignals();
        late.Observe(Numbered(4));
        Assert.False(late.StartComplete);
        var gap = new AndroidTalkBackSignals();
        gap.Observe(null);
        gap.Observe(Numbered(1));
        Assert.False(gap.StartComplete);
    }

    [Fact]
    public async Task ADragThatWouldStartOnAViewTheContentMovesOverStartsOnTheContentInstead()
    {
        // The container holds the map as well as the panel, as a scroll view filling the window does, and a finger on the
        // map moves nothing. The return to the screen as first seen drags the panel up from closed, from near the bottom.
        var panel = new SlidingPanel { Skips = true, WholeWindow = true };

        var (map, current) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.True(map.Restored);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Contains("Nearby stops", Texts(current));
        Assert.NotEmpty(panel.Drags);
        // Each drag began on the panel, not on the map it slides over.
        Assert.All(panel.Starts, start => Assert.True(start.Y >= start.Top, $"a drag began at y {start.Y}, on the map above the panel at {start.Top}"));
    }

    [Fact]
    public async Task ADragThatWouldStartOnAMapThatGrewAsThePanelFellStartsOnThePanelInstead()
    {
        // The map ends where the panel begins, so the step that closed the panel grew it, its bottom edge moving with the
        // content while its top stayed at the container's edge. The return drags the panel up from closed, from an eighth
        // of the container's length in from the bottom, which is on the map, and a finger on the map moves nothing.
        var panel = new SlidingPanel { WholeWindow = true, MapShrinks = true };

        var (map, current) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.True(map.Restored);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Contains("Nearby stops", Texts(current));
        Assert.NotEmpty(panel.Drags);
        // Each drag began on the panel, not on the map above it.
        Assert.All(panel.Starts, start => Assert.True(start.Y >= start.Top, $"a drag began at y {start.Y}, on the map above the panel at {start.Top}"));
    }

    [Fact]
    public void AViewAtTheContainersEdgeThatChangedSizeIsNotTakenAsContentThatMovedButAnItemThatMovedWholeIs()
    {
        // A scroll view filling the window holds a map and a panel below it; the panel rises 50 and the map, its top at the
        // container's top edge, ends where the panel now begins. The panel's last stop is cut off by the container's bottom
        // edge, so it too changed size.
        static AndroidTreeNode[] Screen(int top) =>
        [
            Node(0, new(0, 0, 300, 500)) with { ClassName = "android.widget.ScrollView", Scrollable = true },
            Node(1, new(0, 0, 300, top)) with { Parent = 0, ContentDescription = "Map", ClassName = "android.view.View", Clickable = true },
            Node(2, new(0, top, 300, 500)) with { Parent = 0, ClassName = "android.widget.FrameLayout" },
            Node(3, new(0, top, 300, top + 40)) with { Parent = 2, Text = "Nearby stops", Heading = true },
            Node(4, new(0, top + 40, 300, top + 90)) with { Parent = 2, Text = "Stop 1", Clickable = true },
            Node(5, new(0, top + 90, 300, 500)) with { Parent = 2, Text = "Stop 2", Clickable = true },
            Node(6, new(240, 440, 290, 490)) with { Parent = 0, ContentDescription = "Locate me", Clickable = true },
        ];
        var container = new AndroidScrollTarget([], "android.widget.ScrollView", null, new(0, 0, 300, 500));

        var parts = AndroidScrollMovement.Parts(Screen(300), Screen(250), container);

        Assert.NotNull(parts);
        Assert.Equal(new AndroidNodeBounds[] { new(0, 250, 300, 290), new(0, 290, 300, 340) }, parts.Value.Moved);
        Assert.Contains(new AndroidNodeBounds(0, 0, 300, 250), parts.Value.Stayed);
        Assert.Contains(new AndroidNodeBounds(0, 340, 300, 500), parts.Value.Stayed);
        Assert.Contains(new AndroidNodeBounds(240, 440, 290, 490), parts.Value.Stayed);
        // A drag down from y 62 on the shrunk map starts on the panel's heading instead.
        Assert.Equal((270, 332), AndroidInteractionExploration.StartOnContent(parts.Value, new(0, 0, 300, 500), across: false, at: 150, from: 62, to: 124));
    }

    [Fact]
    public async Task ADragThatMovedNothingIsNotRepeatedLongerFromTheSamePlace()
    {
        // No drag moves the panel, so no drag can show where moving content is to start on.
        var panel = new SlidingPanel { Skips = true, WholeWindow = true, DragsMoveNothing = true };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.NotEmpty(panel.Drags);
        // Between two drags from the same place the same way, some other input came: a drag that moved nothing is not
        // followed by a longer one from where it began.
        for (var input = 1; input < panel.Inputs.Count; input++)
        {
            Assert.False(panel.Inputs[input].StartsWith("drag", StringComparison.Ordinal) && panel.Inputs[input] == panel.Inputs[input - 1],
                $"input {input + 1} repeated a drag that moved nothing: {panel.Inputs[input]}");
        }
    }

    [Fact]
    public async Task AContainerStepAfterMissedEventsIsNotTakenAsAChangeOfLayout()
    {
        // Events were missed during the step, so a scroll event may have been among them.
        var panel = new SlidingPanel { Gaps = true };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Null(map.LayoutStep);
    }

    [Fact]
    public async Task APanelLeftElsewhereByTestingIsMovedBackAndTheScreenFoundAgainWithoutTheTester()
    {
        // Testing input slides the panel closed, which changes the tree's shape, so the app is on a screen not found
        // before. Mapping found the panel's steps change the layout, so the recorder moves it back, as mapping does.
        var panel = new SlidingPanel();

        var (asked, markers) = await ExploreSlidAsync(panel, () => panel.Slide(SlidingPanel.Closed));

        Assert.Empty(asked);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Contains(markers, marker => marker.Contains("the app is on a screen with the shape of Screen 1 but for its container, " +
            "whose content moved since Screen 1 was first seen (the content of the FrameLayout (view id panel) holding \"Nearby stops\" " +
            "is 150 pixels further down", StringComparison.Ordinal) && marker.Contains("moving it back as mapping does; this input is setup",
            StringComparison.Ordinal));
        // The line says how the move back ended, then each input it sent, with where each drag began and ended.
        Assert.Contains(markers, marker => marker.Contains("the move back ended after", StringComparison.Ordinal) &&
            marker.Contains("The app is on Screen 1. Step 1, back to the screen as first seen: measured slow drag up 30 pixels, " +
                "for the start's items 150 pixels away, from (150, 435) to (150, 405) in screen pixels.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APanelThatCarriesOnDifferentlyEachWayIsMovedBackByWhatEachWayTaught()
    {
        // The panel carries on after the finger lifts, 60 pixels further on a drag up and 40 on a drag down, as a panel can
        // answer a drag one way differently from the other. Testing slides it closed, 150 pixels below where it was first
        // seen. The first drag up teaches that drags up carry on 60 pixels, the first drag down that drags down carry on 40,
        // and each drag after is corrected by what its own way taught: what drags down taught would leave each drag up 20
        // pixels too long.
        var panel = new SlidingPanel { CarriesOnDown = 40, CarriesOnUp = 60 };
        var before = 0;

        var (asked, markers) = await ExploreSlidAsync(panel, () =>
        {
            panel.Slide(SlidingPanel.Closed);
            before = panel.Drags.Count;
        });

        Assert.Empty(asked);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Equal(5, panel.Drags.Count - before);
        // The last drag up, sent 30 pixels for the start's items 90 pixels away, takes off the 60 that drags up taught. It is
        // moved along the panel so it does not start on a row that responds to a touch.
        Assert.Contains(markers, marker => marker.Contains("the move back ended after 5 inputs. The app is on Screen 1.",
            StringComparison.Ordinal) && marker.EndsWith("Step 5, back to the screen as first seen: measured slow drag up 30 pixels, " +
            "for the start's items 90 pixels away, from (150, 379) to (150, 349) in screen pixels. The drag was sent. The content moved: " +
            "3 matched items shifted 90 pixels up. Tree 15, frame 14.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APanelWhoseDragsCarryOnADifferentAmountEachTimeIsLeftAsCloseAsTheDragsLandAndTheScreenFound()
    {
        // The panel carries on 10, 25 or 5 pixels after the finger lifts, in turn, so where a drag lands is not exactly
        // where it was sent. A drag that lands further off teaches a new difference, which a drag away and back then
        // tries; once the panel is no further off than a drag sent with the difference it would now have has landed it,
        // a drag away and back would land no closer, so the move back stops there, says how far off it ended, and the
        // screen is found by its shape.
        var panel = new SlidingPanel();
        var before = 0;

        var (asked, markers) = await ExploreSlidAsync(panel, () =>
        {
            panel.Slide(SlidingPanel.Closed);
            (panel.CarriesOnDownEach, panel.CarriesOnUpEach) = ([10, 25, 5], [10, 25, 5]);
            before = panel.Drags.Count;
        });

        Assert.Empty(asked);
        Assert.Equal(SlidingPanel.Half + 5, panel.Top);
        Assert.Equal(10, panel.Drags.Count - before);
        Assert.Contains(markers, marker => marker.Contains("the move back ended after 10 inputs, with the items first seen 5 pixels " +
            "from where they were, as close as the drags had landed them during the move back. The app is on Screen 1.",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task AMoveBackAsCloseAsItsDragsLandStopsEvenAfterTwoDragsNoCloserThanTheClosest()
    {
        // Drags down fall 30 then 5 pixels short, drags up 5 then 20. Two drags towards the start in a row leave the panel
        // no closer than the closest it has been, which alone would end the drags and turn to scroll actions; but it is
        // also no further off than a drag sent the whole distance has landed it, so the move back stops there instead.
        var panel = new SlidingPanel();
        var before = 0;

        var (asked, markers) = await ExploreSlidAsync(panel, () =>
        {
            panel.Slide(SlidingPanel.Closed);
            (panel.CarriesOnDownEach, panel.CarriesOnUpEach) = ([-30, -5], [-5, -20]);
            before = panel.Inputs.Count;
        });

        Assert.Empty(asked);
        Assert.Equal(SlidingPanel.Half - 15, panel.Top);
        Assert.Equal(9, panel.Inputs.Count - before);
        Assert.DoesNotContain(panel.Inputs.Skip(before), input => input.StartsWith("scroll", StringComparison.Ordinal));
        Assert.Contains(markers, marker => marker.Contains("the move back ended after 9 inputs, with the items first seen 15 pixels " +
            "from where they were, as close as the drags had landed them during the move back. The app is on Screen 1.",
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task MappingsReturnFromAChangeOfLayoutStopsAsCloseAsItsDragsLandAndSaysHowFarOff()
    {
        // As above, during mapping: the step back closes the panel, and the return to the screen as first seen stops as
        // close as its drags have landed it.
        var panel = new SlidingPanel { CarriesOnDownEach = [10, 25, 5], CarriesOnUpEach = [10, 25, 5] };

        var (map, _) = await panel.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LayoutChanged, map.End);
        Assert.True(map.Restored);
        Assert.Equal(5, map.RestoredOff);
        Assert.Equal(SlidingPanel.Half + 5, panel.Top);
        Assert.Contains("The recorder then sent 10 inputs back to the screen as first seen, and the items first seen were 5 pixels from " +
            "where they were, as close as its drags had landed them during the return, so it stopped there rather than drag further " +
            "away and back again, and testing starts from there (observation from the tree).", map.Summary);
        Assert.DoesNotContain("\u2014", map.Summary);
    }

    [Fact]
    public async Task WhatDragsTaughtBeforeAScrollActionCorrectsTheDragsAfterIt()
    {
        // Each way answers about the same each time: drags down carry on 70, 60 or 80 pixels, drags up fall 5 or 15
        // pixels short. The first
        // drags do not bring the panel back, so a scroll action opens it fully, and the drags after it are corrected by
        // what each way taught before it: the first drag down after it is sent 70 pixels short of the distance.
        var panel = new SlidingPanel { Snaps = true, Skips = true };
        var before = 0;

        var (asked, markers) = await ExploreSlidAsync(panel, () =>
        {
            panel.Slide(SlidingPanel.Closed);
            (panel.CarriesOnDownEach, panel.CarriesOnUpEach) = ([70, 60, 80], [-5, -15]);
            before = panel.Inputs.Count;
        });

        Assert.Empty(asked);
        Assert.Equal("scroll Forward", panel.Inputs[before + 8]);
        Assert.Contains(markers, marker => marker.Contains("the move back ended after 10 inputs, with the items first seen 10 pixels " +
            "from where they were, as close as the drags had landed them during the move back. The app is on Screen 1.",
            StringComparison.Ordinal) && marker.Contains("Step 10, back to the screen as first seen: measured slow drag down 120 pixels, " +
            "for the start's items 190 pixels away", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APanelThatDragsDoNotMoveIsMovedBackByAStepTheWayBackFirst()
    {
        // With no drag moving the panel, the move back steps by scroll actions; the content is further down than first
        // seen, so the first step is forward, which brings it back.
        var panel = new SlidingPanel { DragsMoveNothing = true };
        var before = 0;

        var (asked, markers) = await ExploreSlidAsync(panel, () =>
        {
            panel.Slide(SlidingPanel.Closed);
            before = panel.Inputs.Count;
        });

        Assert.Empty(asked);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Equal("scroll Forward", panel.Inputs.Skip(before).First(input => input.StartsWith("scroll", StringComparison.Ordinal)));
        Assert.Contains(markers, marker => marker.Contains("the move back ended after", StringComparison.Ordinal) &&
            marker.Contains("The app is on Screen 1. Step 1, ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AScreenWhoseContainerItemsAreNotTheKnownScreensIsPlacedOnItAndNotMovedBack()
    {
        // The panel's items are not those of the screen as first seen, so nothing says it is that screen moved, and it is not
        // moved back. The placement host still places the phone on the screen, as a state of it, so the tester is not asked.
        var panel = new SlidingPanel();

        var (asked, markers) = await ExploreSlidAsync(panel, () =>
        {
            panel.Heading = "Other stops";
            panel.Slide(SlidingPanel.Closed);
        });

        Assert.Empty(asked);
        Assert.DoesNotContain(markers, marker => marker.Contains("moving it back as mapping does", StringComparison.Ordinal));
        Assert.Contains(markers, marker => marker.StartsWith("Recorder placement: Place 1; known", StringComparison.Ordinal) &&
            marker.Contains("node Screen 1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AScreenChangedOutsideItsContainerIsPlacedOnItAndMovedBackOnce()
    {
        // Something outside the panel changed too, as a banner that appears. The placement host's tree channel still chooses
        // the screen, as a state of it, so the content testing moved is moved back once, and the tester is not asked; the
        // banner keeps the screen's own shape rules from matching, so a later visit in the same state does not move it back
        // again.
        var panel = new SlidingPanel();

        var (asked, markers) = await ExploreSlidAsync(panel, () =>
        {
            panel.Banner = "Service alert";
            panel.Slide(SlidingPanel.Closed);
        });

        Assert.Empty(asked);
        Assert.Single(markers, marker => marker.Contains("putting it back as it was when investigated", StringComparison.Ordinal));
        Assert.Single(markers, marker => marker.Contains("the move back ended after", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ContentThatCannotBeMovedBackIsTriedOnceAndTheScreenIsTestedInItsState()
    {
        // The panel is left closed and cannot be moved now, so the move back fails. The placement host places the phone on
        // the screen in that state, so the tester is not asked, and the move back is not tried again from the same state on
        // the later visit, as it made no progress.
        var panel = new SlidingPanel();

        var (asked, markers) = await ExploreSlidAsync(panel, () =>
        {
            panel.Slide(SlidingPanel.Closed);
            panel.Locked = true;
        });

        Assert.Empty(asked);
        Assert.Single(markers, marker => marker.Contains("moving it back as mapping does", StringComparison.Ordinal));
        Assert.Contains(markers, marker => marker.Contains("investigating Screen 1, remaining methods only.", StringComparison.Ordinal));
        Assert.DoesNotContain(markers, marker => marker.Contains("\u2014", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TestingStoppedAtASwipeRunsTabAndDirectTouchOnALaterVisitOnceTheScreenIsFoundAgain()
    {
        // The first TalkBack swipe slides the panel closed, as a swipe can when TalkBack scrolls the panel to find a next
        // item, so testing stops before Tab and direct touch have begun. The panel is moved back and the screen found
        // again, as before; a later visit then runs those two methods, and not the swipes again.
        var panel = new SlidingPanel();
        var run = await ExploreStoppedAsync(panel, swipe: _ => panel.Slide(SlidingPanel.Closed));

        Assert.Empty(run.Asked);
        Assert.Equal(1, run.Swipes);
        Assert.True(run.Tabs > 0);
        Assert.True(run.Taps > 0);
        Assert.Contains(run.Markers, marker => marker.Contains("investigating Screen 1, remaining methods only.", StringComparison.Ordinal));
        var screen = run.Report.Graph!.Screens[0];
        Assert.Equal(AndroidScreenProgress.PartlyInvestigated, screen.Progress);
        Assert.Equal(AndroidInvestigationPasses.None, screen.PendingPasses);
        Assert.Equal(2, screen.Visits);
        Assert.Equal("testing stopped early; see its section; the methods that had not begun then ran on a later visit: keyboard Tab " +
            "and direct touch on the first later visit", screen.Note);
        // The first visit's results keep its swipes; the later visit's Tab and taps are added, marked as the later visit's.
        var input = run.Report.Screens[0].Input!;
        Assert.StartsWith("Not run. Later visit: ", input.Tab, StringComparison.Ordinal);
        Assert.StartsWith("Not run. Later visit: ", input.DirectTouch, StringComparison.Ordinal);
        Assert.DoesNotContain("Later visit", input.Swipe, StringComparison.Ordinal);
        var finding = Assert.Single(input.Findings);
        Assert.NotEqual(AndroidReachOutcome.NotRun, finding.TabOutcome);
        Assert.NotEqual(AndroidTouchOutcome.NotRun, finding.TouchOutcome);
        Assert.All(finding.Tab.Concat(finding.DirectTouch), line => Assert.StartsWith("Later visit. ", line, StringComparison.Ordinal));
        // The first visit's results stay tied to the tree its proposals were matched to, not the later visit's match.
        Assert.Null(run.Report.Screens[0].Rematch);
    }

    [Fact]
    public async Task MethodsRunOnTwoLaterVisitsAreEachNamedInTheNoteAndEachMethodsSummaryGainsOnlyTheVisitThatRanIt()
    {
        // The first swipe slides the panel closed, so Tab and direct touch are left. On the later visit, the first Tab slides
        // it closed again once Tab has begun, so direct touch is left for a second later visit, which runs it.
        var panel = new SlidingPanel();
        var run = await ExploreStoppedAsync(panel, swipe: _ => panel.Slide(SlidingPanel.Closed),
            tab: number => { if (number == 1) panel.Slide(SlidingPanel.Closed); });

        Assert.Empty(run.Asked);
        Assert.True(run.Taps > 0);
        Assert.Equal(2, run.Markers.Count(marker => marker.Contains("remaining methods only", StringComparison.Ordinal)));
        var screen = run.Report.Graph!.Screens[0];
        Assert.Equal(AndroidInvestigationPasses.None, screen.PendingPasses);
        Assert.Equal("testing stopped early; see its section; the methods that had not begun then ran on later visits: keyboard Tab " +
            "on the first later visit, which also stopped early; direct touch on the second later visit", screen.Note);
        var input = run.Report.Screens[0].Input!;
        // Direct touch had not begun on the first later visit, so only the second later visit's summary is added.
        Assert.StartsWith("Not run. Later visit: ", input.DirectTouch, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(input.DirectTouch, "Later visit:"));
        Assert.DoesNotContain("Later visit: Not run.", input.DirectTouch, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(input.Tab, "Later visit:"));
        // The status still says what each visit did.
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(input.Status, "Later visit:").Count);
    }

    [Fact]
    public async Task AScreenWhoseSwipesWereCutShortStaysPartlyTestedWhenTheTapsLeftAtAStopAreSentInTheNextRecording()
    {
        // The first swipe slides the panel closed, so testing stops with the swipes cut short; a later visit runs Tab and
        // direct touch, and Stop is pressed as its tap is sent, so the tap is left. The next recording sends that tap and
        // finishes, but the swipes cut short are not run again, so the screen stays partly tested, and its note no longer
        // says the tap continues on a later visit.
        var token = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var first = RecordingFolder();
        var panel = new SlidingPanel();
        var stopped = await ExploreStoppedAsync(panel, swipe: number => { if (number == 1) panel.Slide(SlidingPanel.Closed); },
            tap: _ => stop.Cancel(), stop: stop.Token, saveIn: first);

        Assert.Equal(1, stopped.Taps);
        var state = AndroidSavedExploration.Load(first);
        var home = state.Graph.Home;
        Assert.Equal(AndroidScreenProgress.PartlyInvestigated, home.Progress);
        Assert.True(home.CutShort);
        Assert.Single(home.Pending);
        Assert.Contains("continue on a later visit", home.Note, StringComparison.Ordinal);

        // The panel is shown again before the run, as the phone sends its tree once more after the recorder connects; the
        // first tree a recording reads may have missed an earlier update, and testing does not begin on it.
        var again = new SlidingPanel();
        var continued = await ExploreStoppedAsync(again, swipe: _ => { }, continuing: state, saveIn: RecordingFolder(),
            configure: _ => again.Slide(again.Top));

        Assert.Equal(0, continued.Swipes);
        Assert.Equal(0, continued.Tabs);
        Assert.Equal(1, continued.Taps);
        Assert.Contains(continued.Markers, marker => marker.EndsWith("investigating Screen 1, remaining taps only.", StringComparison.Ordinal));
        var screen = continued.Report.Graph!.Home;
        Assert.EndsWith("Investigation finished on the selected viewport.", continued.Report.Screens[0].Input!.Status, StringComparison.Ordinal);
        Assert.Equal(AndroidScreenProgress.PartlyInvestigated, screen.Progress);
        Assert.Empty(screen.Pending);
        Assert.Equal(AndroidNavigationGraph.CutShortNote, screen.Note);
        Assert.Contains("1 partly investigated", string.Join(" ", continued.Report.Graph.Describe()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTapsLeftAtAStopDuringDirectTouchFinishTheScreenWhenNothingWasCutShort()
    {
        // Every method ran to its end before direct touch; Stop is pressed as the tap is sent, so only the tap is left. The
        // next recording sends it, and with nothing cut short the screen is investigated, its note no longer promising more.
        var token = TestContext.Current.CancellationToken;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var first = RecordingFolder();
        var stopped = await ExploreStoppedAsync(new SlidingPanel(), swipe: _ => { }, tap: _ => stop.Cancel(), stop: stop.Token, saveIn: first);

        var state = AndroidSavedExploration.Load(first);
        Assert.Equal(1, stopped.Taps);
        Assert.False(state.Graph.Home.CutShort);
        Assert.Single(state.Graph.Home.Pending);

        var again = new SlidingPanel();
        var continued = await ExploreStoppedAsync(again, swipe: _ => { }, continuing: state, saveIn: RecordingFolder(),
            configure: _ => again.Slide(again.Top));

        var screen = continued.Report.Graph!.Home;
        Assert.Equal(1, continued.Taps);
        Assert.Equal(AndroidScreenProgress.Investigated, screen.Progress);
        Assert.Null(screen.Note);
    }

    [Fact(Timeout = 120_000)]
    public async Task ALaterVisitThatBeginsNoneOfTheMethodsLeftEndsTheScreenWithThemUntried()
    {
        // The first swipe slides the panel closed, and on the later visit so does the switch to TalkBack off, before Tab
        // has begun. That visit made no progress, so the screen is finished with Tab and direct touch untried, and is not
        // visited again without end.
        var panel = new SlidingPanel();
        var run = await ExploreStoppedAsync(panel, swipe: _ => panel.Slide(SlidingPanel.Closed), switched: (on, markers) =>
        {
            if (!on && markers.Any(marker => marker.Contains("remaining methods only", StringComparison.Ordinal)))
            {
                panel.Slide(SlidingPanel.Closed);
            }
        });

        Assert.Empty(run.Asked);
        Assert.Equal(0, run.Tabs);
        Assert.Equal(0, run.Taps);
        Assert.Single(run.Markers, marker => marker.Contains("remaining methods only", StringComparison.Ordinal));
        var screen = run.Report.Graph!.Screens[0];
        Assert.Equal(AndroidScreenProgress.PartlyInvestigated, screen.Progress);
        Assert.Equal(AndroidInvestigationPasses.None, screen.PendingPasses);
        Assert.Equal("testing stopped early; see its section; a later visit to run the methods left then, keyboard Tab and direct " +
            "touch, began none of them, so they were not run", screen.Note);
    }

    [Fact]
    public async Task TestingStoppedByPhysicalInputLeavesNoMethodsForALaterVisit()
    {
        // A stop that came from outside the recorder's input, here physical input on the phone, is not continued later.
        var panel = new SlidingPanel();
        var run = await ExploreStoppedAsync(panel, swipe: _ => panel.Rig.Input = new(1, 0, true));

        Assert.Equal(0, run.Tabs);
        Assert.Equal(0, run.Taps);
        Assert.DoesNotContain(run.Markers, marker => marker.Contains("remaining methods only", StringComparison.Ordinal));
        Assert.Contains("Physical phone input was detected", run.Report.Screens[0].Input!.Status, StringComparison.Ordinal);
        Assert.Equal(AndroidInvestigationPasses.None, run.Report.Graph!.Screens[0].PendingPasses);
    }

    /// <summary>
    /// Explores the panel's screen, with <paramref name="swipe"/> run at each TalkBack swipe, given its number,
    /// <paramref name="tab"/> at each Tab key, given its number, and <paramref name="switched"/> at each TalkBack switch,
    /// given the markers so far, <paramref name="tap"/> at each direct tap, given its number, with <paramref name="configure"/>
    /// run on the service before exploring; the tester's requests are answered with Stop. The run carries on
    /// <paramref name="continuing"/> when given, ends at <paramref name="stop"/>, and saves its state in <paramref name="saveIn"/>.
    /// Returns the exploration, the requests, the markers and how many swipes, Tab keys and taps were sent.
    /// </summary>
    private static async Task<(AndroidAppExplorationReport Report, List<string> Asked, IReadOnlyList<string> Markers, int Swipes, int Tabs,
        int Taps)> ExploreStoppedAsync(SlidingPanel panel, Action<int> swipe, Action<bool, IReadOnlyList<string>>? switched = null,
        Action<int>? tab = null, Action<AndroidInteractionExploration>? configure = null, Action<int>? tap = null,
        CancellationToken? stop = null, AndroidSavedExploration? continuing = null, string? saveIn = null)
    {
        var service = panel.Build();
        configure?.Invoke(service);
        int swipes = 0, tabs = 0, taps = 0;
        var at = Started;
        var modes = new ModeRig { OnTab = () => { tabs++; panel.Now = at; tab?.Invoke(tabs); }, Switched = on => switched?.Invoke(on, panel.Rig.Markers) };
        service.ConfigureInvestigation((_, _, kind, _) =>
            {
                at += 2_000_000_000;
                if (kind == AndroidInvestigationInput.Tap)
                {
                    taps++;
                    panel.Now = at;
                    tap?.Invoke(taps);
                }
                if (kind == AndroidInvestigationInput.Explore)
                {
                    panel.FocusHeading(at);
                }
                return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", at));
            }, () => modes, _ => Task.CompletedTask,
            (_, _, _) =>
            {
                at += 2_000_000_000;
                panel.Now = at;
                swipe(++swipes);
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", at));
            }, settleMotion: _ => Task.CompletedTask);
        var asked = new List<string>();
        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                var heading = snapshot.App.Items!.Nodes.First(node => node.Heading && node.Parent == 3);
                return Task.FromResult(new AndroidScreenDiscovery([Proposal(heading.Text!, heading.Bounds)],
                    new("Fixture tree", [Match(heading)]), null));
            },
            (snapshot, _, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree",
                [Match(snapshot.App.Items!.Nodes.First(node => node.Heading && node.Parent == 3))])),
            (message, _) =>
            {
                asked.Add(message);
                return Task.FromResult(false);
            }, panel.Rig.Marker, null, stop ?? TestContext.Current.CancellationToken, continuing, saveIn));
        return (report, asked, panel.Rig.Markers, swipes, tabs, taps);
    }

    /// <summary>
    /// Explores the panel's screen, with <paramref name="slide"/> run at the first Tab of testing; the tester's requests
    /// are answered with Stop. Returns the requests and the markers.
    /// </summary>
    private static async Task<(List<string> Asked, IReadOnlyList<string> Markers)> ExploreSlidAsync(SlidingPanel panel, Action slide)
    {
        var service = panel.Build();
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs == 1)
                {
                    slide();
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var asked = new List<string>();
        await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                var heading = snapshot.App.Items!.Nodes.First(node => node.Heading);
                return Task.FromResult(new AndroidScreenDiscovery([Proposal(heading.Text!, heading.Bounds)],
                    new("Fixture tree", [Match(heading)]), null));
            },
            (snapshot, _, _) => Task.FromResult<AndroidProposalTreeReport?>(new("Fixture tree",
                [Match(snapshot.App.Items!.Nodes.First(node => node.Heading && node.Parent == 3))])),
            (message, _) =>
            {
                asked.Add(message);
                return Task.FromResult(false);
            }, panel.Rig.Marker, null, TestContext.Current.CancellationToken));
        return (asked, panel.Rig.Markers);
    }

    /// <summary>
    /// A panel over a map that its scroll actions slide between closed, half open and fully open, sending Android's
    /// content change events but, unless asked, no scroll event, as a panel moved by its layout rather than scrolled is.
    /// First seen half open. Its items are clipped to the part of it in view, as Android clips node bounds.
    /// </summary>
    private sealed class SlidingPanel
    {
        internal const int Closed = 400;
        internal const int Half = 250;
        internal const int Full = 60;
        private const int Bottom = 440;
        internal readonly Rig Rig = new();
        internal readonly List<(AndroidInteractionPoint From, AndroidInteractionPoint To)> Drags = [];
        private long _tree = 2;
        private ulong _frame = 1;

        /// <summary>Where the panel's top edge is.</summary>
        internal int Top { get; private set; } = Half;

        /// <summary>When true, a step forward from closed opens the panel fully, and a step back from fully open closes it.</summary>
        internal bool Skips { get; init; }

        /// <summary>
        /// When true, a scroll action from a place between closed, half open and fully open moves the panel on to the next
        /// of them its way, as a panel that settles at set places does, or, with <see cref="Skips"/>, to the far one.
        /// </summary>
        internal bool Snaps { get; init; }

        /// <summary>When true, a drag is not sent, as while TalkBack's touch exploration is on.</summary>
        internal bool TouchExploration { get; init; }

        /// <summary>When true, each move also sends Android's scroll event from the panel, as a view that scrolls does.</summary>
        internal bool ScrollEvents { get; init; }

        /// <summary>When false, no events are sent at all.</summary>
        internal bool Events { get; init; } = true;

        /// <summary>When false, no event is sent before mapping begins.</summary>
        internal bool EventsBefore { get; init; } = true;

        /// <summary>When true, events are missed during each move: their indices skip.</summary>
        internal bool Gaps { get; init; }

        /// <summary>When true, the phone app's event feed lost events before the first one the recorder sees.</summary>
        internal bool MissedFirst { get; init; }

        /// <summary>
        /// When true, the container fills the window below the title and holds the map as well as the panel, as a scroll
        /// view holding both does: the map, which takes touches, is one of its items, and a drag that starts on it moves
        /// nothing.
        /// </summary>
        internal bool WholeWindow { get; init; }

        /// <summary>
        /// With <see cref="WholeWindow"/>, when true the map ends where the panel begins, so it shrinks as the panel rises
        /// and grows as it falls, as a map a panel slides over can: its top stays at the container's top edge.
        /// </summary>
        internal bool MapShrinks { get; init; }

        /// <summary>
        /// When true, the container fills the window below the title and holds the map and the panel as one page (L85).
        /// Below the place first seen, the map grows as the panel falls, and its top and the <see cref="Banner"/> drawn on
        /// it stay where they are, as a panel sliding over the map looks. Above it, the page scrolls: the map, its picture
        /// and the banner move up with the panel and leave the top of the screen, as a map that collapses as the page
        /// scrolls does. Either way Android sends content change events but no scroll event.
        /// </summary>
        internal bool Page { get; init; }

        /// <summary>With <see cref="Page"/>, how far the page has scrolled past the place first seen.</summary>
        private int Scrolled => Page ? Math.Max(0, Half - Top) : 0;

        /// <summary>Where the banner is drawn now, before it is clipped to the container.</summary>
        internal AndroidNodeBounds BannerBox => new(200, 70 - Scrolled, 290, 110 - Scrolled);

        /// <summary>What a tap at <paramref name="point"/> lands on now: the banner, the panel or the map.</summary>
        internal string At(AndroidInteractionPoint point) =>
            Banner is not null && point.X >= BannerBox.Left && point.X < BannerBox.Right && point.Y >= Math.Max(60, BannerBox.Top) &&
            point.Y < BannerBox.Bottom && point.Y < Top ? Banner : point.Y >= Top ? "panel" : "map";

        /// <summary>
        /// When true, the panel's container fills the window below the title as with <see cref="WholeWindow"/>, but the map is
        /// not one of its items: it is drawn under the container, which is see-through above the panel, and has no click
        /// flag. The tree then puts the container on top over the map; only the picture shows the map there, and a drag
        /// that starts on it moves the map, not the panel (L40).
        /// </summary>
        internal bool SeeThrough { get; init; }

        /// <summary>
        /// When true, a drawer is open over the screen in the same window: its panel over the left two thirds and a
        /// backdrop node that takes touches over the whole window. A drag anywhere moves nothing under it (L56).
        /// </summary>
        internal bool DrawerOpen { get; init; }

        /// <summary>When true, no drag moves the panel, wherever it starts.</summary>
        internal bool DragsMoveNothing { get; init; }

        /// <summary>
        /// When set, a card of the screen's own drawn over this part of the screen, over the map and the panel, as a card of
        /// map layer switches is (L40): it stays where it is when the panel moves, and a drag that starts on it moves
        /// nothing under it. It is in the tree only with <see cref="CardInTree"/>, as a card drawn by the app without views
        /// for it, or in a window the tree does not hold, is not.
        /// </summary>
        internal AndroidNodeBounds? Card { get; init; }

        /// <summary>With <see cref="Card"/>, when true the tree holds the card and its two switches.</summary>
        internal bool CardInTree { get; init; }

        /// <summary>
        /// How much further than the finger a drag down moves the panel, as a panel that carries on after the finger lifts
        /// does, or, when below zero, how much less; nothing when the finger moves less than that.
        /// </summary>
        internal int CarriesOnDown { get; init; }

        /// <summary>As <see cref="CarriesOnDown"/>, for a drag up.</summary>
        internal int CarriesOnUp { get; init; }

        /// <summary>
        /// From when it is set, how much less than its way's carry-on a drag moves the panel when it goes the other way
        /// from the drag before it, as a drag that turns back can fall further short than drags that keep their way.
        /// </summary>
        internal int TurnShort
        {
            get => _turnShort;
            set => (_turnShort, _lastWay) = (value, 0);
        }

        private int _turnShort;
        private int _lastWay;

        /// <summary>
        /// When set, how much further than the finger each drag down in turn from then on moves the panel, the list
        /// repeated, as a panel whose drags carry on a different amount each time does; in place of
        /// <see cref="CarriesOnDown"/>.
        /// </summary>
        internal IReadOnlyList<int>? CarriesOnDownEach
        {
            get => _downEach;
            set => (_downEach, _downs) = (value, 0);
        }

        /// <summary>As <see cref="CarriesOnDownEach"/>, for drags up; in place of <see cref="CarriesOnUp"/>.</summary>
        internal IReadOnlyList<int>? CarriesOnUpEach
        {
            get => _upEach;
            set => (_upEach, _ups) = (value, 0);
        }

        private IReadOnlyList<int>? _downEach;
        private IReadOnlyList<int>? _upEach;
        private int _downs;
        private int _ups;

        /// <summary>When true, the panel cannot be moved: scroll actions are refused and drags move nothing.</summary>
        internal bool Locked { get; set; }

        /// <summary>
        /// When true, the recorder's scroll actions are refused and its drags move nothing, though a tree is read after
        /// each, as on a page whose layout the app changes only when it is asked to bring a view on screen; mapping then
        /// finds no change of layout to undo.
        /// </summary>
        internal bool Fixed { get; set; }

        /// <summary>
        /// When set, a button with these words shown on the panel while it is fully open, as a row of options a sheet
        /// shows once expanded, so the screen's shape is then one not seen before.
        /// </summary>
        internal string? OpenButton { get; init; }

        /// <summary>The panel's heading.</summary>
        internal string Heading { get; set; } = "Nearby stops";

        /// <summary>
        /// When true, the panel holds a sideways row of its own under its heading, a scroll container with two chips that
        /// the recorder's scroll actions do not move, carried with the panel's content as a list inside a page is.
        /// </summary>
        internal bool InnerRow { get; init; }

        /// <summary>
        /// Gives the panel's heading TalkBack's focus by Explore by Touch at phone time <paramref name="at"/>, with the
        /// gesture's events, the focus event and a tree read after them, as TalkBack does.
        /// </summary>
        internal void FocusHeading(long at)
        {
            Rig.Event(AndroidInteractionExploration.ExploreStart, null, at);
            _headingFocused = true;
            _treeAt = at + 70_000_000;
            Rig.Event(AndroidTalkBackSignals.Focus, HeadingNode(), at);
            Show();
            Rig.Event(AndroidInteractionExploration.ExploreEnd, null, at);
        }

        private bool _headingFocused;
        private long _treeAt = Started - 30_000_000;

        /// <summary>The phone time of the latest input, set by the run before each swipe or Tab key is answered.</summary>
        internal long Now { get; set; } = Started;

        /// <summary>Publishes a tree read after the latest input's events, as a fresh read the recorder asks for.</summary>
        internal void ReadTree()
        {
            _treeAt = Now + 120_000_000;
            Show();
        }

        /// <summary>The words of the inner row's first chip, which the app can change.</summary>
        internal string FirstChip { get; set; } = "Bus";

        /// <summary>
        /// When set, a view of the screen's own, not of the inner row, floats over the row's box, as a panel of another
        /// container drawn over it.
        /// </summary>
        internal bool FloatsOverRow { get; set; }

        /// <summary>The words of the panel's row that has focus, TalkBack's or, with <see cref="_inputFocus"/>, input focus.</summary>
        private string? _focusedRow;
        private bool _inputFocus;

        /// <summary>
        /// Gives the panel's row with <paramref name="words"/> TalkBack's focus, or input focus when <paramref name="input"/>,
        /// with the focus event and a tree read after it, as a swipe or a Tab key does; the row must be in view.
        /// </summary>
        internal void FocusRow(string words, bool input = false)
        {
            (_focusedRow, _inputFocus, _treeAt) = (words, input, Now + 70_000_000);
            // TalkBack's focus is on one view at a time.
            _headingFocused &= input;
            Show();
            Rig.Event(input ? AndroidInteractionExploration.InputFocus : AndroidTalkBackSignals.Focus, _rows[words], Now);
            Show();
        }

        private readonly Dictionary<string, AndroidTreeNode> _rows = [];

        /// <summary>
        /// Gives the screen's title above the panel, outside it, TalkBack's focus, with the focus event and a tree read after
        /// it, as a swipe that moves the focus out of the panel does.
        /// </summary>
        internal void FocusTitle()
        {
            (_focusedRow, _headingFocused, _titleFocused, _treeAt) = (null, false, true, Now + 70_000_000);
            Show();
            Rig.Event(AndroidTalkBackSignals.Focus, Node(1, new(0, 0, 300, 60)) with { Parent = 0, Text = "Trips", Heading = true }, Now);
            Show();
        }

        private bool _titleFocused;

        /// <summary>
        /// Leaves TalkBack's focus on no item of the app, with no focus event and a tree read after the latest input, as a
        /// swipe does when the focused item was carried off the screen and the swipe found nothing to move to.
        /// </summary>
        internal void DropFocus()
        {
            (_focusedRow, _headingFocused, _titleFocused, _treeAt) = (null, false, false, Now + 70_000_000);
            Show();
        }

        private AndroidTreeNode HeadingNode() => Node(4, new(0, Top, 300, Math.Min(Bottom, Top + 40))) with
        {
            Parent = 3, Text = Heading, Heading = true, AccessibilityFocused = _headingFocused, Clickable = HeadingClicks
        };

        /// <summary>When set, the panel's heading responds to a tap, and <see cref="ClickHeading"/> reports its click.</summary>
        internal bool HeadingClicks { get; set; }

        /// <summary>Android's click event from the heading where it is now, at <see cref="Now"/>.</summary>
        internal void ClickHeading() => Rig.Event("TYPE_VIEW_CLICKED", HeadingNode(), Now);

        /// <summary>When set, a button with these words shown over the map, outside the panel.</summary>
        internal string? Banner { get; set; }

        /// <summary>Where each drag began, and where the panel's top was then.</summary>
        internal readonly List<(int Y, int Top)> Starts = [];

        /// <summary>Each input in turn: a scroll action, or a drag with where it began and which way it went.</summary>
        internal readonly List<string> Inputs = [];

        internal Task<(AndroidScreenMap? Map, AndroidInteractionSnapshot Current)> MapAsync(CancellationToken token)
        {
            var service = Build();
            return service.MapAsync(service.Capture()!, null, "the screen", null, token);
        }

        /// <summary>Slides the panel to <paramref name="top"/>, as input during testing can.</summary>
        internal void Slide(int top) => MoveTo(top);

        internal AndroidInteractionExploration Build()
        {
            Show();
            if (MissedFirst)
            {
                Rig.Skip(3);
            }
            if (Events && EventsBefore)
            {
                // Android's events arrive before mapping, as they do while an app is in use.
                Rig.Event(AndroidTalkBackSignals.ContentChanged, PanelNode(), contentChanges: 1);
            }
            var service = Rig.Service(() => throw new InvalidOperationException("No tap is sent while mapping."));
            service.ConfigureQuietWatch(TimeSpan.Zero, _ => Task.CompletedTask);
            service.ConfigureInvestigation((_, _, _, _) => throw new InvalidOperationException("No input is sent while mapping."),
                () => new ModeRig(), _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
            service.ConfigureScrolling(Scroll, Drag);
            return service;
        }

        private Task<CompanionNavigationReply> Scroll(AndroidTalkBackScope scope, AndroidScrollTarget target, AndroidScrollAction action,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Inputs.Add($"scroll {action}");
            if (target.ViewId == "org.example:id/chips")
            {
                return Reply("refused");
            }
            if (Fixed)
            {
                Show();
                return Reply("refused");
            }
            if (Locked)
            {
                return Reply("refused");
            }
            var to = action == AndroidScrollAction.Forward
                ? Top == Closed ? Skips ? Full : Half : Top == Half ? Full : Snaps && Top > Full ? Skips || Top < Half ? Full : Half : Top
                : Top == Full ? Skips ? Closed : Half : Top == Half ? Closed : Snaps && Top < Closed ? Skips || Top > Half ? Closed : Half : Top;
            if (to == Top)
            {
                return Reply("refused");
            }
            MoveTo(to);
            return Reply("accepted");
        }

        private Task<CompanionNavigationReply> Drag(AndroidTalkBackScope scope, AndroidInteractionPoint from, AndroidInteractionPoint to,
            TimeSpan length, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (TouchExploration)
            {
                return Reply("direct-touch-unavailable");
            }
            Drags.Add((from, to));
            Starts.Add((from.Y, Top));
            Inputs.Add($"drag from {from.X},{from.Y} {(to.Y > from.Y ? "down" : "up")}");
            if (Fixed)
            {
                Show();
                return Reply("dispatched");
            }
            if (Card is { } card && from.X >= card.Left && from.X < card.Right && from.Y >= card.Top && from.Y < card.Bottom)
            {
                // A finger on the card moves nothing under it.
                return Reply("dispatched");
            }
            if (DragsMoveNothing || Locked || ((WholeWindow || SeeThrough || Page) && from.Y < Top) || DrawerOpen)
            {
                // A finger on the map moves the map, not the panel.
                return Reply("dispatched");
            }
            var travel = to.Y - from.Y;
            var on = travel > 0
                ? _downEach is { Count: > 0 } downs ? downs[_downs++ % downs.Count] : CarriesOnDown
                : _upEach is { Count: > 0 } ups ? ups[_ups++ % ups.Count] : CarriesOnUp;
            if (_lastWay != 0 && Math.Sign(travel) != _lastWay)
            {
                on -= _turnShort;
            }
            _lastWay = Math.Sign(travel);
            var moved = Math.Abs(travel) + on > 0 ? Math.Sign(travel) * (Math.Abs(travel) + on) : 0;
            MoveTo(Math.Clamp(Top + moved, Full, Closed));
            return Reply("dispatched");
        }

        private void MoveTo(int top)
        {
            var moved = top != Top;
            Top = top;
            Show();
            if (!moved || !Events)
            {
                return;
            }
            if (Gaps)
            {
                // The phone app's event feed lost events during the move.
                Rig.Skip(5);
            }
            for (var change = 0; change < 3; change++)
            {
                Rig.Event(AndroidTalkBackSignals.ContentChanged, PanelNode(), contentChanges: 1);
            }
            if (ScrollEvents)
            {
                Rig.Event(AndroidTalkBackSignals.Scrolled, PanelNode());
            }
        }

        private AndroidTreeNode PanelNode() => Node(3, new(0, WholeWindow || SeeThrough || Page ? 60 : Top, 300, Bottom)) with
        {
            Parent = 0, ClassName = "android.widget.FrameLayout", ViewId = "org.example:id/panel", Scrollable = true,
            // As a panel that slides does, it offers to move only the ways it still can.
            Actions = [.. Top > Full ? [new AndroidNodeAction(AndroidScrollContainers.ScrollForwardId, null)] : Array.Empty<AndroidNodeAction>(),
                .. Top < Closed ? [new AndroidNodeAction(AndroidScrollContainers.ScrollBackwardId, null)] : Array.Empty<AndroidNodeAction>()]
        };

        private static Task<CompanionNavigationReply> Reply(string status) =>
            Task.FromResult(new CompanionNavigationReply(1, status, Started));

        private void Show()
        {
            var nodes = new List<AndroidTreeNode>
            {
                Node(0, Viewport),
                Node(1, new(0, 0, 300, 60)) with { Parent = 0, Text = "Trips", Heading = true, AccessibilityFocused = _titleFocused },
                Node(2, new(0, 60, 300, Page ? Top : WholeWindow && MapShrinks ? Math.Max(61, Top) : Bottom)) with
                {
                    Parent = WholeWindow || Page ? 3 : 0, ContentDescription = "Map", ClassName = "android.view.View",
                    Clickable = WholeWindow || Page, VisibleToUser = !Page || Top > 60
                },
                PanelNode(),
                HeadingNode(),
            };
            if (OpenButton is not null && Top == Full)
            {
                nodes.Add(Node(nodes.Count, new(200, Full + 2, 290, Full + 38)) with {
                    Parent = 3, ContentDescription = OpenButton, ClassName = "android.widget.ImageButton", ViewId = "org.example:id/options",
                    Clickable = true
                });
            }
            if (Banner is not null && Page)
            {
                // On the page, the banner is drawn on the map, moves with it and is clipped to the part of it in view.
                var top = Math.Clamp(BannerBox.Top, 60, Top);
                var bottom = Math.Clamp(BannerBox.Bottom, 60, Top);
                nodes.Add(Node(nodes.Count, new(200, top, 290, bottom)) with
                {
                    Parent = 2, Text = Banner, Clickable = true, VisibleToUser = bottom > top
                });
            }
            else if (Banner is not null)
            {
                nodes.Add(Node(nodes.Count, new(200, 70, 290, 110)) with { Parent = 0, Text = Banner, Clickable = true });
            }
            var picture = Paint(new(0, 60, 300, Bottom), 200, 220, 200);
            if (Page)
            {
                // The map's streets, carried up with the page as it scrolls, and the banner on them.
                for (var street = 60 - Scrolled; street < Top; street += 30)
                {
                    if (street + 6 > 60)
                    {
                        Colour(picture, new(0, Math.Max(60, street), 300, Math.Min(Top, street + 6)), 150, 150, 140);
                    }
                }
                if (Banner is not null && Math.Min(Top, BannerBox.Bottom) > Math.Max(60, BannerBox.Top))
                {
                    Colour(picture, new(200, Math.Max(60, BannerBox.Top), 290, Math.Min(Top, BannerBox.Bottom)), 30, 90, 200);
                }
            }
            Colour(picture, new(0, Top, 300, Bottom), 250, 250, 250);
            Colour(picture, new(0, Top, 300, Math.Min(Bottom, Top + 4)), 0, 0, 0);
            var first = Top + 40;
            if (InnerRow && Top + 40 < Bottom)
            {
                var strip = new AndroidNodeBounds(0, Top + 40, 300, Math.Min(Bottom, Top + 90));
                var row = nodes.Count;
                nodes.Add(Node(row, strip) with
                {
                    Parent = 3, ClassName = "androidx.recyclerview.widget.RecyclerView", ViewId = "org.example:id/chips", Scrollable = true
                });
                foreach (var (chip, left) in new[] { (FirstChip, 0), ("Metro", 150) })
                {
                    nodes.Add(Node(nodes.Count, new(left, strip.Top, left + 150, strip.Bottom)) with
                    {
                        Parent = row, Text = chip, Clickable = true, Focusable = true
                    });
                    Colour(picture, new(left, strip.Top, left + 150, strip.Bottom), (byte)(left == 0 ? 90 : 160), 60, 200);
                }
                if (FloatsOverRow)
                {
                    nodes.Add(Node(nodes.Count, new(160, strip.Top + 5, 290, strip.Bottom - 5)) with
                    {
                        Parent = 0, ClassName = "android.widget.LinearLayout"
                    });
                }
                first = Top + 90;
            }
            for (var row = 0; first + row * 50 < Bottom; row++)
            {
                var top = first + row * 50;
                var box = new AndroidNodeBounds(0, top, 300, Math.Min(Bottom, top + 50));
                var words = $"Stop {row + 1}";
                var focused = words == _focusedRow;
                var rowNode = Node(nodes.Count, box) with
                {
                    Parent = 3, Text = words, Clickable = true, Focusable = true, AccessibilityFocused = focused && !_inputFocus,
                    Focused = focused && _inputFocus
                };
                _rows[words] = rowNode;
                nodes.Add(rowNode);
                var shade = (byte)(40 + row * 37 % 200);
                Colour(picture, box, shade, (byte)(255 - shade), 128);
                Colour(picture, new(0, top, 300, Math.Min(Bottom, top + 2)), 0, 0, 0);
            }
            if (Card is { } layersCard)
            {
                Colour(picture, layersCard, 236, 236, 244);
                for (var at = 0; at < 2; at++)
                {
                    var toggle = new AndroidNodeBounds(layersCard.Left + 10, layersCard.Top + 20 + at * 60, layersCard.Right - 10,
                        layersCard.Top + 60 + at * 60);
                    Colour(picture, toggle, (byte)(70 + at * 90), 70, 180);
                    if (CardInTree)
                    {
                        nodes.Add(Node(nodes.Count, toggle) with
                        {
                            Parent = 0, ClassName = "android.widget.Switch", Text = $"Fixture layer {at + 1}", Clickable = true, Checked = "unchecked"
                        });
                    }
                }
            }
            if (DrawerOpen)
            {
                // The backdrop darkens everything under the drawer and takes every touch outside it.
                for (var at = 0; at < picture.Length; at++)
                {
                    picture[at] = (byte)(picture[at] * 2 / 5);
                }
                var scrim = nodes.Count;
                nodes.Add(Node(scrim, Viewport) with
                {
                    Parent = 0, ClassName = "android.view.View", ViewId = "org.example:id/drawer_scrim", Clickable = true, DrawingOrder = 29
                });
                var drawer = nodes.Count;
                nodes.Add(Node(drawer, new(0, 0, 200, 500)) with
                {
                    Parent = 0, ClassName = "android.widget.LinearLayout", ViewId = "org.example:id/drawer_panel", DrawingOrder = 30
                });
                nodes.Add(Node(nodes.Count, new(0, 70, 200, 115)) with { Parent = drawer, Text = "Fixture drawer row", Clickable = true });
                Colour(picture, new(0, 0, 200, 500), 245, 245, 250);
                Colour(picture, new(10, 80, 190, 105), 60, 60, 200);
            }
            Rig.Publish(++_tree, nodes: nodes, at: _treeAt, accessibilityFocused: _headingFocused, layer: _headingFocused ? 2 : 0);
            Rig.Preview.Publish(1, ++_frame, 300, 500, picture, Started - 40_000_000);
        }
    }
}
