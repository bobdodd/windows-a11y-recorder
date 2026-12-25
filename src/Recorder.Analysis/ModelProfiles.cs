using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Recorder.Analysis;

/// <summary>What a model can take as input.</summary>
public static class ModelCapabilities
{
    public const string Text = "text";
    public const string Image = "image";

    public static IReadOnlyList<string> All { get; } = [Text, Image];
}

/// <summary>
/// The model file a profile names, as its publisher gives it. The path is
/// set only when the file is on this PC, so the worker can hash it.
/// </summary>
public sealed record ModelFile(string? Name, string? Quantization, string? Sha256, string? Path);

/// <summary>
/// How the worker serves a profile with the llama.cpp server it starts on
/// this PC: the model file, its image add-on, and the server's settings for
/// it, written as command-line arguments such as
/// <c>-ngl 99 -ncmoe 36 -fa on</c>.
/// </summary>
public sealed record LocalModel(string ModelPath, string? ImageAddOnPath, string Arguments);

/// <summary>The generation settings sent with every request.</summary>
public sealed record GenerationSettings(
    int MaxTokens,
    double Temperature,
    long Seed,
    bool Thinking)
{
    // One empty instance, so settings without sampling options are equal.
    // Declared first, since static fields are set in order.
    private static readonly ImmutableSortedDictionary<string, double> NoSampling =
        ImmutableSortedDictionary<string, double>.Empty.WithComparers(StringComparer.Ordinal);

    public static GenerationSettings Default { get; } = new(2048, 0, 1, false);

    /// <summary>
    /// The server's other sampling options, by the server's own names, such
    /// as llama.cpp's <c>presence_penalty</c> and <c>repeat_last_n</c>,
    /// sent with every request as given. Options not given take the
    /// server's defaults, which are recorded with each attempt. See
    /// docs/architecture/analysis-runner.md, "Sampling options".
    /// </summary>
    public ImmutableSortedDictionary<string, double> Sampling { get; init; } = NoSampling;

    /// <summary>The request fields the worker sets itself, which sampling options may not.</summary>
    public static readonly IReadOnlySet<string> ReservedFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "model", "messages", "temperature", "seed", "max_tokens", "stream", "stream_options",
        "cache_prompt", "response_format", "chat_template_kwargs"
    };
}

/// <summary>
/// The kinds of server a profile sends to: an OpenAI-compatible chat
/// completions server on this PC or the local network, as every profile
/// was before 2026-11-11 and the default when a profile does not say, or
/// Anthropic's Messages API. See docs/architecture/cloud-models.md.
/// </summary>
public static class ModelProviders
{
    public const string OpenAiCompatible = "openai-compatible";
    public const string Anthropic = "anthropic";

    public static IReadOnlyList<string> All { get; } = [OpenAiCompatible, Anthropic];
}

/// <summary>
/// The settings of a profile that sends to Anthropic which other profiles
/// do not have: the efforts Claude takes, and the output limit of a
/// profile that does not give one.
/// </summary>
public static class AnthropicSettings
{
    /// <summary>
    /// The efforts of <c>output_config.effort</c> (Anthropic's effort
    /// documentation, checked 2026-11-11). A profile with none takes the
    /// model's own default.
    /// </summary>
    public static IReadOnlyList<string> Efforts { get; } = ["low", "medium", "high", "xhigh", "max"];

    /// <summary>
    /// The output limit of a Claude profile that gives none: thinking counts
    /// toward it, so it is larger than a local profile's (cloud-models.md,
    /// "7. Defaults").
    /// </summary>
    public const int DefaultMaxTokens = 32000;

