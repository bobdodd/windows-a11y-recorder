using System.Globalization;
using System.Text.Json;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// One item of a container's content as the Android tree gives it: its shape (class, view id, and the classes and
/// order of its children) and its words. <paramref name="Cut"/> says the container's edge may cut it, so its shape and
/// words may be only the part in view. <paramref name="Place"/> is the row and column Android gives it, when it is one of
/// the container's own children and Android gives one; null otherwise. <paramref name="Covered"/> says a node drawn over
/// the container, as an app's own bar is, lies over part of it, so it was not seen whole on the screen.
/// </summary>
internal sealed record AndroidListItem(string Shape, string Text, AndroidNodeBounds Bounds, bool Cut = false,
    (int Row, int Column)? Place = null, bool Covered = false)
{
    public string Key => Shape + "\n" + Text;
}

/// <summary>
/// The question the model is asked about a list (stage 3, step 3 of docs/architecture/android-screen-understanding-plan.md):
/// the container's segment pictures so far, in order, laid out in one sheet left to right and then top to bottom.
/// </summary>
/// <param name="Views">How many segment pictures the sheet holds.</param>
/// <param name="Columns">How many pictures each row of the sheet holds.</param>
public sealed record AndroidListQuestion(AndroidLivePreviewFrame Sheet, int Views, int Columns) : IAndroidCorrectableQuestion<AndroidListQuestion>
{
    /// <summary>The last answer to this question and the rule it broke with the exact fault, when it is asked again (L50).</summary>
    public (string Content, string Problem)? Correction { get; init; }

    public AndroidListQuestion Corrected(string content, string problem) => this with { Correction = (content, problem) };
}

/// <summary>The model's answer about a list, which is inference, or why there is none.</summary>
/// <param name="Problem">Why the model gave no usable answer, or null when it did.</param>
public sealed record AndroidListAnswer(string? Problem, string? Model) : IAndroidFormedReply<AndroidListAnswer>
{
    /// <summary>The model's answer as it came, when there was one.</summary>
    public string? Content { get; init; }

    /// <summary>Whether the model answered but its answer broke a rule of its form (L50).</summary>
    public bool Malformed { get; init; }

    /// <summary>Why each earlier answer to the same question was not used, when it was asked again (L50).</summary>
    public IReadOnlyList<string> Rejected { get; init; } = [];

    public AndroidListAnswer WithProblem(string problem) => this with { Problem = problem };

    /// <summary>The answer as one line of JSON.</summary>
    public string ToJson() => JsonSerializer.Serialize(new { model = Model, problem = Problem, content = Content });

    /// <summary>Whether the model judged that the list keeps loading more items of the same kinds; null when it could not tell.</summary>
    public bool? LoadsMore { get; init; }

    /// <summary>The kinds of item the model saw, in its words.</summary>
    public IReadOnlyList<string> Kinds { get; init; } = [];

    /// <summary>Content of another kind the model saw after the list, such as a footer, in its words.</summary>
    public string? After { get; init; }

    /// <summary>How many segments had been mapped when the model was asked.</summary>
    public int Segments { get; init; }

    /// <summary>The most kinds of item, and the longest words for one, taken from an answer.</summary>
    public const int KindLimit = 12;
    public const int WordsLimit = 120;

