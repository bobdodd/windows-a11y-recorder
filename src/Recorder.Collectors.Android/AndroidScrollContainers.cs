using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>An accessibility action the companion can send to a node (protocol 13).</summary>
internal enum AndroidScrollAction { Forward, Backward, Down, Up, Left, Right, ShowOnScreen }

/// <summary>Which way a container's content moves, as far as the tree shows it.</summary>
internal enum AndroidScrollAxis { Unknown, Vertical, Horizontal, Both }

/// <summary>
/// A node the companion can find again: the child positions from its
/// window's root, and the class, view id and bounds it must still have.
/// </summary>
internal sealed record AndroidScrollTarget(IReadOnlyList<int> Path, string? ClassName, string? ViewId, AndroidNodeBounds Bounds);

/// <summary>
/// A node that scrolls or offers scroll actions (stage 3, step 1 of
/// docs/architecture/android-screen-understanding-plan.md).
/// </summary>
/// <param name="Node">Its place in the window's list.</param>
/// <param name="Parent">The place of the nearest container it is inside, or null for one inside none.</param>
/// <param name="Main">True for the screen's main vertical container, mapped first.</param>
/// <param name="Actions">The scroll actions it offers.</param>
/// <param name="Rows">The collection's row count where Android gives one; reported, never taken as the end.</param>
internal sealed record AndroidScrollContainer(
    int Node, AndroidScrollTarget Target, AndroidScrollAxis Axis, int? Parent, bool Main,
    IReadOnlyList<AndroidScrollAction> Actions, bool MarkedScrollable, int? Rows, int? Columns)
{
    /// <summary>The action that steps forward along the container's axis, preferring the plain forward action.</summary>
    public AndroidScrollAction? Forward => Actions.Contains(AndroidScrollAction.Forward) ? AndroidScrollAction.Forward :
        Axis == AndroidScrollAxis.Horizontal && Actions.Contains(AndroidScrollAction.Right) ? AndroidScrollAction.Right :
        Actions.Contains(AndroidScrollAction.Down) ? AndroidScrollAction.Down :
        Actions.Contains(AndroidScrollAction.Right) ? AndroidScrollAction.Right : null;

    /// <summary>The action that steps back along the container's axis.</summary>
    public AndroidScrollAction? Backward => Actions.Contains(AndroidScrollAction.Backward) ? AndroidScrollAction.Backward :
        Axis == AndroidScrollAxis.Horizontal && Actions.Contains(AndroidScrollAction.Left) ? AndroidScrollAction.Left :
        Actions.Contains(AndroidScrollAction.Up) ? AndroidScrollAction.Up :
        Actions.Contains(AndroidScrollAction.Left) ? AndroidScrollAction.Left : null;
}

internal static class AndroidScrollContainers
{
    internal const int ScrollForwardId = 4096;
    internal const int ScrollBackwardId = 8192;
    internal const int ShowOnScreenId = 16908342;
    internal const int ScrollToPositionId = 16908343;
    internal const int ScrollUpId = 16908344;
    internal const int ScrollLeftId = 16908345;
    internal const int ScrollDownId = 16908346;
    internal const int ScrollRightId = 16908347;

    private static readonly Dictionary<int, AndroidScrollAction> ScrollActions = new()
    {
        [ScrollForwardId] = AndroidScrollAction.Forward, [ScrollBackwardId] = AndroidScrollAction.Backward,
        [ScrollUpId] = AndroidScrollAction.Up, [ScrollDownId] = AndroidScrollAction.Down,
        [ScrollLeftId] = AndroidScrollAction.Left, [ScrollRightId] = AndroidScrollAction.Right,
    };

    /// <summary>
    /// The window's containers, in the window's order: every node on screen
    /// that Android marks scrollable or that offers a scroll action. The main
    /// container is the largest on screen that is inside no other and does not
    /// scroll only sideways; the others are mapped separately. With
    /// <paramref name="within"/>, as a panel drawn over another screen, only
    /// containers in it are counted: the others belong to the screen behind.
    /// With <paramref name="panelNode"/>, the node the panel was recognised
    /// by, a container is in the panel when it is that node or inside it in
    /// the tree, wherever its bounds lie, as a list in a drawer is and the
    /// screen's own list drawn behind the drawer is not. When that node is
    /// not found in the tree, only containers wholly inside the panel's
    /// area are counted; without it, those mostly inside it.
    /// </summary>
    internal static IReadOnlyList<AndroidScrollContainer> Find(IReadOnlyList<AndroidTreeNode> nodes, AndroidNodeBounds? within = null,
        AndroidScrollTarget? panelNode = null, Func<AndroidTreeNode, bool>? leaveOut = null)
    {
        var byIndex = nodes.ToDictionary(node => node.Index);
        var children = Children(nodes);
        var inPanel = within is null || panelNode is null ? null : InPanel(nodes, panelNode, children);
        var found = new List<(AndroidTreeNode Node, AndroidScrollAxis Axis, int? Parent, AndroidScrollAction[] Actions)>();
        var places = new HashSet<int>();
        foreach (var node in nodes.OrderBy(node => node.Index))
        {
            var actions = node.Actions.Select(action => ScrollActions.TryGetValue(action.Id, out var known) ? known : (AndroidScrollAction?)null)
                .OfType<AndroidScrollAction>().Distinct().ToArray();
            if (!Offered(node, actions, within, panelNode, inPanel) || ValueControl(node) is not null || leaveOut?.Invoke(node) == true)
            {
                continue;
            }
            int? parent = null;
            for (var up = node.Parent; up is { } place && byIndex.TryGetValue(place, out var above); up = above.Parent)
            {
                if (places.Contains(place))
                {
                    parent = place;
                    break;
                }
            }
            places.Add(node.Index);
            found.Add((node, AxisOf(node, actions, children, byIndex), parent, actions));
        }
        var main = found.Where(entry => entry.Parent is null && entry.Axis != AndroidScrollAxis.Horizontal)
            .OrderByDescending(entry => Area(entry.Node.Bounds)).ThenBy(entry => entry.Node.Index)
            .Select(entry => (int?)entry.Node.Index).FirstOrDefault();
        return found.Select(entry => new AndroidScrollContainer(entry.Node.Index, TargetOf(nodes, entry.Node.Index, children, byIndex),
            entry.Axis, entry.Parent, entry.Node.Index == main, entry.Actions, entry.Node.Scrollable,
            entry.Node.CollectionInfo is { RowCount: >= 0 } rows ? rows.RowCount : null,
            entry.Node.CollectionInfo is { ColumnCount: >= 0 } columns ? columns.ColumnCount : null)).ToArray();
    }

