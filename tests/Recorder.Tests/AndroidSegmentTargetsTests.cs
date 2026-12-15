using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>Stage 3, step 5: targets the model saw on more than one mapped segment are merged.</summary>
public sealed class AndroidSegmentTargetsTests
{
    // A 1000 by 1000 picture, so the model's boxes are in screen pixels; the list fills the middle of the screen.
    private static readonly AndroidNodeBounds List = new(0, 100, 1000, 900);

    private static AndroidVisionProposal Proposal(string label, int top, int bottom, int left = 0, int right = 1000) =>
        new(label, new(left, top, right, bottom));

    private static AndroidSegmentSight Sight(int number, int offset, params AndroidVisionProposal[] proposals) =>
        new(number, proposals, 1000, 1000, List, 0, offset);

    [Fact]
    public void AnItemCutByTheEdgeOfTheListIsKeptOnTheSegmentWhereItWasSeenLargest()
    {
        // The item at 800 to 900 on the first segment is cut to 850 to 900; on the second, 600 pixels on, it is whole.
        var merged = AndroidSegmentTargets.Merge([
            Sight(1, 0, Proposal("Item 8", 850, 900)),
            Sight(2, 600, Proposal("Item 8", 200, 300))]);

        Assert.Equal(new AndroidSegmentTarget(2, 0), merged[1][0]);
        Assert.False(merged[0][0].Kept);
        Assert.Equal(new AndroidSegmentTarget(2, 0), merged[0][0].SameAs);
    }

    [Fact]
    public void OnATieTheEarlierSegmentKeepsTheTarget()
    {
        var merged = AndroidSegmentTargets.Merge([
            Sight(1, 0, Proposal("Item 8", 800, 900)),
            Sight(2, 600, Proposal("Item 8", 200, 300))]);

        Assert.True(merged[0][0].Kept);
        Assert.Equal(new AndroidSegmentTarget(1, 0), merged[1][0].SameAs);
    }

    [Theory]
    [InlineData("Item 8", 500, 600, false)]
    [InlineData("Item 9", 200, 300, false)]
    [InlineData("  item 8 ", 200, 300, true)]
    public void OnlyTheSameWordsAtTheSamePlaceInTheStitchedScreenAreOneTarget(string label, int top, int bottom, bool same)
    {
        var merged = AndroidSegmentTargets.Merge([
            Sight(1, 0, Proposal("Item 8", 800, 900)),
            Sight(2, 600, Proposal(label, top, bottom))]);

        Assert.Equal(same, !merged[1][0].Kept);
    }

    [Fact]
    public void TwoTargetsWithTheSameWordsOnOneSegmentStayTwo()
    {
        var merged = AndroidSegmentTargets.Merge([Sight(1, 0, Proposal("Buy", 200, 300), Proposal("Buy", 220, 320))]);

        Assert.All(merged[0], target => Assert.True(target.Kept));
    }

    [Fact]
    public void ATargetOutsideTheListStaysWhereItWasOnTheScreen()
    {
        // A bar at the bottom of the screen, below the list, is at the same place on both segments.
        var merged = AndroidSegmentTargets.Merge([
            Sight(1, 0, Proposal("Home", 920, 1000)),
            Sight(2, 600, Proposal("Home", 920, 1000))]);

        Assert.Equal(new AndroidSegmentTarget(1, 0), merged[1][0].SameAs);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(null, false)]
    public void TheTreeTellsWhetherATargetOverTheListMovesWithIt(bool? moves, bool same)
    {
        // A button drawn over the list, at the same place on the screen in both segments: by the tree, it is not in the list.
        var known = new bool?[] { moves };
        var merged = AndroidSegmentTargets.Merge([
            Sight(1, 0, Proposal("Compare", 600, 700)) with { Moves = known },
            Sight(2, 600, Proposal("Compare", 600, 700)) with { Moves = known }]);

        Assert.Equal(same, !merged[1][0].Kept);
    }

    [Fact]
    public void TargetsThatFollowedOneReplacedLaterFollowTheOneKept()
    {
        var merged = AndroidSegmentTargets.Merge([
            Sight(1, 0, Proposal("Item 8", 880, 900)),
            Sight(2, 100, Proposal("Item 8", 750, 850)),
            Sight(3, 200, Proposal("Item 8", 650, 700)),
            Sight(4, 300, Proposal("Item 8", 500, 620))]);

        var kept = new AndroidSegmentTarget(4, 0);
        Assert.Equal(kept, merged[0][0].SameAs);
        Assert.Equal(kept, merged[1][0].SameAs);
        Assert.Equal(kept, merged[2][0].SameAs);
        Assert.True(merged[3][0].Kept);
    }

