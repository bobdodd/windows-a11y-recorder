using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// Rule A, part A3, of docs/architecture/android-exploration-pre-retest-plan.md, as Phase 2b states it: where a drag may
/// start, judged from the model's reading of the place followed to where its layers are now. A finger that goes down acts
/// on what is on top where it lands, so a drag starts only where the dragged content's own layer is on top, off every
/// area the app draws itself, such as a map, and not so near a layer's edge that the touch may reach either side. Every
/// other point is refused: a backdrop, a card or bar of any modality over the content, and a part of the screen a moved
/// layer uncovered, which the model never read. The reading is model inference; the tree is used only to follow a layer the model read, and
/// only where the picture cannot tell where it went. Nothing here knows any app.
/// </summary>
public static class AndroidDragStarts
{
    /// <summary>How far, in phone pixels, a start must be from a layer's edge for the touch to be on one side of it.</summary>
    public const int LayerEdge = 12;

    /// <summary>The height, in phone pixels, of a layer's top edge that is looked for when the layer is followed.</summary>
    public const int Band = 64;

    /// <summary>
    /// Why a drag of <paramref name="content"/> may not start at the point, in phone pixels, in words, or null where the
    /// reading allows it (Phase 2b of the pre-retest plan, the positive rule). A drag starts only where the followed
    /// reading has the dragged content's own layer on top, at least <see cref="LayerEdge"/> pixels inside every layer edge
    /// near the point, and not on a drawing area. Where the content lies on no layer, its layer is the screen itself, and a
    /// start must be off every layer and drawing area the reading lists. Every other point is refused, with its reason:
    /// the check does not look for reasons to refuse, it allows only the one place it can name. The content's layer is found
    /// from what the drag moves (see <see cref="ContentLayer"/>), not from the container's box, which may span layers.
    /// The reading is model inference; what moves comes from the tree.
    /// </summary>
    public static string? Refused(AndroidPlaceReading reading, AndroidDragContent content, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(content);
        var hit = reading.At(x, y);
        if (hit.Outside)
        {
            return "the point is outside the app's part of the screen, where the model read nothing";
        }
        if (!ContentLayer(reading, content, out var holder))
        {
            return "the followed reading has no layer for what the drag moves: most of it lies on a drawing area under " +
                "every layer the model read, so no start is on its layer";
        }
        foreach (var edged in reading.Layers)
        {
            var (left, top, right, bottom) = reading.PhoneBox(edged.Box);
            var across = x >= left - LayerEdge && x < right + LayerEdge;
            var along = y >= top - LayerEdge && y < bottom + LayerEdge;
            var near = (across && top > reading.Top + LayerEdge && Math.Abs(y - top) < LayerEdge) ||
                (across && bottom < reading.Bottom - LayerEdge && Math.Abs(y - bottom) < LayerEdge) ||
                (along && left > LayerEdge && Math.Abs(x - left) < LayerEdge) ||
                (along && right < reading.Width - LayerEdge && Math.Abs(x - right) < LayerEdge);
            if (near)
            {
                return $"the point is within {LayerEdge} pixels of the edge of the {edged.Kind} \"{edged.Name}\" the model read, " +
                    "where the touch may reach either side";
            }
        }
        if (hit.Area is { } area)
        {
            return $"the model read the drawing area \"{area.Name}\" on top there" + (area.Map == "map" ? ", a map," : "") +
                " where a drag acts on what is drawn";
        }
        var held = holder is { } own ? $"the {own.Kind} \"{own.Name}\"" : "the screen itself, under every layer";
        if (hit.Layer is not { } layer)
        {
            return holder is null ? null :
                $"the followed reading does not have {held}, which holds what the drag moves, on top there: the model read " +
                "no layer there";
        }
        if (ReferenceEquals(layer, holder))
        {
            return null;
        }
        return $"the model read the {layer.Kind} \"{layer.Name}\" on top there" +
            (layer.Kind == "backdrop" ? ", which takes the touch," : "") + $" and not {held}, which holds what the drag moves";
    }