    /// <summary>
    /// True when the node is one <see cref="Find"/> would count, before value controls are left out: on screen, marked
    /// scrollable or offering a scroll action, and in the panel where there is one.
    /// </summary>
    private static bool Offered(AndroidTreeNode node, AndroidScrollAction[] actions, AndroidNodeBounds? within,
        AndroidScrollTarget? panelNode, HashSet<int>? inPanel) =>
        (node.Scrollable || actions.Length > 0 || node.Actions.Any(action => action.Id == ScrollToPositionId)) &&
        node.VisibleToUser && Area(node.Bounds) > 0 &&
        !(within is { } area && (inPanel is { } panelled ? !panelled.Contains(node.Index) :
            panelNode is not null ? !AndroidInteractionInventory.Contains(area, node.Bounds) :
            Area(Intersect(node.Bounds, area)) * 2 < Area(node.Bounds)));

    /// <summary>The set progress action, by which a control's value is set directly (API 24).</summary>
    internal const int SetProgressId = 16908349;

    /// <summary>
    /// Android's own controls whose scroll actions or scrollable mark set a value rather than move content: a dropdown
    /// (Spinner, and AbsSpinner and Gallery it extends), a number picker, and a seek bar or rating bar (AbsSeekBar).
    /// Matched by the class Android reports for the node, which its own subclasses keep.
    /// </summary>
    private static readonly HashSet<string> ValueClasses = new(StringComparer.Ordinal)
    {
        "android.widget.Spinner", "android.widget.AbsSpinner", "android.widget.Gallery", "android.widget.NumberPicker",
        "android.widget.AbsSeekBar", "android.widget.SeekBar", "android.widget.RatingBar",
    };

    /// <summary>
    /// Why the node is a control that holds a value rather than a container of content, in words, or null when it is not
    /// one: its class is one of Android's value controls, it gives a range (a seek bar, slider or progress), it offers the
    /// set progress action, or it is checkable (a switch, check box or radio button). Scroll actions on such a control
    /// change its value, as a seek bar's move it by a twentieth of its range and a number picker's by one, and a slow drag
    /// on a dropdown can open its list, so none is mapped by scrolling. Each is a fact read from the tree.
    /// </summary>
    internal static string? ValueControl(AndroidTreeNode node)
    {
        if (node.ClassName is { } name && ValueClasses.Contains(name))
        {
            return $"its class is {name}, one of Android's controls that hold a value";
        }
        if (node.RangeInfo is not null)
        {
            return "it gives a range, as a seek bar, slider or progress does";
        }
        if (node.Actions.Any(action => action.Id == SetProgressId))
        {
            return "it offers the set progress action, which sets a value";
        }
        return node.Checkable ? "it is checkable, as a switch, check box or radio button is" : null;
    }

    /// <summary>
    /// The nodes <see cref="Find"/> leaves out because they hold a value, by <see cref="ValueControl"/> or by
    /// <paramref name="leaveOut"/> with <paramref name="learnt"/> as the reason, each with its reason in words.
    /// </summary>
    internal static IReadOnlyList<(AndroidTreeNode Node, string Reason)> LeftOut(IReadOnlyList<AndroidTreeNode> nodes,
        AndroidNodeBounds? within = null, AndroidScrollTarget? panelNode = null, Func<AndroidTreeNode, bool>? leaveOut = null,
        string learnt = "a scroll step changed its value while nothing moved")
    {
        var children = Children(nodes);
        var inPanel = within is null || panelNode is null ? null : InPanel(nodes, panelNode, children);
        var left = new List<(AndroidTreeNode Node, string Reason)>();
        foreach (var node in nodes.OrderBy(node => node.Index))
        {
            var actions = node.Actions.Select(action => ScrollActions.TryGetValue(action.Id, out var known) ? known : (AndroidScrollAction?)null)
                .OfType<AndroidScrollAction>().Distinct().ToArray();
            if (!Offered(node, actions, within, panelNode, inPanel))
            {
                continue;
            }
            if (ValueControl(node) is { } reason)
            {
                left.Add((node, reason));
            }
            else if (leaveOut?.Invoke(node) == true)
            {
                left.Add((node, learnt));
            }
        }
        return left;
    }

    /// <summary>
    /// How many containers the screen has outside the panel: those <see cref="Find"/> leaves out for
    /// <paramref name="within"/> and <paramref name="panelNode"/>, which belong to the screen behind it.
    /// </summary>
    internal static int Behind(IReadOnlyList<AndroidTreeNode> nodes, AndroidNodeBounds? within, AndroidScrollTarget? panelNode) =>
        within is null ? 0 : Find(nodes).Count - Find(nodes, within, panelNode).Count;

