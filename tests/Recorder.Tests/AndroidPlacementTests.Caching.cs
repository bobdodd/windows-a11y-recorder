using Recorder.Analysis;
using Recorder.Collectors.Android;

namespace Recorder.Tests;

/// <summary>
/// The placement question in the order chosen on 19 Dec for prompt caching (phase P of
/// docs/architecture/android-exploration-pre-retest-plan.md), and the order before it, kept for replaying recordings whose
/// stored answers were asked in it. In the new order the fixed instructions, the project description and the known places
/// in words come first, with a cache point after the description and after the places; the reference pictures, which go
/// to the places the tree ranks highest at each decision, come after them with the screen now, and the question last.
/// </summary>
public sealed partial class AndroidPlacementTests
{
    private static readonly AndroidPlacementVision.Limits CachingLimits = new(10, 120, 20, 80, 120, 400, 600, 200);

    internal static ModelRequest Placement(bool cached, byte[]? homePicture = null, string? homeState = "tab: second", string tree = "FrameLayout [0,0,10,10]",
        string? lastAnswer = null, string? lastProblem = null, string? overlayDescription = null) =>
        AndroidPlacementVision.Request(new ProjectDescription("Plans trips by bus.", "Stops", "Do not buy fares."), [9], tree,
            AndroidScreenBrief.FlagKey, "TYPE_APPLICATION", ["first heading: Plan"],
            [
                new(1, "a screen", "Trip planner", """{"name":"Trip planner"}""", homePicture, homePicture is null ? null : homeState),
                new(2, "an overlay over place 1", null, overlayDescription, null, null)
            ],
            AndroidPlacementModelAnswer.Answers, AndroidPlacementModelAnswer.NewKinds, AndroidPlacementModelAnswer.Confidences,
            AndroidPlacementModelAnswer.Waits, CachingLimits, lastAnswer, lastProblem, cached);

    // The texts up to and including the last cache point: what a later question can read from the cache.
    private static string CachedPrefix(ModelRequest request)
    {
        var parts = request.Parts!;
        var last = parts.Select((part, at) => (part, at)).Last(item => item.part.CachePoint).at;
        return request.Instructions + "\n" + string.Concat(parts.Take(last + 1).Select(part => part.Text ?? "[picture " + part.Image!.Reference + "]"));
    }

    [Fact]
    public void ThePlacementQuestionInTheOrderBeforeCachingIsAskedAsItWas()
    {
        var request = Placement(cached: false, homePicture: [1, 2, 3]);

        Assert.Null(request.Parts);
        Assert.False(request.CacheInstructions);
        // Pinned on the code before the new order was written, so that stored answers to past recordings still match.
        Assert.Equal("70770cbcd51dedd20b3e68323b187e28a81d1c920033b3676a3c5add36cce89b", AndroidPlacementVision.QuestionSha256(request));
    }

