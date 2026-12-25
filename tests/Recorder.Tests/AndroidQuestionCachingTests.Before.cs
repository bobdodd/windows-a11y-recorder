using Recorder.Analysis;
using Recorder.Collectors.Android;

namespace Recorder.Tests;

/// <summary>
/// The Explore questions other than placement in the form before the caching order, pinned on the code before it was
/// written, so that stored answers to past recordings, found by the question's hash, still match. Each is asked as it was
/// when no caching order is asked for: its input then its pictures, with no cache point.
/// </summary>
public sealed partial class AndroidQuestionCachingTests
{
    private static readonly ProjectDescription Description = new("Plans trips by bus.", "Stops", "Do not buy fares.");
    private const string Fault = "its kind was not one of the kinds given: it was \"x\"";
    private const string LastAnswer = "{\"kind\":\"x\"}";
    private const string Tree = "FrameLayout [0,0,10,10]";

    private static readonly AndroidScreenUnderstandingVision.Limits UnderstandingLimits = new(AndroidScreenUnderstanding.NameLimit,
        AndroidScreenUnderstanding.OverLimit, AndroidScreenUnderstanding.PurposeLimit, AndroidScreenUnderstanding.PartLimit,
        AndroidScreenUnderstanding.PartWordsLimit, AndroidScreenUnderstanding.RoleLimit, AndroidScreenUnderstanding.StateLimit,
        AndroidScreenUnderstanding.FactLimit, AndroidScreenUnderstanding.ValueLimit, AndroidScreenUnderstanding.SeenLimit,
        AndroidScreenUnderstanding.OpensLimit, AndroidScreenUnderstanding.OpensWordsLimit, AndroidScreenUnderstanding.UnexposedLimit,
        AndroidScreenUnderstanding.UnexposedWordsLimit);

    private static ModelProfile Opus => AnthropicSettings.ProjectProfile(AnthropicSettings.Model("claude-opus-5-5")!, null);

    private static byte[][] Pngs(int first, int count) => [.. Enumerable.Range(first, count).Select(at => new[] { (byte)at })];

    // Each question as the live app asks it before the caching order, with and without the words that ask it again.
    private static ModelRequest OldUnderstanding(string? lastAnswer, string? lastProblem) =>
        AndroidScreenUnderstandingVision.Request(Description, "a screen", Tree, AndroidScreenBrief.FlagKey, ["first heading: Plan"],
            "by a tap on Plan", ["Trip planner"], Pngs(1, 3), AndroidScreenUnderstanding.Kinds, UnderstandingLimits, null, lastAnswer, lastProblem);

    private static ModelRequest OldControl(string? lastAnswer, string? lastProblem) =>
        AndroidAnswerCorrection.Appended(AndroidControlVision.Request(Description, [1], [2], Tree, AndroidScreenBrief.FlagKey, 80, 2300, 1080,
            "Trip planner", "{\"name\":\"Trip planner\"}", "Button \"Plan\" [10,10,90,40]", AndroidControlAnswer.Answers,
            AndroidControlAnswer.Hiders, AndroidControlAnswer.Confidences, AndroidControlAnswer.EvidenceLimit), lastAnswer, lastProblem);

    private static ModelRequest OldMoving(string? lastAnswer, string? lastProblem) =>
        AndroidAnswerCorrection.Appended(AndroidMovingVision.Request(Description, [1], Pngs(2, 2), Tree, AndroidScreenBrief.FlagKey, 80, 2300,
            1080, "Trip planner", null, "[0,100,1080,600]", "it changed 3 times in 20 s", AndroidMovingAnswer.Kinds,
            AndroidMovingAnswer.Confidences, AndroidMovingAnswer.EvidenceLimit), lastAnswer, lastProblem);

    private static ModelRequest OldPicker(string? lastAnswer, string? lastProblem) =>
        AndroidAnswerCorrection.Appended(AndroidPickerVision.Request(Description, [1], Tree, AndroidScreenBrief.FlagKey, 80, 2300, 1080,
            "Button \"Date\" [10,10,90,40]", "Trip planner", null, AndroidPickerAnswer.Kinds, AndroidPickerAnswer.Confidences,
            AndroidPickerAnswer.EvidenceLimit), lastAnswer, lastProblem);

