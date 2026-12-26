using System.Globalization;
using System.Text.Json;
using Recorder.Contracts;

namespace Recorder.Session;

/// <summary>
/// How the player shows the explorer's records (<see cref="AndroidExplorerRecords"/>): a one-line summary for the timeline
/// and the status line, and the record in words for the properties panel, before its values.
/// </summary>
public static class ExplorerTimeline
{
    /// <summary>Whether the event is one of the explorer's records.</summary>
    public static bool IsExplorerRecord(string channel) =>
        string.Equals(channel, AndroidExplorerRecords.Channel, StringComparison.Ordinal);

    /// <summary>The payload properties the summary reads, which playback must keep.</summary>
    public static IReadOnlyList<string> SummaryProperties { get; } = ["intent", "reply", "place", "verdict", "by", "note", "outcome"];

    /// <summary>The record in one line: a step's intent and reply, a decision's place and verdict, a step's outcome, or a note.</summary>
    public static string Summary(string eventType, JsonElement payload)
    {
        var intent = Read(payload, "intent");
        return eventType switch
        {
            AndroidExplorerRecords.StepEventType when intent is not null =>
                Read(payload, "reply") is { } reply && reply != AndroidExplorerRecords.Sent ? $"{intent} ({reply})" : intent,
            AndroidExplorerRecords.PlaceEventType =>
                $"Placement: {Read(payload, "place") ?? "a new place, not learnt"}, {Read(payload, "verdict") ?? "no verdict"} by the {Read(payload, "by") ?? "unknown"} channel",
            AndroidExplorerRecords.NoteEventType when Read(payload, "note") is { } note => note,
            AndroidExplorerRecords.OutcomeEventType when Read(payload, "outcome") is { } outcome => $"Outcome: {outcome}",
            _ => eventType
        };
    }

    /// <summary>
    /// The record in words, one line each, for the properties panel; empty for a record that is not the explorer's or has
    /// no payload object.
    /// </summary>
    public static IReadOnlyList<string> Describe(string channel, string eventType, JsonElement payload)
    {
        if (!IsExplorerRecord(channel) || payload.ValueKind != JsonValueKind.Object)
        {
            return [];
        }
        var lines = new List<string>();
        switch (eventType)
        {
            case AndroidExplorerRecords.StepEventType:
                lines.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Explorer step {ReadLong(payload, "step")?.ToString(CultureInfo.InvariantCulture) ?? "?"}: {Read(payload, "intent") ?? "no intent recorded"}"));
                lines.Add($"Place: {Read(payload, "place") ?? "none decided yet"}");
                lines.Add($"Activity: {Words(Read(payload, "activity"))}, " +
                    (ReadBool(payload, "evidence") == true ? "test evidence" : "setup, not test evidence"));
                var input = Words(Read(payload, "input"));
                if (Read(payload, "action") is { } action)
                {
                    input += $" ({action})";
                }
                if (ReadInt(payload, "x") is { } x && ReadInt(payload, "y") is { } y)
                {
                    input += string.Create(CultureInfo.InvariantCulture, $" at {x}, {y}");
                    if (ReadInt(payload, "toX") is { } toX && ReadInt(payload, "toY") is { } toY)
                    {
                        input += string.Create(CultureInfo.InvariantCulture, $" to {toX}, {toY}");
                    }
                }
                if (Read(payload, "target") is { } target)
                {
                    input += $", on {target}";
                }
                lines.Add($"Input: {input}");
                var reply = $"Reply: {Read(payload, "reply") ?? "none"}";
                if (Read(payload, "detail") is { } detail)
                {
                    reply += $" ({detail})";
                }
                lines.Add(reply);
                if (Read(payload, "rule") is { } rule)
                {
                    lines.Add($"Rule: {rule}" + (Read(payload, "ruleForm") is { } form ? $" ({form})" : ""));
                }
                if (payload.TryGetProperty("planned", out var planned) && Read(planned, "words") is { } words)
                {
                    lines.Add($"Planned target: {words}, from {Read(planned, "by") ?? "an unrecorded source"}");
                }
                if (payload.TryGetProperty("putBack", out var putBack) && Read(putBack, "reference") is { } reference)
                {
                    lines.Add($"Putting back to {reference}; closest so far: {Read(putBack, "closest") ?? "not recorded"}");
                }
                break;
            case AndroidExplorerRecords.OutcomeEventType:
                lines.Add(string.Create(CultureInfo.InvariantCulture,
                    $"Outcome of explorer step {ReadLong(payload, "step")?.ToString(CultureInfo.InvariantCulture) ?? "?"}: {Read(payload, "outcome") ?? "not recorded"}"));
                break;
            case AndroidExplorerRecords.PlaceEventType:
                lines.Add(Summary(eventType, payload));
                lines.Add((ReadBool(payload, "arrival") == true ? "Arrival" : "Check") + $": {Read(payload, "reason") ?? ""}");
                if (Read(payload, "detail") is { } placed)
                {
                    lines.Add(placed);
                }
                break;
            case AndroidExplorerRecords.NoteEventType:
                lines.Add($"Explorer note: {Read(payload, "note") ?? ""}");
                break;
            default:
                return [];
        }
        return lines;
    }

    private static string Words(string? value) => value is null ? "not recorded" : value.Replace('-', ' ');

    private static string? Read(JsonElement payload, string name) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    private static long? ReadLong(JsonElement payload, string name) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;

    private static int? ReadInt(JsonElement payload, string name) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;

    private static bool? ReadBool(JsonElement payload, string name) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(name, out var value) &&
        value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;
}
