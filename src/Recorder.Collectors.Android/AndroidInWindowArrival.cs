using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>How a screen found in the same Android window as the screen it was reached from relates to that screen.</summary>
public enum AndroidScreenRelation
{
    /// <summary>A screen of its own, or a change in the same window that is neither a panel nor a tab.</summary>
    None,

    /// <summary>A panel drawn inside the window over the screen it opened from, such as a modal or a bottom sheet.</summary>
    Overlay,

    /// <summary>The content of another tab, beside the screen whose tab was selected before.</summary>
    Tab,

    /// <summary>One slide of a slide show on its parent screen, shown in the show's area.</summary>
    Slide
}

/// <summary>
/// What a tap that kept the app in the same Android window changed there. Relation says whether it looks like a
/// panel over the screen or another tab beside it; Signals are the reasons, each marked as observation, measurement
/// or declaration. All of it is inference from the trees and the pictures before and after the tap.
/// </summary>
public sealed record AndroidInWindowArrival(AndroidScreenRelation Relation, IReadOnlyList<string> Signals)
{
    /// <summary>For an overlay, the panel's area on the screen, in phone pixels.</summary>
    public AndroidNodeBounds? Panel { get; init; }

    /// <summary>
    /// For an overlay, the node the panel was recognised by, as the companion finds it again; the panel's part of the
    /// tree is that node and everything under it. Null when the panel's area came from the new nodes together.
    /// </summary>
    internal AndroidScrollTarget? PanelNode { get; init; }

    /// <summary>For a tab, the tab that was selected before, which a person taps to go back.</summary>
    public AndroidNavigationControl? ReturnControl { get; init; }

    /// <summary>For an overlay over a darkened background, the median darkening outside the panel, as a percentage.</summary>
    public int? Darkened { get; init; }

    /// <summary>For an overlay, how many nodes of the screen behind it Android still reported as important for accessibility.</summary>
    public int BehindInTree { get; init; }
}

/// <summary>
/// General rules for a tap that kept the app in the same Android window but changed what the window shows, as
/// single-activity, Compose and Flutter apps do for every screen, and as in-window modals, bottom sheets and tabs do.
/// None of the rules name an app, a fixture or a toolkit; class names are used only as declarations.
/// </summary>
internal static class AndroidInWindow
{
    private const int CoverPercent = 90;
    private const int PanelPercent = 80;

    /// <summary>
    /// Whether the tree's shape changed between two reads of the same window, with nodes inside the moving areas left
    /// out. False for a partial tree, a different window or another app; the caller handles those.
    /// </summary>
    internal static bool Changed(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after,
        IReadOnlyList<AndroidNodeBounds> moving)
    {
        if (after.PackageName != before.PackageName || after.App.Window.Id != before.App.Window.Id ||
            Partial(before) || Partial(after))
        {
            return false;
        }
        var was = AndroidScreenSignature.Of(before.App, before.PackageName, before.Tree.Windows);
        var now = AndroidScreenSignature.Of(after.App, after.PackageName, after.Tree.Windows);
        return was.ShapeWithout(moving) != now.ShapeWithout(moving);
    }

    /// <summary>
    /// Whether the words shown in the same window changed between two reads: the text and descriptions of the visible
    /// nodes, counted as a multiset, with nodes whose middle lies inside the moving areas or inside the tapped box left out,
    /// so content that changes by itself and the tapped control's own label do not count. A list whose rows keep their
    /// classes and view ids but show other words, as a list of one level replaced by the next, has changed. False for a
    /// partial tree, a different window or another app; the caller handles those.
    /// </summary>
    internal static bool WordsChanged(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after,
        IReadOnlyList<AndroidNodeBounds> moving, AndroidNodeBounds tapped)
    {
        if (after.PackageName != before.PackageName || after.App.Window.Id != before.App.Window.Id ||
            Partial(before) || Partial(after))
        {
            return false;
        }
        List<string> Words(AndroidInteractionSnapshot snapshot) => (snapshot.App.Items?.Nodes ?? [])
            .Where(node => node.VisibleToUser && (node.Text is { Length: > 0 } || node.ContentDescription is { Length: > 0 }) &&
                !Inside(node.Bounds, tapped) && !moving.Any(area => Inside(node.Bounds, area)))
            .Select(node => (node.Text ?? "") + "\u0001" + (node.ContentDescription ?? ""))
            .Order(StringComparer.Ordinal).ToList();
        return !Words(before).SequenceEqual(Words(after), StringComparer.Ordinal);
    }

    /// <summary>Whether the node declares that it expands or collapses content in place, by its state or its actions.</summary>
    internal static bool Discloses(AndroidTreeNode node) =>
        node.ExpandedState is > 0 || node.Actions.Any(action => action.Id is 262144 or 524288);

    /// <summary>
    /// The one visible node in the snapshot that is the control, by its class, view id, text and description, and by the
    /// words below it when those are not enough (see <see cref="AndroidNavigationControl.NodeIn"/>).
    /// </summary>
    internal static AndroidTreeNode? NodeOf(AndroidInteractionSnapshot snapshot, AndroidNavigationControl control) =>
        !control.HasNode ? null : control.NodeIn(snapshot.App.Items?.Nodes ?? []);

