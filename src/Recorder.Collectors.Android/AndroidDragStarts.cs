using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// Rule A, part A3, of docs/architecture/android-exploration-pre-retest-plan.md: where a drag may start, judged from the
/// model's reading of the place followed to where its layers are now. A finger that goes down acts on what is on top
/// where it lands, so a drag starts only where the dragged content's layer is on top: never on a backdrop, which takes the
/// touch; never on an area the app draws itself, such as a map, where a drag moves the drawing; never on a modal layer the
/// dragged content does not lie on, such as an open drawer over a sheet; and never so near a layer's edge that the touch
/// may reach either side. The reading is model inference; the tree is used only to follow a layer the model read, and
/// only where the picture cannot tell where it went. Nothing here knows any app.
/// </summary>
public static class AndroidDragStarts
{
    /// <summary>How far, in phone pixels, a start must be from a layer's edge for the touch to be on one side of it.</summary>
    public const int LayerEdge = 12;

    /// <summary>The height, in phone pixels, of a layer's top edge that is looked for when the layer is followed.</summary>
    public const int Band = 64;

    /// <summary>
    /// Why a drag of <paramref name="content"/> may not start at the point, in words, or null where the reading allows it.
    /// Phase 2b of the pre-retest plan gives the rule what the drag moves as well as its container's box. Until the
    /// positive rule is built this applies the rule above to the container's box alone, so the Phase 2b tests can be run
    /// against the rule as it is.
    /// </summary>
    public static string? Refused(AndroidPlaceReading reading, AndroidDragContent content, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(content);
        return Refused(reading, content.Box, x, y);
    }