    /// <summary>
    /// The Claude models the player offers, with Anthropic's base prices in
    /// US dollars per million tokens as its pricing page gave them on
    /// 2026-11-11 (https://platform.claude.com/docs/en/about-claude/pricing),
    /// and the model IDs of its models overview that day
    /// (https://platform.claude.com/docs/en/models/overview). Haiku 5.5
    /// costs more for a prompt over 100,000 tokens. The prompt cache's
    /// prices, a five-minute write and a read, are from the same page as it
    /// gave them on 2026-12-25. Prices change; each profile holds its own,
    /// which can be edited.
    /// </summary>
    public static IReadOnlyList<ClaudeModel> Models { get; } =
    [
        new("Claude Opus 5.5", "claude-opus-5-5", new ServicePrices(4, 20) { Cache = new CachePrices(5, 0.20) }),
        new("Claude Sonnet 5.5", "claude-sonnet-5-5", new ServicePrices(2, 10) { Cache = new CachePrices(2.50, 0.10) }),
        new("Claude Haiku 5.5", "claude-haiku-5-5", new ServicePrices(0.10, 0.50)
        {
            Cache = new CachePrices(0.125, 0.01),
            LongPrompt = new LongPromptPrices(100_000, 0.50, 2.50) { Cache = new CachePrices(0.625, 0.05) }
        })
    ];

    /// <summary>
    /// A project's profile for a Claude model offered: the model with the
    /// recorder's defaults (the model's own effort, the output limit of
    /// <see cref="DefaultMaxTokens"/>, and the model's prices), and the
    /// project's API key, protected for this Windows user, or null where
    /// the project has none (projects.md, "The project's models"; owner,
    /// 2026-11-15: "Each selected model gets it's own profile for that
    /// project, and has reasonable default values").
    /// </summary>
    public static ModelProfile ProjectProfile(ClaudeModel model, string? protectedApiKey)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new ModelProfile(
            model.Name,
            EndpointPolicy.AnthropicEndpoint,
            model.Id,
            [ModelCapabilities.Text, ModelCapabilities.Image],
            new ModelFile(null, null, null, null),
            null,
            GenerationSettings.Default with { MaxTokens = DefaultMaxTokens },
            string.IsNullOrWhiteSpace(protectedApiKey) ? null : protectedApiKey)
        {
            Provider = ModelProviders.Anthropic,
            Prices = model.Prices
        };
    }

    /// <summary>The model the player offers with this ID, or null for another.</summary>
    public static ClaudeModel? Model(string id) =>
        Models.FirstOrDefault(model => string.Equals(model.Id, id, StringComparison.Ordinal));
}

/// <summary>A Claude model the player offers: its name, its API model ID, and its prices.</summary>
public sealed record ClaudeModel(string Name, string Id, ServicePrices Prices);

/// <summary>
/// What a service charges, in US dollars per million tokens, as a profile
/// holds it, for the player's estimate of a task's cost. It is an estimate:
/// the service's bill is the record of what was charged.
/// </summary>
public sealed record ServicePrices(double InputPerMillion, double OutputPerMillion)
{
    /// <summary>Other prices for a request whose prompt is over a number of tokens, or null.</summary>
    public LongPromptPrices? LongPrompt { get; init; }

    /// <summary>The prompt cache's prices, or null where the profile holds none.</summary>
    public CachePrices? Cache { get; init; }

    /// <summary>
    /// The estimated cost of one request whose input tokens hold some read from the prompt cache and some written to it,
    /// in US dollars: the rest of the input at the input price, the reads and writes at the cache's prices, and the
    /// output at the output price, with the long prompt's prices over their threshold of input tokens. Null where the
    /// request read from or wrote to the cache and the prices hold no cache prices for it.
    /// </summary>
    public double? Cost(int inputTokens, int outputTokens, int cacheReadTokens, int cacheWriteTokens)
    {
        var (input, output, cache) = LongPrompt is { } longPrompt && inputTokens > longPrompt.OverTokens
            ? (longPrompt.InputPerMillion, longPrompt.OutputPerMillion, longPrompt.Cache)
            : (InputPerMillion, OutputPerMillion, Cache);
        if (cacheReadTokens == 0 && cacheWriteTokens == 0)
        {
            return ((inputTokens * input) + (outputTokens * output)) / 1_000_000;
        }
        if (cache is null)
        {
            return null;
        }
        var rest = Math.Max(0, inputTokens - cacheReadTokens - cacheWriteTokens);
        return ((rest * input) + (cacheReadTokens * cache.ReadPerMillion) + (cacheWriteTokens * cache.WritePerMillion) +
            (outputTokens * output)) / 1_000_000;
    }

