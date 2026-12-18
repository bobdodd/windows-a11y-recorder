using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>How a segment of a mapped screen was placed against the one before it.</summary>
public enum AndroidSegmentPlacing
{
    /// <summary>The first segment, where mapping began: the origin of the stitched screen.</summary>
    Start,
    /// <summary>By the shift of the container's items matched across the steps between the two segments (observation).</summary>
    Items,
    /// <summary>By the distance Android's scroll events from the container gave, as no item matched (inference).</summary>
    Android,
    /// <summary>Not placed: no item matched and Android gave no distance, or the segment before was not placed.</summary>
    NotPlaced,
}

/// <summary>
/// One segment of a mapped screen, placed in the stitched screen: how far the content had moved on from the first
/// segment, in pixels, positive right or down, and how that was found. <paramref name="Stepped"/> is how far it moved on
/// from the segment before, along the way the container scrolls; <paramref name="Android"/> is the distance Android's
/// scroll events gave for that, where they gave one, for checking a placing by items.
/// </summary>
public sealed record AndroidStitchedSegment(int Number, int? OffsetX, int? OffsetY, AndroidSegmentPlacing PlacedBy, int Matched,
    int? Android, int? Stepped = null)
{
    public bool Placed => PlacedBy != AndroidSegmentPlacing.NotPlaced;

    /// <summary>
    /// For a view testing scrolled the list to, not a segment mapping stepped to: the input after which its tree was read,
    /// in words, such as "Tab 13"; null for a mapped segment.
    /// </summary>
    public string? Found { get; init; }

    /// <summary>For a view testing scrolled to, what it was placed against, in words, such as "segment 2"; null otherwise.</summary>
    public string? Against { get; init; }
}

/// <summary>
/// A view of a mapped list that testing scrolled to: the last tree read after an input that scrolled it, which passed
/// every check that the phone was still on the screen, with its picture where it lines up with the phone's screen, the
/// list's scroll events since the view before, the input in words, and the screen as testing began. Views between two
/// of the recorder's returns to the start share <paramref name="Episode"/>.
/// </summary>
internal sealed record AndroidListView(string Input, int Episode, IReadOnlyList<AndroidTreeNode> Nodes, AndroidScrollTarget Target,
    AndroidLivePreviewFrame? Frame, IReadOnlyList<AndroidAccessibilityEvent> Scrolls, IReadOnlyList<AndroidTreeNode> Start);

/// <summary>What a node is in the stitched screen.</summary>
public enum AndroidStitchedRole
{
    /// <summary>The mapped container, or a node that holds it: the frame the content scrolls in.</summary>
    Frame,
    /// <summary>Outside the container and where it was, with the same words, in every placed segment, as a top or bottom bar.</summary>
    Fixed,
    /// <summary>Outside the container but not the same in every placed segment; kept as the first segment showed it.</summary>
    Changed,
    /// <summary>In the container's content, placed by its segment's offset.</summary>
    Content,
    /// <summary>
    /// In the container, but at the same place on the screen across a step that moved the content, as a header that
    /// sticks to the top of a list does.
    /// </summary>
    Sticky,
    /// <summary>
    /// Outside the container and the nodes that hold it, in its window, but over its box, as an app's bar drawn over the
    /// top or bottom of a list is: kept once, as the first segment showed it, at its place when it lies nearer the
    /// container's start and after the content when it lies nearer its end.
    /// </summary>
    Overlay,
}

/// <summary>
/// A node of the stitched screen: the node as its segment's tree gave it, where it lies in the stitched screen, which
/// is the first segment's screen with the container's content laid out at full length, and the segment it was taken
/// from, which is the one that showed it most whole.
/// </summary>
public sealed record AndroidStitchedNode(AndroidTreeNode Node, AndroidNodeBounds Bounds, int Segment, AndroidStitchedRole Role);

/// <summary>
/// The segments of a mapped screen stitched into one (stage 3, step 4 of
/// docs/architecture/android-screen-understanding-plan.md): each segment placed by the shift of items matched across
/// the steps from the segment before, or by Android's scroll distance where no item matched, and their trees joined
/// with nodes that do not move kept once.
/// </summary>
public sealed record AndroidScreenStitch(IReadOnlyList<AndroidStitchedSegment> Segments, IReadOnlyList<AndroidStitchedNode> Nodes)
{
    /// <summary>
    /// One segment as mapping saw it: its tree, the container in it, the container's scroll events since the segment
    /// before, and its picture where it lines up with the phone's screen.
    /// </summary>
    internal sealed record Piece(int Number, IReadOnlyList<AndroidTreeNode> Nodes, AndroidScrollTarget Target,
        IReadOnlyList<AndroidAccessibilityEvent> Scrolls, AndroidLivePreviewFrame? Frame = null)
    {
        /// <summary>
        /// The settled snapshot the segment was read from, for the model to read the segment and for testing to scroll the
        /// list back to it (stage 3, steps 5 and 6); null where it was not kept.
        /// </summary>
        public AndroidInteractionSnapshot? Shot { get; init; }
    }

    /// <summary>The placed segments' pictures joined, or null when the first segment has no picture that lines up with the screen.</summary>
    public AndroidStitchedPicture? Picture { get; init; }

    /// <summary>The stitched screen's length along the way the container scrolls, past the first segment's, in pixels.</summary>
    public int Extra => Segments.Where(segment => segment.Placed).Select(segment => Math.Max(segment.OffsetX!.Value, segment.OffsetY!.Value))
        .DefaultIfEmpty(0).Max();

    /// <summary>How many views testing scrolled the list to, of which none, some or all were added as segments.</summary>
    public int Tested { get; init; }

    /// <summary>Views testing scrolled to that showed no part of the list past what was stitched before them.</summary>
    public int TestedWithin { get; init; }