    /// <summary>
    /// Whether the reading has a layer that holds what the drag moves, and which: one of the reading's layers, or null
    /// for the screen itself. What moves is <see cref="AndroidDragContent.Moves"/>, or the container's box when
    /// nothing is known to move, each cut to the app's part of the screen. Its layer is the topmost layer, other than a
    /// backdrop, that holds at least <see cref="AndroidProposalInputPlan.OnLayerShare"/> of its area, as a drawer's own
    /// list lies on the drawer. Where no layer does, it is the screen, unless that share of it lies on drawing areas under
    /// every layer, as rows over a map whose sheet the reading left out do: then the reading has no layer for it.
    /// </summary>
    internal static bool ContentLayer(AndroidPlaceReading reading, AndroidDragContent content,
        out AndroidPlacementModelAnswer.Layer? holder)
    {
        holder = null;
        var moves = content.Moves.Select(box => Shown(reading, box)).Where(box => Area(box) > 0).ToList();
        if (moves.Count == 0 && Shown(reading, content.Box) is var whole && Area(whole) > 0)
        {
            moves.Add(whole);
        }
        var total = moves.Sum(Area);
        if (total == 0)
        {
            return false;
        }
        long Inside((int Left, int Top, int Right, int Bottom) box) => moves.Sum(move => Area((Math.Max(move.Left, box.Left),
            Math.Max(move.Top, box.Top), Math.Min(move.Right, box.Right), Math.Min(move.Bottom, box.Bottom))));
        foreach (var layer in reading.Layers.Where(layer => layer.Kind != "backdrop"))
        {
            if (Inside(reading.PhoneBox(layer.Box)) >= AndroidProposalInputPlan.OnLayerShare * total)
            {
                holder = layer;
                return true;
            }
        }
        // The share of what moves on the drawing areas under every layer, counted once where areas overlap, row by row.
        var drawn = moves.Sum(move => Enumerable.Range(move.Top, move.Bottom - move.Top).Sum(row =>
        {
            var spans = reading.DrawingAreas.Where(area => area.On == 0).Select(area => reading.PhoneBox(area.Box))
                .Where(box => box.Top <= row && row < box.Bottom)
                .Select(box => (Left: Math.Max(box.Left, move.Left), Right: Math.Min(box.Right, move.Right)))
                .Where(span => span.Right > span.Left).OrderBy(span => span.Left).ToList();
            long covered = 0;
            var reached = int.MinValue;
            foreach (var (left, right) in spans)
            {
                var from = Math.Max(left, reached);
                covered += Math.Max(0, right - from);
                reached = Math.Max(reached, right);
            }
            return covered;
        }));
        return drawn < AndroidProposalInputPlan.OnLayerShare * total;
    }

    private static (int Left, int Top, int Right, int Bottom) Shown(AndroidPlaceReading reading, AndroidNodeBounds box) =>
        (Math.Max(0, box.Left), Math.Max(reading.Top, box.Top), Math.Min(reading.Width, box.Right), Math.Min(reading.Bottom, box.Bottom));

    private static long Area((int Left, int Top, int Right, int Bottom) box) =>
        (long)Math.Max(0, box.Right - box.Left) * Math.Max(0, box.Bottom - box.Top);

