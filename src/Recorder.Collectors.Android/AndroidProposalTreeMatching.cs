using Recorder.Contracts;

namespace Recorder.Collectors.Android;

public enum AndroidProposalTreeMatchKind { NoMatch, Matched, Ambiguous }

public sealed record AndroidProposalTreeCandidate(AndroidInteractionCandidate Item, AndroidNodeBounds Bounds);

/// <summary>
/// A proposal's match. <c>Note</c>, when set, says why a match by place alone was not taken: the tree and the picture
/// disagree about what is at that place.
/// </summary>
public sealed record AndroidProposalTreeMatch(AndroidProposalTreeMatchKind Kind,
    IReadOnlyList<AndroidProposalTreeCandidate> Candidates, int PlausibleCount = 0, string? Note = null);

public sealed record AndroidProposalTreeReport(string Summary, IReadOnlyList<AndroidProposalTreeMatch> Matches);

/// <summary>Read-only correspondence between a fixed model answer and the tree at invocation.</summary>
public static class AndroidProposalTreeMatching
{
    // The live tree is event-driven, so it can be older than a newer picture on an
    // unchanged screen. Allow a small lead for asynchronous video/tree capture, but
    // don't map a tree update taken substantially after the picture.
    private const long MaximumTreeLead = 500_000_000;
    private const double AmbiguityMargin = .12;
    private const int ShownAlternatives = 3;

