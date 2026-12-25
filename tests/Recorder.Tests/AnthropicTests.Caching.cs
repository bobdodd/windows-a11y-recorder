using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Recorder.Analysis;

namespace Recorder.Tests;

/// <summary>
/// Prompt caching in the Messages request (phase P of
/// docs/architecture/android-exploration-pre-retest-plan.md): a request in
/// parts is sent in its order with its cache points, a request not in parts
/// is sent as before, and the cache counts of the answer are read.
/// </summary>
public sealed partial class AnthropicTests
{
    private static readonly ModelImage Reference = new("1", "image/png", [7, 7, 7]);
    private static readonly ModelImage Now = new("0", "image/png", [1, 2, 3]);

    // The order chosen on 19 Dec: the fixed system text, then the project
    // description and a cache point, then the known places with their
    // pictures and a cache point, then the screen now, its picture, and the
    // question last.
    private static ModelRequest InParts(string screen = "Tree now: a map and a sheet.\n", string question = "Where is the phone?") =>
        ModelRequest.InParts("stand-in-template", 1, "You place the phone.",
            [
                ModelPart.Words("Project description: a transit app.\n", cachePoint: true),
                ModelPart.Words("Known places, 1: Place 1, home; picture 1.\n"),
                ModelPart.Picture(Reference),
                ModelPart.Words("End of the known places.\n", cachePoint: true),
                ModelPart.Words(screen),
                ModelPart.Picture(Now),
                ModelPart.Words(question)
            ],
            ["description"], new HashSet<string>(), cacheInstructions: true);

    [Fact]
    public void A_request_not_in_parts_is_sent_and_recorded_as_before_with_no_cache_point()
    {
        var request = Request(new ModelImage("E2", "image/png", [1, 2, 3]));
        var body = ChatRequest.Build(Claude(), request);

        Assert.DoesNotContain("cache_control", body, StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.String, JsonDocument.Parse(body).RootElement.GetProperty("system").ValueKind);
        Assert.Equal(0, request.CachePoints);
        Assert.False(ChatRequest.Parameters(Claude(), request).ContainsKey("cache_points"));
    }

    [Fact]
    public void A_request_in_parts_is_sent_in_their_order_with_a_cache_point_on_the_last_block_of_each_marked_part()
    {
        var request = InParts();
        using var document = JsonDocument.Parse(ChatRequest.Build(Claude(), request));
        var root = document.RootElement;

        var system = Assert.Single(root.GetProperty("system").EnumerateArray());
        Assert.Equal("You place the phone.", system.GetProperty("text").GetString());
        Assert.Equal("ephemeral", system.GetProperty("cache_control").GetProperty("type").GetString());
        Assert.False(system.GetProperty("cache_control").TryGetProperty("ttl", out _));

        var content = Assert.Single(root.GetProperty("messages").EnumerateArray()).GetProperty("content").EnumerateArray().ToList();
        Assert.Equal(
            ["text", "text", "text", "image", "text", "text", "text", "image", "text"],
            content.Select(block => block.GetProperty("type").GetString()));
        Assert.Equal("Project description: a transit app.\n", content[0].GetProperty("text").GetString());
        Assert.Equal("Picture 1:", content[2].GetProperty("text").GetString());
        Assert.Equal("End of the known places.\n", content[4].GetProperty("text").GetString());
        Assert.Equal("Picture 0:", content[6].GetProperty("text").GetString());
        Assert.Equal("Where is the phone?", content[8].GetProperty("text").GetString());
        Assert.Equal([0, 4], content.Select((block, at) => (block, at)).Where(item => item.block.TryGetProperty("cache_control", out _)).Select(item => item.at));

        Assert.Equal(3, request.CachePoints);
        Assert.Equal("""["instructions",0,3]""", ChatRequest.Parameters(Claude(), request)["cache_points"]!.ToJsonString());
        Assert.Equal("Project description: a transit app.\nKnown places, 1: Place 1, home; picture 1.\nEnd of the known places.\nTree now: a map and a sheet.\nWhere is the phone?", request.Input);
        Assert.Equal([Reference, Now], request.Images);
    }

    [Fact]
    public void A_cache_point_on_a_picture_part_goes_on_the_picture()
    {
        var request = ModelRequest.InParts("stand-in-template", 1, "Describe.",
            [ModelPart.Words("Pictures of known places.\n"), ModelPart.Picture(Reference, cachePoint: true), ModelPart.Words("Now?")],
            ["description"], new HashSet<string>());
        using var document = JsonDocument.Parse(ChatRequest.Build(Claude(), request));
        var content = document.RootElement.GetProperty("messages")[0].GetProperty("content").EnumerateArray().ToList();

        Assert.Equal("image", content[2].GetProperty("type").GetString());
        Assert.True(content[2].TryGetProperty("cache_control", out _));
        Assert.False(content[1].TryGetProperty("cache_control", out _));
        Assert.Equal(JsonValueKind.String, document.RootElement.GetProperty("system").ValueKind);
    }