    /// <summary>
    /// Where each view testing scrolled the list to was placed, in the order read, as the offset of the list from where
    /// the first mapped segment shows it, or null for a view not placed.
    /// </summary>
    internal IReadOnlyList<(int X, int Y)?> TestedAt { get; init; } = [];

    /// <summary>Views testing scrolled to that could not be placed.</summary>
    public int TestedNotPlaced { get; init; }

    /// <summary>
    /// Stitches mapping's segments and, after them, every view testing scrolled the list to that showed part of it past
    /// what was stitched before that view, so the stitched screen holds all of the list the run reached.
    /// </summary>
    internal static AndroidScreenStitch Build(IReadOnlyList<Piece> mapped, AndroidScrollAxis axis, IReadOnlyList<AndroidListView>? tested = null)
    {
        var pieces = mapped.ToList();
        var segments = new List<AndroidStitchedSegment>();
        int? lastScroll = null;
        for (var place = 0; place < pieces.Count; place++)
        {
            var piece = pieces[place];
            var reported = Reported(piece.Scrolls, axis, ref lastScroll);
            if (place == 0)
            {
                segments.Add(new(piece.Number, 0, 0, AndroidSegmentPlacing.Start, 0, null));
                continue;
            }
            var before = segments[^1];
            if (!before.Placed)
            {
                segments.Add(new(piece.Number, null, null, AndroidSegmentPlacing.NotPlaced, 0, reported));
                continue;
            }
            var movement = AndroidScrollMovement.Compare(pieces[place - 1].Nodes, piece.Nodes, pieces[place - 1].Target);
            if (movement.Shifted)
            {
                segments.Add(new(piece.Number, before.OffsetX - movement.ShiftX, before.OffsetY - movement.ShiftY, AndroidSegmentPlacing.Items,
                    movement.Agreeing, reported, axis == AndroidScrollAxis.Horizontal ? -movement.ShiftX : -movement.ShiftY));
            }
            else if (reported is { } distance)
            {
                var (x, y) = axis == AndroidScrollAxis.Horizontal ? (distance, 0) : (0, distance);
                segments.Add(new(piece.Number, before.OffsetX + x, before.OffsetY + y, AndroidSegmentPlacing.Android, 0, reported, distance));
            }
            else
            {
                segments.Add(new(piece.Number, null, null, AndroidSegmentPlacing.NotPlaced, 0, null));
            }
        }
        var (within, notPlaced) = (0, 0);
        (int X, int Y)?[] testedAt = [];
        if (tested is { Count: > 0 })
        {
            foreach (var (piece, segment) in PlaceTested(pieces, segments, tested, axis, out within, out notPlaced, out testedAt))
            {
                pieces.Add(piece);
                segments.Add(segment);
            }
        }
        var placed = pieces.Zip(segments).Where(pair => pair.Second.Placed).ToArray();
        var parts = placed.Select(pair => Parts(pair.First)).ToArray();
        var sticky = Sticky(placed, parts);
        var overlays = placed.Select((pair, place) => Overlays(pair.First, parts[place].Inside)).ToArray();
        var stitch = new AndroidScreenStitch(segments, Join(placed, parts, sticky, overlays.Length > 0 ? overlays[0] : [], axis));
        var across = axis == AndroidScrollAxis.Horizontal;
        var sources = placed.Select((pair, place) => new AndroidStitchedPicture.Source(pair.Second.Number, pair.First.Frame,
            ContainerBounds(pair.First), across ? pair.Second.OffsetX!.Value : pair.Second.OffsetY!.Value,
            place == 0 ? [] : [.. pair.First.Nodes.Where(node => parts[place].Inside.Contains(node.Index) && node.VisibleToUser &&
                sticky.Contains(Identity(node))).Select(node => node.Bounds)],
            [.. pair.First.Nodes.Where(node => overlays[place].Contains(node.Index)).Select(node => node.Bounds)],
            Highlight(pair.First))).ToArray();
        return stitch with
        {
            Picture = AndroidStitchedPicture.Join(sources, axis, stitch.Extra), Tested = tested?.Count ?? 0, TestedWithin = within,
            TestedNotPlaced = notPlaced, TestedAt = testedAt
        };
    }

