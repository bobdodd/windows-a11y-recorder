using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>What a place of the app stands for.</summary>
public enum AndroidPlaceKind
{
    /// <summary>A screen of the app. Its tab panels, sheet positions, scroll positions and field states are its states.</summary>
    Screen,

    /// <summary>
    /// Something that opened over a screen and belongs to it: an in-window panel or menu, a sheet, a dialog or a modal panel.
    /// </summary>
    Overlay,

    /// <summary>Another app in front.</summary>
    OtherApp
}

/// <summary>
/// One fact about a place's state, read from the tree: its type (keyboard, text, tab or loading), its value, and the
/// evidence it was read from, in words.
/// </summary>
public sealed record AndroidStateFact(string Type, string Value, string Evidence);

/// <summary>
/// What the tree channel reads from one tree to place it: the window parts the gate compares, the state facts, and the
/// visible shape and words the score compares, each with the parts left out that are state rather than identity. A
/// tab panel, an editable field's words, the area the keyboard covers and the nodes drawn on a surface are left out, and
/// so are the words of a list's items, which are content. A part Android reports as not visible is kept apart, as hidden:
/// it never adds to a score, but a part visible in one tree and hidden in the other is a state difference, such as a sheet
/// pulled up over a map, not a difference of place.
/// </summary>
public sealed record AndroidPlaceEvidence
{
    private static readonly Regex Word = new(@"[\p{L}\p{Mn}]{2,}", RegexOptions.CultureInvariant);

    /// <summary>The action Android offers to dismiss a panel (AccessibilityNodeInfo.ACTION_DISMISS).</summary>
    private const int DismissAction = 0x00100000;

    public required long? Tree { get; init; }
    public required string? Package { get; init; }
    public required AndroidScreenKind WindowKind { get; init; }
    public required string WindowType { get; init; }
    public required string? WindowTitle { get; init; }
    public required int? WindowId { get; init; }
    public required bool Partial { get; init; }
    public required bool Keyboard { get; init; }

    /// <summary>Whether the tree was still for the settle wait, with no keyboard and nothing missing (see <see cref="AndroidSettle"/>).</summary>
    public bool Settled { get; init; }

    public required IReadOnlyList<AndroidStateFact> Facts { get; init; }

    /// <summary>
    /// The tab rows found, each as the sorted labels of its tabs, with the label of the chosen tab and whether Android
    /// reports that tab visible to the user. The label alone names the tab: a row scrolled off the screen, as by content
    /// that slides over it, still has the same tab chosen.
    /// </summary>
    public required IReadOnlyList<(string Row, string Chosen, bool Shown)> Tabs { get; init; }

    /// <summary>
    /// Whether a part of the window is a modal panel: a node Android reports as dismissable, smaller than the window, beside
    /// a wordless node that covers the window and takes a tap, as a panel's dimmed backdrop does.
    /// </summary>
    public required bool Modal { get; init; }

    public required IReadOnlySet<string> Visible { get; init; }
    public required IReadOnlySet<string> Hidden { get; init; }
    public required IReadOnlySet<string> Words { get; init; }
    public required IReadOnlySet<string> HiddenWords { get; init; }

    /// <summary>The visible parts Android reports as important for accessibility, without the importance mark.</summary>
    public required IReadOnlySet<string> Important { get; init; }

    /// <summary>The visible parts Android reports as not important for accessibility, without the importance mark.</summary>
    public required IReadOnlySet<string> NotImportant { get; init; }

    /// <summary>The fact of a type, or null.</summary>
    public string? Fact(string type) => Facts.FirstOrDefault(fact => fact.Type == type)?.Value;

    /// <summary>The facts as one line, for markers and comparison.</summary>
    public string FactLine => string.Join("; ", Facts.Select(fact => $"{fact.Type} {fact.Value}"));

    /// <summary>The evidence for another app in front: only its package counts.</summary>
    public static AndroidPlaceEvidence Outside(long? tree, string? package, int? window) => new()
    {
        Tree = tree, Package = package, WindowKind = AndroidScreenKind.OutsideApp, WindowType = "", WindowTitle = null,
        WindowId = window, Partial = false, Keyboard = false, Facts = [], Tabs = [], Modal = false,
        Visible = new HashSet<string>(), Hidden = new HashSet<string>(), Words = new HashSet<string>(),
        HiddenWords = new HashSet<string>(), Important = new HashSet<string>(), NotImportant = new HashSet<string>()
    };

