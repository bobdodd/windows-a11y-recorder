using System.Globalization;
using System.Net.Http.Headers;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Recorder.Analysis;

/// <summary>A picture given to a model, with its evidence reference.</summary>
public sealed record ModelImage(string Reference, string MediaType, byte[] Content);

/// <summary>
/// One part of a request's input, in the order it is sent: a text, or a
/// picture with its evidence reference. Where <see cref="CachePoint"/> is
/// set, a provider that caches prompts is asked to cache everything up to
/// and including this part (Anthropic's prompt caching; a provider that
/// does not cache sends the part the same without it).
/// </summary>
public sealed record ModelPart
{
    private ModelPart(string? text, ModelImage? image, bool cachePoint)
    {
        Text = text;
        Image = image;
        CachePoint = cachePoint;
    }

    /// <summary>The part's text, or null for a picture.</summary>
    public string? Text { get; }

    /// <summary>The part's picture, or null for a text.</summary>
    public ModelImage? Image { get; }

    /// <summary>Whether a cache point follows this part.</summary>
    public bool CachePoint { get; }

    /// <summary>A text part; an empty text cannot be sent.</summary>
    public static ModelPart Words(string text, bool cachePoint = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        return new(text, null, cachePoint);
    }

    // The input of a request not in parts, sent as it always was, even
    // where it is empty.
    internal static ModelPart Input(string text) => new(text, null, false);

    /// <summary>A picture part, sent after a line "Picture reference:" as every picture is.</summary>
    public static ModelPart Picture(ModelImage image, bool cachePoint = false)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new(null, image, cachePoint);
    }
}