    /// <summary>
    /// Places each view testing scrolled the list to, in the order they were read: against the view before it since the
    /// recorder last returned the list to the start, or, for the first, against the screen as testing began, which is
    /// placed against mapping's segments; by the shift of the items matched in both, or, where none matched, by the sum
    /// of the distances Android's scroll events gave since, or else against any view placed already that shares items
    /// with it, latest first. A view none of these placed is tried again once the rest are placed, against the view
    /// before it if that is placed now, or else against any view placed, later ones too, as a view the next input moved
    /// the list on from can share items with views read after it that it shares with none read before; this goes on
    /// until a round places none. A placed view becomes a segment when it reaches further along the list than every
    /// segment before it; the rest are counted. Items are matched as a step's are (see
    /// <see cref="AndroidScrollMovement.Compare"/>), and a view whose items stayed put is placed where they are.
    /// </summary>
    private static List<(Piece Piece, AndroidStitchedSegment Segment)> PlaceTested(List<Piece> pieces, List<AndroidStitchedSegment> segments,
        IReadOnlyList<AndroidListView> tested, AndroidScrollAxis axis, out int within, out int notPlaced, out (int X, int Y)?[] places)
    {
        (within, notPlaced) = (0, 0);
        places = new (int X, int Y)?[tested.Count];
        var across = axis == AndroidScrollAxis.Horizontal;
        int Along(int x, int y) => across ? x : y;
        var known = pieces.Zip(segments).Where(pair => pair.Second.Placed)
            .Select(pair => (pair.First.Nodes, pair.First.Target, X: pair.Second.OffsetX!.Value, Y: pair.Second.OffsetY!.Value,
                Name: $"segment {pair.Second.Number}")).ToList();
        if (known.Count == 0)
        {
            notPlaced = tested.Count;
            return [];
        }
        var placesAt = places;
        var far = known.Max(entry => Along(entry.X, entry.Y));
        var number = segments.Max(segment => segment.Number);
        var added = new List<(Piece, AndroidStitchedSegment)>();
        var starts = new Dictionary<IReadOnlyList<AndroidTreeNode>, (int X, int Y)?>(ReferenceEqualityComparer.Instance);
        AndroidListView? before = null;
        (int X, int Y)? beforeAt = null;
        var inside = 0;
        var pending = new List<int>();
        // Counts a placed view, as a segment when it reaches further than every one before it.
        void Placed(int index, (int X, int Y, int Matched, string Name, AndroidSegmentPlacing By) placedAt)
        {
            var view = tested[index];
            placesAt[index] = (placedAt.X, placedAt.Y);
            known.Add((view.Nodes, view.Target, placedAt.X, placedAt.Y, $"the view after {view.Input}"));
            if (Along(placedAt.X, placedAt.Y) <= far)
            {
                inside++;
                return;
            }
            far = Along(placedAt.X, placedAt.Y);
            number++;
            added.Add((new Piece(number, view.Nodes, view.Target, view.Scrolls, view.Frame),
                new AndroidStitchedSegment(number, placedAt.X, placedAt.Y, placedAt.By, placedAt.Matched, null)
                {
                    Found = view.Input, Against = placedAt.Name
                }));
        }
        for (var index = 0; index < tested.Count; index++)
        {
            var view = tested[index];
            var chained = before is not null && ReferenceEquals(before.Start, view.Start) && before.Episode == view.Episode;
            (IReadOnlyList<AndroidTreeNode> Nodes, int X, int Y, string Name)? basis = null;
            if (chained && beforeAt is { } at)
            {
                basis = (before!.Nodes, at.X, at.Y, $"the view after {before.Input}");
            }
            else if (!chained)
            {
                if (!starts.TryGetValue(view.Start, out var start))
                {
                    start = Against(known, view.Start, view.Target) is { } found ? (found.X, found.Y) : null;
                    starts[view.Start] = start;
                    if (start is { } shown)
                    {
                        known.Add((view.Start, view.Target, shown.X, shown.Y, "the screen as testing began"));
                    }
                }
                if (start is { } origin)
                {
                    basis = (view.Start, origin.X, origin.Y, "the screen as testing began");
                }
            }
            (int X, int Y, int Matched, string Name, AndroidSegmentPlacing By)? place = null;
            if (basis is { } from)
            {
                if (Match(from.Nodes, view.Nodes, view.Target) is { } shift)
                {
                    place = (from.X - shift.X, from.Y - shift.Y, shift.Matched, from.Name, AndroidSegmentPlacing.Items);
                }
                else if (Summed(view.Scrolls, axis) is { } distance)
                {
                    place = (from.X + (across ? distance : 0), from.Y + (across ? 0 : distance), 0, from.Name, AndroidSegmentPlacing.Android);
                }
            }
            if (place is null && Against(known, view.Nodes, view.Target) is { } other)
            {
                place = (other.X, other.Y, other.Matched, other.Name, AndroidSegmentPlacing.Items);
            }
            before = view;
            beforeAt = place is { } p ? (p.X, p.Y) : null;
            if (place is { } placedAt)
            {
                Placed(index, placedAt);
            }
            else
            {
                pending.Add(index);
            }
        }
        for (var placing = true; placing && pending.Count > 0;)
        {
            placing = false;
            foreach (var index in pending.ToArray())
            {
                var view = tested[index];
                var previous = index > 0 ? tested[index - 1] : null;
                (int X, int Y, int Matched, string Name, AndroidSegmentPlacing By)? place = null;
                if (previous is not null && ReferenceEquals(previous.Start, view.Start) && previous.Episode == view.Episode &&
                    placesAt[index - 1] is { } from)
                {
                    var name = $"the view after {previous.Input}";
                    place = Match(previous.Nodes, view.Nodes, view.Target) is { } shift ?
                        (from.X - shift.X, from.Y - shift.Y, shift.Matched, name, AndroidSegmentPlacing.Items) :
                        Summed(view.Scrolls, axis) is { } distance ?
                            (from.X + (across ? distance : 0), from.Y + (across ? 0 : distance), 0, name, AndroidSegmentPlacing.Android) :
                            null;
                }
                if (place is null && Against(known, view.Nodes, view.Target) is { } other)
                {
                    place = (other.X, other.Y, other.Matched, other.Name, AndroidSegmentPlacing.Items);
                }
                if (place is { } placedAt)
                {
                    pending.Remove(index);
                    Placed(index, placedAt);
                    placing = true;
                }
            }
        }
        (within, notPlaced) = (inside, pending.Count);
        return added;
    }

    /// <summary>Where a tree lies against the latest of the views placed already that shares items with it; null for none.</summary>
    private static (int X, int Y, int Matched, string Name)? Against(
        IReadOnlyList<(IReadOnlyList<AndroidTreeNode> Nodes, AndroidScrollTarget Target, int X, int Y, string Name)> known,
        IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget target)
    {
        for (var at = known.Count - 1; at >= 0; at--)
        {
            if (Match(known[at].Nodes, nodes, target) is { } shift)
            {
                return (known[at].X - shift.X, known[at].Y - shift.Y, shift.Matched, known[at].Name);
            }
        }
        return null;
    }

    /// <summary>
    /// How far the items moved from one tree to the other, when items were matched in both and at least half of them
    /// moved together, by any distance, as none at all where they stayed put; null otherwise.
    /// </summary>
    private static (int X, int Y, int Matched)? Match(IReadOnlyList<AndroidTreeNode> before, IReadOnlyList<AndroidTreeNode> after,
        AndroidScrollTarget target)
    {
        var movement = AndroidScrollMovement.Compare(before, after, target);
        return movement is { Found: true, Agreeing: > 0 } && movement.Agreeing * 2 >= movement.Matched ?
            (movement.ShiftX, movement.ShiftY, movement.Agreeing) : null;
    }

