using System.Text.Json.Nodes;
using Recorder.Analysis;
using Recorder.Collectors.Android;

namespace Recorder.Tests;

/// <summary>
/// The Explore questions other than placement in the order for prompt caching (phase P of
/// docs/architecture/android-exploration-pre-retest-plan.md). Anthropic reads from its cache only a start of the prompt that
/// is the same, byte for byte, as one it was sent before, and a change to the answer's schema empties it; so in the caching
/// order what changes from one ask to the next is in the input after the cache point, never in the instructions.
/// </summary>
public sealed partial class AndroidQuestionCachingTests
{
    private static ModelRequest Understanding(int pictures = 3, string place = "a screen", string? lastAnswer = null, string? lastProblem = null) =>
        AndroidScreenUnderstandingVision.Request(Description, place, Tree, AndroidScreenBrief.FlagKey, ["first heading: Plan"],
            "by a tap on Plan", ["Trip planner"], Pngs(1, pictures), AndroidScreenUnderstanding.Kinds, UnderstandingLimits, null, lastAnswer,
            lastProblem, cached: true);

    private static ModelRequest Control(bool reference = true, int top = 80, string? lastAnswer = null, string? lastProblem = null) =>
        AndroidAnswerCorrection.Appended(AndroidControlVision.Request(Description, [1], reference ? [2] : null, Tree, AndroidScreenBrief.FlagKey,
            top, 2300, 1080, "Trip planner", "{\"name\":\"Trip planner\"}", "Button \"Plan\" [10,10,90,40]", AndroidControlAnswer.Answers,
            AndroidControlAnswer.Hiders, AndroidControlAnswer.Confidences, AndroidControlAnswer.EvidenceLimit, cached: true), lastAnswer, lastProblem);

    private static ModelRequest Moving(int kept = 2, int top = 80, string? lastAnswer = null, string? lastProblem = null) =>
        AndroidAnswerCorrection.Appended(AndroidMovingVision.Request(Description, [1], Pngs(2, kept), Tree, AndroidScreenBrief.FlagKey, top,
            2300, 1080, "Trip planner", null, "[0,100,1080,600]", "it changed 3 times in 20 s", AndroidMovingAnswer.Kinds,
            AndroidMovingAnswer.Confidences, AndroidMovingAnswer.EvidenceLimit, cached: true), lastAnswer, lastProblem);

    private static ModelRequest Picker(string? panel = null, int top = 80, string? lastAnswer = null, string? lastProblem = null) =>
        AndroidAnswerCorrection.Appended(AndroidPickerVision.Request(Description, [1], Tree, AndroidScreenBrief.FlagKey, top, 2300, 1080,
            "Button \"Date\" [10,10,90,40]", "Trip planner", null, AndroidPickerAnswer.Kinds, AndroidPickerAnswer.Confidences,
            AndroidPickerAnswer.EvidenceLimit, panel, cached: true), lastAnswer, lastProblem);

    private static ModelRequest Focus(int top = 80, string? lastAnswer = null, string? lastProblem = null) =>
        AndroidAnswerCorrection.Appended(AndroidFocusVision.Request(Description, Pngs(1, 2), Tree, AndroidScreenBrief.FlagKey, top, 2300, 1080,
            "Trip planner", null, "Pass swipe, picture 0: 3 stops.\n", ["swipe"], AndroidFocusAnswer.Judgements, AndroidFocusAnswer.Visibilities,
            AndroidFocusAnswer.Overlays, AndroidFocusAnswer.Informations, AndroidFocusAnswer.Confidences, AndroidFocusAnswer.EvidenceLimit,
            AndroidFocusAnswer.HiddenByLimit, cached: true), lastAnswer, lastProblem);

    private static ModelRequest Discovery(byte[]? picture = null, string? lastAnswer = null, string? lastProblem = null) =>
        AndroidInteractionVision.Request(picture ?? [1, 2, 3], 40, lastAnswer, lastProblem, cached: true);

    private static ModelRequest List(int views = 4, int columns = 2, string? lastAnswer = null, string? lastProblem = null) =>
        AndroidListVision.Request([1, 2, 3], views, columns, AndroidListAnswer.KindLimit, AndroidListAnswer.WordsLimit, lastAnswer, lastProblem,
            cached: true);

    private static readonly string[] Names =
        ["screen understanding", "route control", "moving content", "picker", "focus order", "discovery", "list"];