    /// <summary>
    /// Reads the model's JSON answer: <c>{"loads_more":"yes"|"no"|"unclear","kinds":[...],"after_list":"..."}</c>. An answer
    /// of any other form, or past the limits the model is told, is not used, and the problem names what was wrong with it.
    /// </summary>
    public static AndroidListAnswer Parse(string content, string? model)
    {
        // The rule an answer broke comes before the colon and the exact fault after it (L50), so that the question can be
        // asked again with both, and an answer that breaks the same rule again is seen as no progress.
        AndroidListAnswer Unusable(string why) => new(why, model) { Content = content, Malformed = true };
        JsonElement root;
        try
        {
            using var json = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 4 });
            root = json.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Unusable("its answer was not JSON");
        }
        const string form = "its answer did not have the form asked for, loads_more as text, kinds as a list and after_list as text, and nothing else";
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Unusable(form + ": it was not an object");
        }
        if (root.EnumerateObject().Count() != 3 || !root.TryGetProperty("loads_more", out var said) || !root.TryGetProperty("kinds", out var kinds) ||
            !root.TryGetProperty("after_list", out var after))
        {
            return Unusable(form + ": it had the fields " + string.Join(", ", root.EnumerateObject().Select(field => field.Name)));
        }
        if (said.ValueKind != JsonValueKind.String || kinds.ValueKind != JsonValueKind.Array || after.ValueKind != JsonValueKind.String)
        {
            return Unusable(form + ": its " + (said.ValueKind != JsonValueKind.String ? "loads_more was not text" :
                kinds.ValueKind != JsonValueKind.Array ? "kinds was not a list" : "after_list was not text"));
        }
        if (said.GetString() is not ("yes" or "no" or "unclear") || said.GetString() is not { } word)
        {
            return Unusable($"its answer gave loads_more as something other than yes, no or unclear: it was \"{said.GetString()}\"");
        }
        if (kinds.GetArrayLength() > KindLimit)
        {
            return Unusable(string.Create(CultureInfo.InvariantCulture,
                $"its answer named more kinds of item than the {KindLimit} it was asked for at most: it named {kinds.GetArrayLength()}"));
        }
        bool? loadsMore = word switch { "yes" => true, "no" => false, _ => null };
        var names = new List<string>();
        var at = 0;
        foreach (var kind in kinds.EnumerateArray())
        {
            at++;
            var entry = string.Create(CultureInfo.InvariantCulture, $": entry {at}");
            if (kind.ValueKind != JsonValueKind.String)
            {
                return Unusable("its answer gave a kind of item that was not words" + entry + " was not text");
            }
            var name = kind.GetString()!.Trim();
            if (name.Length > WordsLimit)
            {
                return Unusable(string.Create(CultureInfo.InvariantCulture,
                    $"its answer gave a kind of item longer than the {WordsLimit} characters it was asked for at most{entry} was {name.Length} characters long"));
            }
            if (name.Any(char.IsControl))
            {
                return Unusable("its answer gave a kind of item on more than one line or with control characters" + entry + " was not on one line");
            }
            if (!name.Any(char.IsLetterOrDigit))
            {
                return Unusable("its answer gave a kind of item with no letters or digits" + entry + " had none");
            }
            names.Add(name);
        }
        var footer = after.GetString()!.Trim();
        if (footer.Length > WordsLimit)
        {
            return Unusable(string.Create(CultureInfo.InvariantCulture,
                $"its words for the content after the list were longer than the {WordsLimit} characters they were asked for at most: " +
                $"they were {footer.Length} characters long"));
        }
        if (footer.Any(char.IsControl))
        {
            return Unusable("its words for the content after the list were on more than one line or had control characters: they were not on one line");
        }
        return new(null, model) { LoadsMore = loadsMore, Kinds = names, After = footer.Length > 0 ? footer : null, Content = content };
    }
}

/// <summary>What the tree and the model showed about the list while a screen was mapped.</summary>
public sealed record AndroidListFindings
{
    /// <summary>How many kinds of item, by their shape in the tree, were mapped.</summary>
    public int Kinds { get; init; }

    /// <summary>Steps forward whose new items all had shapes mapped already, with different words.</summary>
    public int SameKindSteps { get; init; }

    /// <summary>Steps forward that brought an item of a shape not mapped before.</summary>
    public int NewKindSteps { get; init; }

    /// <summary>Each sign that the list grew as it was scrolled, in words, as observed.</summary>
    public IReadOnlyList<string> Growth { get; init; } = [];

    /// <summary>Each time the model was asked, with its answer.</summary>
    public IReadOnlyList<AndroidListAnswer> Answers { get; init; } = [];

    /// <summary>The words of the item mapped already that a step brought again first, when the list came round.</summary>
    public string? CameRoundAt { get; init; }

    /// <summary>
    /// True when the list was found to come round by Android's row numbers: a step brought, at positions not mapped before,
    /// only items whose words were mapped already. False when it came round by the order of its items.
    /// </summary>
    public bool CameRoundByPositions { get; init; }

    /// <summary>True when the container's items had words in the tree; false for a canvas, web content or images alone.</summary>
    public bool HasWords { get; init; }

    /// <summary>Why the model was not asked when the tree called for it, or null.</summary>
    public string? NotAsked { get; init; }

    /// <summary>True when there is anything to report about the list beyond its segments.</summary>
    public bool Any => Growth.Count > 0 || Answers.Count > 0 || CameRoundAt is not null || NotAsked is not null ||
        SameKindSteps > 0;