    /// <summary>The estimated cost of one request, in US dollars.</summary>
    public double Cost(int inputTokens, int outputTokens)
    {
        var (input, output) = LongPrompt is { } longPrompt && inputTokens > longPrompt.OverTokens
            ? (longPrompt.InputPerMillion, longPrompt.OutputPerMillion)
            : (InputPerMillion, OutputPerMillion);
        return ((inputTokens * input) + (outputTokens * output)) / 1_000_000;
    }

    /// <summary>The prices as the settings file and an attempt's record hold them.</summary>
    public JsonObject ToJson()
    {
        var prices = new JsonObject
        {
            ["inputPerMillion"] = InputPerMillion,
            ["outputPerMillion"] = OutputPerMillion
        };
        if (Cache is { } cache)
        {
            prices["cache"] = cache.ToJson();
        }

        if (LongPrompt is { } longPrompt)
        {
            var longPrices = new JsonObject
            {
                ["overTokens"] = longPrompt.OverTokens,
                ["inputPerMillion"] = longPrompt.InputPerMillion,
                ["outputPerMillion"] = longPrompt.OutputPerMillion
            };
            if (longPrompt.Cache is { } longCache)
            {
                longPrices["cache"] = longCache.ToJson();
            }

            prices["longPrompt"] = longPrices;
        }

        return prices;
    }

    /// <summary>The prices from the settings file or an attempt's record, or null where they are not prices.</summary>
    public static ServicePrices? FromJson(JsonNode? node)
    {
        if (node is not JsonObject prices ||
            Price(prices, "inputPerMillion") is not { } input ||
            Price(prices, "outputPerMillion") is not { } output)
        {
            return null;
        }

        if (!CacheFrom(prices, out var cache))
        {
            return null;
        }

        if (prices["longPrompt"] is null)
        {
            return new ServicePrices(input, output) { Cache = cache };
        }

        if (prices["longPrompt"] is not JsonObject longPrompt ||
            Number(longPrompt, "overTokens") is not { } overTokens ||
            overTokens < 1 || overTokens > int.MaxValue || overTokens != Math.Floor(overTokens) ||
            Price(longPrompt, "inputPerMillion") is not { } longInput ||
            Price(longPrompt, "outputPerMillion") is not { } longOutput ||
            !CacheFrom(longPrompt, out var longCache))
        {
            return null;
        }

        return new ServicePrices(input, output)
        {
            Cache = cache,
            LongPrompt = new LongPromptPrices((int)overTokens, longInput, longOutput) { Cache = longCache }
        };
    }

    // The cache prices a node holds: none where it has no "cache", and false where its "cache" is not two prices.
    private static bool CacheFrom(JsonObject node, out CachePrices? cache)
    {
        cache = null;
        if (node["cache"] is null)
        {
            return true;
        }

        if (node["cache"] is not JsonObject prices ||
            Price(prices, "writePerMillion") is not { } write ||
            Price(prices, "readPerMillion") is not { } read)
        {
            return false;
        }

        cache = new CachePrices(write, read);
        return true;
    }