    /// <summary>
    /// The reading with each layer moved to where it is now, and its drawing areas with it, and a line for each layer that
    /// moved and could not be found again; such a layer is left out, so its place is judged by what the model read under
    /// it; where the model read nothing under it, that can allow a start there (L84). The picture leads and the tree only supports it (L83): a layer whose top
    /// edge looks as it did has not moved, whatever its content did; otherwise its top edge is looked for in the current
    /// picture, and where that band is not shown as it was anywhere, shorter bands from the top edge, so a layer that shows
    /// less of itself now is still found by what shows. Where the picture shows more than one place that looks the same,
    /// the tree's controls with words that lay on the layer, found again, may propose a move, which counts only where the
    /// picture confirms it; only the span of the band no layer read above it covers is looked at. The tree never places a
    /// layer where the picture does not show it. Both pictures are needed: a drag is placed only on a current picture, and a
    /// reading is made only from one, which is kept with it (checked in code). An edge of a layer at
    /// the edge of the app's part of the screen stays there, as a sheet's bottom does when the sheet is raised. The bottom
    /// edge is followed on its own (L82): it stays where it was when the layer rests on something that stayed, shown so in
    /// the picture, so a sheet over a bar of the screen itself, such as a tab bar, grows when raised and shrinks when
    /// lowered (see <see cref="Rests"/>). Otherwise every edge moves with the top.
    /// </summary>
    public static (AndroidPlaceReading Reading, IReadOnlyList<string> Lost) Followed(AndroidPlaceReading reading,
        IReadOnlyList<AndroidTreeNode> then, AndroidLivePreviewFrame thenPicture, IReadOnlyList<AndroidTreeNode> now,
        AndroidLivePreviewFrame nowPicture, AndroidRelocationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(then);
        ArgumentNullException.ThrowIfNull(thenPicture);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(nowPicture);
        ArgumentNullException.ThrowIfNull(settings);
        // Pictures of different sizes, as after a turn of the phone, find nothing in each other, so every layer that is
        // not at all four edges is left out.
        var pictures = (Then: thenPicture, Now: nowPicture);
        var within = new AndroidNodeBounds(0, reading.Top, reading.Width, reading.Bottom);
        var layers = new List<AndroidPlacementModelAnswer.Layer>();
        var areas = reading.DrawingAreas.Where(area => area.On == 0).ToList();
        var lost = new List<string>();
        for (var index = 0; index < reading.Layers.Count; index++)
        {
            var layer = reading.Layers[index];
            var box = reading.PhoneBox(layer.Box);
            var fixedEdges = (Left: box.Left <= LayerEdge, Top: box.Top <= reading.Top + LayerEdge,
                Right: box.Right >= reading.Width - LayerEdge, Bottom: box.Bottom >= reading.Bottom - LayerEdge);
            (int X, int Y)? shift = fixedEdges is (true, true, true, true) ? (0, 0) :
                Uncovered(reading, index, box) is not { } span ? null :
                Moved((span.Left, box.Top, span.Right, box.Bottom), within, pictures, settings, ByWords(box, then, now));
            if (shift is not var (dx, dy))
            {
                lost.Add($"the {layer.Kind} \"{layer.Name}\" the model read looks different now and was not found again, so it is " +
                    "left out of the reading the drag is placed from");
                continue;
            }
            // A layer that rests on something that stayed keeps its bottom edge, unless its top came down to it.
            var keepsBottom = fixedEdges.Bottom || (dy != 0 && box.Top + dy < box.Bottom - LayerEdge &&
                Rests(reading, index, box, pictures, settings));
            var moved = (Left: fixedEdges.Left ? box.Left : box.Left + dx, Top: fixedEdges.Top ? box.Top : box.Top + dy,
                Right: fixedEdges.Right ? box.Right : box.Right + dx, Bottom: keepsBottom ? box.Bottom : box.Bottom + dy);
            moved = (Math.Max(0, moved.Left), Math.Max(reading.Top, moved.Top), Math.Min(reading.Width, moved.Right),
                Math.Min(reading.Bottom, moved.Bottom));
            if (moved.Right <= moved.Left || moved.Bottom <= moved.Top)
            {
                // Moved off the app's part of the screen: nothing of it is on top anywhere now.
                continue;
            }
            layers.Add(layer with { Box = Thousandths(reading, moved) });
            foreach (var area in reading.DrawingAreas.Where(area => area.On == index + 1))
            {
                var (left, top, right, bottom) = reading.PhoneBox(area.Box);
                areas.Add(area with { On = layers.Count, Box = Thousandths(reading, (left + dx, top + dy, right + dx, bottom + dy)) });
            }
        }
        return (reading with { Layers = layers, DrawingAreas = areas }, lost);
    }

    /// <summary>The height, in phone pixels, of the strip below a layer's bottom edge that tells whether the layer rests there.</summary>
    public const int RestStrip = 2 * LayerEdge;

