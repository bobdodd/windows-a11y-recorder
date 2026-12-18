using System.Text;
using System.Text.Json;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// Pickers a tap opens in a window of their own (stage 3a, change 9 of docs/architecture/android-screen-understanding-plan.md):
/// a date, time or number picker, or a dialog that holds a control with a range the user can set. The tree recognises them by Android's own
/// classes and Material's; the model is asked about a window the tree does not decide, since a picker drawn by the app
/// itself may declare nothing.
/// </summary>
internal static class AndroidPickers
{
    private static readonly string[] DateClasses = ["android.widget.DatePicker", "android.widget.CalendarView"];
    private static readonly string[] TimeClasses = ["android.widget.TimePicker"];
    private const string NumberClass = "android.widget.NumberPicker";
    // Material's pickers keep their classes in these packages of the library, the same in every app that uses them.
    private const string MaterialDate = "com.google.android.material.datepicker.";
    private const string MaterialTime = "com.google.android.material.timepicker.";

    /// <summary>
    /// The picker the app's window in <paramref name="opened"/> shows by its tree, in words, with the evidence; null when
    /// the tree shows none. A window that covers most of the display is not taken as a dialog for a control with a range.
    /// </summary>
    internal static (string Words, string Evidence)? FromTree(AndroidInteractionSnapshot opened)
    {
        var nodes = (opened.App.Items?.Nodes ?? []).Where(node => node.VisibleToUser).ToArray();
        string? Class(Func<string, bool> match) => nodes.Select(node => node.ClassName).FirstOrDefault(name => name is not null && match(name));
        var date = Class(name => DateClasses.Contains(name) || name.StartsWith(MaterialDate, StringComparison.Ordinal));
        var time = Class(name => TimeClasses.Contains(name) || name.StartsWith(MaterialTime, StringComparison.Ordinal));
        var number = nodes.Count(node => node.ClassName == NumberClass);
        var classes = string.Join(" and ", new[] { date, time, number > 0 ? NumberClass : null }.OfType<string>().Distinct());
        var evidence = $"the window's tree holds a node of class {classes} (observation from the tree)";
        if (date is not null && time is not null)
        {
            return ("a date and time picker", evidence);
        }
        if (date is not null)
        {
            return ("a date picker", evidence);
        }
        if (time is not null)
        {
            return ("a time picker", evidence);
        }
        if (number > 0)
        {
            return ("a number picker", $"the window's tree holds {number} node{(number == 1 ? "" : "s")} of class {NumberClass}, Android's " +
                "number wheel (observation from the tree)");
        }
        var window = opened.App.Window.Bounds;
        var display = opened.Tree.Windows.Select(entry => entry.Window.Bounds).Aggregate(window, (all, bounds) => new AndroidNodeBounds(
            Math.Min(all.Left, bounds.Left), Math.Min(all.Top, bounds.Top), Math.Max(all.Right, bounds.Right), Math.Max(all.Bottom, bounds.Bottom)));
        // A control with a range the user can set: a progress bar showing a load has a range too, but takes no input.
        var ranged = nodes.FirstOrDefault(node => node.RangeInfo is not null && node.Enabled &&
            (node.Actions.Any(action => action.Id == AndroidScrollContainers.SetProgressId) || node.Focusable || node.Clickable || node.Scrollable));
        if (ranged is not null && Area(window) * 10 < Area(display) * 9)
        {
            return ("a dialog that holds a control with a range", $"the window covers less than nine tenths of the display and holds " +
                $"{AndroidInteractionExploration.Named(ranged)}, which has range info and takes input (observation from the tree)");
        }
        return null;
    }

    private static long Area(AndroidNodeBounds box) => (long)Math.Max(0, box.Right - box.Left) * Math.Max(0, box.Bottom - box.Top);
}

/// <summary>
/// The question asked when a tap opened a window of the app whose tree shows no picker: whether it is a picker, such as a
/// date or time picker drawn by the app itself, so that it is cancelled without choosing a value rather than explored.
/// </summary>
/// <param name="Picture">The app's part of the screen with the window open.</param>
/// <param name="Tree">The tree brief of the window, in phone pixels.</param>
/// <param name="Rows">The phone rows the picture shows, top and bottom, and the display's width and height.</param>
/// <param name="Control">The control the tap was on, in words.</param>
/// <param name="Place">The place the tap was on, in words: its label and name.</param>
/// <param name="Description">That place's description as the model gave it, as JSON, or null with none.</param>
public sealed record AndroidPickerQuestion(AndroidLivePreviewFrame Picture, string Tree, (int Top, int Bottom, int Width, int Height) Rows,
    string Control, string Place, string? Description);

/// <summary>The model's answer to whether a window a tap opened is a picker. All of it is model inference.</summary>
public sealed record AndroidPickerAnswer(string Kind, string Confidence, string Evidence)
{
    /// <summary>
    /// What the window is: a date, time, date and time, or date range picker, a number picker, a colour picker, a picker of
    /// another value, not a picker, or unclear.
    /// </summary>
    public static readonly IReadOnlyList<string> Kinds = ["date", "time", "date_time", "date_range", "number", "colour", "other_value",
        "not_a_picker", "unclear"];

    public static readonly IReadOnlyList<string> Confidences = ["high", "medium", "low"];

    public const int EvidenceLimit = 600;

    /// <summary>The picker in words, or null when the answer is not a picker.</summary>
    public string? Words => Kind switch
    {
        "date" => "a date picker",
        "time" => "a time picker",
        "date_time" => "a date and time picker",
        "date_range" => "a date range picker",
        "number" => "a number picker",
        "colour" => "a colour picker",
        "other_value" => "a picker of a value",
        _ => null
    };

    /// <summary>
    /// Reads the model's JSON answer, held to the schema the model is given. An answer of any other form or past a limit
    /// is not used: the problem names what was wrong, and nothing in it is repaired.
    /// </summary>
    public static (AndroidPickerAnswer? Answer, string? Problem) Parse(string content)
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
            return (null, "its kind was not one of " + string.Join(", ", Kinds));
        }
        if (Choice(root.GetProperty("confidence"), Confidences) is not { } confidence)
        {
            return (null, "its confidence was not one of " + string.Join(", ", Confidences));
        }
        if (root.GetProperty("evidence") is not { ValueKind: JsonValueKind.String } evidenceValue || evidenceValue.GetString()?.Trim() is not { } evidence ||
            evidence.Length > EvidenceLimit || evidence.Any(char.IsControl) || !evidence.Any(char.IsLetterOrDigit))
        {
            return (null, $"its evidence was empty, not on one line, or longer than {EvidenceLimit} characters");
        }
        return (new(kind, confidence, evidence), null);
    }

    private static string? Choice(JsonElement value, IReadOnlyList<string> choices) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } text && choices.Contains(text) ? text : null;
}

/// <summary>The model's reply to a picker question, or why there is none, with the hashes a replay finds it by.</summary>
public sealed record AndroidPickerReply(string? Problem, string? Model)
{
    public AndroidPickerAnswer? Answer { get; init; }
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