    // A number however the node holds it, read from its JSON text, so that
    // a value built in code and one read from a file are read alike.
    private static double? Number(JsonObject node, string name) =>
        node[name]?.GetValueKind() == JsonValueKind.Number &&
        double.TryParse(node[name]!.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private static double? Price(JsonObject node, string name) =>
        Number(node, name) is { } value && value >= 0 ? value : null;
}

/// <summary>The prices of a request whose prompt is over <paramref name="OverTokens"/> tokens.</summary>
public sealed record LongPromptPrices(int OverTokens, double InputPerMillion, double OutputPerMillion)
{
    /// <summary>The prompt cache's prices for such a request, or null where the profile holds none.</summary>
    public CachePrices? Cache { get; init; }
}

/// <summary>
/// The prompt cache's prices, in US dollars per million tokens: a write to the cache for its default five minutes, and a
/// read from it.
/// </summary>
public sealed record CachePrices(double WritePerMillion, double ReadPerMillion)
{
    /// <summary>The prices as the settings file and an attempt's record hold them.</summary>
    public JsonObject ToJson() => new() { ["writePerMillion"] = WritePerMillion, ["readPerMillion"] = ReadPerMillion };
}

/// <summary>
/// One model at one endpoint. A profile with <see cref="Local"/> is served
/// by the llama.cpp server the worker starts; any other is a server the
/// worker only sends requests to.
/// </summary>
public sealed record ModelProfile(
    string Name,
    Uri Endpoint,
    string Model,
    IReadOnlyList<string> Capabilities,
    ModelFile File,
    LocalModel? Local,
    GenerationSettings Generation,
    string? ProtectedApiKey)
{
    public bool Supports(string capability) =>
        Capabilities.Contains(capability, StringComparer.Ordinal);

    /// <summary>The kind of server the profile sends to, one of <see cref="ModelProviders"/>.</summary>
    public string Provider { get; init; } = ModelProviders.OpenAiCompatible;

    /// <summary>
    /// For a profile that sends to Anthropic, the effort asked for, one of
    /// <see cref="AnthropicSettings.Efforts"/>, or null for the model's
    /// own default; null for every other profile.
    /// </summary>
    public string? Effort { get; init; }

    /// <summary>
    /// For a profile that sends to Anthropic, the prices the player
    /// estimates a task's cost with, or null for no estimate; null for
    /// every other profile.
    /// </summary>
    public ServicePrices? Prices { get; init; }

    /// <summary>Whether the profile sends to Anthropic, outside the local network.</summary>
    public bool SendsToAnthropic => Provider == ModelProviders.Anthropic;
}

/// <summary>The llama.cpp server the worker starts on this PC.</summary>
public sealed record LocalServerSettings(string Executable, int Port);

/// <summary>
/// The analysis settings file: the models set up on this PC, the local server, and
/// how many attempts a step has. Which profile is used for what is a
/// project's setting, not this file's (projects.md, "The project's models",
/// owner, 2026-11-15); the file's former "defaults" and "aiAnalysis" are
/// no longer read.
/// </summary>
public sealed record AnalysisSettings(
    IReadOnlyList<ModelProfile> Profiles,
    LocalServerSettings? LocalServer,
    int MaxAttempts)
{
    public const int DefaultMaxAttempts = 3;

    public static AnalysisSettings Empty { get; } =
        new([], null, DefaultMaxAttempts);

    public ModelProfile? Profile(string name) =>
        Profiles.FirstOrDefault(profile => string.Equals(profile.Name, name, StringComparison.Ordinal));

    /// <summary>
    /// The models a project can choose from: first each Claude model the
    /// recorder offers, as the project's own profile with the project's
    /// API key, then the models set up on this PC (projects.md, "The
    /// project's models"). A Claude profile in the settings file, from
    /// before 2026-11-15, is not offered: a project's Claude models are its
    /// own.
    /// </summary>
    public AnalysisSettings ForProject(string? protectedAnthropicKey)
    {
        var claude = AnthropicSettings.Models.Select(model => AnthropicSettings.ProjectProfile(model, protectedAnthropicKey)).ToList();
        return this with
        {
            Profiles = [.. claude, .. Profiles.Where(profile => !profile.SendsToAnthropic && !claude.Any(own => own.Name == profile.Name))]
        };
    }

    /// <summary>
    /// "Limit the report to the browser while it is in front": while the
    /// browser is the front window, the report describes only it and
    /// NVDA's windows, not other windows or the desktop. On by default
    /// (owner, 2026-10-18: "On. Most testing doesn't involve other
    /// windows"). Written in the file as "reportBrowserOnly".
    /// </summary>
    public bool BrowserOnly { get; init; } = true;
}

/// <summary>
/// Reads and writes <c>analysis-models.json</c>. A missing file gives no
/// profiles. A file that cannot be read, or a profile that breaks a rule,
/// is reported as a problem rather than ignored, so a task never runs on a
/// profile other than the one asked for.
/// </summary>
public static class AnalysisSettingsFile
{
    public const int Version = 1;