    /// <summary>The findings in words, for the report, each with its evidence status.</summary>
    public IReadOnlyList<string> Lines()
    {
        var lines = new List<string>();
        if (HasWords)
        {
            lines.Add($"Kinds of item: {Plural(Kinds, "kind")} of item by their shape in the Android tree (class, view id, and the " +
                "classes and order of their children) were mapped (observation from the tree).");
            if (SameKindSteps > 0 || NewKindSteps > 0)
            {
                lines.Add($"Of the steps forward, {Plural(SameKindSteps, "step")} brought only more items of kinds mapped already, with new " +
                    $"words, and {Plural(NewKindSteps, "step")} brought an item of a kind not mapped before (observation from the tree).");
            }
        }
        else
        {
            lines.Add("The container's items have no words in the Android tree, as in a canvas, web content or a list of pictures, so " +
                "only the pictures could say whether it keeps loading more (observation from the tree).");
        }
        lines.AddRange(Growth.Select(growth => $"Growth: {growth} (observation).").ToArray());
        if (CameRoundAt is { } round)
        {
            lines.Add(CameRoundByPositions ?
                $"The list came round: a step brought, at positions in the list not mapped before, by Android's row numbers, only items " +
                    $"whose words were mapped already, starting with \"{round}\" (observation from the tree); that the list goes on " +
                    "repeating them is inference." :
                $"The list came round: a step brought again, in the same order, items mapped already, starting with \"{round}\" " +
                    "(observation from the tree).");
        }
        if (NotAsked is { } reason)
        {
            lines.Add($"The model was not asked whether the list keeps loading more: {reason}.");
        }
        foreach (var answer in Answers)
        {
            var when = $"After {Plural(answer.Segments, "segment")}";
            foreach (var fault in answer.Rejected)
            {
                lines.Add($"{when}, an answer from the model about whether the list keeps loading more was not used because {fault}, so it " +
                    "was asked again with that answer and the fault named.");
            }
            if (answer.Problem is { } problem)
            {
                lines.Add($"{when}, the model was asked whether the list keeps loading more, but no answer could be used: {problem.TrimEnd('.')}.");
                continue;
            }
            var said = answer.LoadsMore switch
            {
                true => "it keeps loading more items of the same kinds",
                false => "it does not keep loading more; it comes to an end",
                null => "it could not tell whether the list keeps loading more",
            };
            var kinds = answer.Kinds.Count > 0 ? $" It named these kinds of item: {string.Join("; ", answer.Kinds.Select(kind => $"\"{kind}\""))}." : "";
            var after = answer.After is { Length: > 0 } footer ?
                $" It saw content of another kind after the list: \"{footer}\". A user who scrolls may not reach it while more items " +
                    "keep loading first; review it by hand (inference from the model)." : "";
            lines.Add($"{when}, the model{(answer.Model is { } name ? $", {name}," : "")} judged from the segment pictures that " +
                $"{said} (inference from the model).{kinds}{after}");
        }
        return lines;
    }

    private static string Plural(int count, string word) => count == 1 ? $"1 {word}" : $"{count} {word}s";
}

/// <summary>
/// Follows a list's items step by step while a screen is mapped: which steps bring more of the same kinds of item,
/// which bring a new kind, whether the list grows as it is scrolled, and whether it comes round to items mapped already.
/// </summary>
internal sealed class AndroidListWatch
{
    private readonly List<string> _order = [];
    private readonly HashSet<string> _keys = [];
    private readonly HashSet<string> _whole = [];
    private readonly HashSet<string> _shapes = [];
    private readonly List<string> _growth = [];
    private IReadOnlyList<AndroidListItem> _view = [];
    private IReadOnlyList<AndroidListItem> _viewAll = [];
    private int _rows;
    private int _itemCount;
    private int _maxScroll;
    private int _maxScrollX;
    // The farthest Android showed the list: the last item position in view by its scroll events, with the event; the
    // last row Android gave an item in view; and the farthest scroll position down and along.
    private (int Position, long Event)? _lastPosition;
    private int _lastRow = -1;
    // The item positions and rows seen whole and clear of anything drawn over the container, with the scroll event that
    // gave each position; and the farthest the first item in view has been, by position with its event and by row.
    private readonly Dictionary<int, long> _clearPositions = [];
    private readonly HashSet<int> _clearRows = [];
    private (int Position, long Event)? _passedPosition;
    private int _passedRow = -1;
    private (int Scroll, long Event)? _farthest;
    private (int Scroll, long Event)? _farthestX;
    private int _sameKindSteps;
    private int _newKindSteps;
    private bool _hasWords;

    internal bool HasWords => _hasWords;

    /// <summary>The items with words seen whole, by shape and words, for knowing the list again.</summary>
    internal IReadOnlySet<string> Mapped => _whole;

    private readonly HashSet<(int Row, int Column)> _places = [];
    private readonly Dictionary<(int Row, int Column), string> _placeWords = [];
    private bool _placesUntrusted;

    /// <summary>
    /// The positions Android gave the items seen, whole or cut by the edge, or none when they cannot be trusted to follow
    /// the items: two items in one view gave the same position, or one position was seen whole with other words at
    /// another time, as when an app numbers its rows on screen rather than its items.
    /// </summary>
    internal IReadOnlySet<(int Row, int Column)> Places => _placesUntrusted ? new HashSet<(int Row, int Column)>() : _places;
    internal bool Grew => _growth.Count > 0;

    internal sealed record Finding(int Fresh, int NewKinds, string? CameRound, bool ByPositions = false)
    {
        /// <summary>The step brought new items, every one of a kind mapped already.</summary>
        public bool SameKinds => Fresh > 0 && NewKinds == 0;
    }

    internal void Start(IReadOnlyList<AndroidListItem> items, int? rows)
    {
        Add(items);
        _rows = rows ?? 0;
    }