    private static ModelRequest OldFocus(string? lastAnswer, string? lastProblem) =>
        AndroidAnswerCorrection.Appended(AndroidFocusVision.Request(Description, Pngs(1, 2), Tree, AndroidScreenBrief.FlagKey, 80, 2300, 1080,
            "Trip planner", null, "Pass swipe, picture 0: 3 stops.\n", ["swipe"], AndroidFocusAnswer.Judgements, AndroidFocusAnswer.Visibilities,
            AndroidFocusAnswer.Overlays, AndroidFocusAnswer.Informations, AndroidFocusAnswer.Confidences, AndroidFocusAnswer.EvidenceLimit,
            AndroidFocusAnswer.HiddenByLimit), lastAnswer, lastProblem);

    // Pinned on the code before the caching order was written.
    [Theory]
    [InlineData("screen understanding", false, "54460a3fc8bb833d877af0f611d7cf22d41ee9fd56036ef3d9928f8d6a7232d2")]
    [InlineData("screen understanding", true, "daf2e981e47f7aee2b97cbcc01cd3000534fa8bd3237d757bd0223cc198b568c")]
    [InlineData("route control", false, "4dcebfb739c06822d7e35b01af88f7b8b7fbabd36cb968e7e26b0ae6406571d3")]
    [InlineData("route control", true, "24a2bad85d9ffa2404d8fd8cec8ad2367f47cab30be29d629504d2e9a6fb9dfc")]
    [InlineData("moving content", false, "50e491f31140076844e02cee393f8c5ddd2dbefca971dd9496acb113b53cdefe")]
    [InlineData("moving content", true, "841dbcb879339d4e789388757370062b55ea246f25af3edbdc6a0ac89dfc6228")]
    [InlineData("picker", false, "8ebbee642442e677549d8c0d9d56390461ae33019aaba3b3dab93c9620d69841")]
    [InlineData("picker", true, "1e792b49b1e02fbb7a12aa984d6d44ff8b2a7babb723dd5c3bf316384fa2aacc")]
    [InlineData("focus order", false, "bb8897721ad6cee41bb041e607c6ff95a0a8221eb3a514fca2be27fb7268838c")]
    [InlineData("focus order", true, "86f5f54a201184071b45e882f266a1eb0d9af76e7d26c172340c29a7b14b473c")]
    public void EachQuestionInTheFormBeforeCachingIsAskedAsItWas(string question, bool corrected, string sha256)
    {
        var (answer, problem) = corrected ? (LastAnswer, Fault) : ((string?)null, (string?)null);
        var request = question switch
        {
            "screen understanding" => OldUnderstanding(answer, problem),
            "route control" => OldControl(answer, problem),
            "moving content" => OldMoving(answer, problem),
            "picker" => OldPicker(answer, problem),
            _ => OldFocus(answer, problem)
        };

        Assert.Null(request.Parts);
        Assert.False(request.CacheInstructions);
        Assert.Equal(sha256, AndroidPlacementVision.QuestionSha256(request));
    }

    // Discovery and the list question build their request inside the body; the body is pinned, for Anthropic.
    [Theory]
    [InlineData("discovery", false, "a55cedbedb30e9a7c88c3104c9b1ad1984b08188042689f489d1cc926a6bed6f")]
    [InlineData("discovery", true, "6f21fae68d3f6af9a5826d06bc70a90734b22f721629c0933f603983a14d08a7")]
    [InlineData("list", false, "faf48f48e902d71c37d14cb1204d29e4e526859a987f1d0f774719789496fe20")]
    [InlineData("list", true, "1c8fe9d864ef53f12a25890508788d406d46f11208e640eede6a9d9e3af0b97b")]
    public void DiscoveryAndTheListQuestionInTheFormBeforeCachingAreSentAsTheyWere(string question, bool corrected, string sha256)
    {
        var (answer, problem) = corrected ? (LastAnswer, Fault) : ((string?)null, (string?)null);
        var body = question == "discovery"
            ? AndroidInteractionVision.Build(Opus, [1, 2, 3], 40, answer, problem)
            : AndroidListVision.Build(Opus, [1, 2, 3], 4, 2, AndroidListAnswer.KindLimit, AndroidListAnswer.WordsLimit, answer, problem);

        Assert.DoesNotContain("cache_control", body, StringComparison.Ordinal);
        Assert.Equal(sha256, ChatRequest.Sha256(body));
    }
}