/// <summary>
/// One request a step makes: its prompt template and version, the
/// instructions, the input, the pictures, the sections the output must
/// have, and the evidence references the input contains.
/// </summary>
public sealed record ModelRequest(
    string PromptTemplate,
    int PromptTemplateVersion,
    string Instructions,
    string Input,
    IReadOnlyList<ModelImage> Images,
    IReadOnlyList<string> Sections,
    IReadOnlySet<string> InputReferences)
{
    public string Capability => Images.Count > 0 ? ModelCapabilities.Image : ModelCapabilities.Text;

    /// <summary>
    /// What the step uses a model for (<see cref="ModelUses"/>): report
    /// analysis, unless a check says otherwise. The worker asks the model
    /// the task was queued with for that use, and none where the project's
    /// settings now choose no model for it. It is not part of the request
    /// sent.
    /// </summary>
    public string Use { get; init; } = ModelUses.Report;

    /// <summary>
    /// The forms a statement may take, where the step's answer gives each
    /// statement a form, or null where it does not, as for every step but
    /// those of the report's second chapter (recording-summary.md, "The
    /// layered report", "Chapter 2's form, as built").
    /// </summary>
    public IReadOnlyList<string>? Forms { get; init; }

    /// <summary>
    /// The sections whose statements each name, first, the statement of
    /// the input they are about, as "about", one of the input's
    /// references beginning with this prefix; null for every step but the
    /// layers, whose elaborations and corrections name the knowledge
    /// statement they add to. The 2edb728 and 4048f30 runs on the target
    /// machine, 2026-10-18: asked to cite that number first in the
    /// evidence, every answer wrote it in the text instead.
    /// </summary>
    public IReadOnlyList<string>? AboutSections { get; init; }

    /// <summary>The prefix of the references an "about" may name, such as "K".</summary>
    public string AboutPrefix { get; init; } = "K";

    /// <summary>
    /// The profile's sampling options left out of this step's request. The
    /// steps that write the report leave out the presence penalty, which
    /// is for the steps that describe a moment, where answers looped: on the
    /// target machine on 2026-10-17 the story of a visit, sent with it, came
    /// back with every section empty, and the same request without it gave
    /// 27 statements (owner, the same day).
    /// </summary>
    public IReadOnlySet<string> SamplingLeftOut { get; init; } = NoOptions;

    /// <summary>
    /// Whether the answer must hold at least one statement: an answer with
    /// none is refused, and recovered from as a loop is (owner, 2026-10-17).
    /// </summary>
    public bool NeedsStatements { get; init; }

    /// <summary>
    /// Whether the answer's wording is checked by <see cref="WordingCheck"/>:
    /// no reference in a statement's text that it does not cite, and NVDA's
    /// speech never stated as fact. An answer that fails is recovered from
    /// as one with no statement is (owner, 2026-10-18).
    /// </summary>
    public bool ChecksWording { get; init; }

    /// <summary>
    /// The fixed answers of a check's question (android-vision-checks.md,
    /// "Keeping it repeatable", point 2), or null for a step answered in
    /// sections of statements. Where given, the answer is a JSON object
    /// with a "reason", one sentence saying what shows it, and then an
    /// "answer", one of these; an answer outside the set is refused, never
    /// patched.
    /// The step then has no sections.
    /// </summary>
    public IReadOnlyList<string>? Answers { get; init; }

    /// <summary>
    /// Whether an accepted answer to the same request, by the same model,
    /// server build and settings, may be reused from any task, not only the
    /// one a task runs again: a check's answer is kept by its request
    /// (android-vision-checks.md, "Keeping it repeatable", point 4), so a
    /// report run again asks nothing that has been asked.
    /// </summary>
    public bool ReusedAcrossTasks { get; init; }

    /// <summary>
    /// What a check keeps its answer against beside the request, or null:
    /// for the check of images with no text alternative, the image's own
    /// pixels and the text beside it (android-checks.md, step 20, rule 4),
    /// so that the same image is given the first answer again where the
    /// picture round it differs. It is kept with the attempt and is not
    /// part of the request sent.
    /// </summary>
    public byte[]? Signature { get; init; }

    /// <summary>
    /// The input in the order it is sent, with its cache points, or null
    /// for the input and then each picture, as every request was before
    /// prompt caching. Where given, <see cref="ModelRequest.Input"/> is its
    /// texts joined and <see cref="ModelRequest.Images"/> its pictures in
    /// order, as <see cref="InParts"/> makes them, so that a request in
    /// parts is hashed, counted and checked as any other.
    /// </summary>
    public IReadOnlyList<ModelPart>? Parts { get; init; }

    /// <summary>Whether a cache point follows the instructions.</summary>
    public bool CacheInstructions { get; init; }

    /// <summary>
    /// The most cache points one request may have: Anthropic refuses a
    /// request with more (prompt caching documentation, checked
    /// 2026-12-25).
    /// </summary>
    public const int MaxCachePoints = 4;

    /// <summary>The request's cache points: after the instructions, and after each part that has one.</summary>
    public int CachePoints => (CacheInstructions ? 1 : 0) + (Parts?.Count(part => part.CachePoint) ?? 0);

    /// <summary>
    /// A request whose input is sent in parts, in their order: its input
    /// is the parts' texts joined, and its pictures the parts' pictures.
    /// </summary>
    public static ModelRequest InParts(
        string promptTemplate,
        int promptTemplateVersion,
        string instructions,
        IReadOnlyList<ModelPart> parts,
        IReadOnlyList<string> sections,
        IReadOnlySet<string> inputReferences,
        bool cacheInstructions = false)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0)
        {
            throw new ArgumentException("A request in parts needs at least one part.", nameof(parts));
        }

        return new ModelRequest(
            promptTemplate,
            promptTemplateVersion,
            instructions,
            string.Concat(parts.Where(part => part.Text is not null).Select(part => part.Text)),
            [.. parts.Where(part => part.Image is not null).Select(part => part.Image!)],
            sections,
            inputReferences)
        {
            Parts = parts,
            CacheInstructions = cacheInstructions
        };
    }

    /// <summary>
    /// The request's parts in the order they are sent: its own where it is
    /// in parts, which must agree with its input and pictures and have at
    /// most <see cref="MaxCachePoints"/> cache points, or else its input
    /// and then each picture.
    /// </summary>
    public IReadOnlyList<ModelPart> SentParts()
    {
        if (Parts is not { } parts)
        {
            if (CacheInstructions)
            {
                throw new InvalidOperationException("Only a request in parts may ask for a cache point.");
            }

            return [ModelPart.Input(Input), .. Images.Select(image => ModelPart.Picture(image))];
        }

        if (CachePoints > MaxCachePoints)
        {
            throw new InvalidOperationException($"A request has {CachePoints} cache points; at most {MaxCachePoints} may be sent.");
        }

        var texts = string.Concat(parts.Where(part => part.Text is not null).Select(part => part.Text));
        var pictures = parts.Where(part => part.Image is not null).Select(part => part.Image!).ToList();
        if (!string.Equals(texts, Input, StringComparison.Ordinal) || !pictures.SequenceEqual(Images))
        {
            throw new InvalidOperationException("A request's parts do not agree with its input and pictures; build it with ModelRequest.InParts.");
        }

        return parts;
    }

    private static readonly IReadOnlySet<string> NoOptions = new HashSet<string>(StringComparer.Ordinal);
}