    /// <summary>
    /// Takes the items after a step forward. <paramref name="scrolls"/> are Android's scroll events from the container
    /// during the step, and <paramref name="arrivedInPlace"/> says new items arrived while the items before them stayed put.
    /// </summary>
    internal Finding Step(IReadOnlyList<AndroidListItem> items, int? rows, IEnumerable<AndroidAccessibilityEvent> scrolls,
        bool arrivedInPlace, int segment)
    {
        // An item the container's edge may cut shows only part of its shape and words, so it would look like a new
        // item once the rest of it comes into view: only whole items are judged new, and only their shapes are kinds.
        var all = items;
        items = Whole(items);
        var fresh = items.Where(item => !_keys.Contains(item.Key)).ToArray();
        var newKinds = fresh.Select(item => item.Shape).Where(shape => !_shapes.Contains(shape)).Distinct().Count();
        var round = fresh.Length == 0 ? CameRound(items) : null;
        var byPositions = fresh.Length == 0 && round is null ? CameRoundByPositions(items) : null;
        var finding = new Finding(fresh.Length, newKinds, round ?? byPositions, byPositions is not null);
        if (finding.SameKinds)
        {
            _sameKindSteps++;
        }
        else if (newKinds > 0)
        {
            _newKindSteps++;
        }
        var at = $"on the step to segment {segment}";
        Counted(at, rows, scrolls);
        if (GaveWay(all) is { } gone)
        {
            _growth.Add($"{at}, {Gone(gone)} gave way to new items, as a loading indicator does");
        }
        if (arrivedInPlace)
        {
            _growth.Add($"{at}, new items arrived at the end of the content while the items before them stayed put");
        }
        Cleared(all, scrolls);
        Add(all);
        return finding;
    }

    /// <summary>
    /// Records the positions of the items seen whole and clear of anything drawn over the container, by the last of
    /// Android's scroll events from the step that gives the positions in view, and how far along the first in view is.
    /// Where the tree holds as many items as those positions span, each item has its position in order; otherwise only
    /// the first and last in view are known to be at the first and last positions.
    /// </summary>
    private void Cleared(IReadOnlyList<AndroidListItem> items, IEnumerable<AndroidAccessibilityEvent> scrolls)
    {
        if (scrolls.LastOrDefault(scroll => AndroidListMotion.Positions(scroll) && scroll.ToIndex >= scroll.FromIndex) is not { } latest ||
            items.Count == 0)
        {
            return;
        }
        if (_passedPosition is not { } passed || latest.FromIndex > passed.Position)
        {
            _passedPosition = (latest.FromIndex, latest.Index);
        }
        var placed = items.Count == latest.ToIndex - latest.FromIndex + 1 ?
            items.Select((item, order) => (Item: item, Position: latest.FromIndex + order)) :
            [(items[0], latest.FromIndex), (items[^1], latest.ToIndex)];
        foreach (var (item, position) in placed)
        {
            if (!item.Cut && !item.Covered)
            {
                _clearPositions.TryAdd(position, latest.Index);
            }
        }
    }

    /// <summary>
    /// Takes the items read while the recorder watched, with no input, where the list seemed to end after the step to
    /// <paramref name="segment"/>. <paramref name="scrolls"/> are Android's scroll events from the container since that
    /// step began. True, with the growth recorded, when Android's row count, item count or scroll range rose, or items
    /// not seen before appeared at the end, as when a feed loads more once its end has been shown.
    /// </summary>
    internal bool Waited(IReadOnlyList<AndroidListItem> items, int? rows, IEnumerable<AndroidAccessibilityEvent> scrolls, TimeSpan watched,
        int segment)
    {
        var before = _growth.Count;
        var at = $"after the step to segment {segment}, while the recorder watched the end of the list with no input for up to " +
            $"{watched.TotalSeconds:0} s";
        Counted(at, rows, scrolls);
        // Only items past the last one in view count, or ones of another kind taking the last one's place, as items do
        // that replace a loading indicator: words that change in place, as a clock's do, are not growth.
        var whole = Whole(items);
        if (_view.Count > 0)
        {
            var last = _view[^1];
            var past = whole.Count(item => !_keys.Contains(item.Key) &&
                (item.Bounds.Top >= last.Bounds.Bottom - 1 || item.Bounds.Left >= last.Bounds.Right - 1));
            if (past > 0)
            {
                _growth.Add($"{at}, {(past == 1 ? "1 item not seen before" : $"{past} items not seen before")} appeared after the last " +
                    "item in view");
            }
            else if (GaveWay(items) is { } gone && whole.Any(item => !_keys.Contains(item.Key) && item.Shape != last.Shape))
            {
                _growth.Add($"{at}, {Gone(gone)} gave way to new items of another kind, as a loading indicator does");
            }
        }
        Add(items);
        return _growth.Count > before;
    }