    [Fact]
    public void Two_questions_that_differ_only_after_the_last_cache_point_send_the_same_cached_prefix()
    {
        static JsonNode Prefix(ModelRequest request)
        {
            var body = JsonNode.Parse(ChatRequest.Build(Claude(), request))!.AsObject();
            var content = body["messages"]![0]!["content"]!.AsArray();
            // Everything Anthropic hashes up to the last cache point: the
            // schema and effort, the system prompt, and the blocks to it.
            return new JsonObject
            {
                ["output_config"] = body["output_config"]!.DeepClone(),
                ["system"] = body["system"]!.DeepClone(),
                ["blocks"] = new JsonArray([.. content.Take(5).Select(block => block!.DeepClone())])
            };
        }

        var first = InParts();
        var later = InParts("Tree now: the drawer is open.\n", "Where is the phone now?");

        Assert.Equal(Prefix(first).ToJsonString(), Prefix(later).ToJsonString());
        Assert.NotEqual(ChatRequest.Build(Claude(), first), ChatRequest.Build(Claude(), later));
        Assert.NotEqual(AndroidPlacementVision.QuestionSha256(first), AndroidPlacementVision.QuestionSha256(later));
    }

    [Fact]
    public void A_request_with_more_cache_points_than_Anthropic_takes_or_parts_that_disagree_is_not_built()
    {
        var five = ModelRequest.InParts("stand-in-template", 1, "Describe.",
            [.. Enumerable.Range(0, 4).Select(at => ModelPart.Words($"Part {at}.\n", cachePoint: true)), ModelPart.Words("Now?")],
            ["description"], new HashSet<string>(), cacheInstructions: true);
        var disagrees = InParts() with { Input = "Something else." };
        var notInParts = Request() with { CacheInstructions = true };

        Assert.Equal(5, five.CachePoints);
        Assert.Contains("at most 4", Assert.Throws<InvalidOperationException>(() => ChatRequest.Build(Claude(), five)).Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => ChatRequest.Build(Claude(), disagrees));
        Assert.Throws<InvalidOperationException>(() => ChatRequest.Build(Claude(), notInParts));
        Assert.Throws<ArgumentException>(() => ModelPart.Words(""));
        Assert.Throws<ArgumentException>(() => ModelRequest.InParts("stand-in-template", 1, "Describe.", [], ["description"], new HashSet<string>()));
    }

    [Fact]
    public void A_local_model_is_sent_the_parts_in_the_same_order_without_cache_points()
    {
        var (settings, _) = AnalysisSettingsFile.Parse(Settings(
            """{ "name": "LAN", "endpoint": "http://192.168.1.50:8080", "model": "qwen", "capabilities": ["text", "image"] }"""));
        var body = ChatRequest.Build(settings.Profiles[0], InParts());
        using var document = JsonDocument.Parse(body);
        var content = document.RootElement.GetProperty("messages")[1].GetProperty("content").EnumerateArray().ToList();

        Assert.DoesNotContain("cache_control", body, StringComparison.Ordinal);
        Assert.False(document.RootElement.GetProperty("cache_prompt").GetBoolean());
        Assert.Equal(
            ["text", "text", "text", "image_url", "text", "text", "text", "image_url", "text"],
            content.Select(block => block.GetProperty("type").GetString()));
        Assert.Equal("You place the phone.", document.RootElement.GetProperty("messages")[0].GetProperty("content").GetString());
    }

    [Fact]
    public void The_question_hash_holds_the_parts_order_but_not_the_cache_points()
    {
        var request = InParts();
        var unmarked = ModelRequest.InParts("stand-in-template", 1, "You place the phone.",
            [.. request.Parts!.Select(part => part.Image is { } image ? ModelPart.Picture(image) : ModelPart.Words(part.Text!))],
            ["description"], new HashSet<string>());
        var moved = ModelRequest.InParts("stand-in-template", 1, "You place the phone.",
            [
                ModelPart.Words("Project description: a transit app.\n"),
                ModelPart.Words("Known places, 1: Place 1, home; picture 1.\n"),
                ModelPart.Words("End of the known places.\n"),
                ModelPart.Picture(Reference),
                ModelPart.Words("Tree now: a map and a sheet.\n"),
                ModelPart.Picture(Now),
                ModelPart.Words("Where is the phone?")
            ],
            ["description"], new HashSet<string>());
        var plain = new ModelRequest("stand-in-template", 1, "You place the phone.", request.Input, request.Images, ["description"], new HashSet<string>());

        Assert.Equal(request.Input, moved.Input);
        Assert.Equal(AndroidPlacementVision.QuestionSha256(request), AndroidPlacementVision.QuestionSha256(unmarked));
        Assert.NotEqual(AndroidPlacementVision.QuestionSha256(request), AndroidPlacementVision.QuestionSha256(moved));
        Assert.NotEqual(AndroidPlacementVision.QuestionSha256(request), AndroidPlacementVision.QuestionSha256(plain));
    }

