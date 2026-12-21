using Recorder.Contracts;
using NodeKey = Recorder.Collectors.Android.AndroidTalkBackExploration.NodeKey;

namespace Recorder.Collectors.Android;

/// <summary>
/// Judges a scroll event of no distance from a view inside the container whose content testing follows, as a pager inside
/// a sheet the app moved to show the focused item. Such a view can report a scroll as its box is carried along, with
/// nothing inside it scrolled. The view is judged on its own items, found by the tree's parent links, not on whatever lies
/// within its box, as other views can float over it or sit under it. The two trees compared are the one the last check
/// passed and one read after the event, as for the mapped list, so only what the input did is compared: text the app
/// updates by itself over a longer time, such as a departure time, is not taken for a scroll. Android cuts a box at the
/// window's edge, so only items shown whole in both trees are compared, each by its place within the view's box.
/// </summary>
internal static class AndroidCarriedScroll
{
    /// <summary>
    /// Words for the event when the view it came from is inside the followed container in both trees and each of its own
    /// items shown whole in both trees is where it was within the view's box, with the same words; null otherwise, as
    /// when the event reports any distance, the view cannot be found once in each tree, no item of its own is shown whole
    /// in both, or any such item moved within the box, changed, appeared or went.
    /// </summary>
    internal static string? Judge(AndroidAccessibilityEvent entry, IReadOnlyList<AndroidTreeNode> before,
        IReadOnlyList<AndroidTreeNode> now, AndroidNodeBounds window, AndroidScrollTarget followed)
    {
        if (entry.Source is not { } source || entry.ScrollDeltaX != 0 || entry.ScrollDeltaY != 0)
        {
            return null;
        }
        var sources = now.Where(node => node.Bounds == source.Bounds && node.ClassName == source.ClassName &&
            node.ViewId == source.ViewId).Take(2).ToArray();
        if (sources.Length != 1 ||
            AndroidScrollContainers.Locate(now, followed, exactBounds: false) is not { } outerNow ||
            AndroidScrollContainers.Locate(before, followed, exactBounds: false) is not { } outerWas)
        {
            return null;
        }
        var view = sources[0];
        if (AndroidScrollContainers.Locate(before, AndroidScrollContainers.TargetOf(now, view.Index), exactBounds: false)
            is not { } was || !IsInside(now, view, outerNow) || !IsInside(before, was, outerWas))
        {
            return null;
        }
        // Each item compared is one shown whole in its tree that would also be shown whole in the other, where the
        // view's box is there; an item cut by the window's edge in either tree is left out, as its box is cut too.
        var then = Own(before, was, window).Where(key => Whole(key.Bounds, view.Bounds, window)).ToHashSet();
        var shown = Own(now, view, window).Where(key => Whole(key.Bounds, was.Bounds, window)).ToHashSet();
        if (then.Count == 0 || !then.SetEquals(shown))
        {
            return null;
        }
        var name = view.ViewId is { Length: > 0 } id ? $"{Short(view.ClassName)} (view id {id[(id.IndexOf('/') + 1)..]})" :
            Short(view.ClassName);
        return $"Android's scroll event {entry.Index} came with no scroll distance from the {name} inside the container testing " +
            $"follows; its box had its top at y {was.Bounds.Top} and its left edge at x {was.Bounds.Left} in the tree the last " +
            $"check passed and at y {view.Bounds.Top} and x {view.Bounds.Left} in a tree read after the event, and each of its " +
            $"own {then.Count} items shown whole in both trees was where it had been within its box, with the same words, so it " +
            "was not taken as a scroll and testing went on (observation from the event and the trees).";
    }

    /// <summary>
    /// The view's own items shown whole in the window, by identity, each with its bounds taken from the view's own top left
    /// corner, so items carried with the view's box compare equal and an item that moved within the box does not.
    /// </summary>
    private static IEnumerable<NodeKey> Own(IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode box, AndroidNodeBounds window) =>
        nodes.Where(node => node.VisibleToUser && node.Index != box.Index && IsInside(nodes, node, box) &&
                AndroidInteractionInventory.Contains(window, node.Bounds) && node.Bounds.Right > node.Bounds.Left &&
                node.Bounds.Bottom > node.Bounds.Top)
            .Select(node => NodeKey.Of(node) with
            {
                Bounds = new AndroidNodeBounds(node.Bounds.Left - box.Bounds.Left, node.Bounds.Top - box.Bounds.Top,
                    node.Bounds.Right - box.Bounds.Left, node.Bounds.Bottom - box.Bounds.Top),
            });

    // True when an item at these bounds within a view's box would be shown whole in the window with the box at that place.
    private static bool Whole(AndroidNodeBounds within, AndroidNodeBounds box, AndroidNodeBounds window) =>
        AndroidInteractionInventory.Contains(window, new AndroidNodeBounds(within.Left + box.Left, within.Top + box.Top,
            within.Right + box.Left, within.Bottom + box.Top));

    private static string Short(string? className) =>
        className is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "view";

    /// <summary>True when the node is inside the container, not the container itself, by the parents in the tree it was found in.</summary>
    internal static bool IsInside(IReadOnlyList<AndroidTreeNode> nodes, AndroidTreeNode node, AndroidTreeNode container)
    {
        var byIndex = nodes.ToDictionary(item => item.Index);
        for (int? at = node.Index; at is { } index && byIndex.TryGetValue(index, out var current); at = current.Parent)
        {
            if (index == container.Index)
            {
                return index != node.Index;
            }
        }
        return false;
    }
}