    public static AndroidProposalTreeReport Compare(AndroidLivePreviewFrame frame, AndroidLiveTreeSnapshot tree,
        IPhoneDisplay? display, IReadOnlyList<AndroidVisionProposal> proposals, CancellationToken token)
    {
        if (proposals.Count == 0)
        {
            return new("Android tree matching not run. The model proposed no targets.", []);
        }
        if (tree.State != AndroidLiveTreeState.Observed)
        {
            return Unavailable("No readable Android tree was available when the investigation started.");
        }
        if (AndroidTalkBackScope.ActiveApp(tree) is not { } app || app.Items is not { } items || items.Nodes.Count == 0)
        {
            return Unavailable("The starting tree did not contain nodes for a single active app on the phone display.");
        }
        var viewport = new AndroidNodeBounds(0, 0, frame.Width, frame.Height);
        if (frame.PhoneNanoseconds is not > 0 || items.StartedPhoneNanoseconds <= 0 ||
            display?.DisplayAt(frame.PhoneNanoseconds.Value) is not
                { Rotation: 0 or 90 or 180 or 270, ShownWidth: > 0, ShownHeight: > 0 } shown ||
            (shown.ShownWidth, shown.ShownHeight) != (frame.Width, frame.Height) ||
            display.DisplayAt(items.StartedPhoneNanoseconds) is not { } treeDisplay ||
            (treeDisplay.Rotation, treeDisplay.ShownWidth, treeDisplay.ShownHeight) !=
                (shown.Rotation, shown.ShownWidth, shown.ShownHeight) ||
            (app.Window.TransitionTimeMilliseconds is > 0 and var transition &&
                transition > Math.Min(frame.ShownPhoneNanoseconds!.Value, items.StartedPhoneNanoseconds) / 1_000_000) ||
            AndroidInteractionInventory.Intersection(viewport, app.Window.Bounds) is null)
        {
            return Unavailable("The starting Android tree could not be aligned to the screenshot's display coordinates.");
        }
        var offset = items.StartedPhoneNanoseconds - frame.PhoneNanoseconds.Value;
        // A repeat of the same picture shows the screen unchanged until then, so the tree's lead is counted from it.
        if (items.StartedPhoneNanoseconds - Math.Clamp(items.StartedPhoneNanoseconds, frame.PhoneNanoseconds.Value,
                frame.ShownPhoneNanoseconds!.Value) > MaximumTreeLead)
        {
            return Unavailable("The starting Android tree was taken too far after the selected screenshot.");
        }

        token.ThrowIfCancellationRequested();
        var nodes = new Dictionary<int, AndroidTreeNode>(items.Nodes.Count);
        foreach (var node in items.Nodes)
        {
            if (!nodes.TryAdd(node.Index, node))
            {
                return Unavailable("The starting app tree contained duplicate node identifiers.");
            }
        }
        var described = AndroidInteractionInventory.Describe(app, includeWithoutActions: true, redactPasswords: false)
            .Select(item =>
            {
                var node = nodes[item.NodeIndex!.Value];
                var names = (item.Role == "Inline link" ? [item.Label] :
                    new[] { item.Label, node.Text, node.ContentDescription, node.Hint })
                    .OfType<string>().Select(AndroidInteractionInventory.Normalized).Where(name => name.Length > 0)
                    .ToHashSet(StringComparer.Ordinal);
                var boxes = item.Boxes.Select(box => AndroidInteractionInventory.Intersection(viewport, box))
                    .OfType<AndroidNodeBounds>().ToArray();
                var directTarget = item.Role == "Inline link" || node.Clickable || node.Checkable || node.Editable ||
                    node.LongClickable || node.Actions.Any(action => action.Id is 16 or 32);
                return (Item: item, Names: names, Boxes: boxes, DirectTarget: directTarget, Checkable: node.Checkable,
                    Shown: node.VisibleToUser && boxes.Length > 0);
            }).ToArray();
        var entries = described.Where(entry => entry.Boxes.Length > 0).ToArray();
        // Names the tree gives only to nodes it reports as not on the screen, as on a pager's other pages.
        var shownNames = described.Where(entry => entry.Shown).SelectMany(entry => entry.Names).ToHashSet(StringComparer.Ordinal);
        var hiddenNames = items.Nodes
            .Where(node => !node.Password && (!node.VisibleToUser || AndroidInteractionInventory.Intersection(viewport, node.Bounds) is null))
            .SelectMany(node => new[] { node.Text, node.ContentDescription, node.Hint }).OfType<string>()
            .Select(AndroidInteractionInventory.Normalized)
            .Where(name => name.Length > 0 && !shownNames.Contains(name)).ToHashSet(StringComparer.Ordinal);

        var matches = new List<AndroidProposalTreeMatch>(proposals.Count);
        foreach (var proposal in proposals)
        {
            token.ThrowIfCancellationRequested();
            var name = AndroidInteractionInventory.Normalized(proposal.Label);
            var box = proposal.ImageBounds(frame.Width, frame.Height);
            var ranked = entries.Select(entry =>
                {
                    // An inline link can have several reported boxes, but counts once.
                    var best = entry.Boxes.Select(part =>
                        (Bounds: part, Score: Score(box, part, entry.Names.Contains(name), entry.DirectTarget, entry.Checkable)))
                        .MaxBy(part => part.Score);
                    return (entry.Item, entry.Names, best.Bounds, best.Score);
                })
                .Where(entry => entry.Score > 0)
                .OrderByDescending(entry => entry.Score).ThenBy(entry => entry.Item.NodeIndex).ToArray();
            if (ranked.Length == 0)
            {
                matches.Add(new(AndroidProposalTreeMatchKind.NoMatch, []));
                continue;
            }
            var close = ranked.TakeWhile(entry => ranked[0].Score - entry.Score < AmbiguityMargin).ToArray();
            if (name.Length > 0 && hiddenNames.Contains(name) && close.All(entry => !entry.Names.Contains(name)))
            {
                // The picture shows the model's words where the tree has a node with other words, and the tree has
                // those words only on a node it reports as off the screen: the two disagree about this place, as
                // when content moves without telling Android or moves between the picture and the tree read.
                matches.Add(new(AndroidProposalTreeMatchKind.Ambiguous,
                    close.Take(ShownAlternatives).Select(entry => new AndroidProposalTreeCandidate(entry.Item, entry.Bounds)).ToArray(),
                    close.Length, Disagreement));
                continue;
            }
            // A holder and the node inside it are one control when one of them is the control a tap at the proposal's
            // centre reaches (see AndroidControlIdentity.OneControl): the proposal is that control, not two candidates.
            var (centreX, centreY) = AndroidInteractionExploration.Center(box);
            if (close.Length > 1 && AndroidControlIdentity.OneControl(
                    close.Select(entry => (entry.Item.NodeIndex ?? -1, entry.Bounds)).ToArray(),
                    new(centreX, centreY, centreX + 1, centreY + 1), items.Nodes) is { } control)
            {
                var one = close.First(entry => entry.Item.NodeIndex == control);
                matches.Add(new(AndroidProposalTreeMatchKind.Matched, [new AndroidProposalTreeCandidate(one.Item, one.Bounds)], 1));
                continue;
            }
            // A node a person cannot reach on its own is never the control: a holder with no action, focus or words of
            // its own, or words inside a control that is focused or tapped as one item. The proposal is the control a
            // tap at its centre reaches, or the node TalkBack reads there, when that node has the proposal's words, and
            // has no clear match otherwise (rule register, conflict 1).
            if (!ReachedOnItsOwn(nodes[ranked[0].Item.NodeIndex!.Value], nodes))
            {
                var reached = ReachedAt(items.Nodes.Where(node => node.WindowId == nodes[ranked[0].Item.NodeIndex!.Value].WindowId)
                    .ToArray(), centreX, centreY, nodes);
                var entry = reached is null ? default : entries.FirstOrDefault(entry => entry.Item.NodeIndex == reached.Index);
                if (reached is not null && entry.Item is not null && entry.Boxes.Length > 0 &&
                    Agrees(name, entry.Names.Append(AndroidInteractionInventory.Normalized(
                        AndroidInteractionExploration.ChildText(reached, items.Nodes) ?? ""))))
                {
                    var bounds = entry.Boxes.FirstOrDefault(part => AndroidInteractionInventory.Contains(part,
                        new(centreX, centreY, centreX + 1, centreY + 1)), entry.Boxes[0]);
                    matches.Add(new(AndroidProposalTreeMatchKind.Matched, [new AndroidProposalTreeCandidate(entry.Item, bounds)], 1));
                }
                else
                {
                    matches.Add(new(AndroidProposalTreeMatchKind.NoMatch, [], 0, Unreachable));
                }
                continue;
            }
            matches.Add(new(close.Length == 1 ? AndroidProposalTreeMatchKind.Matched : AndroidProposalTreeMatchKind.Ambiguous,
                close.Take(ShownAlternatives).Select(entry => new AndroidProposalTreeCandidate(entry.Item, entry.Bounds)).ToArray(),
                close.Length));
        }
        var matched = matches.Count(match => match.Kind == AndroidProposalTreeMatchKind.Matched);
        var ambiguous = matches.Count(match => match.Kind == AndroidProposalTreeMatchKind.Ambiguous);
        var timing = offset == 0 ? "the frame time" : $"{Math.Abs(offset / 1_000_000d):0} ms {(offset < 0 ? "before" : "after")} the frame";
        var summary = $"Android tree: window {app.Window.Id}, node snapshot {items.SnapshotIndex}, started {timing}. " +
            $"{matched} matched; {ambiguous} ambiguous; {matches.Count - matched - ambiguous} without a clear match.";
        if (matches.Count(match => match.Note == Disagreement) is > 0 and var disagreeing)
        {
            summary += $" {disagreeing} of the ambiguous {(disagreeing == 1 ? "has" : "have")} words that the tree gives only " +
                "to a node it reports as off the screen, so the tree and the picture disagree about what is there (inference).";
        }
        if (items.SnapshotIndex != tree.Index)
        {
            summary += $" The current window list (snapshot {tree.Index}) carried forward these nodes.";
        }
        if (items.Truncated || items.MissingChildren > 0 || !string.IsNullOrEmpty(tree.Problem) || tree.EarlierUpdateMissing)
        {
            summary += " The tree feed reports incomplete evidence.";
        }
        return new(summary, matches);
    }