    [Theory]
    [InlineData(new[] { "a", "b" }, 2, true)]
    [InlineData(new[] { "e", "f" }, 2, false)]
    [InlineData(new[] { "c", "d" }, 2, null)]
    [InlineData(new[] { "b", "c" }, 2, null)]
    [InlineData(new[] { "z" }, 2, null)]
    public void TheWayToASegmentIsFromTheSegmentWhoseWordsBestMatchWhatIsInView(string[] inView, int segment, bool? forward)
    {
        static HashSet<(string?, string?, string?, string?)> Words(params string[] texts) =>
            texts.Select(text => ((string?)null, (string?)null, (string?)text, (string?)null)).ToHashSet();

        var segments = new[] { Words("a", "b"), Words("c", "d"), Words("e", "f") };

        Assert.Equal(forward, AndroidSegmentRuns.Way(segments, segment, Words(inView)));
    }

    private static AndroidListPlace Place(string words, string? row = null) => new(new AndroidTalkBackExploration.NodeKey(0, null,
        "android.widget.Button", null, null, new(0, 0, 0, 0), words, null, null, false), row);

    [Fact]
    public void AStopAndATargetInTheSameRowOfTheListAreTheSameItemEvenWithWordsOtherItemsShare()
    {
        Assert.True(AndroidSegmentRuns.Same(Place("Read story", "row 12, column 0; 1"), Place("Read story", "row 12, column 0; 1"), unique: false));
    }

