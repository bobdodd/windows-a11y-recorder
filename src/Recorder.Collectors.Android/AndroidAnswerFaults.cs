using System.Globalization;
using System.Text.Json;

namespace Recorder.Collectors.Android;

/// <summary>
/// The exact fault in a model's answer, in words, for the readers that hold an answer to its form: the rule an answer
/// broke comes before a colon and the fault after it, so that a question asked again can name both, and an answer that
/// breaks the same rule again is seen as no progress (<see cref="AndroidPlacementModelAnswer.Rule"/>).
/// </summary>
internal static class AndroidAnswerFaults
{
    /// <summary>The exact fault in words after a colon, or nothing when none is named.</summary>
    public static string Detail(string? fault) => fault is null ? "" : ": " + fault;

    /// <summary>What is wrong with a list in words after a colon: its length past the limit, or its first entry at fault, counted from 1.</summary>
    public static string ListFault(JsonElement list, int limit, Func<JsonElement, string?> fault)
    {
        if (list.ValueKind != JsonValueKind.Array)
        {
            return ": it was not a list";
        }
        if (list.GetArrayLength() > limit)
        {
            return string.Create(CultureInfo.InvariantCulture, $": it had {list.GetArrayLength()} entries");
        }
        var at = 0;
        foreach (var entry in list.EnumerateArray())
        {
            at++;
            if (fault(entry) is { } wrong)
            {
                return string.Create(CultureInfo.InvariantCulture, $": entry {at} {wrong}");
            }
        }
        return "";
    }

    /// <summary>What is wrong with a text in words, as the readers hold it, or null when nothing is.</summary>
    public static string? Fault(JsonElement value, int limit, bool empty)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } text)
        {
            return "was not text";
        }
        text = text.Trim();
        return text.Length > limit ? string.Create(CultureInfo.InvariantCulture, $"was {text.Length} characters long") :
            text.Any(char.IsControl) ? "was not on one line" :
            !empty && !text.Any(char.IsLetterOrDigit) ? "was empty" : null;
    }

    /// <summary>The exact fault of a text, after a colon and the words for what it is, such as "it"; nothing when none.</summary>
    public static string Text(JsonElement value, int limit, bool empty, string who = "it") =>
        Fault(value, limit, empty) is { } fault ? Detail($"{who} {fault}") : "";

    /// <summary>The exact fault of a choice not among those given: what was given, after a colon.</summary>
    public static string Choice(JsonElement value, string who = "it") =>
        Detail(value.ValueKind == JsonValueKind.String ? $"{who} was \"{value.GetString()}\"" : $"{who} was not text");

    /// <summary>What is wrong with an object in a list in words: the fields it lacks or has beyond those asked, or null.</summary>
    public static string? FieldsFault(JsonElement entry, IReadOnlyList<string> fields) =>
        entry.ValueKind != JsonValueKind.Object ? "was not an object" :
        entry.EnumerateObject().Count() != fields.Count || fields.Any(field => !entry.TryGetProperty(field, out _)) ?
            "did not have exactly the fields " + string.Join(", ", fields) : null;
}