    // A streamed answer whose usage gives cache counts, as Anthropic's
    // prompt caching documentation names them (checked 2026-12-25).
    private static string CachedStream(int input, int written, int read)
    {
        var text = new StringBuilder();
        var usage = new JsonObject { ["input_tokens"] = input, ["cache_creation_input_tokens"] = written, ["cache_read_input_tokens"] = read, ["output_tokens"] = 1 };
        text.Append(Event("message_start", new JsonObject
        {
            ["type"] = "message_start",
            ["message"] = new JsonObject
            {
                ["id"] = "msg_1", ["type"] = "message", ["role"] = "assistant", ["content"] = new JsonArray(),
                ["model"] = "claude-opus-5-5", ["stop_reason"] = null, ["usage"] = usage
            }
        }.ToJsonString()));
        text.Append(Event("content_block_start", """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}"""));
        text.Append(Event("content_block_delta", """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"{\"description\": []}"}}"""));
        text.Append(Event("content_block_stop", """{"type":"content_block_stop","index":0}"""));
        text.Append(Event("message_delta", """{"type":"message_delta","delta":{"stop_reason":"end_turn","stop_sequence":null},"usage":{"output_tokens":90}}"""));
        text.Append(Event("message_stop", """{"type":"message_stop"}"""));
        return text.ToString();
    }

    [Fact]
    public async Task A_streamed_answer_gives_the_tokens_read_from_and_written_to_the_cache_within_its_input()
    {
        var service = new Service(_ => Streamed(CachedStream(input: 3100, written: 4700, read: 2500)), _ => Streamed(CachedStream(input: 3150, written: 0, read: 7200)));
        var endpoint = Endpoint(service);
        var body = ChatRequest.Build(Claude(), InParts());

        var first = await endpoint.CompleteAsync(Claude(), body, Token);
        var second = await endpoint.CompleteAsync(Claude(), body, Token);

        Assert.Equal(body, service.Requests[0].Body);
        Assert.Equal(10300, first.PromptTokens);
        Assert.Equal(4700, first.CacheWriteTokens);
        Assert.Equal(2500, first.CacheReadTokens);
        Assert.Equal(10350, second.PromptTokens);
        Assert.Equal(0, second.CacheWriteTokens);
        Assert.Equal(7200, second.CacheReadTokens);
        Assert.Equal(90, second.CompletionTokens);
    }

    [Fact]
    public async Task An_answer_without_cache_counts_gives_none()
    {
        var response = await Endpoint(new Service(_ => Streamed(Stream()))).CompleteAsync(Claude(), "{}", Token);

        Assert.Equal(2040, response.PromptTokens);
        Assert.Null(response.CacheReadTokens);
        Assert.Null(response.CacheWriteTokens);
    }

    [Fact]
    public void A_whole_answer_gives_its_cache_counts_too()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK);
        var whole = AnthropicMessages.ReadWhole(response,
            """{"content":[{"type":"text","text":"{}"}],"stop_reason":"end_turn","model":"claude-opus-5-5","usage":{"input_tokens":50,"cache_creation_input_tokens":0,"cache_read_input_tokens":100000,"output_tokens":5}}""",
            12);

        Assert.Equal(100050, whole.PromptTokens);
        Assert.Equal(100000, whole.CacheReadTokens);
        Assert.Equal(0, whole.CacheWriteTokens);
    }

    [Fact]
    public void The_placement_question_in_the_caching_order_has_its_cache_points_on_the_description_and_the_known_places()
    {
        var request = AndroidPlacementTests.Placement(cached: true, homePicture: [1, 2, 3]);
        using var document = JsonDocument.Parse(AndroidPlacementVision.Build(Claude(), request, Recorder.Collectors.Android.AndroidPlacementModelAnswer.Answers,
            Recorder.Collectors.Android.AndroidPlacementModelAnswer.NewKinds, Recorder.Collectors.Android.AndroidPlacementModelAnswer.Confidences,
            Recorder.Collectors.Android.AndroidPlacementModelAnswer.Waits));
        var root = document.RootElement;

        Assert.Equal(JsonValueKind.String, root.GetProperty("system").ValueKind);
        var content = Assert.Single(root.GetProperty("messages").EnumerateArray()).GetProperty("content").EnumerateArray().ToList();
        var marked = content.Where(block => block.TryGetProperty("cache_control", out _)).ToList();
        Assert.Equal(2, marked.Count);
        Assert.All(marked, block => Assert.Equal("text", block.GetProperty("type").GetString()));
        Assert.StartsWith("Project description", marked[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.StartsWith("Known places", marked[1].GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.StartsWith("Where is the phone now?", content[^1].GetProperty("text").GetString(), StringComparison.Ordinal);
    }
}