/// <summary>
/// What the server answered. <see cref="StoppedBecause"/> is set where the
/// worker stopped the answer as it arrived, saying why; the answer is then
/// what had arrived, with no finish reason, token counts, or timings.
/// </summary>
public sealed record ModelResponse(
    string? Content,
    string? FinishReason,
    int? PromptTokens,
    int? CompletionTokens,
    double? PromptMilliseconds,
    double? CompletionMilliseconds,
    string? StoppedBecause = null)
{
    /// <summary>
    /// What the model thought before its answer, where thinking was on and
    /// the server gave it apart from the answer (llama.cpp's
    /// <c>reasoning_content</c>); null where it gave none. It is not part of
    /// the answer and is not checked.
    /// </summary>
    public string? Reasoning { get; init; }

    /// <summary>The ID the service gave the response, where it gives one (Anthropic's <c>request-id</c>).</summary>
    public string? RequestId { get; init; }

    /// <summary>The model the service says wrote the answer, where it says (Anthropic's <c>model</c>).</summary>
    public string? ResponseModel { get; init; }

    /// <summary>
    /// Of <see cref="PromptTokens"/>, those read from the prompt cache, where
    /// the service says (Anthropic's <c>cache_read_input_tokens</c>); null
    /// where it does not.
    /// </summary>
    public int? CacheReadTokens { get; init; }

    /// <summary>
    /// Of <see cref="PromptTokens"/>, those written to the prompt cache,
    /// where the service says (Anthropic's
    /// <c>cache_creation_input_tokens</c>); null where it does not.
    /// </summary>
    public int? CacheWriteTokens { get; init; }
}

/// <summary>A failure reported by, or in reaching, a model server.</summary>
public sealed class ModelEndpointException(string message, Exception? inner = null, bool refused = false) : Exception(message, inner)
{
    /// <summary>
    /// Whether the server refused the request itself, as with a request
    /// longer than its context: the same request would be refused again.
    /// </summary>
    public bool Refused { get; } = refused;
}

/// <summary>
/// A server the worker sends requests to: an OpenAI-compatible chat
/// completions endpoint, with llama.cpp's router requests for loading and
/// unloading a model and its properties request for the server's build.
/// </summary>
public interface IModelEndpoint
{
    Task<ModelResponse> CompleteAsync(ModelProfile profile, string body, CancellationToken cancellationToken);

    /// <summary>
    /// Sends the request, giving the output to <paramref name="watch"/> as
    /// it arrives; where the watch gives a reason, the answer is stopped
    /// there. An endpoint that cannot watch its output gives it whole.
    /// </summary>
    Task<ModelResponse> CompleteAsync(
        ModelProfile profile,
        string body,
        Func<string, string?>? watch,
        CancellationToken cancellationToken) =>
        CompleteAsync(profile, body, cancellationToken);

    /// <summary>
    /// The server's default sampling settings for the profile's model, as
    /// it reports them, or null where it does not say.
    /// </summary>
    Task<JsonObject?> ServerSamplingAsync(ModelProfile profile, CancellationToken cancellationToken) =>
        Task.FromResult<JsonObject?>(null);

    /// <summary>The server's build, or null where it does not say.</summary>
    Task<string?> ServerBuildAsync(ModelProfile profile, CancellationToken cancellationToken);

    Task LoadAsync(ModelProfile profile, CancellationToken cancellationToken);

    Task UnloadAsync(ModelProfile profile, CancellationToken cancellationToken);
}

/// <summary>Protects the API key a profile holds.</summary>
public interface IApiKeyProtector
{
    string Protect(string apiKey);

    string Unprotect(string protectedApiKey);
}

