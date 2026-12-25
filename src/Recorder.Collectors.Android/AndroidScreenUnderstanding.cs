using System.Text;
using System.Text.Json;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// What the model judged a screen or overlay to be (stage 3b, change 2 of
/// docs/architecture/android-screen-understanding-plan.md): its name, its kind, what it opens over, its purpose, its
/// parts, the facts about it that can change without it becoming another place, the controls that open overlays, and the
/// controls it shows that the tree does not have. All of it is model inference. Boxes are 0 to 1000 on the picture named
/// by its index: 0 for the screenshot, then each screen-long part of the stitched picture in turn.
/// </summary>
public sealed record AndroidScreenUnderstanding(string Name, string Kind, string? Over, string Purpose,
    IReadOnlyList<AndroidScreenUnderstanding.Part> Parts, IReadOnlyList<AndroidScreenUnderstanding.StateFact> States,
    IReadOnlyList<string> OpensOverlays, IReadOnlyList<AndroidScreenUnderstanding.Unexposed> NotInTree)
{
    /// <summary>A region or component of the place, as the model saw it.</summary>
    public sealed record Part(string Name, string Role, int Picture, AndroidNodeBounds Box, bool InTree);

    /// <summary>A fact that can change without the place becoming another: what it is, its value now, and how it was seen.</summary>
    public sealed record StateFact(string Fact, string Value, string Seen);

    /// <summary>A control the model saw that no node of the tree stands for.</summary>
    public sealed record Unexposed(string Description, int Picture, AndroidNodeBounds Box);

    /// <summary>The kinds the model chooses from.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["screen", "overlay", "full_screen_overlay", "other_app_window", "unclear"];

    /// <summary>The limits an answer is held to, which the model is told. An answer past any of them is not used.</summary>
    public const int NameLimit = 60;
    public const int OverLimit = 120;
    public const int PurposeLimit = 400;
    public const int PartLimit = 40;
    public const int PartWordsLimit = 80;
    public const int RoleLimit = 40;
    public const int StateLimit = 20;
    public const int FactLimit = 80;
    public const int ValueLimit = 120;
    public const int SeenLimit = 200;
    public const int OpensLimit = 20;
    public const int OpensWordsLimit = 160;
    public const int UnexposedLimit = 40;
    public const int UnexposedWordsLimit = 160;

    /// <summary>The kind in words, for the report.</summary>
    public string KindWords => Kind switch
    {
        "screen" => "a screen",
        "overlay" => "an overlay over a screen",
        "full_screen_overlay" => "a full-screen overlay over a screen",
        "other_app_window" => "another app's window",
        _ => "unclear"
    };

    /// <summary>Whether the model took it to be an overlay of either kind.</summary>
    public bool IsOverlay => Kind is "overlay" or "full_screen_overlay";

    /// <summary>
    /// Whether two names are the same name: equal once trimmed, with runs of white space taken as one space, ignoring case.
    /// </summary>
    public static bool SameName(string? first, string? second) =>
        first is not null && second is not null && string.Equals(Folded(first), Folded(second), StringComparison.OrdinalIgnoreCase);

    private static string Folded(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Reads the model's JSON answer, held to the schema the model is given, for a question with <paramref name="pictures"/>
    /// pictures. An answer of any other form, or past the limits, is not used: the problem names what was wrong, and nothing
    /// in it is repaired.
    /// </summary>
    public static (AndroidScreenUnderstanding? Understanding, string? Problem) Parse(string content, int pictures)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pictures);
        JsonElement root;
        try
        {
            using var json = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 6 });
            root = json.RootElement.Clone();
        }
        catch (JsonException)
        {
            return (null, "its answer was not JSON");
        }
        string[] fields = ["name", "kind", "over", "purpose", "parts", "states", "opens_overlays", "not_in_tree"];
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != fields.Length ||
            fields.Any(field => !root.TryGetProperty(field, out _)))
        {
            return (null, $"its answer did not have exactly the fields {string.Join(", ", fields)}");
        }
        if (Words(root.GetProperty("name"), NameLimit, empty: false) is not { } name)
        {
            return (null, $"its name was empty, not on one line, or longer than {NameLimit} characters" +
                It(root.GetProperty("name"), NameLimit, empty: false));
        }
        if (root.GetProperty("kind") is not { ValueKind: JsonValueKind.String } kindValue || kindValue.GetString() is not { } kind ||
            !Kinds.Contains(kind))
        {
            return (null, "its kind was not one of " + string.Join(", ", Kinds) + AndroidAnswerFaults.Detail(
                root.GetProperty("kind") is { ValueKind: JsonValueKind.String } given ? $"it was \"{given.GetString()}\"" : "it was not text"));
        }
        if (Words(root.GetProperty("over"), OverLimit, empty: true) is not { } over)
        {
            return (null, $"what it opens over was not on one line, or longer than {OverLimit} characters" +
                It(root.GetProperty("over"), OverLimit, empty: true));
        }
        if (Words(root.GetProperty("purpose"), PurposeLimit, empty: false) is not { } purpose)
        {
            return (null, $"its purpose was empty, not on one line, or longer than {PurposeLimit} characters" +
                It(root.GetProperty("purpose"), PurposeLimit, empty: false));
        }

        var parts = new List<Part>();
        if (!Each(root.GetProperty("parts"), PartLimit, PartFields, entry =>
            {
                if (Words(entry.GetProperty("name"), PartWordsLimit, empty: false) is not { } words ||
                    Words(entry.GetProperty("role"), RoleLimit, empty: false) is not { } role ||
                    Picture(entry.GetProperty("picture"), pictures) is not { } picture || Box(entry.GetProperty("box")) is not { } box ||
                    entry.GetProperty("in_tree").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return false;
                }
                parts.Add(new(words, role, picture, box, entry.GetProperty("in_tree").GetBoolean()));
                return true;
            }))
        {
            return (null, $"its parts were not a list of at most {PartLimit} parts, each with a name of up to {PartWordsLimit} characters, a role " +
                $"of up to {RoleLimit}, a picture number from 0 to {pictures - 1}, a box from 0 to 1000 and whether it is in the tree" +
                AndroidAnswerFaults.ListFault(root.GetProperty("parts"), PartLimit, entry => AndroidAnswerFaults.FieldsFault(entry, PartFields) ??
                    Had("a name", entry.GetProperty("name"), PartWordsLimit, empty: false) ?? Had("a role", entry.GetProperty("role"), RoleLimit, empty: false) ??
                    PictureFault(entry.GetProperty("picture"), pictures) ?? BoxFault(entry.GetProperty("box")) ??
                    (entry.GetProperty("in_tree").ValueKind is JsonValueKind.True or JsonValueKind.False ? null : "had an in_tree that was not true or false")));
        }

        var states = new List<StateFact>();
        if (!Each(root.GetProperty("states"), StateLimit, StateFields, entry =>
            {
                if (Words(entry.GetProperty("fact"), FactLimit, empty: false) is not { } fact ||
                    Words(entry.GetProperty("value"), ValueLimit, empty: true) is not { } value ||
                    Words(entry.GetProperty("seen"), SeenLimit, empty: true) is not { } seen)
                {
                    return false;
                }
                states.Add(new(fact, value, seen));
                return true;
            }))
        {
            return (null, $"its states were not a list of at most {StateLimit} facts, each with a fact of up to {FactLimit} characters, " +
                $"a value of up to {ValueLimit} and how it was seen in up to {SeenLimit}" +
                AndroidAnswerFaults.ListFault(root.GetProperty("states"), StateLimit, entry => AndroidAnswerFaults.FieldsFault(entry, StateFields) ??
                    Had("a fact", entry.GetProperty("fact"), FactLimit, empty: false) ?? Had("a value", entry.GetProperty("value"), ValueLimit, empty: true) ??
                    Had("a seen text", entry.GetProperty("seen"), SeenLimit, empty: true)));
        }

        var opens = new List<string>();
        if (root.GetProperty("opens_overlays") is not { ValueKind: JsonValueKind.Array } openList || openList.GetArrayLength() > OpensLimit ||
            openList.EnumerateArray().Any(entry => Words(entry, OpensWordsLimit, empty: false) is null))
        {
            return (null, $"the controls that open overlays were not a list of at most {OpensLimit} entries of up to {OpensWordsLimit} characters" +
                AndroidAnswerFaults.ListFault(root.GetProperty("opens_overlays"), OpensLimit, entry => AndroidAnswerFaults.Fault(entry, OpensWordsLimit, empty: false)));
        }
        opens.AddRange(openList.EnumerateArray().Select(entry => Words(entry, OpensWordsLimit, empty: false)!));

        var unexposed = new List<Unexposed>();
        if (!Each(root.GetProperty("not_in_tree"), UnexposedLimit, UnexposedFields, entry =>
            {
                if (Words(entry.GetProperty("description"), UnexposedWordsLimit, empty: false) is not { } words ||
                    Picture(entry.GetProperty("picture"), pictures) is not { } picture || Box(entry.GetProperty("box")) is not { } box)
                {
                    return false;
                }
                unexposed.Add(new(words, picture, box));
                return true;
            }))
        {
            return (null, $"the controls not in the tree were not a list of at most {UnexposedLimit} entries, each with a description of up to " +
                $"{UnexposedWordsLimit} characters, a picture number from 0 to {pictures - 1} and a box from 0 to 1000" +
                AndroidAnswerFaults.ListFault(root.GetProperty("not_in_tree"), UnexposedLimit, entry => AndroidAnswerFaults.FieldsFault(entry, UnexposedFields) ??
                    Had("a description", entry.GetProperty("description"), UnexposedWordsLimit, empty: false) ??
                    PictureFault(entry.GetProperty("picture"), pictures) ?? BoxFault(entry.GetProperty("box"))));
        }
        return (new(name, kind, over.Length == 0 ? null : over, purpose, parts, states, opens, unexposed), null);
    }

    private static readonly string[] PartFields = ["name", "role", "picture", "box", "in_tree"];
    private static readonly string[] StateFields = ["fact", "value", "seen"];
    private static readonly string[] UnexposedFields = ["description", "picture", "box"];

    // The exact fault of a text field after a colon (L50), or nothing.
    private static string It(JsonElement value, int limit, bool empty) =>
        AndroidAnswerFaults.Fault(value, limit, empty) is { } fault ? AndroidAnswerFaults.Detail("it " + fault) : "";

    // The exact fault of a text field of an entry in a list, or null.
    private static string? Had(string what, JsonElement value, int limit, bool empty) =>
        AndroidAnswerFaults.Fault(value, limit, empty) is { } fault ? $"had {what} that {fault}" : null;

    private static string? PictureFault(JsonElement value, int pictures) => Picture(value, pictures) is null ?
        $"had a picture number that was not from 0 to {pictures - 1}" : null;

    private static string? BoxFault(JsonElement value) => Box(value) is null ?
        "had a box that was not four numbers from 0 to 1000 with left below right and top below bottom" : null;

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

    private static int? Picture(JsonElement value, int pictures) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= 0 && number < pictures ? number : null;

    private static AndroidNodeBounds? Box(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 4)
        {
            return null;
        }
        var coords = new int[4];
        for (var i = 0; i < coords.Length; i++)
        {
            if (value[i].ValueKind != JsonValueKind.Number || !value[i].TryGetInt32(out coords[i]) || coords[i] is < 0 or > 1000)
            {
                return null;
            }
        }
        return coords[0] < coords[2] && coords[1] < coords[3] ? new(coords[0], coords[1], coords[2], coords[3]) : null;
    }

    // A list of at most limit objects with exactly the fields given, each read by the reader, which says whether it was valid.
    private static bool Each(JsonElement list, int limit, string[] fields, Func<JsonElement, bool> read) =>
        list.ValueKind == JsonValueKind.Array && list.GetArrayLength() <= limit &&
        list.EnumerateArray().All(entry => entry.ValueKind == JsonValueKind.Object && entry.EnumerateObject().Count() == fields.Length &&
            fields.All(field => entry.TryGetProperty(field, out _)) && read(entry));

    /// <summary>
    /// The understanding as JSON for a question about another picture, such as where the phone is: its name, kind, what
    /// it opens over, purpose, parts with their roles, state facts with their values, the controls that open overlays, and
    /// what the tree lacks, without the boxes and picture numbers, which refer to the pictures it was first asked with.
    /// </summary>
    public string DescriptionJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("name", Name);
            writer.WriteString("kind", Kind);
            writer.WriteString("over", Over ?? "");
            writer.WriteString("purpose", Purpose);
            writer.WriteStartArray("parts");
            foreach (var part in Parts)
            {
                writer.WriteStartObject();
                writer.WriteString("name", part.Name);
                writer.WriteString("role", part.Role);
                writer.WriteBoolean("in_tree", part.InTree);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("states");
            foreach (var state in States)
            {
                writer.WriteStartObject();
                writer.WriteString("fact", state.Fact);
                writer.WriteString("value", state.Value);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("opens_overlays");
            foreach (var control in OpensOverlays)
            {
                writer.WriteStringValue(control);
            }
            writer.WriteEndArray();
            writer.WriteStartArray("not_in_tree");
            foreach (var control in NotInTree)
            {
                writer.WriteStringValue(control.Description);
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>The understanding as JSON in the answer's own form, for a question that names another place.</summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("name", Name);
            writer.WriteString("kind", Kind);
            writer.WriteString("over", Over ?? "");
            writer.WriteString("purpose", Purpose);
            writer.WriteStartArray("parts");
            foreach (var part in Parts)
            {
                writer.WriteStartObject();
                writer.WriteString("name", part.Name);
                writer.WriteString("role", part.Role);
                writer.WriteNumber("picture", part.Picture);
                WriteBox(writer, part.Box);
                writer.WriteBoolean("in_tree", part.InTree);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("states");
            foreach (var state in States)
            {
                writer.WriteStartObject();
                writer.WriteString("fact", state.Fact);
                writer.WriteString("value", state.Value);
                writer.WriteString("seen", state.Seen);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteStartArray("opens_overlays");
            foreach (var control in OpensOverlays)
            {
                writer.WriteStringValue(control);
            }
            writer.WriteEndArray();
            writer.WriteStartArray("not_in_tree");
            foreach (var control in NotInTree)
            {
                writer.WriteStartObject();
                writer.WriteString("description", control.Description);
                writer.WriteNumber("picture", control.Picture);
                WriteBox(writer, control.Box);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());

        static void WriteBox(Utf8JsonWriter writer, AndroidNodeBounds box)
        {
            writer.WriteStartArray("box");
            writer.WriteNumberValue(box.Left);
            writer.WriteNumberValue(box.Top);
            writer.WriteNumberValue(box.Right);
            writer.WriteNumberValue(box.Bottom);
            writer.WriteEndArray();
        }
    }
}

/// <summary>
/// The question the explorer asks the model about a new screen or overlay (stage 3b, change 2): its pictures, its tree, its
/// own titles, how it was reached and the names already given in the run. <paramref name="Pictures"/> holds the screenshot
/// first, then each screen-long part of the stitched picture in turn, when mapping joined more than one segment.
/// </summary>
public sealed record AndroidUnderstandingQuestion(string Place, IReadOnlyList<AndroidLivePreviewFrame> Pictures, string Tree,
    IReadOnlyList<string> Titles, string Reached, IReadOnlyList<string> NamesUsed)
{
    /// <summary>
    /// For the question asked again because the name given was another place's: that name, the other place and its
    /// understanding. Null for the first question.
    /// </summary>
    public (string Name, string Place, AndroidScreenUnderstanding Understanding)? Repeated { get; init; }

    /// <summary>
    /// For the question asked again because the last answer to it broke a rule of its form (L50): that answer as the model
    /// gave it, and the rule it broke with the exact fault. Null otherwise.
    /// </summary>
    public (string Content, string Problem)? Correction { get; init; }
}

/// <summary>
/// The model's answer to an understanding question, or why there is none. <paramref name="Content"/> is the answer as the
/// model gave it, and <paramref name="Request"/> the hash of the request as sent, for the recording, so that a replay can
/// use the answer again.
/// </summary>
/// <param name="Problem">Why the model gave no usable answer, or null when it did.</param>
public sealed record AndroidUnderstandingAnswer(string? Problem, string? Model)
{
    public AndroidScreenUnderstanding? Understanding { get; init; }
    public string? Content { get; init; }
    public string? Request { get; init; }

    /// <summary>
    /// Whether the model answered but its answer broke a rule of its form, so the question can be asked again with the
    /// fault named; false for a question that failed or an answer that was empty, cut off or refused.
    /// </summary>
    public bool Malformed { get; init; }
}

/// <summary>The words the understanding question gives the model about a place's tree and titles.</summary>
public static class AndroidScreenBrief
{
    /// <summary>
    /// Every node of the app's window that Android reports visible to the user, in the tree's order, indented by depth:
    /// its class, view id, text, content description, state description, hint, flags and bounds in phone pixels. Nodes with
    /// no name are kept, since a control the app left unnamed is still on the screen. A password field's text is never
    /// given; the node is named a password field.
    /// </summary>
    public static string Tree(AndroidLiveWindowSnapshot app)
    {
        var nodes = app.Items?.Nodes ?? [];
        var byIndex = nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        var lines = new StringBuilder();
        foreach (var node in nodes.Where(node => node.VisibleToUser))
        {
            var depth = 0;
            var seen = new HashSet<int> { node.Index };
            for (int? at = node.Parent; at is { } here && seen.Add(here) && byIndex.TryGetValue(here, out var up); at = up.Parent)
            {
                depth++;
            }
            lines.Append(' ', Math.Min(depth, 16) * 2).Append(node.ClassName?.Split('.').Last() ?? "node");
            if (node.ViewId?.Split('/').Last() is { Length: > 0 } id)
            {
                lines.Append(" id=").Append(id);
            }
            if (node.Password)
            {
                lines.Append(" password field");
            }
            else
            {
                Quoted(lines, "text", node.Text);
            }
            Quoted(lines, "desc", node.ContentDescription);
            Quoted(lines, "state", node.StateDescription);
            if (!node.Password)
            {
                Quoted(lines, "hint", node.Hint);
            }
            var flags = Flags(node);
            if (flags.Length > 0)
            {
                lines.Append(" flags=").Append(flags);
            }
            lines.Append($" [{node.Bounds.Left},{node.Bounds.Top},{node.Bounds.Right},{node.Bounds.Bottom}]").Append('\n');
        }
        return lines.Length == 0 ? "(no visible nodes)" : lines.ToString().TrimEnd('\n');
    }

    /// <summary>The flag letters the tree summary uses, with what each means, for the model.</summary>
    public const string FlagKey = "c clickable, l long-clickable, r scrollable, s selected, k checked, f focusable, h heading, " +
        "e editable, d disabled";

    private static string Flags(AndroidAccessibilityNode node) => string.Concat(
        node.Clickable ? "c" : "", node.LongClickable ? "l" : "", node.Scrollable ? "r" : "", node.Selected ? "s" : "",
        node.Checked == "checked" ? "k" : "", node.Focusable ? "f" : "", node.Heading ? "h" : "", node.Editable ? "e" : "",
        node.Enabled ? "" : "d");

    private static void Quoted(StringBuilder lines, string label, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }
        var one = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        lines.Append(' ').Append(label).Append("=\"").Append(one.Length > 120 ? one[..120] + "..." : one).Append('"');
    }

    /// <summary>The place's own titles where Android gives them: its pane titles, its window title and its first heading.</summary>
    public static IReadOnlyList<string> Titles(AndroidLiveWindowSnapshot app)
    {
        var nodes = app.Items?.Nodes ?? [];
        var titles = new List<string>();
        foreach (var pane in nodes.Select(node => One(node.PaneTitle)).OfType<string>().Distinct())
        {
            titles.Add($"pane title: {pane}");
        }
        if (One(app.Window.Title) is { } window)
        {
            titles.Add($"window title: {window}");
        }
        if (nodes.Where(node => node.Heading && !node.Password).Select(node => One(node.Text) ?? One(node.ContentDescription))
            .FirstOrDefault(text => text is not null) is { } heading)
        {
            titles.Add($"first heading: {heading}");
        }
        return titles;
    }

    private static string? One(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