    /// <summary>
    /// For the model's proposals from an earlier visit, matched again on a later one. A proposal that matched one node before,
    /// and has no clear match now, keeps that node when exactly one node with the same role is at the same place: its words
    /// changed, as text that changes by itself does, but its place did not. The summary says how many were kept this way.
    /// </summary>
    public static AndroidProposalTreeReport KeepPlaces(AndroidProposalTreeReport? earlier, AndroidProposalTreeReport now,
        AndroidInteractionSnapshot current)
    {
        if (earlier is null || earlier.Matches.Count != now.Matches.Count || current.Frame is not { } frame ||
            current.App is not { Items: not null } app)
        {
            return now;
        }
        var viewport = new AndroidNodeBounds(0, 0, frame.Width, frame.Height);
        var items = AndroidInteractionInventory.Describe(app, includeWithoutActions: true, redactPasswords: false)
            .Select(item => (Item: item, Boxes: item.Boxes.Select(box => AndroidInteractionInventory.Intersection(viewport, box))
                .OfType<AndroidNodeBounds>().ToArray()))
            .ToArray();
        var kept = 0;
        var matches = now.Matches.Select((match, index) =>
        {
            if (match.Kind == AndroidProposalTreeMatchKind.Matched ||
                earlier.Matches[index] is not { Kind: AndroidProposalTreeMatchKind.Matched, Candidates: [var before, ..] })
            {
                return match;
            }
            var same = items.Where(entry => entry.Item.Role == before.Item.Role && entry.Boxes.Contains(before.Bounds)).ToArray();
            // Words now only on an item off the screen moved there, as a pager's page does: they did not change, and the
            // item now at the place is another one.
            if (same.Length != 1 || OffScreen(app, before.Item).Any())
            {
                return match;
            }
            kept++;
            return new AndroidProposalTreeMatch(AndroidProposalTreeMatchKind.Matched,
                [new AndroidProposalTreeCandidate(same[0].Item, before.Bounds)], 1);
        }).ToArray();
        if (kept == 0)
        {
            return now;
        }
        var matched = matches.Count(match => match.Kind == AndroidProposalTreeMatchKind.Matched);
        var ambiguous = matches.Count(match => match.Kind == AndroidProposalTreeMatchKind.Ambiguous);
        return new($"{now.Summary} With the earlier matches: {matched} matched; {ambiguous} ambiguous; " +
            $"{matches.Length - matched - ambiguous} without a clear match. {kept} of them " +
            $"{(kept == 1 ? "was" : "were")} matched by place alone, to the node of the same kind at the place matched earlier, " +
            "because its words had changed (inference).", matches);
    }