    /// <summary>Records growth in Android's row count, item count and scroll range, in words.</summary>
    private void Counted(string at, int? rows, IEnumerable<AndroidAccessibilityEvent> scrolls)
    {
        if (rows is > 0 and var count)
        {
            if (_rows > 0 && count > _rows)
            {
                _growth.Add($"{at}, Android's collection information for the container rose from {_rows} to {count} rows");
            }
            _rows = Math.Max(_rows, count);
        }
        foreach (var scroll in scrolls)
        {
            if (scroll.ItemCount > 0)
            {
                if (_itemCount > 0 && scroll.ItemCount > _itemCount)
                {
                    _growth.Add($"{at}, Android's scroll event {scroll.Index} gave the container {scroll.ItemCount} items, up from {_itemCount}");
                }
                _itemCount = Math.Max(_itemCount, scroll.ItemCount);
            }
            if (scroll.MaxScrollY > 0)
            {
                if (_maxScroll > 0 && scroll.MaxScrollY > _maxScroll)
                {
                    _growth.Add($"{at}, Android's scroll event {scroll.Index} gave the container a scroll range of {scroll.MaxScrollY} pixels, " +
                        $"up from {_maxScroll}");
                }
                _maxScroll = Math.Max(_maxScroll, scroll.MaxScrollY);
                if (_farthest is not { } far || scroll.ScrollY > far.Scroll)
                {
                    _farthest = (scroll.ScrollY, scroll.Index);
                }
            }
            if (scroll.MaxScrollX > 0)
            {
                _maxScrollX = Math.Max(_maxScrollX, scroll.MaxScrollX);
                if (_farthestX is not { } far || scroll.ScrollX > far.Scroll)
                {
                    _farthestX = (scroll.ScrollX, scroll.Index);
                }
            }
            if (AndroidListMotion.Positions(scroll) && scroll.ToIndex >= scroll.FromIndex &&
                (_lastPosition is not { } last || scroll.ToIndex > last.Position))
            {
                _lastPosition = (scroll.ToIndex, scroll.Index);
            }
        }
    }

    /// <summary>
    /// What the list had loaded when it was judged to keep loading more, by Android's own measures where it gives them
    /// and also shows how far along them the list is in view: its item count from its scroll events, which also give the
    /// positions in view; its row count from its collection information, where its items give their rows and those can
    /// be trusted; and its scroll range down and along, where its scroll events give the scroll position. A measure with
    /// nothing to check it against is left out. With how many signs of growth had been seen then, and after how many segments.
    /// </summary>
    internal sealed record Loaded(int? Items, int? Rows, int? Range, int? RangeX, int Growth, int Segments)
    {
        /// <summary>True when Android gave any measure of how much the list had loaded.</summary>
        public bool Measured => Items is not null || Rows is not null || Range is not null || RangeX is not null;
    }

    /// <summary>What the list had loaded now, for the judgment that it keeps loading more after <paramref name="segments"/>.</summary>
    internal Loaded Judge(int segments) => new(_itemCount > 0 && _lastPosition is not null ? _itemCount : null,
        _rows > 0 && _lastRow >= 0 && !_placesUntrusted ? _rows : null, _maxScroll > 0 && _farthest is not null ? _maxScroll : null,
        _maxScrollX > 0 && _farthestX is not null ? _maxScrollX : null, _growth.Count, segments);

    /// <summary>
    /// Words, with their evidence status, when every item the list had loaded at <paramref name="at"/> has been in view
    /// since: by Android's item positions, the last of the items it counted then; by the rows it gave items, the last of
    /// its rows then; or by its scroll position, the end of its scroll range then. The last item counts only once it has
    /// been seen whole, neither cut by the container's edge nor under anything drawn over the container, or once the first
    /// item in view is past it, so it has passed through the view. Where Android gave no measure, the list growing again
    /// counts, as a list loads more when the end of what it holds comes near. Null otherwise.
    /// </summary>
    internal string? Shown(Loaded at)
    {
        if (at.Items is { } items)
        {
            if (_clearPositions.TryGetValue(items - 1, out var seen))
            {
                return $"Android's scroll event {seen} showed position {items - 1} of the list in view, the last of the {items} items " +
                    "Android gave it when it was judged, and the tree showed that item whole, neither cut by the container's edge nor " +
                    "under anything drawn over it (observation from the events and the tree)";
            }
            if (_passedPosition is { } passed && passed.Position > items - 1)
            {
                return $"Android's scroll event {passed.Event} showed position {passed.Position} first in view, past position {items - 1}, " +
                    $"the last of the {items} items Android gave the list when it was judged, so that item has passed through the view " +
                    "(observation from the events)";
            }
        }
        if (at.Rows is { } rows && !_placesUntrusted)
        {
            if (_clearRows.Contains(rows - 1))
            {
                return $"an item at Android's row {rows - 1} was in view whole, neither cut by the container's edge nor under anything " +
                    $"drawn over it, the last of the {rows} rows Android gave the list when it was judged (observation from the tree)";
            }
            if (_passedRow > rows - 1)
            {
                return $"the first item in view was at Android's row {_passedRow}, past row {rows - 1}, the last of the {rows} rows " +
                    "Android gave the list when it was judged, so that row has passed through the view (observation from the tree)";
            }
        }
        if (at.Range is { } range && _farthest is { } far && far.Scroll >= range)
        {
            return $"Android's scroll event {far.Event} showed the list scrolled {far.Scroll} pixels down, the end of the {range}-pixel " +
                "scroll range Android gave it when it was judged (observation from the events)";
        }
        if (at.RangeX is { } across && _farthestX is { } farX && farX.Scroll >= across)
        {
            return $"Android's scroll event {farX.Event} showed the list scrolled {farX.Scroll} pixels along, the end of the " +
                $"{across}-pixel scroll range Android gave it when it was judged (observation from the events)";
        }
        if (!at.Measured && _growth.Count > at.Growth)
        {
            return $"the list grew again: {_growth[at.Growth]} (observation), which is taken to show that the end of what it had " +
                "loaded then was reached (inference)";
        }
        return null;
    }