    /// <summary>Reads the evidence from the app window in front, with the other windows of the same tree.</summary>
    public static AndroidPlaceEvidence Of(long? tree, AndroidLiveWindowSnapshot front, string package,
        IReadOnlyList<AndroidLiveWindowSnapshot> windows, bool settled)
    {
        var signature = AndroidScreenSignature.Of(front, package, windows);
        var nodes = (front.Items?.Nodes ?? []).GroupBy(node => node.Index).Select(group => group.First()).ToArray();
        var byIndex = nodes.ToDictionary(node => node.Index);
        var children = nodes.Where(node => node.Parent is { } up && byIndex.ContainsKey(up))
            .GroupBy(node => node.Parent!.Value).ToDictionary(group => group.Key, group => group.OrderBy(node => node.Index).ToArray());
        IEnumerable<AndroidTreeNode> Above(AndroidTreeNode node)
        {
            var seen = new HashSet<int> { node.Index };
            for (int? at = node.Parent; at is { } here && seen.Add(here) && byIndex.TryGetValue(here, out var up); at = up.Parent)
            {
                yield return up;
            }
        }
        AndroidTreeNode[] Below(int index) => children.TryGetValue(index, out var below) ? below : [];

        var keyboards = windows.Where(entry => entry.Window.Type == AndroidKeyboard.WindowType).Select(entry => entry.Window.Bounds).ToArray();
        var facts = new List<AndroidStateFact>();
        if (keyboards.Length > 0)
        {
            facts.Add(new("keyboard", "shown", "Android lists an input method window (observation from the tree)."));
        }
        bool Drawn(AndroidTreeNode node) => Above(node).Any(AndroidScreenSignature.Surface);
        bool Covered(AndroidTreeNode node)
        {
            var (x, y) = ((node.Bounds.Left + node.Bounds.Right) / 2, (node.Bounds.Top + node.Bounds.Bottom) / 2);
            return keyboards.Any(area => x >= area.Left && x < area.Right && y >= area.Top && y < area.Bottom);
        }

        // Tab rows and the panels they show.
        var tabs = new List<(string Row, string Chosen, bool Shown)>();
        var panels = new HashSet<int>();
        foreach (var row in nodes)
        {
            if (TabRow(row, Below(row.Index), Below) is not { } found)
            {
                continue;
            }
            tabs.Add(found);
            if (PanelOf(row, Above(row), Below) is { } panel)
            {
                panels.Add(panel.Index);
            }
        }
        if (tabs.Count > 0)
        {
            facts.Add(new("tab", string.Join(" / ", tabs.Select(tab => tab.Chosen + (tab.Shown ? "" : " (row not visible)"))),
                "A row of items of one class, each taking a tap or a check, with one alone checked or selected (observation from the tree)."));
        }
        var editable = nodes.Where(node => node.Editable && node.VisibleToUser).ToArray();
        if (editable.Length > 0)
        {
            var value = editable.Any(node => node.Focused) ? "focused" :
                editable.Any(node => !string.IsNullOrWhiteSpace(node.Text) && !node.ShowingHint) ? "filled" : "empty";
            facts.Add(new("text", value, $"{editable.Length} editable field(s) Android reports as visible (observation from the tree)."));
        }
        if (nodes.Any(node => node.VisibleToUser && Role(node) == "ProgressBar"))
        {
            facts.Add(new("loading", "yes", "A progress bar Android reports as visible (observation from the tree)."));
        }
        var modal = HasModalPanel(nodes, Below, byIndex);

        bool InPanel(AndroidTreeNode node) => panels.Contains(node.Index) || Above(node).Any(up => panels.Contains(up.Index));
        bool InList(AndroidTreeNode node) => Above(node).Any(IsList);
        var shown = new HashSet<int>();
        foreach (var node in nodes.Where(node => node.VisibleToUser && !Drawn(node) && !Covered(node) && !InPanel(node)))
        {
            shown.Add(node.Index);
            shown.UnionWith(Above(node).Select(up => up.Index));
        }
        var paths = new Dictionary<(int, bool), string>();
        string PathOf(AndroidTreeNode node, bool marked)
        {
            if (paths.TryGetValue((node.Index, marked), out var known))
            {
                return known;
            }
            paths[(node.Index, marked)] = Part(node, marked);
            var up = node.Parent is { } parent && byIndex.TryGetValue(parent, out var above) ? above : null;
            var path = (up is null ? "" : PathOf(up, marked) + "/") + Part(node, marked);
            paths[(node.Index, marked)] = path;
            return path;
        }
        var (visible, hidden, words, hiddenWords, important, notImportant) =
            (new HashSet<string>(), new HashSet<string>(), new HashSet<string>(), new HashSet<string>(), new HashSet<string>(), new HashSet<string>());
        foreach (var node in nodes)
        {
            var said = !InList(node) && !node.Editable;
            if (!shown.Contains(node.Index))
            {
                if (!Drawn(node) && !InPanel(node))
                {
                    hidden.Add(PathOf(node, true));
                    if (said)
                    {
                        AddWords(hiddenWords, node);
                    }
                }
                continue;
            }
            visible.Add(PathOf(node, true));
            if (node.VisibleToUser)
            {
                (node.ImportantForAccessibility ? important : notImportant).Add(PathOf(node, false));
            }
            if (said)
            {
                AddWords(words, node);
            }
        }
        hidden.ExceptWith(visible);
        hiddenWords.ExceptWith(words);
        return new()
        {
            Tree = tree, Package = package, WindowKind = signature.Kind, WindowType = signature.WindowType,
            WindowTitle = signature.WindowTitle, WindowId = front.Window.Id, Partial = signature.Partial, Keyboard = keyboards.Length > 0,
            Settled = settled, Facts = facts, Tabs = tabs, Modal = modal, Visible = visible, Hidden = hidden, Words = words,
            HiddenWords = hiddenWords, Important = important, NotImportant = notImportant
        };
    }

    /// <summary>
    /// The tab row a node holds, if it is one: two or more children of one class, each taking a tap or a check or marked as
    /// chosen, each with words of its own or below it, and one alone chosen. A child is chosen by the first of Android's
    /// marks that singles one out: checked, then selected as a collection item, then selected, as apps mark every tab
    /// selected while checking one, or mark only one selected.
    /// </summary>
    internal static (string Row, string Chosen, bool Shown)? TabRow(AndroidTreeNode row, IReadOnlyList<AndroidTreeNode> items,
        Func<int, AndroidTreeNode[]> below)
    {
        if (items.Count < 2 || items.Select(Role).Distinct().Count() != 1 ||
            !items.All(item => item.Clickable || item.Checkable || Checked(item) || ItemSelected(item) || item.Selected))
        {
            return null;
        }
        AndroidTreeNode[] chosen = [];
        foreach (var mark in new Func<AndroidTreeNode, bool>[] { Checked, ItemSelected, item => item.Selected })
        {
            chosen = items.Where(mark).ToArray();
            if (chosen.Length == 1)
            {
                break;
            }
        }
        if (chosen.Length != 1)
        {
            return null;
        }
        var labels = items.Select(item => LabelOf(item, below)).ToArray();
        if (labels.Any(label => label.Length == 0))
        {
            return null;
        }
        return (string.Join(" | ", labels.Order(StringComparer.Ordinal)), LabelOf(chosen[0], below), chosen[0].VisibleToUser);
    }

    /// <summary>
    /// The panel a tab row shows: going up from the row, the first view beside the branch holding the row that does not
    /// overlap it and is more than twice the row's size, the biggest if several are. Null when none is found.
    /// </summary>
    internal static AndroidTreeNode? PanelOf(AndroidTreeNode row, IEnumerable<AndroidTreeNode> above, Func<int, AndroidTreeNode[]> below)
    {
        var branch = row;
        foreach (var up in above)
        {
            var beside = below(up.Index).Where(node => node.Index != branch.Index && !Overlap(node.Bounds, branch.Bounds) &&
                Area(node.Bounds) > 2 * Area(row.Bounds)).ToArray();
            if (beside.Length > 0)
            {
                return beside.MaxBy(node => Area(node.Bounds));
            }
            branch = up;
        }
        return null;
    }

    private static bool HasModalPanel(IReadOnlyList<AndroidTreeNode> nodes, Func<int, AndroidTreeNode[]> below, IReadOnlyDictionary<int, AndroidTreeNode> byIndex)
    {
        if (nodes.FirstOrDefault(node => node.Parent is null || !byIndex.ContainsKey(node.Parent.Value)) is not { } root)
        {
            return false;
        }
        var window = Area(root.Bounds);
        return nodes.Any(node => node.VisibleToUser && (node.Dismissable || node.Actions.Any(action => action.Id == DismissAction)) &&
            Area(node.Bounds) < window && node.Parent is { } parent && below(parent).Any(other => other.Index != node.Index &&
                other.VisibleToUser && other.Clickable && Says(other) is null && Area(other.Bounds) >= window * 9 / 10));
    }

    private static string LabelOf(AndroidTreeNode node, Func<int, AndroidTreeNode[]> below)
    {
        var seen = new HashSet<int>();
        string Of(AndroidTreeNode at)
        {
            if (!seen.Add(at.Index))
            {
                return "";
            }
            if (Says(at) is { } words)
            {
                return words;
            }
            return below(at.Index).Select(Of).FirstOrDefault(label => label.Length > 0) ?? "";
        }
        return Of(node);
    }

