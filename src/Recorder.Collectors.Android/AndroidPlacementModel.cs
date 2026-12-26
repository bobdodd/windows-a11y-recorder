using System.Globalization;
using System.Text;
using System.Text.Json;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The model channel's answer to "where is the phone" (step 3 part 3 of docs/architecture/android-screen-understanding-plan.md):
/// a known place, a new place, another app, or unclear; for an overlay, the screen beneath; the overlays it sees open; the
/// state it reads; how the screen differs from the place's reference; the runner-up; its confidence; its evidence; and
/// whether the place is still loading or still moving into place, with the loading indicator in words and its area in the
/// picture. Loading and a transition are states of the place named, not answers of their own. All of it is model
/// inference. Place numbers are the resolver's.
/// </summary>
public sealed record AndroidPlacementModelAnswer(string Answer, int? Place, int? Over, string? NewKind, IReadOnlyList<string> Overlays,
    IReadOnlyList<AndroidPlacementModelAnswer.StateFact> States, string Differs, int? RunnerUp, string Confidence, string Evidence)
{
    /// <summary>
    /// What the place is waiting on: <c>loading</c> for a loading indicator (a message, spinner, progress bar or loading
    /// animation), <c>transition</c> for the view itself still moving into place, or null for neither.
    /// </summary>
    public string? Waiting { get; init; }

    /// <summary>The loading indicator or the moving view in words, as the model gave them, or empty for neither.</summary>
    public string Indicator { get; init; } = "";

    /// <summary>
    /// The indicator's area in the app's part of the picture, left, top, right and bottom in thousandths of its width and
    /// height, or null when the model gave none.
    /// </summary>
    public IReadOnlyList<int>? IndicatorBox { get; init; }

    /// <summary>A fact about the place's state, as the model read it.</summary>
    public sealed record StateFact(string Fact, string Value);

    /// <summary>
    /// The layers the model sees drawn over other content, the place's own parts as well as what was opened, top first,
    /// or null when the question did not ask for them (the question in the order before caching). An empty list is a
    /// reading: nothing is drawn over anything else. Phase 1, step 1 of
    /// docs/architecture/android-exploration-pre-retest-plan.md.
    /// </summary>
    public IReadOnlyList<Layer>? Layers { get; init; }

    /// <summary>
    /// The areas the model sees the app draw itself, such as a map or a chart, each marked map or not, or null when the
    /// question did not ask for them. An empty list is a reading: nothing is drawn.
    /// </summary>
    public IReadOnlyList<DrawingArea>? DrawingAreas { get; init; }

    /// <summary>
    /// A layer drawn over other content as the model read the picture, always there or opened: its kind, a short name,
    /// its box in picture 0 as left, top, right and bottom in thousandths of the picture's width and height, and
    /// whether it is modal. A backdrop takes the answer of the layer it belongs to. All model inference.
    /// </summary>
    public sealed record Layer(string Kind, string Name, IReadOnlyList<int> Box, string Modal);

    /// <summary>
    /// An area the app draws itself as the model read the picture: a short name, its box in picture 0 in thousandths, the
    /// layer it is drawn on as its number in <see cref="Layers"/> counting from 1, or 0 for the content under every layer, and
    /// whether it shows a map. All model inference.
    /// </summary>
    public sealed record DrawingArea(string Name, IReadOnlyList<int> Box, int On, string Map);

    /// <summary>The kinds of layer the model chooses from.</summary>
    public static readonly IReadOnlyList<string> LayerKinds = ["panel", "card", "sheet", "drawer", "menu", "dialog", "banner", "keyboard", "backdrop", "other"];

    /// <summary>Whether a layer is modal, as the model reads it.</summary>
    public static readonly IReadOnlyList<string> Modals = ["modal", "not_modal", "unclear"];

    /// <summary>Whether a drawing area shows a map, as the model reads it.</summary>
    public static readonly IReadOnlyList<string> Maps = ["map", "not_map", "unclear"];

    /// <summary>The answers the model chooses from.</summary>
    public static readonly IReadOnlyList<string> Answers = ["known", "new", "other_app", "unclear"];

    /// <summary>What the place is waiting on, or none.</summary>
    public static readonly IReadOnlyList<string> Waits = ["loading", "transition", "none"];

    /// <summary>What a new place is, or none when the answer is not new.</summary>
    public static readonly IReadOnlyList<string> NewKinds = ["screen", "overlay", "full_screen_overlay", "none"];

    public static readonly IReadOnlyList<string> Confidences = ["high", "medium", "low"];

    /// <summary>The limits an answer is held to, which the model is told. An answer past any of them is not used.</summary>
    public const int OverlayLimit = 10;
    public const int OverlayWordsLimit = 120;
    public const int StateLimit = 20;
    public const int FactLimit = 80;
    public const int ValueLimit = 120;
    public const int DiffersLimit = 400;
    public const int EvidenceLimit = 600;
    public const int IndicatorLimit = 200;
    public const int LayerLimit = 10;
    public const int LayerWordsLimit = 120;
    public const int DrawingAreaLimit = 10;
    public const int DrawingAreaWordsLimit = 120;

    /// <summary>
    /// Reads the model's JSON answer, held to the schema the model is given, for a question about the places numbered in
    /// <paramref name="places"/>. An answer of any other form, past a limit, or naming a place the question did not give, is
    /// not used: the problem names what was wrong, and nothing in it is repaired. With <paramref name="layers"/> the answer is
    /// to the question in the caching order, which also asks for the model's reading of the place: the layers and drawing
    /// areas it sees. The fields are exactly those asked for, so an answer to the other form of the question is not used.
    /// </summary>
    public static (AndroidPlacementModelAnswer? Answer, string? Problem) Parse(string content, IReadOnlySet<int> places, bool layers = false)
    {
        ArgumentNullException.ThrowIfNull(places);
        JsonElement root;
        try
        {
            using var json = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 5 });
            root = json.RootElement.Clone();
        }
        catch (JsonException)
        {
            return (null, "its answer was not JSON");
        }
        string[] fields = ["answer", "place", "over", "new_kind", "overlays_open", "state", "differs", "runner_up", "confidence", "evidence",
            "waiting", "indicator", "indicator_box", .. layers ? (string[])["layers", "drawing_areas"] : []];
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != fields.Length ||
            fields.Any(field => !root.TryGetProperty(field, out _)))
        {
            return (null, $"its answer did not have exactly the fields {string.Join(", ", fields)}");
        }
        if (Choice(root.GetProperty("answer"), Answers) is not { } answer)
        {
            return (null, "its answer was not one of " + string.Join(", ", Answers));
        }
        if (Number(root.GetProperty("place"), places) is not { } place)
        {
            return (null, "its place was not 0 or the number of a place it was given");
        }
        if ((answer == "known") != (place != 0))
        {
            return (null, "its place was not a place number for a known place, or not 0 for any other answer");
        }
        if (Number(root.GetProperty("over"), places) is not { } over)
        {
            return (null, "the screen beneath was not 0 or the number of a place it was given");
        }
        if (Choice(root.GetProperty("new_kind"), NewKinds) is not { } newKind || (answer == "new") == (newKind == "none"))
        {
            return (null, "its new_kind was not screen, overlay or full_screen_overlay for a new place, or none for any other answer");
        }
        if (root.GetProperty("overlays_open") is not { ValueKind: JsonValueKind.Array } overlayList || overlayList.GetArrayLength() > OverlayLimit ||
            overlayList.EnumerateArray().Any(entry => Words(entry, OverlayWordsLimit, empty: false) is null))
        {
            return (null, $"the overlays open were not a list of at most {OverlayLimit} entries of up to {OverlayWordsLimit} characters" +
                AndroidAnswerFaults.ListFault(root.GetProperty("overlays_open"), OverlayLimit, entry => AndroidAnswerFaults.Fault(entry, OverlayWordsLimit, empty: false)));
        }
        var overlays = overlayList.EnumerateArray().Select(entry => Words(entry, OverlayWordsLimit, empty: false)!).ToArray();
        var states = new List<StateFact>();
        if (root.GetProperty("state") is not { ValueKind: JsonValueKind.Array } stateList || stateList.GetArrayLength() > StateLimit ||
            !stateList.EnumerateArray().All(entry =>
            {
                if (entry.ValueKind != JsonValueKind.Object || entry.EnumerateObject().Count() != 2 ||
                    !entry.TryGetProperty("fact", out var factValue) || !entry.TryGetProperty("value", out var valueValue) ||
                    Words(factValue, FactLimit, empty: false) is not { } fact || Words(valueValue, ValueLimit, empty: true) is not { } value)
                {
                    return false;
                }
                states.Add(new(fact, value));
                return true;
            }))
        {
            return (null, $"its state was not a list of at most {StateLimit} facts, each with a fact of up to {FactLimit} characters and a value of up to {ValueLimit}" +
                AndroidAnswerFaults.ListFault(root.GetProperty("state"), StateLimit, StateFault));
        }
        if (Words(root.GetProperty("differs"), DiffersLimit, empty: true) is not { } differs)
        {
            return (null, $"how it differs was not on one line, or longer than {DiffersLimit} characters" +
                AndroidAnswerFaults.Detail(AndroidAnswerFaults.Fault(root.GetProperty("differs"), DiffersLimit, empty: true)));
        }
        if (Number(root.GetProperty("runner_up"), places) is not { } runnerUp)
        {
            return (null, "its runner-up was not 0 or the number of a place it was given");
        }
        if (Choice(root.GetProperty("confidence"), Confidences) is not { } confidence)
        {
            return (null, "its confidence was not one of " + string.Join(", ", Confidences));
        }
        if (Words(root.GetProperty("evidence"), EvidenceLimit, empty: false) is not { } evidence)
        {
            return (null, $"its evidence was empty, not on one line, or longer than {EvidenceLimit} characters" +
                AndroidAnswerFaults.Detail(AndroidAnswerFaults.Fault(root.GetProperty("evidence"), EvidenceLimit, empty: false)));
        }
        if (Choice(root.GetProperty("waiting"), Waits) is not { } waiting)
        {
            return (null, "what it is waiting on was not one of " + string.Join(", ", Waits));
        }
        if (Words(root.GetProperty("indicator"), IndicatorLimit, empty: true) is not { } indicator || (waiting == "none") != (indicator.Length == 0))
        {
            return (null, $"its indicator was not on one line within {IndicatorLimit} characters, given for loading or a transition " +
                "and empty for none" + AndroidAnswerFaults.Detail(AndroidAnswerFaults.Fault(root.GetProperty("indicator"), IndicatorLimit, empty: true) ??
                    (waiting == "none" ? "it was given with nothing waited on" : "it was empty while waiting on " + waiting)));
        }
        if (Box(root.GetProperty("indicator_box")) is not { } box || waiting == "none" && box.Length > 0)
        {
            return (null, "its indicator_box was not empty or four numbers from 0 to 1000 with left below right and top below bottom, " +
                "or was given with nothing waited on");
        }
        List<Layer>? read = null;
        List<DrawingArea>? drawn = null;
        if (layers)
        {
            read = [];
            var layerList = root.GetProperty("layers");
            if (layerList.ValueKind != JsonValueKind.Array || layerList.GetArrayLength() > LayerLimit ||
                layerList.EnumerateArray().Any(entry => LayerFault(entry) is not null))
            {
                return (null, $"its layers were not a list of at most {LayerLimit}, top first, each with exactly the fields kind, name, box " +
                    $"and modal: kind one of {string.Join(", ", LayerKinds)}, a name of up to {LayerWordsLimit} characters, a box of four " +
                    $"numbers from 0 to 1000 with left below right and top below bottom, and modal one of {string.Join(", ", Modals)}" +
                    AndroidAnswerFaults.ListFault(layerList, LayerLimit, LayerFault));
            }
            read.AddRange(layerList.EnumerateArray().Select(entry => new Layer(entry.GetProperty("kind").GetString()!,
                Words(entry.GetProperty("name"), LayerWordsLimit, empty: false)!, Box(entry.GetProperty("box"))!,
                entry.GetProperty("modal").GetString()!)));
            var areaList = root.GetProperty("drawing_areas");
            if (areaList.ValueKind != JsonValueKind.Array || areaList.GetArrayLength() > DrawingAreaLimit ||
                areaList.EnumerateArray().Any(entry => AreaFault(entry, read.Count) is not null))
            {
                return (null, $"its drawing areas were not a list of at most {DrawingAreaLimit}, each with exactly the fields name, box, " +
                    $"layer and map: a name of up to {DrawingAreaWordsLimit} characters, a box of four numbers from 0 to 1000 with left " +
                    "below right and top below bottom, layer 0 for the content under every layer or the number of a layer given, counting " +
                    $"from 1, and map one of {string.Join(", ", Maps)}" +
                    AndroidAnswerFaults.ListFault(areaList, DrawingAreaLimit, entry => AreaFault(entry, read.Count)));
            }
            drawn = [.. areaList.EnumerateArray().Select(entry => new DrawingArea(Words(entry.GetProperty("name"), DrawingAreaWordsLimit, empty: false)!,
                Box(entry.GetProperty("box"))!, entry.GetProperty("layer").GetInt32(), entry.GetProperty("map").GetString()!))];
        }
        return (new(answer, place == 0 ? null : place, over == 0 ? null : over, newKind == "none" ? null : newKind, overlays, states,
            differs, runnerUp == 0 ? null : runnerUp, confidence, evidence)
        {
            Waiting = waiting == "none" ? null : waiting,
            Indicator = indicator,
            IndicatorBox = box.Length == 0 ? null : box,
            Layers = read,
            DrawingAreas = drawn
        }, null);
    }

    // What is wrong with one layer in words, or null when nothing is.
    private static string? LayerFault(JsonElement entry)
    {
        if (AndroidAnswerFaults.FieldsFault(entry, ["kind", "name", "box", "modal"]) is { } fields)
        {
            return fields;
        }
        return Choice(entry.GetProperty("kind"), LayerKinds) is null ? "had a kind" + AndroidAnswerFaults.Choice(entry.GetProperty("kind"), "that").TrimStart(':') :
            AndroidAnswerFaults.Fault(entry.GetProperty("name"), LayerWordsLimit, empty: false) is { } name ? "had a name that " + name :
            Box(entry.GetProperty("box")) is not { Length: 4 } ? "had a box that was not four numbers from 0 to 1000 with left below right and top below bottom" :
            Choice(entry.GetProperty("modal"), Modals) is null ? "had a modal" + AndroidAnswerFaults.Choice(entry.GetProperty("modal"), "that").TrimStart(':') : null;
    }

    // What is wrong with one drawing area in words, or null when nothing is; it may be drawn on any of the layers given.
    private static string? AreaFault(JsonElement entry, int layers)
    {
        if (AndroidAnswerFaults.FieldsFault(entry, ["name", "box", "layer", "map"]) is { } fields)
        {
            return fields;
        }
        var on = entry.GetProperty("layer");
        return AndroidAnswerFaults.Fault(entry.GetProperty("name"), DrawingAreaWordsLimit, empty: false) is { } name ? "had a name that " + name :
            Box(entry.GetProperty("box")) is not { Length: 4 } ? "had a box that was not four numbers from 0 to 1000 with left below right and top below bottom" :
            on.ValueKind != JsonValueKind.Number || !on.TryGetInt32(out var number) || number < 0 || number > layers ?
                string.Create(CultureInfo.InvariantCulture, $"had a layer that was not 0 or from 1 to {layers}") :
            Choice(entry.GetProperty("map"), Maps) is null ? "had a map" + AndroidAnswerFaults.Choice(entry.GetProperty("map"), "that").TrimStart(':') : null;
    }

    // An empty list, or left, top, right and bottom in thousandths, with left below right and top below bottom. Null otherwise.
    private static int[]? Box(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() is not (0 or 4) ||
            value.EnumerateArray().Any(entry => entry.ValueKind != JsonValueKind.Number || !entry.TryGetInt32(out var number) || number is < 0 or > 1000))
        {
            return null;
        }
        var box = value.EnumerateArray().Select(entry => entry.GetInt32()).ToArray();
        return box.Length == 0 || box[0] < box[2] && box[1] < box[3] ? box : null;
    }

    private static string? Choice(JsonElement value, IReadOnlyList<string> choices) =>
        value.ValueKind == JsonValueKind.String && value.GetString() is { } text && choices.Contains(text) ? text : null;

    private static int? Number(JsonElement value, IReadOnlySet<int> places) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && (number == 0 || places.Contains(number)) ? number : null;

    /// <summary>
    /// The rule a problem from <see cref="Parse"/> names, without the detail after its colon: an answer asked again that
    /// breaks the same rule again has made no progress, whatever its detail.
    /// </summary>
    public static string Rule(string problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        var colon = problem.IndexOf(": ", StringComparison.Ordinal);
        return colon < 0 ? problem : problem[..colon];
    }

    // What is wrong with one state fact in words, or null when nothing is.
    private static string? StateFault(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object || entry.EnumerateObject().Count() != 2 ||
            !entry.TryGetProperty("fact", out var fact) || !entry.TryGetProperty("value", out var value))
        {
            return "did not have exactly the fields fact and value";
        }
        return AndroidAnswerFaults.Fault(fact, FactLimit, empty: false) is { } factFault ? "had a fact that " + factFault :
            AndroidAnswerFaults.Fault(value, ValueLimit, empty: true) is { } valueFault ? "had a value that " + valueFault : null;
    }

    // Text on one line within the limit, trimmed; empty only where allowed. Null when it is not.
    private static string? Words(JsonElement value, int limit, bool empty)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } text)
        {
            return null;
        }
        text = text.Trim();
        return text.Length > limit || text.Any(char.IsControl) || !empty && !text.Any(char.IsLetterOrDigit) ? null : text;
    }

    /// <summary>The answer in one line of words, for markers and the replay.</summary>
    public string Summary => Answer switch
    {
        "known" => $"Place {Place}" + (Over is { } beneath ? $", over Place {beneath}" : ""),
        "new" => $"a new {NewKind?.Replace('_', ' ')}" + (Over is { } under ? $" over Place {under}" : ""),
        "other_app" => "another app",
        _ => "unclear"
    } + (Waiting switch { "loading" => ", still loading", "transition" => ", still moving into place", _ => "" }) + $" ({Confidence} confidence)";
}

