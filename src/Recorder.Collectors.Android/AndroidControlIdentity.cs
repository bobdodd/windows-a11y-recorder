using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The one rule for which node is the control (rule register, conflict 1). A node with no stop of its own belongs to the
/// control that holds it: a person focuses it with the nearest stop at or above it, the node they can focus or tap on its
/// own, and a tap on it reaches the nearest node at or above it that responds to a touch, which Android gives the tap
/// to. Matching a proposal, crediting focus, crediting a click and saving a route's control all ask this class, so a
/// row and the text inside it are one control to every pass. Nothing here names an app or a toolkit.
/// </summary>
public static class AndroidControlIdentity
{
    /// <summary>
    /// Whether a person can reach <paramref name="node"/> on its own: it can take focus, TalkBack can focus it, or it
    /// responds to a tap. A node that is none of these is reached with the stop that holds it.
    /// </summary>
    public static bool IsStop(AndroidTreeNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Focusable || node.ScreenReaderFocusable || node.Clickable;
    }

    /// <summary>Whether <paramref name="node"/> responds to a touch: it is clickable or long clickable, or declares either action.</summary>
    public static bool Touchable(AndroidTreeNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Clickable || node.LongClickable || node.Actions.Any(entry => entry.Id is 16 or 32);
    }

    /// <summary>
    /// The control a tap on <paramref name="node"/> reaches in <paramref name="tree"/>: the node itself when it responds
    /// to a touch, or else its nearest ancestor that does; null when none does.
    /// </summary>
    public static AndroidTreeNode? Touched(AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> tree)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(tree);
        var byIndex = ByIndex(tree);
        var seen = new HashSet<int>();
        for (AndroidTreeNode? at = node; at is not null && seen.Add(at.Index);
             at = at.Parent is { } parent ? byIndex.GetValueOrDefault(parent) : null)
        {
            if (Touchable(at))
            {
                return at;
            }
        }
        return null;
    }

    /// <summary>
    /// Whether <paramref name="clicked"/> is the control <paramref name="expected"/> belongs to: the same node, or the one
    /// a tap on <paramref name="expected"/> reaches, which holds it (measurement from the tree).
    /// </summary>
    public static bool IsControlOf(AndroidTreeNode clicked, AndroidTreeNode expected, IReadOnlyList<AndroidTreeNode> tree)
    {
        ArgumentNullException.ThrowIfNull(clicked);
        ArgumentNullException.ThrowIfNull(expected);
        return clicked.Index == expected.Index || Touched(expected, tree)?.Index == clicked.Index;
    }

    /// <summary>
    /// The nodes a stop on <paramref name="stop"/> holds as its own: itself and the nodes under it, down to any other
    /// stop (see <see cref="IsStop"/>), which is a stop of its own, and the nodes under that one. A node with no stop of
    /// its own is reached with the stop that holds it, as an item's text, or an icon with no action, is when a row is
    /// focused as one item.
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
            if (!seen.Add(node.Index) || IsStop(node))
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
    /// Of close candidates for one proposal that are all one line of nodes, each holding the next, the one a tap at
    /// <paramref name="point"/> reaches: the deepest candidate whose box holds the point, or the control a tap on it
    /// reaches (see <see cref="Touched"/>), when that control is itself one of the candidates. Null when the candidates
    /// are not one line, when none holds the point, or when the control the tap reaches is not among them, so the
    /// proposal stays ambiguous.
    /// </summary>
    public static int? OneControl(IReadOnlyList<(int Index, AndroidNodeBounds Box)> candidates, AndroidNodeBounds point,
        IReadOnlyList<AndroidTreeNode> tree)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(tree);
        if (candidates.Count < 2)
        {
            return null;
        }
        var byIndex = ByIndex(tree);
        if (candidates.Any(entry => !byIndex.ContainsKey(entry.Index)))
        {
            return null;
        }
        var lines = candidates.Select(entry => (entry.Index, entry.Box, Above: Ancestors(byIndex[entry.Index], byIndex))).ToArray();
        // One line: of any two candidates, one is an ancestor of the other.
        for (var i = 0; i < lines.Length; i++)
        {
            for (var j = i + 1; j < lines.Length; j++)
            {
                if (!lines[i].Above.Contains(lines[j].Index) && !lines[j].Above.Contains(lines[i].Index))
                {
                    return null;
                }
            }
        }
        var deepest = lines.Where(entry => AndroidInteractionInventory.Contains(entry.Box, point))
            .OrderByDescending(entry => entry.Above.Count).Select(entry => (int?)entry.Index).FirstOrDefault();
        if (deepest is not { } index || Touched(byIndex[index], tree) is not { } control)
        {
            return null;
        }
        return candidates.Any(entry => entry.Index == control.Index) ? control.Index : null;
    }

    private static Dictionary<int, AndroidTreeNode> ByIndex(IReadOnlyList<AndroidTreeNode> tree) =>
        tree.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());

    private static HashSet<int> Ancestors(AndroidTreeNode node, IReadOnlyDictionary<int, AndroidTreeNode> byIndex)
    {
        var above = new HashSet<int>();
        for (var at = node.Parent; at is { } index && byIndex.TryGetValue(index, out var up) && above.Add(index); at = up.Parent)
        {
        }
        return above;
    }
}
