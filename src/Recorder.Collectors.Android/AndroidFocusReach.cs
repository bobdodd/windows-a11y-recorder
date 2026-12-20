using System.Globalization;
using System.Text;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The success criteria the focus checks report against, named in one place so a change of mapping is one edit (plan:
/// focus behind an open overlay, and content the swipes never reached).
/// </summary>
public static class AndroidFocusCriteria
{
    public const string FocusOrder = "WCAG 2.4.3 Focus Order";
    public const string FocusNotObscured = "WCAG 2.4.11 Focus Not Obscured (Minimum)";
    public const string MeaningfulSequence = "WCAG 1.3.2 Meaningful Sequence";
    public const string InfoAndRelationships = "WCAG 1.3.1 Info and Relationships";
}

/// <summary>
/// Content the tree says is drawn over a stop: the node that covers most of it, and how much of the stop's box the
/// later-drawn content covers together, as a percentage (measurement from the tree).
/// </summary>
public sealed record AndroidFocusCover(string Label, AndroidNodeBounds Box, int Percent);

/// <summary>
/// Visible text on the screen as a complete swipe pass began that the pass never reached (check B): its number on the
/// question's picture, its words, where it was, and whether Android reported it as not important for accessibility,
/// which hides it from accessibility services.
/// </summary>
public sealed record AndroidUnreachedText(int Item, string Words, AndroidNodeBounds Box, bool NotImportant);

/// <summary>
/// The outcome of check B for one swipe pass: why it was not checked, or how many texts should have been reached and
/// those that were not, with how a stop counted as reaching text.
/// </summary>
public sealed record AndroidFocusReachResult(string? NotChecked, int Checked, IReadOnlyList<AndroidUnreachedText> Unreached, string How)
{
    /// <summary>The texts not reached that Android reported as important for accessibility.</summary>
    public IEnumerable<AndroidUnreachedText> Skipped => Unreached.Where(text => !text.NotImportant);

    /// <summary>The texts not reached that Android reported as not important for accessibility.</summary>
    public IEnumerable<AndroidUnreachedText> HiddenFromServices => Unreached.Where(text => text.NotImportant);
}

/// <summary>
/// Measurements for the focus checks (plan: focus behind an open overlay, and content the swipes never reached). Check A
/// asks whether a stop lies under content drawn after it, or outside an open panel; check B lists the visible text a
/// complete swipe pass never reached. Nothing here names an app or a toolkit; class names are not used.
/// </summary>
public static class AndroidFocusReach
{
    /// <summary>The share of a stop's box later-drawn content must cover for the model to be asked whether it is hidden.</summary>
    public const int CoverPercent = 50;

    /// <summary>
    /// The content drawn over <paramref name="stop"/> in <paramref name="tree"/>, its window's nodes, or null when less
    /// than <see cref="CoverPercent"/> percent of its box is covered. A node is drawn over the stop when it is neither
    /// the stop's ancestor nor under it, and, where their branches part, its branch comes later in Android's drawing order
    /// (by the order Android reports when the two differ, and otherwise by their order in the tree, the order Android
    /// draws children in by default). Only nodes with something to show count: text or a description, or a node that
    /// responds to a tap or a long press. Empty containers, even with no children, are often see-through hosts that span
    /// the whole window, so they do not count; a picture with no description drawn over a stop is left to the model.
    /// </summary>
    public static AndroidFocusCover? Cover(AndroidTreeNode stop, IReadOnlyList<AndroidTreeNode> tree)
    {
        ArgumentNullException.ThrowIfNull(stop);
        ArgumentNullException.ThrowIfNull(tree);
        if (Area(stop.Bounds) == 0)
        {
            return null;
        }
        var byIndex = new Dictionary<int, AndroidTreeNode>();
        foreach (var node in tree)
        {
            byIndex.TryAdd(node.Index, node);
        }
        if (!byIndex.ContainsKey(stop.Index))
        {
            return null;
        }
        var chain = Chain(stop, byIndex);
        var above = chain.Select(node => node.Index).ToHashSet();
        var pieces = new List<(AndroidTreeNode Node, AndroidNodeBounds Part)>();
        foreach (var node in tree)
        {
            if (node.Index == stop.Index || above.Contains(node.Index) || !node.VisibleToUser || !Shows(node) ||
                AndroidInteractionInventory.Intersection(node.Bounds, stop.Bounds) is not { } part || Area(part) == 0)
            {
                continue;
            }
            var path = Chain(node, byIndex);
            if (path.Any(up => up.Index == stop.Index))
            {
                continue;
            }
            var meet = path.FindIndex(up => above.Contains(up.Index));
            if (meet <= 0)
            {
                continue;
            }
            var mine = chain[chain.FindIndex(up => up.Index == path[meet].Index) - 1];
            var theirs = path[meet - 1];
            var later = mine.DrawingOrder != theirs.DrawingOrder ? theirs.DrawingOrder > mine.DrawingOrder : theirs.Index > mine.Index;
            if (later)
            {
                pieces.Add((node, part));
            }
        }
        if (pieces.Count == 0)
        {
            return null;
        }
        var percent = (int)Math.Floor(100.0 * UnionArea(pieces.Select(piece => piece.Part).ToArray()) / Area(stop.Bounds));
        if (percent < CoverPercent)
        {
            return null;
        }
        var most = pieces.OrderByDescending(piece => Area(piece.Part)).ThenBy(piece => piece.Node.Index).First().Node;
        return new(AndroidTalkBackExploration.ItemLabel(most), most.Bounds, percent);
    }

    /// <summary>
    /// True when a stop at <paramref name="box"/> lies outside the open panel at <paramref name="panel"/>: its centre is
    /// outside the panel and it does not hold the whole panel, as the window's own containers do (measurement from the
    /// tree), the rule the review list of stops behind a panel uses.
    /// </summary>
    public static bool OutsidePanel(AndroidNodeBounds box, AndroidNodeBounds? panel) =>
        panel is { } open && !AndroidInWindow.Inside(box, open) && !AndroidInteractionInventory.Contains(box, open);

    /// <summary>A node's own words as TalkBack would speak them: its description, or else its text; null with neither.</summary>
    public static string? Words(AndroidAccessibilityNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return !string.IsNullOrWhiteSpace(node.ContentDescription) ? node.ContentDescription.Trim() :
            !string.IsNullOrWhiteSpace(node.Text) ? node.Text.Trim() : null;
    }

    /// <summary>
    /// The nodes a stop on <paramref name="stop"/> reads: itself and, when it has no description of its own, the nodes
    /// under it with words that Android reports as important, down to any node a person can focus or tap, which is a stop
    /// of its own. TalkBack speaks those nodes' words when it focuses a node with no description of its own.
    /// </summary>
    public static IReadOnlyList<AndroidTreeNode> Reads(AndroidTreeNode stop, IReadOnlyList<AndroidTreeNode> tree)
    {
        ArgumentNullException.ThrowIfNull(stop);
        ArgumentNullException.ThrowIfNull(tree);
        var result = new List<AndroidTreeNode> { stop };
        if (!string.IsNullOrWhiteSpace(stop.ContentDescription))
        {
            return result;
        }
        var children = tree.Where(node => node.Parent is not null).ToLookup(node => node.Parent!.Value);
        var queue = new Queue<AndroidTreeNode>(children[stop.Index]);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (node.Focusable || node.ScreenReaderFocusable || node.Clickable)
            {
                continue;
            }
            if (node.ImportantForAccessibility && Words(node) is not null)
            {
                result.Add(node);
            }
            foreach (var child in children[node.Index])
            {
                queue.Enqueue(child);
            }
        }
        return result;
    }

    /// <summary>
    /// The nodes a stop on <paramref name="stop"/> holds as its own: itself and the nodes under it, down to any node a person
    /// can focus or tap, which is a stop of its own, and the nodes under that one. A node with no stop of its own is reached
    /// with the stop that holds it, as an item's text, or an icon with no action, is when a row is focused as one item.
    /// Unlike <see cref="Reads"/>, these need no words: a stop reaches a control drawn as one of its parts even when the
    /// part has nothing to say.
    /// </summary>
    public static IReadOnlyList<AndroidTreeNode> Holds(AndroidTreeNode stop, IReadOnlyList<AndroidTreeNode> tree)
    {
        ArgumentNullException.ThrowIfNull(stop);
        ArgumentNullException.ThrowIfNull(tree);
        var result = new List<AndroidTreeNode> { stop };
        var children = tree.Where(node => node.Parent is not null).ToLookup(node => node.Parent!.Value);
        var seen = new HashSet<int> { stop.Index };
        var queue = new Queue<AndroidTreeNode>(children[stop.Index]);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (!seen.Add(node.Index) || node.Focusable || node.ScreenReaderFocusable || node.Clickable)
            {
                continue;
            }
            result.Add(node);
            foreach (var child in children[node.Index])
            {
                queue.Enqueue(child);
            }
        }
        return result;
    }

    /// <summary>
    /// The texts of <paramref name="candidates"/>, the visible nodes with words on the screen as a complete swipe pass
    /// began that the pass should have reached, that it did not: no stop read the node (see <see cref="Reads"/>), and no
    /// utterance TalkBack spoke during the pass holds its words. <paramref name="read"/> tells whether a stop read a node.
    /// Utterances only add reach, never take it away, so text TalkBack spoke for a stop that is not its ancestor, as a
    /// label it gives another control, counts as reached.
    /// </summary>
    public static IReadOnlyList<AndroidUnreachedText> Unreached(IReadOnlyList<AndroidTreeNode> candidates, Func<AndroidTreeNode, bool> read,
        IReadOnlyList<string> spoken)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(spoken);
        var heard = spoken.Select(Plain).Where(text => text.Length > 0).ToArray();
        var result = new List<AndroidUnreachedText>();
        foreach (var node in candidates)
        {
            if (Words(node) is not { } words || read(node))
            {
                continue;
            }
            var plain = Plain(words);
            var also = !string.IsNullOrWhiteSpace(node.Text) ? Plain(node.Text) : plain;
            if (heard.Any(text => text.Contains(plain, StringComparison.Ordinal) || text.Contains(also, StringComparison.Ordinal)))
            {
                continue;
            }
            result.Add(new(result.Count + 1, words, node.Bounds, !node.ImportantForAccessibility));
        }
        return result;
    }

    /// <summary>
    /// Whether <paramref name="node"/> is text the swipes should reach, on the screen as the pass began: shown, with words,
    /// at least half inside the app's window <paramref name="window"/>, not mostly under content drawn after it, and,
    /// with a panel open, inside it. <paramref name="moving"/> leaves out content that changes by itself.
    /// </summary>
    public static bool ShouldReach(AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> tree, AndroidNodeBounds window, AndroidNodeBounds? panel,
        Func<AndroidNodeBounds, bool> moving)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(moving);
        if (!node.VisibleToUser || Words(node) is null || Area(node.Bounds) == 0)
        {
            return false;
        }
        var onScreen = AndroidInteractionInventory.Intersection(node.Bounds, window) is { } seen ? Area(seen) : 0;
        if (onScreen * 2 < Area(node.Bounds) || moving(node.Bounds))
        {
            return false;
        }
        if (panel is { } open && !AndroidInWindow.Inside(node.Bounds, open))
        {
            return false;
        }
        return Cover(node, tree) is null;
    }

    /// <summary>
    /// Check B for one swipe pass: only a pass that ran to its end is checked (<paramref name="incomplete"/> null), and only
    /// when TalkBack's speech for the whole pass was kept or not collected at all. The texts that should be reached are
    /// those <see cref="ShouldReach"/> keeps in <paramref name="start"/>, the app window's nodes as the pass began; a text is
    /// reached when <paramref name="read"/> says a stop read its node, or when TalkBack spoke its words during the pass
    /// (<paramref name="spoken"/>, null when TalkBack's speech is not collected).
    /// </summary>
    public static AndroidFocusReachResult Check(string? incomplete, IReadOnlyList<AndroidTreeNode> start, AndroidNodeBounds window,
        AndroidNodeBounds? panel, Func<AndroidNodeBounds, bool> moving, Func<AndroidTreeNode, bool> read, IReadOnlyList<string>? spoken,
        bool speechCut)
    {
        ArgumentNullException.ThrowIfNull(start);
        const string byStops = "a stop reached a text when it was the text's node, or held it with no description of its own, so that " +
            "TalkBack reads it with the stop (measurement from the trees)";
        var how = spoken is null ? byStops + "; TalkBack's speech was not collected, so it was not used" :
            byStops + ", or when TalkBack spoke its words during the pass (observation from TalkBack's log)";
        if (incomplete is not null)
        {
            return new($"the pass did not run to its end: {incomplete}", 0, [], how);
        }
        if (speechCut)
        {
            return new("some of what TalkBack spoke during the pass was not kept, so the texts it reached are not all known", 0, [], how);
        }
        var candidates = start.Where(node => ShouldReach(node, start, window, panel, moving)).ToArray();
        return new(null, candidates.Length, Unreached(candidates, read, spoken ?? []), how);
    }

    /// <summary>Text with case and spacing set aside, for matching a node's words in what TalkBack spoke.</summary>
    internal static string Plain(string text)
    {
        var builder = new StringBuilder(text.Length);
        var space = false;
        foreach (var character in text.Normalize(NormalizationForm.FormKC))
        {
            if (char.IsWhiteSpace(character))
            {
                space = builder.Length > 0;
                continue;
            }
            if (space)
            {
                builder.Append(' ');
                space = false;
            }
            builder.Append(char.ToLower(character, CultureInfo.InvariantCulture));
        }
        return builder.ToString();
    }

    private static bool Shows(AndroidTreeNode node) =>
        !string.IsNullOrWhiteSpace(node.Text) || !string.IsNullOrWhiteSpace(node.ContentDescription) || node.Clickable || node.LongClickable;

    private static List<AndroidTreeNode> Chain(AndroidTreeNode node, IReadOnlyDictionary<int, AndroidTreeNode> byIndex)
    {
        var chain = new List<AndroidTreeNode> { node };
        var seen = new HashSet<int> { node.Index };
        for (var at = node.Parent; at is { } index && byIndex.TryGetValue(index, out var up) && seen.Add(index); at = up.Parent)
        {
            chain.Add(up);
        }
        return chain;
    }

    private static long Area(AndroidNodeBounds box) => (long)Math.Max(0, box.Right - box.Left) * Math.Max(0, box.Bottom - box.Top);

    /// <summary>The area the boxes cover together, each place counted once.</summary>
    internal static long UnionArea(IReadOnlyList<AndroidNodeBounds> boxes)
    {
        var xs = boxes.SelectMany(box => new[] { box.Left, box.Right }).Distinct().Order().ToArray();
        long total = 0;
        for (var i = 0; i + 1 < xs.Length; i++)
        {
            var (left, right) = (xs[i], xs[i + 1]);
            var spans = boxes.Where(box => box.Left <= left && box.Right >= right).Select(box => (box.Top, box.Bottom)).OrderBy(span => span.Top).ToArray();
            long covered = 0;
            int? top = null, bottom = null;
            foreach (var (from, to) in spans)
            {
                if (top is null || from > bottom)
                {
                    covered += top is null ? 0 : bottom!.Value - top.Value;
                    (top, bottom) = (from, to);
                }
                else if (to > bottom)
                {
                    bottom = to;
                }
            }
            covered += top is null ? 0 : bottom!.Value - top.Value;
            total += covered * (right - left);
        }
        return total;
    }
}
