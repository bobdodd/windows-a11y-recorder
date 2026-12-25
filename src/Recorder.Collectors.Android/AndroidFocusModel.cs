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
/// The question asked about a screen's focus (plans: explorer on the timeline and focus order, feature 2; focus behind an
/// open overlay, and content the swipes never reached): whether each departure from the visual order harms meaning,
/// whether each stop under later-drawn content or outside an open panel is hidden and whether an open overlay there is
/// modal, and whether each text a complete swipe pass never reached carries information not available elsewhere. It
/// gives the project's description, the place's own description, a picture of the screen for each pass with its stops
/// numbered in focus order, a picture with the unreached texts numbered, and each pass in words.
/// </summary>
/// <param name="Pictures">For each pass, the app's part of the screen as testing began, with its stops numbered; then,
/// with texts the swipes never reached, the same with those texts numbered, under the name "Unreached".</param>
/// <param name="Tree">The tree brief of the app's window as the first pass's testing began, in phone pixels.</param>
/// <param name="Rows">The phone rows the pictures show, top and bottom, and the display's width and height.</param>
/// <param name="Place">The place, in words: its label and name.</param>
/// <param name="Description">The place's description as the model gave it, as JSON, or null with none.</param>
/// <param name="Passes">Each pass's order, departures, stops asked about and unreached texts, in words, each with its evidence.</param>
/// <param name="Asked">The departures asked about, as pass and stop number.</param>
public sealed record AndroidFocusQuestion(IReadOnlyList<(string Pass, AndroidLivePreviewFrame Picture)> Pictures, string Tree,
    (int Top, int Bottom, int Width, int Height) Rows, string Place, string? Description, string Passes,
    IReadOnlyList<(string Pass, int Stop)> Asked) : IAndroidCorrectableQuestion<AndroidFocusQuestion>
{
    /// <summary>The last answer to this question and the rule it broke with the exact fault, when it is asked again (L50).</summary>
    public (string Content, string Problem)? Correction { get; init; }

    public AndroidFocusQuestion Corrected(string content, string problem) => this with { Correction = (content, problem) };

    /// <summary>The stops asked about as possibly hidden or outside an open overlay, as pass and stop number.</summary>
    public IReadOnlyList<(string Pass, int Stop)> AskedHidden { get; init; } = [];

    /// <summary>The texts a complete swipe pass never reached, asked about by their number on the "Unreached" picture.</summary>
    public IReadOnlyList<int> AskedUnreached { get; init; } = [];

    /// <summary>The passes the question covers, in order.</summary>
    public IReadOnlyList<string> PassNames { get; init; } = [];
}

/// <summary>The model's judgement on one departure. All of it is model inference.</summary>
public sealed record AndroidFocusVerdict(string Pass, int Stop, string Judgement, string Confidence, string Evidence);

/// <summary>
/// The model's judgement on a stop under later-drawn content or outside an open panel: how much of it shows, what hides
/// it, and whether it is behind or outside an open overlay that is modal. All of it is model inference.
/// </summary>
public sealed record AndroidFocusHiddenVerdict(string Pass, int Stop, string Visibility, string HiddenBy, string Overlay, string Confidence,
    string Evidence);

/// <summary>
/// The model's judgement on a text a complete swipe pass never reached: whether it lies behind an open overlay and whether
/// that overlay is modal, and whether it carries information not available elsewhere on the screen. All of it is model
/// inference. Text behind a modal overlay should not be reached while the overlay is open, so it is not a failure; the
/// information judgement never removes a finding.
/// </summary>
public sealed record AndroidFocusTextVerdict(int Item, string Overlay, string Information, string Confidence, string Evidence);

/// <summary>
/// The model's answer on a screen's focus, one judgement for each departure, stop and text asked about, or why there is
/// none (see <see cref="AndroidFocusOrderResult.Judging"/>).
/// </summary>
public sealed record AndroidFocusJudging(string? Problem, string? Model, IReadOnlyList<AndroidFocusVerdict> Verdicts)
{
    public IReadOnlyList<AndroidFocusHiddenVerdict> Hidden { get; init; } = [];
    public IReadOnlyList<AndroidFocusTextVerdict> Unreached { get; init; } = [];
}

