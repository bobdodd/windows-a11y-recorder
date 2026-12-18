using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>A control whose value differs between the tree before an input and the tree after it, with both values in words.</summary>
internal sealed record AndroidValueChange(AndroidTreeNode Before, AndroidTreeNode After, string Was, string Now)
{
    /// <summary>A two-state control, checkable before and after, whose checked state changed.</summary>
    public bool TwoState => Before.Checkable && After.Checkable && Before.Checked != After.Checked;

    /// <summary>The change in words, for the report.</summary>
    public string Words => $"{AndroidInteractionExploration.Named(Before)} changed from {Was} to {Now}";
}

/// <summary>
/// How a two-state control a test input changed is put back (stage 3a, rule 3 and change 7 of
/// docs/architecture/android-screen-understanding-plan.md). Box is the place to tap, or null for the point the input was
/// sent at, as a toggle is put back by a second tap.
/// </summary>
internal sealed record AndroidValueRestore(string How, AndroidNodeBounds? Box, string Control);

/// <summary>
/// Controls that hold a value, as the trees show them: matched between two trees of one screen by view id, class and place
/// among nodes with both, and compared by checked state, range value, text, state description and descendants' text.
/// </summary>
internal static class AndroidValueControls
{
    /// <summary>
    /// The value controls whose value differs between <paramref name="before"/> and <paramref name="after"/>, leaving out
    /// a control mostly inside an area that changes by itself, whose change no input explains. A control no longer in
    /// <paramref name="after"/> is not a change here: it has gone, not changed.
    /// </summary>
    internal static IReadOnlyList<AndroidValueChange> Changes(IReadOnlyList<AndroidTreeNode> before, IReadOnlyList<AndroidTreeNode> after,
        IReadOnlyList<AndroidNodeBounds>? moving = null)
    {
        var now = Values(after);
        var changes = new List<AndroidValueChange>();
        foreach (var (key, (node, value)) in Values(before))
        {
            if (now.TryGetValue(key, out var later) && later.Value != value &&
                !(moving ?? []).Any(area => MostlyInside(node.Bounds, area) || MostlyInside(later.Node.Bounds, area)))
            {
                changes.Add(new(node, later.Node, value, later.Value));
            }
        }
        return changes;
    }

    /// <summary>
    /// How to put back the two-state controls among <paramref name="changes"/>, or null when none changed. One option
    /// chosen and the one chosen before cleared, as a radio button or segment, is put back by tapping the one chosen before;
    /// anything else, as a switch, check box, toggle or filter chip, by tapping the same point again.
    /// </summary>
    internal static AndroidValueRestore? Plan(IReadOnlyList<AndroidValueChange> changes)
    {
        var twoState = changes.Where(change => change.TwoState).ToArray();
        if (twoState.Length == 0)
        {
            return null;
        }
        var on = twoState.Where(change => change.After.Checked == "checked" && change.Before.Checked != "checked").ToArray();
        var off = twoState.Where(change => change.Before.Checked == "checked" && change.After.Checked != "checked").ToArray();
        if (twoState.Length == 2 && on.Length == 1 && off.Length == 1)
        {
            var before = AndroidInteractionExploration.Named(off[0].After);
            return new($"tapping {before}, the option chosen before", off[0].After.Bounds, before);
        }
        var named = string.Join(", ", twoState.Select(change => AndroidInteractionExploration.Named(change.After)));
        return new("tapping the same point again, as a second tap puts a toggle back", null, named);
    }

    private static bool MostlyInside(AndroidNodeBounds box, AndroidNodeBounds area)
    {
        long width = Math.Min(box.Right, area.Right) - Math.Max(box.Left, area.Left);
        long height = Math.Min(box.Bottom, area.Bottom) - Math.Max(box.Top, area.Top);
        long size = (long)Math.Max(0, box.Right - box.Left) * Math.Max(0, box.Bottom - box.Top);
        return width > 0 && height > 0 && size > 0 && width * height * 2 >= size;
    }

    /// <summary>Each value control of a tree by its key (view id, class and place among nodes with both), with its value in words.</summary>
    internal static Dictionary<string, (AndroidTreeNode Node, string Value)> Values(IReadOnlyList<AndroidTreeNode> nodes)
    {
        var children = nodes.Where(node => node.Parent is not null).ToLookup(node => node.Parent!.Value);
        var places = new Dictionary<string, int>();
        var values = new Dictionary<string, (AndroidTreeNode, string)>();
        foreach (var node in nodes.Where(node => node.Checkable || node.RangeInfo is not null || node.Editable ||
            !string.IsNullOrEmpty(node.StateDescription) || AndroidScrollContainers.ValueControl(node) is not null))
        {
            var kind = $"{node.ViewId}|{node.ClassName}";
            places[kind] = places.GetValueOrDefault(kind) + 1;
            var inner = new List<string>();
            var queue = new Queue<int>([node.Index]);
            while (queue.Count > 0)
            {
                foreach (var child in children[queue.Dequeue()])
                {
                    if (!string.IsNullOrEmpty(child.Text))
                    {
                        inner.Add(child.Text);
                    }
                    queue.Enqueue(child.Index);
                }
            }
            var parts = new List<string>();
            if (node.Checkable)
            {
                parts.Add(node.Checked);
            }
            if (node.RangeInfo is { } range)
            {
                parts.Add($"value {range.Current}");
            }
            if (!string.IsNullOrEmpty(node.Text))
            {
                parts.Add($"text \"{node.Text}\"");
            }
            if (!string.IsNullOrEmpty(node.StateDescription))
            {
                parts.Add($"state \"{node.StateDescription}\"");
            }
            if (inner.Count > 0)
            {
                parts.Add($"showing \"{string.Join(" ", inner)}\"");
            }
            values[$"{kind}|{places[kind]}"] = (node, parts.Count == 0 ? "no value" : string.Join(", ", parts));
        }
        return values;
    }
}