    private static string? Says(AndroidTreeNode node) =>
        !string.IsNullOrWhiteSpace(node.Text) ? node.Text.Trim() :
        !string.IsNullOrWhiteSpace(node.ContentDescription) ? node.ContentDescription.Trim() : null;

    private static void AddWords(HashSet<string> words, AndroidTreeNode node)
    {
        foreach (var text in new[] { node.Text, node.ContentDescription })
        {
            if (!string.IsNullOrEmpty(text))
            {
                words.UnionWith(Word.Matches(text).Select(match => match.Value.ToLowerInvariant()));
            }
        }
    }

    private static bool Checked(AndroidTreeNode node) => node.Checked == "checked";

    private static bool ItemSelected(AndroidTreeNode node) => node.CollectionItemInfo?.Selected == true;

    private static bool IsList(AndroidTreeNode node) => node.Scrollable || node.CollectionInfo is not null;

    private static string Role(AndroidTreeNode node) => node.ClassName?.Split('.').LastOrDefault() is { Length: > 0 } name ? name : "item";

    // A node's part of a path: AndroidScreenSignature.Part, or the same without the not-important mark.
    private static string Part(AndroidTreeNode node, bool marked) =>
        marked ? AndroidScreenSignature.Part(node) : AndroidScreenSignature.Part(node with { ImportantForAccessibility = true });

    private static long Area(AndroidNodeBounds bounds) =>
        (long)Math.Max(0, bounds.Right - bounds.Left) * Math.Max(0, bounds.Bottom - bounds.Top);

    private static bool Overlap(AndroidNodeBounds a, AndroidNodeBounds b) =>
        a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;
}

/// <summary>
/// The settle rule: a tree can become a reference only when it was still. It is settled when no keyboard window is in front,
/// nothing is missing from it, and every tree read within the settle wait after it shows the same content, with a tree, or
/// the present moment, at or past the end of the wait. An unsettled tree is still placed, but never becomes a reference.
/// </summary>
public static class AndroidSettle
{
    /// <summary>One tree as the rule sees it: when it was read, a hash of what it showed, and whether a keyboard was up or anything was missing.</summary>
    public readonly record struct Reading(long Time, string Content, bool Keyboard, bool Partial);

    /// <summary>
    /// Whether the tree at <paramref name="index"/> settled, from the trees read after it. Times are in ticks.
    /// <paramref name="now"/> is the present for a live call; without it, a tree with no tree read at or past the end of
    /// its wait did not settle.
    /// </summary>
    public static bool Settled(IReadOnlyList<Reading> readings, int index, TimeSpan wait, long? now = null)
    {
        var reading = readings[index];
        if (reading.Keyboard || reading.Partial)
        {
            return false;
        }
        var end = reading.Time + wait.Ticks;
        for (var next = index + 1; next < readings.Count; next++)
        {
            if (readings[next].Time >= end)
            {
                return true;
            }
            if (readings[next].Content != reading.Content)
            {
                return false;
            }
        }
        return now is { } present && present >= end;
    }

    /// <summary>
    /// A hash of what a window shows: each node Android reports as visible, by its part of the shape, its words and its
    /// bounds, so a moving or changing node makes another content.
    /// </summary>
    public static string ContentOf(IReadOnlyList<AndroidTreeNode> nodes)
    {
        var text = string.Join("|", nodes.Where(node => node.VisibleToUser).Select(node =>
            $"{AndroidScreenSignature.Part(node)} {node.Text} {node.ContentDescription} {node.Bounds.Left},{node.Bounds.Top},{node.Bounds.Right},{node.Bounds.Bottom}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();
    }
}

/// <summary>
/// The tree channel: compares the evidence of a tree with a reference of a place. The gate needs the same package, window
/// kind, window type and window title. The score is the mean of two weighted Dice overlaps, of the visible shape and of
/// the visible words outside lists, or the shape alone when neither has words; parts and words visible in one and hidden
/// in the other are left out of both, as a state difference. Each part and word is weighted by how few places hold it, so
/// what every place of the app shares, such as a map frame round a sheet, says little about which place it is. An exact
/// match scores 1, as any other score does: it is not a shortcut.
/// </summary>
public static class AndroidTreeChannel
{
    /// <summary>The weights of parts and words by how many places hold them: ln(1 + places / places holding it).</summary>
    public sealed class Weights
    {
        private readonly Dictionary<string, double> shape = new(StringComparer.Ordinal);
        private readonly Dictionary<string, double> words = new(StringComparer.Ordinal);
        private readonly double unknown;

        public static readonly Weights Even = new([]);

        public Weights(IReadOnlyList<AndroidPlace> places)
        {
            var held = places.Where(place => place.References.Count > 0).ToArray();
            unknown = Math.Log(1 + held.Length);
            foreach (var (field, weights) in new[] { (0, shape), (1, words) })
            {
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var place in held)
                {
                    var all = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var reference in place.References)
                    {
                        all.UnionWith(field == 0 ? reference.Evidence.Visible : reference.Evidence.Words);
                    }
                    foreach (var item in all)
                    {
                        counts[item] = counts.GetValueOrDefault(item) + 1;
                    }
                }
                foreach (var (item, count) in counts)
                {
                    weights[item] = Math.Log(1 + (double)held.Length / count);
                }
            }
        }

        internal double Shape(string part) => shape.Count == 0 && unknown == 0 ? 1 : shape.GetValueOrDefault(part, unknown);

        internal double Word(string word) => words.Count == 0 && unknown == 0 ? 1 : words.GetValueOrDefault(word, unknown);
    }

    /// <summary>Whether the window parts are the same.</summary>
    public static bool Gate(AndroidPlaceEvidence tree, AndroidPlaceEvidence reference) =>
        tree.Package == reference.Package && tree.WindowKind == reference.WindowKind &&
        tree.WindowType == reference.WindowType && tree.WindowTitle == reference.WindowTitle;

    /// <summary>The score of a tree against a reference, from 0 to 1, or 0 when the gate fails.</summary>
    public static double Score(AndroidPlaceEvidence tree, AndroidPlaceEvidence reference, Weights weights)
    {
        if (!Gate(tree, reference))
        {
            return 0;
        }
        var shapeExcused = new HashSet<string>(tree.Visible.Intersect(reference.Hidden).Concat(reference.Visible.Intersect(tree.Hidden)));
        var shape = Dice(tree.Visible.Except(shapeExcused).ToHashSet(), reference.Visible.Except(shapeExcused).ToHashSet(), weights.Shape);
        var wordsExcused = new HashSet<string>(tree.Words.Intersect(reference.HiddenWords).Concat(reference.Words.Intersect(tree.HiddenWords)));
        var (mine, theirs) = (tree.Words.Except(wordsExcused).ToHashSet(), reference.Words.Except(wordsExcused).ToHashSet());
        return mine.Count + theirs.Count == 0 ? shape : (shape + Dice(mine, theirs, weights.Word)) / 2;
    }