/// <summary>
/// The question the model channel is asked at every decision about where the phone is: the app's part of the screenshot,
/// the tree brief, the windows in front, the place's own titles, and every place the resolver knows, each with its
/// understanding (step 2) and, for the candidates the tree channel ranks highest, a reference picture. Each place is
/// numbered as the resolver numbers it.
/// </summary>
public sealed record AndroidPlacementQuestion(AndroidLivePreviewFrame Picture, string Tree, string Windows, IReadOnlyList<string> Titles,
    IReadOnlyList<AndroidPlacementQuestion.Candidate> Candidates)
{
    /// <summary>
    /// A known place: its number, the recorder's label and kind, the place it opened over, its name and understanding from
    /// the model where it has them, and a reference picture with the state facts the tree read from it, or none.
    /// </summary>
    public sealed record Candidate(int Number, string Label, string Kind, int? Over, string? Name, AndroidScreenUnderstanding? Understanding,
        AndroidLivePreviewFrame? Picture, string? PictureFacts)
    {
        /// <summary>How the recorder holds the place, in words for the question.</summary>
        public string Held => Kind == "overlay" ?
            (Over is { } over ? $"an overlay over place {over.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : "an overlay") : "a screen";
    }

    /// <summary>The place numbers the question gives, which the answer may name.</summary>
    public IReadOnlySet<int> Numbers => Candidates.Select(candidate => candidate.Number).ToHashSet();

    /// <summary>
    /// The model's last answer to this same question and why it could not be used, when the question is asked again
    /// for that reason, or null for a first ask.
    /// </summary>
    public AndroidPlacementCorrection? Correction { get; init; }

    /// <summary>
    /// The windows on the screen in words for the question, front first: each one's type, layer, bounds in phone pixels,
    /// whether it is active, its title, and the package of its first node. Package names are evidence of which app is in
    /// front; nothing here knows any app.
    /// </summary>
    public static string WindowsText(IReadOnlyList<AndroidLiveWindowSnapshot> windows)
    {
        ArgumentNullException.ThrowIfNull(windows);
        return windows.Count == 0 ? "none" : string.Join("; ", windows.OrderByDescending(entry => entry.Window.Layer).Select(entry =>
        {
            var window = entry.Window;
            var b = window.Bounds;
            var package = entry.Items?.Nodes.FirstOrDefault()?.PackageName;
            return $"{window.TypeName}, layer {window.Layer}, [{b.Left},{b.Top},{b.Right},{b.Bottom}]{(window.Active ? ", active" : "")}" +
                $"{(window.Title is { Length: > 0 } title ? $", title \"{title}\"" : "")}{(package is null ? "" : $", package {package}")}";
        }));
    }
}

