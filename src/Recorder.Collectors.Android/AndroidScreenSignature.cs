using System.Security.Cryptography;
using System.Text;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>What a node of the app's navigation graph stands for.</summary>
public enum AndroidScreenKind
{
    /// <summary>An app window that is not over another window of the same app.</summary>
    Screen,

    /// <summary>
    /// An app window over another window of the same app, or narrower than the display: a dialog, menu or
    /// bottom sheet. It is its own node, because it holds focus and Back usually closes only it.
    /// </summary>
    Dialog,

    /// <summary>Another app came to the front. It is never investigated.</summary>
    OutsideApp
}

/// <summary>
/// Identifies a screen of the app across visits, so that arriving at it again finds the same node. It is
/// the window's kind, type and title plus the shape of its Android tree: each item's role (its class), its
/// resource name, whether it is a heading, an editable field or a scrolling container, whether Android reports it
/// as important for accessibility, and how the items nest. Importance is part of it because an app that hides the
/// screen behind a panel drawn in the same window marks that screen's items not important while the panel is open,
/// so two panels with the same items, one that hides the screen behind and one that does not, are two screens. Text, descriptions, states and bounds are left out, so a counter or a list item's words do not make
/// a new screen, and runs of items with the same shape inside a list count once, so a longer list is the same
/// screen. Android's window number is left out too, because Android gives a new number each time a screen
/// opens. Two screens with the same window and the same shape are taken to be one screen; the rule is
/// inference, stated in the report. Nodes below a drawing surface, such as a map's markers, are left out too (see
/// <see cref="WithoutDrawn"/>), and so are empty lists and the nodes that hold only them (see
/// <see cref="WithoutEmpty"/>). A screen with a slide show is also matched with the nodes inside the slide show's area
/// left out (<see cref="ShapeWithout"/>), because each slide can hold different nodes, and last with the
/// nodes Android reports as not visible to the user left out (<see cref="SeenShape"/>), because an app can keep views
/// nobody can see in its tree, depending on which screens were opened before.
/// </summary>
public sealed record AndroidScreenSignature(string PackageName, AndroidScreenKind Kind, string WindowType,
    string? WindowTitle, string Shape, bool Partial)
{
    /// <summary>A short, stable identity for the match. Equal keys mean the same screen.</summary>
    public string Key { get; } = Hash($"{PackageName}\n{Kind}\n{WindowType}\n{WindowTitle}\n{Shape}");

    /// <summary>The tree the shape was read from, for matching with areas left out. Not part of the identity.</summary>
    internal IReadOnlyList<AndroidTreeNode> Nodes { get; init; } = [];

    /// <summary>Android's number for the window the shape was read from, for the report only. Not part of the identity.</summary>
    internal int? WindowId { get; init; }

    /// <summary>Whether the window parts of the identity, all but the shape, are the same.</summary>
    internal bool SameWindow(AndroidScreenSignature other) => PackageName == other.PackageName && Kind == other.Kind &&
        WindowType == other.WindowType && WindowTitle == other.WindowTitle;

    /// <summary>
    /// The shape with every node inside one of <paramref name="areas"/> left out, with the nodes below it: a node
    /// is inside when its centre is in the area and it is no bigger than the area, with a margin of a tenth of the
    /// area's size or 16 pixels, whichever is more, for a picture region's edges.
    /// </summary>
    internal string ShapeWithout(IReadOnlyList<AndroidNodeBounds> areas) => ShapeOf(Kept(areas));

    /// <summary>
    /// The shape with the nodes inside <paramref name="container"/>'s area, and inside <paramref name="areas"/>, left out,
    /// as <see cref="ShapeWithout"/> leaves them out, but with the container itself and every view that holds it kept: a
    /// container nearly as big as the screen would otherwise take with it, by the margin, every view the size of the
    /// screen, and only the root would be left, which every screen of the app has, so any of them would match. With the
    /// views round the container kept, what is compared is the screen's own frame round its list. Null when the container
    /// is not in this tree, as then this is not a screen with that list.
    /// </summary>
    internal string? ShapeAround(IReadOnlyList<AndroidNodeBounds> areas, AndroidScrollTarget container)
    {
        if (AndroidScrollContainers.Locate(Nodes, container, exactBounds: false) is not { } found)
        {
            return null;
        }
        var parents = Nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First().Parent);
        var held = new HashSet<int>();
        for (int? at = found.Index; at is { } here && held.Add(here); at = parents.GetValueOrDefault(here))
        {
        }
        return ShapeOf(Kept([.. areas, container.Bounds], held), held);
    }

    /// <summary>
    /// The nodes <see cref="ShapeWithout"/> keeps: those not inside one of the areas, nor below one that is. A container
    /// below the root is left out whole, with everything below it, when it holds a node inside one of the areas and a
    /// node Android reports as not visible to the user, and every node below it that Android reports as visible is a
    /// container or is left out already. A slide show or pager that keeps its other slides in the tree off the screen
    /// gives them bounds that change as it turns, such as bounds of no width at its edges, outside every moving area,
    /// so without this which of its nodes are left out, and so the shape, changes each time it turns. A visible item
    /// outside the areas keeps its container in the shape, so a change round the moving content is still a change.
    /// </summary>
    internal IReadOnlyList<AndroidTreeNode> Kept(IReadOnlyList<AndroidNodeBounds> areas) => Kept(areas, null);

    // As Kept, with the nodes in around never left out, nor left out whole: see ShapeAround.
    private IReadOnlyList<AndroidTreeNode> Kept(IReadOnlyList<AndroidNodeBounds> areas, IReadOnlySet<int>? around)
    {
        static bool Inside(AndroidNodeBounds node, AndroidNodeBounds area)
        {
            var (width, height) = (area.Right - area.Left, area.Bottom - area.Top);
            var (x, y) = (Math.Max(16, width / 10), Math.Max(16, height / 10));
            var (centreX, centreY) = ((node.Left + node.Right) / 2, (node.Top + node.Bottom) / 2);
            return centreX >= area.Left && centreX < area.Right && centreY >= area.Top && centreY < area.Bottom &&
                node.Left >= area.Left - x && node.Right <= area.Right + x && node.Top >= area.Top - y && node.Bottom <= area.Bottom + y;
        }
        var left = new HashSet<int>(Nodes.Where(node => node.Parent is not null && around?.Contains(node.Index) != true &&
            areas.Any(area => Inside(node.Bounds, area))).Select(node => node.Index));
        var parents = Nodes.ToDictionary(node => node.Index, node => node.Parent);
        bool Out(int index)
        {
            for (int? at = index; at is { } here; at = parents.GetValueOrDefault(here))
            {
                if (left.Contains(here))
                {
                    return true;
                }
            }
            return false;
        }
        var below = Nodes.Where(node => node.Parent is not null).ToLookup(node => node.Parent!.Value);
        var wholes = new List<int>();
        foreach (var container in Nodes.Where(node => node.Parent is not null && below.Contains(node.Index) &&
            around?.Contains(node.Index) != true))
        {
            var held = new List<AndroidTreeNode>();
            var seen = new HashSet<int> { container.Index };
            for (var stack = new Stack<AndroidTreeNode>(below[container.Index]); stack.Count > 0;)
            {
                var node = stack.Pop();
                if (seen.Add(node.Index))
                {
                    held.Add(node);
                    foreach (var child in below[node.Index])
                    {
                        stack.Push(child);
                    }
                }
            }
            if (held.Any(node => Out(node.Index)) && held.Any(node => !node.VisibleToUser) &&
                held.All(node => !node.VisibleToUser || Out(node.Index) || below.Contains(node.Index)))
            {
                wholes.Add(container.Index);
            }
        }
        left.UnionWith(wholes);
        return Nodes.Where(node => !Out(node.Index)).ToArray();
    }

    /// <summary>
    /// The shape of what Android reports the user can see: the nodes <see cref="Kept"/> keeps for <paramref name="areas"/>,
    /// with every node left out that Android reports as not visible to the user when no node below it is reported visible.
    /// An app can keep views nobody can see in its tree, as the page of a tab not selected, kept beside the one shown with
    /// bounds of no width, and whether it does can depend on which tabs were opened before, so the same screen can arrive
    /// with more nodes than when it was first seen. A container with a visible node below it is kept, so the shape still
    /// nests as the tree does. Null when no node is left, so a tree with nothing visible matches nothing.
    /// </summary>
    internal string? SeenShape(IReadOnlyList<AndroidNodeBounds> areas)
    {
        var kept = Kept(areas);
        var parents = kept.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First().Parent);
        var shown = new HashSet<int>();
        foreach (var node in kept.Where(node => node.VisibleToUser))
        {
            // A visible node keeps itself and every node above it.
            int? at = node.Index;
            while (at is { } here && parents.TryGetValue(here, out var parent) && shown.Add(here))
            {
                at = parent;
            }
        }
        return shown.Count == 0 ? null : ShapeOf(kept.Where(node => shown.Contains(node.Index)).ToArray());
    }

    public bool Equals(AndroidScreenSignature? other) => other is not null && Key == other.Key && Partial == other.Partial;

    public override int GetHashCode() => HashCode.Combine(Key, Partial);

    /// <summary>
    /// The signature of the app window under test, read from the same tree snapshot. Other windows on the main
    /// display decide whether it is a dialog: a window of the same app below it, or a width short of the widest
    /// app window, makes it one.
    /// </summary>
    public static AndroidScreenSignature Of(AndroidLiveWindowSnapshot app, string packageName,
        IReadOnlyList<AndroidLiveWindowSnapshot> windows)
    {
        var window = app.Window;
        var nodes = app.Items?.Nodes ?? [];
        var below = windows.Any(other => other.Window.Id != window.Id && other.Window.DisplayId == window.DisplayId &&
            other.Window.Layer < window.Layer && other.Window.TypeName == window.TypeName &&
            other.Items?.Nodes.FirstOrDefault()?.PackageName == packageName);
        var widest = windows.Where(other => other.Window.DisplayId == window.DisplayId)
            .Select(other => other.Window.Bounds.Right - other.Window.Bounds.Left).DefaultIfEmpty(0).Max();
        var narrower = window.Bounds.Right - window.Bounds.Left < widest;
        var kind = below || narrower ? AndroidScreenKind.Dialog : AndroidScreenKind.Screen;
        return new(packageName, kind, window.TypeName, Clean(window.Title), ShapeOf(nodes),
            app.Items is null || app.Items.Truncated || app.Items.MissingChildren > 0) { Nodes = nodes, WindowId = window.Id };
    }

    /// <summary>The node for another app in front. One per app; its name is for the report only.</summary>
    public static AndroidScreenSignature Outside(string packageName) =>
        new(packageName, AndroidScreenKind.OutsideApp, "", null, "", Partial: false);

    /// <summary>
    /// A name for the screen in the report: its first heading's words, then the window title, then the first
    /// pane title. Report only; recording markers use the node's number.
    /// </summary>
    public static string LabelOf(AndroidLiveWindowSnapshot app)
    {
        var nodes = app.Items?.Nodes ?? [];
        return new[]
        {
            nodes.Where(node => node.Heading && !node.Password).Select(node => Clean(node.Text) ?? Clean(node.ContentDescription))
                .FirstOrDefault(text => text is not null),
            Clean(app.Window.Title),
            nodes.Select(node => Clean(node.PaneTitle)).FirstOrDefault(text => text is not null)
        }.FirstOrDefault(text => text is not null) ?? "Untitled screen";
    }

    /// <summary>
    /// The nodes with every node below a drawing surface left out. Android's drawing surfaces, its TextureView and
    /// SurfaceView classes and those built on them, cannot hold child views, so any node below one is the app's own
    /// description of something drawn on it, such as a marker on a map or a point on a chart. Those come and go with the
    /// data and with what a person taps, as a pin a tap drops on a map, like a list's items, so they say nothing about
    /// which screen it is. The surface itself stays. A node is below one when a node above it in the list is one.
    /// </summary>
    internal static IReadOnlyList<AndroidTreeNode> WithoutDrawn(IReadOnlyList<AndroidTreeNode> nodes)
    {
        var byIndex = nodes.GroupBy(node => node.Index).ToDictionary(group => group.Key, group => group.First());
        bool Below(AndroidTreeNode node)
        {
            var seen = new HashSet<int> { node.Index };
            for (int? at = node.Parent; at is { } here && seen.Add(here) && byIndex.TryGetValue(here, out var up); at = up.Parent)
            {
                if (Surface(up))
                {
                    return true;
                }
            }
            return false;
        }
        return nodes.Any(Surface) ? nodes.Where(node => !Below(node)).ToArray() : nodes;
    }

    /// <summary>
    /// The nodes with every empty list left out, and every node above one that holds nothing else. An empty list is a
    /// scrolling container or collection with no nodes below it in the tree, which Android also reports as having no
    /// children. A node above holds nothing else when every node below it is left out this way. None of them may have
    /// words, a pane title, or a tap, long press, check or typing action of its own, and a node at the top of the tree
    /// stays. A list shows nothing when it has no items, so an app that keeps an empty one, such as an area for notices
    /// when there are none, and later drops it, or the other way round, shows the same screen; the number of items a
    /// list shows is already left out of the shape, and none is one more count. Nodes in <paramref name="keep"/> always
    /// stay: a list whose items were left out on purpose, and the views that hold it (see <see cref="ShapeAround"/>).
    /// </summary>
    internal static IReadOnlyList<AndroidTreeNode> WithoutEmpty(IReadOnlyList<AndroidTreeNode> nodes, IReadOnlySet<int>? keep = null)
    {
        var indices = nodes.Select(node => node.Index).ToHashSet();
        var below = nodes.Where(node => node.Parent is { } up && indices.Contains(up)).ToLookup(node => node.Parent!.Value);
        var empty = new Dictionary<int, bool>();
        bool Empty(AndroidTreeNode node)
        {
            if (empty.TryGetValue(node.Index, out var known))
            {
                return known;
            }
            empty[node.Index] = false;
            var children = below[node.Index].ToArray();
            var result = keep?.Contains(node.Index) != true && node.Parent is { } up && indices.Contains(up) && !Says(node) && !Acts(node) &&
                (children.Length == 0 ? IsList(node) && node.ChildCount == 0 : children.All(Empty));
            empty[node.Index] = result;
            return result;
        }
        var gone = nodes.Where(Empty).Select(node => node.Index).ToHashSet();
        return gone.Count == 0 ? nodes : nodes.Where(node => !gone.Contains(node.Index)).ToArray();
    }

    private static bool Says(AndroidTreeNode node) => Clean(node.Text) is not null || Clean(node.ContentDescription) is not null ||
        Clean(node.Hint) is not null || Clean(node.PaneTitle) is not null || Clean(node.StateDescription) is not null ||
        Clean(node.Tooltip) is not null;

    private static bool Acts(AndroidTreeNode node) =>
        node.Clickable || node.LongClickable || node.ContextClickable || node.Checkable || node.Editable;

    /// <summary>Whether the node's class, by its last part, is one of Android's drawing surfaces or a class named for one.</summary>
    internal static bool Surface(AndroidTreeNode node) => node.ClassName?.Split('.').LastOrDefault() is { } name &&
        (name.EndsWith("TextureView", StringComparison.Ordinal) || name.EndsWith("SurfaceView", StringComparison.Ordinal));

    /// <summary>
    /// The shape of one part of the tree: the node <paramref name="target"/> finds and every node under it, as a panel's
    /// own part, without the screen behind it. Null when the node is not found or has nothing under it, because a lone node's
    /// role says too little to tell one panel from another.
    /// </summary>
    internal static string? PartShape(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget target)
    {
        if (AndroidScrollContainers.Locate(nodes, target, exactBounds: false) is not { } root)
        {
            return null;
        }
        var below = nodes.Where(node => node.Parent is not null).ToLookup(node => node.Parent!.Value);
        var part = new List<AndroidTreeNode>();
        var seen = new HashSet<int>();
        for (var stack = new Stack<AndroidTreeNode>([root]); stack.Count > 0;)
        {
            var node = stack.Pop();
            if (seen.Add(node.Index))
            {
                part.Add(node);
                foreach (var child in below[node.Index])
                {
                    stack.Push(child);
                }
            }
        }
        return part.Count < 2 ? null : ShapeOf(part.OrderBy(node => node.Index).ToArray());
    }

    internal static string ShapeOf(IReadOnlyList<AndroidTreeNode> nodes, IReadOnlySet<int>? keep = null)
    {
        nodes = WithoutEmpty(WithoutDrawn(nodes), keep);
        var children = nodes.Where(node => node.Parent is not null).GroupBy(node => node.Parent!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(node => node.Index).ToArray());
        var shapes = new Dictionary<int, string>();
        string Of(AndroidTreeNode node)
        {
            if (shapes.TryGetValue(node.Index, out var known))
            {
                return known;
            }
            var inner = children.TryGetValue(node.Index, out var below) ? below.Select(Of).ToList() : [];
            if (IsList(node))
            {
                // Runs of items with the same shape count once, so the number of items shown does not matter.
                inner = inner.Where((shape, at) => at == 0 || inner[at - 1] != shape).ToList();
            }
            var shape = Part(node) + (inner.Count > 0 ? "(" + string.Join(",", inner) + ")" : "");
            shapes[node.Index] = shape;
            return shape;
        }
        var indices = nodes.Select(node => node.Index).ToHashSet();
        return string.Join(";", nodes.Where(node => node.Parent is null || !indices.Contains(node.Parent.Value))
            .OrderBy(node => node.Index).Select(Of));
    }

    /// <summary>
    /// One node's part of the shape, without the nodes below it: its role, resource name and marks: h for a heading,
    /// e for an editable field, l for a scrolling container and n for an item Android reports as not important for
    /// accessibility.
    /// </summary>
    internal static string Part(AndroidTreeNode node)
    {
        var role = node.ClassName?.Split('.').LastOrDefault() is { Length: > 0 } name ? name : "item";
        var id = node.ViewId?.Split(":id/").LastOrDefault() is { Length: > 0 } resource ? "#" + resource : "";
        var marks = (node.Heading ? "h" : "") + (node.Editable ? "e" : "") + (IsList(node) ? "l" : "") +
            (node.ImportantForAccessibility ? "" : "n");
        return role + id + (marks.Length > 0 ? "!" + marks : "");
    }

    private static bool IsList(AndroidTreeNode node) => node.Scrollable || node.CollectionInfo is not null;

    private static string? Clean(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();
}