    /// <summary>
    /// The state facts that differ between a tree and a reference, as reasons: a tab when both have the same tab rows with
    /// another tab chosen, and a text field, keyboard or loading fact when its value differs or one has it and the other not.
    /// </summary>
    public static IReadOnlyList<string> Explain(AndroidPlaceEvidence tree, AndroidPlaceEvidence reference)
    {
        var reasons = new List<string>();
        if (tree.Tabs.Count > 0 && tree.Tabs.Select(tab => tab.Row).ToHashSet().SetEquals(reference.Tabs.Select(tab => tab.Row)) &&
            tree.Fact("tab") != reference.Fact("tab"))
        {
            reasons.Add("tab");
        }
        foreach (var type in new[] { "text", "keyboard", "loading" })
        {
            if (tree.Fact(type) != reference.Fact(type))
            {
                reasons.Add(type);
            }
        }
        if (tree.Visible.Overlaps(reference.Hidden) || reference.Visible.Overlaps(tree.Hidden))
        {
            reasons.Add("shown parts");
        }
        return reasons;
    }

    private static double Dice(IReadOnlySet<string> a, IReadOnlySet<string> b, Func<string, double> weight)
    {
        var both = a.Where(b.Contains).Sum(weight);
        var total = a.Sum(weight) + b.Sum(weight);
        return total == 0 ? 1 : 2 * both / total;
    }
}

/// <summary>
/// A reference of a place: the evidence of a settled tree, why it was taken, and its state facts, with the app's part of
/// the picture taken while it was shown, when the picture stayed still for the settle wait.
/// </summary>
public sealed record AndroidPlaceReference(AndroidPlaceEvidence Evidence, string Reason, long Time)
{
    public bool Settled => Evidence.Settled;

    public AndroidLivePreviewFrame? Picture { get; init; }
}

/// <summary>A place the resolver knows: a screen, an overlay over a screen, or another app, with its references.</summary>
public sealed class AndroidPlace
{
    private readonly List<AndroidPlaceReference> references = [];
    private readonly List<AndroidPlaceLoading> loadings = [];
    private AndroidPlaceKind kind;
    private int? over;
    private string kindReason = "";

    /// <summary>Makes the place an overlay over <paramref name="under"/>, for a picker the tap opened (stage 3a, change 9).</summary>
    internal void Overlay(int under, string reason)
    {
        kind = AndroidPlaceKind.Overlay;
        over = under;
        kindReason = reason;
    }

    public required int Number { get; init; }
    public required AndroidPlaceKind Kind { get => kind; init => kind = value; }

    /// <summary>For an overlay, the place it opened over.</summary>
    public int? Over { get => over; init => over = value; }

    /// <summary>For another app, its package.</summary>
    public string? Package { get; init; }

    /// <summary>Why it is this kind, in words.</summary>
    public required string KindReason { get => kindReason; init => kindReason = value; }

    /// <summary>The place's name, which a model gives; null until then.</summary>
    public string? Name { get; set; }

    /// <summary>What the model judged the place to be (step 2), or null until it is asked or when it gave no usable answer.</summary>
    public AndroidScreenUnderstanding? Understanding { get; set; }

    /// <summary>The app's part of the picture the place was first seen in, still or not, or null with none.</summary>
    public AndroidLivePreviewFrame? Picture { get; set; }

    public IReadOnlyList<AndroidPlaceReference> References => references;

    /// <summary>The loading states read on the place, each kept apart from its loaded references, in the order read.</summary>
    public IReadOnlyList<AndroidPlaceLoading> Loadings => loadings;

    internal void Loaded(AndroidPlaceLoading loading) => loadings.Add(loading);

    public string Label => Kind == AndroidPlaceKind.OtherApp ? $"Place {Number} (another app)" : $"Place {Number}";

    /// <summary>The label with the model's name, where it has one.</summary>
    public string Named => Name is null ? Label : $"{Label}, {Name}";

    internal void Add(AndroidPlaceReference reference)
    {
        // A place made from an unsettled tree holds it only until a settled one comes.
        if (reference.Settled && references.Count > 0 && references.All(held => !held.Settled))
        {
            references.Clear();
        }
        references.Add(reference);
    }

    internal void Replace(AndroidPlaceReference held, AndroidPlaceReference with) => references[references.IndexOf(held)] = with;
}

/// <summary>
/// The resolver's settings. The tree channel's own verdict is Known when a place's score is at least <see cref="Accept"/>
/// and ahead of the next by at least <see cref="Margin"/>, New when no place scores <see cref="Low"/>, and Undecided
/// between; the model is asked at every decision, and the tree's verdict decides only when the model gives no usable
/// answer. A tree is settled after <see cref="SettleWait"/> without change, and a picture is still when no picture taken
/// within the wait after it differs in more than <see cref="PictureShare"/> of its pixels by more than
/// <see cref="PictureTolerance"/> in any colour. The model is shown the reference pictures of the
/// <see cref="ModelPictures"/> places the tree channel ranks highest; every place is described to it in words. An
/// in-window overlay is a new place whose tree holds at least <see cref="BehindShare"/> of the screen before it, marked
/// not important, as an app marks the screen behind an open panel.
/// </summary>
public sealed record AndroidPlacementSettings
{
    public double Accept { get; init; } = 0.8;
    public double Margin { get; init; } = 0.1;
    public double Low { get; init; } = 0.5;
    public double BehindShare { get; init; } = 0.6;
    public TimeSpan SettleWait { get; init; } = TimeSpan.FromSeconds(1.5);
    public double PictureShare { get; init; } = 0.002;
    public int PictureTolerance { get; init; } = 24;
    public int ModelPictures { get; init; } = 4;

    /// <summary>
    /// The most times the host asks the model about one decision when it answers unclear, or null for no cap: asking again
    /// then stops only when it makes no progress.
    /// </summary>
    public int? AskAgainCap { get; init; }

    /// <summary>
    /// The longest the host waits for a place to finish loading, or null for no cap, the default: the wait then ends only
    /// when the place has loaded or the tester stops the run. A transition needs no cap: it ends when the view is still.
    /// </summary>
    public TimeSpan? LoadingWaitCap { get; init; }

    /// <summary>How often the live explorer reads the tree and picture through the settle wait.</summary>
    public TimeSpan ReadEvery { get; init; } = TimeSpan.FromMilliseconds(250);
}

/// <summary>How the resolver placed a tree.</summary>
public enum AndroidPlacementVerdict
{
    /// <summary>A known place explains the tree, by a clear score and margin.</summary>
    Known,

    /// <summary>No known place explains the tree: it is a new place.</summary>
    New,

    /// <summary>The tree channel cannot decide alone, or the model found it unclear.</summary>
    Undecided,

    /// <summary>Another app is in front.</summary>
    OtherApp
}

