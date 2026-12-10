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
}
