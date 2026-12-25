using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A return to a list's start that meets a step which moved the content some other way, as a sheet that slides up to fill
/// the screen and down again, ends there and says why, rather than ending the run; and any other error in the recorder
/// ends an exploration with its report still made, and is named in the recording.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public async Task AReturnToTheStartBeforeAVisitEndsAtAStepThatWasNotAScroll()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { ScrollEvents = true };
        var service = list.Build();
        await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        list.Move(600);
        list.LayoutAfter = 0;
        var moved = list.Offset;
        // The content goes on moving a moment after the step was judged, as a sheet still sliding does: the first wait for
        // the phone to settle is the step's own, the second is the return's, once it has ended.
        var settles = 0;
        list.Settled = _ =>
        {
            if (list.Offset != moved && ++settles == 2)
            {
                list.Move(100);
            }
        };

        var (current, steps) = await service.ToStartAsync(service.Capture()!, null, token);

        var step = Assert.Single(steps);
        Assert.True(step.Layout);
        Assert.Equal(2, settles);
        Assert.NotEqual(0, list.Offset);
        // The screen returned is the one left once it settled, for the caller's own checks.
        Assert.Equal(service.Capture()!.App.Items!.Nodes.Select(node => node.Text), current.App.Items!.Nodes.Select(node => node.Text));
    }

    [Fact]
    public async Task AReturnToTheStartOfTestingEndsAtAStepThatWasNotAScrollAndSaysWhy()
    {
        var list = new ScrollingList(items: 30) { ScrollEvents = true };

        var report = await ReturnFromLessThanAStepAsync(list, touchExploration: false, tested: () => list.LayoutAfter = 0,
            at: 0, tabMove: 600);

        var words = string.Join(" | ", report.ListScrolling.Append(report.Status));
        Assert.Contains("were not where they were (observation from the tree); the return stopped at step 1, which was taken as a " +
            "change of layout, not a scroll (observation from the events), so the recorder could not return to the start.", words,
            StringComparison.Ordinal);
        Assert.DoesNotContain("could not be completed", words, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReturnAfterTestingStoppedEndsAtAStepThatWasNotAScrollAndSaysWhy()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30) { ScrollEvents = true };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                list.Move(600);
                list.LayoutAfter = 0;
                list.Rig.Event("TYPE_VIEW_LONG_CLICKED", Node(3, new(100, 320, 200, 470)));
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map!, list.Rig.Marker, token);

        Assert.Contains("Android reported an unexpected action (TYPE_VIEW_LONG_CLICKED).", report.Status);
        Assert.Contains("After testing stopped, the recorder tried to scroll the mapped list back to the start with 1 input, but the items " +
            "shown at the start of testing were not where they were (observation from the tree); the return stopped at step 1, which was " +
            "taken as a change of layout, not a scroll (observation from the events). The exploration looks for the screen from where " +
            "the list was left.", report.Status);
        Assert.NotEqual(0, list.Offset);
    }

    [Fact]
    public async Task AnErrorInTheRecorderEndsTheExplorationWithItsReportAndNamesTheError()
    {
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"));
        app.Fails = screen => screen == "detail" ? new InvalidOperationException("Fixture fault.") : null;
        app.Show("home");

        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal("The exploration stopped at an error in the recorder (InvalidOperationException). No further input was requested. " +
            "This report covers the screens tested until then. The results of the screen being tested when it happened are not in it, " +
            "though its input is in the recording, and the navigation section lists it with the screens not yet investigated.", report.Status);
        Assert.Equal(AndroidScreenProgress.NotInvestigated, report.Graph!.Screens[1].Progress);
        Assert.Equal(["Screen 1"], report.Screens.Select(visit => visit.Screen.Name));
        Assert.Equal(["Screen 1", "Screen 2"], report.Graph!.Screens.Select(screen => screen.Name));
        var marker = Assert.Single(rig.Markers, marker => marker.Contains("stopped by an error in the recorder", StringComparison.Ordinal));
        Assert.Contains(": stopped by an error in the recorder: System.InvalidOperationException: Fixture fault, raised in Recorder.",
            marker, StringComparison.Ordinal);
        Assert.Contains(rig.Markers, marker => marker.EndsWith(": ended. 2 app screens and dialogs found, 1 investigated.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnErrorWhileASlideIsTestedLeavesTheSlideOutOfTheReportAndTheReportIsStillMade()
    {
        var app = new SlideApp();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Publish };
        modes.Switched = _ => app.Publish();
        var service = app.Rig.Service(() => throw new InvalidOperationException());
        var (testing, slides, onSlide) = (false, false, false);
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            testing = true;
            if (onSlide)
            {
                throw new InvalidOperationException("Fixture fault.");
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                app.Tap(point);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                app.Phone + 10_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", app.Phone + 5_000_000)));
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            app.Advance(testing ? 250_000_000 : 500_000_000);
            await Task.Delay(15, token);
        });

        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) => Task.FromResult(SlideApp.Discover(snapshot)),
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
            (_, _) =>
            {
                app.Go("home");
                return Task.FromResult(true);
            }, marker =>
            {
                // The fault comes with the first input of a slide's own testing.
                slides |= marker.Contains(": investigating Screen 1, slide show 1, slide ", StringComparison.Ordinal);
                onSlide |= slides && marker.StartsWith("Recorder screen investigation ", StringComparison.Ordinal) &&
                    marker.Contains(": started;", StringComparison.Ordinal);
                return app.Rig.Marker(marker);
            }, null, TestContext.Current.CancellationToken));

        var status = $"{report.Status} | {string.Join(" | ", report.Graph!.Describe())} ## {string.Join(" | ", app.Rig.Markers)}";
        Assert.True(report.Status.StartsWith("The exploration stopped at an error in the recorder (InvalidOperationException).",
            StringComparison.Ordinal), status);
        Assert.Contains(report.Screens, visit => visit.Screen.Name == "Screen 1");
        // The slide being tested when the error came is the last one said to be investigated before it.
        var tested = app.Rig.Markers.TakeWhile(marker => !marker.Contains("stopped by an error", StringComparison.Ordinal))
            .Last(marker => marker.Contains(": investigating Screen 1, slide show 1, slide ", StringComparison.Ordinal));
        var slide = Assert.Single(report.Graph.Slides, slide => tested.EndsWith($": investigating {slide.Name}.", StringComparison.Ordinal));
        Assert.True(slide.Progress == AndroidScreenProgress.NotInvestigated, status);
        Assert.DoesNotContain(report.Screens, visit => ReferenceEquals(visit.Screen, slide));
    }

    [Fact]
    public void AnErrorIsPutInWordsWithItsTypeMessageAndTheRecordersOwnMethods()
    {
        Exception? error = null, inAndroid = null;
        try
        {
            Throw(depth: 3);
        }
        catch (InvalidOperationException ex)
        {
            error = ex;
        }
        try
        {
            _ = Array.Empty<int>().First();
        }
        catch (InvalidOperationException ex)
        {
            inAndroid = ex;
        }

        const string test = "Recorder.Tests.AndroidInteractionExplorationTests.";
        // A method that called itself is named once.
        Assert.Equal($"System.InvalidOperationException: First line. Second line, raised in {test}Throw, called from " +
            $"{test}AnErrorIsPutInWordsWithItsTypeMessageAndTheRecordersOwnMethods.", AndroidInteractionExploration.FailureWords(error!));
        // Only the recorder's own methods are named: the library method that raised it is not.
        var words = AndroidInteractionExploration.FailureWords(inAndroid!);
        Assert.StartsWith("System.InvalidOperationException: ", words, StringComparison.Ordinal);
        Assert.EndsWith($", raised in {test}AnErrorIsPutInWordsWithItsTypeMessageAndTheRecordersOwnMethods.", words, StringComparison.Ordinal);
        Assert.DoesNotContain("System.Linq", words, StringComparison.Ordinal);
        Assert.Equal("System.InvalidOperationException: Not thrown.",
            AndroidInteractionExploration.FailureWords(new InvalidOperationException("Not thrown.")));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void Throw(int depth)
    {
        if (depth > 0)
        {
            Throw(depth - 1);
        }
        throw new InvalidOperationException("First line.\r\nSecond line.");
    }
}