/// <summary>
/// A decision about where the phone is, from the model's answer and the tree channel's placement: the verdict, the known
/// place or, for a new place, its kind and the place it opened over; which channel decided; whether the tree channel's
/// own verdict agreed; and the reason in words.
/// </summary>
/// <summary>
/// What the trees before and after a tap in the same window as <paramref name="Place"/> show, with why in words: another tab
/// of it selected when <paramref name="Tab"/> is true, else a panel opened over it.
/// </summary>
public readonly record struct AndroidPlacementTrees(AndroidPlace Place, bool Tab, string Why);

public sealed record AndroidPlacementDecision(AndroidPlacementVerdict Verdict, AndroidPlace? Place, AndroidPlaceKind? NewKind, int? Over,
    string By, string Agreement, string Reason)
{
    /// <summary>
    /// What the place is waiting on, a state of the place decided: <c>loading</c> while a loading indicator shows, which
    /// is a state the place keeps and tests, or <c>transition</c> while the view still moves into place, which is only
    /// waited out; null for neither. The model says it from the picture; with no model answer, a progress bar the tree
    /// reports visible says loading.
    /// </summary>
    public string? Waiting { get; init; }

    /// <summary>The loading indicator or the moving view in words, and its area in thousandths of the picture, where given.</summary>
    public string Indicator { get; init; } = "";
    public IReadOnlyList<int>? IndicatorBox { get; init; }

    /// <summary>
    /// Who gave a new place its kind, screen or overlay: <c>android</c> when Android's window and activity manager said
    /// (<see cref="AndroidPlacementResolver.WithWindow"/>), <c>model</c> when the model's kind stands; null otherwise.
    /// </summary>
    public string? KindBy { get; init; }
}

/// <summary>
/// What Android says of the app window in front: the class it named for the window when it showed it, in the window state
/// event that opened the window, and the class of the activity its activity manager lists as resumed in front, or null
/// when that could not be read. An activity's window is named by the activity's own class; a window the activity shows
/// over itself, as a dialog or popup is, by another class.
/// </summary>
public sealed record AndroidWindowOrigin(string WindowClass, string? Resumed)
{
    /// <summary>Whether the window is the resumed activity's own.</summary>
    public bool Activity => Resumed is not null && WindowClass == Resumed;
}

/// <summary>
/// A loading state of a place: the reading taken while the loading indicator showed, kept apart from the place's loaded
/// references, so it can be tested later. It holds the tree (by its snapshot) and the picture, the indicator as the model
/// gave it in words with its area in thousandths of the app's part of the picture, the progress bars the tree reported
/// visible, by node index, who saw it, when it was first and last read, and how the wait ended. The TalkBack and
/// accessibility events while it showed are the recording's own, from <see cref="From"/> to <see cref="To"/>.
/// </summary>
public sealed record AndroidPlaceLoading(AndroidPlaceEvidence Evidence, AndroidLivePreviewFrame? Picture, string Indicator,
    IReadOnlyList<int>? IndicatorBox, IReadOnlyList<int> ProgressBars, string By, long From, long To, string Ended)
{
    /// <summary>How long the indicator showed, from the first reading to the reading that ended the wait.</summary>
    public TimeSpan Lasted => TimeSpan.FromTicks(Math.Max(0, To - From));
}

/// <summary>One placement: the verdict, the place, the ranked scores, the margin, the state reasons and the reason in words.</summary>
public sealed record AndroidPlacement(AndroidPlacementVerdict Verdict, AndroidPlace? Place,
    IReadOnlyList<(AndroidPlace Place, double Score, IReadOnlyList<string> States)> Ranked, double Margin, string Reason)
{
    public double Top => Ranked.Count > 0 ? Ranked[0].Score : 0;
}

/// <summary>
/// Places trees among the places it knows. It scores every place against every one of its references, ranks the places by
/// their best reference, and chooses one only when the score and margin are clear; it makes a new place only when nothing
/// explains the evidence, and leaves the rest undecided for the picture and the model. Learning is separate from placing:
/// a placement takes effect only when <see cref="Learn"/> is called with the place chosen.
/// </summary>
public sealed class AndroidPlacementResolver(string appPackage, AndroidPlacementSettings settings)
{
    private readonly List<AndroidPlace> places = [];
    private AndroidPlace? lastScreen;

    public AndroidPlacementSettings Settings => settings;
    public IReadOnlyList<AndroidPlace> Places => places;

    /// <summary>The last screen placed, which a new overlay is taken to be over when nothing else says.</summary>
    internal AndroidPlace? LastScreen => lastScreen;

    /// <summary>Starts from the places of a saved state, for a run that continues from it.</summary>
    internal void Restore(IEnumerable<AndroidPlace> saved, AndroidPlace? last)
    {
        places.Clear();
        places.AddRange(saved);
        lastScreen = last;
    }

    /// <summary>Places a tree, without learning from it.</summary>
    public AndroidPlacement Place(AndroidPlaceEvidence tree)
    {
        if (tree.Package != appPackage)
        {
            var other = places.FirstOrDefault(place => place.Kind == AndroidPlaceKind.OtherApp && place.Package == tree.Package);
            return new(AndroidPlacementVerdict.OtherApp, other, [], 0, $"another app is in front ({(tree.Package is null ? "no package" : "its package")}).");
        }
        var weights = new AndroidTreeChannel.Weights(places);
        var ranked = places.Where(place => place.Kind != AndroidPlaceKind.OtherApp).Select(place =>
        {
            var best = place.References.Select(reference => (Score: AndroidTreeChannel.Score(tree, reference.Evidence, weights), reference))
                .OrderByDescending(pair => pair.Score).FirstOrDefault();
            var states = best.reference is null ? [] : AndroidTreeChannel.Explain(tree, best.reference.Evidence);
            return (Place: place, best.Score, States: states);
        }).OrderByDescending(entry => entry.Score).ThenBy(entry => entry.Place.Number).ToArray();
        var top = ranked.Length > 0 ? ranked[0].Score : 0;
        var margin = top - (ranked.Length > 1 ? ranked[1].Score : 0);
        string Scores() => string.Join(", ", ranked.Take(3).Select(entry => $"{entry.Place.Label} {entry.Score:0.000}"));
        if (ranked.Length > 0 && top >= settings.Accept && margin >= settings.Margin)
        {
            var states = ranked[0].States.Count > 0 ? $", differing in state ({string.Join(", ", ranked[0].States)})" : "";
            return new(AndroidPlacementVerdict.Known, ranked[0].Place, ranked, margin,
                $"the tree matches {ranked[0].Place.Label}{states}; scores {Scores()}; margin {margin:0.000} (measurement).");
        }
        if (ranked.Length == 0 || top < settings.Low)
        {
            return new(AndroidPlacementVerdict.New, null, ranked, margin, ranked.Length == 0 ? "no place is known yet." :
                $"no known place explains the tree; best scores {Scores()} (measurement).");
        }
        return new(AndroidPlacementVerdict.Undecided, null, ranked, margin,
            $"the tree channel cannot decide alone; scores {Scores()}; margin {margin:0.000} (measurement).");
    }