/// <summary>The model's answer to the focus question. All of it is model inference.</summary>
public sealed record AndroidFocusAnswer(IReadOnlyList<AndroidFocusVerdict> Verdicts)
{
    /// <summary>The stops judged as possibly hidden or outside an open overlay.</summary>
    public IReadOnlyList<AndroidFocusHiddenVerdict> Hidden { get; init; } = [];

    /// <summary>The texts the swipes never reached, judged.</summary>
    public IReadOnlyList<AndroidFocusTextVerdict> Unreached { get; init; } = [];

    /// <summary>
    /// Whether a departure harms meaning: for anyone, as a field reached before its label; or meaning is kept for someone
    /// who sees the whole screen, as reading a column or a card to its end before the next; or unclear.
    /// </summary>
    public static readonly IReadOnlyList<string> Judgements = ["harms_meaning", "meaning_kept", "unclear"];

    /// <summary>How much of a stop the picture shows.</summary>
    public static readonly IReadOnlyList<string> Visibilities = ["visible", "partly_hidden", "entirely_hidden"];

    /// <summary>Whether a stop is behind or outside an open overlay, and whether that overlay is modal.</summary>
    public static readonly IReadOnlyList<string> Overlays = ["modal", "not_modal", "no_overlay", "unclear"];

    /// <summary>Whether a text the swipes never reached carries information not available elsewhere on the screen.</summary>
    public static readonly IReadOnlyList<string> Informations = ["unique", "available_elsewhere", "unclear"];

    public static readonly IReadOnlyList<string> Confidences = ["high", "medium", "low"];

    public const int EvidenceLimit = 600;

    /// <summary>The longest description of what hides a stop.</summary>
    public const int HiddenByLimit = 200;

    /// <summary>A judgement in words, for the report.</summary>
    public static string Words(string judgement) => judgement switch
    {
        "harms_meaning" => "harms meaning",
        "meaning_kept" => "keeps meaning for someone who sees the whole screen",
        _ => "unclear"
    };

