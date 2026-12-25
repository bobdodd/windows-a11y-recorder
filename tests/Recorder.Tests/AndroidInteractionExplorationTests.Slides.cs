using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Stage 2 change 5: every slide of a slide show is a child screen of the screen it is shown on. A show with Previous,
/// Pause and Next controls, whose second slide alone has a button inside the show's area, is investigated as its
/// screen, then each slide is shown with the controls the screen's own taps were seen to step it with and investigated
/// with the proposals inside the area only. The screen the slide's button opens is a child of that slide, and the show
/// is started again once its slides are done.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    [Fact]
    public async Task EverySlideIsInvestigatedAsAChildAndAScreenOnlyOneSlideOpensIsReachedThroughThatSlide()
    {
        var app = new SlideApp();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Publish };
        modes.Switched = _ => app.Publish();
        var service = app.Rig.Service(() => throw new InvalidOperationException());
        var testing = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            testing = true;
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
        var asked = 0;
        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) => Task.FromResult(SlideApp.Discover(snapshot)),
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
            (_, _) =>
            {
                asked++;
                app.Go("home");
                return Task.FromResult(true);
            }, app.Rig.Marker, null, TestContext.Current.CancellationToken));

        var graph = report.Graph!;
        var status = $"{report.Status} | {string.Join(" | ", report.Screens.Select(visit => $"{visit.Screen.Name}: " +
            (visit.Input?.Status ?? visit.InputUnavailable)))} | {string.Join(" | ", graph.Describe())} | " +
            string.Join(" | ", report.Screens[0].Input?.QuietWatch?.Items.SelectMany(item => item.SlideShow?.Lines ?? []) ?? []) + " ## " +
            string.Join(" | ", report.Screens[0].Input?.Findings.SelectMany(finding => finding.DirectTouch.Prepend(finding.Item.Label)) ?? []) + " ## " +
            string.Join(" | ", app.Taps);
        Assert.True(asked == 0, status);
        Assert.True(app.BackOnHome == 0, status);
        Assert.True(graph.Slides.Count == 3, status);
        var home = graph.Home;
        Assert.All(graph.Slides, slide => Assert.Same(home, slide.Parent));
        Assert.Equal(["Screen 1, slide show 1, slide 1", "Screen 1, slide show 1, slide 2", "Screen 1, slide show 1, slide 3"],
            graph.Slides.Select(slide => slide.Name).Order());
        Assert.True(graph.Slides.All(slide => slide.Progress == AndroidScreenProgress.Investigated), status);
        // Slides are not screens: the screens are home and the one the second slide's button opens.
        Assert.True(graph.Screens.Count == 2, status);
        var events = graph.Screens[1];
        var second = Assert.Single(graph.Slides, slide => slide.SlideNumber == app.SecondSlideNumber(slide));
        Assert.True(ReferenceEquals(events.FoundBy?.From, second), status);
        Assert.True(events.Progress == AndroidScreenProgress.Investigated, status);
        // Once when the slide's tap found it, and once on the route there, which showed the slide first.
        Assert.True(app.Joins == 2, status);
        // Only the second slide's own button was tapped on it: the controls outside the area belong to home.
        var visit = Assert.Single(report.Screens, entry => ReferenceEquals(entry.Screen, second));
        Assert.Equal(["See events"], visit.Discovery.Proposals!.Select(proposal => proposal.Label));
        Assert.Equal(3, visit.OutsideArea);
        Assert.All(report.Screens.Where(entry => entry.Screen.Relation == AndroidScreenRelation.Slide && !ReferenceEquals(entry.Screen, second)),
            entry => Assert.StartsWith("No targets found inside the slide show's area; the model's 3 proposals outside it belong to Screen 1.",
                entry.InputUnavailable, StringComparison.Ordinal));
        // Each slide inherits Screen 1's quiet watch rather than watching again, and says so once.
        var slideInputs = report.Screens.Where(entry => entry.Screen.Relation == AndroidScreenRelation.Slide && entry.Input is not null)
            .Select(entry => entry.Input!).ToArray();
        Assert.NotEmpty(slideInputs);
        Assert.All(slideInputs, input =>
        {
            Assert.Equal("Screen 1", input.QuietWatch?.InheritedFrom);
            Assert.Empty(input.QuietWatch!.Items);
            Assert.StartsWith("Not watched again: this slide is shown on Screen 1", input.QuietWatch.Summary, StringComparison.Ordinal);
        });
        Assert.Null(report.Screens[0].Input?.QuietWatch?.InheritedFrom);
        Assert.Contains(home.SlideShowNotes, line => line.StartsWith("Controls taken to step its slides, because Screen 1's direct tap " +
            "on each was followed within 1 s by a slide change", StringComparison.Ordinal) && line.Contains("\"Next slide\"", StringComparison.Ordinal));
        Assert.Contains(home.SlideShowNotes, line => line.StartsWith("When the recorder showed its slides, a tap on \"Next slide\" moved it to " +
            "another slide (observation from the picture)", StringComparison.Ordinal));
        Assert.Contains(home.SlideShowNotes, line => line.StartsWith("The recorder tapped \"Pause slides\" to stop it while its slides were " +
            "investigated, and its area then stayed still", StringComparison.Ordinal));
        Assert.Contains(home.SlideShowNotes, line => line.StartsWith("Once its slides were investigated, the recorder tapped \"Pause slides\" " +
            "again, and it moved again", StringComparison.Ordinal));
        Assert.False(app.Paused, status);
        Assert.Contains(graph.Hierarchy(), line => line.StartsWith("Screen 1 > Screen 1, slide show 1, slide ", StringComparison.Ordinal) &&
            line.Contains(" > Screen 2: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASlideOfAShowThatCannotBePausedIsWaitedForWhenItMovedOnWhileTheModelLookedAtIt()
    {
        // Run 130522: the model looked at each slide for about 7 s, so the show had moved on when the slide's investigation
        // started, and the slide's quiet watch, taken from Screen 1's, counted the show still since Screen 1's last look.
        // The show was taken to have stopped, and the slide's button was not waited for. Its quiet is counted from the
        // slide's start, so the recorder waits for the slide and tests the button. The show has no previous and next
        // controls, so only the show itself moves its slides.
        var app = new SlideApp(stepButtons: false) { PauseIgnored = true };
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Publish };
        modes.Switched = _ => app.Publish();
        var service = app.Rig.Service(() => throw new InvalidOperationException());
        var testing = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            testing = true;
            if (kind == AndroidInvestigationInput.Tap)
            {
                app.Tap(point);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                app.Phone + 10_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", app.Phone + 5_000_000)));
        // Before any input, phone time moves for the first 5 waits only, 2.5 s, so how many waits fit in the watch's 500 ms
        // on a busy machine does not change what the show did before Screen 1 was tested.
        var watched = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            app.Advance(testing ? 250_000_000 : ++watched <= 5 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });
        var looks = 0;
        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                // After Screen 1, the model takes 8 s to look at each screen it is shown, 4 turns of the show.
                if (looks++ > 0 && app.Current == "home")
                {
                    for (var step = 0; step < 16; step++)
                    {
                        app.Advance(500_000_000);
                    }
                }
                return Task.FromResult(SlideApp.Discover(snapshot));
            },
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
            (_, _) => Task.FromResult(true), app.Rig.Marker, null, TestContext.Current.CancellationToken));

        var graph = report.Graph!;
        var status = $"{report.Status} | {string.Join(" | ", report.Screens.Select(visit => $"{visit.Screen.Name}: " +
            (visit.Input?.Status ?? visit.InputUnavailable) + " :: " + string.Join(" / ", visit.Input?.Findings.SelectMany(finding =>
                finding.ExploreByTouch.Prepend(finding.Item.Label)) ?? [])))} | " + string.Join(" | ", graph.Home.SlideShowNotes) + " ## " +
            string.Join(" | ", app.Taps);
        var second = Assert.Single(graph.Slides, slide => slide.SlideNumber == app.SecondSlideNumber(slide));
        var visit = Assert.Single(report.Screens, entry => ReferenceEquals(entry.Screen, second) && entry.Input is not null);
        var events = Assert.Single(visit.Input!.Findings, finding => finding.Item.Label.Contains("See events", StringComparison.Ordinal));
        Assert.True(events.ExploreByTouch.Any(line => line.StartsWith("The recorder waited ", StringComparison.Ordinal) &&
            line.Contains(", with no input, for the slide or page that holds it to be shown again before testing it", StringComparison.Ordinal)),
            status);
        Assert.True(events.ExploreOutcome != AndroidReachOutcome.NotRun, status);
    }

    [Fact]
    public async Task ASlideWhoseTurnSendsNoTreeIsMatchedToATreeReadAgainWhileItIsStill()
    {
        // Run 115204: a pager's turn sent one content change as it started and none at its end, so the tree kept the slide
        // before and the second slide's own button was missed. The tree is read again while the area is still on a slide.
        var app = new SlideApp { StaleTrees = true };
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Publish };
        modes.Switched = _ => app.Publish();
        var service = app.Rig.Service(() => throw new InvalidOperationException());
        var testing = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            testing = true;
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
        var requests = 0;
        service.ConfigureTreeRequests(_ =>
        {
            requests++;
            app.Publish();
            return Task.CompletedTask;
        });
        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) => Task.FromResult(SlideApp.Discover(snapshot)),
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
            (_, _) => Task.FromResult(true), app.Rig.Marker, null, TestContext.Current.CancellationToken));

        var graph = report.Graph!;
        var status = $"{report.Status} | {string.Join(" | ", report.Screens.Select(visit => $"{visit.Screen.Name}: " +
            (visit.Input?.Status ?? visit.InputUnavailable)))} | {string.Join(" | ", graph.Describe())} | " +
            string.Join(" | ", graph.Home.SlideShowNotes) + " ## " + string.Join(" | ", app.Taps);
        Assert.True(requests > 0, status);
        Assert.True(graph.Slides.Count == 3, status);
        var second = Assert.Single(graph.Slides, slide => slide.SlideNumber == app.SecondSlideNumber(slide));
        var visit = Assert.Single(report.Screens, entry => ReferenceEquals(entry.Screen, second));
        Assert.True(visit.Discovery.Proposals?.Select(proposal => proposal.Label).SequenceEqual(["See events"]) == true, status);
        Assert.True(graph.Screens.Count == 2 && ReferenceEquals(graph.Screens[1].FoundBy?.From, second), status);
        Assert.All(report.Screens.Where(entry => entry.Screen.Relation == AndroidScreenRelation.Slide && !ReferenceEquals(entry.Screen, second)),
            entry => Assert.StartsWith("No targets found inside the slide show's area", entry.InputUnavailable, StringComparison.Ordinal));
    }

    [Fact]
    public async Task APauseTapAndroidReportsOnAnotherViewStillHoldsTheShowAndTheShowIsStartedAgain()
    {
        // The click is reported on the row holding the three controls, without words, while the tap did stop the show.
        var app = new SlideApp { PauseClickSource = Node(6, new(15, 395, 285, 445)) with { Parent = 0, ClassName = "android.widget.LinearLayout" } };
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Publish };
        modes.Switched = _ => app.Publish();
        var service = app.Rig.Service(() => throw new InvalidOperationException());
        var testing = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            testing = true;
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
            (_, _) => Task.FromResult(true), app.Rig.Marker, null, TestContext.Current.CancellationToken));

        var home = report.Graph!.Home;
        var status = string.Join(" | ", home.SlideShowNotes);
        Assert.Contains(home.SlideShowNotes, line => line.StartsWith("The tap meant for \"Pause slides\" was sent, but Android reported a click " +
            "on another control", StringComparison.Ordinal));
        Assert.Contains(home.SlideShowNotes, line => line.StartsWith("The recorder tapped \"Pause slides\" to stop it while its slides were " +
            "investigated, and its area then stayed still", StringComparison.Ordinal) &&
            line.Contains("Android's click was not tied to that control", StringComparison.Ordinal));
        Assert.Contains(home.SlideShowNotes, line => line.StartsWith("Once its slides were investigated, the recorder tapped \"Pause slides\" " +
            "again, and it moved again", StringComparison.Ordinal));
        // The show is left moving, as it was found.
        Assert.False(app.Paused, status);
    }

    /// <summary>
    /// Runs Explore app on <paramref name="app"/>, with <paramref name="slides"/> called as the slides of its show start
    /// to be investigated, and returns the report and a status line for failures.
    /// </summary>
    private static async Task<(AndroidAppExplorationReport Report, string Status)> ExploreSlideAppAsync(SlideApp app, Action slides,
        Action<string>? marked = null, Action<bool>? switched = null)
    {
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Publish };
        modes.Switched = on =>
        {
            switched?.Invoke(on);
            app.Publish();
        };
        var service = app.Rig.Service(() => throw new InvalidOperationException());
        var testing = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            testing = true;
            if (kind == AndroidInvestigationInput.Tap)
            {
                app.Tap(point);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                app.Phone + 10_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", app.Phone + 5_000_000)));
        // Before any input, phone time moves 500 ms for each of the first 26 waits only, 13 s, enough for the show's own
        // timing to be learned. Those waits do not hold real time, and the watch lasts 1.5 s, so all 26 fit however busy
        // the machine is, and what the show did before Screen 1 was tested is the same in every run.
        var watched = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(1500), async token =>
        {
            if (!testing && watched < 26)
            {
                watched++;
                app.Advance(500_000_000);
                await Task.Yield();
                return;
            }
            app.Advance(testing ? 250_000_000 : 0);
            await Task.Delay(15, token);
        });
        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) => Task.FromResult(SlideApp.Discover(snapshot)),
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
            (_, _) => Task.FromResult(true), marker =>
            {
                if (marker.Contains("investigating the 3 slides of", StringComparison.Ordinal))
                {
                    slides();
                }
                marked?.Invoke(marker);
                return app.Rig.Marker(marker);
            }, null, TestContext.Current.CancellationToken));
        var status = $"{report.Status} | {string.Join(" | ", report.Graph!.Home.SlideShowNotes)} ## {string.Join(" | ", app.Taps)}";
        return (report, status);
    }

    /// <summary>
    /// Run 211916: on Screen 1 a control's tap was followed by a change in the show's area, so it was taken to step the
    /// show, but in the slide run it did not step it. The show could not be paused and moved by itself; the first tap's
    /// change was the show's own move, 1.9 s after the tap, before the recorder had seen when the show last moved, and it
    /// was credited to the tap. Here the show has no pause control and moves by itself every 2 s, and once its slides are
    /// shown the step controls no longer step it: no tap is credited with its moves, the report does not say the controls
    /// stepped it, and a control left unclear is tapped again once the slides are investigated.
    /// </summary>
    [Fact]
    public async Task AShowsOwnMoveAfterATapInTheSlideRunIsNotCreditedToTheTap()
    {
        var app = new SlideApp(pause: false);
        // As the slide run starts, the show has just moved by itself to its second slide, unseen, so its next own move
        // comes within 1 s of the recorder's first tap to bring back the first slide.
        var (report, status) = await ExploreSlideAppAsync(app, () =>
        {
            app.StepsIgnored = true;
            app.MovedBefore(1, 1_000_000_000);
        });

        var notes = report.Graph!.Home.SlideShowNotes;
        Assert.True(notes.Any(line => line.StartsWith("Controls taken to step its slides, because Screen 1's direct tap on each was " +
            "followed within 1 s by a slide change", StringComparison.Ordinal)), status);
        Assert.False(notes.Any(line => line.Contains("moved it to another slide (observation", StringComparison.Ordinal)), status);
        Assert.False(notes.Any(line => line.Contains("The recorder showed slides with", StringComparison.Ordinal)), status);
        // The first tap's change came before the recorder had seen the show move, so it is unclear, not the tap's.
        Assert.True(notes.Any(line => line.StartsWith("After a tap on \"Previous slide\", its area changed before the recorder had seen " +
            "when the show last moved", StringComparison.Ordinal)), status);
        Assert.True(report.Graph.Slides.All(slide => slide.Progress == AndroidScreenProgress.Investigated), status);
        // "Next slide" was left unclear while the slides were shown, so once they were investigated it was tapped again,
        // just after the show's own move; that tap changed nothing, and both controls are said not to step the show.
        Assert.Contains("A tap on \"Next slide\" changed nothing in its area within 1.0 s after the tap, so it was not used again to step " +
            "the slides (observation from the picture).", notes);
        Assert.True(notes.Any(line => line.StartsWith("Once its slides were investigated, the recorder tapped \"Next slide\"",
            StringComparison.Ordinal)), status);
        Assert.Contains("When the recorder showed its slides, or tapped its step controls once they were investigated, \"Previous slide\" " +
            "and \"Next slide\" were not seen to move it to another slide, so not taken to step it, as noted below.", notes);
    }

    /// <summary>
    /// Run 111122: a pager that could not be paused came round by itself to each slide while the recorder got ready to
    /// look at it, so no slide needed a step tap, and whether its previous and next controls step it was left unconfirmed.
    /// Here the show has no pause control and, as each slide's turn comes, has just moved by itself to that slide, so no
    /// step tap is sent while the slides are shown. Once they are investigated, each step control is tapped just after
    /// the show's own move, and the report says both moved it to another slide.
    /// </summary>
    [Fact]
    public async Task StepControlsThatNoSlideOfAFreeMovingShowNeededAreTappedOnceItsSlidesAreInvestigated()
    {
        var app = new SlideApp(pause: false);
        var next = 0;
        var armed = false;
        var (report, status) = await ExploreSlideAppAsync(app, () => app.MovedBefore(next++, 0), marker =>
            {
                // Between one slide's testing and the next slide's showing, the show is due to move.
                armed = next > 0 && (marker.Contains(": investigating Screen 1, slide show 1, slide ", StringComparison.Ordinal) ||
                    (marker.StartsWith("Recorder screen investigation ", StringComparison.Ordinal) ?
                        marker.Contains(": ended.", StringComparison.Ordinal) : armed));
            },
            on =>
            {
                // As TalkBack is turned off before the next slide is shown, the show moves by itself to that slide.
                if (!on && armed && next < 3)
                {
                    armed = false;
                    app.MovedBefore(next++, 0);
                }
            });

        var notes = report.Graph!.Home.SlideShowNotes;
        Assert.True(report.Graph.Slides.All(slide => slide.Progress == AndroidScreenProgress.Investigated), status);
        Assert.True(notes.Any(line => line.StartsWith("Once its slides were investigated, the recorder tapped \"Previous slide\" to check " +
            "whether it steps them", StringComparison.Ordinal)), status);
        Assert.True(notes.Any(line => line.StartsWith("Once its slides were investigated, the recorder tapped \"Next slide\" to check " +
            "whether it steps them", StringComparison.Ordinal)), status);
        Assert.Contains("When the recorder showed its slides, or tapped its step controls once they were investigated, a tap on " +
            "\"Previous slide\" and \"Next slide\" moved it to another slide (observation from the picture).", notes);
        Assert.False(notes.Any(line => line.Contains("was not confirmed", StringComparison.Ordinal)), status);
        Assert.False(notes.Any(line => line.Contains("would move it anyway", StringComparison.Ordinal)), status);
    }

    /// <summary>
    /// Run 211916: a focus highlight inside the show's area, and its clearing by a tap, repainted a quarter of the area,
    /// which was taken as the show moving. Here, once the slides are shown, a tap on a step control only tints part of the
    /// area for 0.5 s, as a press or focus highlight, and the show, held by its pause control, stays on its slide: the
    /// change is not a step, the control is not used again, and the report does not say it stepped the show.
    /// </summary>
    [Fact]
    public async Task ATapThatOnlyTintsTheShowsAreaIsNotAStep()
    {
        var app = new SlideApp();
        var (report, status) = await ExploreSlideAppAsync(app, () => app.StepsTint = true);

        var notes = report.Graph!.Home.SlideShowNotes;
        Assert.True(notes.Any(line => line.Contains("its area changed but then showed the same slide as before, so it was not used " +
            "again to step the slides", StringComparison.Ordinal)), status);
        Assert.False(notes.Any(line => line.Contains("moved it to another slide (observation", StringComparison.Ordinal)), status);
        Assert.True(notes.Any(line => line.Contains("not seen to move it to another slide, so not taken to step it", StringComparison.Ordinal)),
            status);
        Assert.True(report.Graph.Slides.All(slide => slide.Progress == AndroidScreenProgress.Investigated), status);
    }

    [Fact]
    public void OnlyTheProposalsWhoseCentreIsInsideTheSlideAreaAreKeptForASlide()
    {
        var frame = new AndroidLivePreviewFrame(1, 300, 500, Paint()) { PhoneNanoseconds = Started };
        var inside = Node(1, new(100, 330, 200, 370)) with { Text = "See events", Clickable = true };
        var below = Node(2, new(100, 400, 200, 440)) with { Text = "Pause slides", Clickable = true };
        // Straddling the area's edge with its centre outside, as a control drawn just below the slides is.
        var edge = Node(3, new(20, 380, 90, 440)) with { Text = "Previous slide", Clickable = true };
        var found = new AndroidScreenDiscovery([Proposal(below.Text, below.Bounds), Proposal(inside.Text, inside.Bounds),
            Proposal(edge.Text, edge.Bounds)], new("Fixture tree", [Match(below), Match(inside), Match(edge)]), null);
        var (discovery, outside) = AndroidInteractionExploration.InsideArea(found, frame, new(15, 260, 285, 390));
        Assert.Equal(2, outside);
        Assert.Equal(["See events"], discovery.Proposals!.Select(proposal => proposal.Label));
        Assert.Equal(["See events"], discovery.Tree!.Matches.Select(match => match.Candidates[0].Item.Label));
    }

    [Fact]
    public void TheSlideShownIsTheKeptPictureItMatchesClearlyAndAnUnclearPictureIsNone()
    {
        var area = new AndroidNodeBounds(15, 260, 285, 390);
        AndroidLivePreviewFrame Slide(byte r, byte g, byte b)
        {
            var picture = Paint();
            Colour(picture, area, r, g, b);
            return new(1, 300, 500, picture) { PhoneNanoseconds = Started };
        }
        var kept = new[] { Slide(30, 90, 170), Slide(40, 125, 50), Slide(105, 30, 155) };
        var pictures = kept.Select(frame => (AndroidLivePreviewFrame?)AndroidInvestigationPictures.Pixels(frame, area)).ToArray();
        Assert.Equal(1, AndroidSlideShow.ShownSlide(Slide(40, 125, 50), area, pictures));
        Assert.Equal(2, AndroidSlideShow.ShownSlide(Slide(105, 30, 155), area, pictures));
        // A slide part way through a cross-fade is like none of them clearly.
        Assert.Null(AndroidSlideShow.ShownSlide(Slide(200, 200, 0), area, pictures));
        Assert.Equal(0, AndroidSlideShow.Differs(pictures[0]!, pictures[0]!));
        Assert.Equal(1, AndroidSlideShow.Differs(pictures[0]!, pictures[1]!));
    }

    [Fact]
    public void APauseControlWhoseWordsChangeWhenTappedIsFoundAgainAtTheSamePlace()
    {
        var rig = new Rig();
        var play = Node(1, new(100, 400, 200, 440)) with { Text = "Play slides", Clickable = true, ClassName = "android.widget.Button",
            ViewId = "fixture:id/pause" };
        rig.Publish(2, nodes: [Node(0, Viewport), play]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var snapshot = service.Capture()!;
        var pause = new AndroidNavigationControl("Pause slides", play.Bounds)
        {
            ClassName = "android.widget.Button", ViewId = "fixture:id/pause", Text = "Pause slides"
        };
        Assert.Null(AndroidInteractionExploration.Locate(snapshot, pause));
        Assert.Equal(play.Bounds, AndroidInteractionExploration.LocateShowControl(snapshot, pause));
        Assert.Null(AndroidInteractionExploration.LocateShowControl(snapshot, pause with { Box = new(100, 300, 200, 340) }));
        // Tapped at the model's box, which lies just inside the button, as on a phone.
        var tapped = new AndroidNodeBounds(103, 402, 197, 438);
        Assert.Equal(tapped, AndroidInteractionExploration.LocateShowControl(snapshot, pause with { Box = tapped }));
        // A box reaching outside the button is not where it is.
        Assert.Null(AndroidInteractionExploration.LocateShowControl(snapshot, pause with { Box = new(103, 402, 210, 438) }));
    }

    /// <summary>
    /// One screen with a slide show of 3 slides that moves every 2 s, with Previous, Pause and Next below it, as the
    /// Dynamic Fixture's carousel; the second slide has a button inside the slides that opens another screen.
    /// </summary>
    private sealed class SlideApp
    {
        public readonly Rig Rig = new();
        private static readonly AndroidNodeBounds CardBox = new(15, 260, 285, 390);
        private static readonly byte[][] Shades = [[30, 90, 170], [40, 125, 50], [105, 30, 155]];
        private static readonly string[] Names = ["Morning offers", "Weekend events", "New arrivals"];
        private readonly AndroidTreeNode _card = Node(1, CardBox) with { Parent = 0, ClassName = "android.widget.TextView" };
        private readonly AndroidTreeNode _join = Button(2, new(100, 330, 200, 370), "See events", "join");
        private readonly AndroidTreeNode _previous = Button(3, new(20, 400, 90, 440), "Previous slide", "previous");
        private readonly AndroidTreeNode _pause = Button(4, new(100, 400, 200, 440), "Pause slides", "pause");
        private readonly AndroidTreeNode _next = Button(5, new(210, 400, 280, 440), "Next slide", "next");
        public long Phone = Started - 50_000_000;
        public int Slide;
        public bool Paused;
        public string Current { get; private set; } = "home";
        public int BackOnHome { get; private set; }
        private int? _pending;
        private long _lastSlide = Started - 50_000_000;
        private ulong _frame = 1;
        private long _tree = 1;

        /// <param name="stepButtons">When false, the show has no previous and next controls, as a show that only moves on by itself.</param>
        /// <param name="pause">When false, the show has no pause control, as a show that cannot be stopped.</param>
        public SlideApp(bool stepButtons = true, bool pause = true)
        {
            StepButtons = stepButtons;
            NoPause = !pause;
            Publish();
        }

        private static AndroidTreeNode Button(int index, AndroidNodeBounds box, string text, string id) => Node(index, box) with
        {
            Parent = 0, Text = text, Clickable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/" + id
        };

        /// <summary>The 1-based number of the slide named "Weekend events", the one with the button, in the show's own order.</summary>
        public int SecondSlideNumber(AndroidScreenNode slide) =>
            slide.SlidePicture is { } picture && Matches(picture, 1) ? slide.SlideNumber : -1;

        private static bool Matches(AndroidLivePreviewFrame picture, int slide)
        {
            var pos = (picture.Height / 2 * picture.Width + picture.Width / 2) * 3;
            var rgb = picture.Rgb.Span;
            return rgb[pos] == Shades[slide][0] && rgb[pos + 1] == Shades[slide][1];
        }

        public void Go(string screen)
        {
            Current = screen;
            Publish();
        }

        public void Publish()
        {
            if (Current == "home")
            {
                AndroidTreeNode[] nodes = [Node(0, Viewport), _card with { Text = $"Slide {Slide + 1} of 3: {Names[Slide]}" },
                    .. Slide == 1 ? [_join] : Array.Empty<AndroidTreeNode>(), .. StepButtons ? [_previous] : Array.Empty<AndroidTreeNode>(),
                    .. NoPause ? Array.Empty<AndroidTreeNode>() : [_pause with { Text = Paused ? "Play slides" : "Pause slides" }],
                    .. StepButtons ? [_next] : Array.Empty<AndroidTreeNode>()];
                Rig.Publish(++_tree, nodes: nodes, at: Phone);
            }
            else
            {
                Rig.PublishWindows(++_tree, [App with
                {
                    Id = 12, Layer = 1, Active = true, Focused = true, TransitionTimeMilliseconds = 1,
                    Items = [Node(0, Viewport) with { WindowId = 12 }, Node(1, new(20, 40, 280, 90)) with
                        { WindowId = 12, Parent = 0, Text = "Events this weekend", ClassName = "android.widget.TextView" }]
                }]);
            }
            Show();
        }

        public void Advance(long nanoseconds)
        {
            Phone += nanoseconds;
            if (_pending is { } to)
            {
                _pending = null;
                Step(to);
            }
            else if (!Paused && Phone - _lastSlide >= Period)
            {
                Step((Slide + 1) % 3);
            }
            Show();
        }

        private void Step(int to)
        {
            _lastSlide = Phone;
            Slide = to;
            if (Current == "home" && StaleTrees)
            {
                // As a pager turning its page: one content change as the turn starts, read before the page moved, and
                // no event when it ends, so the companion's tree keeps the slide before until it is asked to read again.
                Rig.Event(AndroidTalkBackSignals.ContentChanged, _card, Phone, contentChanges: 2);
            }
            else if (Current == "home")
            {
                Publish();
                Rig.Event(AndroidTalkBackSignals.ContentChanged, _card, Phone, contentChanges: 2);
            }
        }

        public List<string> Taps { get; } = [];

        /// <summary>
        /// Puts the show on <paramref name="to"/> as if it had moved there by itself <paramref name="ago"/> phone
        /// nanoseconds before, unseen, so its own timing next moves it that much sooner than a full period from now.
        /// </summary>
        public void MovedBefore(int to, long ago)
        {
            Step(to);
            _lastSlide = Phone - ago;
            Show();
        }

        /// <summary>When set, a slide's turn sends no tree, as a pager whose turn ends with no Android event.</summary>
        public bool StaleTrees { get; init; }

        /// <summary>When set, the node Android reports the pause control's click on, as an app whose click handler sits on another view.</summary>
        public AndroidTreeNode? PauseClickSource { get; init; }
        public int Joins { get; private set; }

        /// <summary>When set, the pause control's tap is clicked but does not stop the show, as a show that cannot be paused.</summary>
        public bool PauseIgnored { get; set; }

        /// <summary>True when the show has no pause control, as a show that cannot be stopped.</summary>
        public bool NoPause { get; }

        /// <summary>How often the show moves by itself, in phone nanoseconds.</summary>
        public long Period { get; init; } = 2_000_000_000;

        private bool StepButtons { get; }

        /// <summary>When set, a tap on previous or next is clicked but does not step the show, as a control that does not step it.</summary>
        public bool StepsIgnored { get; set; }

        /// <summary>
        /// When set, a tap on previous or next does not step the show but tints part of its area for 0.5 s, as a press
        /// or focus highlight drawn inside the area.
        /// </summary>
        public bool StepsTint { get; set; }
        private long _tintUntil;

        public void Tap(AndroidInteractionPoint point)
        {
            Taps.Add($"{point.X},{point.Y}@{Phone / 1_000_000}");
            if (Current != "home")
            {
                return;
            }
            bool Hit(AndroidTreeNode node) => point.X >= node.Bounds.Left && point.X < node.Bounds.Right &&
                point.Y >= node.Bounds.Top && point.Y < node.Bounds.Bottom;
            if (NoPause && Hit(_pause))
            {
                return;
            }
            if (Hit(_pause) && PauseIgnored)
            {
                Rig.Event("TYPE_VIEW_CLICKED", _pause, Phone + 20_000_000);
            }
            else if (Hit(_pause))
            {
                Paused = !Paused;
                _lastSlide = Phone;
                Publish();
                // As Android does, the click is sent after the control's click handler ran, so it carries its new words.
                Rig.Event("TYPE_VIEW_CLICKED", PauseClickSource ?? (_pause with { Text = Paused ? "Play slides" : "Pause slides" }),
                    Phone + 20_000_000);
            }
            else if ((Hit(_previous) || Hit(_next)) && (StepsIgnored || StepsTint))
            {
                // Clicked, but the show is not stepped: at most the area is tinted for a moment, as a press or focus highlight.
                _tintUntil = StepsTint ? Phone + 500_000_000 : _tintUntil;
                Rig.Event("TYPE_VIEW_CLICKED", Hit(_previous) ? _previous : _next, Phone + 20_000_000);
                Show();
            }
            else if (Hit(_previous))
            {
                // The change shows from the next picture on, after the tap.
                _pending = (Slide + 2) % 3;
                Rig.Event("TYPE_VIEW_CLICKED", _previous, Phone + 20_000_000);
            }
            else if (Hit(_next))
            {
                _pending = (Slide + 1) % 3;
                Rig.Event("TYPE_VIEW_CLICKED", _next, Phone + 20_000_000);
            }
            else if (Slide == 1 && Hit(_join))
            {
                Joins++;
                Go("events");
            }
        }

        public void Back()
        {
            if (Current == "home")
            {
                BackOnHome++;
                return;
            }
            Go("home");
        }

        private void Show()
        {
            var picture = Paint();
            if (Current == "home")
            {
                Colour(picture, CardBox, Shades[Slide][0], Shades[Slide][1], Shades[Slide][2]);
                if (Slide == 1)
                {
                    Colour(picture, _join.Bounds, 250, 250, 250);
                }
                if (Phone < _tintUntil)
                {
                    Colour(picture, new(CardBox.Left, CardBox.Top, CardBox.Left + 130, CardBox.Top + 60), 120, 120, 120);
                }
            }
            else
            {
                Colour(picture, Viewport, 90, 90, 90);
            }
            Rig.Preview.Publish(1, ++_frame, 300, 500, picture, Phone);
        }

        public static AndroidScreenDiscovery Discover(AndroidInteractionSnapshot snapshot)
        {
            var buttons = snapshot.App.Items!.Nodes.Where(node => node.Clickable).ToArray();
            // A model's box lies a little inside the control's bounds, as on a phone, not on them.
            return new(buttons.Select(node => Proposal(node.Text, new(node.Bounds.Left + 3, node.Bounds.Top + 2, node.Bounds.Right - 3,
                    node.Bounds.Bottom - 2))).ToArray(),
                new("Fixture tree", buttons.Select(Match).ToArray()), null);
        }
    }
}
