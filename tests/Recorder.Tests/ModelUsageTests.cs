using Recorder.Analysis;

namespace Recorder.Tests;

/// <summary>
/// The model use recorded per question and per run (phase P of docs/architecture/android-exploration-pre-retest-plan.md):
/// the tokens each answer used as the service counted them, with the prompt cache's reads and writes within the input,
/// summed by question and by kind, and never estimated where an answer gave no counts.
/// </summary>
public sealed class ModelUsageTests
{
    private static ModelResponse Answer(int? input, int? output, int? read = null, int? write = null) =>
        new("{}", "end_turn", input, output, null, null) { CacheReadTokens = read, CacheWriteTokens = write };

    [Fact]
    public void AnAnswerFromAnthropicGivesItsCacheReadsAndWritesWithinItsInput()
    {
        var usage = ModelUsage.Of(Answer(24_700, 310, read: 7_200, write: 0));

        Assert.Equal(new ModelUsage(1, 1, 24_700, 310, 1, 7_200, 0), usage);
        Assert.Equal("1 answer: 24,700 input tokens, of which 7,200 read from the prompt cache and 0 written to it, and 310 output tokens, with no cost estimate, as the profile has no prices, or no cache prices, for them",
            usage.Words());
    }

    [Fact]
    public void AnAnswerWithoutCacheCountsSaysSoAndIsNotTakenAsNoCaching()
    {
        Assert.Equal("1 answer: 900 input tokens, with no prompt cache counts given, and 40 output tokens, with no cost estimate, as the profile has no prices, or no cache prices, for them", ModelUsage.Of(Answer(900, 40)).Words());
    }

    [Fact]
    public void AnAnswerWithoutTokenCountsIsCountedAsAnAnswerAndNeverEstimated()
    {
        var none = ModelUsage.Of(Answer(null, null));
        Assert.Equal(new ModelUsage(1, 0, 0, 0, 0, 0, 0), none);
        Assert.Equal("1 answer, which gave no token counts", none.Words());

        var both = ModelUsage.Of(Answer(1_000, 50, read: 0, write: 800)) + none;
        Assert.Equal("2 answers: 1,000 input tokens, of which 0 read from the prompt cache and 800 written to it, and 50 output tokens " +
            "(1 answer gave no token counts), with no cost estimate, as the profile has no prices, or no cache prices, for them", both.Words());
    }

    [Fact]
    public void AnswersSomeWithoutCacheCountsSayHowManyGaveThem()
    {
        var usage = ModelUsage.Of(Answer(1_000, 50, read: 600, write: 0)) + ModelUsage.Of(Answer(2_000, 60));
        Assert.Equal("2 answers: 3,000 input tokens, of which 600 read from the prompt cache and 0 written to it (cache counts given by 1 " +
            "of the 2 answers counted), and 110 output tokens, with no cost estimate, as the profile has no prices, or no cache prices, for them", usage.Words());
    }

    [Fact]
    public void AQuestionAskedAgainCountsBothAnswers()
    {
        var question = new ModelUsageTally();
        question.Add(Answer(24_000, 300, read: 0, write: 7_000));
        question.Add(Answer(24_400, 320, read: 7_000, write: 0));

        Assert.Equal(new ModelUsage(2, 2, 48_400, 620, 2, 7_000, 7_000), question.Total);
    }

    [Fact]
    public void ARunSumsItsQuestionsByKindInTheOrderEachKindWasFirstAsked()
    {
        var run = new ModelUsageTally();
        Assert.Equal("no model question was asked.", run.RunWords());

        run.Add("placement", ModelUsage.Of(Answer(24_000, 300, read: 0, write: 7_000)));
        run.Add("screen understanding", ModelUsage.Of(Answer(5_000, 900)));
        run.Add("placement", ModelUsage.Of(Answer(24_400, 320, read: 7_000, write: 0)) + ModelUsage.Of(Answer(24_500, 330, read: 7_000, write: 0)));

        Assert.Equal(["placement", "screen understanding"], run.Kinds.Select(kind => kind.Kind));
        Assert.Equal(2, run.Kinds[0].Questions);
        Assert.Equal(new ModelUsage(4, 4, 77_900, 1_850, 3, 14_000, 7_000), run.Total);
        Assert.Equal("the model was asked 3 times, with 4 answers: 77,900 input tokens, of which 14,000 read from the prompt cache and " +
            "7,000 written to it (cache counts given by 3 of the 4 answers counted), and 1,850 output tokens, with no cost estimate, as " +
            "the profile has no prices, or no cache prices, for them. By kind of question: " +
            "placement, asked 2 times, with 3 answers: 72,900 input tokens, of which 14,000 read from the prompt cache and 7,000 written " +
            "to it, and 950 output tokens, with no cost estimate, as the profile has no prices, or no cache prices, for them; screen " +
            "understanding, asked once, with 1 answer: 5,000 input tokens, with no prompt cache counts given, and 900 output tokens, with " +
            "no cost estimate, as the profile has no prices, or no cache prices, for them.",
            run.RunWords());
    }

    [Fact]
    public void AnswersAddedAtTheSameTimeAreAllCounted()
    {
        var run = new ModelUsageTally();
        Parallel.For(0, 1_000, _ => run.Add("placement", ModelUsage.Of(Answer(10, 1, read: 2, write: 3))));

        Assert.Equal(new ModelUsage(1_000, 1_000, 10_000, 1_000, 1_000, 2_000, 3_000), run.Total);
        Assert.Equal(1_000, run.Kinds.Single().Questions);
    }