    // Whether the layer rests on what lies just below its bottom edge, and that stayed (L82). The strip below the edge,
    // across the layer, must lie on the app's part of the screen, off every drawing area and on no other layer the model
    // read: a drawing area, such as a map under a card, is drawn the same whether or not the card rests on it, and what a
    // layer shows says nothing of the screen under it. The strip is shown as it was, compared within the strip alone, so
    // the layer's own rows just above the edge, which move when it is raised, are not compared. The picture alone tells:
    // the tree only supports the picture (L83).
    private static bool Rests(AndroidPlaceReading reading, int index, (int Left, int Top, int Right, int Bottom) box,
        (AndroidLivePreviewFrame Then, AndroidLivePreviewFrame Now) pictures, AndroidRelocationSettings settings)
    {
        var strip = (Left: Math.Max(0, box.Left), Top: box.Bottom, Right: Math.Min(reading.Width, box.Right),
            Bottom: Math.Min(reading.Bottom, box.Bottom + RestStrip));
        if (strip.Right <= strip.Left || strip.Bottom - strip.Top < LayerEdge)
        {
            return false;
        }
        var area = Area(strip);
        bool Covers((int Left, int Top, int Right, int Bottom) other) =>
            2 * Area((Math.Max(strip.Left, other.Left), Math.Max(strip.Top, other.Top), Math.Min(strip.Right, other.Right),
                Math.Min(strip.Bottom, other.Bottom))) > area;
        if (reading.DrawingAreas.Any(drawn => Covers(reading.PhoneBox(drawn.Box))) ||
            reading.Layers.Where((_, at) => at != index).Any(layer => Covers(reading.PhoneBox(layer.Box))))
        {
            return false;
        }
        var bounds = new AndroidNodeBounds(strip.Left, strip.Top, strip.Right, strip.Bottom);
        return AndroidPictureRelocation.Unchanged(pictures.Then, bounds, pictures.Now, bounds, settings);
    }

    private static string? Key(AndroidTreeNode node) =>
        node.VisibleToUser && (!string.IsNullOrEmpty(node.Text) || !string.IsNullOrEmpty(node.ContentDescription)) ?
            $"{node.ClassName}\u001f{node.ViewId}\u001f{node.Text}\u001f{node.ContentDescription}" : null;

    private static HashSet<string> Once(IReadOnlyList<AndroidTreeNode> nodes) =>
        nodes.Select(Key).Where(key => key is not null).GroupBy(key => key).Where(group => group.Count() == 1)
            .Select(group => group.Key!).ToHashSet(StringComparer.Ordinal);

    // The widest span across the layer's top band that no layer the model read above it covers, as the picture shows the
    // layer only there: a card over a sheet's top band hides that part of it, and stays where it is when the sheet moves.
    // Null where no span of the shortest band's height in width is left. The model reads layers top first.
    private static (int Left, int Right)? Uncovered(AndroidPlaceReading reading, int index, (int Left, int Top, int Right, int Bottom) box)
    {
        var bandBottom = Math.Min(box.Bottom, box.Top + Band);
        var spans = new List<(int Left, int Right)> { (box.Left, box.Right) };
        for (var above = 0; above < index; above++)
        {
            var over = reading.PhoneBox(reading.Layers[above].Box);
            if (over.Bottom <= box.Top || over.Top >= bandBottom)
            {
                continue;
            }
            spans = spans.SelectMany(span => over.Right <= span.Left || over.Left >= span.Right ? [span] :
                new[] { (span.Left, Math.Min(span.Right, over.Left)), (Math.Max(span.Left, over.Right), span.Right) }
                    .Where(part => part.Item2 > part.Item1)).ToList();
        }
        var widest = spans.OrderByDescending(span => span.Right - span.Left).FirstOrDefault();
        return widest.Right - widest.Left >= ShortestBand ? widest : null;
    }

    /// <summary>The least height, in phone pixels, of a layer's top band the picture looks for.</summary>
    public const int ShortestBand = 2 * LayerEdge;

