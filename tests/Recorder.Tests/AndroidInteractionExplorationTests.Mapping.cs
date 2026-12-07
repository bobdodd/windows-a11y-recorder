using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3, step 2 of docs/architecture/android-screen-understanding-plan.md: mapping a screen by scrolling its main
// container to its start, then to its end, then back, before it is tested. Each step is judged by what the trees show.
public sealed partial class AndroidInteractionExplorationTests
{
    private static readonly AndroidNodeBounds ListBox = new(0, 60, 300, 440);

    [Fact]
    public async Task ALongListIsMappedToItsEndAndBackToItsStart()
    {
        var list = new ScrollingList(items: 30);

        var (map, current) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        // 30 items of 50 pixels in a 380 pixel box: offsets 0, 380, 760 and the end at 1120.
        Assert.Equal(4, map.Segments.Count);
        Assert.Equal(0, map.Rewound);
        Assert.False(map.NoStart);
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
        Assert.Contains("Item 1", Texts(current));
        // At the top and at the end, Android refuses the action and the slow drag is tried and does not move.
        Assert.Equal(2, list.Drags.Count);
        Assert.All(map.Steps.Where(step => step.Method.StartsWith("slow drag", StringComparison.Ordinal)),
            step => Assert.Equal(AndroidScrollOutcome.AcceptedNotMoved, step.Outcome));
        Assert.Equal(3, map.Steps.Count(step => step.Purpose == "forward" && step.Moved));
        Assert.Equal(3, map.Steps.Count(step => step.Purpose == "back to the start" && step.Moved));
        Assert.Contains("Mapped in 4 segments", map.Summary);
        Assert.Contains("Mapping input is setup for testing, not test evidence.", map.Summary);
        Assert.Contains(map.Lines(), line => line.Contains("Android refused the action.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AContainerThatAcceptsTheActionButDoesNotMoveIsMappedByTheSlowDrag()
    {
        var list = new ScrollingList(items: 30) { Moves = false };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
        Assert.Contains(map.Steps, step => step.Method == "scroll action forward" && step.Outcome == AndroidScrollOutcome.AcceptedNotMoved);
        Assert.Contains(map.Steps, step => step.Method == "slow drag up" && step.Outcome == AndroidScrollOutcome.Scrolled);
        Assert.Contains(map.Steps, step => step.Method == "slow drag down" && step.Outcome == AndroidScrollOutcome.Scrolled);
        // The drag up moves the content up, and the drag down moves it down.
        Assert.Contains(map.Lines(), line => line.Contains("slow drag up.", StringComparison.Ordinal) &&
            line.Contains("matched items shifted 190 pixels up.", StringComparison.Ordinal));
        Assert.Contains(map.Lines(), line => line.Contains("slow drag down.", StringComparison.Ordinal) &&
            line.Contains("matched items shifted 190 pixels down.", StringComparison.Ordinal));
        Assert.DoesNotContain(map.Lines(), line => line.Contains("-", StringComparison.Ordinal));
        // The drag runs from three quarters to one quarter of the box, beside the button that sits in the middle.
        var (from, to) = list.Drags.First(drag => drag.From.Y > drag.To.Y);
        Assert.Equal((345, 155), (from.Y, to.Y));
        Assert.NotEqual(150, from.X);
    }

    [Fact]
    public async Task AListThatComesRoundEndsWhenAStepBringsItsItemsAgainInOrder()
    {
        var list = new ScrollingList(items: 1_000_000, labels: 12) { Offset = 12 * 50 * 1000 };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.CameRound, map.End);
        Assert.NotNull(map.List?.CameRoundAt);
        Assert.Contains("the list comes round to its start", map.Summary);
        Assert.Contains(map.List!.Lines(), line => line.StartsWith("The list came round", StringComparison.Ordinal));
        Assert.True(map.NoStart);
        Assert.Contains("no start was found", map.Summary);
        Assert.InRange(map.Steps.Count, 3, 20);
        Assert.True(map.BackAtStart);
    }

    [Fact]
    public async Task AScreenFirstSeenPartWayDownIsMappedFromItsStart()
    {
        var list = new ScrollingList(items: 30) { Offset = 760 };

        var (map, current) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.Equal(2, map.Rewound);
        Assert.False(map.NoStart);
        Assert.Equal(4, map.Segments.Count);
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
        Assert.Contains("Item 1", Texts(current));
        Assert.Contains("2 steps back reached its start", map.Summary);
    }

    [Fact]
    public async Task AScreenWithNothingThatScrollsIsNotMapped()
    {
        var list = new ScrollingList(items: 30) { Container = false };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.NoContainer, map.End);
        Assert.Empty(map.Steps);
        Assert.Equal((0, 0), (list.Actions, list.Drags.Count));
    }

    [Fact]
    public async Task MappingStopsWhenAnotherAppComesToTheFront()
    {
        var list = new ScrollingList(items: 30) { Before = (list, count) => { if (count == 3) list.Leave(); } };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LeftScreen, map.End);
        Assert.Contains("another app came to the front", map.Summary);
        Assert.Equal(3, list.Actions);
    }