    /// <summary>
    /// Reads the model's JSON answer, held to the schema the model is given: exactly the fields departures, hidden and
    /// unreached, with exactly one judgement for each departure in <paramref name="asked"/>, each stop in
    /// <paramref name="hidden"/> and each text in <paramref name="unreached"/>, and no other. An answer of any other form
    /// or past a limit is not used: the problem names what was wrong, and nothing in it is repaired.
    /// </summary>
    public static (AndroidFocusAnswer? Answer, string? Problem) Parse(string content, IReadOnlyList<(string Pass, int Stop)> asked,
        IReadOnlyList<(string Pass, int Stop)>? hidden = null, IReadOnlyList<int>? unreached = null)
    {
        ArgumentNullException.ThrowIfNull(asked);
        hidden ??= [];
        unreached ??= [];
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
        string[] top = ["departures", "hidden", "unreached"];
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != top.Length ||
            top.Any(field => !root.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.Array))
        {
            return (null, "its answer did not have exactly the fields departures, hidden and unreached, each a list");
        }
        var passes = asked.Concat(hidden).Select(item => item.Pass).Distinct().ToArray();
        var verdicts = new List<AndroidFocusVerdict>();
        var departureAt = 0;
        foreach (var item in root.GetProperty("departures").EnumerateArray())
        {
            departureAt++;
            if (Fields(item, "pass", "stop", "judgement", "confidence", "evidence") is { } wrong)
            {
                return (null, $"a departure in its answer did not have exactly the fields {wrong}" + AndroidAnswerFaults.Detail($"entry {departureAt} did not"));
            }
            if (Choice(item.GetProperty("pass"), passes) is not { } pass)
            {
                return (null, "a departure's pass was not one of " + string.Join(", ", passes) +
                    AndroidAnswerFaults.Choice(item.GetProperty("pass"), $"entry {departureAt}'s pass"));
            }
            if (Whole(item.GetProperty("stop")) is not { } stop)
            {
                return (null, "a departure's stop was not a whole number" + AndroidAnswerFaults.Detail($"entry {departureAt}'s stop was {item.GetProperty("stop").GetRawText()}"));
            }
            if (Choice(item.GetProperty("judgement"), Judgements) is not { } judgement)
            {
                return (null, "a departure's judgement was not one of " + string.Join(", ", Judgements) +
                    AndroidAnswerFaults.Choice(item.GetProperty("judgement"), $"entry {departureAt}'s judgement"));
            }
            if (Choice(item.GetProperty("confidence"), Confidences) is not { } confidence)
            {
                return (null, "a departure's confidence was not one of " + string.Join(", ", Confidences) +
                    AndroidAnswerFaults.Choice(item.GetProperty("confidence"), $"entry {departureAt}'s confidence"));
            }
            if (Line(item.GetProperty("evidence"), EvidenceLimit) is not { } evidence)
            {
                return (null, $"a departure's evidence was empty, not on one line, or longer than {EvidenceLimit} characters" +
                    AndroidAnswerFaults.Text(item.GetProperty("evidence"), EvidenceLimit, empty: false, $"entry {departureAt}'s evidence"));
            }
            verdicts.Add(new(pass, stop, judgement, confidence, evidence));
        }
        var given = verdicts.Select(verdict => (verdict.Pass, verdict.Stop)).ToArray();
        if (!Exactly(given, asked))
        {
            return (null, "its answer did not give exactly one judgement for each departure asked about" +
                AndroidAnswerFaults.Detail($"it gave {Stops(given)} for {Stops(asked)}"));
        }
        var covered = new List<AndroidFocusHiddenVerdict>();
        var hiddenAt = 0;
        foreach (var item in root.GetProperty("hidden").EnumerateArray())
        {
            hiddenAt++;
            if (Fields(item, "pass", "stop", "visibility", "hidden_by", "overlay", "confidence", "evidence") is { } wrong)
            {
                return (null, $"a hidden stop in its answer did not have exactly the fields {wrong}" + AndroidAnswerFaults.Detail($"entry {hiddenAt} did not"));
            }
            if (Choice(item.GetProperty("pass"), passes) is not { } pass)
            {
                return (null, "a hidden stop's pass was not one of " + string.Join(", ", passes) +
                    AndroidAnswerFaults.Choice(item.GetProperty("pass"), $"entry {hiddenAt}'s pass"));
            }
            if (Whole(item.GetProperty("stop")) is not { } stop)
            {
                return (null, "a hidden stop's stop was not a whole number" + AndroidAnswerFaults.Detail($"entry {hiddenAt}'s stop was {item.GetProperty("stop").GetRawText()}"));
            }
            if (Choice(item.GetProperty("visibility"), Visibilities) is not { } visibility)
            {
                return (null, "a hidden stop's visibility was not one of " + string.Join(", ", Visibilities) +
                    AndroidAnswerFaults.Choice(item.GetProperty("visibility"), $"entry {hiddenAt}'s visibility"));
            }
            if (item.GetProperty("hidden_by") is not { ValueKind: JsonValueKind.String } byValue || byValue.GetString()!.Trim() is var by &&
                (by.Length > HiddenByLimit || by.Any(char.IsControl) || visibility != "visible" && !by.Any(char.IsLetterOrDigit)))
            {
                return (null, $"a hidden stop's hidden_by was not on one line within {HiddenByLimit} characters, or was empty for a stop not visible" +
                    AndroidAnswerFaults.Detail($"entry {hiddenAt}'s hidden_by " + (AndroidAnswerFaults.Fault(item.GetProperty("hidden_by"), HiddenByLimit, empty: true) ??
                        $"was empty for a stop that was {visibility}")));
            }
            if (Choice(item.GetProperty("overlay"), Overlays) is not { } overlay)
            {
                return (null, "a hidden stop's overlay was not one of " + string.Join(", ", Overlays) +
                    AndroidAnswerFaults.Choice(item.GetProperty("overlay"), $"entry {hiddenAt}'s overlay"));
            }
            if (Choice(item.GetProperty("confidence"), Confidences) is not { } confidence)
            {
                return (null, "a hidden stop's confidence was not one of " + string.Join(", ", Confidences) +
                    AndroidAnswerFaults.Choice(item.GetProperty("confidence"), $"entry {hiddenAt}'s confidence"));
            }
            if (Line(item.GetProperty("evidence"), EvidenceLimit) is not { } evidence)
            {
                return (null, $"a hidden stop's evidence was empty, not on one line, or longer than {EvidenceLimit} characters" +
                    AndroidAnswerFaults.Text(item.GetProperty("evidence"), EvidenceLimit, empty: false, $"entry {hiddenAt}'s evidence"));
            }
            covered.Add(new(pass, stop, visibility, by, overlay, confidence, evidence));
        }
        if (!Exactly([.. covered.Select(verdict => (verdict.Pass, verdict.Stop))], hidden))
        {
            return (null, "its answer did not give exactly one judgement for each stop asked about as possibly hidden" +
                AndroidAnswerFaults.Detail($"it gave {Stops([.. covered.Select(verdict => (verdict.Pass, verdict.Stop))])} for {Stops(hidden)}"));
        }
        var texts = new List<AndroidFocusTextVerdict>();
        var unreachedAt = 0;
        foreach (var item in root.GetProperty("unreached").EnumerateArray())
        {
            unreachedAt++;
            if (Fields(item, "item", "overlay", "information", "confidence", "evidence") is { } wrong)
            {
                return (null, $"an unreached text in its answer did not have exactly the fields {wrong}" + AndroidAnswerFaults.Detail($"entry {unreachedAt} did not"));
            }
            if (Whole(item.GetProperty("item")) is not { } number)
            {
                return (null, "an unreached text's item was not a whole number" + AndroidAnswerFaults.Detail($"entry {unreachedAt}'s item was {item.GetProperty("item").GetRawText()}"));
            }
            if (Choice(item.GetProperty("overlay"), Overlays) is not { } textOverlay)
            {
                return (null, "an unreached text's overlay was not one of " + string.Join(", ", Overlays) +
                    AndroidAnswerFaults.Choice(item.GetProperty("overlay"), $"entry {unreachedAt}'s overlay"));
            }
            if (Choice(item.GetProperty("information"), Informations) is not { } information)
            {
                return (null, "an unreached text's information was not one of " + string.Join(", ", Informations) +
                    AndroidAnswerFaults.Choice(item.GetProperty("information"), $"entry {unreachedAt}'s information"));
            }
            if (Choice(item.GetProperty("confidence"), Confidences) is not { } confidence)
            {
                return (null, "an unreached text's confidence was not one of " + string.Join(", ", Confidences) +
                    AndroidAnswerFaults.Choice(item.GetProperty("confidence"), $"entry {unreachedAt}'s confidence"));
            }
            if (Line(item.GetProperty("evidence"), EvidenceLimit) is not { } evidence)
            {
                return (null, $"an unreached text's evidence was empty, not on one line, or longer than {EvidenceLimit} characters" +
                    AndroidAnswerFaults.Text(item.GetProperty("evidence"), EvidenceLimit, empty: false, $"entry {unreachedAt}'s evidence"));
            }
            texts.Add(new(number, textOverlay, information, confidence, evidence));
        }
        if (!Exactly([.. texts.Select(text => ("", text.Item))], [.. unreached.Select(number => ("", number))]))
        {
            return (null, "its answer did not give exactly one judgement for each unreached text asked about" +
                AndroidAnswerFaults.Detail($"it gave items {Items(texts.Select(text => text.Item))} for items {Items(unreached)}"));
        }
        return (new(verdicts) { Hidden = covered, Unreached = texts }, null);
    }

    // The stops in words for a fault: each pass and stop number, or none.
    private static string Stops(IReadOnlyList<(string Pass, int Stop)> stops) =>
        stops.Count == 0 ? "none" : string.Join(", ", stops.Select(stop => $"{stop.Pass} stop {stop.Stop}"));

    private static string Items(IEnumerable<int> items) => items.Any() ? string.Join(", ", items) : "none";

    private static string? Fields(JsonElement item, params string[] fields) =>
        item.ValueKind == JsonValueKind.Object && item.EnumerateObject().Count() == fields.Length && fields.All(field => item.TryGetProperty(field, out _))
            ? null : string.Join(", ", fields);

    private static int? Whole(JsonElement value) =>
        value is { ValueKind: JsonValueKind.Number } && value.TryGetInt32(out var number) ? number : null;

    private static string? Line(JsonElement value, int limit) =>
        value is { ValueKind: JsonValueKind.String } && value.GetString()?.Trim() is { } text && text.Length <= limit &&
        !text.Any(char.IsControl) && text.Any(char.IsLetterOrDigit) ? text : null;

    private static bool Exactly(IReadOnlyList<(string, int)> given, IReadOnlyList<(string, int)> asked) =>
        given.Count == given.Distinct().Count() && given.Count == asked.Count && asked.All(given.Contains);

    private static string? Choice(JsonElement value, IReadOnlyList<string> choices) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } text && choices.Contains(text) ? text : null;
}