    /// <summary>The places of the panel's node and every node under it, or null when the node is not found in the tree.</summary>
    private static HashSet<int>? InPanel(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget panelNode,
        IReadOnlyDictionary<int, List<int>> children)
    {
        if (Locate(nodes, panelNode, exactBounds: false) is not { } root)
        {
            return null;
        }
        var found = new HashSet<int>();
        var stack = new Stack<int>([root.Index]);
        while (stack.TryPop(out var place))
        {
            if (found.Add(place) && children.TryGetValue(place, out var list))
            {
                list.ForEach(stack.Push);
            }
        }
        return found;
    }

    /// <summary>
    /// The branches of the tree drawn over the container, each by its top node's class and view id: at each node from the
    /// container up to the root, its siblings that Android reports as visible, drawn after it and overlapping the
    /// container. Android draws a parent's children in their drawing order, so these are drawn over the container's
    /// content, as a floating bar, a drawer or a sheet is; nodes drawn before it, behind its content, which the content
    /// can cover or uncover as it moves, are not among them, nor is anything inside the container. Empty when the
    /// container is not in the tree.
    /// </summary>
    internal static IReadOnlySet<string> BranchesOver(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget target)
    {
        var branches = new HashSet<string>();
        if (Locate(nodes, target, exactBounds: false) is not { } container)
        {
            return branches;
        }
        var byIndex = nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        var box = container.Bounds;
        var seen = new HashSet<int>();
        for (var child = container; child.Parent is { } up && seen.Add(child.Index) && byIndex.TryGetValue(up, out var parent); child = parent)
        {
            foreach (var sibling in nodes.Where(node => node.Parent == up && node.Index != child.Index && node.VisibleToUser &&
                (node.DrawingOrder > child.DrawingOrder || node.DrawingOrder == child.DrawingOrder && node.Index > child.Index) &&
                AndroidInteractionInventory.Intersection(node.Bounds, box) is not null))
            {
                branches.Add($"{sibling.ClassName}\n{sibling.ViewId}");
            }
        }
        return branches;
    }

    /// <summary>The child positions from the window's root to the node, with what the companion checks before it acts.</summary>
    internal static AndroidScrollTarget TargetOf(IReadOnlyList<AndroidTreeNode> nodes, int index) =>
        TargetOf(nodes, index, Children(nodes), nodes.ToDictionary(node => node.Index));

    private static AndroidScrollTarget TargetOf(IReadOnlyList<AndroidTreeNode> nodes, int index,
        IReadOnlyDictionary<int, List<int>> children, IReadOnlyDictionary<int, AndroidTreeNode> byIndex)
    {
        var node = byIndex[index];
        var path = new List<int>();
        for (var current = node; current.Parent is { } parent && byIndex.ContainsKey(parent); current = byIndex[parent])
        {
            path.Add(children[parent].IndexOf(current.Index));
        }
        path.Reverse();
        return new(path, node.ClassName, node.ViewId, node.Bounds);
    }

    /// <summary>
    /// The node at the target's path, when it still has the target's class,
    /// view id and bounds. Without <paramref name="exactBounds"/>, its bounds
    /// may differ, as a list's do when a bar above it collapses as it scrolls;
    /// the companion still acts only on a node with the bounds it is sent.
    /// When the node at the path is not the target, as when Android lists a
    /// parent's children in another order after a step, the target is the one
    /// node in the window with its class and view id, at the same bounds where
    /// <paramref name="exactBounds"/> asks for them; with no view id, the one
    /// node with its class, at the same depth and the same bounds. The caller
    /// names the node again with <see cref="TargetOf(IReadOnlyList{AndroidTreeNode}, int)"/>,
    /// so the companion is sent its path as it is now.
    /// </summary>
    internal static AndroidTreeNode? Locate(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget target, bool exactBounds = true)
    {
        var children = Children(nodes);
        var node = nodes.FirstOrDefault(node => node.Parent is null);
        foreach (var position in target.Path)
        {
            if (node is null || !children.TryGetValue(node.Index, out var list) || position < 0 || position >= list.Count)
            {
                node = null;
                break;
            }
            var place = list[position];
            node = nodes.FirstOrDefault(candidate => candidate.Index == place);
        }
        return node is not null && Same(node, target) && (!exactBounds || node.Bounds == target.Bounds) ? node : Unique(nodes, target, exactBounds);
    }

    private static bool Same(AndroidTreeNode node, AndroidScrollTarget target) =>
        node.ClassName == target.ClassName && string.IsNullOrEmpty(node.ViewId) == string.IsNullOrEmpty(target.ViewId) &&
        (string.IsNullOrEmpty(target.ViewId) || node.ViewId == target.ViewId);

    /// <summary>
    /// The one node in the window that is the target by its class and view id, or, with no view id, by its class, depth
    /// and bounds; null when there is none or more than one, as a view id can be used more than once in a window.
    /// </summary>
    private static AndroidTreeNode? Unique(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget target, bool exactBounds)
    {
        var byIndex = nodes.ToDictionary(node => node.Index);
        int Depth(AndroidTreeNode node)
        {
            var depth = 0;
            for (var current = node; current.Parent is { } parent && byIndex.TryGetValue(parent, out var up); current = up)
            {
                depth++;
            }
            return depth;
        }
        var named = !string.IsNullOrEmpty(target.ViewId);
        var found = nodes.Where(node => Same(node, target) && (named ? !exactBounds || node.Bounds == target.Bounds :
            node.Bounds == target.Bounds && Depth(node) == target.Path.Count)).Take(2).ToArray();
        return found.Length == 1 ? found[0] : null;
    }

    private static Dictionary<int, List<int>> Children(IReadOnlyList<AndroidTreeNode> nodes)
    {
        var children = new Dictionary<int, List<int>>();
        foreach (var node in nodes.OrderBy(node => node.Index))
        {
            if (node.Parent is { } parent)
            {
                if (!children.TryGetValue(parent, out var list))
                {
                    children[parent] = list = [];
                }
                list.Add(node.Index);
            }
        }
        return children;
    }