    /// <summary>
    /// The proposals of <paramref name="now"/> that matched one item in <paramref name="earlier"/>, have no match now,
    /// and whose earlier item's role and words are now only on nodes of <paramref name="current"/> that Android reports
    /// as not visible on screen, as on a slide or page of moving content not shown now.
    /// </summary>
    public static IReadOnlyList<int> NotShown(AndroidProposalTreeReport? earlier, AndroidProposalTreeReport now,
        AndroidInteractionSnapshot current)
    {
        if (earlier is null || earlier.Matches.Count != now.Matches.Count || current.App is not { Items: not null } app)
        {
            return [];
        }
        return Enumerable.Range(0, now.Matches.Count).Where(index => now.Matches[index].Kind != AndroidProposalTreeMatchKind.Matched &&
            earlier.Matches[index] is { Kind: AndroidProposalTreeMatchKind.Matched, Candidates: [var before, ..] } &&
            OffScreen(app, before.Item).Any() &&
            !app.Items!.Nodes.Any(node => node.VisibleToUser && SameWords(node, before.Item))).ToArray();
    }

    /// <summary>
    /// For each proposal of <paramref name="indices"/> that matched one item in <paramref name="earlier"/>, where the
    /// nodes of <paramref name="current"/> that Android reports as visible on screen with that item's role and words
    /// are now, as one key; null when none is shown. Two reads with the same key show it shown and no longer moving.
    /// </summary>
    public static IReadOnlyList<string?> ShownPlaces(AndroidProposalTreeReport? earlier, IReadOnlyList<int> indices,
        AndroidInteractionSnapshot current) => indices.Select(index =>
            earlier is not null && index < earlier.Matches.Count && current.App is { Items: not null } app &&
            earlier.Matches[index] is { Kind: AndroidProposalTreeMatchKind.Matched, Candidates: [var before, ..] } &&
            app.Items!.Nodes.Where(node => node.VisibleToUser && SameWords(node, before.Item))
                .Select(node => $"{node.Bounds.Left},{node.Bounds.Top},{node.Bounds.Right},{node.Bounds.Bottom}")
                .Order(StringComparer.Ordinal).ToArray() is { Length: > 0 } places ? string.Join(";", places) : null).ToArray();