    [Fact]
    public void ThePlacementQuestionIsAskedInTheCachingOrderWithTwoCachePointsOnText()
    {
        var request = Placement(cached: true, homePicture: [1, 2, 3]);
        var parts = request.Parts!;

        Assert.False(request.CacheInstructions);
        Assert.Equal(2, request.CachePoints);
        Assert.All(parts.Where(part => part.CachePoint), part => Assert.NotNull(part.Text));
        Assert.StartsWith("Project description, written by the tester.", parts[0].Text, StringComparison.Ordinal);
        Assert.True(parts[0].CachePoint);
        Assert.StartsWith("Known places, 2:", parts[1].Text, StringComparison.Ordinal);
        Assert.True(parts[1].CachePoint);
        Assert.Contains("Place 1: held by the recorder as a screen; named \"Trip planner\".\n  Description: {\"name\":\"Trip planner\"}", parts[1].Text, StringComparison.Ordinal);
        Assert.Contains("Place 2: held by the recorder as an overlay over place 1; not named.\n  Description: (none: the model has not described it)", parts[1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("picture", parts[1].Text, StringComparison.OrdinalIgnoreCase);

        // After the cache points: the reference picture with its place and state, the screen now, picture 0, the question.
        Assert.Equal(
            ["text", "picture", "text", "picture", "text"],
            parts.Skip(2).Select(part => part.Image is null ? "text" : "picture"));
        Assert.Contains("Picture 1 is place 1, in the state tab: second.", parts[2].Text, StringComparison.Ordinal);
        Assert.Equal("1", parts[3].Image!.Reference);
        Assert.Contains("Windows on the screen now, as Android lists them: TYPE_APPLICATION", parts[4].Text, StringComparison.Ordinal);
        Assert.Contains("FrameLayout [0,0,10,10]", parts[4].Text, StringComparison.Ordinal);
        Assert.Contains("Picture 0 is the screen now.", parts[4].Text, StringComparison.Ordinal);
        Assert.Equal("0", parts[5].Image!.Reference);
        Assert.StartsWith("Where is the phone now?", parts[6].Text, StringComparison.Ordinal);
        Assert.False(parts[6].CachePoint);
        Assert.DoesNotContain("protected", request.Input, StringComparison.Ordinal);
        request.SentParts();
    }

    [Fact]
    public void TheInstructionsInTheCachingOrderDoNotChangeAsPlacesGainPictures()
    {
        var none = Placement(cached: true);
        var one = Placement(cached: true, homePicture: [1, 2, 3]);

        Assert.Equal(none.Instructions, one.Instructions);
        Assert.Contains("Picture 0 is the app's part of the phone's screen now", one.Instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("Pictures 1 to", one.Instructions, StringComparison.Ordinal);
        Assert.Contains("No known place has a reference picture here.", none.Parts![2].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCachedPrefixIsTheSameAcrossDecisionsAndChangesOnlyWithTheKnownPlaces()
    {
        var first = Placement(cached: true);
        var pictured = Placement(cached: true, homePicture: [1, 2, 3], homeState: "tab: first", tree: "LinearLayout [0,0,5,5]");
        var otherState = Placement(cached: true, homePicture: [4, 5, 6], homeState: "tab: second", tree: "ScrollView [0,0,8,8]");
        var again = Placement(cached: true, homePicture: [1, 2, 3], lastAnswer: "{\"answer\":\"new\"}", lastProblem: "the place was not a number");

        Assert.Equal(CachedPrefix(first), CachedPrefix(pictured));
        Assert.Equal(CachedPrefix(first), CachedPrefix(otherState));
        Assert.Equal(CachedPrefix(first), CachedPrefix(again));
        Assert.NotEqual(CachedPrefix(first), CachedPrefix(Placement(cached: true, overlayDescription: """{"name":"Menu"}""")));
        // The description's own cache point holds when the known places change.
        Assert.Equal(first.Parts![0].Text, Placement(cached: true, overlayDescription: """{"name":"Menu"}""").Parts![0].Text);
    }

    [Fact]
    public void TheQuestionAskedAgainInTheCachingOrderEndsWithTheLastAnswerAndItsProblem()
    {
        var first = Placement(cached: true);
        var again = Placement(cached: true, lastAnswer: "{\"answer\":\"new\"}", lastProblem: "the place was not a number");

        Assert.Equal(first.Instructions, again.Instructions);
        Assert.StartsWith(first.Input, again.Input, StringComparison.Ordinal);
        Assert.EndsWith("Your last answer to this same question could not be used, because the place was not a number. Answer the same " +
            "question again, in the same JSON, keeping every rule and limit. Your last answer was:\n{\"answer\":\"new\"}",
            again.Parts![^1].Text, StringComparison.Ordinal);
        Assert.NotEqual(AndroidPlacementVision.QuestionSha256(first), AndroidPlacementVision.QuestionSha256(again));
    }

    [Fact]
    public void TheTwoOrdersAreDifferentQuestions()
    {
        Assert.NotEqual(AndroidPlacementVision.QuestionSha256(Placement(cached: false, homePicture: [1, 2, 3])),
            AndroidPlacementVision.QuestionSha256(Placement(cached: true, homePicture: [1, 2, 3])));
    }
}
