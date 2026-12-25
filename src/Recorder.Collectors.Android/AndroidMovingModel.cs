using System.Text;
using System.Text.Json;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The question asked before an area that changed by itself is named a slide show (see
/// docs/architecture/android-screen-understanding-plan.md, "moving content that is not a slide show"): what the area is,
/// from the app's part of the screen when the area was first watched with the area outlined, the pictures of the area kept
/// while it was followed, the tree of the window then, the place's own description and the project's description.
/// </summary>
/// <param name="Picture">The app's part of the screen when the area was first watched, with the area outlined.</param>
/// <param name="Kept">The pictures of the area kept while it was followed, in the order first seen.</param>
/// <param name="Tree">The tree brief of the app's window when the area was first watched, in phone pixels.</param>
/// <param name="Rows">The phone rows the picture shows, top and bottom, and the display's width and height.</param>
/// <param name="Place">The place the area is on, in words: its label and name.</param>
/// <param name="Description">The place's description as the model gave it, as JSON, or null with none.</param>
/// <param name="Region">The area in phone pixels.</param>
/// <param name="Facts">What the recorder saw of the area, in words, each with its evidence.</param>
public sealed record AndroidMovingQuestion(AndroidLivePreviewFrame Picture, IReadOnlyList<AndroidLivePreviewFrame> Kept, string Tree,
    (int Top, int Bottom, int Width, int Height) Rows, string Place, string? Description, AndroidNodeBounds Region, string Facts)
    : IAndroidCorrectableQuestion<AndroidMovingQuestion>
{
    /// <summary>The last answer to this question and the rule it broke with the exact fault, when it is asked again (L50).</summary>
    public (string Content, string Problem)? Correction { get; init; }

    public AndroidMovingQuestion Corrected(string content, string problem) => this with { Correction = (content, problem) };
}

/// <summary>The model's answer to what an area that changed by itself is. All of it is model inference.</summary>
public sealed record AndroidMovingAnswer(string Kind, string Confidence, string Evidence)
{
    /// <summary>
    /// What the area is: a slide show or carousel, content drawn on a map, a video, an animation, a loading indicator,
    /// other content that covered it, something else, or unclear.
    /// </summary>
    public static readonly IReadOnlyList<string> Kinds = ["slide_show", "map_content", "video", "animation", "loading", "covered", "other", "unclear"];

    public static readonly IReadOnlyList<string> Confidences = ["high", "medium", "low"];

    public const int EvidenceLimit = 600;

    /// <summary>A kind in words, for the report.</summary>
    public static string Words(string kind) => kind switch
    {
        "slide_show" => "a slide show or carousel",
        "map_content" => "content drawn on a map",
        "video" => "a video",
        "animation" => "an animation",
        "loading" => "a loading indicator",
        "covered" => "other content covering the area",
        "other" => "moving content of another kind",
        _ => "unclear"
    };

    /// <summary>
    /// Reads the model's JSON answer, held to the schema the model is given. An answer of any other form or past a limit
    /// is not used: the problem names what was wrong, and nothing in it is repaired.
    /// </summary>
    public static (AndroidMovingAnswer? Answer, string? Problem) Parse(string content)
    {
        JsonElement root;
        try
        {
            using var json = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 4 });
            root = json.RootElement.Clone();
        }
        catch (JsonException)
        {
            return (null, "its answer was not JSON");
        }
        string[] fields = ["kind", "confidence", "evidence"];
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != fields.Length ||
            fields.Any(field => !root.TryGetProperty(field, out _)))
        {
            return (null, $"its answer did not have exactly the fields {string.Join(", ", fields)}");
        }
        if (Choice(root.GetProperty("kind"), Kinds) is not { } kind)
        {
            return (null, "its kind was not one of " + string.Join(", ", Kinds) + AndroidAnswerFaults.Choice(root.GetProperty("kind")));
        }
        if (Choice(root.GetProperty("confidence"), Confidences) is not { } confidence)
        {
            return (null, "its confidence was not one of " + string.Join(", ", Confidences) +
                AndroidAnswerFaults.Choice(root.GetProperty("confidence")));
        }
        if (root.GetProperty("evidence") is not { ValueKind: JsonValueKind.String } evidenceValue || evidenceValue.GetString()?.Trim() is not { } evidence ||
            evidence.Length > EvidenceLimit || evidence.Any(char.IsControl) || !evidence.Any(char.IsLetterOrDigit))
        {
            return (null, $"its evidence was empty, not on one line, or longer than {EvidenceLimit} characters" +
                AndroidAnswerFaults.Text(root.GetProperty("evidence"), EvidenceLimit, empty: false));
        }
        return (new(kind, confidence, evidence), null);
    }

    private static string? Choice(JsonElement value, IReadOnlyList<string> choices) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } text && choices.Contains(text) ? text : null;
}

/// <summary>The model's reply to a moving content question, or why there is none, with the hashes a replay finds it by.</summary>
public sealed record AndroidMovingReply(string? Problem, string? Model) : IAndroidFormedReply<AndroidMovingReply>
{
    /// <summary>Whether the model answered but its answer broke a rule of its form (L50).</summary>
    public bool Malformed { get; init; }

    public AndroidMovingReply WithProblem(string problem) => this with { Problem = problem };

    public AndroidMovingAnswer? Answer { get; init; }
    public string? Content { get; init; }
    public string? Request { get; init; }
    public string? Question { get; init; }

    /// <summary>The reply for the recording, as one line of JSON.</summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("model", Model);
            writer.WriteString("request_sha256", Request);
            writer.WriteString("question_sha256", Question);
            writer.WriteString("problem", Problem);
            writer.WriteString("answer", Content);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