    /// <summary>
    /// Why a drag may not start at the point, in words, or null where the reading allows it. <paramref name="container"/>
    /// is the box of what the drag is meant to move, in phone pixels.
    /// </summary>
    public static string? Refused(AndroidPlaceReading reading, AndroidNodeBounds container, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(container);
        var hit = reading.At(x, y);
        if (hit.Outside)
        {
            return "the point is outside the app's part of the screen, where the model read nothing";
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
        if (hit.Layer is { } layer)
        {
            if (layer.Kind == "backdrop")
            {
                return $"the model read the backdrop \"{layer.Name}\" on top there, which takes the touch";
            }
            if (layer.Modal == "modal" && !Lies(reading, container, layer))
            {
                return $"the model read the {layer.Kind} \"{layer.Name}\" on top there, which is modal, and what the drag is " +
                    "meant to move is not on it";
            }
        }
        return null;
    }

    /// <summary>
    /// The reading with each layer moved to where it is now, and its drawing areas with it, and a line for each layer that
    /// moved and could not be found again; such a layer is left out, so its place is judged by what the model read under
    /// it, which refuses more starts, not fewer. A layer whose top edge looks as it did has not moved, whatever its content
    /// did. Otherwise its top edge is looked for in the current picture; where the picture cannot tell, the tree's control
    /// with words nearest its top edge when it was read, found again by its words, gives the move. An edge of a layer at
    /// the edge of the app's part of the screen stays there, as a sheet's bottom does when the sheet is raised.
    /// </summary>
    public static (AndroidPlaceReading Reading, IReadOnlyList<string> Lost) Followed(AndroidPlaceReading reading,
        IReadOnlyList<AndroidTreeNode> then, AndroidLivePreviewFrame? thenPicture, IReadOnlyList<AndroidTreeNode> now,
        AndroidLivePreviewFrame? nowPicture, AndroidRelocationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(then);
        ArgumentNullException.ThrowIfNull(now);
        ArgumentNullException.ThrowIfNull(settings);
        var pictures = thenPicture is not null && nowPicture is not null &&
            (thenPicture.Width, thenPicture.Height) == (nowPicture.Width, nowPicture.Height) ? (thenPicture, nowPicture) : default;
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
                Moved(new(box.Left, box.Top, box.Right, Math.Min(box.Bottom, box.Top + Band)), within, pictures, settings) ??
                ByWords(box, then, now);
            if (shift is not var (dx, dy))
            {
                lost.Add($"the {layer.Kind} \"{layer.Name}\" the model read looks different now and was not found again, so it is " +
                    "left out of the reading the drag is placed from");
                continue;
            }
            var moved = (Left: fixedEdges.Left ? box.Left : box.Left + dx, Top: fixedEdges.Top ? box.Top : box.Top + dy,
                Right: fixedEdges.Right ? box.Right : box.Right + dx, Bottom: fixedEdges.Bottom ? box.Bottom : box.Bottom + dy);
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

    // The move of a layer's top edge by the picture: none where it looks as it did, the move to the one place it is shown
    // as it was, or null where the pictures cannot tell.
    private static (int X, int Y)? Moved(AndroidNodeBounds band, AndroidNodeBounds within,
        (AndroidLivePreviewFrame Then, AndroidLivePreviewFrame Now) pictures, AndroidRelocationSettings settings)
    {
        if (pictures.Then is null || band.Bottom <= band.Top)
        {
            return null;
        }
        if (AndroidPictureRelocation.Unchanged(pictures.Then, band, pictures.Now, within, settings))
        {
            return (0, 0);
        }
        return AndroidPictureRelocation.Find(pictures.Then, band, pictures.Now, within, [], settings) is
            { Outcome: AndroidRelocationOutcome.Found, Box: { } found } ? (found.Left - band.Left, found.Top - band.Top) : null;
    }

    // The move of a layer by the tree: of the shown controls with words that lay on the layer when it was read, the one
    // nearest its top edge that each tree holds once, by its class, id and words; null when there is none.
    private static (int X, int Y)? ByWords((int Left, int Top, int Right, int Bottom) box, IReadOnlyList<AndroidTreeNode> then,
        IReadOnlyList<AndroidTreeNode> now)
    {
        static string? Key(AndroidTreeNode node) =>
            node.VisibleToUser && (!string.IsNullOrEmpty(node.Text) || !string.IsNullOrEmpty(node.ContentDescription)) ?
                $"{node.ClassName}\u001f{node.ViewId}\u001f{node.Text}\u001f{node.ContentDescription}" : null;
        var once = now.Select(Key).Where(key => key is not null).GroupBy(key => key).Where(group => group.Count() == 1)
            .Select(group => group.Key!).ToHashSet(StringComparer.Ordinal);
        var thenOnce = then.Select(Key).Where(key => key is not null).GroupBy(key => key).Where(group => group.Count() == 1)
            .Select(group => group.Key!).ToHashSet(StringComparer.Ordinal);
        var nearest = then.Where(node => Key(node) is { } key && once.Contains(key) && thenOnce.Contains(key) && On(node.Bounds, box))
            .OrderBy(node => node.Bounds.Top).ThenBy(node => node.Bounds.Left).FirstOrDefault();
        if (nearest is null)
        {
            return null;
        }
        var key = Key(nearest);
        var found = now.First(node => Key(node) == key);
        return (found.Bounds.Left - nearest.Bounds.Left, found.Bounds.Top - nearest.Bounds.Top);
    }

    private static bool On(AndroidNodeBounds bounds, (int Left, int Top, int Right, int Bottom) box)
    {
        var area = (long)Math.Max(0, bounds.Right - bounds.Left) * Math.Max(0, bounds.Bottom - bounds.Top);
        var inside = (long)Math.Max(0, Math.Min(bounds.Right, box.Right) - Math.Max(bounds.Left, box.Left)) *
            Math.Max(0, Math.Min(bounds.Bottom, box.Bottom) - Math.Max(bounds.Top, box.Top));
        return area > 0 && inside >= AndroidProposalInputPlan.OnLayerShare * area;
    }

    // Whether what the drag is meant to move lies on the layer: most of its part on the app's part of the screen is in the
    // layer's box, as a drawer's own list is.
    private static bool Lies(AndroidPlaceReading reading, AndroidNodeBounds container, AndroidPlacementModelAnswer.Layer layer)
    {
        var shown = new AndroidNodeBounds(Math.Max(0, container.Left), Math.Max(reading.Top, container.Top),
            Math.Min(reading.Width, container.Right), Math.Min(reading.Bottom, container.Bottom));
        return On(shown, reading.PhoneBox(layer.Box));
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