    public static string DefaultPath =>
        System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Windows A11y Recorder",
            "analysis-models.json");

    public static (AnalysisSettings Settings, IReadOnlyList<string> Problems) Read(string path)
    {
        if (!File.Exists(path))
        {
            return (AnalysisSettings.Empty, []);
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException exception)
        {
            return (AnalysisSettings.Empty, [$"The analysis settings file could not be read: {exception.Message}"]);
        }
        catch (UnauthorizedAccessException exception)
        {
            return (AnalysisSettings.Empty, [$"The analysis settings file could not be read: {exception.Message}"]);
        }

        return Parse(text);
    }

    public static (AnalysisSettings Settings, IReadOnlyList<string> Problems) Parse(string text)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(text);
        }
        catch (JsonException exception)
        {
            return (AnalysisSettings.Empty, [$"The analysis settings file is not valid JSON: {exception.Message}"]);
        }

        if (root is not JsonObject document)
        {
            return (AnalysisSettings.Empty, ["The analysis settings file is not a JSON object."]);
        }

        var problems = new List<string>();
        var version = document["version"]?.GetValueKind() == JsonValueKind.Number
            ? document["version"]!.GetValue<int>()
            : 0;
        if (version != Version)
        {
            return (AnalysisSettings.Empty, [$"The analysis settings file is version {version}; version {Version} is expected."]);
        }

        var maxAttempts = AnalysisSettings.DefaultMaxAttempts;
        if (document["maxAttempts"] is JsonNode attemptsNode)
        {
            if (attemptsNode.GetValueKind() == JsonValueKind.Number &&
                attemptsNode.GetValue<double>() is var attempts &&
                attempts >= 1 && attempts <= 10 && attempts == Math.Floor(attempts))
            {
                maxAttempts = (int)attempts;
            }
            else
            {
                problems.Add("maxAttempts must be a whole number from 1 to 10.");
            }
        }

        LocalServerSettings? localServer = null;
        if (document["localServer"] is JsonObject server)
        {
            var executable = server["executable"]?.GetValue<string>();
            var port = server["port"]?.GetValueKind() == JsonValueKind.Number ? server["port"]!.GetValue<int>() : 0;
            if (string.IsNullOrWhiteSpace(executable) || port is < 1 or > 65535)
            {
                problems.Add("localServer needs an executable and a port from 1 to 65535.");
            }
            else
            {
                localServer = new LocalServerSettings(executable, port);
            }
        }

        var profiles = new List<ModelProfile>();
        if (document["profiles"] is JsonArray profileArray)
        {
            foreach (var node in profileArray)
            {
                if (ReadProfile(node, localServer, problems) is { } profile)
                {
                    if (profiles.Any(existing => existing.Name == profile.Name))
                    {
                        problems.Add($"Two profiles are named \"{profile.Name}\".");
                        continue;
                    }

                    // The local server knows each profile it serves by its
                    // model name, one section of its preset each.
                    if (profile.Local is not null &&
                        profiles.FirstOrDefault(existing => existing.Local is not null && existing.Model == profile.Model) is { } same)
                    {
                        problems.Add($"Profiles \"{same.Name}\" and \"{profile.Name}\" are both served by this PC as model \"{profile.Model}\"; each needs a model name of its own.");
                        continue;
                    }

                    profiles.Add(profile);
                }
            }
        }

        var browserOnly = true;
        if (document[BrowserOnlyName] is { } browserOnlyNode)
        {
            if (browserOnlyNode.GetValueKind() is JsonValueKind.True or JsonValueKind.False)
            {
                browserOnly = browserOnlyNode.GetValue<bool>();
            }
            else
            {
                problems.Add($"\"{BrowserOnlyName}\" is not true or false, so the report is limited to the browser while it is in front, the default.");
            }
        }

        return (new AnalysisSettings(profiles, localServer, maxAttempts) { BrowserOnly = browserOnly }, problems);
    }

    /// <summary>The name of the setting "Limit the report to the browser while it is in front" in the file.</summary>
    public const string BrowserOnlyName = "reportBrowserOnly";

    /// <summary>
    /// The settings file's text with "reportBrowserOnly" set, the rest as
    /// it was; a file that is not a JSON object is left as it is, and null
    /// returned.
    /// </summary>
    public static string? WithBrowserOnly(string? text, bool on) => With(text, BrowserOnlyName, on);

    private static string? With(string? text, string name, bool on)
    {
        JsonObject document;
        try
        {
            document = string.IsNullOrWhiteSpace(text)
                ? new JsonObject { ["version"] = Version }
                : JsonNode.Parse(text) as JsonObject ?? throw new JsonException();
        }
        catch (JsonException)
        {
            return null;
        }

        document[name] = on;
        return document.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static ModelProfile? ReadProfile(JsonNode? node, LocalServerSettings? localServer, List<string> problems)
    {
        if (node is not JsonObject profile)
        {
            problems.Add("A profile is not a JSON object.");
            return null;
        }

        var name = String(profile, "name");
        if (string.IsNullOrWhiteSpace(name))
        {
            problems.Add("A profile has no name.");
            return null;
        }

        var model = String(profile, "model");
        if (string.IsNullOrWhiteSpace(model))
        {
            problems.Add($"Profile \"{name}\" names no model.");
            return null;
        }

        var provider = ModelProviders.OpenAiCompatible;
        if (profile["provider"] is { } providerNode)
        {
            provider = providerNode.GetValueKind() == JsonValueKind.String ? providerNode.GetValue<string>() : "";
            if (!ModelProviders.All.Contains(provider, StringComparer.Ordinal))
            {
                problems.Add($"Profile \"{name}\" names a provider that is not {string.Join(" or ", ModelProviders.All)}.");
                return null;
            }
        }

        if (!Uri.TryCreate(String(profile, "endpoint"), UriKind.Absolute, out var endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps))
        {
            problems.Add($"Profile \"{name}\" needs an http or https endpoint.");
            return null;
        }

        if (EndpointPolicy.Refusal(endpoint, provider) is { } refusal)
        {
            problems.Add($"Profile \"{name}\": {refusal}");
            return null;
        }

        if (provider == ModelProviders.Anthropic && AnthropicProblem(profile, name) is { } anthropicProblem)
        {
            problems.Add(anthropicProblem);
            return null;
        }

        string? effort = null;
        if (profile["effort"] is { } effortNode)
        {
            effort = effortNode.GetValueKind() == JsonValueKind.String ? effortNode.GetValue<string>() : null;
            if (provider != ModelProviders.Anthropic)
            {
                problems.Add($"Profile \"{name}\" gives an effort, which only a profile that sends to Anthropic has.");
                return null;
            }

            if (effort is null || !AnthropicSettings.Efforts.Contains(effort, StringComparer.Ordinal))
            {
                problems.Add($"Profile \"{name}\" gives an effort that is not {string.Join(", ", AnthropicSettings.Efforts)}.");
                return null;
            }
        }

        ServicePrices? prices = null;
        if (profile["prices"] is { } pricesNode)
        {
            if (provider != ModelProviders.Anthropic)
            {
                problems.Add($"Profile \"{name}\" gives prices, which only a profile that sends to Anthropic has.");
                return null;
            }

            prices = ServicePrices.FromJson(pricesNode);
            if (prices is null)
            {
                problems.Add($"Profile \"{name}\" gives prices that are not inputPerMillion and outputPerMillion of at least 0, " +
                    "with longPrompt, where given, also having overTokens of at least 1, and cache, where given, writePerMillion and readPerMillion of at least 0.");
                return null;
            }
        }

        var capabilities = new List<string>();
        if (profile["capabilities"] is JsonArray capabilityArray)
        {
            foreach (var item in capabilityArray)
            {
                var capability = item?.GetValueKind() == JsonValueKind.String ? item.GetValue<string>() : null;
                if (capability is null || !ModelCapabilities.All.Contains(capability))
                {
                    problems.Add($"Profile \"{name}\" lists a capability that is not text or image.");
                    return null;
                }

                capabilities.Add(capability);
            }
        }

        if (capabilities.Count == 0)
        {
            problems.Add($"Profile \"{name}\" lists no capabilities.");
            return null;
        }

        var file = profile["file"] as JsonObject;
        var modelFile = new ModelFile(
            file is null ? null : String(file, "name"),
            file is null ? null : String(file, "quantization"),
            file is null ? null : String(file, "sha256")?.ToLowerInvariant(),
            file is null ? null : String(file, "path"));
        if (modelFile.Sha256 is { } sha && (sha.Length != 64 || !sha.All(Uri.IsHexDigit)))
        {
            problems.Add($"Profile \"{name}\" has a file SHA-256 that is not 64 hexadecimal digits.");
            return null;
        }

        LocalModel? local = null;
        if (profile["local"] is JsonObject localObject)
        {
            var modelPath = String(localObject, "modelPath");
            if (string.IsNullOrWhiteSpace(modelPath))
            {
                problems.Add($"Profile \"{name}\" is served locally but names no model file.");
                return null;
            }

            if (localServer is null)
            {
                problems.Add($"Profile \"{name}\" is served locally, but no localServer is set.");
                return null;
            }

            if (!endpoint.IsLoopback || endpoint.Port != localServer.Port)
            {
                problems.Add($"Profile \"{name}\" is served locally, so its endpoint must be the local server's, http://127.0.0.1:{localServer.Port}.");
                return null;
            }

            local = new LocalModel(modelPath, String(localObject, "imageAddOnPath"), String(localObject, "arguments") ?? "");
            if (LocalModelServer.PresetEntries(local.Arguments) is { Problem: { } argumentProblem })
            {
                problems.Add($"Profile \"{name}\": {argumentProblem}");
                return null;
            }

            if (capabilities.Contains(ModelCapabilities.Image) && local.ImageAddOnPath is null)
            {
                problems.Add($"Profile \"{name}\" takes images, so it needs an image add-on file.");
                return null;
            }
        }

        var generation = provider == ModelProviders.Anthropic
            ? GenerationSettings.Default with { MaxTokens = AnthropicSettings.DefaultMaxTokens }
            : GenerationSettings.Default;
        if (profile["generation"] is JsonObject generationObject)
        {
            try
            {
                generation = new GenerationSettings(
                    generationObject["maxTokens"]?.GetValue<int>() ?? generation.MaxTokens,
                    generationObject["temperature"]?.GetValue<double>() ?? generation.Temperature,
                    generationObject["seed"]?.GetValue<long>() ?? generation.Seed,
                    generationObject["thinking"]?.GetValue<bool>() ?? generation.Thinking);
            }
            catch (Exception exception) when (exception is InvalidOperationException or FormatException)
            {
                problems.Add($"Profile \"{name}\" has a generation setting of the wrong type.");
                return null;
            }

            if (generationObject["sampling"] is { } samplingNode)
            {
                if (samplingNode is not JsonObject sampling)
                {
                    problems.Add($"Profile \"{name}\" has sampling options that are not a list of names and numbers.");
                    return null;
                }

                var options = ImmutableSortedDictionary.CreateBuilder<string, double>(StringComparer.Ordinal);
                foreach (var (option, value) in sampling)
                {
                    if (GenerationSettings.ReservedFields.Contains(option))
                    {
                        problems.Add($"Profile \"{name}\" gives the sampling option \"{option}\", which the worker sets itself.");
                        return null;
                    }

                    if (value?.GetValueKind() != JsonValueKind.Number)
                    {
                        problems.Add($"Profile \"{name}\" gives the sampling option \"{option}\" a value that is not a number.");
                        return null;
                    }

                    options[option] = value.GetValue<double>();
                }

                generation = generation with { Sampling = options.ToImmutable() };
            }

            if (generation.MaxTokens < 1 || generation.Temperature < 0)
            {
                problems.Add($"Profile \"{name}\" needs maxTokens of at least 1 and a temperature of at least 0.");
                return null;
            }
        }

        return new ModelProfile(
            name,
            endpoint,
            model,
            capabilities,
            modelFile,
            local,
            generation,
            String(profile, "protectedApiKey"))
        {
            Provider = provider,
            Effort = effort,
            Prices = prices
        };
    }

    // What a profile that sends to Anthropic may not have, or null: no
    // model file and no local server, as the model is Anthropic's; no
    // temperature, seed, thinking switch or sampling options, which the
    // API refuses or does not have (cloud-models.md, "What the Anthropic
    // API requires"); and an API key. Each is reported rather than
    // dropped, so that a task never runs with a setting silently ignored.
    private static string? AnthropicProblem(JsonObject profile, string name)
    {
        if (profile["local"] is not null)
        {
            return $"Profile \"{name}\" sends to Anthropic, so it cannot be served by this PC.";
        }

        if (profile["file"] is not null)
        {
            return $"Profile \"{name}\" sends to Anthropic, so it has no model file.";
        }

        if (profile["generation"] is JsonObject generation &&
            new[] { "temperature", "seed", "thinking", "sampling" }.FirstOrDefault(setting => generation[setting] is not null) is { } given)
        {
            return $"Profile \"{name}\" sends to Anthropic, which takes no {given} setting; only maxTokens may be given.";
        }

        if (profile["generation"] is { } generationNode && generationNode is not JsonObject)
        {
            return $"Profile \"{name}\" has a generation setting of the wrong type.";
        }

        return string.IsNullOrEmpty(String(profile, "protectedApiKey"))
            ? $"Profile \"{name}\" sends to Anthropic, so it needs an API key."
            : null;
    }

    /// <summary>A profile's sampling options, as sent and recorded.</summary>
    public static JsonObject GenerationSampling(GenerationSettings generation)
    {
        ArgumentNullException.ThrowIfNull(generation);
        var sampling = new JsonObject();
        foreach (var (option, value) in generation.Sampling)
        {
            sampling[option] = value;
        }

        return sampling;
    }

    private static string? String(JsonObject node, string name) =>
        node[name]?.GetValueKind() == JsonValueKind.String ? node[name]!.GetValue<string>() : null;

    /// <summary>
    /// The profile as recorded with an attempt: every setting, without the
    /// API key.
    /// </summary>
    public static JsonObject Describe(ModelProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var described = new JsonObject
        {
            ["name"] = profile.Name,
            ["provider"] = profile.Provider,
            ["endpoint"] = profile.Endpoint.ToString(),
            ["model"] = profile.Model,
            ["capabilities"] = new JsonArray([.. profile.Capabilities.Select(item => JsonValue.Create(item))]),
            ["file"] = new JsonObject
            {
                ["name"] = profile.File.Name,
                ["quantization"] = profile.File.Quantization,
                ["sha256"] = profile.File.Sha256,
                ["path"] = profile.File.Path
            },
            ["generation"] = new JsonObject
            {
                ["maxTokens"] = profile.Generation.MaxTokens,
                ["temperature"] = profile.Generation.Temperature,
                ["seed"] = profile.Generation.Seed,
                ["thinking"] = profile.Generation.Thinking,
                ["sampling"] = GenerationSampling(profile.Generation)
            },
            ["hasApiKey"] = profile.ProtectedApiKey is not null
        };
        if (profile.SendsToAnthropic)
        {
            // What Anthropic is sent: no file, temperature, seed, thinking
            // switch or sampling options, so none is described.
            described.Remove("file");
            described["generation"] = new JsonObject { ["maxTokens"] = profile.Generation.MaxTokens };
            described["effort"] = profile.Effort;
            described["prices"] = profile.Prices?.ToJson();
        }

        if (profile.Local is { } local)
        {
            described["local"] = new JsonObject
            {
                ["modelPath"] = local.ModelPath,
                ["imageAddOnPath"] = local.ImageAddOnPath,
                ["arguments"] = local.Arguments
            };
        }

        return described;
    }
}