    /// <summary>
    /// Whether a person reaches <paramref name="node"/> on its own (rule register, conflict 1): it is a stop (see
    /// <see cref="AndroidControlIdentity.IsStop"/>), it responds to a touch, or it has words of its own and no stop
    /// above it holds it, so TalkBack reads it as its own item.
    /// </summary>
    internal static bool ReachedOnItsOwn(AndroidTreeNode node, IReadOnlyDictionary<int, AndroidTreeNode> byIndex)
    {
        if (AndroidControlIdentity.IsStop(node) || AndroidProposalInputPlan.AcceptsTouch(node))
        {
            return true;
        }
        if (string.IsNullOrWhiteSpace(node.Text) && string.IsNullOrWhiteSpace(node.ContentDescription))
        {
            return false;
        }
        var seen = new HashSet<int> { node.Index };
        for (var at = node.Parent; at is { } index && seen.Add(index) && byIndex.TryGetValue(index, out var up); at = up.Parent)
        {
            if (AndroidControlIdentity.IsStop(up) || AndroidProposalInputPlan.AcceptsTouch(up))
            {
                return false;
            }
        }
        return true;
    }

    // The node a person reaches at the point: of the items drawn there, the one on top, then the control a tap on it
    // reaches, or, when nothing there responds to a touch, the nearest node at or above it that a person reaches on its
    // own. Null when there is none.
    private static AndroidTreeNode? ReachedAt(IReadOnlyList<AndroidTreeNode> window, int x, int y,
        IReadOnlyDictionary<int, AndroidTreeNode> byIndex)
    {
        if (AndroidInteractionExploration.TopAt(window, x, y) is not { } top)
        {
            return null;
        }
        if (AndroidControlIdentity.Touched(top, window) is { } control)
        {
            return control;
        }
        var seen = new HashSet<int>();
        for (AndroidTreeNode? at = top; at is not null && seen.Add(at.Index);
             at = at.Parent is { } up ? byIndex.GetValueOrDefault(up) : null)
        {
            if (ReachedOnItsOwn(at, byIndex))
            {
                return at;
            }
        }
        return null;
    }

    // Whether the proposal's words and the node's agree, both normalized: they are the same, or the longer holds the
    // shorter and the shorter is not a fragment (at least AgreeingLength letters and digits), as "Search places bar" holds
    // "Search places".
    private static bool Agrees(string name, IEnumerable<string> words) =>
        name.Length > 0 && words.Where(entry => entry.Length > 0).Any(entry => entry == name ||
            Math.Min(entry.Length, name.Length) >= AgreeingLength &&
            (name.Contains(entry, StringComparison.Ordinal) || entry.Contains(name, StringComparison.Ordinal)));

