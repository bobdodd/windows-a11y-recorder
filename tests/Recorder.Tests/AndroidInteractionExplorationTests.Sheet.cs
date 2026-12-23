using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// A screen whose layout changes when TalkBack brings a view on screen: a page that fills the window holds a map and a
// panel below it, as a bottom sheet over a map does, and when a TalkBack swipe moves focus into the panel's list, which
// runs on under the screen's lower edge, TalkBack asks the app to bring the list on screen and the app slides the panel
// up, with Android's content change events and no scroll event. Mapping could not move the page, so it found no change
// of layout to undo. When the swipe or Tab key moved focus to an item inside the panel, with its focus event, the move
// showed that item and testing follows it; with no focus event from the input, the move is a stop.
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public async Task ALayoutChangeWithNoScrollEventStopsTestingAtTheInputThatCausedItAndIsMovedBackWithoutTheTester()
    {
        var panel = new SlidingPanel { WholeWindow = true, Fixed = true, OpenButton = "Options" };
        var actions = new List<TalkBackNodeAction>();

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                // TalkBack's focus reaches the list, which is not wholly on screen: TalkBack asks the app to bring it on
                // screen, and the app slides the panel up as its layout, with no scroll event.
                // Timed well after the swipe, as TalkBack logs it after the gesture.
                actions.Add(new(Started / 1000 + 1_000_000_000, "ACTION_SHOW_ON_SCREEN", true, "android.widget.FrameLayout",
                    "org.example:id/panel"));
                panel.Fixed = false;
                panel.Slide(SlidingPanel.Full);
            }
        }, configure: service => service.ConfigureTalkBackActions(() => actions));

        var status = run.Report.Screens[0].Input!.Status;
        // B: the stop comes at the swipe that moved the content, names it, and quotes TalkBack's action from its log.
        Assert.Contains("The screen's layout changed with no scroll event: between tree", status, StringComparison.Ordinal);
        Assert.Contains("the content of the FrameLayout (view id panel) holding \"Nearby stops\"", status, StringComparison.Ordinal);
        Assert.Contains("190 pixels further up", status, StringComparison.Ordinal);
        Assert.Contains("TalkBack's log shows it asked the app to bring the FrameLayout (view id panel) on screen " +
            "(ACTION_SHOW_ON_SCREEN), which the app accepted (observation from TalkBack's log)", status, StringComparison.Ordinal);
        Assert.Contains("The last action before this stop was TalkBack swipe 1", status, StringComparison.Ordinal);
        Assert.DoesNotContain("picture changed", status, StringComparison.Ordinal);
        // No later swipe is sent, so none is credited to the screen.
        Assert.Equal(1, run.Swipes);
        // A: the content is moved back once, the screen found again, and the tester not asked.
        Assert.Empty(run.Asked);
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Contains(run.Markers, marker => marker.Contains("testing on Screen 1 stopped when the content of a container moved " +
            "within it (the content of the FrameLayout (view id panel)", StringComparison.Ordinal) &&
            marker.Contains("moving it back to where it was when testing began, as mapping does; this input is setup, not test evidence",
                StringComparison.Ordinal));
        Assert.Contains(run.Markers, marker => marker.Contains("the move back ended after", StringComparison.Ordinal) &&
            marker.Contains("The app is on Screen 1.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ALayoutChangeWithNoTalkBackActionInItsLogIsStillStoppedAtTheInputThatCausedIt()
    {
        // Without TalkBack's log, or with no action in it, the trees and events alone name the stop.
        var panel = new SlidingPanel { WholeWindow = true, Fixed = true, OpenButton = "Options" };

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                panel.Fixed = false;
                panel.Slide(SlidingPanel.Full);
            }
        });

        var status = run.Report.Screens[0].Input!.Status;
        Assert.Contains("The screen's layout changed with no scroll event", status, StringComparison.Ordinal);
        Assert.DoesNotContain("TalkBack's log shows", status, StringComparison.Ordinal);
        Assert.Contains("The last action before this stop was TalkBack swipe 1", status, StringComparison.Ordinal);
        Assert.Equal(1, run.Swipes);
        Assert.Empty(run.Asked);
        Assert.Equal(SlidingPanel.Half, panel.Top);
    }

    [Fact]
    public async Task APanelWhoseOwnBoxSlidesWithNoScrollEventIsStoppedAtTheInputThatMovedIt()
    {
        // The panel's own box slides up with its items, as a bottom sheet laid over a map does, rather than its content
        // moving within a box that stays: that is a change of layout too.
        var panel = new SlidingPanel();

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                panel.Slide(SlidingPanel.Full);
            }
        });

        var status = run.Report.Screens[0].Input!.Status;
        Assert.Contains("The screen's layout changed with no scroll event", status, StringComparison.Ordinal);
        Assert.Contains("190 pixels further up", status, StringComparison.Ordinal);
        Assert.Contains("The last action before this stop was TalkBack swipe 1", status, StringComparison.Ordinal);
        Assert.Equal(1, run.Swipes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APanelThatSlidesToShowTheItemFocusMovedToIsFollowedAndPutBackBeforeTheNextMethod(bool tab)
    {
        // The first swipe, or the first Tab key, moves focus to a row of the panel that is not wholly on screen, and the
        // app slides the panel up to show it, with no scroll event, as a bottom sheet does for anyone who moves focus there.
        var panel = new SlidingPanel();
        void Moved()
        {
            panel.Slide(SlidingPanel.Full);
            panel.FocusRow("Stop 5", input: tab);
        }

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (!tab && number == 1)
            {
                Moved();
            }
        }, tab: number =>
        {
            if (tab && number == 1)
            {
                Moved();
            }
        });

        var input = run.Report.Screens[0].Input!;
        // The pass is not stopped: it goes on from where the app put the content, and the next method runs.
        Assert.DoesNotContain("layout changed with no scroll event", input.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("Remaining input was not sent", input.Status, StringComparison.Ordinal);
        Assert.True(tab ? run.Tabs > 1 : run.Swipes > 1);
        Assert.True(run.Tabs > 0);
        Assert.True(run.Taps > 0);
        // The move is said, with what it rests on, and so is the move back before the next method.
        var input1 = tab ? "Tab 1 moved input focus" : "TalkBack swipe 1 (right) moved TalkBack's focus";
        Assert.Contains(input.ListScrolling, line => line.StartsWith(input1, StringComparison.Ordinal) &&
            line.Contains(" to Stop 5 (item) (event ", StringComparison.Ordinal) &&
            line.Contains("the content of the FrameLayout (view id panel)", StringComparison.Ordinal) &&
            line.Contains("190 pixels further up", StringComparison.Ordinal) &&
            line.Contains("(inference from the focus and the trees)", StringComparison.Ordinal));
        Assert.Contains(input.ListScrolling, line => line.StartsWith(tab ? "Before direct touch" : "Before keyboard testing",
            StringComparison.Ordinal) && line.Contains("moved the content back with", StringComparison.Ordinal) &&
            line.Contains("This input is setup, not test evidence.", StringComparison.Ordinal));
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Empty(run.Asked);
        // The pass ran to its end, so the screen is not left partly tested for it.
        Assert.Equal(AndroidScreenProgress.Investigated, run.Report.Graph!.Home!.Progress);
    }

    [Fact]
    public async Task APutBackWhoseDragBackLandedFurtherOffTriesTheDifferenceThatDragTaughtAndTestingGoesOn()
    {
        // As above, by swipe, and the drags that put the panel back fall short: 8 pixels down, 6 up, and 6 more when a
        // drag turns back from the way of the drag before it. The first drag back leaves the panel 8 pixels off, too
        // little to drag, so a drag away is sent, and the drag back after it, sent with the 8 that drags down taught, lands
        // 6 pixels off and teaches 14. A drag away and back with the 14 has not been tried, so it is sent, and the panel is
        // back exactly: testing goes on, rather than stopping 6 pixels off as if no drag could do better.
        var panel = new SlidingPanel();

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                panel.Slide(SlidingPanel.Full);
                panel.FocusRow("Stop 5", input: false);
                (panel.CarriesOnDownEach, panel.CarriesOnUpEach, panel.TurnShort) = ([-8], [-6], 6);
            }
        });

        var input = run.Report.Screens[0].Input!;
        Assert.DoesNotContain("Remaining input was not sent", input.Status, StringComparison.Ordinal);
        Assert.Contains(input.ListScrolling, line => line.StartsWith("Before keyboard testing", StringComparison.Ordinal) &&
            line.Contains("moved the content back with 5 setup inputs", StringComparison.Ordinal) &&
            line.Contains("Step 4, back to the screen as first seen: slow drag further from the start first, up 24 pixels, " +
                "for the start's items 6 pixels away", StringComparison.Ordinal));
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.True(run.Tabs > 0);
        Assert.Empty(run.Asked);
    }

    [Fact]
    public async Task APutBackThatLeavesTheContentAPixelOffMakesTheScreenAsItCameBackTheLayoutAndItsTapsAreSent()
    {
        // As above, by swipe, and each drag down falls 1 pixel short, so the drag that puts the panel back leaves its
        // items 1 pixel up of where they were: within the movement check's pixel, so the put-back is accepted. Each tap's
        // check matches the items by their bounds, so the screen as it came back is the layout from then on, with the
        // planned point moved with the panel, and the heading's tap is sent rather than skipped as not reverified.
        var panel = new SlidingPanel();

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                panel.Slide(SlidingPanel.Full);
                panel.FocusRow("Stop 5", input: false);
                panel.CarriesOnDownEach = [-1];
            }
        });

        var input = run.Report.Screens[0].Input!;
        Assert.DoesNotContain("Remaining input was not sent", input.Status, StringComparison.Ordinal);
        Assert.Equal(SlidingPanel.Half - 1, panel.Top);
        var touch = input.Findings.SelectMany(finding => finding.DirectTouch).ToArray();
        Assert.DoesNotContain(touch, line => line.Contains("could not be uniquely reverified", StringComparison.Ordinal) ||
            line.Contains("touch targets at this point changed", StringComparison.Ordinal));
        Assert.True(run.Taps > 0);
        Assert.Contains(input.ListScrolling, line => line.StartsWith("Before keyboard testing", StringComparison.Ordinal) &&
            line.Contains("moved the content back with", StringComparison.Ordinal));
        Assert.Contains(input.ListScrolling, line => line.StartsWith("After the move back before keyboard testing, tree ",
            StringComparison.Ordinal) && line.Contains("showed the items 1 pixel up of where they were when testing began " +
            "(observation from the tree)", StringComparison.Ordinal) &&
            line.Contains("later checks and inputs use the screen as it was then", StringComparison.Ordinal));
        Assert.Empty(run.Asked);
    }

    [Fact]
    public async Task APutBackWhoseDragsStopImprovingFewPixelsOffWithEveryItemOffAlikeGoesOnWithThePointsMoved()
    {
        // As above, by swipe, and the drags that put the panel back carry on 10, 25 and 5 pixels in turn, so the move back
        // stops as close as they land it, 5 pixels off. Every item that moved with the panel is off by the same 5 pixels and
        // every target in it is wholly on screen with nothing drawn over it, so testing goes on from there, with each
        // planned point moved with the panel, and the taps are sent rather than skipped.
        var panel = new SlidingPanel();

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                panel.Slide(SlidingPanel.Full);
                panel.FocusRow("Stop 5", input: false);
                (panel.CarriesOnDownEach, panel.CarriesOnUpEach) = ([10, 25, 5], [10, 25, 5]);
            }
        });

        var input = run.Report.Screens[0].Input!;
        var notes = string.Join(" | ", input.ListScrolling);
        Assert.True(!input.Status.Contains("Remaining input was not sent", StringComparison.Ordinal), input.Status + " | " + notes);
        Assert.True(Math.Abs(panel.Top - SlidingPanel.Half) > 2, $"top {panel.Top} | {notes}");
        Assert.Contains(input.ListScrolling, line => line.StartsWith("Before keyboard testing", StringComparison.Ordinal) &&
            line.Contains("the drags stopped improving with the items shown when testing began", StringComparison.Ordinal));
        Assert.Contains(input.ListScrolling, line => line.StartsWith("After the move back before keyboard testing, tree ",
            StringComparison.Ordinal) && line.Contains("to within 2 pixels, leaving out drawn content", StringComparison.Ordinal) &&
            line.Contains("each planned point in that container moved with it", StringComparison.Ordinal));
        var touch = input.Findings.SelectMany(finding => finding.DirectTouch).ToArray();
        Assert.DoesNotContain(touch, line => line.Contains("could not be uniquely reverified", StringComparison.Ordinal) ||
            line.Contains("touch targets at this point changed", StringComparison.Ordinal));
        Assert.True(run.Taps > 0);
        Assert.Empty(run.Asked);
    }

    [Fact]
    public async Task AClickAfterAPutBackLeftTheContentAFewPixelsOffIsCreditedToTheMatchedNodeWhereItIsNow()
    {
        // As above, the put-back stops 5 pixels off and testing goes on with the points moved. The tapped heading reports
        // its click from where it is now, which no node of the starting tree has, so the click is found in the tree read
        // just before the tap, where the matched node is that heading.
        var panel = new SlidingPanel { HeadingClicks = true };

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                panel.Slide(SlidingPanel.Full);
                panel.FocusRow("Stop 5", input: false);
                (panel.CarriesOnDownEach, panel.CarriesOnUpEach) = ([10, 25, 5], [10, 25, 5]);
            }
        }, tap: _ => panel.ClickHeading());

        var input = run.Report.Screens[0].Input!;
        Assert.True(Math.Abs(panel.Top - SlidingPanel.Half) > 2, $"top {panel.Top}");
        var finding = Assert.Single(input.Findings);
        var touch = string.Join(" | ", finding.DirectTouch);
        Assert.True(finding.TouchOutcome == AndroidTouchOutcome.Click, touch + " | " + input.Status);
        Assert.Contains("found in the tree read just before the tap (tree ", touch, StringComparison.Ordinal);
        Assert.DoesNotContain("not uniquely identified", touch, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AContainerInsideTheFollowedPanelThatMovesWithItIsNotTakenForAnotherChangeOfLayout(bool tab)
    {
        // The panel holds a sideways row of its own, which slides with the panel's content when the app moves the panel to
        // show the focused row. The row's own box moved with the content testing follows, so it is not a change of layout.
        var panel = new SlidingPanel { InnerRow = true };
        void Moved()
        {
            panel.Slide(SlidingPanel.Full);
            panel.FocusRow("Stop 4", input: tab);
        }

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (!tab && number == 1)
            {
                Moved();
            }
        }, tab: number =>
        {
            if (tab && number == 1)
            {
                Moved();
            }
        });

        var input = run.Report.Screens[0].Input!;
        Assert.DoesNotContain("layout changed with no scroll event", input.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("Remaining input was not sent", input.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("view id chips", input.Status, StringComparison.Ordinal);
        Assert.True(tab ? run.Tabs > 1 : run.Swipes > 1);
        Assert.Contains(input.ListScrolling, line => line.Contains(" to Stop 4 (item) (event ", StringComparison.Ordinal) &&
            line.Contains("the content of the FrameLayout (view id panel)", StringComparison.Ordinal));
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Equal(AndroidScreenProgress.Investigated, run.Report.Graph!.Home!.Progress);
    }

    [Theory]
    [InlineData("still")]
    [InlineData("distance")]
    [InlineData("floating")]
    [InlineData("words")]
    [InlineData("no later tree")]
    public async Task AScrollEventOfNoDistanceFromAViewCarriedInsideTheFollowedPanelIsJudgedOnItsOwnItems(string kind)
    {
        // Tab brings the panel up to show the focused row, and testing follows the panel's content. On the next Tab the
        // panel's own sideways row, carried with that content, reports a scroll. The row is judged on its own items, in the
        // tree the last check passed and in a fresh tree read after the event: with no distance and its chips where they
        // were, with the same words, it is the followed move, even with another view floating over its box; with a
        // distance, a chip's words changed, or no tree read after the event, it is a scroll of its own and testing stops.
        var panel = new SlidingPanel { InnerRow = true };
        var run = await ExploreStoppedAsync(panel, swipe: _ => { }, tab: number =>
        {
            if (number == 1)
            {
                panel.Slide(SlidingPanel.Full);
                panel.FocusRow("Stop 4", input: true);
            }
            else if (number == 2)
            {
                panel.FloatsOverRow = kind == "floating";
                panel.FirstChip = kind == "words" ? "Bus 2" : "Bus";
                var strip = new AndroidNodeBounds(0, panel.Top + 40, 300, panel.Top + 90);
                panel.Rig.Event("TYPE_VIEW_SCROLLED", Node(5, strip) with
                {
                    Parent = 3, ClassName = "androidx.recyclerview.widget.RecyclerView", ViewId = "org.example:id/chips", Scrollable = true
                }, panel.Now, itemCount: 2, toIndex: 0, scrollDeltaY: kind == "distance" ? 40 : 0);
            }
        }, configure: service =>
        {
            if (kind != "no later tree")
            {
                service.ConfigureTreeRequests(_ =>
                {
                    panel.ReadTree();
                    return Task.CompletedTask;
                });
            }
        });

        var input = run.Report.Screens[0].Input!;
        if (kind is "distance" or "words" or "no later tree")
        {
            Assert.True(input.Status.Contains("Android reported an app view scrolling (event ", StringComparison.Ordinal), input.Status);
            Assert.Equal(2, run.Tabs);
            return;
        }
        Assert.DoesNotContain("Android reported an app view scrolling", input.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("Remaining input was not sent", input.Status, StringComparison.Ordinal);
        Assert.True(run.Tabs > 2);
        Assert.Contains(input.ListScrolling, line =>
            line.Contains("came with no scroll distance from the RecyclerView (view id chips) inside the container testing follows",
                StringComparison.Ordinal) &&
            line.Contains($"its box had its top at y {SlidingPanel.Full + 40} and its left edge at x 0 in the tree the last check " +
                $"passed and at y {SlidingPanel.Full + 40} and x 0 in a tree read after the event, and each of its own 2 items shown " +
                "whole in both trees was where it had been within its box, with the same words", StringComparison.Ordinal));
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Equal(AndroidScreenProgress.Investigated, run.Report.Graph!.Home!.Progress);
    }

    [Fact]
    public async Task ASwipeWhoseFocusComesAfterTalkBackScrolledTheContainerIsFollowedOnceTheFocusEventArrives()
    {
        // TalkBack scrolls a container first and moves its focus once the scroll is done, so the tree that shows the
        // content moved can come before the focus event. The pass waits for the focus on a later tree and follows it.
        var panel = new SlidingPanel();
        var actions = new List<TalkBackNodeAction>();
        var focusLater = false;

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                actions.Add(new(panel.Now / 1000 + 1_000, "ACTION_SCROLL_FORWARD", true, "android.widget.FrameLayout",
                    "org.example:id/panel"));
                panel.Slide(SlidingPanel.Full);
                focusLater = true;
            }
        }, configure: service =>
        {
            service.ConfigureTalkBackActions(() => actions);
            service.ConfigureTreeRequests(_ =>
            {
                if (focusLater)
                {
                    focusLater = false;
                    panel.FocusRow("Stop 5");
                }
                return Task.CompletedTask;
            });
        });

        var input = run.Report.Screens[0].Input!;
        Assert.DoesNotContain("layout changed with no scroll event", input.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("Remaining input was not sent", input.Status, StringComparison.Ordinal);
        Assert.True(run.Swipes > 1);
        Assert.Contains(input.ListScrolling, line => line.StartsWith("TalkBack swipe 1 (right) moved TalkBack's focus to Stop 5 (item)",
            StringComparison.Ordinal) && line.Contains("TalkBack's log shows it asked the app to scroll the FrameLayout (view id panel) " +
            "(ACTION_SCROLL_FORWARD), which the app accepted", StringComparison.Ordinal));
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Equal(AndroidScreenProgress.Investigated, run.Report.Graph!.Home!.Progress);
    }

    [Fact]
    public async Task ASwipeAfterWhichTalkBackScrolledTheContainerAndMovedNoFocusIsTheSwipesResult()
    {
        // TalkBack scrolled the container itself, the app sent no scroll event, and over the rounds a fresh tree is given
        // Android reported no move of TalkBack's focus: the content moved and TalkBack read nothing new, as it would for
        // anyone. That is the swipe's result, listed for review, and the pass goes on with the move followed.
        var panel = new SlidingPanel();
        var actions = new List<TalkBackNodeAction>();
        var requests = 0;

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                actions.Add(new(panel.Now / 1000 + 1_000, "ACTION_SCROLL_FORWARD", true, "android.widget.FrameLayout",
                    "org.example:id/panel"));
                panel.Slide(SlidingPanel.Full);
            }
        }, configure: service =>
        {
            service.ConfigureTalkBackActions(() => actions);
            service.ConfigureTreeRequests(_ =>
            {
                requests++;
                return Task.CompletedTask;
            });
        });

        var input = run.Report.Screens[0].Input!;
        Assert.DoesNotContain("layout changed with no scroll event", input.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("Remaining input was not sent", input.Status, StringComparison.Ordinal);
        Assert.True(requests > 0);
        Assert.True(run.Swipes > 1);
        var unfocused = Assert.Single(input.UnfocusedScrolls);
        Assert.StartsWith("TalkBack swipe 1 (right) scrolled content but moved no focus: After the latest input, TalkBack's log shows " +
            "it asked the app to scroll the FrameLayout (view id panel) (ACTION_SCROLL_FORWARD), which the app accepted", unfocused,
            StringComparison.Ordinal);
        Assert.Contains("Android reported no scroll event from that container and no move of TalkBack's focus after the swipe",
            unfocused, StringComparison.Ordinal);
        Assert.Contains("it stayed on Nearby stops", unfocused, StringComparison.Ordinal);
        Assert.Contains(input.ListScrolling, line => line == unfocused);
        Assert.Contains("Swipe 1 (right) scrolled content but moved TalkBack's focus nowhere, so it reached no new stop; see " +
            AndroidInvestigationSummary.UnfocusedScrollGroup, input.Swipe, StringComparison.Ordinal);
        var summary = AndroidInvestigationSummary.Build([], null, input, null);
        Assert.Contains(summary.NeedsReview, group => group.Method == AndroidInvestigationSummary.UnfocusedScrollGroup &&
            group.Targets.SequenceEqual([unfocused]));
        // The recorder put the content back before the next method.
        Assert.Equal(SlidingPanel.Half, panel.Top);
        Assert.Equal(AndroidScreenProgress.Investigated, run.Report.Graph!.Home!.Progress);
    }

    [Fact]
    public async Task WhenTheSwipesOwnScrollLeftTheFocusOffScreenThatScrollAndNotContentThatMovesByItselfIsNamed()
    {
        // Swipe 1 scrolled the panel with no scroll event and no move of TalkBack's focus, and later swipes leave the focus
        // on no item, with nothing seen changing by itself by the quiet watch: the scroll of the pass's own swipe is named
        // as what took the focus away, not content that moves by itself.
        var panel = new SlidingPanel();
        var actions = new List<TalkBackNodeAction>();

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                actions.Add(new(panel.Now / 1000 + 1_000, "ACTION_SCROLL_FORWARD", true, "android.widget.FrameLayout",
                    "org.example:id/panel"));
                panel.Slide(SlidingPanel.Full);
            }
            else
            {
                panel.DropFocus();
            }
        }, configure: service =>
        {
            service.ConfigureTalkBackActions(() => actions);
            service.ConfigureTreeRequests(_ => Task.CompletedTask);
        });

        var input = run.Report.Screens[0].Input!;
        Assert.DoesNotContain("Remaining input was not sent", input.Status, StringComparison.Ordinal);
        Assert.Single(input.UnfocusedScrolls);
        Assert.Contains("and the swipe moved it nowhere", input.Swipe, StringComparison.Ordinal);
        Assert.Contains("The content swipe 1 scrolled with no scroll event (see " + AndroidInvestigationSummary.UnfocusedScrollGroup +
            ") had taken the focused item off the screen, so a swipe could not go on from it; the quiet watch saw nothing on this " +
            "screen changing by itself (inference from the events, the trees and the quiet watch).", input.Swipe, StringComparison.Ordinal);
        Assert.DoesNotContain("moves by itself", input.Swipe, StringComparison.Ordinal);
        Assert.DoesNotContain("changes by itself stopped", input.Swipe, StringComparison.Ordinal);
        Assert.Contains("Content that swipe 1 scrolled stopped the left swipes, so the recorder swiped right toward it from the start of " +
            "the screen", input.Swipe, StringComparison.Ordinal);
        var heading = Assert.Single(input.Findings);
        Assert.Equal(AndroidReachOutcome.NotRun, heading.SwipeOutcome);
        Assert.Equal(AndroidInteractionExploration.SwipeScrollGapReason(1), heading.SwipeReason);
    }

    [Fact]
    public async Task ASwipeAfterWhichTalkBackScrolledTheContainerAndMovedItsFocusElsewhereIsStillAStop()
    {
        // TalkBack's focus moved since the swipe, to the title outside the content that moved: the move did not show the
        // focused item and the swipe did not leave the focus where it was, so it is a stop at the swipe, as before.
        var panel = new SlidingPanel();
        var actions = new List<TalkBackNodeAction>();

        var run = await ExploreStoppedAsync(panel, swipe: number =>
        {
            if (number == 1)
            {
                actions.Add(new(panel.Now / 1000 + 1_000, "ACTION_SCROLL_FORWARD", true, "android.widget.FrameLayout",
                    "org.example:id/panel"));
                panel.Slide(SlidingPanel.Full);
                panel.FocusTitle();
            }
        }, configure: service =>
        {
            service.ConfigureTalkBackActions(() => actions);
            service.ConfigureTreeRequests(_ => Task.CompletedTask);
        });

        var input = run.Report.Screens[0].Input!;
        Assert.Contains("The screen's layout changed with no scroll event", input.Status, StringComparison.Ordinal);
        Assert.Contains("The last action before this stop was TalkBack swipe 1", input.Status, StringComparison.Ordinal);
        Assert.Equal(1, run.Swipes);
        Assert.Empty(input.UnfocusedScrolls);
    }

    [Fact]
    public void TalkBacksLogOfAnActionOnAViewIsRead()
    {
        var line = new TalkBackLogLine(1_671_934_000, 1, 2, "V", "TalkBack", "PerformActionUtils: perform action=16908342=ACTION_SHOW_ON_SCREEN " +
            "returns true with args=null on node=AccessibilityNodeInfoCompat  id=3097311  class=\"androidx.recyclerview.widget.RecyclerView\"  " +
            "package=\"org.example\"  viewIdResName=\"org.example:id/results\"  enabled  focusable  visible  for event=null");

        var action = TalkBackNodeAction.TryParse(line);

        Assert.NotNull(action);
        Assert.Equal("ACTION_SHOW_ON_SCREEN", action.Action);
        Assert.True(action.Accepted);
        Assert.True(action.Moves);
        Assert.Equal("androidx.recyclerview.widget.RecyclerView", action.ClassName);
        Assert.Equal("org.example:id/results", action.ViewId);
        Assert.Null(TalkBackNodeAction.TryParse(line with { Message = "SpeechControllerImpl: Speaking fragment text=\"x\"" }));
        Assert.False(TalkBackNodeAction.TryParse(line with { Message = line.Message.Replace("16908342=ACTION_SHOW_ON_SCREEN",
            "16=ACTION_CLICK", StringComparison.Ordinal) })!.Moves);
    }
}