    /// <summary>
    /// The sum of the scroll distances Android's events gave along the way the list scrolls, where every event gives one;
    /// null when there are none, any gives -1 for a distance it does not know, or they come to 0.
    /// </summary>
    private static int? Summed(IReadOnlyList<AndroidAccessibilityEvent> scrolls, AndroidScrollAxis axis)
    {
        var across = axis == AndroidScrollAxis.Horizontal;
        if (scrolls.Count == 0 || scrolls.Any(entry => (across ? entry.ScrollDeltaX : entry.ScrollDeltaY) == -1))
        {
            return null;
        }
        var sum = scrolls.Sum(entry => across ? entry.ScrollDeltaX : entry.ScrollDeltaY);
        return sum == 0 ? null : sum;
    }

    /// <summary>
    /// The places of the nodes in a segment's tree drawn over the container: in the container's window and shown, not in
    /// the container's content, and over part of the container's box. One over all of its box is taken as one that holds
    /// the screen's parts, as a frame that holds a floating button does, since one that hid all of the box would hide the
    /// list; so are the container and the nodes that hold it. Android's own bars are in windows of their own, so they are
    /// never among them.
    /// </summary>
    private static HashSet<int> Overlays(Piece piece, HashSet<int> inside)
    {
        if (AndroidScrollContainers.Locate(piece.Nodes, piece.Target, exactBounds: false) is not { } container)
        {
            return [];
        }
        var box = container.Bounds;
        return [.. piece.Nodes.Where(node => node.WindowId == container.WindowId && node.VisibleToUser && !inside.Contains(node.Index) &&
            Math.Max(node.Bounds.Left, box.Left) < Math.Min(node.Bounds.Right, box.Right) &&
            Math.Max(node.Bounds.Top, box.Top) < Math.Min(node.Bounds.Bottom, box.Bottom) &&
            !(node.Bounds.Left <= box.Left && node.Bounds.Top <= box.Top && node.Bounds.Right >= box.Right && node.Bounds.Bottom >= box.Bottom))
            .Select(node => node.Index)];
    }

    /// <summary>
    /// The bounds of the nodes in a tree drawn over the container, by the same rule the stitch uses to leave them out of
    /// its picture: an item under one is not seen whole there.
    /// </summary>
    internal static IReadOnlyList<AndroidNodeBounds> DrawnOver(IReadOnlyList<AndroidTreeNode> nodes, AndroidScrollTarget target)
    {
        var piece = new Piece(0, nodes, target, []);
        var over = Overlays(piece, Parts(piece).Inside);
        return [.. nodes.Where(node => over.Contains(node.Index)).Select(node => node.Bounds)];
    }

    /// <summary>
    /// The box of the node a screen reader's focus is on in a segment's tree, cut to the container's box, with its name:
    /// Android draws the focus highlight inside that box, so the segment's picture there is not the app's alone. Null when
    /// no single node shown in the container's window has that focus, or its box misses the container's.
    /// </summary>
    private static (AndroidNodeBounds Box, string Name)? Highlight(Piece piece)
    {
        if (AndroidScrollContainers.Locate(piece.Nodes, piece.Target, exactBounds: false) is not { } container ||
            piece.Nodes.Where(node => node.AccessibilityFocused && node.VisibleToUser && node.WindowId == container.WindowId).Take(2)
                .ToArray() is not [var focused] ||
            AndroidInteractionInventory.Intersection(focused.Bounds, container.Bounds) is not { } box)
        {
            return null;
        }
        return (box, AndroidTalkBackExploration.StopLabel(focused, piece.Nodes));
    }

    /// <summary>Whether a node over the container lies nearer its start than its end, along the way it scrolls.</summary>
    internal static bool Leading(AndroidNodeBounds bounds, AndroidNodeBounds container, bool across) => across ?
        bounds.Left + bounds.Right < container.Left + container.Right : bounds.Top + bounds.Bottom < container.Top + container.Bottom;

    private static AndroidNodeBounds ContainerBounds(Piece piece) =>
        AndroidScrollContainers.Locate(piece.Nodes, piece.Target, exactBounds: false)?.Bounds ?? piece.Target.Bounds;

    /// <summary>
    /// The sticky nodes' kinds and words: the only one with its kind and words in the container on both sides of a step,
    /// at the same place on the screen. Each placed segment is placed by a step that moved the content, so its offset
    /// differs from the one before.
    /// </summary>
    private static HashSet<(string?, string?, string?, string?, int?, int?)> Sticky((Piece First, AndroidStitchedSegment Second)[] placed,
        (HashSet<int> Inside, HashSet<int> Frame)[] parts)
    {
        var sticky = new HashSet<(string?, string?, string?, string?, int?, int?)>();
        for (var place = 1; place < placed.Length; place++)
        {
            var (before, after) = (placed[place - 1], placed[place]);
            var earlier = Unique(before.First.Nodes.Where(node => parts[place - 1].Inside.Contains(node.Index) && node.VisibleToUser));
            foreach (var (identity, node) in Unique(after.First.Nodes.Where(node => parts[place].Inside.Contains(node.Index) && node.VisibleToUser)))
            {
                if (earlier.TryGetValue(identity, out var was) && Same(was.Bounds, node.Bounds))
                {
                    sticky.Add(identity);
                }
            }
        }
        return sticky;
    }