    /// <summary>
    /// The axis from the directed scroll actions where Android gives them,
    /// then from the collection's shape, then from how the container's
    /// children are laid out: side by side or one above another.
    /// </summary>
    private static AndroidScrollAxis AxisOf(AndroidTreeNode node, AndroidScrollAction[] actions,
        IReadOnlyDictionary<int, List<int>> children, IReadOnlyDictionary<int, AndroidTreeNode> byIndex)
    {
        var vertical = actions.Contains(AndroidScrollAction.Up) || actions.Contains(AndroidScrollAction.Down);
        var horizontal = actions.Contains(AndroidScrollAction.Left) || actions.Contains(AndroidScrollAction.Right);
        if (vertical || horizontal)
        {
            return vertical && horizontal ? AndroidScrollAxis.Both : vertical ? AndroidScrollAxis.Vertical : AndroidScrollAxis.Horizontal;
        }
        if (node.CollectionInfo is { } collection)
        {
            if (collection.RowCount > 1 && collection.ColumnCount <= 1)
            {
                return AndroidScrollAxis.Vertical;
            }
            if (collection.ColumnCount > 1 && collection.RowCount <= 1)
            {
                return AndroidScrollAxis.Horizontal;
            }
        }
        // A single child, as a scroll view's one content view, is followed down
        // to the first level with more than one child.
        var level = node.Index;
        while (children.TryGetValue(level, out var list) && list.Count == 1)
        {
            level = list[0];
        }
        if (!children.TryGetValue(level, out var items) || items.Count < 2)
        {
            return AndroidScrollAxis.Unknown;
        }
        var boxes = items.Select(item => byIndex[item].Bounds).Where(box => Area(box) > 0).ToArray();
        int across = 0, down = 0;
        for (var i = 1; i < boxes.Length; i++)
        {
            var (before, after) = (boxes[i - 1], boxes[i]);
            if (after.Left >= before.Right - 1 && Overlap(before.Top, before.Bottom, after.Top, after.Bottom))
            {
                across++;
            }
            else if (after.Top >= before.Bottom - 1)
            {
                down++;
            }
        }
        return across > down ? AndroidScrollAxis.Horizontal : down > across ? AndroidScrollAxis.Vertical : AndroidScrollAxis.Unknown;
    }

    private static bool Overlap(int start1, int end1, int start2, int end2) => Math.Min(end1, end2) > Math.Max(start1, start2);

    internal static AndroidNodeBounds Intersect(AndroidNodeBounds a, AndroidNodeBounds b) =>
        new(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top), Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));

    internal static long Area(AndroidNodeBounds box) =>
        Math.Max(0L, box.Right - box.Left) * Math.Max(0L, box.Bottom - box.Top);
}

