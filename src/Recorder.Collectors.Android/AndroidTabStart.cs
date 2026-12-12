using Recorder.Contracts;
using NodeKey = Recorder.Collectors.Android.AndroidTalkBackExploration.NodeKey;

namespace Recorder.Collectors.Android;

/// <summary>
/// Where the Tab pass started when its first key went partway into a list. A list chooses the item a key goes to from its
/// own state before the key, so the same screen can start Tab on different items from one run to the next, and the items
/// before the start are reached only if the keys come round to them. The report says where Tab started, what had input
/// focus before the first key, and which of the items shown before the start the keys did not reach.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    /// <summary>
    /// The start of the Tab pass partway into a list: the sentences for what was seen at the first key, and, for each
    /// item of the list Android reported shown before the start, its words and the stop keys of the item and the nodes
    /// inside it, so the end of the pass can say which of them a key reached.
    /// </summary>
    internal sealed record TabListStart(string Opening, IReadOnlyList<(string Label, IReadOnlyList<NodeKey> Keys)> Before)
    {
        /// <summary>The report's sentences, given the stops the Tab keys reached.</summary>
        internal string Note(IReadOnlySet<NodeKey> reached)
        {
            var missed = Before.Where(item => !item.Keys.Any(reached.Contains)).Select(item => item.Label).ToArray();
            var said = missed.Length == 0 ? $"A later Tab key reached {(Before.Count == 1 ? "it" : "each of them")}" :
                Before.Count == 1 ? "It was not reached by these Tab keys" :
                missed.Length == Before.Count ? $"None of them was reached by these Tab keys: {Names(missed)}" :
                $"{missed.Length} of them {(missed.Length == 1 ? "was" : "were")} not reached by these Tab keys: {Names(missed)}";
            return $"{Opening} {said} (observation from the stops).";
        }

        private static string Names(IReadOnlyList<string> labels) =>
            string.Join(", ", labels.Take(3)) + (labels.Count > 3 ? $" and {labels.Count - 3} more" : "");
    }

    /// <summary>
    /// When Tab 1 reached <paramref name="stop"/>, an item of a list, and the list showed other items before it that a Tab
    /// key could stop on: where the pass started, and the items before it. The list is the node with input focus where
    /// the key moved a list's selection, and otherwise the nearest node holding the stop that scrolls or that Android
    /// reports as a collection. Items are the list's own shown children, in reading order: for a selection, its items
    /// (those Android gives an item position, where any has one), and for input focus, those holding a node that can take
    /// it. Null when the stop is the list's first such item or is in no list. <paramref name="before"/> is the screen as
    /// read just before the key, for what had input focus then.
    /// </summary>
    internal static TabListStart? TabStartInList(AndroidTreeNode stop, bool selection, long stopEvent, long tree,
        AndroidInteractionSnapshot before, AndroidInteractionSnapshot after, Func<AndroidTreeNode, NodeKey> keyOf)
    {
        if (after.App.Items?.Nodes is not { } nodes || before.App.Items?.Nodes is not { } beforeNodes)
        {
            return null;
        }
        var byIndex = new Dictionary<int, AndroidTreeNode>();
        foreach (var node in nodes)
        {
            byIndex.TryAdd(node.Index, node);
        }
        AndroidTreeNode? list = null;
        if (selection)
        {
            var focused = nodes.Where(node => node.Focused).Take(2).ToArray();
            list = focused.Length == 1 ? focused[0] : null;
        }
        else
        {
            var scrolling = AndroidScrollContainers.Find(nodes).Select(container => container.Node).ToHashSet();
            for (var up = stop.Parent; up is { } holder && byIndex.TryGetValue(holder, out var above); up = above.Parent)
            {
                if (scrolling.Contains(above.Index) || above.CollectionInfo is not null)
                {
                    list = above;
                    break;
                }
            }
        }
        if (list is null || list.Index == stop.Index)
        {
            return null;
        }
        // The list's child that holds the stop: the stop itself, or the item it is inside.
        var row = stop;
        while (row is not null && row.Parent != list.Index)
        {
            row = row.Parent is { } up && byIndex.TryGetValue(up, out var parent) ? parent : null;
        }
        if (row is null)
        {
            return null;
        }
        var children = nodes.Where(node => node.Parent == list.Index && node.VisibleToUser &&
            node.Bounds.Right > node.Bounds.Left && node.Bounds.Bottom > node.Bounds.Top).ToArray();
        var positioned = children.Any(child => child.CollectionItemInfo is not null);
        IReadOnlyList<AndroidTreeNode> Within(AndroidTreeNode top)
        {
            var held = new List<AndroidTreeNode> { top };
            for (var at = 0; at < held.Count; at++)
            {
                held.AddRange(nodes.Where(node => node.Parent == held[at].Index));
            }
            return held;
        }
        bool Stoppable(AndroidTreeNode child) => selection ? !positioned || child.CollectionItemInfo is not null :
            Within(child).Any(node => node.VisibleToUser && node.Focusable);
        var items = children.Where(child => child.Index == row.Index || Stoppable(child))
            .OrderBy(child => child.Bounds.Top).ThenBy(child => child.Bounds.Left).ToArray();
        var place = Array.FindIndex(items, child => child.Index == row.Index);
        if (place <= 0)
        {
            return null;
        }
        var earlier = items.Take(place)
            .Select(item => (AndroidTalkBackExploration.StopLabel(item, nodes), (IReadOnlyList<NodeKey>)Within(item).Select(keyOf).ToArray()))
            .ToArray();
        var role = list.ClassName?.Split('.').LastOrDefault() is { Length: > 0 } name ? name : "list";
        var position = (row.CollectionItemInfo ?? stop.CollectionItemInfo) is { } info ?
            (info.RowIndex == 0 && info.ColumnIndex > 0 ?
                $", item {info.ColumnIndex + 1}{(list.CollectionInfo is { ColumnCount: > 1 } across ? $" of {across.ColumnCount}" : "")}" :
                $", item {info.RowIndex + 1}{(list.CollectionInfo is { RowCount: > 1 } down ? $" of {down.RowCount}" : "")}") +
                " by Android's item positions" : "";
        var beforeTree = before.App.Items!.SnapshotIndex;
        var focusedBefore = beforeNodes.Where(node => node.Focused).Take(2).ToArray();
        var hadFocus = focusedBefore.Length switch
        {
            0 => $" Nothing in the app had input focus before Tab 1 (observation from tree {beforeTree}).",
            1 when focusedBefore[0].ClassName == list.ClassName && focusedBefore[0].ViewId == list.ViewId &&
                focusedBefore[0].Bounds == list.Bounds =>
                $" The list already had input focus before Tab 1 (observation from tree {beforeTree}), so the keys did not give it focus.",
            1 => $" Before Tab 1, input focus was on {AndroidTalkBackExploration.StopLabel(focusedBefore[0], beforeNodes)} " +
                $"(observation from tree {beforeTree}).",
            _ => ""
        };
        var shown = earlier.Length == 1 ? "1 of the list's items" : $"{earlier.Length} of the list's items";
        var opening = $"Tab 1 started partway into a list ({role}, node {list.Index}): it " +
            $"{(selection ? "selected" : "moved input focus to")} {AndroidTalkBackExploration.StopLabel(stop, nodes)}{position}, " +
            $"with {shown} that Android reported shown on screen before it, {earlier[0].Item1} first " +
            $"(observation from event {stopEvent} and tree {tree}).{hadFocus} Where Tab starts in a list is the list's own choice, " +
            "made from its state before the key: Android's ListView, for one, starts from an item it remembers from earlier touch, " +
            "selection or focus, or from the item nearest where input focus came from, and with neither from the first item wholly " +
            "inside its padding, so the start can depend on how the list was used before testing and on what covers its first " +
            "items (inference from Android's list code).";
        return new(opening, earlier);
    }
}
