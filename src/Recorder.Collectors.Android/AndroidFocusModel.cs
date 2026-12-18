using System.Globalization;
using System.Text;
using System.Text.Json;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The screen as a pass's testing began, kept for the focus order question: the app's part of the picture, the phone
/// rows it shows, and the tree brief of the app's window then.
/// </summary>
/// <param name="Picture">The app's part of the screen as testing began.</param>
/// <param name="Rows">The phone rows the picture shows, top and bottom, and the display's width and height.</param>
/// <param name="Tree">The tree brief of the app's window as testing began, in phone pixels.</param>
public sealed record AndroidFocusPicture(AndroidLivePreviewFrame Picture, (int Top, int Bottom, int Width, int Height) Rows, string Tree);

/// <summary>
/// The question asked when a screen's focus order departs from its visual order (plan: explorer on the timeline and
/// focus order, feature 2): whether each departure harms meaning, from the project's description, the place's own
/// description, a picture of the screen for each pass with its stops numbered in focus order, and the departures.
/// </summary>
/// <param name="Pictures">For each pass, the app's part of the screen as testing began, with its stops numbered.</param>
/// <param name="Tree">The tree brief of the app's window as the first pass's testing began, in phone pixels.</param>
/// <param name="Rows">The phone rows the pictures show, top and bottom, and the display's width and height.</param>
/// <param name="Place">The place, in words: its label and name.</param>
/// <param name="Description">The place's description as the model gave it, as JSON, or null with none.</param>
/// <param name="Passes">Each pass's order and departures, in words, each with its evidence.</param>
/// <param name="Asked">The departures asked about, as pass and stop number.</param>
public sealed record AndroidFocusQuestion(IReadOnlyList<(string Pass, AndroidLivePreviewFrame Picture)> Pictures, string Tree,
    (int Top, int Bottom, int Width, int Height) Rows, string Place, string? Description, string Passes,
    IReadOnlyList<(string Pass, int Stop)> Asked);

/// <summary>The model's judgement on one departure. All of it is model inference.</summary>
public sealed record AndroidFocusVerdict(string Pass, int Stop, string Judgement, string Confidence, string Evidence);

/// <summary>
/// The model's answer on a screen's departures, one judgement for each, or why there is none (see
/// <see cref="AndroidFocusOrderResult.Judging"/>).
/// </summary>
public sealed record AndroidFocusJudging(string? Problem, string? Model, IReadOnlyList<AndroidFocusVerdict> Verdicts);

/// <summary>The model's answer to the focus order question. All of it is model inference.</summary>
public sealed record AndroidFocusAnswer(IReadOnlyList<AndroidFocusVerdict> Verdicts)
{
    /// <summary>
    /// Whether a departure harms meaning: for anyone, as a field reached before its label; or meaning is kept for someone
    /// who sees the whole screen, as reading a column or a card to its end before the next; or unclear.
    /// </summary>
    public static readonly IReadOnlyList<string> Judgements = ["harms_meaning", "meaning_kept", "unclear"];

    public static readonly IReadOnlyList<string> Confidences = ["high", "medium", "low"];

    public const int EvidenceLimit = 600;

    /// <summary>A judgement in words, for the report.</summary>
    public static string Words(string judgement) => judgement switch
    {
        "harms_meaning" => "harms meaning",
        "meaning_kept" => "keeps meaning for someone who sees the whole screen",
        _ => "unclear"
    };

    /// <summary>
    /// Reads the model's JSON answer, held to the schema the model is given: exactly one judgement for each departure in
    /// <paramref name="asked"/>, and no other. An answer of any other form or past a limit is not used: the problem names
    /// what was wrong, and nothing in it is repaired.
    /// </summary>
    public static (AndroidFocusAnswer? Answer, string? Problem) Parse(string content, IReadOnlyList<(string Pass, int Stop)> asked)
    {
        ArgumentNullException.ThrowIfNull(asked);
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
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 1 ||
            !root.TryGetProperty("departures", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return (null, "its answer did not have exactly the field departures, a list");
        }
        string[] fields = ["pass", "stop", "judgement", "confidence", "evidence"];
        var passes = asked.Select(item => item.Pass).Distinct().ToArray();
        var verdicts = new List<AndroidFocusVerdict>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || item.EnumerateObject().Count() != fields.Length ||
                fields.Any(field => !item.TryGetProperty(field, out _)))
            {
                return (null, $"a departure in its answer did not have exactly the fields {string.Join(", ", fields)}");
            }
            if (Choice(item.GetProperty("pass"), passes) is not { } pass)
            {
                return (null, "a departure's pass was not one of " + string.Join(", ", passes));
            }
            if (item.GetProperty("stop") is not { ValueKind: JsonValueKind.Number } number || !number.TryGetInt32(out var stop))
            {
                return (null, "a departure's stop was not a whole number");
            }
            if (Choice(item.GetProperty("judgement"), Judgements) is not { } judgement)
            {
                return (null, "a departure's judgement was not one of " + string.Join(", ", Judgements));
            }
            if (Choice(item.GetProperty("confidence"), Confidences) is not { } confidence)
            {
                return (null, "a departure's confidence was not one of " + string.Join(", ", Confidences));
            }
            if (item.GetProperty("evidence") is not { ValueKind: JsonValueKind.String } evidenceValue || evidenceValue.GetString()?.Trim() is not { } evidence ||
                evidence.Length > EvidenceLimit || evidence.Any(char.IsControl) || !evidence.Any(char.IsLetterOrDigit))
            {
                return (null, $"a departure's evidence was empty, not on one line, or longer than {EvidenceLimit} characters");
            }
            verdicts.Add(new(pass, stop, judgement, confidence, evidence));
        }
        var given = verdicts.Select(verdict => (verdict.Pass, verdict.Stop)).ToArray();
        if (given.Length != given.Distinct().Count() || given.Length != asked.Count || asked.Any(item => !given.Contains(item)))
        {
            return (null, "its answer did not give exactly one judgement for each departure asked about");
        }
        return (new(verdicts), null);
    }

    private static string? Choice(JsonElement value, IReadOnlyList<string> choices) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } text && choices.Contains(text) ? text : null;
}