    internal AndroidListFindings Findings(IReadOnlyList<AndroidListAnswer> answers, string? cameRound, string? notAsked,
        bool cameRoundByPositions = false) => new()
    {
        Kinds = _shapes.Count, SameKindSteps = _sameKindSteps, NewKindSteps = _newKindSteps, Growth = _growth.ToArray(),
        Answers = answers, CameRoundAt = cameRound, CameRoundByPositions = cameRound is not null && cameRoundByPositions,
        HasWords = _hasWords, NotAsked = notAsked
    };

    /// <summary>Records every item as seen, cut or whole, in the order first seen; only whole items' shapes are kinds.</summary>
    private void Add(IReadOnlyList<AndroidListItem> items)
    {
        var inView = new HashSet<(int Row, int Column)>();
        foreach (var item in items)
        {
            if (item.Place is { } place)
            {
                _lastRow = Math.Max(_lastRow, place.Row);
                if (!item.Cut && !item.Covered)
                {
                    _clearRows.Add(place.Row);
                }
                _placesUntrusted |= !inView.Add(place) ||
                    (!item.Cut && !_placeWords.TryAdd(place, item.Key) && _placeWords[place] != item.Key);
                _places.Add(place);
            }
            if (_keys.Add(item.Key))
            {
                _order.Add(item.Key);
            }
            if (!item.Cut)
            {
                _shapes.Add(item.Shape);
                if (item.Text.Length > 0)
                {
                    _whole.Add(item.Key);
                }
            }
            _hasWords |= item.Text.Length > 0;
        }
        if (items.Where(item => item.Place is not null).Select(item => item.Place!.Value.Row).DefaultIfEmpty(-1).Min() is var first &&
            first > _passedRow)
        {
            _passedRow = first;
        }
        _viewAll = items;
        _view = Whole(items);
    }

    private static IReadOnlyList<AndroidListItem> Whole(IReadOnlyList<AndroidListItem> items) => items.Where(item => !item.Cut).ToArray();

    /// <summary>
    /// The words of the first item when every whole item after the step was mapped already, some were not in view
    /// before it, and they come in the order they were first mapped, counting on from the last back to the first: the
    /// list came round. Items seen only cut by the edge may lie between them in that order. Null otherwise, as at the
    /// end of a list that bounces, where the same items are still in view.
    /// </summary>
    private string? CameRound(IReadOnlyList<AndroidListItem> items)
    {
        var before = _viewAll.Select(item => item.Key).ToHashSet();
        if (items.Count == 0 || items.All(item => before.Contains(item.Key)))
        {
            return null;
        }
        var places = items.Select(item => _order.IndexOf(item.Key)).ToArray();
        if (places.Any(place => place < 0))
        {
            return null;
        }
        // In order with at most one wrap from the last mapped back to the first, and not past where the run began.
        var wraps = places.Zip(places.Skip(1)).Count(pair => pair.Second <= pair.First);
        return wraps == 0 || (wraps == 1 && places[^1] < places[0]) ?
            (items[0].Text.Length > 0 ? items[0].Text : items[0].Shape) : null;
    }

    /// <summary>
    /// The words of the first item at a position not seen before, when every whole item after the step, all mapped
    /// already by their words, has a position from Android that can be trusted and at least one is at a position not seen
    /// before, whole or cut by the edge: the list brought its words again further along, as a list that loops does. Null otherwise,
    /// as where Android gives no positions, two items in view share one, or a position seen before now has other words,
    /// or at the end of a list that bounces, where every position was seen already.
    /// </summary>
    private string? CameRoundByPositions(IReadOnlyList<AndroidListItem> items)
    {
        if (_placesUntrusted || items.Count == 0 || items.Any(item => item.Place is null) ||
            items.Select(item => item.Place).Distinct().Count() != items.Count ||
            items.Any(item => _placeWords.TryGetValue(item.Place!.Value, out var words) && words != item.Key))
        {
            return null;
        }
        var further = items.FirstOrDefault(item => !_places.Contains(item.Place!.Value));
        return further is null ? null : further.Text.Length > 0 ? further.Text : further.Shape;
    }