    /// <summary>
    /// The question for the model at a decision: every place known, numbered, with its understanding, and for the
    /// <see cref="AndroidPlacementSettings.ModelPictures"/> places the tree channel ranks highest, the picture of the
    /// reference in the tree's own state, else the one closest to the tree, else the picture the place was first seen in.
    /// Another app's places are left out, as the model answers another app in its own words.
    /// </summary>
    public AndroidPlacementQuestion Question(AndroidPlaceEvidence tree, AndroidPlacement placement, AndroidLivePreviewFrame picture,
        string brief, string windows, IReadOnlyList<string> titles)
    {
        var weights = new AndroidTreeChannel.Weights(places);
        var pictured = placement.Ranked.Where(entry => entry.Score > 0 && (entry.Place.Picture is not null ||
                entry.Place.References.Any(reference => reference.Picture is not null)))
            .Take(settings.ModelPictures).Select(entry => entry.Place).ToHashSet();
        var candidates = places.Where(place => place.Kind != AndroidPlaceKind.OtherApp).OrderBy(place => place.Number).Select(place =>
        {
            AndroidLivePreviewFrame? shown = null;
            string? facts = null;
            if (pictured.Contains(place))
            {
                var closest = place.References.Where(reference => reference.Picture is not null)
                    .OrderByDescending(reference => reference.Evidence.FactLine == tree.FactLine)
                    .ThenByDescending(reference => AndroidTreeChannel.Score(tree, reference.Evidence, weights)).FirstOrDefault();
                (shown, facts) = closest is not null ? (closest.Picture, closest.Evidence.FactLine) : (place.Picture, null);
            }
            return new AndroidPlacementQuestion.Candidate(place.Number, place.Label,
                place.Kind == AndroidPlaceKind.Overlay ? "overlay" : "screen", place.Over, place.Name, place.Understanding, shown, facts);
        }).ToArray();
        return new(picture, brief, windows, titles, candidates);
    }

    /// <summary>
    /// The decision from the model's answer and the tree channel's placement. The model's usable answer decides: a known
    /// place, a new place of the kind it says, or unclear, each with what it is waiting on, loading or a transition, as a
    /// state of the place. Android's evidence of another app's package in
    /// front decides over any answer, and an answer of another app while the app's own package is in front is left
    /// undecided, as the channels disagree. With no usable answer, the tree channel's own verdict stands.
    /// </summary>
    public AndroidPlacementDecision Decide(AndroidPlacement tree, AndroidPlacementModelReply? reply)
    {
        ArgumentNullException.ThrowIfNull(tree);
        var treeSays = tree.Verdict switch
        {
            AndroidPlacementVerdict.Known => tree.Place!.Label,
            AndroidPlacementVerdict.New => "a new place",
            AndroidPlacementVerdict.OtherApp => "another app",
            _ => "undecided"
        };
        if (reply?.Answer is not { } answer)
        {
            var why = reply?.Problem ?? "the model was not asked";
            return new(tree.Verdict, tree.Place, null, null, "tree", "no model answer",
                $"the model gave no usable answer ({why}), so the tree channel decides: {tree.Reason}");
        }
        var decided = Decided(tree, answer, treeSays);
        return answer.Waiting is not { } waiting ? decided : decided with
        {
            Waiting = waiting,
            Indicator = answer.Indicator,
            IndicatorBox = answer.IndicatorBox,
            Reason = decided.Reason + (waiting == "loading" ? $" The model saw it still loading ({answer.Indicator}) (inference)." :
                $" The model saw it still moving into place ({answer.Indicator}) (inference).")
        };
    }

    private AndroidPlacementDecision Decided(AndroidPlacement tree, AndroidPlacementModelAnswer answer, string treeSays)
    {
        AndroidPlace? Known(int? number) => number is { } n ? places.FirstOrDefault(place => place.Number == n) : null;
        if (tree.Verdict == AndroidPlacementVerdict.OtherApp)
        {
            var agreement = answer.Answer == "other_app" ? "agrees" : "differs";
            return new(AndroidPlacementVerdict.OtherApp, tree.Place, null, null, "tree", agreement,
                $"another app's package is in front (observation); the model answered {answer.Summary}.");
        }
        switch (answer.Answer)
        {
            case "known" when Known(answer.Place) is { } place:
                var agreement = tree.Verdict == AndroidPlacementVerdict.Known ? (ReferenceEquals(tree.Place, place) ? "agrees" : "differs") :
                    tree.Verdict == AndroidPlacementVerdict.New ? "differs" : "tree undecided";
                return new(AndroidPlacementVerdict.Known, place, null, answer.Over, "model", agreement,
                    $"the model placed it on {place.Label} (inference); the tree channel says {treeSays}.");
            case "new":
                var kind = answer.NewKind == "screen" ? AndroidPlaceKind.Screen : AndroidPlaceKind.Overlay;
                var over = kind == AndroidPlaceKind.Overlay ? answer.Over ?? lastScreen?.Number : null;
                return new(AndroidPlacementVerdict.New, null, kind, over, "model",
                    tree.Verdict == AndroidPlacementVerdict.New ? "agrees" : tree.Verdict == AndroidPlacementVerdict.Known ? "differs" : "tree undecided",
                    $"the model found {answer.Summary} (inference); the tree channel says {treeSays}.") { KindBy = "model" };
            case "other_app":
                return new(AndroidPlacementVerdict.Undecided, null, null, null, "model", "differs",
                    $"the model answered another app, but the app's own package is in front (observation); the tree channel says {treeSays}.");
            default:
                return new(AndroidPlacementVerdict.Undecided, null, null, null, "model", "tree " + (tree.Verdict == AndroidPlacementVerdict.Undecided ? "undecided" : "decided"),
                    $"the model found it unclear (inference); the tree channel says {treeSays}.");
        }
    }

    /// <summary>
    /// Whether Android's word on the window in front can give a new place its kind: the model found a new place, and the
    /// tree is in a window none of the known places was read in. A new place in a known place's window, as a panel or
    /// drawer is, is in a window Android opened before, so its window says nothing of it.
    /// </summary>
    public bool AsksWindow(AndroidPlacementDecision decision, AndroidPlaceEvidence tree) =>
        decision is { Verdict: AndroidPlacementVerdict.New, By: "model" } && tree.Package == appPackage && tree.WindowId is { } window &&
        !places.Any(place => place.References.Any(reference => reference.Evidence.WindowId == window));

