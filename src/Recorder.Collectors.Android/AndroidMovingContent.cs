using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The tree's two rules for moving content that is not a slide show (see docs/architecture/android-screen-understanding-plan.md,
/// "moving content that is not a slide show"). A picture change in a region is a slide only while the same content is over
/// the region as when it was first watched; and a region that is a small part of one view with no child nodes, such as a
/// map, is a drawing whose changes the tree cannot tell apart, so it is not taken for a slide show on the picture alone.
/// </summary>
internal static class AndroidMovingContent
{
    /// <summary>
    /// True when other content now covers <paramref name="region"/>, as a sheet that slid over it does: a node that was
    /// shown in <paramref name="first"/> covering less than half of the region now covers at least half in
    /// <paramref name="now"/>, and it is not inside the deepest of the nodes that covered at least half of the region in
    /// <paramref name="first"/> and still do. Nodes as large as most of <paramref name="window"/> are left out, as they
    /// hold everything. A slide show's next slide was not shown before, or moves inside the show's own container, which
    /// stays over its area, so the rule does not hold for it. False when the tree held nothing over the region at the
    /// first look, as it can then say nothing.
    /// </summary>
    internal static bool Covered(AndroidNodeBounds region, AndroidNodeBounds window, IReadOnlyList<AndroidTreeNode> first,
        IReadOnlyList<AndroidTreeNode> now)
    {
        var size = Area(region);
        if (size <= 0)
        {
            return false;
        }
        var firstKeys = Keys(first);
        var nowKeys = Keys(now);
        var held = first.Where(node => node.VisibleToUser && !Whole(node.Bounds, window) && Covers(node.Bounds, region))
            .Select(node => firstKeys[node.Index]).ToHashSet();
        if (held.Count == 0)
        {
            return false;
        }
        var over = now.Where(node => node.VisibleToUser && !Whole(node.Bounds, window) && Covers(node.Bounds, region)).ToArray();
        // The deepest nodes that held the region then and still do: a map left in place under a sheet, or a carousel's own
        // container whose pages move inside it.
        var still = over.Where(node => held.Contains(nowKeys[node.Index])).ToArray();
        var parents = now.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First().Parent);
        bool Under(AndroidTreeNode node, int above)
        {
            var at = node.Parent;
            for (var depth = 0; at is { } index && depth < 200; depth++)
            {
                if (index == above)
                {
                    return true;
                }
                at = parents.GetValueOrDefault(index);
            }
            return false;
        }
        var deepest = still.Where(node => !still.Any(other => other != node && Under(other, node.Index))).ToArray();
        var shownBefore = first.Where(node => node.VisibleToUser && !Whole(node.Bounds, window) && !Covers(node.Bounds, region))
            .Select(node => firstKeys[node.Index]).ToHashSet();
        return over.Any(node => shownBefore.Contains(nowKeys[node.Index]) && !deepest.Any(held => Under(node, held.Index)));
    }

    /// <summary>
    /// A sentence when <paramref name="region"/> is a drawing in one view: a shown node with no child nodes, by Android's
    /// count and in the tree read, holds at least
    /// nine tenths of the region and is at least twice its size, and no shown node lies mostly inside the region. The tree
    /// then holds nothing at the region's own scale, as for a marker drawn on a map. Null otherwise.
    /// </summary>
    internal static string? Drawing(AndroidNodeBounds region, IReadOnlyList<AndroidTreeNode> nodes)
    {
        var size = Area(region);
        if (size <= 0)
        {
            return null;
        }
        var parents = nodes.Select(node => node.Parent).OfType<int>().ToHashSet();
        var drawing = nodes.Where(node => node.VisibleToUser && node.ChildCount == 0 && !parents.Contains(node.Index) &&
                Area(node.Bounds) >= 2 * size &&
                10 * Inside(region, node.Bounds) >= 9 * size)
            .OrderBy(node => Area(node.Bounds)).FirstOrDefault();
        if (drawing is null || nodes.Any(node => node.VisibleToUser && Area(node.Bounds) > 0 && Area(node.Bounds) < Area(drawing.Bounds) &&
            2 * Inside(node.Bounds, region) >= Area(node.Bounds)))
        {
            return null;
        }
        var what = drawing.ClassName is { Length: > 0 } name ? name[(name.LastIndexOf('.') + 1)..] : "view";
        var b = drawing.Bounds;
        return $"Its area is a small part of one {what} with no child nodes, at {b.Left},{b.Top} to {b.Right},{b.Bottom}, and no " +
            "node of the Android tree lies inside the area, so the tree holds nothing that changed there (observation from the " +
            "tree). It is a drawing inside one view, such as content drawn on a map, not taken for a slide show from the " +
            "picture alone (inference).";
    }

    /// <summary>Whether <paramref name="box"/> covers at least half of <paramref name="region"/>.</summary>
    private static bool Covers(AndroidNodeBounds box, AndroidNodeBounds region) => 2 * Inside(region, box) >= Area(region);

    /// <summary>Whether <paramref name="box"/> covers nine tenths or more of <paramref name="window"/>.</summary>
    private static bool Whole(AndroidNodeBounds box, AndroidNodeBounds window) =>
        Area(window) > 0 && 10 * Inside(window, box) >= 9 * Area(window);

    /// <summary>How much of <paramref name="area"/> lies inside <paramref name="box"/>, in square pixels.</summary>
    private static long Inside(AndroidNodeBounds area, AndroidNodeBounds box) =>
        AndroidInteractionInventory.Intersection(area, box) is { } part ? Area(part) : 0;

    private static long Area(AndroidNodeBounds box) => (long)Math.Max(0, box.Right - box.Left) * Math.Max(0, box.Bottom - box.Top);

    /// <summary>
    /// Each node's place in its tree, by its index: the class and view id of it and every node above it, with its own text
    /// and description, so the same content is found again in another read after it moved.
    /// </summary>
    private static Dictionary<int, string> Keys(IReadOnlyList<AndroidTreeNode> nodes)
    {
        var byIndex = nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        var keys = new Dictionary<int, string>();
        string Key(AndroidTreeNode node, int depth)
        {
            if (keys.TryGetValue(node.Index, out var known))
            {
                return known;
            }
            var own = $"{node.ClassName}#{node.ViewId}";
            var above = depth < 200 && node.Parent is { } parent && byIndex.TryGetValue(parent, out var up) ? Key(up, depth + 1) + "/" : "";
            return keys[node.Index] = above + own;
        }
        foreach (var node in nodes)
        {
            Key(node, 0);
        }
        return nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key,
            group => keys[group.Key] + "|" + group.First().Text + "|" + group.First().ContentDescription);
    }
}