    /// <summary>
    /// The distance the container's scroll events gave since the segment before, along the way it scrolls: the change in
    /// its scroll position where Android gives a scroll range, as a scroll view does, so the position is in pixels; or
    /// else the sum of the scroll distances the events give, where every event gives one. Android gives -1 for a
    /// distance it does not know, so an event that gives -1 makes the sum unknown. Null when neither is known, or when
    /// it comes to 0.
    /// <paramref name="lastScroll"/> carries the last scroll position known, from segment to segment.
    /// </summary>
    private static int? Reported(IReadOnlyList<AndroidAccessibilityEvent> scrolls, AndroidScrollAxis axis, ref int? lastScroll)
    {
        var across = axis == AndroidScrollAxis.Horizontal;
        int? distance = null;
        var ranged = scrolls.Where(entry => (across ? entry.MaxScrollX : entry.MaxScrollY) > 0).ToArray();
        if (ranged.Length > 0)
        {
            var now = across ? ranged[^1].ScrollX : ranged[^1].ScrollY;
            distance = lastScroll is { } then ? now - then : null;
            lastScroll = now;
        }
        else if (scrolls.Count > 0)
        {
            lastScroll = null;
        }
        if (distance is null && scrolls.Count > 0 && scrolls.All(entry => (across ? entry.ScrollDeltaX : entry.ScrollDeltaY) != -1))
        {
            distance = scrolls.Sum(entry => across ? entry.ScrollDeltaX : entry.ScrollDeltaY);
        }
        // Segments are a step apart that brought new items, so the content moved: a distance of 0 says only that Android
        // gave none, as an older phone app that does not send it would.
        return distance is 0 ? null : distance;
    }

    private static (string?, string?, string?, string?, int?, int?) Identity(AndroidTreeNode node) =>
        (node.ClassName, node.ViewId, node.Text, node.ContentDescription, node.CollectionItemInfo?.RowIndex, node.CollectionItemInfo?.ColumnIndex);

    private static bool Same(AndroidNodeBounds one, AndroidNodeBounds other) =>
        Math.Abs(one.Left - other.Left) <= 1 && Math.Abs(one.Top - other.Top) <= 1 && Math.Abs(one.Right - other.Right) <= 1 &&
        Math.Abs(one.Bottom - other.Bottom) <= 1;

    private static long Area(AndroidNodeBounds bounds) => (long)Math.Max(0, bounds.Right - bounds.Left) * Math.Max(0, bounds.Bottom - bounds.Top);

    /// <summary>The container in a segment's tree, the nodes inside it, and the container with the nodes that hold it.</summary>
    private static (HashSet<int> Inside, HashSet<int> Frame) Parts(Piece piece)
    {
        var (inside, frame) = (new HashSet<int>(), new HashSet<int>());
        if (AndroidScrollContainers.Locate(piece.Nodes, piece.Target, exactBounds: false) is not { } container)
        {
            return (inside, frame);
        }
        var byIndex = piece.Nodes.ToDictionary(node => node.Index);
        for (int? at = container.Index; at is { } index && byIndex.TryGetValue(index, out var node); at = node.Parent)
        {
            frame.Add(index);
        }
        foreach (var node in piece.Nodes.OrderBy(node => node.Index))
        {
            if (node.Parent is { } parent && (parent == container.Index || inside.Contains(parent)))
            {
                inside.Add(node.Index);
            }
        }
        return (inside, frame);
    }