    [Fact]
    public async Task MappingStopsOnPhysicalInput()
    {
        var list = new ScrollingList(items: 30) { Before = (list, count) => { if (count == 3) list.Rig.Input = new(1, Started, false); } };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.PhysicalInput, map.End);
        Assert.Equal(3, list.Actions);
    }

    [Fact]
    public async Task MappingStoppedByTheTesterIsReportedAsPartlyMapped()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var list = new ScrollingList(items: 30) { Before = (_, count) => { if (count == 3) stop.Cancel(); } };

        var (map, _) = await list.MapAsync(stop.Token);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.StoppedManually, map.End);
        Assert.Contains("partly mapped", map.Summary);
    }

    [Fact]
    public async Task WithoutScrollingConfiguredNothingIsMapped()
    {
        var list = new ScrollingList(items: 30);
        var service = list.Build(scrolling: false);

        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, TestContext.Current.CancellationToken);

        Assert.Null(map);
        Assert.Equal(0, list.Actions);
    }

    [Fact]
    public async Task AppExplorationMapsAScreenAndTestsItFromItsStart()
    {
        var list = new ScrollingList(items: 30) { Offset = 380 };
        var service = list.Build();
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started)),
            () => modes, _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
        var discovered = new List<IReadOnlyList<string>>();

        var report = await service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                discovered.Add(Texts(snapshot));
                return Task.FromResult(new AndroidScreenDiscovery([], null, null));
            },
            (_, _, _) => Task.FromResult<AndroidProposalTreeReport?>(null), (_, _) => Task.FromResult(false), list.Rig.Marker, null,
            TestContext.Current.CancellationToken);

        var visit = Assert.Single(report.Screens);
        Assert.NotNull(visit.Map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, visit.Map.End);
        Assert.Equal(1, visit.Map.Rewound);
        Assert.False(visit.MappingStopped);
        Assert.Contains("Item 1", Assert.Single(discovered));
        Assert.Contains(list.Rig.Markers, marker => marker.Contains("not test evidence", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0, -1793, 5, 0, "The content moved: 5 matched items shifted 1793 pixels up.")]
    [InlineData(0, 1793, 1, 0, "The content moved: 1 matched item shifted 1793 pixels down.")]
    [InlineData(-240, 0, 2, 0, "The content moved: 2 matched items shifted 240 pixels left.")]
    [InlineData(1, -3, 3, 0, "The content moved: 3 matched items shifted 1 pixel right and 3 pixels up.")]
    [InlineData(0, 0, 0, 1, "The content moved: 1 new item appeared and none of the earlier ones stayed.")]
    [InlineData(0, 0, 0, 18, "The content moved: 18 new items appeared and none of the earlier ones stayed.")]
    public void AStepSaysHowFarAndWhichWayTheContentMovedInPlainWords(int shiftX, int shiftY, int matched, int arrived, string expected)
    {
        var step = new AndroidMapStep("forward", "scroll action forward", "accepted", AndroidScrollOutcome.Scrolled,
            shiftX, shiftY, matched, arrived, 4, 5, true);
        var map = new AndroidScreenMap(AndroidMapEnd.ReachedEnd, "the main scrolling container (ScrollView)", [], [step]);

        Assert.Contains(expected, Assert.Single(map.Lines()));
    }

    // Stage 3, step 6: testing a mapped screen whose list input scrolls.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InputThatScrollsTheMappedListGoesOnAndTheListIsScrolledBackBeforeTheNextPass(bool stuck)
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.NotNull(map);
        Assert.True(map.Scrolls);
        Assert.Equal(0, list.Offset);
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                // The first key scrolls the list, as moving focus to an item past the bottom does.
                if (++tabs == 1)
                {
                    list.Move(200);
                    list.Stuck = stuck;
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.StartsWith("Tab 1 scrolled the mapped list (Android's scroll event ", Assert.Single(report.ListScrolling));
        Assert.DoesNotContain("Android reported an app view scrolling", report.Status);
        if (stuck)
        {
            Assert.Contains("the recorder could not return to the start", report.Status);
            Assert.Equal("Not run.", report.DirectTouch);
            Assert.Equal(200, list.Offset);
        }
        else
        {
            Assert.Equal("Investigation finished on the selected viewport.", report.Status);
            var note = Assert.Single(report.ListScrolling);
            Assert.Contains("Before direct touch, the recorder scrolled the mapped list back to the start with 1 input", note);
            Assert.EndsWith("not test evidence.", note);
            Assert.StartsWith("1 completed taps", report.DirectTouch);
            Assert.Equal(0, list.Offset);
        }
    }

    [Fact]
    public async Task OnAFeedJudgedToKeepLoadingTheTabPassEndsAtTheFirstItemMappingNeverSaw()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var (map, current) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.LoadsMore, map!.End);
        Assert.Equal(0, list.Offset);
        var tabs = 0;
        var modes = new ModeRig { OnTab = () => list.FocusOn(tabs++) };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        Assert.Contains("in an item of the mapped list that mapping never saw", report.Tab);
        Assert.Contains("so the pass ended there", report.Tab);
        // Every item the keys reached before it was one mapping saw, so the pass did not end early.
        Assert.True(tabs > 8, $"{tabs} keys");
        Assert.Contains("Before direct touch, the recorder scrolled the mapped list back", Assert.Single(report.ListScrolling));
        Assert.Equal(0, list.Offset);
    }

    [Fact]
    public async Task OnAFeedJudgedToKeepLoadingRightSwipesEndAtTheFirstItemMappingNeverSawAndLeftSwipesGoBack()
    {
        var token = TestContext.Current.CancellationToken;
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true, TalkBack = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "" }
        };
        var service = list.Build();
        var (map, _) = await service.MapAsync(service.Capture()!, null, "the screen", null, token);
        Assert.Equal(AndroidMapEnd.LoadsMore, map!.End);
        // TalkBack's focus starts on the first item.
        list.FocusOn(0);
        var current = service.Capture()!;
        var at = 0;
        var rights = 0;
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started)), () => modes, _ => Task.CompletedTask,
            (right, _, _) =>
            {
                rights += right ? 1 : 0;
                if (right || at > 0)
                {
                    list.FocusOn(at += right ? 1 : -1);
                }
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
            }, settleMotion: _ => Task.CompletedTask);
        var compare = current.App.Items!.Nodes.Single(node => node.Text == "Compare");
        var plan = AndroidProposalInputPlan.Build(current, [Proposal("Compare", compare.Bounds)], new("Fixture tree", [Match(compare)]));

        var report = await service.InvestigateMappedAsync(current, plan, map, list.Rig.Marker, token);

        Assert.Contains("in an item of the mapped list that mapping never saw", report.Swipe);
        Assert.Contains("Right swipes on from there would reach only more items of the kinds mapped already", report.Swipe);
        Assert.True(rights > 8, $"{rights} right swipes");
        // The left swipes went back to the first item, the starting focus.
        Assert.Equal(0, at);
        Assert.Equal("Investigation finished on the selected viewport.", report.Status);
        // The left swipes scrolled the list back themselves, so the recorder sent nothing more.
        var note = Assert.Single(report.ListScrolling);
        Assert.StartsWith("From TalkBack swipe ", note);
        Assert.Contains("Before the switch to TalkBack off, the items shown at the start of testing were back where they were, so the recorder " +
            "sent no input to scroll the list back", note);
        Assert.Equal(0, list.Offset);
    }

    // Stage 3, step 3: endless lists, by content pattern.
    private static readonly Func<int, string?> FeedKinds = item => (item % 3) switch { 0 => "story", 1 => "photo", _ => "tip" };

    [Fact]
    public async Task AFeedThatKeepsLoadingIsMappedUntilTheTreeAndTheModelAgree()
    {
        var list = new ScrollingList(items: 12)
        {
            More = 10, Kinds = FeedKinds, Rows = true,
            Ask = _ => new(null, "test model") { LoadsMore = true, Kinds = ["story", "photo", "tip"], After = "About this feed" }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.LoadsMore, map.End);
        Assert.NotNull(map.List);
        Assert.True(map.List.HasWords);
        Assert.NotEmpty(map.List.Growth);
        Assert.Contains(map.List.Growth, growth => growth.Contains("collection information for the container rose", StringComparison.Ordinal));
        var answer = Assert.Single(map.List.Answers);
        Assert.Equal(map.Segments.Count, answer.Segments);
        var question = Assert.Single(list.Questions);
        Assert.Equal(map.Segments.Count, question.Views);
        Assert.Contains("judged a list that loads more", map.Summary);
        Assert.Contains("(inference from the model)", map.Summary);
        Assert.Contains(map.List.Lines(), line => line.Contains("\"About this feed\"", StringComparison.Ordinal) &&
            line.Contains("review it by hand", StringComparison.Ordinal));
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
    }

    [Fact]
    public async Task WhenTheModelSaysAGrowingListEndsMappingGoesOnAndBothAreReported()
    {
        var list = new ScrollingList(items: 12)
        {
            More = 10, Limit = 52, Kinds = FeedKinds, Rows = true, ScrollEvents = true,
            Ask = _ => new(null, "test model") { LoadsMore = false }
        };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.True(map.Segments.Count > 4);
        // Asked again only once the map has doubled since the last question.
        Assert.Equal(list.Questions.Select(question => question.Views), map.List!.Answers.Select(answer => answer.Segments));
        Assert.True(list.Questions.Count >= 2);
        Assert.All(list.Questions.Zip(list.Questions.Skip(1)), pair => Assert.True(pair.Second.Views >= pair.First.Views * 2));
        Assert.Contains(map.List.Growth, growth => growth.Contains("scroll event", StringComparison.Ordinal));
        Assert.Contains(map.List.Lines(), line => line.Contains("it comes to an end (inference from the model)", StringComparison.Ordinal));
        Assert.True(map.BackAtStart);
    }

    [Fact]
    public async Task ALoadingRowThatGivesWayInPlaceIsGrowthAndMappingGoesOn()
    {
        var list = new ScrollingList(items: 12) { More = 10, Limit = 32, Kinds = FeedKinds };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.Contains(map.List!.Growth, growth => growth.Contains("\"Loading more\", gave way to new items", StringComparison.Ordinal));
        Assert.Contains(map.List.Lines(), line => line.Contains("no model question was available in this run", StringComparison.Ordinal));
        Assert.True(map.BackAtStart);
        Assert.Equal(0, list.Offset);
    }

    [Fact]
    public async Task AFixedListOfOneKindIsMappedToItsEndWithoutAskingTheModel()
    {
        var list = new ScrollingList(items: 30) { Ask = _ => throw new InvalidOperationException("The model is not asked.") };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.Empty(list.Questions);
        Assert.Empty(map.List!.Growth);
        Assert.Equal(1, map.List.Kinds);
        Assert.Equal(3, map.List.SameKindSteps);
        Assert.Contains(map.List.Lines(), line => line.Contains("3 steps brought only more items of kinds mapped already", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ItemsWithNoWordsCallForTheModelWhichIsAskedAgainEachTimeTheMapDoubles()
    {
        var list = new ScrollingList(items: 60) { Words = false, Ask = _ => new(null, null) { LoadsMore = null } };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.False(map.List!.HasWords);
        Assert.Equal([2, 4, 8], list.Questions.Select(question => question.Views));
        Assert.Contains(map.List.Lines(), line => line.Contains("have no words in the Android tree", StringComparison.Ordinal));
        Assert.Contains(map.List.Lines(), line => line.Contains("could not tell", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AModelQuestionThatFailsIsReportedAndMappingGoesOn()
    {
        var list = new ScrollingList(items: 30) { Words = false, Ask = _ => throw new HttpRequestException("no server") };

        var (map, _) = await list.MapAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.ReachedEnd, map.End);
        Assert.Contains(map.List!.Lines(), line => line.Contains("gave no usable answer: the model question failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnEndlessFeedWithNoModelIsMappedUntilStopAndSaysWhy()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var list = new ScrollingList(items: 12) { More = 10, Kinds = FeedKinds, Rows = true, Before = (_, count) => { if (count == 12) stop.Cancel(); } };

        var (map, _) = await list.MapAsync(stop.Token);

        Assert.NotNull(map);
        Assert.Equal(AndroidMapEnd.StoppedManually, map.End);
        Assert.Contains(map.List!.Lines(), line => line.Contains("no model question was available in this run", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{"loads_more":"yes","kinds":["story","photo post"],"after_list":"About this feed"}""", true, "story|photo post", "About this feed")]
    [InlineData("""{"loads_more":"no","kinds":[],"after_list":""}""", false, "", null)]
    [InlineData("""{"loads_more":"unclear","kinds":["card"],"after_list":"  "}""", null, "card", null)]
    public void TheModelsAnswerAboutAListIsRead(string content, bool? loadsMore, string kinds, string? after)
    {
        var answer = AndroidListAnswer.Parse(content, "test model");

        Assert.Null(answer.Problem);
        Assert.Equal(loadsMore, answer.LoadsMore);
        Assert.Equal(kinds.Length == 0 ? [] : kinds.Split('|'), answer.Kinds);
        Assert.Equal(after, answer.After);
        Assert.Equal("test model", answer.Model);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"loads_more":"maybe","kinds":[],"after_list":""}""")]
    [InlineData("""{"loads_more":true,"kinds":[],"after_list":""}""")]
    [InlineData("""{"loads_more":"yes","kinds":[""],"after_list":""}""")]
    [InlineData("""{"loads_more":"yes","kinds":[],"after_list":"","extra":1}""")]
    [InlineData("""{"loads_more":"yes","kinds":[]}""")]
    public void AnAnswerAboutAListOfAnyOtherFormIsNotUsed(string content)
    {
        var answer = AndroidListAnswer.Parse(content, "test model");

        Assert.Equal("the model did not return a usable answer", answer.Problem);
        Assert.Null(answer.LoadsMore);
    }

    [Fact]
    public void TheModelIsShownEverySegmentInOrderInOneSheet()
    {
        var views = Enumerable.Range(0, 5).Select(at =>
        {
            var rgb = new byte[160 * 120 * 3];
            Array.Fill(rgb, (byte)(at * 50));
            return new AndroidLivePreviewFrame((ulong)at, 160, 120, rgb);
        }).ToArray();

        var sheet = AndroidListWatch.Sheet(views);

        // Near square: 2 columns of 3 rows, left to right and then top to bottom, with grey gaps.
        Assert.Equal((5, 2), (sheet.Views, sheet.Columns));
        Assert.Equal((2 * 160 + 3 * 8, 3 * 120 + 4 * 8), (sheet.Sheet.Width, sheet.Sheet.Height));
        byte At(int x, int y) => sheet.Sheet.Rgb.Span[(y * sheet.Sheet.Width + x) * 3];
        Assert.Equal(128, At(0, 0));
        Assert.Equal([0, 50, 100, 150, 200], new[] { At(8, 8), At(176, 8), At(8, 136), At(176, 136), At(8, 264) });
        Assert.Equal(128, At(176, 264));
        var large = AndroidListWatch.Sheet(Enumerable.Repeat(views[0], 200).ToArray());
        Assert.Equal(200, large.Views);
        Assert.True(Math.Max(large.Sheet.Width, large.Sheet.Height) <= 1280);
    }

    // Fix for the f5aac07 phone run: a radio group cut by the bottom of the screen showed one choice, and once the step
    // brought all of it into view it was taken for a new item and the cut one for an item that gave way.
    [Fact]
    public void AGroupCutByTheEdgeIsNotTakenForAnItemThatGaveWay()
    {
        AndroidTreeNode[] Page(int shift, bool atEnd, params (string? Text, int Top, int Bottom, int Parent)[] rows)
        {
            var page = new AndroidNodeBounds(0, 0, 300, 500);
            var nodes = new List<AndroidTreeNode>
            {
                Node(0, Viewport),
                Node(1, page) with
                {
                    Parent = 0, ClassName = "android.widget.ScrollView", Scrollable = true,
                    Actions = [.. atEnd ? Array.Empty<AndroidNodeAction>() : [new AndroidNodeAction(AndroidScrollContainers.ScrollForwardId, null)],
                        new AndroidNodeAction(AndroidScrollContainers.ScrollBackwardId, null)]
                },
                Node(2, page) with { Parent = 1, ClassName = "android.widget.LinearLayout" },
            };
            foreach (var (text, top, bottom, parent) in rows)
            {
                var bounds = new AndroidNodeBounds(0, Math.Max(0, top - shift), 300, Math.Min(500, bottom - shift));
                nodes.Add(Node(nodes.Count, bounds) with
                {
                    Parent = parent, Text = text,
                    ClassName = text is null ? "android.widget.RadioGroup" : parent == 2 ? "android.widget.TextView" : "android.widget.RadioButton"
                });
            }
            return [.. nodes];
        }
        // Before the step only the first choice of the group is in view; after it the whole group is.
        var before = Page(0, false, ("Recent orders", 300, 380, 2), ("Delivery", 400, 440, 2), (null, 440, 590, 2),
            ("Standard delivery", 440, 490, 5));
        var after = Page(300, true, ("Recent orders", 300, 380, 2), ("Delivery", 400, 440, 2), (null, 440, 590, 2),
            ("Standard delivery", 440, 490, 5),
            ("Express delivery", 490, 540, 5), ("Collect in store", 540, 590, 5), ("Text size", 590, 640, 2));
        var target = AndroidScrollContainers.TargetOf(before, 1);
        var watch = new AndroidListWatch();

        var first = AndroidListWatch.Items(before, target);
        watch.Start(first, null);
        var finding = watch.Step(AndroidListWatch.Items(after, target), null, [], false, 2);

        Assert.True(first[^1].Cut);
        Assert.Equal("Standard delivery", first[^1].Text);
        // The list is at its end, so nothing is cut at the bottom; the heading that the top edge cuts is left out.
        Assert.Equal([true, false, false, false], AndroidListWatch.Items(after, target).Select(item => item.Cut));
        Assert.False(watch.Grew);
        Assert.Equal(2, finding.Fresh);
        Assert.Empty(watch.Findings([], null, null).Growth);
    }

    [Fact]
    public void AnItemAtTheEdgeIsWholeWhereTheContainerCannotScrollThatWay()
    {
        var box = new AndroidNodeBounds(0, 0, 300, 500);
        AndroidTreeNode[] Nodes(params int[] actions) =>
        [
            Node(0, Viewport),
            Node(1, box) with { Parent = 0, ClassName = "android.widget.ListView", Scrollable = true, Actions = [.. actions.Select(id => new AndroidNodeAction(id, null))] },
            Node(2, new(0, 0, 300, 100)) with { Parent = 1, Text = "First" },
            Node(3, new(0, 200, 300, 300)) with { Parent = 1, Text = "Middle" },
            Node(4, new(0, 400, 300, 500)) with { Parent = 1, Text = "Loading more" },
        ];
        bool[] Cuts(AndroidTreeNode[] nodes) => [.. AndroidListWatch.Items(nodes, AndroidScrollContainers.TargetOf(nodes, 1)).Select(item => item.Cut)];

        // With no scroll action offered, either edge may cut.
        Assert.Equal([true, false, true], Cuts(Nodes()));
        Assert.Equal([false, false, true], Cuts(Nodes(AndroidScrollContainers.ScrollForwardId)));
        Assert.Equal([true, false, false], Cuts(Nodes(AndroidScrollContainers.ScrollBackwardId)));
        Assert.Equal([true, false, false], Cuts(Nodes(AndroidScrollContainers.ScrollUpId)));
    }

    [Fact]
    public void ItemsAreTheContainersChildrenOrThoseOfTheWrapperItHolds()
    {
        var container = Node(1, ListBox) with { Parent = 0, ClassName = "android.widget.ScrollView", Scrollable = true };
        var column = Node(2, new(0, 60, 300, 900)) with { Parent = 1, ClassName = "android.widget.LinearLayout" };
        var card = Node(3, new(0, 60, 300, 160)) with { Parent = 2, ClassName = "android.widget.FrameLayout", ViewId = "app:id/card" };
        var title = Node(4, new(0, 60, 300, 100)) with { Parent = 3, ClassName = "android.widget.TextView", Text = "Story one" };
        var gone = Node(5, new(0, 500, 300, 560)) with { Parent = 2, ClassName = "android.widget.TextView", Text = "Below the box" };
        AndroidTreeNode[] nodes = [Node(0, Viewport), container, column, card, title, gone];

        var items = AndroidListWatch.Items(nodes, AndroidScrollContainers.TargetOf(nodes, 1));

        // The column covers the scroll view and is looked through; the card alone in view does not cover it and is the item.
        var item = Assert.Single(items);
        Assert.Equal("FrameLayout#app:id/card(TextView#())", item.Shape);
        Assert.Equal("Story one", item.Text);
    }

    private static IReadOnlyList<string> Texts(AndroidInteractionSnapshot snapshot) =>
        snapshot.App.Items!.Nodes.Select(node => node.Text).OfType<string>().ToArray();

    /// <summary>
    /// A list of 50 pixel items in a 380 pixel box under a title bar, with a button over its middle, as a phone app
    /// would show it: items cut by the box are clipped, the scroll action moves one box length and is refused at the
    /// ends, and a drag moves the content by the finger's travel.
    /// </summary>
    private sealed class ScrollingList
    {
        internal readonly Rig Rig = new();
        internal readonly List<(AndroidInteractionPoint From, AndroidInteractionPoint To)> Drags = [];
        internal readonly List<AndroidListQuestion> Questions = [];
        private int _items;
        private readonly int _labels;
        private long _tree = 2;
        private ulong _frame = 1;
        private bool _left;
        private bool _loaderShown;

        internal ScrollingList(int items, int labels = 0)
        {
            _items = items;
            _labels = labels;
        }

        internal int Offset { get; set; }
        internal int Actions { get; private set; }

        /// <summary>The item that has input focus, as after a Tab key; null for none.</summary>
        internal int? Focus { get; set; }

        /// <summary>When the phone app took each tree, in phone time.</summary>
        internal long At { get; set; } = Started - 30_000_000;

        /// <summary>
        /// Moves input focus to the item, scrolling it into view whole when it is not, with Android's focus event, as a Tab
        /// key does.
        /// </summary>
        internal void FocusOn(int item)
        {
            Focus = item;
            At = Started + 100_000_000;
            var top = item * 50;
            if (top < Offset || top + 50 > Offset + Length - 20)
            {
                Move(Math.Max(0, top - 300) - Offset);
            }
            else
            {
                Show();
            }
            Rig.Event(TalkBack ? AndroidTalkBackSignals.Focus : "TYPE_VIEW_FOCUSED", FocusedNode!, Started + 10_000_000);
        }

        internal AndroidTreeNode? FocusedNode { get; private set; }

        /// <summary>When true, <see cref="Focus"/> is TalkBack's accessibility focus, as after a swipe, not input focus.</summary>
        internal bool TalkBack { get; init; }

        /// <summary>When true, the list can no longer be scrolled: the action is refused and a drag does not move it.</summary>
        internal bool Stuck { get; set; }

        /// <summary>Scrolls the list by itself, as input under test can, with Android's scroll event.</summary>
        internal void Move(int by)
        {
            Offset = Math.Clamp(Offset + by, 0, End);
            Show();
            Rig.Event("TYPE_VIEW_SCROLLED", Node(1, ListBox) with { ClassName = "android.widget.ListView" }, itemCount: Shown);
        }

        /// <summary>When false, the scroll action is accepted but does not move the content.</summary>
        internal bool Moves { get; init; } = true;

        /// <summary>When false, the box neither scrolls nor offers scroll actions.</summary>
        internal bool Container { get; init; } = true;

        /// <summary>Called before each action or drag with how many have been sent.</summary>
        internal Action<ScrollingList, int>? Before { get; init; }

        /// <summary>
        /// How many items load each time the loading row at the end has been shown, as a feed does; 0 for a list that
        /// does not grow. The loading row is a row of its own kind, and the new items take its place.
        /// </summary>
        internal int More { get; init; }

        /// <summary>The most items a growing list loads; null for one that never ends.</summary>
        internal int? Limit { get; init; }

        /// <summary>When true, the list gives its row count in Android's collection information.</summary>
        internal bool Rows { get; init; }

        /// <summary>When true, each accepted scroll action sends Android's scroll event with the item count.</summary>
        internal bool ScrollEvents { get; init; }

        /// <summary>When false, the items have no words in the tree, as in a canvas: only the picture shows them.</summary>
        internal bool Words { get; init; } = true;

        /// <summary>The view id of each item, which gives its kind by shape; null for one kind.</summary>
        internal Func<int, string?>? Kinds { get; init; }

        /// <summary>The model's answer about the list; null when no model question is configured.</summary>
        internal Func<AndroidListQuestion, AndroidListAnswer>? Ask { get; init; }

        private bool Growing => More > 0 && (Limit is null || _items < Limit);
        private int Shown => _items + (Growing ? 1 : 0);

        private int Length => ListBox.Bottom - ListBox.Top;
        private int End => Math.Max(0, Shown * 50 - Length);

        internal void Leave()
        {
            _left = true;
            Rig.PublishInFront(++_tree, 40, "org.example.other", Started - 30_000_000);
        }

        internal AndroidInteractionExploration Build(bool scrolling = true)
        {
            Show();
            var service = Rig.Service(() => throw new InvalidOperationException("No tap is sent while mapping."));
            service.ConfigureQuietWatch(TimeSpan.Zero, _ => Task.CompletedTask);
            service.ConfigureInvestigation((_, _, _, _) => throw new InvalidOperationException("No input is sent while mapping."),
                () => new ModeRig(), _ => Task.CompletedTask, settleMotion: _ => Task.CompletedTask);
            if (scrolling)
            {
                service.ConfigureScrolling(Scroll, Drag);
            }
            if (Ask is { } ask)
            {
                service.AskAboutListsWith((question, _) =>
                {
                    Questions.Add(question);
                    return Task.FromResult(ask(question));
                });
            }
            return service;
        }

        internal Task<(AndroidScreenMap? Map, AndroidInteractionSnapshot Current)> MapAsync(CancellationToken token)
        {
            var service = Build();
            return service.MapAsync(service.Capture()!, null, "the screen", null, token);
        }

        private Task<CompanionNavigationReply> Scroll(AndroidTalkBackScope scope, AndroidScrollTarget target, AndroidScrollAction action,
            CancellationToken token)
        {
            Before?.Invoke(this, Actions + Drags.Count);
            token.ThrowIfCancellationRequested();
            Actions++;
            Assert.Equal(ListBox, target.Bounds);
            if (Stuck)
            {
                return Reply("refused");
            }
            if (!Moves)
            {
                return Reply("accepted");
            }
            var to = Math.Clamp(Offset + (action == AndroidScrollAction.Forward ? Length : -Length), 0, End);
            if (to == Offset)
            {
                return Reply("refused");
            }
            Offset = to;
            Show();
            if (ScrollEvents)
            {
                Rig.Event("TYPE_VIEW_SCROLLED", Node(1, ListBox) with { ClassName = "android.widget.ListView" }, itemCount: Shown);
            }
            return Reply("accepted");
        }

        private Task<CompanionNavigationReply> Drag(AndroidTalkBackScope scope, AndroidInteractionPoint from, AndroidInteractionPoint to,
            TimeSpan length, CancellationToken token)
        {
            Before?.Invoke(this, Actions + Drags.Count);
            token.ThrowIfCancellationRequested();
            Drags.Add((from, to));
            if (Stuck)
            {
                return Reply("dispatched");
            }
            Offset = Math.Clamp(Offset + from.Y - to.Y, 0, End);
            Show();
            return Reply("dispatched");
        }

        private static Task<CompanionNavigationReply> Reply(string status) =>
            Task.FromResult(new CompanionNavigationReply(1, status, Started));

        private void Show()
        {
            if (_left)
            {
                return;
            }
            // A loading row that was shown gives way to the next items, as a feed's does once they have loaded.
            if (_loaderShown && Growing)
            {
                _items = Limit is { } limit ? Math.Min(limit, _items + More) : _items + More;
            }
            var nodes = new List<AndroidTreeNode>
            {
                Node(0, Viewport),
                Container
                    ? Node(1, ListBox) with
                    {
                        Parent = 0, ClassName = "android.widget.ListView", Scrollable = true,
                        // As Android does, the list offers to scroll only the ways it still can.
                        Actions = [.. Offset < End ? [new AndroidNodeAction(AndroidScrollContainers.ScrollForwardId, null)] : Array.Empty<AndroidNodeAction>(),
                            .. Offset > 0 ? [new AndroidNodeAction(AndroidScrollContainers.ScrollBackwardId, null)] : Array.Empty<AndroidNodeAction>()],
                        CollectionInfo = Rows ? new(Shown, 1, false, 0) : null
                    }
                    : Node(1, ListBox) with { Parent = 0, ClassName = "android.widget.LinearLayout" },
                Node(2, new(0, 0, 300, 60)) with { Parent = 0, Text = "Products", Heading = true },
                Node(3, new(100, 320, 200, 470)) with { Parent = 0, Text = "Compare", Clickable = true, ClassName = "android.widget.Button" },
            };
            var picture = Paint();
            _loaderShown = false;
            var first = Offset / 50;
            for (var item = first; item < Shown && item * 50 - Offset < Length; item++)
            {
                var top = ListBox.Top + item * 50 - Offset;
                var box = new AndroidNodeBounds(0, Math.Max(ListBox.Top, top), 300, Math.Min(ListBox.Bottom, top + 50));
                var label = _labels > 0 ? item % _labels : item;
                if (item == _items)
                {
                    _loaderShown = true;
                    nodes.Add(Node(nodes.Count, box) with { Parent = 1, Text = Words ? "Loading more" : null, ViewId = "loading" });
                    continue;
                }
                nodes.Add(Node(nodes.Count, box) with
                {
                    Parent = 1, Text = Words ? $"Item {label + 1}" : null, Clickable = true, ViewId = Kinds?.Invoke(item),
                    Focusable = item == Focus, Focused = !TalkBack && item == Focus, AccessibilityFocused = TalkBack && item == Focus
                });
                if (item == Focus)
                {
                    FocusedNode = nodes[^1];
                }
                // Each item is drawn in a shade of its own, with a dark line at its top, so the picture shows the content move.
                var shade = (byte)(40 + label * 37 % 200);
                Colour(picture, box, shade, (byte)(255 - shade), 128);
                if (top >= ListBox.Top)
                {
                    Colour(picture, new(0, top, 300, Math.Min(ListBox.Bottom, top + 2)), 0, 0, 0);
                }
            }
            Rig.Publish(++_tree, nodes: nodes, at: At, accessibilityFocused: TalkBack && Focus is not null);
            Rig.Preview.Publish(1, ++_frame, 300, 500, picture, Started - 40_000_000);
        }
    }
}