    [Fact]
    public void AStopInAnotherRowIsAnotherItemEvenWithWordsNoOtherItemHas()
    {
        // A list reuses its rows as it scrolls: the row Android gives tells the items apart, not the words.
        Assert.False(AndroidSegmentRuns.Same(Place("Item 13", "row 12, column 0; 1"), Place("Item 13", "row 13, column 0; 1"), unique: true));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void WithoutARowOnBothTheWordsTellTheItemOnlyWhenNoOtherItemOfTheScreenHasThem(bool unique, bool same)
    {
        Assert.Equal(same, AndroidSegmentRuns.Same(Place("Item 13"), Place("Item 13", "row 12, column 0; 1"), unique));
        Assert.Equal(same, AndroidSegmentRuns.Same(Place("Item 13"), Place("Item 13"), unique));
    }

    [Fact]
    public void OtherWordsAreNeverTheSameItem()
    {
        Assert.False(AndroidSegmentRuns.Same(Place("Item 13", "row 12, column 0; 1"), Place("Item 14", "row 12, column 0; 1"), unique: true));
    }

    private static AndroidStitchedNode Stitched(string words) => new(new AndroidTreeNode
    {
        Index = 0, ClassName = "android.widget.Button", Text = words, Bounds = new(0, 0, 10, 10), Checked = "unchecked"
    }, new(0, 0, 10, 10), 1, AndroidStitchedRole.Content);

    private static AndroidInvestigationReport Report(IReadOnlyList<AndroidInvestigationFinding> findings) =>
        new("", "", "", "", "", findings, null, null, null);

    private static AndroidListStop Stop(AndroidInvestigationPasses method, string where, bool shown) =>
        new(method, Place("Item 13"), where, 7, 8, shown);

    // A later segment whose one kept target, at proposal 0, is "Item 13", placed in the mapped list unless placed is false;
    // the passes from the start of the screen began and ended as given and made the stops given.
    private static AndroidInvestigationFinding Credited(AndroidInvestigationPasses begun, AndroidInvestigationPasses completed,
        bool placed, params AndroidListStop[] stops)
    {
        var finding = new AndroidInvestigationFinding(new("Item 13", "", [], null, null), [], [], []) { ProposalIndex = 0 };
        var segment = new AndroidSegmentVisit(2, new([], null, null))
        {
            Kept = new HashSet<int> { 0 },
            Input = Report([finding]) with
            {
                ListPlaces = placed ? new Dictionary<int, AndroidListPlace> { [0] = Place("Item 13") } : new Dictionary<int, AndroidListPlace>()
            }
        };
        var first = Report([]) with { ListStops = stops, PassesBegun = begun, PassesCompleted = completed };
        return Assert.Single(AndroidSegmentRuns.Credit(segment, first, [Stitched("Item 13"), Stitched("Item 14")]).Input!.Findings);
    }

    private const AndroidInvestigationPasses Both = AndroidInvestigationPasses.Swipe | AndroidInvestigationPasses.Tab;

    [Fact]
    public void AStopSeenOnlyWhileAndroidReportedItAsNotVisibleIsReachedButHidden()
    {
        var finding = Credited(Both, Both, true, Stop(AndroidInvestigationPasses.Swipe, "swipe 9 (right)", shown: false));

        Assert.Equal(AndroidReachOutcome.ReachedHidden, finding.SwipeOutcome);
        Assert.Contains("swipe 9 (right)", finding.SwipeReason);
        Assert.Equal(AndroidReachOutcome.NotReached, finding.TabOutcome);
    }

    [Fact]
    public void AStopSeenOnScreenCountsAsReachedEvenAfterOneThatWasNot()
    {
        var finding = Credited(Both, Both, true, Stop(AndroidInvestigationPasses.Tab, "Tab 4", shown: false),
            Stop(AndroidInvestigationPasses.Tab, "Tab 5", shown: true));

        Assert.Equal(AndroidReachOutcome.Reached, finding.TabOutcome);
        Assert.Contains("Reached on Tab 5 of the passes from the start of the screen", Assert.Single(finding.Tab));
    }

    [Fact]
    public void APassThatDidNotRunFromTheStartIsNotRunEvenWithAStopOnTheTarget()
    {
        var finding = Credited(AndroidInvestigationPasses.Swipe, AndroidInvestigationPasses.Swipe, true,
            Stop(AndroidInvestigationPasses.Tab, "Tab 5", shown: true));

        Assert.Equal(AndroidReachOutcome.NotRun, finding.TabOutcome);
        Assert.Equal("the Tab pass from the start of the screen did not run", finding.TabReason);
    }

    [Fact]
    public void APassThatStoppedBeforeItsEndWithoutReachingTheTargetIsNotRunNotNotReached()
    {
        var finding = Credited(Both, AndroidInvestigationPasses.Tab, true);

        Assert.Equal(AndroidReachOutcome.NotRun, finding.SwipeOutcome);
        Assert.Equal("the swipe pass from the start of the screen stopped before its end without reaching it", finding.SwipeReason);
        Assert.Equal(AndroidReachOutcome.NotReached, finding.TabOutcome);
    }

    [Fact]
    public void ATargetWithNoPlaceInTheTreeIsNoTreeMatch()
    {
        var finding = Credited(Both, Both, false, Stop(AndroidInvestigationPasses.Swipe, "swipe 9 (right)", shown: true));

        Assert.Equal(AndroidReachOutcome.NoTreeMatch, finding.SwipeOutcome);
        Assert.Equal(AndroidReachOutcome.NoTreeMatch, finding.TabOutcome);
    }

    [Fact]
    public void ALaterVisitAddsTheStopsOfThePassesItRanMarkedAsLater()
    {
        var first = Report([]) with { ListStops = [Stop(AndroidInvestigationPasses.Swipe, "swipe 3 (right)", shown: true)] };
        var later = Report([]) with
        {
            ListStops = [Stop(AndroidInvestigationPasses.Tab, "Tab 2", shown: true), Stop(AndroidInvestigationPasses.Swipe, "swipe 1 (right)", shown: true)],
            PassesCompleted = Both
        };

        var merged = AndroidInteractionExploration.Merge(first, later, AndroidInvestigationPasses.Tab);

        Assert.Equal(["swipe 3 (right)", "later visit, Tab 2"], merged.ListStops.Select(stop => stop.Where));
        Assert.Equal(AndroidInvestigationPasses.Tab, merged.PassesCompleted);
    }

    /// <summary>
    /// What a stop leaves for a later visit, on a screen or a segment: the methods not begun, except where the visit made
    /// no progress. A visit that only sent the taps left runs no method of its own, so its stop leaves none, and a tap that
    /// leaves the screen cannot keep it going back and forth between taps-only visits and method visits.
    /// </summary>
    [Theory]
    [InlineData(false, 0, 6, false, 6)]
    [InlineData(false, 0, 6, true, 0)]
    [InlineData(true, 0, 8, false, 0)]
    [InlineData(true, 6, 6, false, 0)]
    [InlineData(true, 6, 4, false, 4)]
    [InlineData(true, 6, 4, true, 0)]
    public void AStopLeavesTheMethodsNotBegunForALaterVisitUnlessTheVisitMadeNoProgress(bool resumed, int pending, int reported,
        bool dropped, int left) =>
        Assert.Equal((AndroidInvestigationPasses)left, AndroidSegmentRuns.MethodsLeft(resumed, (AndroidInvestigationPasses)pending,
            (AndroidInvestigationPasses)reported, dropped));
}
