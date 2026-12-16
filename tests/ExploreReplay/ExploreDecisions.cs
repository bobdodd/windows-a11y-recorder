using System.Text.Json;
using System.Text.RegularExpressions;

namespace Recorder.ExploreReplay;

/// <summary>
/// One decision the explorer recorded about where the phone was, read from its own marker: what kind of decision it
/// was, the place it named, and the places it came from or expected. Places are named by their number only, as
/// "Screen 12" or "Overlay 4", so a decision never carries the name the model gave.
/// </summary>
public sealed record ExploreDecision(string Type, string? Claim, string? From = null, string? Expected = null);

/// <summary>
/// Reads the explorer's and the investigation's markers into decisions about where the phone was, for checking a
/// placement rule against past runs. It knows only the recorder's own marker wording, never an app's.
/// </summary>
public static class ExploreDecisions
{
    private const string Place = @"((?:Screen|Overlay|Dialog|Other app) \d+)";
    private static readonly Regex Prefix = new(@"^Recorder (app exploration|screen investigation) [0-9a-f]{8}: ", RegexOptions.CultureInvariant);
    private static readonly Regex Token = new(Place, RegexOptions.CultureInvariant);

    // Earlier patterns win, so the more particular wording of one marker comes before the general one it also holds.
    private static readonly (string Type, Regex Pattern)[] Patterns =
    [
        ("started", Make($"^started on {Place}[^;]*; window")),
        ("investigating", Make($"^investigating {Place}")),
        ("going", Make($"^going to {Place}")),
        ("found", Make($"^a tap (?:outside the panel )?on {Place}.*? led to {Place}.*, found now")),
        ("arrived", Make($"^a tap (?:outside the panel )?on {Place}.*? led to {Place}")),
        ("routefail", Make($@"^\S+ on {Place}.*? went to {Place}.*?, not {Place}")),
        ("routelost", Make($@"^\S+ on {Place}.*? went to a screen that could not be read, not {Place}")),
        ("stepmissing", Make($"^.+? on {Place}.*? was not found again")),
        ("rehomed", Make($"^{Place}.*?, open when exploration started, has closed; {Place}.*? is home now")),
        ("testerfail", Make($"^after the tester's Continue, {Place}.*? was not confirmed\\.(?: The app is on {Place})?")),
        ("backplaced", Make($"^the (?:move|scroll) back ended.*?The app is on {Place}")),
        ("backshape", Make($"^the (?:move|scroll) back ended.*?with the shape of {Place}")),
        ("backunplaced", Make("^the (?:move|scroll) back ended.*?a screen not found before")),
        ("windowof", Make($"^the app is in the window of {Place}")),
        ("shapeof", Make($"^the app is on a screen with the shape of {Place}")),
        ("placed", Make($"^the app is on {Place}")),
        ("placed", Make($"The app is on {Place}")),
        ("shapeof", Make($"The app is on (?:a screen with|.*?, which has) the shape of {Place}")),
        ("unplaced", Make("[Tt]he app is on (?:a screen|.*?, a screen) not found before")),
        ("confirmed", Make("^the starting screen was confirmed after the return")),
        ("notconfirmed", Make("^the starting screen was not confirmed")),
        ("leftto", Make($"^the screen under test was not returned to\\. It went to {Place}")),
        ("same", Make($"tree matched {Place}.*? again by its signature")),
        ("ask", Make($"^asked the tester to return the app to {Place}")),
        ("ask", Make("^asked the tester")),
        ("tester", Make($"^{Place}.*? was confirmed after the tester's return")),
        ("launcher", Make($"^the launcher entry opened {Place}")),
        ("appeared", Make($"^{Place}.*? appeared over {Place}.*? without input")),
        ("closed", Make($"^{Place}.*? closed onto {Place}"))
    ];

    private static Regex Make(string pattern) => new(pattern, RegexOptions.CultureInvariant);

    private static readonly Regex Named = new($"^{Place} is named \"(.*)\" by the model", RegexOptions.CultureInvariant);

    /// <summary>The marker's text with the recorder's own prefix taken off, or null when it is not an explorer marker.</summary>
    public static string? Body(string note) => Prefix.Match(note) is { Success: true } match ? note[match.Length..] : null;

    /// <summary>The decision a marker records, or null when it records none.</summary>
    public static ExploreDecision? Read(string note)
    {
        if (Body(note) is not { } body)
        {
            return null;
        }
        foreach (var (type, pattern) in Patterns)
        {
            if (pattern.Match(body) is not { Success: true } match)
            {
                continue;
            }
            var places = match.Groups.Values.Skip(1).Where(group => group.Success).Select(group => group.Value).ToArray();
            return type switch
            {
                "found" or "arrived" => new(type, places[1], places[0]),
                "routefail" => new(type, places[1], places[0], places[2]),
                "routelost" => new(type, null, places[0], places[1]),
                "rehomed" => new(type, places[1], places[0]),
                "testerfail" => new(type, places.ElementAtOrDefault(1), Expected: places[0]),
                "appeared" or "closed" => new(type, places[0], places[1]),
                _ => new(type, places.FirstOrDefault())
            };
        }
        return null;
    }

    /// <summary>The place and the name the model gave it, when the marker records a name.</summary>
    public static (string Place, string Name)? Name(string note) =>
        Body(note) is { } body && Named.Match(body) is { Success: true } match ? (match.Groups[1].Value, match.Groups[2].Value) : null;

    /// <summary>Every place named in a marker, in order, by number.</summary>
    public static IReadOnlyList<string> Places(string note) =>
        Body(note) is { } body ? Token.Matches(body).Select(match => match.Value).ToArray() : [];

    /// <summary>The note of a session marker's payload, or null.</summary>
    public static string? NoteOf(JsonElement payload) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("note", out var note) && note.ValueKind == JsonValueKind.String
            ? note.GetString() : null;
}