    /// <summary>
    /// A new place's kind as Android gives it, where it does (register C8): a new window of the activity Android lists as
    /// resumed in front is a new screen, when the window is not over another window of the app; a new window of another
    /// class, as a dialog or popup the activity shows over itself, is a new overlay over the screen below. Otherwise, with
    /// no window class or no resumed activity read, or an activity's window over another, the model's kind stands.
    /// </summary>
    public AndroidPlacementDecision WithWindow(AndroidPlacementDecision decision, AndroidPlaceEvidence tree, AndroidWindowOrigin? origin)
    {
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(tree);
        if (origin is not { Resumed: { } resumed } || !AsksWindow(decision, tree) ||
            origin.Activity && tree.WindowKind != AndroidScreenKind.Screen)
        {
            return decision;
        }
        var reason = decision.Reason.TrimEnd('.');
        return origin.Activity ?
            decision with
            {
                NewKind = AndroidPlaceKind.Screen, Over = null, KindBy = "android",
                Reason = $"Android showed it in a new window of the activity {resumed}, which its activity manager lists as resumed in " +
                    $"front (observation), so it is a new screen; {reason}."
            } :
            decision with
            {
                NewKind = AndroidPlaceKind.Overlay, Over = decision.NewKind == AndroidPlaceKind.Overlay ? decision.Over ?? lastScreen?.Number : lastScreen?.Number,
                KindBy = "android",
                Reason = $"Android showed it in a new window of {origin.WindowClass}, not of {resumed}, the activity its activity manager " +
                    $"lists as resumed in front (observation), so it is a new overlay; {reason}."
            };
    }