    /// <summary>
    /// Says whether an in-window change is another tab, a panel over the screen, or neither. A tab: the tapped node
    /// became selected and the one sibling of the same class under the same parent that was selected stopped being so,
    /// with the parent in place; or the same with Android's checked state, for a row of checkable items, such as radio
    /// buttons, used as tabs. A panel: a new pane title, a new node that is dismissable or offers Android's dismiss
    /// action, a new layer over at least 90% of the window holding a smaller new container, a new branch, holding nodes
    /// of its own, drawn over content that stayed, after the app reported a window state change in its own window, or
    /// without that report when it wholly covers a control that stayed, or the picture outside a new container darkened
    /// evenly. <paramref name="stateChange"/> is that report, from
    /// <see cref="StateChange"/>, when there was one.
    /// </summary>
    internal static AndroidInWindowArrival Classify(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after,
        AndroidNavigationControl? tapped, AndroidAccessibilityEvent? stateChange = null)
    {
        var was = before.App.Items?.Nodes ?? [];
        var now = after.App.Items?.Nodes ?? [];
        if (tapped is not null && Tab(before, after, tapped, was, now) is { } tab)
        {
            return tab;
        }
        var window = after.App.Window.Bounds;
        // The app's own content may not fill its window, as under a status bar it leaves alone, so sizes are measured
        // against the largest node the screen showed before the tap, inside the window.
        var content = was.Where(node => node.VisibleToUser).Select(node => Clip(node.Bounds, window))
            .OrderByDescending(Area).FirstOrDefault() is { } largest && Area(largest) > 0 ? largest : window;
        var added = Added(was, now);
        var signals = new List<string>();
        AndroidNodeBounds? panel = null;
        AndroidTreeNode? panelNode = null;
        var titles = was.Select(node => node.PaneTitle).Where(title => !string.IsNullOrWhiteSpace(title)).ToHashSet();
        if (now.FirstOrDefault(node => node.VisibleToUser && !string.IsNullOrWhiteSpace(node.PaneTitle) &&
            !titles.Contains(node.PaneTitle)) is { } titled)
        {
            (panel, panelNode) = (Clip(titled.Bounds, window), titled);
            signals.Add($"a node with the pane title \"{Clean(titled.PaneTitle)}\" appeared (observation from the tree)");
        }
        // Android has two declarations for this: the node's dismissable flag, and the dismiss action, which a drawer or a
        // sheet can offer without the flag.
        var dismissable = was.Where(Dismisses).Select(Identity).ToHashSet();
        if (now.FirstOrDefault(node => node.VisibleToUser && Dismisses(node) && !dismissable.Contains(Identity(node))) is { } dismiss)
        {
            if (panel is null)
            {
                (panel, panelNode) = (Clip(dismiss.Bounds, window), dismiss);
            }
            signals.Add(dismiss.Dismissable ?
                $"a node Android reports as dismissable appeared, {Kind(dismiss)} (observation from the tree)" :
                $"a node that offers Android's dismiss action appeared, {Kind(dismiss)} (observation from the tree)");
        }
        var children = now.Where(node => node.Parent is not null).ToLookup(node => node.Parent!.Value);
        var addedIds = added.Select(node => node.Index).ToHashSet();
        foreach (var layer in added.Where(node => Percent(node.Bounds, content) >= CoverPercent).OrderBy(node => node.Index))
        {
            var inner = Below(layer, children).Where(node => addedIds.Contains(node.Index) && node.VisibleToUser &&
                Percent(node.Bounds, content) is > 0 and < PanelPercent).OrderByDescending(node => Area(node.Bounds)).FirstOrDefault();
            if (inner is not null)
            {
                if (panel is null)
                {
                    (panel, panelNode) = (Clip(inner.Bounds, window), inner);
                }
                signals.Add($"a new {Kind(layer)} covering {Percent(layer.Bounds, content)}% of the screen appeared, holding a new " +
                    $"{Kind(inner)} over {Percent(inner.Bounds, content)}% of it (observation from the tree)");
                break;
            }
        }
        if (panel is null && stateChange is not null && OverStayed(now, addedIds) is { } branch)
        {
            (panel, panelNode) = (Clip(branch.Root.Bounds, window), branch.Root);
            signals.Add($"the app reported a window state change in its own window after the tap (observation from event {stateChange.Index})");
            signals.Add($"a new {Kind(branch.Root)} over {Percent(branch.Root.Bounds, content)}% of the screen appeared, drawn over " +
                $"the {Kind(branch.Parent)}'s content that stayed in the tree (observation from the tree)");
        }
        if (panel is null && stateChange is null && OverStayed(now, addedIds) is { } covering &&
            CoveredControl(was, now, addedIds, covering.Root) is { } hidden)
        {
            (panel, panelNode) = (Clip(covering.Root.Bounds, window), covering.Root);
            signals.Add($"a new {Kind(covering.Root)} over {Percent(covering.Root.Bounds, content)}% of the screen appeared, drawn over " +
                $"the {Kind(hidden)}{Label(hidden)} that stayed in the tree, a control a person could act on, and covering it wholly " +
                "(observation from the tree)");
        }
        if (panel is null && added.Count > 0)
        {
            var union = added.Select(node => node.Bounds).Aggregate((a, b) =>
                new AndroidNodeBounds(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom)));
            if (Percent(union, content) is > 0 and < PanelPercent)
            {
                panel = Clip(union, window);
            }
        }
        int? darkened = null;
        if (panel is { } area && before.HasScreenCoordinates && after.HasScreenCoordinates &&
            before.Frame is { } old && after.Frame is { } next && Darker(old, next, window, area, before.Occluders.Concat(after.Occluders).ToArray()) is { } percent)
        {
            darkened = percent;
            signals.Add($"the picture outside it was evenly about {percent}% darker than before the tap (measurement from the pictures)");
        }
        if (signals.Count == 0 || panel is null)
        {
            return new(AndroidScreenRelation.None, []);
        }
        foreach (var named in added.Where(node => node.ClassName is { } name &&
            (name.Contains("Dialog", StringComparison.Ordinal) || name.Contains("BottomSheet", StringComparison.Ordinal))).Take(1))
        {
            signals.Add($"its class name, {named.ClassName}, names a dialog or bottom sheet (declaration)");
        }
        var behind = now.Count(node => node.VisibleToUser && node.ImportantForAccessibility && !addedIds.Contains(node.Index) &&
            !Inside(node.Bounds, panel) && !AndroidInteractionInventory.Contains(node.Bounds, panel));
        return new(AndroidScreenRelation.Overlay, signals)
        {
            Panel = panel, PanelNode = panelNode is null ? null : AndroidScrollContainers.TargetOf(now, panelNode.Index),
            Darkened = darkened, BehindInTree = behind
        };
    }

    /// <summary>
    /// A panel a mapping step opened inside the app's window rather than scrolling, such as a dropdown's list, or null
    /// (stage 3a). Two general rules, neither naming an app or a toolkit. First, the change is an overlay by the rules of
    /// <see cref="Classify"/>, with a panel that is not part of the container's content: its node, or with none, every
    /// new node in its area, lies outside the container. Second, over the container, as for web content the app's
    /// tree holds as the container's own: a new visible node whose class name names a dialog (declaration), wherever it
    /// is in the tree, or a panel node <see cref="Classify"/> found that is part of the container's content, lying whole
    /// inside the container's area and
    /// more than <paramref name="reach"/> from each of its edges along <paramref name="axis"/>, the way its content
    /// scrolls, or along both ways when that is not known, so no scroll of that size could have brought it in.
    /// The second rule is off when <paramref name="reach"/> is null, as when how far the step moved the content is not
    /// known. Returns the panel's area, the node it is known again by, which is the node it was recognised by or, with
    /// none, the largest new node in its area, and the reasons.
    /// </summary>
    internal static (AndroidNodeBounds Panel, AndroidTreeNode Key, IReadOnlyList<string> Signals)? Opened(AndroidInteractionSnapshot before,
        AndroidInteractionSnapshot after, AndroidScrollTarget container, int? reach, AndroidAccessibilityEvent? stateChange,
        AndroidScrollAxis? axis = null)
    {
        if (after.PackageName != before.PackageName || after.App.Window.Id != before.App.Window.Id || Partial(before) || Partial(after))
        {
            return null;
        }
        var was = before.App.Items?.Nodes ?? [];
        var now = after.App.Items?.Nodes ?? [];
        var holder = AndroidScrollContainers.Locate(now, container, exactBounds: false);
        var byIndex = now.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        bool Within(AndroidTreeNode node)
        {
            for (int? up = node.Index; up is { } at && byIndex.TryGetValue(at, out var step); up = step.Parent)
            {
                if (holder is not null && at == holder.Index)
                {
                    return true;
                }
            }
            return false;
        }
        bool Deep(AndroidNodeBounds bounds, int far) => holder is { Bounds: var box } &&
            bounds.Left >= box.Left && bounds.Right <= box.Right && bounds.Top >= box.Top && bounds.Bottom <= box.Bottom &&
            (axis == AndroidScrollAxis.Vertical || bounds.Left - box.Left > far && box.Right - bounds.Right > far) &&
            (axis == AndroidScrollAxis.Horizontal || bounds.Top - box.Top > far && box.Bottom - bounds.Bottom > far);
        var added = Added(was, now);
        var arrival = Classify(before, after, null, stateChange);
        if (arrival is { Relation: AndroidScreenRelation.Overlay, Panel: { } panel })
        {
            var node = arrival.PanelNode is { } named ? AndroidScrollContainers.Locate(now, named) : null;
            var inPanel = added.Where(entry => entry.VisibleToUser && Inside(entry.Bounds, panel)).ToArray();
            var inside = node is not null ? Within(node) : inPanel.Any(Within);
            if (!inside && (node ?? inPanel.OrderByDescending(entry => Area(entry.Bounds)).FirstOrDefault()) is { } key)
            {
                return (panel, key, arrival.Signals);
            }
            if (reach is { } far && node is not null && Deep(node.Bounds, far))
            {
                return (panel, node, [.. arrival.Signals,
                    $"it lies inside the container, more than {far} pixels from its edges, further than the step moved the content (measurement from the tree)"]);
            }
        }
        if (reach is not { } limit || holder is null)
        {
            return null;
        }
        if (added.Where(node => node.VisibleToUser && node.ClassName is { } name && name.Contains("Dialog", StringComparison.Ordinal) &&
            Deep(node.Bounds, limit)).OrderBy(node => node.Depth).FirstOrDefault() is { } dialog)
        {
            return (dialog.Bounds, dialog, [
                $"a new {Kind(dialog)} appeared, whose class name names a dialog (declaration)",
                $"it lies over the container, more than {limit} pixels from its edges, further than the step moved the content (measurement from the tree)"]);
        }
        return null;
    }

    private const int DismissAction = 0x00100000;
    private const int PaneAppeared = 0x10;
    private const int PaneDisappeared = 0x20;

    private static bool Dismisses(AndroidTreeNode node) => node.Dismissable || node.Actions.Any(action => action.Id == DismissAction);

    /// <summary>
    /// The app's report, after the tap, that the state of its own window changed, as Android sends when a drawer opens or a
    /// pane appears: a window state change from the app's package in the window under test, not one saying a pane
    /// closed, and not one from a pane of the tree before the tap that is still there, which Android sends for any state
    /// change of a view with a pane title, such as its losing keyboard focus. Null when there was none.
    /// </summary>
    internal static AndroidAccessibilityEvent? StateChange(AndroidInteractionSnapshot before, IEnumerable<AndroidAccessibilityEvent> events)
    {
        var panes = (before.App.Items?.Nodes ?? []).Where(node => !string.IsNullOrWhiteSpace(node.PaneTitle))
            .Select(node => (node.ClassName, node.Bounds, node.PaneTitle)).ToHashSet();
        return events.FirstOrDefault(entry => entry.EventTypeName == AndroidAccessibilityRecords.WindowStateChangedName &&
            entry.PackageName == before.PackageName && entry.WindowId == before.App.Window.Id &&
            (entry.ContentChangeTypes & PaneDisappeared) == 0 &&
            !((entry.ContentChangeTypes & PaneAppeared) == 0 && entry.Source is { PaneTitle: { Length: > 0 } title } source &&
                panes.Contains((source.ClassName, source.Bounds, title))));
    }

    /// <summary>
    /// The largest new branch drawn over content that stayed: a new node, visible, whose parent was in the tree before,
    /// over a sibling that was also there before, is still visible, overlaps it and is drawn before it, so under it.
    /// Android draws a parent's children in their drawing order. A new node beside the content, as one added at the end
    /// of a column, is not over it. A branch holds at least one node below its root: a lone new node, such as a button
    /// that took another's place, is a control that changed, not a panel, whatever it is drawn over. Null when there is
    /// none.
    /// </summary>
    private static (AndroidTreeNode Root, AndroidTreeNode Parent)? OverStayed(IReadOnlyList<AndroidTreeNode> now,
        IReadOnlySet<int> addedIds)
    {
        var byIndex = now.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        var holders = now.Where(node => node.Parent is not null).Select(node => node.Parent!.Value).ToHashSet();
        return now.Where(node => node.VisibleToUser && addedIds.Contains(node.Index) && holders.Contains(node.Index) &&
                node.Parent is { } up &&
                !addedIds.Contains(up) && byIndex.ContainsKey(up) &&
                now.Any(sibling => sibling.Parent == up && sibling.VisibleToUser && !addedIds.Contains(sibling.Index) &&
                    (sibling.DrawingOrder < node.DrawingOrder || sibling.DrawingOrder == node.DrawingOrder && sibling.Index < node.Index) &&
                    AndroidInteractionInventory.Intersection(sibling.Bounds, node.Bounds) is not null))
            .OrderByDescending(node => Area(node.Bounds)).Select(node => ((AndroidTreeNode Root, AndroidTreeNode Parent)?)(node, byIndex[node.Parent!.Value]))
            .FirstOrDefault();
    }

    /// <summary>
    /// A control that stayed and that the new branch now covers wholly: a node a person can act on (clickable, long
    /// clickable or focusable), visible, in the tree before the tap with the same class, id, words and bounds, wholly
    /// inside the branch's root, not the root nor one of its ancestors, and in a sibling branch of the root that is drawn
    /// before it, so under it. A panel covers what it was opened over; content that only grew, or a control that changed,
    /// does not hide a control that stayed. Null when there is none.
    /// </summary>
    private static AndroidTreeNode? CoveredControl(IReadOnlyList<AndroidTreeNode> was, IReadOnlyList<AndroidTreeNode> now,
        IReadOnlySet<int> addedIds, AndroidTreeNode root)
    {
        var before = was.Select(Identity).ToHashSet();
        var byIndex = now.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        var r = root.Bounds;
        return now.FirstOrDefault(node => node.VisibleToUser && !addedIds.Contains(node.Index) && before.Contains(Identity(node)) &&
            (node.Clickable || node.LongClickable || node.Focusable) && node.Index != root.Index &&
            node.Bounds.Left >= r.Left && node.Bounds.Right <= r.Right && node.Bounds.Top >= r.Top && node.Bounds.Bottom <= r.Bottom &&
            node.Bounds.Right > node.Bounds.Left && node.Bounds.Bottom > node.Bounds.Top &&
            !IsAncestor(byIndex, node, root) && Under(byIndex, node, root));
    }

    // The node lies in a sibling branch of the root that is drawn before the root, so under it.
    private static bool Under(Dictionary<int, AndroidTreeNode> byIndex, AndroidTreeNode node, AndroidTreeNode root)
    {
        for (AndroidTreeNode? at = node; at is not null; at = at.Parent is { } up && byIndex.TryGetValue(up, out var step) ? step : null)
        {
            if (at.Parent == root.Parent && at.Index != root.Index)
            {
                return at.DrawingOrder < root.DrawingOrder || at.DrawingOrder == root.DrawingOrder && at.Index < root.Index;
            }
        }
        return false;
    }

    private static bool IsAncestor(Dictionary<int, AndroidTreeNode> byIndex, AndroidTreeNode node, AndroidTreeNode of)
    {
        for (int? up = of.Parent; up is { } at && byIndex.TryGetValue(at, out var step); up = step.Parent)
        {
            if (at == node.Index)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The tab that was selected in <paramref name="before"/> and no longer is in <paramref name="after"/>, as the way to put
    /// the selection back, when an input other than a tap on a tab moved it, such as Back on a panel over the tabs (L14).
    /// With no tapped control to start from, the row is found from the trees alone, by the tab rule's own evidence: the one
    /// item selected before, of a kind with another of its kind in the same holder; that holder still in place after; the
    /// item still shown and no longer selected; and one other item of its kind in the holder now selected, which was not
    /// before. Android's selected state is read first, then the checked state of a row of checkable items, as in
    /// <see cref="Tab(AndroidInteractionSnapshot, AndroidInteractionSnapshot, AndroidNavigationControl, IReadOnlyList{AndroidTreeNode}, IReadOnlyList{AndroidTreeNode})"/>.
    /// Null when no row shows that, or when more than one does, as which to put back is not guessed.
    /// </summary>
    internal static AndroidNavigationControl? TabLeft(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after) =>
        before.App.Items?.Nodes is not { } was || after.App.Items?.Nodes is not { } now ? null :
        TabLeft(was, now, entry => entry.Selected) ?? TabLeft(was, now, entry => entry.Checkable && entry.Checked == "checked");

    private static AndroidNavigationControl? TabLeft(IReadOnlyList<AndroidTreeNode> was, IReadOnlyList<AndroidTreeNode> now,
        Func<AndroidTreeNode, bool> on)
    {
        AndroidTreeNode? Once(IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode of) => nodes.Where(entry => entry.VisibleToUser &&
            entry.ClassName == of.ClassName && entry.ViewId == of.ViewId && entry.Text == of.Text &&
            entry.ContentDescription == of.ContentDescription).Take(2).ToArray() is [var only] ? only : null;
        var found = new List<AndroidTreeNode>();
        foreach (var holder in was)
        {
            var row = was.Where(entry => entry.Parent == holder.Index && entry.VisibleToUser).ToArray();
            if (row.Where(on).Take(2).ToArray() is not [var previous] || row.Count(entry => entry.ClassName == previous.ClassName) < 2)
            {
                continue;
            }
            var holderNow = now.FirstOrDefault(entry => entry.ClassName == holder.ClassName && entry.ViewId == holder.ViewId &&
                entry.Bounds == holder.Bounds);
            if (holderNow is null || Once(now, previous) is not { } previousNow || on(previousNow) || previousNow.Parent != holderNow.Index)
            {
                continue;
            }
            var chosen = now.Where(entry => entry.Parent == holderNow.Index && entry.VisibleToUser && entry.ClassName == previous.ClassName &&
                on(entry)).Take(2).ToArray();
            if (chosen is [var selected] && Once(was, selected) is { } selectedBefore && !on(selectedBefore) &&
                selectedBefore.Parent == holder.Index)
            {
                found.Add(previous);
            }
        }
        return found is [var tab] ? new AndroidNavigationControl(Words(tab) ?? Kind(tab), tab.Bounds)
        {
            ClassName = tab.ClassName,
            ViewId = tab.ViewId,
            Text = tab.Text,
            Description = tab.ContentDescription
        } : null;
    }

    /// <summary>
    /// The tab rule, first by Android's selected state, as tab rows report the tab shown, then by its checked state, as a row
    /// of radio buttons or single-choice chips reports the one chosen: such a row used as tabs changes the content beside it
    /// when another is checked, and Android leaves every item of it selected or none.
    /// </summary>
    private static AndroidInWindowArrival? Tab(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after,
        AndroidNavigationControl tapped, IReadOnlyList<AndroidTreeNode> was, IReadOnlyList<AndroidTreeNode> now) =>
        Tab(before, tapped, was, now, entry => entry.Selected, "selected") ??
        Tab(before, tapped, was, now, entry => entry.Checkable && entry.Checked == "checked", "checked");

    private static AndroidInWindowArrival? Tab(AndroidInteractionSnapshot before, AndroidNavigationControl tapped,
        IReadOnlyList<AndroidTreeNode> was, IReadOnlyList<AndroidTreeNode> now, Func<AndroidTreeNode, bool> on, string state)
    {
        if (NodeOf(before, tapped) is not { Parent: { } parent } node || on(node))
        {
            return null;
        }
        var holder = was.FirstOrDefault(entry => entry.Index == parent);
        var chosen = was.Where(entry => entry.Parent == parent && entry.Index != node.Index && entry.ClassName == node.ClassName &&
            on(entry)).Take(2).ToArray();
        if (holder is null || chosen is not [var previous])
        {
            return null;
        }
        AndroidTreeNode? Again(AndroidTreeNode of) => now.Where(entry => entry.VisibleToUser && entry.ClassName == of.ClassName &&
            entry.ViewId == of.ViewId && entry.Text == of.Text && entry.ContentDescription == of.ContentDescription).Take(2).ToArray()
            is [var only] ? only : null;
        var holderNow = now.FirstOrDefault(entry => entry.ClassName == holder.ClassName && entry.ViewId == holder.ViewId &&
            entry.Bounds == holder.Bounds);
        if (Again(node) is not { } nowChosen || !on(nowChosen) || Again(previous) is not { } nowPrevious || on(nowPrevious) ||
            holderNow is null || nowChosen.Parent != holderNow.Index || nowPrevious.Parent != holderNow.Index)
        {
            return null;
        }
        var back = new AndroidNavigationControl(Words(previous) ?? Kind(previous), previous.Bounds)
        {
            ClassName = previous.ClassName,
            ViewId = previous.ViewId,
            Text = previous.Text,
            Description = previous.ContentDescription
        };
        return new(AndroidScreenRelation.Tab,
        [
            $"{Quoted(Words(node)) ?? "the tapped item"} became {state} and {Quoted(back.Label)}, {state} before it, did not stay {state} " +
                "(observation from the trees)",
            $"both are {Kind(node)} items of one {Kind(holder)}, which stayed in place (observation from the trees)"
        ]) { ReturnControl = back };
    }

    /// <summary>
    /// The median darkening outside the panel, as a percentage, when the picture there is uniformly darker after the
    /// tap than before: most sampled points darker by a similar ratio, as a darkening layer drawn over the screen makes them.
    /// Points under <paramref name="above"/>, the windows above the app's, such as the status bar and navigation bar, are
    /// left out, because a layer drawn in the app's window does not darken them. Null when too few points can be compared
    /// or the change is not even. Pixels are phone pixels.
    /// </summary>
    internal static int? Darker(AndroidLivePreviewFrame before, AndroidLivePreviewFrame after, AndroidNodeBounds window,
        AndroidNodeBounds panel, IReadOnlyList<AndroidNodeBounds>? above = null)
    {
        above ??= [];
        if (before.Width != after.Width || before.Height != after.Height || before.Rgb.Length != after.Rgb.Length ||
            before.Rgb.Length != (long)before.Width * before.Height * 3)
        {
            return null;
        }
        var old = before.Rgb.Span;
        var next = after.Rgb.Span;
        var ratios = new List<double>();
        var samples = 0;
        for (var y = Math.Max(0, window.Top) + 8; y < Math.Min(before.Height, window.Bottom) - 8; y += 16)
        {
            for (var x = Math.Max(0, window.Left) + 8; x < Math.Min(before.Width, window.Right) - 8; x += 16)
            {
                if (x >= panel.Left - 16 && x < panel.Right + 16 && y >= panel.Top - 16 && y < panel.Bottom + 16 ||
                    above.Any(other => x >= other.Left && x < other.Right && y >= other.Top && y < other.Bottom))
                {
                    continue;
                }
                var i = (y * before.Width + x) * 3;
                var was = Luma(old[i], old[i + 1], old[i + 2]);
                if (was < 24)
                {
                    continue;
                }
                samples++;
                ratios.Add(Luma(next[i], next[i + 1], next[i + 2]) / was);
            }
        }
        if (samples < 40)
        {
            return null;
        }
        var darker = ratios.Where(ratio => ratio is >= 0.2 and <= 0.85).OrderBy(ratio => ratio).ToArray();
        if (darker.Length < samples * 0.8)
        {
            return null;
        }
        var low = darker[darker.Length / 10];
        var high = darker[darker.Length * 9 / 10];
        if (high - low > 0.25)
        {
            return null;
        }
        return (int)Math.Round((1 - darker[darker.Length / 2]) * 100);

        static double Luma(byte r, byte g, byte b) => 0.299 * r + 0.587 * g + 0.114 * b;
    }

    /// <summary>
    /// A point inside the window and outside the panel, for a tap that tests whether tapping outside closes it, as a
    /// person would try. The point is not on any node that declares a touch action, except what holds the panel, such as
    /// a darkening layer, and is as far as possible from the panel's controls and the screen's. Null when none.
    /// When the tree holds the panel's own node (see <see cref="Holds"/>), only that node and its ancestors are let through,
    /// and the point is not on anything drawn above the panel's branch of the tree, such as an app bar drawn over a
    /// darkening layer, because a tap there reaches that instead of what holds the panel. A node elsewhere in the tree
    /// that covers the panel's place is the screen behind, as a map drawn under a card is, not the panel's layer.
    /// When the tree does not hold it, a node whose box holds the panel is let through as its possible layer, unless it
    /// is a drawing surface or below one (see <see cref="AndroidScreenSignature.Surface"/>): a surface cannot hold the
    /// panel's views, so it is content behind. The point is never on a drawing surface or a node below one, because a
    /// tap there acts on what is drawn, as a map's tap drops a pin or opens a place, whatever the tree says of it.
    /// </summary>
    /// <param name="everyControl">Leaves out nodes that hold the panel too, for a tree read before the panel opened, where
    /// what holds the panel's place is the screen behind, not a layer the panel is drawn on.</param>
    internal static AndroidNodeBounds? OutsidePoint(AndroidInteractionSnapshot snapshot, AndroidNodeBounds panel, bool everyControl = false)
    {
        var window = snapshot.App.Window.Bounds;
        var nodes = snapshot.App.Items?.Nodes ?? [];
        var above = DrawnAbove(nodes, window, panel);
        var drawn = Drawn(nodes);
        var own = Own(nodes, window, panel) is not null;
        bool Exempt(AndroidTreeNode node) => !everyControl && (own ? Holds(nodes, window, panel, node.Index) :
            AndroidInteractionInventory.Contains(node.Bounds, panel) && !drawn.Contains(node.Index));
        var actionable = nodes.Where(node => node.VisibleToUser &&
            (node.Clickable || node.LongClickable || node.Checkable || node.Editable || node.ContextClickable ||
                node.Actions.Any(action => action.Id is 16 or 32)) && !Exempt(node)).Select(node => node.Bounds).ToArray();
        var surfaces = nodes.Where(node => node.VisibleToUser && drawn.Contains(node.Index)).Select(node => node.Bounds).ToArray();
        var covered = snapshot.Occluders;
        (int X, int Y, double Gap)? best = null;
        for (var y = window.Top + 48; y < window.Bottom - 48; y += 24)
        {
            for (var x = window.Left + 32; x < window.Right - 32; x += 24)
            {
                if (x >= panel.Left - 48 && x < panel.Right + 48 && y >= panel.Top - 48 && y < panel.Bottom + 48 ||
                    actionable.Any(box => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom) ||
                    covered.Any(box => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom) ||
                    above.Any(box => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom) ||
                    surfaces.Any(box => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom))
                {
                    continue;
                }
                var gap = actionable.Append(panel).Min(box => Distance(x, y, box));
                if (best is null || gap > best.Value.Gap)
                {
                    best = (x, y, gap);
                }
            }
        }
        return best is { } point ? new(point.X - 1, point.Y - 1, point.X + 2, point.Y + 2) : null;

        static double Distance(int x, int y, AndroidNodeBounds box)
        {
            var dx = Math.Max(0, Math.Max(box.Left - x, x - box.Right));
            var dy = Math.Max(0, Math.Max(box.Top - y, y - box.Bottom));
            return Math.Sqrt((double)dx * dx + (double)dy * dy);
        }
    }

    /// <summary>
    /// A point on the backdrop the model read beside the panel, for the tap outside it (Rule A, part A2), as a small box, or
    /// null when the reading shows no backdrop or no point on one is clear. The backdrop takes any touch on it, so the
    /// controls the tree shows behind it are no obstacle; the point is kept at least 48 pixels from the panel, off every
    /// drawing area the model read on the backdrop or a layer above it, and off every drawing surface the tree shows on
    /// top. A drawing area under the backdrop, such as a map it dims, is covered by it, but a point clear of every drawing
    /// area is preferred; then the point as deep inside the backdrop's visible part as it can be, away from its edges and
    /// the layers above it. Model inference, checked against the tree for drawing surfaces, which a tap must never reach.
    /// </summary>
    internal static AndroidNodeBounds? BackdropPoint(AndroidPlaceReading reading, IReadOnlyList<AndroidTreeNode> nodes,
        AndroidNodeBounds window, AndroidNodeBounds panel)
    {
        var at = reading.Layers.ToList().FindIndex(layer => layer.Kind == "backdrop");
        if (at < 0)
        {
            return null;
        }
        var backdrop = Box(reading.PhoneBox(reading.Layers[at].Box));
        var above = reading.Layers.Take(at).Select(layer => Box(reading.PhoneBox(layer.Box))).Append(panel).ToArray();
        // Drawing areas are numbered by layer from 1 at the top, 0 for the content under every layer.
        var onTop = reading.DrawingAreas.Where(area => area.On >= 1 && area.On <= at + 1).Select(area => Box(reading.PhoneBox(area.Box))).ToArray();
        var under = reading.DrawingAreas.Select(area => Box(reading.PhoneBox(area.Box))).ToArray();
        (int X, int Y, bool Clear, double Depth)? best = null;
        for (var y = window.Top + 48; y < window.Bottom - 48; y += 24)
        {
            for (var x = window.Left + 32; x < window.Right - 32; x += 24)
            {
                if (x >= panel.Left - 48 && x < panel.Right + 48 && y >= panel.Top - 48 && y < panel.Bottom + 48 ||
                    reading.At(x, y) is not { Layer.Kind: "backdrop", Outside: false } ||
                    onTop.Any(box => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom) ||
                    AndroidInteractionExploration.DrawnAt(nodes, x, y))
                {
                    continue;
                }
                var depth = Math.Min(Math.Min(x - backdrop.Left, backdrop.Right - x), Math.Min(y - backdrop.Top, backdrop.Bottom - y));
                foreach (var box in above)
                {
                    var dx = Math.Max(0, Math.Max(box.Left - x, x - box.Right));
                    var dy = Math.Max(0, Math.Max(box.Top - y, y - box.Bottom));
                    depth = Math.Min(depth, (int)Math.Sqrt((double)dx * dx + (double)dy * dy));
                }
                var clear = !under.Any(box => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom);
                if (best is null || clear && !best.Value.Clear || clear == best.Value.Clear && depth > best.Value.Depth)
                {
                    best = (x, y, clear, depth);
                }
            }
        }
        return best is { } point ? new(point.X - 1, point.Y - 1, point.X + 2, point.Y + 2) : null;

        static AndroidNodeBounds Box((int Left, int Top, int Right, int Bottom) box) => new(box.Left, box.Top, box.Right, box.Bottom);
    }

    /// <summary>
    /// The areas of the nodes drawn above the branch of the tree that holds the panel: at each node from the panel up to the
    /// root, its later-drawn siblings. Android sends a touch to the child drawn last that holds the point first, so a tap in
    /// one of these areas reaches it, not the panel's layer. Empty when no node has the panel's bounds, to within a pixel
    /// at each edge (see <see cref="Holds"/>).
    /// </summary>
    internal static IReadOnlyList<AndroidNodeBounds> DrawnAbove(IReadOnlyList<AndroidTreeNode> nodes, AndroidNodeBounds window,
        AndroidNodeBounds panel)
    {
        if (Own(nodes, window, panel) is not { } own)
        {
            return [];
        }
        var byIndex = nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        var areas = new List<AndroidNodeBounds>();
        var seen = new HashSet<int>();
        for (var child = own; child.Parent is { } up && seen.Add(child.Index) && byIndex.TryGetValue(up, out var parent); child = parent)
        {
            foreach (var sibling in nodes.Where(node => node.Parent == up && node.Index != child.Index && node.VisibleToUser &&
                (node.DrawingOrder > child.DrawingOrder || node.DrawingOrder == child.DrawingOrder && node.Index > child.Index)))
            {
                if (AndroidInteractionInventory.Intersection(sibling.Bounds, window) is { } area)
                {
                    areas.Add(area);
                }
            }
        }
        return areas;
    }

    /// <summary>
    /// Whether the node holds the panel in the tree: it is the panel's own node or one of its ancestors, such as the
    /// darkening layer the panel is drawn on. The panel's own node is the first with the panel's bounds, or failing that
    /// the first within a pixel of them at each edge, as a panel stored at its first visit can be found a pixel off at a
    /// later one when its layout rounds differently. False when no node has the panel's bounds.
    /// </summary>
    internal static bool Holds(IReadOnlyList<AndroidTreeNode> nodes, AndroidNodeBounds window, AndroidNodeBounds panel, int index)
    {
        if (Own(nodes, window, panel) is not { } own)
        {
            return false;
        }
        var byIndex = nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        var seen = new HashSet<int>();
        for (int? at = own.Index; at is { } here && seen.Add(here); at = byIndex.TryGetValue(here, out var node) ? node.Parent : null)
        {
            if (here == index)
            {
                return true;
            }
        }
        return false;
    }

    private static AndroidTreeNode? Own(IReadOnlyList<AndroidTreeNode> nodes, AndroidNodeBounds window, AndroidNodeBounds panel)
    {
        AndroidNodeBounds Shown(AndroidTreeNode node) => AndroidInteractionInventory.Intersection(node.Bounds, window) ?? node.Bounds;
        return nodes.FirstOrDefault(node => node.VisibleToUser && Shown(node) == panel) ??
            nodes.FirstOrDefault(node => node.VisibleToUser && Shown(node) is var box &&
                Math.Abs(box.Left - panel.Left) <= 1 && Math.Abs(box.Top - panel.Top) <= 1 &&
                Math.Abs(box.Right - panel.Right) <= 1 && Math.Abs(box.Bottom - panel.Bottom) <= 1);
    }

    /// <summary>
    /// The indices of the nodes that are drawing surfaces or below one (see <see cref="AndroidScreenSignature.Surface"/>):
    /// what a tap there reaches is what the app draws, as a map or a chart, not a view of its own.
    /// </summary>
    internal static IReadOnlySet<int> Drawn(IReadOnlyList<AndroidTreeNode> nodes)
    {
        var byIndex = new Dictionary<int, AndroidTreeNode>();
        foreach (var node in nodes)
        {
            byIndex.TryAdd(node.Index, node);
        }
        var drawn = new HashSet<int>();
        foreach (var node in nodes)
        {
            var seen = new HashSet<int>();
            for (AndroidTreeNode? at = node; at is not null && seen.Add(at.Index);
                at = at.Parent is { } up && byIndex.TryGetValue(up, out var parent) ? parent : null)
            {
                if (AndroidScreenSignature.Surface(at))
                {
                    drawn.Add(node.Index);
                    break;
                }
            }
        }
        return drawn;
    }

    /// <summary>
    /// Whether the later tree kept every node of the earlier one, by class and view id, and only added nodes, as content
    /// that grows in place does; navigation replaces content. Nodes inside the moving areas are left out.
    /// </summary>
    internal static bool Grew(AndroidInteractionSnapshot before, AndroidInteractionSnapshot after, IReadOnlyList<AndroidNodeBounds> moving)
    {
        var was = AndroidScreenSignature.Of(before.App, before.PackageName, before.Tree.Windows).Kept(moving);
        var now = AndroidScreenSignature.Of(after.App, after.PackageName, after.Tree.Windows).Kept(moving);
        var left = now.GroupBy(node => (node.ClassName, node.ViewId)).ToDictionary(group => group.Key, group => group.Count());
        foreach (var node in was)
        {
            if (!left.TryGetValue((node.ClassName, node.ViewId), out var count) || count == 0)
            {
                return false;
            }
            left[(node.ClassName, node.ViewId)] = count - 1;
        }
        return now.Count > was.Count;
    }

    /// <summary>Whether a box's centre lies inside the panel.</summary>
    internal static bool Inside(AndroidNodeBounds box, AndroidNodeBounds panel)
    {
        var (x, y) = ((box.Left + box.Right) / 2, (box.Top + box.Bottom) / 2);
        return x >= panel.Left && x < panel.Right && y >= panel.Top && y < panel.Bottom;
    }

    /// <summary>The nodes of the later tree with no match in the earlier one, by class, view id, text, description and bounds.</summary>
    internal static IReadOnlyList<AndroidTreeNode> Added(IReadOnlyList<AndroidTreeNode> was, IReadOnlyList<AndroidTreeNode> now)
    {
        var left = was.GroupBy(Identity).ToDictionary(group => group.Key, group => group.Count());
        var added = new List<AndroidTreeNode>();
        foreach (var node in now)
        {
            var key = Identity(node);
            if (left.TryGetValue(key, out var count) && count > 0)
            {
                left[key] = count - 1;
            }
            else
            {
                added.Add(node);
            }
        }
        return added;
    }

    private static (string?, string?, string?, string?, AndroidNodeBounds) Identity(AndroidTreeNode node) =>
        (node.ClassName, node.ViewId, node.Text, node.ContentDescription, node.Bounds);

    private static IEnumerable<AndroidTreeNode> Below(AndroidTreeNode node, ILookup<int, AndroidTreeNode> children)
    {
        foreach (var child in children[node.Index])
        {
            yield return child;
            foreach (var deeper in Below(child, children))
            {
                yield return deeper;
            }
        }
    }

    private static bool Partial(AndroidInteractionSnapshot snapshot) =>
        snapshot.App.Items is not { } items || items.Truncated || items.MissingChildren > 0 || snapshot.Tree.EarlierUpdateMissing;

    private static long Area(AndroidNodeBounds box) => Math.Max(0L, box.Right - box.Left) * Math.Max(0L, box.Bottom - box.Top);

    private static int Percent(AndroidNodeBounds box, AndroidNodeBounds window) =>
        Area(window) == 0 || AndroidInteractionInventory.Intersection(box, window) is not { } shown ? 0 :
            (int)(Area(shown) * 100 / Area(window));

    private static AndroidNodeBounds Clip(AndroidNodeBounds box, AndroidNodeBounds window) =>
        AndroidInteractionInventory.Intersection(box, window) ?? box;

    private static string Kind(AndroidTreeNode node) =>
        node.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "node";

    private static string? Words(AndroidTreeNode node) => Clean(node.Text) ?? Clean(node.ContentDescription);

    private static string Label(AndroidTreeNode node) =>
        Quoted(Words(node)) is { } words ? " " + words :
        node.ViewId is { Length: > 0 } id ? $" ({id[(id.LastIndexOf('/') + 1)..]})" : "";

    private static string? Quoted(string? text) => text is null ? null : $"\"{text}\"";

    private static string? Clean(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