    // The move of a layer's top edge by the picture (L83): for the top band, then bands shorter by the layer edge tolerance
    // each time, down to the shortest, none where the band looks as it did, the move to the one place it is shown as it was,
    // or, where the picture shows it at more than one place, the one move the tree gives that the picture confirms: a place
    // it showed within the layer edge tolerance of the move, or the band shown as it was at the move's place. Null where no band is placed: the tree never places a layer alone.
    private static (int X, int Y)? Moved((int Left, int Top, int Right, int Bottom) box, AndroidNodeBounds within,
        (AndroidLivePreviewFrame Then, AndroidLivePreviewFrame Now) pictures, AndroidRelocationSettings settings,
        IReadOnlyList<(int X, int Y)> byTree)
    {
        var tallest = Math.Min(box.Bottom - box.Top, Band);
        for (var height = tallest; height > 0 && (height == tallest || height >= ShortestBand); height -= LayerEdge)
        {
            var band = new AndroidNodeBounds(box.Left, box.Top, box.Right, box.Top + height);
            if (AndroidPictureRelocation.Unchanged(pictures.Then, band, pictures.Now, within, settings))
            {
                return (0, 0);
            }
            var found = AndroidPictureRelocation.Find(pictures.Then, band, pictures.Now, within, [], settings, neighbours: false);
            if (found is { Outcome: AndroidRelocationOutcome.Found, Box: { } place })
            {
                return (place.Left - band.Left, place.Top - band.Top);
            }
            if (found.Outcome == AndroidRelocationOutcome.NotUnique)
            {
                // The tree only proposes; the picture confirms. A tree move counts as the twin within the layer edge tolerance
                // of it, or, as for a plain band that looks the same all along itself, where the picture shows the band at
                // the place the move gives, as it was.
                var twins = found.Best.Select(twin => (X: twin.Box.Left - band.Left, Y: twin.Box.Top - band.Top)).ToArray();
                var agreed = byTree.Select(tree =>
                        twins.Where(move => Math.Abs(tree.X - move.X) <= LayerEdge && Math.Abs(tree.Y - move.Y) <= LayerEdge)
                            .Select(move => ((int X, int Y)?)move).FirstOrDefault() ??
                        (AndroidPictureRelocation.ShownAt(pictures.Then, band, pictures.Now,
                            new AndroidNodeBounds(band.Left + tree.X, band.Top + tree.Y, band.Right + tree.X, band.Bottom + tree.Y),
                            within, settings) ? tree : null))
                    .OfType<(int X, int Y)>().Distinct().ToArray();
                if (agreed.Length == 1)
                {
                    return agreed[0];
                }
            }
        }
        return null;
    }

    // The moves of a layer the tree gives, to support the picture only: of the shown controls with words that lay on the
    // layer when it was read and that each tree holds once, by their class, id and words, the move of each.
    private static IReadOnlyList<(int X, int Y)> ByWords((int Left, int Top, int Right, int Bottom) box, IReadOnlyList<AndroidTreeNode> then,
        IReadOnlyList<AndroidTreeNode> now)
    {
        var once = Once(now);
        var thenOnce = Once(then);
        return then.Where(node => Key(node) is { } key && once.Contains(key) && thenOnce.Contains(key) && On(node.Bounds, box))
            .Select(node =>
            {
                var found = now.First(other => Key(other) == Key(node));
                return (found.Bounds.Left - node.Bounds.Left, found.Bounds.Top - node.Bounds.Top);
            })
            .Distinct().ToArray();
    }

    private static bool On(AndroidNodeBounds bounds, (int Left, int Top, int Right, int Bottom) box)
    {
        var area = (long)Math.Max(0, bounds.Right - bounds.Left) * Math.Max(0, bounds.Bottom - bounds.Top);
        var inside = (long)Math.Max(0, Math.Min(bounds.Right, box.Right) - Math.Max(bounds.Left, box.Left)) *
            Math.Max(0, Math.Min(bounds.Bottom, box.Bottom) - Math.Max(bounds.Top, box.Top));
        return area > 0 && inside >= AndroidProposalInputPlan.OnLayerShare * area;
    }

    private static IReadOnlyList<int> Thousandths(AndroidPlaceReading reading, (int Left, int Top, int Right, int Bottom) box)
    {
        var height = Math.Max(1, reading.Bottom - reading.Top);
        return [(int)Math.Round(box.Left * 1000.0 / reading.Width), (int)Math.Round((box.Top - reading.Top) * 1000.0 / height),
            (int)Math.Round(box.Right * 1000.0 / reading.Width), (int)Math.Round((box.Bottom - reading.Top) * 1000.0 / height)];
    }
}

/// <summary>
/// What a drag is meant to move: its container's box, and the boxes of what moves inside it, such as its rows or a panel,
/// in phone pixels. A container may span the whole app while what it moves lies on one layer of it, so the content's layer
/// is found from what moves, not from the container's box.
/// </summary>
public sealed record AndroidDragContent(AndroidNodeBounds Box, IReadOnlyList<AndroidNodeBounds> Moves);