/// <summary>
/// An answer the model gave that was not in the form asked, as it gave it, and the problem in words, naming the rule it
/// broke and the exact fault, so the model can be asked the same question again with both.
/// </summary>
public sealed record AndroidPlacementCorrection(string Content, string Problem);

/// <summary>
/// The model channel's answer to a placement question, or why there is none: the answer as the model gave it, the model,
/// the hash of the request as sent, and the hash of the question in a form that does not depend on the model's provider,
/// so a replay can find the answer again.
/// </summary>
/// <param name="Problem">Why the model gave no usable answer, or null when it did.</param>
public sealed record AndroidPlacementModelReply(string? Problem, string? Model)
{
    public AndroidPlacementModelAnswer? Answer { get; init; }
    public string? Content { get; init; }
    public string? Request { get; init; }
    public string? Question { get; init; }

    /// <summary>
    /// Whether the model answered, but not in the form asked: <see cref="Content"/> is its answer and <see cref="Problem"/>
    /// names the rule it broke, as <see cref="AndroidPlacementModelAnswer.Parse"/> found it. The same question asked
    /// again with both can give a usable answer; no other problem can be helped that way.
    /// </summary>
    public bool Malformed { get; init; }

    /// <summary>The reply for the recording, as one line of JSON. A replay can read the answer back from it.</summary>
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

/// <summary>
/// The parts of a phone picture that belong to the app, and whether a picture is still. Android's status bar and
/// navigation bar are system windows the width of the display at its top and bottom edges; they are cut off by their
/// bounds in Android's window list, not by fixed sizes, so a phone with other bars, or with none, is cut correctly.
/// </summary>
public static class AndroidPictureArea
{
    /// <summary>Android's window type for system windows such as the status and navigation bars (TYPE_SYSTEM).</summary>
    public const int SystemWindowType = 3;