    /// <summary>
    /// The last whole item in view before the step, when after it the item that came just before it is still in view,
    /// now followed by a new item, whole or cut by the edge, and the last item is gone: it gave way to more items. Or,
    /// where an item after the last whole one was in view, which the edge cut, as it cuts a loading indicator a step
    /// brings only part way into view, that cut item, when after the step the last whole item is still in view, now
    /// followed by a new item, and no item has all the cut item's words. The rest of a cut item coming into view is not
    /// giving way: its words then are all still there, with any the edge hid, so the cut item is judged by its words, not
    /// its shape, which the edge may also have cut, and one with no words is never judged gone. Cut is true for that
    /// second case.
    /// </summary>
    private (string Item, bool Cut)? GaveWay(IReadOnlyList<AndroidListItem> items)
    {
        var after = items.ToList();
        bool FollowedByNew(AndroidListItem before)
        {
            var place = after.FindIndex(item => item.Key == before.Key);
            return place >= 0 && place + 1 < after.Count && !_keys.Contains(after[place + 1].Key);
        }
        if (_view.Count >= 2 && FollowedByNew(_view[^2]) && items.All(item => item.Key != _view[^1].Key))
        {
            var last = _view[^1];
            return (last.Text.Length > 0 ? last.Text : last.Shape, false);
        }
        if (_view.Count >= 1 && _viewAll.ToList().FindIndex(item => item.Key == _view[^1].Key) is var at and >= 0 &&
            at + 1 < _viewAll.Count && FollowedByNew(_view[^1]))
        {
            var cut = _viewAll[at + 1];
            var words = cut.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return items.Any(item => words.All(item.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains)) ? null :
                (cut.Text, true);
        }
        return null;
    }

    private static string Gone((string Item, bool Cut) gone) =>
        gone.Cut ? $"the item at the end, cut by the container's edge, {Quoted(gone.Item)}," : $"the item at the end, {Quoted(gone.Item)},";

    private static string Quoted(string text) => $"\"{text}\"";

    /// <summary>
    /// The container's items: its children on screen, or, where it holds only a wrapper that covers it and has no words
    /// or actions of its own, as a scroll view holds its column, that wrapper's children, in order down the screen.
    /// </summary>
    internal static IReadOnlyList<AndroidListItem> Items(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget target)
    {
        if (AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is not { } container)
        {
            return [];
        }
        var children = nodes.Where(node => node.Parent is not null).GroupBy(node => node.Parent!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(node => node.Index).ToArray());
        AndroidTreeNode[] Shown(int index) => children.TryGetValue(index, out var list) ?
            list.Where(node => node.VisibleToUser && AndroidScrollContainers.Area(AndroidScrollContainers.Intersect(node.Bounds, container.Bounds)) > 0)
                .ToArray() : [];
        var level = Shown(container.Index);
        // Only a wrapper that covers the whole container, as a scroll view's column does, is looked through: one card
        // alone in view is an item.
        while (level is [var only] && Wrapper(only) && AndroidScrollContainers.Intersect(only.Bounds, container.Bounds) == container.Bounds &&
            Shown(only.Index) is { Length: > 0 } inside)
        {
            level = inside;
        }
        // Android gives a node only the part of its bounds in view, so an item the edge cuts touches it. The edge cuts
        // only where there is more content past it, which Android shows by offering to scroll that way; a container
        // that offers no scroll action at all may be cut at either edge.
        var ids = container.Actions.Select(action => action.Id).ToHashSet();
        var offersAny = ids.Overlaps([AndroidScrollContainers.ScrollForwardId, AndroidScrollContainers.ScrollBackwardId,
            AndroidScrollContainers.ScrollDownId, AndroidScrollContainers.ScrollUpId]);
        var more = !offersAny || ids.Overlaps([AndroidScrollContainers.ScrollForwardId, AndroidScrollContainers.ScrollDownId]);
        var less = !offersAny || ids.Overlaps([AndroidScrollContainers.ScrollBackwardId, AndroidScrollContainers.ScrollUpId]);
        bool Cut(AndroidTreeNode node) => (less && node.Bounds.Top <= container.Bounds.Top) || (more && node.Bounds.Bottom >= container.Bounds.Bottom);
        var over = AndroidScreenStitch.DrawnOver(nodes, target);
        bool Covered(AndroidTreeNode node) => over.Any(bounds => AndroidScrollContainers.Area(AndroidScrollContainers.Intersect(bounds, node.Bounds)) > 0);
        return level.OrderBy(node => node.Bounds.Top).ThenBy(node => node.Bounds.Left)
            .Select(node => new AndroidListItem(Shape(node), string.Join(" ", Words(node)), node.Bounds, Cut(node),
                node.Parent == container.Index && node.CollectionItemInfo is { } place ? (place.RowIndex, place.ColumnIndex) : null,
                Covered(node)))
            .ToArray();

        string Shape(AndroidTreeNode node) =>
            $"{Short(node.ClassName)}#{node.ViewId}({string.Join(",", Shown(node.Index).Select(Shape))})";

        IEnumerable<string> Words(AndroidTreeNode node) =>
            new[] { node.Text, node.ContentDescription }.OfType<string>().Where(text => text.Trim().Length > 0)
                .Select(text => text.Trim()).Concat(Shown(node.Index).SelectMany(Words));
    }