/// <summary>The model's reply to a focus order question, or why there is none, with the hashes a replay finds it by.</summary>
public sealed record AndroidFocusReply(string? Problem, string? Model) : IAndroidFormedReply<AndroidFocusReply>
{
    /// <summary>Whether the model answered but its answer broke a rule of its form (L50).</summary>
    public bool Malformed { get; init; }

    public AndroidFocusReply WithProblem(string problem) => this with { Problem = problem };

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

/// <summary>How a numbered box is marked on the focus question's pictures.</summary>
public enum AndroidNumberMark
{
    /// <summary>A stop: white on dark blue.</summary>
    Stop,

    /// <summary>A stop out of the visual order: white on magenta, with a thicker outline.</summary>
    Departure,

    /// <summary>A stop asked about as possibly hidden or outside an open overlay: black on orange, with a thicker outline.</summary>
    Hidden,

    /// <summary>A text the swipes never reached: white on dark green.</summary>
    Unreached
}

/// <summary>Numbers boxes on a picture of the app's part of the screen, for the focus question.</summary>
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
    /// tab at its top left corner, marked as <see cref="AndroidNumberMark"/> says. A box outside the picture is left out.
    /// </summary>
    public static AndroidLivePreviewFrame Numbered(AndroidLivePreviewFrame picture, IReadOnlyList<(AndroidNodeBounds Box, int Number, AndroidNumberMark Mark)> boxes,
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
        var placed = new List<(int Left, int Upper, string Text, (byte, byte, byte) Colour, (byte, byte, byte) Ink)>();
        foreach (var (box, number, mark) in boxes)
        {
            var left = (int)Math.Floor(box.Left * scale);
            var right = (int)Math.Ceiling(box.Right * scale);
            var upper = (int)Math.Floor((box.Top - top) * scale);
            var lower = (int)Math.Ceiling((box.Bottom - top) * scale);
            if (right <= left || lower <= upper || right <= 0 || lower <= 0 || left >= picture.Width || upper >= picture.Height)
            {
                continue;
            }
            (byte, byte, byte) colour = mark switch
            {
                AndroidNumberMark.Departure => (255, 0, 255),
                AndroidNumberMark.Hidden => (255, 140, 0),
                AndroidNumberMark.Unreached => (0, 110, 40),
                _ => (0, 40, 160)
            };
            (byte, byte, byte) ink = mark == AndroidNumberMark.Hidden ? ((byte)0, (byte)0, (byte)0) : white;
            var thick = Math.Max(1, (int)Math.Round((mark is AndroidNumberMark.Departure or AndroidNumberMark.Hidden ? 3 : 2) * scale));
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
            placed.Add((Math.Max(0, left), Math.Max(0, upper), number.ToString(CultureInfo.InvariantCulture), colour, ink));
        }
        // Each pixel of the 5 by 7 digits is drawn as a square big enough to read on a phone's picture.
        var dot = Math.Max(2, (int)Math.Round(4 * scale));
        foreach (var (left, upper, text, colour, ink) in placed)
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
                                Paint(left + (1 + at * 6 + column) * dot + dx, upper + (1 + row) * dot + dy, ink);
                            }
                        }
                    }
                }
            }
        }
        return picture with { Rgb = rgb };
    }
}