    /// <summary>
    /// Joins the placed segments' trees. Nodes outside the container come from the first segment, marked fixed when every
    /// placed segment has a node with the same words and kind at the same place, so a bar is kept once. Nodes inside it
    /// come from every placed segment, moved by its offset; one seen in more than one segment, with the same kind, words
    /// and Android position at the same stitched place, is kept once, from the segment that showed it most whole. A node
    /// inside the container that is the only one with its kind and words on both sides of a step that moved the content,
    /// and stayed at the same place on the screen, is kept once, as the first segment showed it, and marked sticky.
    /// Nodes below or right of the container that are fixed or changed are moved by the stitched length, so they follow
    /// the content as they would on a screen shown whole. Nodes drawn over the container's box come from the first
    /// segment, at their place when they lie nearer its start and moved by the stitched length when nearer its end, as
    /// the joined picture draws them.
    /// </summary>
    private static IReadOnlyList<AndroidStitchedNode> Join((Piece First, AndroidStitchedSegment Second)[] placed,
        (HashSet<int> Inside, HashSet<int> Frame)[] parts, HashSet<(string?, string?, string?, string?, int?, int?)> sticky,
        HashSet<int> overlays, AndroidScrollAxis axis)
    {
        if (placed.Length == 0)
        {
            return [];
        }
        var first = placed[0].First;
        var container = AndroidScrollContainers.Locate(first.Nodes, first.Target, exactBounds: false)?.Bounds ?? first.Target.Bounds;
        var (extraX, extraY) = (placed.Max(pair => pair.Second.OffsetX!.Value), placed.Max(pair => pair.Second.OffsetY!.Value));
        var nodes = new List<AndroidStitchedNode>();
        foreach (var node in first.Nodes)
        {
            if (parts[0].Inside.Contains(node.Index))
            {
                continue;
            }
            if (parts[0].Frame.Contains(node.Index))
            {
                nodes.Add(new(node, Grown(node.Bounds, container, extraX, extraY, frame: true), placed[0].Second.Number, AndroidStitchedRole.Frame));
                continue;
            }
            if (overlays.Contains(node.Index))
            {
                var (dx, dy) = Leading(node.Bounds, container, axis == AndroidScrollAxis.Horizontal) ? (0, 0) :
                    axis == AndroidScrollAxis.Horizontal ? (Math.Max(0, extraX), 0) : (0, Math.Max(0, extraY));
                nodes.Add(new(node, new(node.Bounds.Left + dx, node.Bounds.Top + dy, node.Bounds.Right + dx, node.Bounds.Bottom + dy),
                    placed[0].Second.Number, AndroidStitchedRole.Overlay));
                continue;
            }
            var unmoved = placed.Skip(1).Select((pair, place) => (pair, parts[place + 1])).All(entry => entry.pair.First.Nodes.Any(other =>
                !entry.Item2.Inside.Contains(other.Index) && Identity(other) == Identity(node) && Same(other.Bounds, node.Bounds)));
            nodes.Add(new(node, Grown(node.Bounds, container, extraX, extraY, frame: false), placed[0].Second.Number,
                unmoved ? AndroidStitchedRole.Fixed : AndroidStitchedRole.Changed));
        }
        var content = new List<(AndroidStitchedNode Node, bool CutStart, bool CutEnd)>();
        var stuck = new HashSet<(string?, string?, string?, string?, int?, int?)>();
        var across = axis == AndroidScrollAxis.Horizontal;
        for (var place = 0; place < placed.Length; place++)
        {
            var (piece, segment) = placed[place];
            var edge = AndroidScrollContainers.Locate(piece.Nodes, piece.Target, exactBounds: false)?.Bounds ?? piece.Target.Bounds;
            foreach (var node in piece.Nodes.Where(node => parts[place].Inside.Contains(node.Index) && node.VisibleToUser))
            {
                var identity = Identity(node);
                if (sticky.Contains(identity))
                {
                    if (stuck.Add(identity))
                    {
                        content.Add((new(node, node.Bounds, segment.Number, AndroidStitchedRole.Sticky), false, false));
                    }
                    continue;
                }
                var bounds = new AndroidNodeBounds(node.Bounds.Left + segment.OffsetX!.Value, node.Bounds.Top + segment.OffsetY!.Value,
                    node.Bounds.Right + segment.OffsetX.Value, node.Bounds.Bottom + segment.OffsetY.Value);
                // A node that meets the container's edge along the way it scrolls may be cut there.
                var (cutStart, cutEnd) = across ? (node.Bounds.Left <= edge.Left + 1, node.Bounds.Right >= edge.Right - 1) :
                    (node.Bounds.Top <= edge.Top + 1, node.Bounds.Bottom >= edge.Bottom - 1);
                var seen = content.FindIndex(entry => entry.Node.Role == AndroidStitchedRole.Content && Identity(entry.Node.Node) == identity &&
                    OneNode(entry.Node.Bounds, entry.CutStart, entry.CutEnd, bounds, cutStart, cutEnd, across));
                if (seen < 0)
                {
                    content.Add((new(node, bounds, segment.Number, AndroidStitchedRole.Content), cutStart, cutEnd));
                    continue;
                }
                var was = content[seen];
                var union = Union(was.Node.Bounds, bounds);
                // Taken from the segment that showed it most whole, with the extent of every part seen.
                var kept = Area(node.Bounds) > Area(was.Node.Node.Bounds) ? new AndroidStitchedNode(node, union, segment.Number, AndroidStitchedRole.Content) :
                    was.Node with { Bounds = union };
                var (start, end) = across ? (union.Left, union.Right) : (union.Top, union.Bottom);
                content[seen] = (kept, (across ? was.Node.Bounds.Left : was.Node.Bounds.Top) == start ? was.CutStart && (!(across ? bounds.Left == start : bounds.Top == start) || cutStart) : cutStart,
                    (across ? was.Node.Bounds.Right : was.Node.Bounds.Bottom) == end ? was.CutEnd && (!(across ? bounds.Right == end : bounds.Bottom == end) || cutEnd) : cutEnd);
            }
        }
        nodes.AddRange(content.Select(entry => entry.Node));
        return nodes;
    }

    private static Dictionary<(string?, string?, string?, string?, int?, int?), AndroidTreeNode> Unique(IEnumerable<AndroidTreeNode> nodes) =>
        nodes.GroupBy(Identity).Where(group => group.Count() == 1).ToDictionary(group => group.Key, group => group.Single());

    /// <summary>
    /// Whether two placings, with the same kind, words and Android position, are one node: across the way the container
    /// scrolls they cover the same span within 2 pixels; along it they overlap or meet, and either start or end within 2
    /// pixels of each other, or each is cut by the container's edge where they meet, as the two parts of an item that
    /// one segment showed cut by its end and the next cut by its start. Two whole items with the same words one after
    /// the other meet but share neither edge, so they stay two.
    /// </summary>
    private static bool OneNode(AndroidNodeBounds one, bool oneCutStart, bool oneCutEnd, AndroidNodeBounds other, bool otherCutStart,
        bool otherCutEnd, bool across)
    {
        var (start1, end1, start2, end2) = across ? (one.Left, one.Right, other.Left, other.Right) : (one.Top, one.Bottom, other.Top, other.Bottom);
        var (side1, sideEnd1, side2, sideEnd2) = across ? (one.Top, one.Bottom, other.Top, other.Bottom) : (one.Left, one.Right, other.Left, other.Right);
        if (Math.Abs(side1 - side2) > 2 || Math.Abs(sideEnd1 - sideEnd2) > 2 || start1 > end2 || start2 > end1)
        {
            return false;
        }
        return Math.Abs(start1 - start2) <= 2 || Math.Abs(end1 - end2) <= 2 ||
            (Math.Abs(end1 - start2) <= 2 && oneCutEnd && otherCutStart) || (Math.Abs(end2 - start1) <= 2 && otherCutEnd && oneCutStart) ||
            (start2 < end1 && start1 < end2 && ((oneCutEnd && otherCutStart) || (otherCutEnd && oneCutStart)));
    }

    private static AndroidNodeBounds Union(AndroidNodeBounds one, AndroidNodeBounds other) =>
        new(Math.Min(one.Left, other.Left), Math.Min(one.Top, other.Top), Math.Max(one.Right, other.Right), Math.Max(one.Bottom, other.Bottom));