    private const int AgreeingLength = 4;

    /// <summary>The nodes Android reports as not visible on screen with <paramref name="item"/>'s role and words.</summary>
    private static IEnumerable<AndroidTreeNode> OffScreen(AndroidLiveWindowSnapshot app, AndroidInteractionCandidate item) =>
        app.Items?.Nodes.Where(node => !node.VisibleToUser && SameWords(node, item)) ?? [];

    private static bool SameWords(AndroidTreeNode node, AndroidInteractionCandidate item) =>
        node.ClassName == item.Role && AndroidInteractionInventory.Normalized(item.Label) is { Length: > 0 } words &&
        AndroidInteractionInventory.Normalized(node.ContentDescription is { Length: > 0 } description &&
            !string.IsNullOrWhiteSpace(description) ? description : node.Text ?? "") == words;

    /// <summary>The note on a proposal whose words the tree gives only to a node off the screen.</summary>
    public const string Disagreement = "The picture shows these words where the tree has a node with other words, and " +
        "the tree gives these words only to a node it reports as off the screen, so the tree and the picture disagree about " +
        "what is here, as when content moves without telling Android or moves between the picture and the tree read " +
        "(inference from the picture and the tree). It is not matched to either node.";

    /// <summary>The note on a proposal whose box best fits a node a person cannot reach on its own.</summary>
    public const string Unreachable = "The box best fits a node a person cannot reach on its own: it takes no focus, " +
        "TalkBack does not stop on it and it does not respond to a tap, so a tap there goes to the control under the " +
        "finger. That control, or the node TalkBack reads at the box's centre, does not have the proposal's words, so the " +
        "proposal is not matched to any node (measurement from the tree).";

    private static AndroidProposalTreeReport Unavailable(string reason) => new($"Android tree matching unavailable. {reason}", []);

    private static double Score(AndroidNodeBounds model, AndroidNodeBounds tree, bool sameName, bool directTarget,
        bool checkable = false)
    {
        if (AndroidInteractionInventory.Intersection(model, tree) is not { } common)
        {
            return 0;
        }
        var a = Area(model);
        var b = Area(tree);
        var overlap = Area(common);
        var ratio = Math.Min(a, b) / Math.Max(a, b);
        var iou = overlap / (a + b - overlap);
        if (sameName && ratio >= .16 && overlap >= .75 * Math.Min(a, b))
        {
            return 1 + iou;
        }
        if (iou >= .6)
        {
            return iou;
        }
        var centredVertically = Math.Abs((double)model.Top + model.Bottom - tree.Top - tree.Bottom) <= .40 * (tree.Bottom - tree.Top);
        // A small glyph may sit inside a larger declared touch target. Require
        // that it is near the center and large enough not to be a tiny fragment.
        if (directTarget && ratio >= .20 && overlap >= .90 * a && centredVertically &&
            Math.Abs((double)model.Left + model.Right - tree.Left - tree.Right) <= .40 * (tree.Right - tree.Left))
        {
            return .35 + .25 * iou;
        }
        // An on/off control such as a Switch, CheckBox or RadioButton draws its own
        // indicator at one end of its row, inside its own bounds. Accept a proposal
        // for that indicator alone when it lies within the row, at its start or end,
        // and is not a sliver of it.
        var width = (double)tree.Right - tree.Left;
        var height = (double)tree.Bottom - tree.Top;
        return checkable && directTarget && overlap >= .90 * a && centredVertically &&
            model.Bottom - model.Top >= .25 * height && model.Right - model.Left <= .50 * width &&
            (model.Left - tree.Left <= .15 * width || tree.Right - model.Right <= .15 * width)
            ? .30 + .25 * iou : 0;
    }

    private static double Area(AndroidNodeBounds box) => ((double)box.Right - box.Left) * ((double)box.Bottom - box.Top);
}