    // Each question asked twice with what changes from one ask to the next made different, then once with its last answer
    // and the fault in it.
    private static (ModelRequest First, ModelRequest Other, ModelRequest Again) Asks(string question) => question switch
    {
        "screen understanding" => (Understanding(), Understanding(pictures: 1, place: "an overlay over place 1"),
            Understanding(lastAnswer: LastAnswer, lastProblem: Fault)),
        "route control" => (Control(), Control(reference: false, top: 0), Control(lastAnswer: LastAnswer, lastProblem: Fault)),
        "moving content" => (Moving(), Moving(kept: 4, top: 0), Moving(lastAnswer: LastAnswer, lastProblem: Fault)),
        "picker" => (Picker(), Picker(panel: "[0,1200,1080,2300]", top: 0), Picker(lastAnswer: LastAnswer, lastProblem: Fault)),
        "focus order" => (Focus(), Focus(top: 0), Focus(lastAnswer: LastAnswer, lastProblem: Fault)),
        "discovery" => (Discovery(), Discovery(picture: [4, 5, 6]), Discovery(lastAnswer: LastAnswer, lastProblem: Fault)),
        "list" => (List(), List(views: 6, columns: 3), List(lastAnswer: LastAnswer, lastProblem: Fault)),
        _ => throw new ArgumentOutOfRangeException(nameof(question), question, null)
    };

    public static TheoryData<string> Questions() => [.. Names];

    // What a later ask can read from the cache: the instructions and the parts up to and including the last cache point,
    // with the answer's schema, whose change empties the cache.
    private static string CachedPrefix(ModelRequest request)
    {
        var parts = request.Parts!;
        var last = parts.Select((part, at) => (part, at)).LastOrDefault(item => item.part.CachePoint, (null!, -1)).at;
        var schema = JsonNode.Parse(AnthropicMessages.Build(Opus, request))!["output_config"]!.ToJsonString();
        return request.Instructions + "\n" + string.Concat(parts.Take(last + 1).Select(part => part.Text ?? "[picture " + part.Image!.Reference + "]")) +
            "\n" + schema;
    }

    [Theory]
    [MemberData(nameof(Questions))]
    public void EachQuestionIsAskedInTheCachingOrderWithItsCachePointsOnText(string question)
    {
        var request = Asks(question).First;
        var parts = request.Parts;

        Assert.NotNull(parts);
        Assert.InRange(request.CachePoints, 1, ModelRequest.MaxCachePoints);
        Assert.All(parts.Where(part => part.CachePoint), part => Assert.NotNull(part.Text));
        Assert.Equal(AndroidInteractionVision.ModelUse, request.Use);
        if (question is "discovery" or "list")
        {
            // These two have no project description; their instructions are the start that is the same at every ask.
            Assert.True(request.CacheInstructions);
            Assert.DoesNotContain(parts, part => part.CachePoint);
        }
        else
        {
            Assert.False(request.CacheInstructions);
            Assert.Equal(1, request.CachePoints);
            Assert.StartsWith("Project description, written by the tester.", parts[0].Text, StringComparison.Ordinal);
            Assert.True(parts[0].CachePoint);
            Assert.DoesNotContain("Project description, written by the tester.", request.Instructions, StringComparison.Ordinal);
        }

        // The pictures come after the words of the input, in order.
        var pictures = parts.Select((part, at) => (part, at)).Where(item => item.part.Image is not null).Select(item => item.at).ToList();
        Assert.NotEmpty(pictures);
        Assert.Equal(Enumerable.Range(pictures[0], pictures.Count), pictures);
        Assert.Equal(parts.Count - 1, pictures[^1]);
        request.SentParts();
    }

    [Theory]
    [MemberData(nameof(Questions))]
    public void TheCachedStartIsTheSameFromOneAskToTheNext(string question)
    {
        var (first, other, again) = Asks(question);

        Assert.Equal(CachedPrefix(first), CachedPrefix(other));
        Assert.Equal(CachedPrefix(first), CachedPrefix(again));
        // The two asks are different questions; only their start is the same.
        Assert.NotEqual(AndroidPlacementVision.QuestionSha256(first), AndroidPlacementVision.QuestionSha256(other));
    }

    [Theory]
    [InlineData("screen understanding")]
    [InlineData("route control")]
    [InlineData("moving content")]
    [InlineData("picker")]
    [InlineData("focus order")]
    public void TheCachedStartChangesWithTheProjectDescription(string question)
    {
        var first = Asks(question).First;
        IReadOnlyList<ModelPart> parts = [ModelPart.Words(first.Parts![0].Text!.Replace("Plans trips by bus.", "Plans trips by train.",
            StringComparison.Ordinal), cachePoint: true), .. first.Parts.Skip(1)];
        var changed = first with { Parts = parts, Input = string.Concat(parts.Where(part => part.Text is not null).Select(part => part.Text)) };

        Assert.NotEqual(CachedPrefix(first), CachedPrefix(changed));
    }