    /// <summary>
    /// The rows of the display, in phone pixels, between the system windows the width of the display that touch its top and
    /// bottom edges, and the display's size, from the windows that start at its top-left corner. Null when the windows do
    /// not give the display's size.
    /// </summary>
    public static (int Top, int Bottom, int Width, int Height)? AppRows(IReadOnlyList<AndroidAccessibilityWindow> windows)
    {
        ArgumentNullException.ThrowIfNull(windows);
        var width = windows.Where(window => window.Bounds.Left == 0).Select(window => window.Bounds.Right).DefaultIfEmpty(0).Max();
        var height = windows.Where(window => window.Bounds.Top == 0).Select(window => window.Bounds.Bottom).DefaultIfEmpty(0).Max();
        if (width <= 0 || height <= 0)
        {
            return null;
        }
        var bars = windows.Where(window => window.Type == SystemWindowType && window.Bounds.Left <= 0 && window.Bounds.Right >= width).ToArray();
        var top = bars.Where(bar => bar.Bounds.Top <= 0 && bar.Bounds.Bottom < height).Select(bar => bar.Bounds.Bottom).DefaultIfEmpty(0).Max();
        var bottom = bars.Where(bar => bar.Bounds.Bottom >= height && bar.Bounds.Top > top).Select(bar => bar.Bounds.Top).DefaultIfEmpty(height).Min();
        return bottom > top ? (top, bottom, width, height) : null;
    }