    /// <summary>
    /// Where a node outside the content lies in the stitched screen: below or right of the container it moves on by the
    /// stitched length; the container and the nodes that hold it grow by it; anything else stays.
    /// </summary>
    private static AndroidNodeBounds Grown(AndroidNodeBounds bounds, AndroidNodeBounds container, int extraX, int extraY, bool frame)
    {
        if (frame)
        {
            return new(bounds.Left, bounds.Top, bounds.Right + Math.Max(0, extraX), bounds.Bottom + Math.Max(0, extraY));
        }
        var dx = bounds.Left >= container.Right ? Math.Max(0, extraX) : 0;
        var dy = bounds.Top >= container.Bottom ? Math.Max(0, extraY) : 0;
        return new(bounds.Left + dx, bounds.Top + dy, bounds.Right + dx, bounds.Bottom + dy);
    }

    /// <summary>The stitch in words, for the report, each line with its evidence status.</summary>
    public IReadOnlyList<string> Lines()
    {
        var lines = new List<string>();
        foreach (var segment in Segments)
        {
            if (segment.Found is { } found)
            {
                lines.Add($"Segment {segment.Number} is a view testing scrolled the list to, the last tree read after {found}: it is placed " +
                    $"{Along(segment)} " + (segment.PlacedBy == AndroidSegmentPlacing.Items ?
                        $"by the shift of {(segment.Matched == 1 ? "1 item" : $"{segment.Matched} items")} matched with {segment.Against} " +
                            "(observation from the tree)." :
                        $"by the distance Android's scroll events from the container gave since {segment.Against}, as no item was in view " +
                            "whole in both (inference from Android's report)."));
                continue;
            }
            lines.Add(segment.PlacedBy switch
            {
                AndroidSegmentPlacing.Start => $"Segment {segment.Number} is where mapping began, the origin of the stitched screen.",
                AndroidSegmentPlacing.Items => $"Segment {segment.Number} is placed {Along(segment)} by the shift of " +
                    $"{(segment.Matched == 1 ? "1 item" : $"{segment.Matched} items")} matched across the steps from the segment before " +
                    "(observation from the tree)" + Check(segment) + ".",
                AndroidSegmentPlacing.Android => $"Segment {segment.Number} is placed {Along(segment)} by the distance Android's scroll " +
                    "events from the container gave since the segment before, as no item was in view whole in both (inference from " +
                    "Android's report).",
                _ => $"Segment {segment.Number} was not placed: " + (Segments.TakeWhile(other => other != segment).LastOrDefault() is { Placed: false } ?
                    "the segment before it was not placed." :
                    "no item was in view whole in it and in the segment before, and Android's scroll events gave no distance.") +
                    " Its nodes are left out of the stitched tree.",
            });
        }
        if (Tested > 0)
        {
            lines.Add(TestedLine());
        }
        var count = (AndroidStitchedRole role) => Nodes.Count(node => node.Role == role);
        var fixedWords = Nodes.Where(node => node.Role == AndroidStitchedRole.Fixed && Words(node.Node) is not null)
            .Select(node => $"\"{Words(node.Node)}\"").Take(3).ToArray();
        lines.Add($"The stitched tree holds {Plural(Nodes.Count, "node")} from {Plural(Segments.Count(segment => segment.Placed), "placed segment")}" +
            $", {Plural(Extra, "pixel")} longer than the first: {Plural(count(AndroidStitchedRole.Content), "node")} in the container's content, " +
            $"{Plural(count(AndroidStitchedRole.Fixed), "node")} outside it that stayed where " +
            (count(AndroidStitchedRole.Fixed) == 1 ? "it was in every segment and is kept once" : "they were in every segment and are kept once") +
            (fixedWords.Length > 0 ? $", such as {string.Join(", ", fixedWords)}" : "") +
            (count(AndroidStitchedRole.Sticky) > 0 ? $", {Plural(count(AndroidStitchedRole.Sticky), "node")} in the container that stayed at the " +
                "same place on the screen while its content moved, as a sticky header does" : "") +
            (count(AndroidStitchedRole.Changed) > 0 ? $", {Plural(count(AndroidStitchedRole.Changed), "node")} outside it that changed between " +
                $"segments, kept as the first segment showed {Them(count(AndroidStitchedRole.Changed))}" : "") +
            (count(AndroidStitchedRole.Overlay) > 0 ? $", {Plural(count(AndroidStitchedRole.Overlay), "node")} outside it drawn over its box, as " +
                "an app's bars over a list are" + (OverlayWords() is { Length: > 0 } words ? $", such as {string.Join(", ", words)}" : "") +
                $", kept once as the first segment showed {Them(count(AndroidStitchedRole.Overlay))}, " +
                (count(AndroidStitchedRole.Overlay) == 1 ? "at its place where it lies" : "at their place where they lie") +
                " nearer the container's start and after the content where nearer its end" : "") +
            ", and the container with the nodes that hold it (observation from the trees, placed as above).");
        if (Segments.Any(segment => segment.Placed))
        {
            lines.AddRange(PictureLines());
        }
        return lines;

        static string Them(int count) => count == 1 ? "it" : "them";
    }

    /// <summary>What became of the views testing scrolled the list to, in words.</summary>
    private string TestedLine()
    {
        var added = Segments.Where(segment => segment.Found is not null).Select(segment => segment.Number).ToArray();
        var parts = new List<string>();
        if (added.Length > 0)
        {
            parts.Add(added.Length == 1 ? $"1 was added as segment {added[0]}, as it showed the list further along than every segment before it" :
                $"{added.Length} were added as segments {added[0]} to {added[^1]}, as each showed the list further along than every segment before it");
        }
        if (TestedWithin > 0)
        {
            parts.Add($"{TestedWithin} showed no part of the list further along than the segments before {(TestedWithin == 1 ? "it" : "them")}");
        }
        if (TestedNotPlaced > 0)
        {
            parts.Add($"{TestedNotPlaced} could not be placed, as no item in {(TestedNotPlaced == 1 ? "it" : "them")} matched any other view " +
                $"mapping or testing placed, and Android's scroll events gave no distance, so {(TestedNotPlaced == 1 ? "it is" : "they are")} left out");
        }
        var joined = parts.Count switch
        {
            1 => parts[0],
            2 => $"{parts[0]}, and {parts[1]}",
            _ => $"{string.Join(", ", parts.Take(parts.Count - 1))}, and {parts[^1]}",
        };
        return $"Testing input scrolled the list to {Plural(Tested, "view")}, each the last tree read after an input that scrolled it: " +
            $"{joined} (observation from the trees, placed as said).";
    }