/// <summary>
/// What the trees before and after a scroll step show inside the container:
/// how far the items found in both moved, and how many items came or went.
/// Android's answer to the action is not part of it.
/// </summary>
/// <param name="Found">False when the container itself could not be found again after the step.</param>
/// <param name="Matched">
/// Items found before and after inside the container whose edges say how far they moved: the same size both times, or
/// whole in one tree and cut by an end of the container in the other, or cut by the same end in both, moved by the edge
/// no end cut. They are matched by Android's item positions where <paramref name="ByPosition"/>, otherwise items with
/// words of their own, unique on both sides.
/// </param>
/// <param name="Agreeing">Matched items that moved by the shift, give or take 2 pixels.</param>
/// <param name="Arrived">
/// Items after the step that were not there before: by Android's item positions where <paramref name="ByPosition"/>,
/// otherwise items with words of their own.
/// </param>
/// <param name="Left">Items before the step that are gone after it, counted the same way.</param>
/// <param name="ByPosition">
/// True when the items were matched by the row and column Android gives each of the container's items, not by their
/// words: words repeat, as in a list whose labels come round again, and a label unique on each side can still be two
/// different items. Then <paramref name="Matched"/> is 0 when no item in view on both sides has an edge that says how far
/// it moved, and the shift is not known.
/// </param>
internal sealed record AndroidScrollMovement(bool Found, int Matched, int Agreeing, int ShiftX, int ShiftY, int Arrived, int Left,
    bool ByPosition = false)
{
    /// <summary>The matched items moved together, by more than a pixel.</summary>
    public bool Shifted => Agreeing > 0 && Agreeing * 2 >= Matched && (Math.Abs(ShiftX) > 1 || Math.Abs(ShiftY) > 1);

    /// <summary>
    /// The tree shows the content moved: the matched items shifted, or, with
    /// no item found on both sides, as after a step of a whole page, new items
    /// appeared. New items beside matched items that stayed put are a change
    /// of content, as a slide show's is, not a scroll.
    /// </summary>
    public bool Moved => Found && (Shifted || (Matched == 0 && Arrived > 0));

    internal static AndroidScrollMovement Compare(IReadOnlyList<AndroidTreeNode> before, IReadOnlyList<AndroidTreeNode> after,
        AndroidScrollTarget container)
    {
        var first = AndroidScrollContainers.Locate(before, container, exactBounds: false);
        var second = AndroidScrollContainers.Locate(after, container, exactBounds: false);
        if (first is null || second is null)
        {
            return new(false, 0, 0, 0, 0, 0, 0);
        }
        var byPosition = Placed(before, first, after, second);
        var earlier = Items(before, first);
        var later = Items(after, second);
        var (arrived, left) = byPosition is { } placed ? (placed.Arrived, placed.Left) :
            (later.Keys.Count(key => !earlier.ContainsKey(key)), earlier.Keys.Count(key => !later.ContainsKey(key)));
        // Where Android's item positions can be trusted, words are never used to pair items, even when no item is in
        // view whole on both sides: a label unique on each side can still be two different items, as in a list whose
        // labels come round again. The shift is then not known, and what came is counted by position.
        var pairs = byPosition?.Pairs ?? Whole(earlier.Where(entry => later.ContainsKey(entry.Key))
            .Select(entry => (Before: entry.Value, After: later[entry.Key])), first, second);
        if (pairs.Length == 0)
        {
            return new(true, 0, 0, 0, 0, arrived, left, byPosition is not null);
        }
        var shiftX = Median(pairs.Select(pair => pair.ShiftX));
        var shiftY = Median(pairs.Select(pair => pair.ShiftY));
        var agreeing = pairs.Count(pair => Math.Abs(pair.ShiftX - shiftX) <= 2 && Math.Abs(pair.ShiftY - shiftY) <= 2);
        return new(true, pairs.Length, agreeing, shiftX, shiftY, arrived, left, byPosition is not null);
    }

    /// <summary>
    /// The shift every item that moved with the content of the container agrees on, to within 2 pixels each way, with
    /// drawn content left out (see <see cref="AndroidInWindow.Drawn"/>), as a map in the container moves as its app draws
    /// it, not with the content. Items are paired as <see cref="Compare"/> pairs them, and an item counts as moved when it
    /// is more than a pixel from where it was. Null when the container is not found on both sides, no item moved, or the
    /// items that moved do not agree.
    /// </summary>
    internal static (int ShiftX, int ShiftY, int Moved)? Uniform(IReadOnlyList<AndroidTreeNode> before, IReadOnlyList<AndroidTreeNode> after,
        AndroidScrollTarget container)
    {
        if (AndroidScrollContainers.Locate(before, container, exactBounds: false) is not { } first ||
            AndroidScrollContainers.Locate(after, container, exactBounds: false) is not { } second)
        {
            return null;
        }
        var (drawnBefore, drawnAfter) = (AndroidInWindow.Drawn(before), AndroidInWindow.Drawn(after));
        var later = Items(after, second);
        var pairs = Placed(before, first, after, second)?.Pairs ?? Whole(Items(before, first)
            .Where(entry => later.ContainsKey(entry.Key)).Select(entry => (Before: entry.Value, After: later[entry.Key])), first, second);
        var moved = pairs.Where(pair => !drawnBefore.Contains(pair.Before.Index) && !drawnAfter.Contains(pair.After.Index) &&
            (Math.Abs(pair.ShiftX) > 1 || Math.Abs(pair.ShiftY) > 1)).ToArray();
        if (moved.Length == 0)
        {
            return null;
        }
        var (shiftX, shiftY) = (Median(moved.Select(pair => pair.ShiftX)), Median(moved.Select(pair => pair.ShiftY)));
        return moved.All(pair => Math.Abs(pair.ShiftX - shiftX) <= 2 && Math.Abs(pair.ShiftY - shiftY) <= 2) ?
            (shiftX, shiftY, moved.Length) : null;
    }

    /// <summary>
    /// Where a step that moved the content left the container's items, by their bounds after it: those that moved whole
    /// with the content, every edge by the shift most of the items paired agree on, and those that did not, as a map
    /// behind a panel that slides, which a finger on it does not move. An item left where it was did not move with the
    /// content, and nor did one whose edges moved by different amounts: a view that touches the container's edge and
    /// changed size, as a map a panel slides over shrinks, is not told by its bounds alone from an item the edge cuts
    /// off, so its move, measured from its other edge, is no sign that a finger on it moves the content. Null when the
    /// step did not shift the items, or the container is not found on both sides. Items are paired as
    /// <see cref="Compare"/> pairs them.
    /// </summary>
    internal static (IReadOnlyList<AndroidNodeBounds> Moved, IReadOnlyList<AndroidNodeBounds> Stayed)? Parts(
        IReadOnlyList<AndroidTreeNode> before, IReadOnlyList<AndroidTreeNode> after, AndroidScrollTarget container)
    {
        if (Split(before, after, container) is not { } split)
        {
            return null;
        }
        var (shiftX, shiftY) = (split.Movement.ShiftX, split.Movement.ShiftY);
        bool Whole((AndroidTreeNode Before, AndroidTreeNode After) pair)
        {
            var (was, now) = (pair.Before.Bounds, pair.After.Bounds);
            return Math.Abs(now.Left - was.Left - shiftX) <= 2 && Math.Abs(now.Right - was.Right - shiftX) <= 2 &&
                Math.Abs(now.Top - was.Top - shiftY) <= 2 && Math.Abs(now.Bottom - was.Bottom - shiftY) <= 2;
        }
        return ([.. split.Moved.Where(Whole).Select(pair => pair.After.Bounds)],
            [.. split.Stayed.Select(node => node.Bounds), .. split.Moved.Where(pair => !Whole(pair)).Select(pair => pair.After.Bounds)]);
    }

    /// <summary>
    /// The items of <see cref="Parts"/>: each that moved with the content, before and after, and each left where it was,
    /// after; with the movement. Null when the step did not shift the items, or the container is not found on both sides.
    /// </summary>
    internal static (IReadOnlyList<(AndroidTreeNode Before, AndroidTreeNode After)> Moved, IReadOnlyList<AndroidTreeNode> Stayed,
        AndroidScrollMovement Movement)? Split(IReadOnlyList<AndroidTreeNode> before, IReadOnlyList<AndroidTreeNode> after,
        AndroidScrollTarget container)
    {
        var movement = Compare(before, after, container);
        if (!movement.Shifted)
        {
            return null;
        }
        var first = AndroidScrollContainers.Locate(before, container, exactBounds: false)!;
        var second = AndroidScrollContainers.Locate(after, container, exactBounds: false)!;
        var later = Items(after, second);
        var pairs = Placed(before, first, after, second)?.Pairs ?? Whole(Items(before, first)
            .Where(entry => later.ContainsKey(entry.Key)).Select(entry => (Before: entry.Value, After: later[entry.Key])), first, second);
        return ([.. pairs.Where(pair => Math.Abs(pair.ShiftX - movement.ShiftX) <= 2 && Math.Abs(pair.ShiftY - movement.ShiftY) <= 2)
                .Select(pair => (pair.Before, pair.After))],
            [.. pairs.Where(pair => Math.Abs(pair.ShiftX) <= 1 && Math.Abs(pair.ShiftY) <= 1).Select(pair => pair.After)], movement);
    }

    /// <summary>
    /// Which of the screen's scroll containers shows its content moved between two trees of the same window, in words:
    /// the container, by its class and view id, up to three of the words of the items that moved with its content, how
    /// far and which way they moved, and where the first of them, the one nearest the start before, whose leading edge
    /// moved with the content, had that edge before and has it now, such as "the content of the ScrollView (view id page)
    /// holding "First", "Second" and "Third" is 300 pixels further down: "First" had its top at y 100 and now has it at
    /// y 400". When every item that moved is cut by an edge of the container, the first item's trailing edge is named,
    /// with why. The container whose items most agree on the shift is named. Null when no container's items moved
    /// together.
    /// </summary>
    internal static string? Described(IReadOnlyList<AndroidTreeNode> before, IReadOnlyList<AndroidTreeNode> after) =>
        Moving(before, after)?.Words;

    /// <summary>
    /// Which of the screen's scroll containers, as found in <paramref name="before"/>, shows its content moved in
    /// <paramref name="after"/>: the container whose items most agree on the shift, among those <paramref name="counted"/>
    /// keeps, with the axis it moved along and <see cref="Described"/>'s words for it. Null when no such container's items
    /// moved together.
    /// </summary>
    internal static AndroidContentMove? Moving(IReadOnlyList<AndroidTreeNode> before, IReadOnlyList<AndroidTreeNode> after,
        Func<AndroidScrollContainer, bool>? counted = null)
    {
        var best = AndroidScrollContainers.Find(before)
            .Where(container => counted?.Invoke(container) ?? true)
            .Select(container => (Container: container, Split: Split(before, after, container.Target)))
            .Where(entry => entry.Split is { Moved.Count: > 0 })
            .OrderByDescending(entry => entry.Split!.Value.Movement.Agreeing)
            .FirstOrDefault();
        if (best.Split is not { } split)
        {
            return null;
        }
        var node = before.First(entry => entry.Index == best.Container.Node);
        var kind = node.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "unnamed container";
        var id = node.ViewId is { Length: > 0 } view ? $" (view id {view[(view.IndexOf('/') + 1)..]})" : "";
        var across = Math.Abs(split.Movement.ShiftX) > Math.Abs(split.Movement.ShiftY);
        var ordered = split.Moved.OrderBy(pair => across ? pair.Before.Bounds.Left : pair.Before.Bounds.Top)
            .ThenBy(pair => across ? pair.Before.Bounds.Top : pair.Before.Bounds.Left).ToArray();
        static string? Words(AndroidTreeNode item) =>
            !string.IsNullOrWhiteSpace(item.Text) ? item.Text.Trim() :
            !string.IsNullOrWhiteSpace(item.ContentDescription) ? item.ContentDescription.Trim() : null;
        var words = ordered.Select(pair => Words(pair.Before)).OfType<string>().Distinct().Take(3).Select(text => $"\"{text}\"").ToArray();
        var holding = words.Length switch
        {
            0 => "",
            1 => $" holding {words[0]}",
            2 => $" holding {words[0]} and {words[1]}",
            _ => $" holding {words[0]}, {words[1]} and {words[2]}",
        };
        var shift = across ? split.Movement.ShiftX : split.Movement.ShiftY;
        var way = across ? shift > 0 ? "right" : "left" : shift > 0 ? "down" : "up";
        // The item the words follow is the first one whose leading edge moved by the shift, as an item seen whole does.
        // An item cut by an edge of the container moved by its other edge, its trailing edge, which is named then, as its
        // leading edge stayed at the container's edge and would show no move.
        static (int Was, int Now) Leading(AndroidTreeNode before, AndroidTreeNode after, bool across) => across ?
            (before.Bounds.Left, after.Bounds.Left) : (before.Bounds.Top, after.Bounds.Top);
        var whole = ordered.FirstOrDefault(pair => Leading(pair.Before, pair.After, across) is var (from, to) && to - from == shift);
        var lead = whole.Before is null ? ordered[0] : whole;
        var named = Words(lead.Before) is { } text ? $"\"{text}\"" : "its first item";
        var trailing = whole.Before is null;
        var edge = across ? trailing ? "right edge at x" : "left edge at x" : trailing ? "bottom at y" : "top at y";
        var (was, now) = !trailing ? Leading(lead.Before, lead.After, across) : across ?
            (lead.Before.Bounds.Right, lead.After.Bounds.Right) : (lead.Before.Bounds.Bottom, lead.After.Bounds.Bottom);
        var cut = trailing ? $" (its {(across ? "left edge" : "top")} is at an edge of the container, where Android cuts an " +
            "item's bounds, so its other edge shows the move)" : "";
        return new(best.Container.Target, across ? AndroidScrollAxis.Horizontal : AndroidScrollAxis.Vertical, shift,
            $"the content of the {kind}{id}{holding} is {Math.Abs(shift)} pixels further {way}: {named} had its {edge} {was} " +
            $"and now has it at {(across ? "x" : "y")} {now}{cut}");
    }

    /// <summary>
    /// The bounds of the container's items that a step's movement check could pair, as <see cref="Compare"/> does: its own
    /// children by the positions Android gives them, where they give any and no two give the same one, and otherwise
    /// the items with words of their own, unique in it. Empty when the container is not found.
    /// </summary>
    internal static IReadOnlyList<AndroidNodeBounds> Pairable(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget container)
    {
        if (AndroidScrollContainers.Locate(nodes, container, exactBounds: false) is not { } found)
        {
            return [];
        }
        return Positions(nodes, found) is { Count: > 0 } placed ? [.. placed.Values.Select(node => node.Bounds)] :
            [.. Items(nodes, found).Values.Select(node => node.Bounds)];
    }

    /// <summary>
    /// The container's items paired by the row and column Android gives each of them, with how many positions came into
    /// view and how many went, or null when the positions cannot be trusted to follow the items: either side has no item
    /// with a position, two items on one side give the same position, or an item at the same position has other words
    /// after than before, as when an app numbers the rows on screen rather than the items. The pairs are only those that can
    /// say how far the content moved (see <see cref="Whole"/>), and may be none, as when a step moved the content by nearly
    /// the container's length. Only the container's own children count; a position belongs to the collection the item is in,
    /// and an item inside one of the container's items belongs to another.
    /// </summary>
    private static ((AndroidTreeNode Before, AndroidTreeNode After, int ShiftX, int ShiftY)[] Pairs, int Arrived, int Left)? Placed(
        IReadOnlyList<AndroidTreeNode> before, AndroidTreeNode first, IReadOnlyList<AndroidTreeNode> after, AndroidTreeNode second)
    {
        if (Positions(before, first) is not { Count: > 0 } earlier || Positions(after, second) is not { Count: > 0 } later)
        {
            return null;
        }
        var pairs = earlier.Where(entry => later.ContainsKey(entry.Key))
            .Select(entry => (Before: entry.Value, After: later[entry.Key])).ToArray();
        if (pairs.Any(pair => Said(pair.Before) is { } said && Said(pair.After) is { } now && said != now))
        {
            return null;
        }
        return (Whole(pairs, first, second), later.Keys.Count(key => !earlier.ContainsKey(key)),
            earlier.Keys.Count(key => !later.ContainsKey(key)));
    }

    /// <summary>
    /// The positions Android gives the container's own items in view, or none when the container is not found, its items
    /// give none, or two give the same one, so the positions cannot say which item is which.
    /// </summary>
    internal static HashSet<(int Row, int Column)> Places(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget container) =>
        AndroidScrollContainers.Locate(nodes, container, exactBounds: false) is { } found && Positions(nodes, found) is { } placed ?
            [.. placed.Keys] : [];

    /// <summary>The container's children in view by their position, or null when two give the same one.</summary>
    private static Dictionary<(int Row, int Column), AndroidTreeNode>? Positions(IReadOnlyList<AndroidTreeNode> nodes,
        AndroidTreeNode container)
    {
        var placed = new Dictionary<(int Row, int Column), AndroidTreeNode>();
        foreach (var node in nodes)
        {
            if (node.Parent == container.Index && node.VisibleToUser && node.CollectionItemInfo is { } place &&
                !placed.TryAdd((place.RowIndex, place.ColumnIndex), node))
            {
                return null;
            }
        }
        return placed;
    }

    // An item's words, or null when it has none of its own, as a card whose words are in its children.
    private static (string?, string?)? Said(AndroidTreeNode node) =>
        string.IsNullOrWhiteSpace(node.Text) && string.IsNullOrWhiteSpace(node.ContentDescription) ? null :
            (node.Text, node.ContentDescription);

    /// <summary>
    /// The pairs that can say how far the content moved, each with that distance across and down. Android gives an
    /// item's bounds cut to what is on the screen, so an item that meets an edge of its container may be cut there. Along
    /// each way, a pair the same size both times moves by its start, unless it meets one end of the container before and
    /// only the opposite end after: then it may be two different cut parts of one item that happen to be the same size,
    /// as the bottom of an item before and its top after a step of nearly its own length, and it is left out. A pair of
    /// different sizes was cut on one side or both, and moves by the edge that met no end of the container on either
    /// side, as an item whole in one tree and cut by the container's top in the other moves by its bottom; where both
    /// edges met an end, or neither did, as an item whose size changed, it is left out.
    /// </summary>
    private static (AndroidTreeNode Before, AndroidTreeNode After, int ShiftX, int ShiftY)[] Whole(
        IEnumerable<(AndroidTreeNode Before, AndroidTreeNode After)> pairs, AndroidTreeNode first, AndroidTreeNode second)
    {
        var kept = new List<(AndroidTreeNode Before, AndroidTreeNode After, int ShiftX, int ShiftY)>();
        foreach (var (before, after) in pairs)
        {
            var (was, now, box, boxNow) = (before.Bounds, after.Bounds, first.Bounds, second.Bounds);
            if (!Inside(was, box) || !Inside(now, boxNow) ||
                Shift(was.Left, was.Right, box.Left, box.Right, now.Left, now.Right, boxNow.Left, boxNow.Right) is not { } x ||
                Shift(was.Top, was.Bottom, box.Top, box.Bottom, now.Top, now.Bottom, boxNow.Top, boxNow.Bottom) is not { } y)
            {
                continue;
            }
            kept.Add((before, after, x, y));
        }
        return [.. kept];

        static bool Meets(int one, int other) => Math.Abs(one - other) <= 1;

        // How far an item moved along one way, from its start and end and the container's before and after.
        static int? Shift(int start, int end, int boxStart, int boxEnd, int startNow, int endNow, int boxStartNow, int boxEndNow)
        {
            var (atStart, atEnd) = (Meets(start, boxStart), Meets(end, boxEnd));
            var (atStartNow, atEndNow) = (Meets(startNow, boxStartNow), Meets(endNow, boxEndNow));
            if (end - start == endNow - startNow)
            {
                return (atEnd && !atStart && atStartNow && !atEndNow) || (atStart && !atEnd && atEndNow && !atStartNow) ?
                    null : startNow - start;
            }
            var (startCut, endCut) = (atStart || atStartNow, atEnd || atEndNow);
            return startCut == endCut ? null : startCut ? endNow - end : startNow - start;
        }
    }

    /// <summary>
    /// Every item with words of its own wholly inside the container on screen,
    /// repeated words included, keyed by class, view id, text and description:
    /// what a step must add to for it to bring anything new. Empty when the
    /// container is not found.
    /// </summary>
    internal static HashSet<(string?, string?, string?, string?)> Words(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget container)
    {
        var words = new HashSet<(string?, string?, string?, string?)>();
        if (AndroidScrollContainers.Locate(nodes, container, exactBounds: false) is not { } found)
        {
            return words;
        }
        var inside = new HashSet<int> { found.Index };
        foreach (var node in nodes.OrderBy(node => node.Index))
        {
            if (node.Parent is not { } parent || !inside.Contains(parent))
            {
                continue;
            }
            inside.Add(node.Index);
            if (node.VisibleToUser && Inside(node.Bounds, found.Bounds) &&
                !(string.IsNullOrWhiteSpace(node.Text) && string.IsNullOrWhiteSpace(node.ContentDescription)))
            {
                words.Add((node.ClassName, node.ViewId, node.Text, node.ContentDescription));
            }
        }
        return words;
    }

    /// <summary>
    /// The container's items on screen that have words of their own, keyed by
    /// class, view id, text and description. A key held by more than one item,
    /// as repeated "Read story" buttons are, cannot say which moved where, so it
    /// is left out.
    /// </summary>
    private static Dictionary<(string?, string?, string?, string?), AndroidTreeNode> Items(
        IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode container)
    {
        var inside = new HashSet<int> { container.Index };
        var keyed = new Dictionary<(string?, string?, string?, string?), AndroidTreeNode>();
        var repeated = new HashSet<(string?, string?, string?, string?)>();
        foreach (var node in nodes.OrderBy(node => node.Index))
        {
            if (node.Parent is not { } parent || !inside.Contains(parent))
            {
                continue;
            }
            inside.Add(node.Index);
            if (!node.VisibleToUser || (string.IsNullOrWhiteSpace(node.Text) && string.IsNullOrWhiteSpace(node.ContentDescription)))
            {
                continue;
            }
            var key = (node.ClassName, node.ViewId, node.Text, node.ContentDescription);
            if (!keyed.TryAdd(key, node))
            {
                repeated.Add(key);
            }
        }
        foreach (var key in repeated)
        {
            keyed.Remove(key);
        }
        return keyed;
    }
    // Android clips an item's bounds to what is on screen, so an item cut at
    // the container's edge ends on that edge; the edge test above, not this
    // one, says which of a cut item's edges shows how far it moved.
    private static bool Inside(AndroidNodeBounds item, AndroidNodeBounds container) =>
        item.Left >= container.Left && item.Top >= container.Top && item.Right <= container.Right && item.Bottom <= container.Bottom &&
        item.Right > item.Left && item.Bottom > item.Top;

    private static int Median(IEnumerable<int> values)
    {
        var sorted = values.Order().ToArray();
        return sorted[sorted.Length / 2];
    }
}