    private static bool Wrapper(AndroidTreeNode node) =>
        string.IsNullOrWhiteSpace(node.Text) && string.IsNullOrWhiteSpace(node.ContentDescription) && !node.Clickable &&
        !node.LongClickable && !node.Focusable && !node.ScreenReaderFocusable;

    private static string Short(string? name) => name is { Length: > 0 } ? name[(name.LastIndexOf('.') + 1)..] : "";

    /// <summary>
    /// The sheet the model is shown: the segment pictures, each scaled to <paramref name="tile"/> pixels wide, in order
    /// left to right and then top to bottom with grey gaps, laid out near square, and scaled down as a whole when its
    /// longer side would pass <paramref name="longest"/>. Every picture so far is in it, however many there are.
    /// </summary>
    internal static AndroidListQuestion Sheet(IReadOnlyList<AndroidLivePreviewFrame> views, int tile = 160, int longest = 1280)
    {
        const int gap = 8;
        var height = views.Max(view => Math.Max(1, view.Height * tile / Math.Max(1, view.Width)));
        var columns = Math.Clamp((int)Math.Ceiling(Math.Sqrt(views.Count * (double)height / tile)), 1, views.Count);
        var rows = (views.Count + columns - 1) / columns;
        var (fullWidth, fullHeight) = (columns * tile + (columns + 1) * gap, rows * height + (rows + 1) * gap);
        var scale = Math.Min(1d, longest / (double)Math.Max(fullWidth, fullHeight));
        var (width, sheetHeight) = (Math.Max(1, (int)(fullWidth * scale)), Math.Max(1, (int)(fullHeight * scale)));
        var rgb = new byte[width * sheetHeight * 3];
        Array.Fill(rgb, (byte)128);
        for (var at = 0; at < views.Count; at++)
        {
            var view = views[at];
            var source = view.Rgb.Span;
            var (left, top) = (gap + at % columns * (tile + gap), gap + at / columns * (height + gap));
            var shownHeight = Math.Max(1, view.Height * tile / Math.Max(1, view.Width));
            var (x0, y0) = ((int)(left * scale), (int)(top * scale));
            var (x1, y1) = ((int)((left + tile) * scale), (int)((top + shownHeight) * scale));
            for (var y = y0; y < Math.Min(y1, sheetHeight); y++)
            {
                var sy = Math.Min(view.Height - 1, (int)((y - y0) / (double)Math.Max(1, y1 - y0) * view.Height));
                for (var x = x0; x < Math.Min(x1, width); x++)
                {
                    var sx = Math.Min(view.Width - 1, (int)((x - x0) / (double)Math.Max(1, x1 - x0) * view.Width));
                    var from = (sy * view.Width + sx) * 3;
                    var to = (y * width + x) * 3;
                    rgb[to] = source[from];
                    rgb[to + 1] = source[from + 1];
                    rgb[to + 2] = source[from + 2];
                }
            }
        }
        return new(new AndroidLivePreviewFrame(views[^1].Sequence, width, sheetHeight, rgb), views.Count, columns);
    }

    /// <summary>A picture scaled to <paramref name="width"/> pixels wide, kept for the sheet so a long map holds little.</summary>
    internal static AndroidLivePreviewFrame Thumbnail(AndroidLivePreviewFrame picture, int width = 160)
    {
        if (picture.Width <= width)
        {
            return picture;
        }
        var height = Math.Max(1, picture.Height * width / picture.Width);
        var source = picture.Rgb.Span;
        var rgb = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
        {
            var sy = Math.Min(picture.Height - 1, y * picture.Height / height);
            for (var x = 0; x < width; x++)
            {
                var sx = Math.Min(picture.Width - 1, x * picture.Width / width);
                var from = (sy * picture.Width + sx) * 3;
                var to = (y * width + x) * 3;
                rgb[to] = source[from];
                rgb[to + 1] = source[from + 1];
                rgb[to + 2] = source[from + 2];
            }
        }
        return new(picture.Sequence, width, height, rgb);
    }
}
