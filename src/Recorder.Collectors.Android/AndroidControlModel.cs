using System.Text;
using System.Text.Json;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The question asked when a route's control is not in the tree of the screen it was recorded on, after the screen's
/// moved content was put back (see docs/architecture/android-screen-understanding-plan.md, "routes that restore their
/// state"): where the control is now, from the app's part of the screen now with its tree, the place's own description,
/// the place's reference picture with the control outlined, and the control as recorded. Badly built screens leave
/// controls out of the tree, so the picture is evidence too.
/// </summary>
/// <param name="Picture">The app's part of the screen now.</param>
/// <param name="Tree">The tree brief of the app's window now, in phone pixels.</param>
/// <param name="Rows">The phone rows the pictures show, top and bottom, and the display's width and height, in phone pixels.</param>
/// <param name="Place">The place the control was recorded on, in words: its label and name.</param>
/// <param name="Description">The place's description as the model gave it, as JSON, or null with none.</param>
/// <param name="Reference">The place's reference picture with the control outlined, or null with none.</param>
/// <param name="Control">The control as recorded, in words, with its box in phone pixels.</param>
/// <param name="Window">The bounds of the app's window now, in phone pixels; a box the model gives must lie inside it.</param>
public sealed record AndroidControlQuestion(AndroidLivePreviewFrame Picture, string Tree, (int Top, int Bottom, int Width, int Height) Rows,
    string Place, string? Description, AndroidLivePreviewFrame? Reference, string Control, AndroidNodeBounds Window)
    : IAndroidCorrectableQuestion<AndroidControlQuestion>
{
    /// <summary>The last answer to this question and the rule it broke with the exact fault, when it is asked again (L50).</summary>
    public (string Content, string Problem)? Correction { get; init; }

    public AndroidControlQuestion Corrected(string content, string problem) => this with { Correction = (content, problem) };

    /// <summary>
    /// The control as recorded, in words for the question: the label the recorder gave it, its class, view id, text,
    /// description, the words below it, and its box in phone pixels.
    /// </summary>
    public static string ControlText(AndroidNavigationControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        var parts = new List<string> { $"label \"{control.Label}\"" };
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                parts.Add($"{name} \"{value.Trim()}\"");
            }
        }
        Add("class", control.ClassName);
        Add("view id", control.ViewId);
        Add("text", control.Text);
        Add("content description", control.Description);
        Add("words below it", control.Words);
        var b = control.Box;
        parts.Add($"box [{b.Left},{b.Top},{b.Right},{b.Bottom}]");
        return string.Join(", ", parts);
    }
}

/// <summary>
/// The model's answer to where a route's control is now: shown, with its box in phone pixels; hidden, with what hides it;
/// gone from this state of the place; or unclear. All of it is model inference.
/// </summary>
public sealed record AndroidControlAnswer(string Answer, AndroidNodeBounds? Where, string HiddenBy, string Confidence, string Evidence)
{
    public static readonly IReadOnlyList<string> Answers = ["shown", "hidden", "gone", "unclear"];

    /// <summary>What hides a hidden control: content moved over or away from it, a list scrolled past it, another tab open, an overlay over it, or none.</summary>
    public static readonly IReadOnlyList<string> Hiders = ["moved_content", "scrolled_away", "other_tab", "overlay", "other", "none"];

    public static readonly IReadOnlyList<string> Confidences = ["high", "medium", "low"];

    public const int EvidenceLimit = 600;