    [Fact]
    public void WhatChangesFromOneAskToTheNextIsInTheInputAfterTheCachePoint()
    {
        Assert.StartsWith("Pictures 1 to 2 are the place's scrolling content laid out at full length", Understanding().Parts![1].Text,
            StringComparison.Ordinal);
        Assert.StartsWith("There is no picture after picture 0.", Understanding(pictures: 1).Parts![1].Text, StringComparison.Ordinal);
        Assert.Contains("Place: an overlay over place 1\n", Understanding(place: "an overlay over place 1").Parts![1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Pictures 1 to", Understanding().Instructions, StringComparison.Ordinal);

        Assert.StartsWith("Picture 0 shows phone rows 80 to 2300 of a display 1080 phone pixels wide", Control().Parts![1].Text, StringComparison.Ordinal);
        Assert.Contains("Picture 1 is the place as the tester first saw it", Control().Parts![1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Picture 1 is", Control(reference: false).Parts![1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("phone rows 80", Control().Instructions, StringComparison.Ordinal);

        Assert.StartsWith("Picture 0 shows phone rows 80 to 2300", Moving().Parts![1].Text, StringComparison.Ordinal);
        Assert.Contains("Pictures 1 to 4 are the pictures of the area kept", Moving(kept: 4).Parts![1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("phone rows 80", Moving().Instructions, StringComparison.Ordinal);

        Assert.StartsWith("What opened: a window of the app. The picture shows phone rows 80 to 2300", Picker().Parts![1].Text,
            StringComparison.Ordinal);
        Assert.Contains("[0,1200,1080,2300]", Picker(panel: "[0,1200,1080,2300]").Parts![1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("[0,1200,1080,2300]", Picker(panel: "[0,1200,1080,2300]").Instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("phone rows 80", Picker().Instructions, StringComparison.Ordinal);

        Assert.StartsWith("The pictures show phone rows 80 to 2300", Focus().Parts![1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("phone rows 80", Focus().Instructions, StringComparison.Ordinal);

        Assert.StartsWith("The picture holds 6 views, 3 to a row.", List(views: 6, columns: 3).Parts![0].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("6 views", List(views: 6, columns: 3).Instructions, StringComparison.Ordinal);
    }

    // A part as it is sent: its words, or its picture's reference and bytes, and whether a cache point follows it.
    private static string Shown(ModelPart part) =>
        (part.CachePoint ? "[cache point] " : "") + (part.Text ?? "[picture " + part.Image!.Reference + ": " + Convert.ToHexString(part.Image.Content) + "]");

    [Theory]
    [MemberData(nameof(Questions))]
    public void TheQuestionAskedAgainEndsWithTheLastAnswerAndItsFaultAfterThePictures(string question)
    {
        var (first, _, again) = Asks(question);

        Assert.Equal(first.Instructions, again.Instructions);
        Assert.Equal(first.Parts!.Select(Shown), again.Parts!.Take(first.Parts!.Count).Select(Shown));
        Assert.Equal(first.Parts!.Count + 1, again.Parts!.Count);
        Assert.StartsWith(first.Input, again.Input, StringComparison.Ordinal);
        Assert.Equal("Your last answer to this same question could not be used, because " + Fault + ". Answer the same question again, in " +
            "the same JSON, keeping every rule and limit. Your last answer was:\n" + LastAnswer, again.Parts[^1].Text);
        Assert.False(again.Parts[^1].CachePoint);
        Assert.NotEqual(AndroidPlacementVision.QuestionSha256(first), AndroidPlacementVision.QuestionSha256(again));
        again.SentParts();
    }

    [Theory]
    [MemberData(nameof(Questions))]
    public void TheAnthropicBodyHasItsCachePointWhereTheRequestPutsIt(string question)
    {
        var body = JsonNode.Parse(AnthropicMessages.Build(Opus, Asks(question).First))!;
        var content = body["messages"]![0]!["content"]!.AsArray();
        var marked = content.Select((block, at) => (block, at)).Where(item => item.block!["cache_control"] is not null).Select(item => item.at).ToList();

        if (question is "discovery" or "list")
        {
            Assert.Equal("ephemeral", body["system"]![0]!["cache_control"]!["type"]!.GetValue<string>());
            Assert.Empty(marked);
        }
        else
        {
            Assert.Equal(System.Text.Json.JsonValueKind.String, body["system"]!.GetValueKind());
            Assert.Equal([0], marked);
            Assert.Equal("text", content[0]!["type"]!.GetValue<string>());
            Assert.StartsWith("Project description, written by the tester.", content[0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Questions))]
    public void TheTwoFormsAreDifferentQuestions(string question)
    {
        var old = question switch
        {
            "screen understanding" => OldUnderstanding(null, null),
            "route control" => OldControl(null, null),
            "moving content" => OldMoving(null, null),
            "picker" => OldPicker(null, null),
            "focus order" => OldFocus(null, null),
            "discovery" => AndroidInteractionVision.Request([1, 2, 3], 40),
            _ => AndroidListVision.Request([1, 2, 3], 4, 2, AndroidListAnswer.KindLimit, AndroidListAnswer.WordsLimit)
        };

        Assert.NotEqual(AndroidPlacementVision.QuestionSha256(old), AndroidPlacementVision.QuestionSha256(Asks(question).First));
    }
}