    /// <summary>The joined picture in words: its size, what each segment's picture added, and how its overlaps compared.</summary>
    private IEnumerable<string> PictureLines()
    {
        if (Picture is not { } picture)
        {
            yield return "The pictures were not joined: the first segment has no picture that lines up with the phone's screen.";
            yield break;
        }
        var parts = picture.Parts().Count;
        yield return $"The segments' pictures were joined into one picture of {picture.Width} by {picture.Height} pixels, in " +
            $"{(parts == 1 ? "1 part" : $"{parts} parts")} one screen long (measurement from the pictures).";
        var way = picture.Sideways ? "along" : "down";
        if (Nodes.Count(node => node.Role == AndroidStitchedRole.Overlay) is > 0 and var over)
        {
            var (they, them, nodes, are) = over == 1 ? ("it", "it", "a node", "is") : ("they", "them", "nodes", "are");
            yield return $"Where {nodes} outside the container {(over == 1 ? "was" : "were")} drawn over its box, each segment's picture was " +
                $"left out under {them}, so {they} {are} neither repeated at each seam nor compared, and {they} {are} drawn once from the first " +
                $"segment's picture, where the stitched tree places {them} (measurement from the pictures, placed by the trees).";
        }
        foreach (var seam in picture.Seams)
        {
            if (seam.Frame is not { } frame)
            {
                yield return $"Segment {seam.Segment} has no picture that lines up with the phone's screen, so its part of the stitched " +
                    "picture comes from other segments, or is grey where none showed it.";
                continue;
            }
            var drew = seam.From is { } from && seam.To is { } to ?
                $"adds pixels {from} to {to} {way} the stitched picture" : "fell wholly where the pictures before it had drawn";
            var lit = seam.Highlighted is not { } name ? "" : $" A screen reader's focus was on {name} in this segment's tree, and " +
                "Android draws the focus highlight inside that node's box, so the box was left out of the comparison and " +
                (seam.HighlightDrawn ? "drawn from this segment only where no other segment's picture showed it, where it may show the " +
                    "highlight (observation from the tree)." : "drawn from other segments' pictures, which showed it (observation from the tree).");
            yield return (seam == picture.Seams[0] ?
                $"Segment {seam.Segment}'s picture, from recording frame {frame}, is the stitched picture's start: the screen as first seen, " +
                    "with its parts outside the container placed around the content." :
                $"Segment {seam.Segment}'s picture, from recording frame {frame}, {drew}" + seam switch
                {
                    { Overlap: 0 } => "; it does not overlap the pictures before it, so they cannot check its placing.",
                    { Differing: null } => $"; where it overlaps them, for {Plural(seam.Overlap, "pixel")}, sticky nodes, nodes drawn over the " +
                        "container or a screen reader's focus highlight cover every point, so they cannot check its placing.",
                    { Agrees: true } => $"; where it overlaps them, for {Plural(seam.Overlap, "pixel")}, {Share(seam.Differing!.Value)} of the " +
                        "points compared differ, so the pictures agree with its placing (measurement from the pictures).",
                    _ => $"; where it overlaps them, for {Plural(seam.Overlap, "pixel")}, {Share(seam.Differing!.Value)} of the points " +
                        "compared differ, more than 5%: its placing may be off, or the content changed between the segments (inference " +
                        "from the pictures).",
                }) + lit;
        }
        if (picture.Unseen > 0)
        {
            yield return $"{Plural(picture.Unseen, "line")} of the stitched picture, {way} it, were shown by no segment's picture and are grey.";
        }
    }

    private static string Share(double share) => $"{Math.Round(share * 100, 1).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}%";

    private string[] OverlayWords() => [.. Nodes.Where(node => node.Role == AndroidStitchedRole.Overlay && Words(node.Node) is not null)
        .Select(node => $"\"{Words(node.Node)}\"").Distinct().Take(3)];

    private static string? Words(AndroidTreeNode node) =>
        !string.IsNullOrWhiteSpace(node.Text) ? node.Text : !string.IsNullOrWhiteSpace(node.ContentDescription) ? node.ContentDescription : null;

    private static string Along(AndroidStitchedSegment segment) =>
        segment.OffsetY is not 0 ? $"{Plural(Math.Abs(segment.OffsetY!.Value), "pixel")} {(segment.OffsetY > 0 ? "down" : "up")} the content" :
        segment.OffsetX is not 0 ? $"{Plural(Math.Abs(segment.OffsetX!.Value), "pixel")} {(segment.OffsetX > 0 ? "right" : "left")} along the content" :
        "where the first segment is";

    /// <summary>What Android's scroll events gave for a step placed by items, checked against the items' shift.</summary>
    private static string Check(AndroidStitchedSegment segment) =>
        segment is not { Android: { } android, Stepped: { } stepped } ? "" :
        Math.Abs(android - stepped) <= 2 ? $"; Android's scroll events gave the same distance, {Plural(android, "pixel")} (observation from the events)" :
        $"; Android's scroll events gave {Plural(android, "pixel")}, which does not agree, so the items' shift of {Plural(stepped, "pixel")} " +
            "was used (observation from the events)";

    private static string Plural(int count, string word) => count == 1 ? $"1 {word}" : $"{count} {word}s";
}