    /// <summary>
    /// Reads the model's JSON answer, held to the schema the model is given. A box must lie inside the app's window and
    /// have an area; it is given for shown only. An answer of any other form or past a limit is not used: the problem names
    /// what was wrong, and nothing in it is repaired.
    /// </summary>
    public static (AndroidControlAnswer? Answer, string? Problem) Parse(string content, AndroidNodeBounds window)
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
        string[] fields = ["answer", "where", "hidden_by", "confidence", "evidence"];
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != fields.Length ||
            fields.Any(field => !root.TryGetProperty(field, out _)))
        {
            return (null, $"its answer did not have exactly the fields {string.Join(", ", fields)}");
        }
        if (Choice(root.GetProperty("answer"), Answers) is not { } answer)
        {
            return (null, "its answer was not one of " + string.Join(", ", Answers) + AndroidAnswerFaults.Choice(root.GetProperty("answer")));
        }
        if (root.GetProperty("where") is not { ValueKind: JsonValueKind.Array } where || where.GetArrayLength() is not (0 or 4) ||
            where.EnumerateArray().Any(entry => entry.ValueKind != JsonValueKind.Number || !entry.TryGetInt32(out _)))
        {
            return (null, "its where was not empty or four whole numbers");
        }
        AndroidNodeBounds? box = null;
        if (where.GetArrayLength() == 4)
        {
            var at = where.EnumerateArray().Select(entry => entry.GetInt32()).ToArray();
            box = new AndroidNodeBounds(at[0], at[1], at[2], at[3]);
        }
        if ((answer == "shown") != (box is not null))
        {
            return (null, "its where was not a box for a shown control, or not empty for any other answer" +
                AndroidAnswerFaults.Detail(box is null ? $"it was empty for the answer \"{answer}\"" : $"it was a box for the answer \"{answer}\""));
        }
        if (box is { } b && (b.Right <= b.Left || b.Bottom <= b.Top || b.Left < window.Left || b.Top < window.Top ||
            b.Right > window.Right || b.Bottom > window.Bottom))
        {
            return (null, "its box had no area or was not inside the app's window" + AndroidAnswerFaults.Detail(
                $"it was [{b.Left},{b.Top},{b.Right},{b.Bottom}] and the window [{window.Left},{window.Top},{window.Right},{window.Bottom}]"));
        }
        if (Choice(root.GetProperty("hidden_by"), Hiders) is not { } hiddenBy || (answer == "hidden") == (hiddenBy == "none"))
        {
            return (null, "its hidden_by was not what hides a hidden control, or none for any other answer" +
                (Choice(root.GetProperty("hidden_by"), Hiders) is not { } given ? AndroidAnswerFaults.Choice(root.GetProperty("hidden_by")) :
                    AndroidAnswerFaults.Detail($"it was \"{given}\" for the answer \"{answer}\"")));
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
        return (new(answer, box, hiddenBy, confidence, evidence), null);
    }

    private static string? Choice(JsonElement value, IReadOnlyList<string> choices) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } text && choices.Contains(text) ? text : null;

    /// <summary>The answer in one line of words, for markers.</summary>
    public string Summary => Answer switch
    {
        "shown" when Where is { } b => $"shown at [{b.Left},{b.Top},{b.Right},{b.Bottom}]",
        "hidden" => $"hidden ({HiddenBy.Replace('_', ' ')})",
        "gone" => "not on this state of the place",
        _ => "unclear"
    } + $" ({Confidence} confidence)";
}

/// <summary>The model's reply to a control question, or why there is none, with the hashes a replay finds it by.</summary>
public sealed record AndroidControlReply(string? Problem, string? Model) : IAndroidFormedReply<AndroidControlReply>
{
    /// <summary>Whether the model answered but its answer broke a rule of its form (L50).</summary>
    public bool Malformed { get; init; }

    public AndroidControlReply WithProblem(string problem) => this with { Problem = problem };

    public AndroidControlAnswer? Answer { get; init; }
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

/// <summary>Marks a box on a picture of the app's part of the screen, for a question about a control.</summary>
public static class AndroidPictureMark
{
    /// <summary>
    /// A copy of <paramref name="picture"/>, the app's part of the screen showing phone rows <paramref name="top"/> on at
    /// <paramref name="width"/> phone pixels across, with <paramref name="box"/>, in phone pixels, outlined in magenta a few
    /// pixels wide. The picture whole when the box falls outside it.
    /// </summary>
    public static AndroidLivePreviewFrame Outlined(AndroidLivePreviewFrame picture, AndroidNodeBounds box, int top, int width)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (width <= 0)
        {
            return picture;
        }
        var scale = (double)picture.Width / width;
        var left = Math.Clamp((int)Math.Floor(box.Left * scale), 0, picture.Width - 1);
        var right = Math.Clamp((int)Math.Ceiling(box.Right * scale), 0, picture.Width - 1);
        var upper = Math.Clamp((int)Math.Floor((box.Top - top) * scale), 0, picture.Height - 1);
        var lower = Math.Clamp((int)Math.Ceiling((box.Bottom - top) * scale), 0, picture.Height - 1);
        if (right <= left || lower <= upper)
        {
            return picture;
        }
        var rgb = picture.Rgb.ToArray();
        var thick = Math.Max(2, (int)Math.Round(4 * scale));
        void Paint(int x, int y)
        {
            if (x < 0 || y < 0 || x >= picture.Width || y >= picture.Height)
            {
                return;
            }
            var at = (y * picture.Width + x) * 3;
            (rgb[at], rgb[at + 1], rgb[at + 2]) = ((byte)255, (byte)0, (byte)255);
        }
        for (var t = 0; t < thick; t++)
        {
            for (var x = left - t; x <= right + t; x++)
            {
                Paint(x, upper - t);
                Paint(x, lower + t);
            }
            for (var y = upper - t; y <= lower + t; y++)
            {
                Paint(left - t, y);
                Paint(right + t, y);
            }
        }
        return picture with { Rgb = rgb };
    }
}