    /// <summary>
    /// A decision with the trees' own judgement of a tap in the same window as a place, as the explorer reads it from the trees
    /// before and after: a panel that opened over the place, or another tab of it selected. It decides only where the model
    /// gave no answer and the tree channel would put the tree on that place or on none: a panel is then a new overlay over the
    /// place, as an app need not mark the content behind a panel; another tab is the place, as a tab panel is a state of its
    /// screen, so the tree is learnt as a reference in that state. A known overlay, or another place the tree channel chose,
    /// stays the tree channel's decision; a model answer always decides.
    /// </summary>
    public AndroidPlacementDecision WithTrees(AndroidPlacement tree, AndroidPlacementDecision decision, AndroidPlacementTrees? trees)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(decision);
        if (trees is not { } shown || decision.By != "tree" || tree.Verdict == AndroidPlacementVerdict.OtherApp)
        {
            return decision;
        }
        var chosen = decision.Verdict == AndroidPlacementVerdict.Known ? decision.Place :
            decision.Verdict == AndroidPlacementVerdict.New ? null : TreeOnlyChoice(tree);
        if (chosen is not null && !ReferenceEquals(chosen, shown.Place))
        {
            return decision;
        }
        return shown.Tab ?
            new(AndroidPlacementVerdict.Known, shown.Place, null, null, "trees", "tab",
                $"the trees show another tab of {shown.Place.Label} selected ({shown.Why}), and the model gave no answer, so it is " +
                $"{shown.Place.Label} in that state; {decision.Reason}") :
            new(AndroidPlacementVerdict.New, null, AndroidPlaceKind.Overlay, shown.Place.Number, "trees", "panel",
                $"the trees show a panel that opened over {shown.Place.Label} ({shown.Why}), and the model gave no answer, so it is " +
                $"a new overlay over {shown.Place.Label}; {decision.Reason}");
    }

    /// <summary>
    /// The tree channel's own choice for an undecided placement, used only where nothing else decides, as in a shadow
    /// replay: the best place when its score is at least halfway from <see cref="AndroidPlacementSettings.Low"/> to
    /// <see cref="AndroidPlacementSettings.Accept"/>, else a new place (null).
    /// </summary>
    public AndroidPlace? TreeOnlyChoice(AndroidPlacement placement) =>
        placement.Verdict == AndroidPlacementVerdict.Undecided && placement.Top >= (settings.Low + settings.Accept) / 2 ?
            placement.Ranked[0].Place : placement.Place;

    /// <summary>
    /// Learns from a placed tree: with <paramref name="place"/> null, makes a new place for it, an overlay when the window
    /// is a dialog, the tree has a modal panel, or the tree holds the screen before it marked not important; else, when the
    /// tree settled and the placement was decided, adds a reference when its state facts are new for the place. Returns the
    /// place.
    /// </summary>
    public AndroidPlace Learn(AndroidPlaceEvidence tree, AndroidPlace? place, bool decided, long time, string reason) =>
        Learn(tree, place, decided, time, reason, null, null, null);

    /// <summary>
    /// Learns as <see cref="Learn(AndroidPlaceEvidence, AndroidPlace?, bool, long, string)"/> does, with the kind the model
    /// gave a new place and the place it opened over, and the app's part of the picture: a new place keeps it as the picture
    /// it was first seen in, and a reference holds it when <paramref name="pictureStill"/>.
    /// </summary>
    public AndroidPlace Learn(AndroidPlaceEvidence tree, AndroidPlace? place, bool decided, long time, string reason,
        (AndroidPlaceKind Kind, int? Over, string Why)? kindByModel, AndroidLivePreviewFrame? picture, bool? pictureStill)
    {
        if (tree.Package != appPackage)
        {
            place ??= places.FirstOrDefault(known => known.Kind == AndroidPlaceKind.OtherApp && known.Package == tree.Package);
            if (place is null)
            {
                place = new() { Number = places.Count + 1, Kind = AndroidPlaceKind.OtherApp, Package = tree.Package, KindReason = "another app's package is in front." };
                places.Add(place);
            }
            return place;
        }
        var still = tree.Settled && pictureStill == true ? picture : null;
        if (place is null)
        {
            var (kind, over, why) = kindByModel ?? KindOf(tree);
            place = new() { Number = places.Count + 1, Kind = kind, Over = over, KindReason = why, Picture = picture };
            places.Add(place);
            place.Add(new(tree, reason, time) { Picture = still });
        }
        else if (tree.Settled && decided &&
            (place.References.All(held => !held.Settled) || place.References.Where(held => held.Settled).All(held => held.Evidence.FactLine != tree.FactLine)))
        {
            place.Add(new(tree, reason, time) { Picture = still });
        }
        else if (decided && still is not null && place.References.FirstOrDefault(held => held.Settled && held.Picture is null && held.Evidence.FactLine == tree.FactLine) is { } bare)
        {
            // A reference read without a still picture takes the first still one of the same state, once the decision is final.
            place.Replace(bare, bare with { Picture = still });
        }
        if (place.Kind == AndroidPlaceKind.Screen)
        {
            lastScreen = place;
        }
        return place;
    }

    /// <summary>
    /// Whether a decision overrules the tree channel: the model decided, and the tree channel had decided otherwise on its
    /// own, a known place or a new place. Such a tree is not learnt as a reference of the place the model chose, so each
    /// channel's evidence stays its own and a wrong answer cannot make the tree channel tie two places later.
    /// </summary>
    public static bool Overrules(AndroidPlacement tree, AndroidPlacementDecision decision) =>
        decision.By == "model" && decision.Agreement == "differs" &&
        tree.Verdict is AndroidPlacementVerdict.Known or AndroidPlacementVerdict.New &&
        decision.Verdict is AndroidPlacementVerdict.Known or AndroidPlacementVerdict.New;

    /// <summary>
    /// Learns from a decision, as every caller does: a known place or another app takes the tree, a new place is made of the
    /// kind the model gave or else the tree's, and an undecided decision, which a live caller asks about again
    /// before it learns, takes the tree channel's own choice and adds no reference. When the decision overrules the tree
    /// channel (<see cref="Overrules"/>), the tree adds no reference to the known place the model chose, and a new place the
    /// model made holds it only as a provisional reference, which the first settled tree the channels do not disagree on
    /// replaces. Returns the place and what was kept, in words.
    /// </summary>
    public (AndroidPlace Place, string Kept) Learn(AndroidPlacement tree, AndroidPlacementDecision decision, AndroidPlaceEvidence evidence,
        long time, string reason, AndroidLivePreviewFrame? picture, bool? pictureStill)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(decision);
        var verdict = decision.Verdict;
        var decided = verdict is AndroidPlacementVerdict.Known or AndroidPlacementVerdict.New or AndroidPlacementVerdict.OtherApp;
        var overrules = Overrules(tree, decision);
        var chosen = verdict switch
        {
            AndroidPlacementVerdict.Known or AndroidPlacementVerdict.OtherApp => decision.Place,
            AndroidPlacementVerdict.New => null,
            _ => TreeOnlyChoice(tree)
        };
        var kindByModel = verdict == AndroidPlacementVerdict.New && decision.By is "model" or "trees" && decision.NewKind is { } newKind ?
            (newKind, decision.Over, decision.By == "trees" ? "the trees show a panel that opened over the place below (observation from the trees)." :
                decision.KindBy == "android" ? (newKind == AndroidPlaceKind.Screen ?
                    "Android showed it in a new window of the activity resumed in front (observation)." :
                    "Android showed it in a new window that is not the resumed activity's own, over it (observation).") :
                "the model found it to be " + (newKind == AndroidPlaceKind.Screen ? "a new screen" : "a new overlay") + " (inference).") :
            ((AndroidPlaceKind, int?, string)?)null;
        var known = chosen?.References.Count;
        var held = chosen?.References.Where(reference => reference.Picture is not null).Count();
        AndroidPlace place;
        if (overrules && chosen is not null)
        {
            // The model's place, without the tree that the tree channel placed elsewhere.
            place = Learn(evidence, chosen, decided: false, time, reason, kindByModel, picture, pictureStill: false);
            return (place, "no reference: the model overruled the tree channel's own verdict, so this tree is not learnt as the model's place.");
        }
        place = Learn(overrules ? evidence with { Settled = false } : evidence, chosen, decided, time, reason, kindByModel, picture, pictureStill);
        if (place.Kind == AndroidPlaceKind.OtherApp)
        {
            return (place, "another app: no reference is kept.");
        }
        if (chosen is null)
        {
            return (place, overrules ?
                "a new place, holding this tree only as a provisional reference, as the model overruled the tree channel's own verdict." :
                evidence.Settled ? "a new place, with this tree as its first reference." : "a new place, holding this tree, not settled, until a settled one comes.");
        }
        if (!decided)
        {
            return (place, "no reference: the decision is not final.");
        }
        return (place, place.References.Count > known ? "a reference, for a state of the place not held before." :
            place.References.Count(reference => reference.Picture is not null) > held ? "a still picture for a reference that had none." :
            Holds(place, evidence) ? "no reference: the place already holds this state." : "no reference: the tree was not settled.");
    }

    /// <summary>Whether a place holds a settled reference in the tree's state.</summary>
    private static bool Holds(AndroidPlace place, AndroidPlaceEvidence tree) =>
        place.References.Any(held => held.Settled && held.Evidence.FactLine == tree.FactLine);

    /// <summary>
    /// Whether learning from a decision could keep anything that depends on the tree having settled and the picture having
    /// stayed still: a new place, which holds the tree as its first reference; a state the chosen place does not hold
    /// settled; or, with a picture, a still picture for a settled reference in the tree's state that has none. Another app,
    /// a known place the decision overrules the tree channel for, and an undecided decision for a known place keep nothing
    /// that does. A live caller waits the settle wait only when this is true.
    /// </summary>
    public bool Keeps(AndroidPlacement tree, AndroidPlacementDecision decision, AndroidPlaceEvidence evidence, bool picture)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(decision);
        ArgumentNullException.ThrowIfNull(evidence);
        if (evidence.Package != appPackage)
        {
            return false;
        }
        var decided = decision.Verdict is AndroidPlacementVerdict.Known or AndroidPlacementVerdict.New;
        var chosen = decision.Verdict switch
        {
            AndroidPlacementVerdict.Known or AndroidPlacementVerdict.OtherApp => decision.Place,
            AndroidPlacementVerdict.New => null,
            _ => TreeOnlyChoice(tree)
        };
        if (chosen is null)
        {
            return true;
        }
        if (!decided || Overrules(tree, decision) || chosen.Kind == AndroidPlaceKind.OtherApp)
        {
            return false;
        }
        return chosen.References.All(held => !held.Settled) || !Holds(chosen, evidence) ||
            picture && chosen.References.Any(held => held.Settled && held.Picture is null && held.Evidence.FactLine == evidence.FactLine);
    }

    /// <summary>
    /// The decision when asking again made no progress: the model answered unclear, and the tree and
    /// picture read again after the settle wait were unchanged, so the same question would have the same answer. The tree
    /// channel's own verdict decides, with the model's last answer in the reason.
    /// </summary>
    public static AndroidPlacementDecision NoProgress(AndroidPlacement tree, AndroidPlacementDecision last)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(last);
        return new(tree.Verdict, tree.Place, null, null, "tree", "no progress",
            $"the model answered unclear and the tree and picture read again after the settle wait were unchanged (observation), " +
            $"so the tree channel decides: {tree.Reason}");
    }

    private (AndroidPlaceKind, int?, string) KindOf(AndroidPlaceEvidence tree)
    {
        if (tree.WindowKind == AndroidScreenKind.Dialog)
        {
            return (AndroidPlaceKind.Overlay, lastScreen?.Number, "its window is over another window of the app, or narrower than the display (observation from the tree).");
        }
        if (tree.Modal)
        {
            return (AndroidPlaceKind.Overlay, lastScreen?.Number, "it has a dismissable panel over a wordless backdrop that covers the window (observation from the tree).");
        }
        if (lastScreen is not null)
        {
            var behind = lastScreen.References.Select(reference => reference.Evidence.Important.Count == 0 ? 0 :
                (double)reference.Evidence.Important.Count(tree.NotImportant.Contains) / reference.Evidence.Important.Count).DefaultIfEmpty(0).Max();
            if (behind >= settings.BehindShare)
            {
                return (AndroidPlaceKind.Overlay, lastScreen.Number,
                    $"its tree holds {behind:P0} of {lastScreen.Label}'s parts, now marked not important, as behind an open panel (measurement).");
            }
        }
        return (AndroidPlaceKind.Screen, null, "no screen is behind it in the tree (inference from the tree).");
    }
}