/// <summary>The model's reply to a focus order question, or why there is none, with the hashes a replay finds it by.</summary>
public sealed record AndroidFocusReply(string? Problem, string? Model)
{
    public AndroidFocusAnswer? Answer { get; init; }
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

/// <summary>Numbers boxes on a picture of the app's part of the screen, for the focus order question.</summary>
public static class AndroidPictureNumbers
{
    // Digits 0 to 9, 5 pixels wide and 7 high, one row of bits each, the highest bit leftmost.
    private static readonly byte[][] Digits =
    [
        [0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E],
        [0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E],
        [0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F],
        [0x1F, 0x02, 0x04, 0x02, 0x01, 0x11, 0x0E],
        [0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02],
        [0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E],
        [0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E],
        [0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08],
        [0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E],
        [0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C]
    ];

    /// <summary>
    /// A copy of <paramref name="picture"/>, the app's part of the screen showing phone rows <paramref name="top"/> on at
    /// <paramref name="width"/> phone pixels across, with each box, in phone pixels, outlined and its number drawn in a
    /// tab at its top left corner: white on magenta for a departure, white on dark blue otherwise. A box outside the
    /// picture is left out.
    /// </summary>
    public static AndroidLivePreviewFrame Numbered(AndroidLivePreviewFrame picture, IReadOnlyList<(AndroidNodeBounds Box, int Number, bool Departure)> boxes,
        int top, int width)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(boxes);
        if (width <= 0 || boxes.Count == 0)
        {
            return picture;
        }
        var scale = (double)picture.Width / width;
        var rgb = picture.Rgb.ToArray();
        void Paint(int x, int y, (byte R, byte G, byte B) colour)
        {
            if (x < 0 || y < 0 || x >= picture.Width || y >= picture.Height)
            {
                return;
            }
            var at = (y * picture.Width + x) * 3;
            (rgb[at], rgb[at + 1], rgb[at + 2]) = colour;
        }
        (byte, byte, byte) white = (255, 255, 255);
        // Outlines first, so no outline crosses a number.
        var placed = new List<(int Left, int Upper, string Text, (byte, byte, byte) Colour)>();
        foreach (var (box, number, departure) in boxes)
        {
            var left = (int)Math.Floor(box.Left * scale);
            var right = (int)Math.Ceiling(box.Right * scale);
            var upper = (int)Math.Floor((box.Top - top) * scale);
            var lower = (int)Math.Ceiling((box.Bottom - top) * scale);
            if (right <= left || lower <= upper || right <= 0 || lower <= 0 || left >= picture.Width || upper >= picture.Height)
            {
                continue;
            }
            (byte, byte, byte) colour = departure ? ((byte)255, (byte)0, (byte)255) : ((byte)0, (byte)40, (byte)160);
            var thick = Math.Max(1, (int)Math.Round((departure ? 3 : 2) * scale));
            for (var t = 0; t < thick; t++)
            {
                for (var x = left; x <= right; x++)
                {
                    Paint(x, upper + t, colour);
                    Paint(x, lower - t, colour);
                }
                for (var y = upper; y <= lower; y++)
                {
                    Paint(left + t, y, colour);
                    Paint(right - t, y, colour);
                }
            }
            placed.Add((Math.Max(0, left), Math.Max(0, upper), number.ToString(CultureInfo.InvariantCulture), colour));
        }
        // Each pixel of the 5 by 7 digits is drawn as a square big enough to read on a phone's picture.
        var dot = Math.Max(2, (int)Math.Round(4 * scale));
        foreach (var (left, upper, text, colour) in placed)
        {
            var tabWidth = (text.Length * 6 + 1) * dot;
            var tabHeight = 9 * dot;
            for (var y = 0; y < tabHeight; y++)
            {
                for (var x = 0; x < tabWidth; x++)
                {
                    Paint(left + x, upper + y, colour);
                }
            }
            for (var at = 0; at < text.Length; at++)
            {
                var glyph = Digits[text[at] - '0'];
                for (var row = 0; row < 7; row++)
                {
                    for (var column = 0; column < 5; column++)
                    {
                        if ((glyph[row] & (0x10 >> column)) == 0)
                        {
                            continue;
                        }
                        for (var dy = 0; dy < dot; dy++)
                        {
                            for (var dx = 0; dx < dot; dx++)
                            {
                                Paint(left + (1 + at * 6 + column) * dot + dx, upper + (1 + row) * dot + dy, white);
                            }
                        }
                    }
                }
            }
        }
        return picture with { Rgb = rgb };
    }
}