    private static ModelProfile Claude(string model, ServicePrices? prices) =>
        AnthropicSettings.ProjectProfile(AnthropicSettings.Model("claude-opus-5-5")!, null) with { Model = model, Prices = prices };

    [Fact]
    public void AnAnswerIsPricedAtTheProfilesPricesWithItsCacheReadsAndWritesAtTheCachePrices()
    {
        var opus = AnthropicSettings.ProjectProfile(AnthropicSettings.Model("claude-opus-5-5")!, null);
        var usage = ModelUsage.Of(Answer(24_700, 310, read: 7_200, write: 1_000), opus);

        // 16,500 at $4, 7,200 at $0.20, 1,000 at $5 and 310 at $20 per million; with no cache, 24,700 at $4.
        Assert.Equal(((16_500 * 4.0) + (7_200 * 0.20) + (1_000 * 5.0) + (310 * 20.0)) / 1_000_000, usage.Cost, 12);
        Assert.Equal(((24_700 * 4.0) + (310 * 20.0)) / 1_000_000, usage.CostWithoutCache, 12);
        Assert.Equal(1, usage.Priced);
        Assert.Equal("1 answer: 24,700 input tokens, of which 7,200 read from the prompt cache and 1,000 written to it, and 310 output " +
            "tokens, estimated at US$0.0786 (US$0.1050 with no prompt cache) at the profile's prices", usage.Words());
    }

    [Fact]
    public void ALongPromptIsPricedAtTheLongPromptsCachePrices()
    {
        var haiku = AnthropicSettings.ProjectProfile(AnthropicSettings.Model("claude-haiku-5-5")!, null);
        var usage = ModelUsage.Of(Answer(150_000, 1_000, read: 100_000, write: 0), haiku);

        Assert.Equal(((50_000 * 0.50) + (100_000 * 0.05) + (1_000 * 2.50)) / 1_000_000, usage.Cost, 12);
        Assert.Equal(((150_000 * 0.50) + (1_000 * 2.50)) / 1_000_000, usage.CostWithoutCache, 12);
    }

    [Fact]
    public void AProfileWithoutCachePricesGetsTheRecordersOnlyWhereItsOtherPricesAreTheRecordersAndSaysSo()
    {
        var answer = Answer(24_700, 310, read: 7_200, write: 0);
        var listed = ModelUsage.Of(answer, Claude("claude-opus-5-5", new ServicePrices(4, 20)));
        Assert.Equal(1, listed.Priced);
        Assert.Equal(1, listed.ListedCachePrices);
        Assert.EndsWith("at the profile's prices and, for 1 answer, the recorder's cache prices for its model, as the profile holds none",
            listed.Words(), StringComparison.Ordinal);

        // Other prices, or a model the recorder does not list, are not given the recorder's cache prices: no estimate.
        Assert.Equal(0, ModelUsage.Of(answer, Claude("claude-opus-5-5", new ServicePrices(5, 25))).Priced);
        Assert.Equal(0, ModelUsage.Of(answer, Claude("claude-opus-9", new ServicePrices(4, 20))).Priced);
        Assert.Equal(0, ModelUsage.Of(answer, Claude("claude-opus-5-5", null)).Priced);
        Assert.EndsWith(", with no cost estimate, as the profile has no prices, or no cache prices, for them",
            ModelUsage.Of(answer, Claude("claude-opus-5-5", new ServicePrices(5, 25))).Words(), StringComparison.Ordinal);

        // An answer that did not use the cache needs no cache prices.
        Assert.Equal(1, ModelUsage.Of(Answer(1_000, 10, read: 0, write: 0), Claude("claude-opus-9", new ServicePrices(4, 20))).Priced);
        Assert.Equal(1, ModelUsage.Of(Answer(1_000, 10), Claude("claude-opus-9", new ServicePrices(4, 20))).Priced);
    }

    [Fact]
    public void ARunSaysHowManyAnswersCouldNotBePricedAndPricesTheRest()
    {
        var opus = AnthropicSettings.ProjectProfile(AnthropicSettings.Model("claude-opus-5-5")!, null);
        var question = new ModelUsageTally();
        question.Add(Answer(1_000_000, 0, read: 0, write: 0), opus);
        question.Add(Answer(1_000_000, 0, read: 1_000_000, write: 0), Claude("claude-opus-5-5", new ServicePrices(5, 25)));

        Assert.Equal(1, question.Total.Priced);
        Assert.Equal(4.0, question.Total.Cost, 12);
        Assert.EndsWith("estimated at US$4.00 (US$4.00 with no prompt cache) at the profile's prices (1 answer counted not priced, as the " +
            "profile has no prices, or no cache prices, for them)", question.Total.Words(), StringComparison.Ordinal);
    }

    [Fact]
    public void CachePricesAreReadAndWrittenWithTheProfilesPrices()
    {
        var haiku = AnthropicSettings.Model("claude-haiku-5-5")!.Prices;
        var json = haiku.ToJson();

        Assert.Equal(0.125, (double)json["cache"]!["writePerMillion"]!);
        Assert.Equal(0.05, (double)json["longPrompt"]!["cache"]!["readPerMillion"]!);
        Assert.Equal(haiku, ServicePrices.FromJson(System.Text.Json.Nodes.JsonNode.Parse(json.ToJsonString())));
        Assert.Null(ServicePrices.FromJson(System.Text.Json.Nodes.JsonNode.Parse("""{"inputPerMillion":4,"outputPerMillion":20,"cache":{"readPerMillion":0.2}}""")));
        Assert.Equal(new ServicePrices(4, 20), ServicePrices.FromJson(System.Text.Json.Nodes.JsonNode.Parse("""{"inputPerMillion":4,"outputPerMillion":20}""")));
    }
}