/// <summary>What a scroll step did, from Android's answer and from what the trees and picture show.</summary>
public enum AndroidScrollOutcome
{
    /// <summary>The companion did not send the action, so there is nothing to judge.</summary>
    NotSent,
    /// <summary>The app took the action and the content moved.</summary>
    Scrolled,
    /// <summary>The app refused the action but the content moved anyway; it counts as a scroll, with the refusal reported.</summary>
    MovedThoughRefused,
    /// <summary>The app took the action but nothing was seen to move.</summary>
    AcceptedNotMoved,
    /// <summary>The app refused the action and nothing moved.</summary>
    Refused,
    /// <summary>The input was sent, or may have been, but mapping stopped before what it did could be judged.</summary>
    Stopped,
}

internal static class AndroidScrollStep
{
    /// <summary>
    /// Judges a step by what was seen, not by Android's answer. The picture
    /// counts where the tree cannot say, as when the container's items are not
    /// in the tree: <paramref name="pictureMoved"/> is whether the container's
    /// area in the picture changed, or null when no picture was compared.
    /// </summary>
    internal static AndroidScrollOutcome Judge(string status, AndroidScrollMovement movement, bool? pictureMoved = null)
    {
        var sent = status is "accepted" or "refused" or "dispatched";
        if (!sent)
        {
            return AndroidScrollOutcome.NotSent;
        }
        var moved = movement.Moved || (movement.Found && movement.Matched == 0 && pictureMoved == true);
        return (status == "refused", moved) switch
        {
            (false, true) => AndroidScrollOutcome.Scrolled,
            (true, true) => AndroidScrollOutcome.MovedThoughRefused,
            (false, false) => AndroidScrollOutcome.AcceptedNotMoved,
            (true, false) => AndroidScrollOutcome.Refused,
        };
    }
}

/// <summary>
/// A scroll container whose content moved between two trees of the same window (see <see cref="AndroidScrollMovement.Moving"/>):
/// the container as found in the earlier tree, the axis its items moved along, how far they moved along it, in pixels,
/// positive down or right, and the words that say so.
/// </summary>
internal sealed record AndroidContentMove(AndroidScrollTarget Target, AndroidScrollAxis Axis, int Shift, string Words)
{
    /// <summary>
    /// The starting bounds of the targets in the container found where they were when the rest of its content was taken as
    /// moved by <see cref="Shift"/>, whose planned points do not move with it.
    /// </summary>
    public IReadOnlyList<AndroidNodeBounds> Stayed { get; init; } = [];
}