/// <summary>
/// Protects an API key for the signed-in Windows user with the Data
/// Protection API, as the catalog password is protected.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class CurrentUserApiKeyProtector : IApiKeyProtector
{
    private static readonly byte[] Entropy = "windows-a11y-recorder/model-api-key"u8.ToArray();

    public string Protect(string apiKey) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(apiKey), Entropy, DataProtectionScope.CurrentUser));

    public string Unprotect(string protectedApiKey) =>
        Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protectedApiKey), Entropy, DataProtectionScope.CurrentUser));
}

/// <summary>
/// Builds the body of a chat completions request. Every request asks for no
/// randomness beyond the profile's settings, a fixed seed, no reuse of the
/// prompt cache, and output held to the step's JSON schema. The body is
/// built once, hashed, and sent exactly as hashed.
/// </summary>
public static class ChatRequest
{
    /// <param name="oneLine">
    /// Whether the answer is held to JSON on one line by the recorder's own
    /// grammar, sent in place of the schema; for a trial only, until it is
    /// tried on the target machine (recording-summary.md, "The layered
    /// report").
    /// </param>
    public static string Build(ModelProfile profile, ModelRequest request, bool oneLine = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(request);
        if (profile.SendsToAnthropic)
        {
            return oneLine
                ? throw new ArgumentException("The one-line grammar is llama.cpp's; a profile that sends to Anthropic cannot use it.", nameof(oneLine))
                : AnthropicMessages.Build(profile, request);
        }

        // The parts in their order. llama.cpp is asked not to cache the
        // prompt, so the cache points are not sent.
        var content = new JsonArray();
        foreach (var part in request.SentParts())
        {
            if (part.Image is not { } image)
            {
                content.Add(new JsonObject { ["type"] = "text", ["text"] = part.Text });
                continue;
            }

            content.Add(new JsonObject { ["type"] = "text", ["text"] = $"Picture {image.Reference}:" });
            content.Add(new JsonObject
            {
                ["type"] = "image_url",
                ["image_url"] = new JsonObject
                {
                    ["url"] = $"data:{image.MediaType};base64,{Convert.ToBase64String(image.Content)}"
                }
            });
        }

        var body = new JsonObject
        {
            ["model"] = profile.Model,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = request.Instructions },
                new JsonObject { ["role"] = "user", ["content"] = content }),
            ["temperature"] = profile.Generation.Temperature,
            ["seed"] = profile.Generation.Seed,
            ["max_tokens"] = profile.Generation.MaxTokens,
            // Streamed, so that the worker can stop an answer that repeats
            // itself (analysis-runner.md, "Sampling options").
            ["stream"] = true,
            ["stream_options"] = new JsonObject { ["include_usage"] = true },
            ["cache_prompt"] = false,
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_object",
                ["schema"] = StepSchema(request)
            }
        };
        if (oneLine)
        {
            body.Remove("response_format");
            body["grammar"] = AnswerGrammar.For(request.Sections);
        }

        // Thinking is asked for or turned off in so many words, as models
        // differ in which they do when not told: Qwen3.6 thinks, Gemma 4
        // does not (Unsloth's Gemma 4 guide, "Thinking mode").
        body["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = profile.Generation.Thinking };

        foreach (var (option, value) in profile.Generation.Sampling)
        {
            body[option] = value;
        }

        return body.ToJsonString();
    }

    /// <summary>The JSON schema a step's answer is held to.</summary>
    public static JsonObject StepSchema(ModelRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Answers is { } answers)
        {
            return ClosedAnswer.Schema(answers);
        }

        return ClaimCheck.Schema(request.Sections, request.Forms, request.AboutSections,
            request.AboutSections is null ? null : [.. request.InputReferences.Where(reference => IsAbout(reference, request.AboutPrefix)).OrderBy(Number)]);
    }

    /// <summary>The generation settings as recorded with an attempt.</summary>
    public static JsonObject Parameters(ModelProfile profile, ModelRequest request)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(request);
        if (profile.SendsToAnthropic)
        {
            return AnthropicMessages.Parameters(profile, request);
        }

        return new JsonObject
        {
            ["temperature"] = profile.Generation.Temperature,
            ["seed"] = profile.Generation.Seed,
            ["max_tokens"] = profile.Generation.MaxTokens,
            ["cache_prompt"] = false,
            ["thinking"] = profile.Generation.Thinking,
            ["sampling"] = AnalysisSettingsFile.GenerationSampling(profile.Generation),
            ["sections"] = new JsonArray([.. request.Sections.Select(section => JsonValue.Create(section))]),
            ["images"] = request.Images.Count
        }.WithAnswers(request);
    }

    // A reference an "about" may name: the prefix, then digits.
    internal static bool IsAbout(string reference, string prefix) =>
        reference.Length > prefix.Length && reference.StartsWith(prefix, StringComparison.Ordinal) && reference.AsSpan(prefix.Length).IndexOfAnyExceptInRange('0', '9') < 0;

    private static int Number(string reference) =>
        int.TryParse(reference.AsSpan(1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : int.MaxValue;

    public static string Sha256(string body) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
}

/// <summary>
/// The model endpoint over HTTP. Before each request, the endpoint's host is
/// resolved and refused if any address is outside the local network; a
/// profile that sends to Anthropic is sent only to Anthropic's fixed
/// address (EndpointPolicy).
/// </summary>
/// <param name="loadTimeout">How long a locally served model may take to load; 15 minutes when null.</param>
/// <param name="loadPoll">How often its state is read while it loads; 2 seconds when null.</param>
/// <param name="busyWait">
/// How long to wait before asking Anthropic again when it is busy and does
/// not say how long; 30 seconds when null.
/// </param>
public sealed class HttpModelEndpoint(
    HttpClient client,
    IApiKeyProtector? keys,
    TimeSpan? loadTimeout = null,
    TimeSpan? loadPoll = null,
    TimeSpan? busyWait = null) : IModelEndpoint
{
    /// <summary>How long a locally served model may take to load, unless set.</summary>
    public static readonly TimeSpan DefaultLoadTimeout = TimeSpan.FromMinutes(15);

    /// <summary>How many times a request Anthropic was too busy to answer is asked for again.</summary>
    public const int BusyRetries = 3;

    private readonly TimeSpan _loadTimeout = loadTimeout ?? DefaultLoadTimeout;
    private readonly TimeSpan _loadPoll = loadPoll ?? TimeSpan.FromSeconds(2);
    private readonly TimeSpan _busyWait = busyWait ?? TimeSpan.FromSeconds(30);

    public Task<ModelResponse> CompleteAsync(ModelProfile profile, string body, CancellationToken cancellationToken) =>
        CompleteAsync(profile, body, null, cancellationToken);

    public async Task<ModelResponse> CompleteAsync(
        ModelProfile profile,
        string body,
        Func<string, string?>? watch,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.SendsToAnthropic)
        {
            return await AnthropicAsync(profile, body, watch, BusyRetries, cancellationToken).ConfigureAwait(false);
        }

        using var response = await SendAsync(profile, HttpMethod.Post, "v1/chat/completions", body, cancellationToken)
            .ConfigureAwait(false);
        if (response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            return await StreamedAsync(response, watch, cancellationToken).ConfigureAwait(false);
        }

        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new ModelEndpointException(
                $"The model server answered {(int)response.StatusCode} {response.ReasonPhrase}: {Shorten(text)}",
                refused: response.StatusCode == System.Net.HttpStatusCode.BadRequest);
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            var choice = root.GetProperty("choices")[0];
            var message = choice.GetProperty("message");
            var content = message.TryGetProperty("content", out var contentElement) && contentElement.ValueKind == JsonValueKind.String
                ? contentElement.GetString()
                : null;
            var reasoning = message.TryGetProperty("reasoning_content", out var reasoningElement) && reasoningElement.ValueKind == JsonValueKind.String
                ? reasoningElement.GetString()
                : null;
            var finish = choice.TryGetProperty("finish_reason", out var finishElement) && finishElement.ValueKind == JsonValueKind.String
                ? finishElement.GetString()
                : null;
            int? promptTokens = null, completionTokens = null;
            if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
            {
                promptTokens = Int(usage, "prompt_tokens");
                completionTokens = Int(usage, "completion_tokens");
            }

            double? promptMs = null, completionMs = null;
            if (root.TryGetProperty("timings", out var timings) && timings.ValueKind == JsonValueKind.Object)
            {
                promptMs = Double(timings, "prompt_ms");
                completionMs = Double(timings, "predicted_ms");
            }

            return new ModelResponse(content, finish, promptTokens, completionTokens, promptMs, completionMs)
            {
                Reasoning = string.IsNullOrEmpty(reasoning) ? null : reasoning
            };
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new ModelEndpointException($"The model server's answer is not a chat completion: {Shorten(text)}", exception);
        }
    }

    // A request to Anthropic's Messages API. A 429, a 529 or a 5xx answer,
    // or a connection that could not be made, is Anthropic being busy or
    // failing, not the model's answer: it is asked for again after the
    // wait the answer's retry-after gives, or the busy wait, three times,
    // and then fails saying what it was told. Any other error answer, such
    // as a refused request (400) or key (401), would be the same again, so
    // it is refused. See cloud-models.md, "4. The answer".
    private async Task<ModelResponse> AnthropicAsync(
        ModelProfile profile,
        string body,
        Func<string, string?>? watch,
        int retries,
        CancellationToken cancellationToken)
    {
        var told = new List<string>();
        for (var attempt = 0; ; attempt++)
        {
            var sent = System.Diagnostics.Stopwatch.StartNew();
            HttpResponseMessage response;
            try
            {
                response = await SendAsync(profile, HttpMethod.Post, AnthropicMessages.Path, body, cancellationToken).ConfigureAwait(false);
            }
            catch (ModelEndpointException exception) when (exception.InnerException is HttpRequestException && attempt < retries)
            {
                told.Add(exception.Message);
                await Task.Delay(_busyWait, cancellationToken).ConfigureAwait(false);
                continue;
            }
            catch (ModelEndpointException exception) when (exception.InnerException is HttpRequestException)
            {
                told.Add(exception.Message);
                throw new ModelEndpointException(Tries(told), exception);
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
                    {
                        return await AnthropicMessages.ReadStreamAsync(response, watch, sent, cancellationToken).ConfigureAwait(false);
                    }

                    var whole = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    return AnthropicMessages.ReadWhole(response, whole, sent.Elapsed.TotalMilliseconds);
                }

                var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var error = AnthropicMessages.ErrorText(response, text);
                if (!AnthropicMessages.Busy(response.StatusCode))
                {
                    throw new ModelEndpointException(error, refused: true);
                }

                told.Add(error);
                if (attempt >= retries)
                {
                    throw new ModelEndpointException(Tries(told));
                }

                await Task.Delay(AnthropicMessages.Wait(response, _busyWait), cancellationToken).ConfigureAwait(false);
            }
        }

        static string Tries(List<string> told) => told.Count == 1
            ? told[0]
            : $"Anthropic did not answer after {told.Count.ToString(CultureInfo.InvariantCulture)} tries: " + string.Join(" Then: ", told);
    }

    /// <summary>
    /// "Check the profile": sends a profile that sends to Anthropic one
    /// short question, without a recording, and returns the answer, with the
    /// model Anthropic names, the tokens used and the request ID. It is
    /// asked once, not again when Anthropic is busy, so that the player is
    /// not kept waiting; the error says what Anthropic answered.
    /// </summary>
    public Task<ModelResponse> CheckAsync(ModelProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.SendsToAnthropic)
        {
            throw new ArgumentException($"Profile \"{profile.Name}\" does not send to Anthropic.", nameof(profile));
        }

        return AnthropicAsync(profile, AnthropicMessages.CheckBody(profile), null, 0, cancellationToken);
    }

    // A streamed answer: server-sent events, each "data: " and a chunk,
    // ending with "data: [DONE]". The content is the chunks' deltas in
    // order; the finish reason, usage, and timings come from the last
    // chunks (llama.cpp's server-task.cpp).
    private static async Task<ModelResponse> StreamedAsync(
        HttpResponseMessage response,
        Func<string, string?>? watch,
        CancellationToken cancellationToken)
    {
        var content = new StringBuilder();
        var reasoning = new StringBuilder();
        string? finish = null;
        int? promptTokens = null, completionTokens = null;
        double? promptMs = null, completionMs = null;
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var data = line[5..].Trim();
            if (data == "[DONE]")
            {
                break;
            }

            try
            {
                using var document = JsonDocument.Parse(data);
                var root = document.RootElement;
                if (root.TryGetProperty("error", out var error))
                {
                    throw new ModelEndpointException($"The model server reported an error: {Shorten(error.ToString())}");
                }

                var added = false;
                if (root.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array)
                {
                    foreach (var choice in choices.EnumerateArray())
                    {
                        if (choice.TryGetProperty("delta", out var delta) &&
                            delta.TryGetProperty("content", out var piece) && piece.ValueKind == JsonValueKind.String)
                        {
                            content.Append(piece.GetString());
                            added = true;
                        }

                        // The thinking, which llama.cpp streams apart from
                        // the answer; kept, not watched for repeats.
                        if (choice.TryGetProperty("delta", out var thought) &&
                            thought.TryGetProperty("reasoning_content", out var thinking) && thinking.ValueKind == JsonValueKind.String)
                        {
                            reasoning.Append(thinking.GetString());
                        }

                        if (choice.TryGetProperty("finish_reason", out var reason) && reason.ValueKind == JsonValueKind.String)
                        {
                            finish = reason.GetString();
                        }
                    }
                }

                if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
                {
                    promptTokens = Int(usage, "prompt_tokens");
                    completionTokens = Int(usage, "completion_tokens");
                }

                if (root.TryGetProperty("timings", out var timings) && timings.ValueKind == JsonValueKind.Object)
                {
                    promptMs = Double(timings, "prompt_ms");
                    completionMs = Double(timings, "predicted_ms");
                }

                if (added && watch?.Invoke(content.ToString()) is { } stop)
                {
                    // Closing the response stops the server generating.
                    return new ModelResponse(content.ToString(), null, null, null, null, null, stop)
                    {
                        Reasoning = reasoning.Length == 0 ? null : reasoning.ToString()
                    };
                }
            }
            catch (JsonException exception)
            {
                throw new ModelEndpointException($"The model server's answer is not a streamed chat completion: {Shorten(data)}", exception);
            }
        }

        return new ModelResponse(content.ToString(), finish, promptTokens, completionTokens, promptMs, completionMs)
        {
            Reasoning = reasoning.Length == 0 ? null : reasoning.ToString()
        };
    }

    public async Task<JsonObject?> ServerSamplingAsync(ModelProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.SendsToAnthropic)
        {
            // Anthropic has no sampling settings to report.
            return null;
        }

        try
        {
            using var response = await SendAsync(
                profile,
                HttpMethod.Get,
                "props?model=" + Uri.EscapeDataString(profile.Model) + "&autoload=false",
                null,
                cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var root = JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            var settings = root?["default_generation_settings"];
            return (settings?["params"] ?? settings) is JsonObject found ? (JsonObject)found.DeepClone() : null;
        }
        catch (Exception exception) when (exception is JsonException or HttpRequestException or ModelEndpointException)
        {
            return null;
        }
    }

    public async Task<string?> ServerBuildAsync(ModelProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.SendsToAnthropic)
        {
            // Anthropic gives no build; what the recorder asks of it is
            // fixed by the version it sends.
            return AnthropicMessages.ServerBuild;
        }

        try
        {
            using var response = await SendAsync(
                profile,
                HttpMethod.Get,
                "props?model=" + Uri.EscapeDataString(profile.Model) + "&autoload=false",
                null,
                cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("build_info", out var build) &&
                build.ValueKind == JsonValueKind.String
                ? build.GetString()
                : null;
        }
        catch (Exception exception) when (exception is JsonException or HttpRequestException or ModelEndpointException)
        {
            return null;
        }
    }

    public async Task LoadAsync(ModelProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Local is null || profile.SendsToAnthropic)
        {
            return;
        }

        using var response = await SendAsync(
            profile,
            HttpMethod.Post,
            "models/load",
            new JsonObject { ["model"] = profile.Model }.ToJsonString(),
            cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new ModelEndpointException($"The model server did not load {profile.Model}: {Shorten(text)}");
        }

        // The router loads the model in the background and answers 503
        // "Loading model" to requests until it is loaded (target machine,
        // 2026-10-14), so the worker waits for the model's state in GET
        // /models to be "loaded" before any request. See
        // docs/architecture/analysis-runner.md, "Implementation status".
        var waited = System.Diagnostics.Stopwatch.StartNew();
        string? last = null;
        while (true)
        {
            var (state, failed, exitCode) = await ModelStateAsync(profile, cancellationToken).ConfigureAwait(false);
            if (state == "loaded")
            {
                return;
            }

            if (failed)
            {
                throw new ModelEndpointException(
                    $"The model server could not load {profile.Model}" +
                    (exitCode is { } code ? $"; its model process exited with code {code.ToString(CultureInfo.InvariantCulture)}." : ".") +
                    " Its log is llama-server.log in the analysis folder.");
            }

            last = state;
            if (waited.Elapsed >= _loadTimeout)
            {
                throw new ModelEndpointException(
                    $"The model server had not loaded {profile.Model} after {_loadTimeout.TotalMinutes.ToString(CultureInfo.InvariantCulture)} minutes; its state was {last ?? "not given"}.");
            }

            await Task.Delay(_loadPoll, cancellationToken).ConfigureAwait(false);
        }
    }

    // A model's state in the router's list: its value, such as "loading" or
    // "loaded", whether loading failed, and the exit code if so.
    private async Task<(string? State, bool Failed, int? ExitCode)> ModelStateAsync(ModelProfile profile, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(profile, HttpMethod.Get, "models", null, cancellationToken).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new ModelEndpointException($"The model server's list of models could not be read: {(int)response.StatusCode} {Shorten(text)}");
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            foreach (var model in document.RootElement.GetProperty("data").EnumerateArray())
            {
                if (model.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() == profile.Model)
                {
                    if (!model.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.Object)
                    {
                        return (null, false, null);
                    }

                    var value = status.TryGetProperty("value", out var valueElement) && valueElement.ValueKind == JsonValueKind.String
                        ? valueElement.GetString()
                        : null;
                    var failed = status.TryGetProperty("failed", out var failedElement) && failedElement.ValueKind == JsonValueKind.True;
                    return (value, failed, Int(status, "exit_code"));
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ModelEndpointException($"The model server's list of models is not as expected: {Shorten(text)}", exception);
        }

        throw new ModelEndpointException($"The model server does not list {profile.Model}.");
    }

    public async Task UnloadAsync(ModelProfile profile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Local is null || profile.SendsToAnthropic)
        {
            return;
        }

        try
        {
            using var response = await SendAsync(
                profile,
                HttpMethod.Post,
                "models/unload",
                new JsonObject { ["model"] = profile.Model }.ToJsonString(),
                cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return;
            }

            // The router answers at once and stops the model's process in
            // the background; until it has exited the model counts against
            // the server's limit of one model, and a load is refused with
            // "model limit reached, try again later" (target machine,
            // 2026-10-16; llama.cpp b11607, tools/server/server-models.cpp,
            // server_models::unload and server_models::load). So the worker
            // waits for the model to be listed as no longer running.
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (waited.Elapsed < _loadTimeout)
            {
                var (state, _, _) = await ModelStateAsync(profile, cancellationToken).ConfigureAwait(false);
                if (state is not ("loaded" or "loading" or "sleeping"))
                {
                    return;
                }

                await Task.Delay(_loadPoll, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or ModelEndpointException)
        {
            // A model that cannot be unloaded is left for the server to
            // close when the worker stops it; a load that then finds the
            // limit reached fails saying so.
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        ModelProfile profile,
        HttpMethod method,
        string path,
        string? body,
        CancellationToken cancellationToken)
    {
        if (await EndpointPolicy.RefusalAfterResolvingAsync(profile.Endpoint, profile.Provider, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            throw new ModelEndpointException(refusal);
        }

        var baseAddress = profile.Endpoint.ToString().EndsWith('/') ? profile.Endpoint : new Uri(profile.Endpoint + "/");
        using var request = new HttpRequestMessage(method, new Uri(baseAddress, path));
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        if (profile.ProtectedApiKey is { } protectedKey)
        {
            if (keys is null)
            {
                throw new ModelEndpointException($"Profile \"{profile.Name}\" has an API key, but no way to read it.");
            }

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", keys.Unprotect(protectedKey));
        }

        if (profile.SendsToAnthropic)
        {
            request.Headers.Add("anthropic-version", AnthropicMessages.Version);
        }

        try
        {
            // Headers first, so that a streamed answer is read as it arrives.
            return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new ModelEndpointException(
                $"{(profile.SendsToAnthropic ? "Anthropic" : "The model server")} at {profile.Endpoint} could not be reached: {exception.Message}", exception);
        }
    }

    private static int? Int(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    private static double? Double(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;

    private static string Shorten(string text) => text.Length <= 500 ? text : text[..500] + "...";
}