    /// <summary>
    /// The picture cut to the app's rows, scaled from phone pixels to the picture's own size, or the picture whole when the
    /// windows do not give the rows.
    /// </summary>
    public static AndroidLivePreviewFrame AppPart(AndroidLivePreviewFrame picture, IReadOnlyList<AndroidAccessibilityWindow> windows)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (AppRows(windows) is not var (top, bottom, _, height))
        {
            return picture;
        }
        var scale = (double)picture.Height / height;
        var first = Math.Clamp((int)Math.Ceiling(top * scale), 0, picture.Height - 1);
        var last = Math.Clamp((int)Math.Floor(bottom * scale), first + 1, picture.Height);
        var row = picture.Width * 3;
        return picture with { Height = last - first, Rgb = picture.Rgb.Slice(first * row, (last - first) * row) };
    }

    /// <summary>
    /// Whether two pictures of the same size show the same: at most <paramref name="share"/> of their pixels differ by more
    /// than <paramref name="tolerance"/> in any colour.
    /// </summary>
    public static bool Same(AndroidLivePreviewFrame first, AndroidLivePreviewFrame second, double share, int tolerance)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.Width != second.Width || first.Height != second.Height)
        {
            return false;
        }
        var a = first.Rgb.Span;
        var b = second.Rgb.Span;
        var differ = 0L;
        for (var i = 0; i + 2 < a.Length; i += 3)
        {
            if (Math.Abs(a[i] - b[i]) > tolerance || Math.Abs(a[i + 1] - b[i + 1]) > tolerance || Math.Abs(a[i + 2] - b[i + 2]) > tolerance)
            {
                differ++;
            }
        }
        return differ <= share * (a.Length / 3);
    }

    /// <summary>
    /// The smallest area holding every pixel that differs by more than <paramref name="tolerance"/> in any colour between two
    /// pictures of the same size, as left, top, right (exclusive) and bottom (exclusive) in the pictures' own pixels; null
    /// when none differs or the sizes differ.
    /// </summary>
    public static (int Left, int Top, int Right, int Bottom)? Changed(AndroidLivePreviewFrame first, AndroidLivePreviewFrame second, int tolerance)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.Width != second.Width || first.Height != second.Height)
        {
            return null;
        }
        var a = first.Rgb.Span;
        var b = second.Rgb.Span;
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (var y = 0; y < first.Height; y++)
        {
            var row = y * first.Width * 3;
            for (var x = 0; x < first.Width; x++)
            {
                var i = row + x * 3;
                if (i + 2 >= a.Length)
                {
                    break;
                }
                if (Math.Abs(a[i] - b[i]) > tolerance || Math.Abs(a[i + 1] - b[i + 1]) > tolerance || Math.Abs(a[i + 2] - b[i + 2]) > tolerance)
                {
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x + 1);
                    bottom = Math.Max(bottom, y + 1);
                }
            }
        }
        return right < 0 ? null : (left, top, right, bottom);
    }

    /// <summary>
    /// Whether two pictures of the same size show the same outside <paramref name="area"/>, in the pictures' own pixels: at
    /// most <paramref name="share"/> of the pixels outside it differ by more than <paramref name="tolerance"/> in any colour.
    /// A spinner or loading animation turning in its own area leaves the rest of the picture the same.
    /// </summary>
    public static bool SameOutside(AndroidLivePreviewFrame first, AndroidLivePreviewFrame second, (int Left, int Top, int Right, int Bottom)? area,
        double share, int tolerance)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.Width != second.Width || first.Height != second.Height)
        {
            return false;
        }
        var a = first.Rgb.Span;
        var b = second.Rgb.Span;
        long differ = 0, outside = 0;
        for (var y = 0; y < first.Height; y++)
        {
            var row = y * first.Width * 3;
            for (var x = 0; x < first.Width; x++)
            {
                var i = row + x * 3;
                if (i + 2 >= a.Length)
                {
                    break;
                }
                if (area is var (left, top, right, bottom) && x >= left && x < right && y >= top && y < bottom)
                {
                    continue;
                }
                outside++;
                if (Math.Abs(a[i] - b[i]) > tolerance || Math.Abs(a[i + 1] - b[i + 1]) > tolerance || Math.Abs(a[i + 2] - b[i + 2]) > tolerance)
                {
                    differ++;
                }
            }
        }
        return differ <= share * outside;
    }

    /// <summary>
    /// Whether the picture was still from <paramref name="from"/> for the settle wait: every picture taken after it within
    /// the wait shows the same app part as the picture shown at <paramref name="from"/>, the last taken at or before it, or
    /// else the first after it. Pictures are the app part, in time order, with times in ticks. The phone sends a picture
    /// only when the screen changes, so with no picture after it in the wait, the pictures say nothing against it.
    /// </summary>
    public static bool Still(IReadOnlyList<(long Time, AndroidLivePreviewFrame Picture)> pictures, long from, TimeSpan wait, double share, int tolerance)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        var shown = pictures.LastOrDefault(entry => entry.Time <= from);
        var after = pictures.Where(entry => entry.Time > from && entry.Time <= from + wait.Ticks).ToArray();
        if (shown.Picture is null)
        {
            if (after.Length == 0)
            {
                return true;
            }
            shown = after[0];
            after = after[1..];
        }
        return after.All(entry => Same(shown.Picture, entry.Picture, share, tolerance));
    }
}
