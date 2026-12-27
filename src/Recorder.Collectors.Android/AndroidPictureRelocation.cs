using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>What picture relocation found for a box from an earlier picture.</summary>
public enum AndroidRelocationOutcome
{
    /// <summary>One clear best place, shown as it was.</summary>
    Found,

    /// <summary>More than one place looks the same, or the box has nothing to tell it apart.</summary>
    NotUnique,

    /// <summary>The box is not shown as it was anywhere in the current picture.</summary>
    NotFound
}

/// <summary>A place in the current picture and how well it matched the earlier picture's box.</summary>
public sealed record AndroidRelocatedPlace(AndroidNodeBounds Box, double Score);

/// <summary>
/// The answer of picture relocation. <see cref="Box"/> is set only when found. <see cref="Best"/> holds the best place and
/// the best place that does not overlap it, when there are any, for the report. <see cref="Reason"/> says in words why.
/// </summary>
public sealed record AndroidRelocation(AndroidRelocationOutcome Outcome, AndroidNodeBounds? Box, double Score, double Margin,
    IReadOnlyList<AndroidRelocatedPlace> Best, string Reason);

/// <summary>
/// The values picture relocation decides by. They are settings, to be measured on the fixture and on past recordings,
/// not constants.
/// </summary>
public sealed record AndroidRelocationSettings
{
    /// <summary>The lowest correlation, from -1 to 1, at which a place is compared tile by tile.</summary>
    public double Accept { get; init; } = 0.8;

    /// <summary>The lowest correlation at which a place in the coarse search is looked at more closely.</summary>
    public double Coarse { get; init; } = 0.5;

    /// <summary>The side, in phone pixels, of the tiles a place is compared by.</summary>
    public int Tile { get; init; } = 16;

    /// <summary>
    /// The most any tile of a place may differ from the same tile of the box, as a mean difference in brightness of 0 to
    /// 255. It allows for the noise of the phone's video, and is well below what one changed character, a dimming
    /// backdrop or a covering panel makes.
    /// </summary>
    public double Difference { get; init; } = 20;

    /// <summary>
    /// The most the box's mean brightness may change, in levels of 0 to 255. A backdrop darkens every tile a little, each
    /// perhaps by less than <see cref="Difference"/>; content changing behind a see-through corner changes only a few.
    /// </summary>
    public double Shade { get; init; } = 8;

    /// <summary>The least share of the box and its margin that must be compared, after areas left out.</summary>
    public double Kept { get; init; } = 0.6;

    /// <summary>The least contrast, as a standard deviation of brightness, a box needs to be told apart at all.</summary>
    public double Detail { get; init; } = 4;
}

/// <summary>
/// Picture relocation (Phase 1, step 2 of docs/architecture/android-exploration-pre-retest-plan.md): finds a box from an
/// earlier picture in the current one by its look, which includes the words drawn in it and its neighbours. It never
/// uses the tree, and it asks no model.
/// </summary>
public static class AndroidPictureRelocation
{
    // The coarse search compares about this many pixels of the patch at each place; the places it keeps are then refined
    // through finer copies of both pictures down to the phone's own size.
    private const int CoarsePixels = 576;

    /// <summary>
    /// Finds <paramref name="box"/> of <paramref name="reference"/> in <paramref name="current"/>, searching only
    /// <paramref name="within"/> (the app's part of the screen) and comparing no pixel inside <paramref name="leaveOut"/>
    /// in either picture. Both pictures are at the phone's own size.
    /// </summary>
    /// <remarks>
    /// The box is grown by a margin of surrounding pixels, as the investigation's crops are, so that controls of one
    /// design are also told apart by their neighbours. Places that may match are found by zero-mean normalised
    /// cross-correlation over brightness. Correlation over a whole box hardly changes when one character of its words
    /// changes, and not at all under a dimming backdrop, so every such place is then compared tile by tile and by its
    /// shade: it matches only when no tile of the box differs by more than one setting and the box's mean brightness has
    /// not moved by more than another. One matching place is found; more than one is not unique; none is not found. A place the patch does not fit inside <paramref name="within"/> is never compared, so a
    /// control scrolled partly out of view is not found. With <paramref name="neighbours"/> false, the box is not grown, so
    /// it is found by its own look alone, as a layer that moved over other content is, whose neighbours changed by design.
    /// </remarks>
    public static AndroidRelocation Find(AndroidLivePreviewFrame reference, AndroidNodeBounds box, AndroidLivePreviewFrame current,
        AndroidNodeBounds within, IReadOnlyList<AndroidNodeBounds> leaveOut, AndroidRelocationSettings settings, bool neighbours = true)
    {
        if ((reference.Width, reference.Height) != (current.Width, current.Height))
        {
            return Missing($"the pictures differ in size ({reference.Width} by {reference.Height} and {current.Width} by {current.Height})");
        }
        var width = reference.Width;
        var height = reference.Height;
        if (reference.Rgb.Length < (long)width * height * 3 || current.Rgb.Length < (long)width * height * 3)
        {
            return Missing("a picture holds fewer pixels than its size");
        }
        if (AndroidInteractionInventory.Intersection(new(0, 0, width, height), within) is not { } area ||
            AndroidInteractionInventory.Intersection(area, box) is not { } shown || shown != box)
        {
            return Missing("the box is not wholly inside the app's part of the earlier picture");
        }
        var pad = neighbours ? Math.Clamp(Math.Min(width, height) / 22, 8, 48) : 0;
        var patch = new AndroidNodeBounds(Math.Max(area.Left, box.Left - pad), Math.Max(area.Top, box.Top - pad),
            Math.Min(area.Right, box.Right + pad), Math.Min(area.Bottom, box.Bottom + pad));
        var patchWidth = patch.Right - patch.Left;
        var patchHeight = patch.Bottom - patch.Top;

        var left = Mask(width, height, leaveOut);
        var target = new Plane(patchWidth, patchHeight, Brightness(reference, width, patch), Kept(left, width, patch));
        var whole = target.Stats(0, 0, target);
        if (whole.Count < settings.Kept * patchWidth * patchHeight)
        {
            return Missing("too much of the box and its margin is in areas left out");
        }
        if (whole.Deviation < settings.Detail)
        {
            return new(AndroidRelocationOutcome.NotUnique, null, 0, 0, [],
                "the box has nothing to tell it apart: its brightness hardly varies");
        }
        var now = new Plane(area.Right - area.Left, area.Bottom - area.Top, Brightness(current, width, area),
            Kept(left, width, area));

        var offsetX = box.Left - patch.Left;
        var offsetY = box.Top - patch.Top;
        AndroidNodeBounds BoxAt(int x, int y) => new(area.Left + x + offsetX, area.Top + y + offsetY,
            area.Left + x + offsetX + (box.Right - box.Left), area.Top + y + offsetY + (box.Bottom - box.Top));
        var boxArea = (long)(box.Right - box.Left) * (box.Bottom - box.Top);
        // Two places are one when their boxes share more than half the box.
        bool Same(AndroidNodeBounds a, AndroidNodeBounds b) => AndroidInteractionInventory.Intersection(a, b) is { } shared &&
            2L * (shared.Right - shared.Left) * (shared.Bottom - shared.Top) > boxArea;

        // Coarse search over every place.
        var steps = new List<int> { Math.Max(1, (int)Math.Ceiling(Math.Sqrt((double)patchWidth * patchHeight / CoarsePixels))) };
        while (steps[^1] > 1)
        {
            steps.Add(Math.Max(1, steps[^1] / 2));
        }
        var coarseTarget = target.Shrink(steps[0]);
        var coarseNow = now.Shrink(steps[0]);
        var coarse = new List<(int X, int Y, double Score)>();
        for (var y = 0; y + coarseTarget.Height <= coarseNow.Height; y++)
        {
            for (var x = 0; x + coarseTarget.Width <= coarseNow.Width; x++)
            {
                if (Correlate(coarseTarget, coarseNow, x, y, settings.Kept) is { } score && score >= settings.Coarse)
                {
                    coarse.Add((x, y, score));
                }
            }
        }
        var places = new List<(int X, int Y, double Score)>();
        foreach (var place in coarse.OrderByDescending(place => place.Score))
        {
            var at = BoxAt(place.X * steps[0], place.Y * steps[0]);
            if (!places.Any(other => Same(at, BoxAt(other.X * steps[0], other.Y * steps[0]))))
            {
                places.Add(place);
            }
        }

        // Each kept place refined through finer copies; at the phone's own size, a place must fit the patch whole.
        for (var level = 1; level < steps.Count; level++)
        {
            var ratio = steps[level - 1] / (double)steps[level];
            var reach = (int)Math.Ceiling(ratio) + 1;
            var levelTarget = target.Shrink(steps[level]);
            var levelNow = now.Shrink(steps[level]);
            places = places.Select(place =>
            {
                var centreX = (int)Math.Round(place.X * ratio);
                var centreY = (int)Math.Round(place.Y * ratio);
                (int X, int Y, double Score) best = (centreX, centreY, double.NegativeInfinity);
                for (var y = Math.Max(0, centreY - reach); y <= Math.Min(levelNow.Height - levelTarget.Height, centreY + reach); y++)
                {
                    for (var x = Math.Max(0, centreX - reach); x <= Math.Min(levelNow.Width - levelTarget.Width, centreX + reach); x++)
                    {
                        if (Correlate(levelTarget, levelNow, x, y, settings.Kept) is { } score && score > best.Score)
                        {
                            best = (x, y, score);
                        }
                    }
                }
                return best;
            }).Where(place => !double.IsNegativeInfinity(place.Score)).ToList();
            // Places that fall below the coarse setting are dropped, and places that met are kept once, before the next,
            // finer level.
            var step = steps[level];
            var kept = new List<(int X, int Y, double Score)>();
            foreach (var place in places.Where(place => level == steps.Count - 1 || place.Score >= settings.Coarse)
                .OrderByDescending(place => place.Score))
            {
                if (!kept.Any(other => Same(BoxAt(place.X * step, place.Y * step), BoxAt(other.X * step, other.Y * step))))
                {
                    kept.Add(place);
                }
            }
            places = kept;
        }
        places = places.Where(place => place.X + patchWidth <= now.Width && place.Y + patchHeight <= now.Height)
            .OrderByDescending(place => place.Score).ToList();
        var distinct = new List<(int X, int Y, double Score)>();
        foreach (var place in places)
        {
            if (!distinct.Any(other => Same(BoxAt(place.X, place.Y), BoxAt(other.X, other.Y))))
            {
                distinct.Add(place);
            }
        }
        if (distinct.Count == 0)
        {
            return Missing("no place in the current picture looks like the box");
        }

        var best2 = distinct.Take(2).Select(place => new AndroidRelocatedPlace(BoxAt(place.X, place.Y), place.Score)).ToArray();
        var margin = distinct.Count > 1 ? distinct[0].Score - distinct[1].Score : distinct[0].Score + 1;
        // The box's own tiles decide whether a place shows it; the margin only tells apart places whose boxes all match,
        // so words changing in a neighbour, such as an arrival time, do not lose the box.
        var inBox = new AndroidNodeBounds(offsetX, offsetY, offsetX + box.Right - box.Left, offsetY + box.Bottom - box.Top);
        var boxMean = Mean(target, inBox.Left, inBox.Top, target, inBox);
        var matching = distinct.Where(place => place.Score >= settings.Accept)
            .Select(place => (Place: place, Worst: WorstTile(target, now, place.X, place.Y, settings.Tile, inBox),
                Shade: Mean(now, place.X + inBox.Left, place.Y + inBox.Top, target, inBox) - boxMean))
            .ToArray();
        var same = matching.Where(entry => entry.Worst <= settings.Difference && Math.Abs(entry.Shade) <= settings.Shade)
            .Select(entry => entry.Place).ToArray();
        var told = same.Length > 1 ?
            same.Where(place => WorstMargin(target, now, place.X, place.Y, settings.Tile, inBox) <= settings.Difference).ToArray() :
            same;
        if (same.Length == 1 || told.Length == 1)
        {
            var place = told.Length == 1 ? told[0] : same[0];
            var found = BoxAt(place.X, place.Y);
            return new(AndroidRelocationOutcome.Found, found, place.Score, margin, best2, same.Length == 1 ?
                $"found at {Describe(found)}, scoring {place.Score:0.000}; no other place matches tile by tile" :
                $"found at {Describe(found)}, scoring {place.Score:0.000}; {same.Length} places match, told apart by their " +
                "neighbours");
        }
        if (same.Length > 1)
        {
            var twins = same.Take(2).Select(place => new AndroidRelocatedPlace(BoxAt(place.X, place.Y), place.Score)).ToArray();
            return new(AndroidRelocationOutcome.NotUnique, null, same[0].Score, same[0].Score - same[1].Score, twins,
                $"{same.Length} places match tile by tile, such as {Describe(twins[0].Box)} and {Describe(twins[1].Box)}, and " +
                (told.Length == 0 ? "their neighbours differ from the box's" : "their neighbours match too"));
        }
        if (matching.Length == 0)
        {
            return new(AndroidRelocationOutcome.NotFound, null, distinct[0].Score, margin, best2,
                $"the best place scored {distinct[0].Score:0.000}, below {settings.Accept:0.000}");
        }
        var closest = matching.OrderBy(entry => entry.Worst).First();
        var closestBox = BoxAt(closest.Place.X, closest.Place.Y);
        var shade = closest.Shade;
        var how = Math.Abs(shade) > settings.Shade ?
            $"{(shade < 0 ? "darker" : "lighter")} by {Math.Abs(shade):0} levels, as under a backdrop or while fading" :
            $"with a tile that differs by {closest.Worst:0} levels, as when its words or state changed";
        return new(AndroidRelocationOutcome.NotFound, null, closest.Place.Score, margin, best2,
            $"the closest place, {Describe(closestBox)}, scored {closest.Place.Score:0.000} but is {how}");
    }

    // The mean brightness of the plane over a region of the target's size at a place, over pixels kept in both.
    private static double Mean(Plane plane, int left, int top, Plane target, AndroidNodeBounds region)
    {
        double count = 0, sum = 0;
        for (var y = region.Top; y < region.Bottom; y++)
        {
            for (var x = region.Left; x < region.Right; x++)
            {
                var at = (top + y - region.Top) * plane.Width + left + x - region.Left;
                if (plane.Kept[at] && target.Kept[y * target.Width + x])
                {
                    count++;
                    sum += plane.Values[at];
                }
            }
        }
        return count == 0 ? 0 : sum / count;
    }

    // The worst tile of the margin: the strips of the patch above, below, left and right of the box.
    private static double WorstMargin(Plane target, Plane plane, int left, int top, int tile, AndroidNodeBounds inBox) =>
        new[]
        {
            new AndroidNodeBounds(0, 0, target.Width, inBox.Top),
            new AndroidNodeBounds(0, inBox.Bottom, target.Width, target.Height),
            new AndroidNodeBounds(0, inBox.Top, inBox.Left, inBox.Bottom),
            new AndroidNodeBounds(inBox.Right, inBox.Top, target.Width, inBox.Bottom)
        }.Where(strip => strip.Right > strip.Left && strip.Bottom > strip.Top)
            .Select(strip => WorstTile(target, plane, left, top, tile, strip)).DefaultIfEmpty(0).Max();

    // The largest mean brightness difference of any tile of a region of the target, against the plane with the target at a
    // place, over pixels kept in both. Tiles start at the region's corner; a tile with fewer than half its pixels kept is
    // not compared.
    private static double WorstTile(Plane target, Plane plane, int left, int top, int tile, AndroidNodeBounds region)
    {
        var worst = 0.0;
        for (var tileTop = region.Top; tileTop < region.Bottom; tileTop += tile)
        {
            for (var tileLeft = region.Left; tileLeft < region.Right; tileLeft += tile)
            {
                double count = 0, sum = 0;
                var bottom = Math.Min(region.Bottom, tileTop + tile);
                var right = Math.Min(region.Right, tileLeft + tile);
                for (var y = tileTop; y < bottom; y++)
                {
                    for (var x = tileLeft; x < right; x++)
                    {
                        var at = (top + y) * plane.Width + left + x;
                        if (target.Kept[y * target.Width + x] && plane.Kept[at])
                        {
                            count++;
                            sum += Math.Abs(target.Values[y * target.Width + x] - plane.Values[at]);
                        }
                    }
                }
                if (2 * count >= (bottom - tileTop) * (right - tileLeft) && count > 0)
                {
                    worst = Math.Max(worst, sum / count);
                }
            }
        }
        return worst;
    }

    /// <summary>
    /// Whether <paramref name="box"/> of <paramref name="reference"/>, with the margin <see cref="Find"/> grows it by, looks
    /// the same at the same place in <paramref name="current"/>: no tile of it differs by more than
    /// <see cref="AndroidRelocationSettings.Difference"/> and its mean brightness has not moved by more than
    /// <see cref="AndroidRelocationSettings.Shade"/>. A box shown as it was where it was has not moved, even when it has
    /// too little detail to be found anywhere else, or looks like other places. Measured from the pictures alone.
    /// </summary>
    public static bool Unchanged(AndroidLivePreviewFrame reference, AndroidNodeBounds box, AndroidLivePreviewFrame current,
        AndroidNodeBounds within, AndroidRelocationSettings settings)
    {
        if ((reference.Width, reference.Height) != (current.Width, current.Height) ||
            reference.Rgb.Length < (long)reference.Width * reference.Height * 3 || current.Rgb.Length < (long)current.Width * current.Height * 3 ||
            AndroidInteractionInventory.Intersection(new(0, 0, reference.Width, reference.Height), within) is not { } area ||
            AndroidInteractionInventory.Intersection(area, box) is not { } shown || shown != box)
        {
            return false;
        }
        var width = reference.Width;
        var pad = Math.Clamp(Math.Min(width, reference.Height) / 22, 8, 48);
        var patch = new AndroidNodeBounds(Math.Max(area.Left, box.Left - pad), Math.Max(area.Top, box.Top - pad),
            Math.Min(area.Right, box.Right + pad), Math.Min(area.Bottom, box.Bottom + pad));
        var patchWidth = patch.Right - patch.Left;
        var patchHeight = patch.Bottom - patch.Top;
        var then = Brightness(reference, width, patch);
        var now = Brightness(current, width, patch);
        double shift = 0;
        for (var at = 0; at < then.Length; at++)
        {
            shift += now[at] - then[at];
        }
        if (Math.Abs(shift / Math.Max(1, then.Length)) > settings.Shade)
        {
            return false;
        }
        var tile = Math.Max(1, settings.Tile);
        for (var top = 0; top < patchHeight; top += tile)
        {
            for (var left = 0; left < patchWidth; left += tile)
            {
                double sum = 0;
                var count = 0;
                for (var y = top; y < Math.Min(patchHeight, top + tile); y++)
                {
                    for (var x = left; x < Math.Min(patchWidth, left + tile); x++)
                    {
                        sum += Math.Abs(now[y * patchWidth + x] - then[y * patchWidth + x]);
                        count++;
                    }
                }
                if (count > 0 && sum / count > settings.Difference)
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>
    /// Whether <paramref name="box"/> of <paramref name="reference"/>, without a margin, is shown as it was at
    /// <paramref name="place"/> of <paramref name="current"/>, a box of the same size: no tile of it differs by more than
    /// <see cref="AndroidRelocationSettings.Difference"/> and its mean brightness has not moved by more than
    /// <see cref="AndroidRelocationSettings.Shade"/>. Both boxes must lie wholly inside <paramref name="within"/>. It checks a
    /// place proposed from elsewhere, such as the tree, against the pictures, which decide. Measured from the pictures alone.
    /// </summary>
    public static bool ShownAt(AndroidLivePreviewFrame reference, AndroidNodeBounds box, AndroidLivePreviewFrame current,
        AndroidNodeBounds place, AndroidNodeBounds within, AndroidRelocationSettings settings)
    {
        if ((reference.Width, reference.Height) != (current.Width, current.Height) ||
            reference.Rgb.Length < (long)reference.Width * reference.Height * 3 || current.Rgb.Length < (long)current.Width * current.Height * 3 ||
            (place.Right - place.Left, place.Bottom - place.Top) != (box.Right - box.Left, box.Bottom - box.Top) ||
            AndroidInteractionInventory.Intersection(new(0, 0, reference.Width, reference.Height), within) is not { } area ||
            AndroidInteractionInventory.Intersection(area, box) is not { } shown || shown != box ||
            AndroidInteractionInventory.Intersection(area, place) is not { } reached || reached != place)
        {
            return false;
        }
        var width = reference.Width;
        var boxWidth = box.Right - box.Left;
        var boxHeight = box.Bottom - box.Top;
        var then = Brightness(reference, width, box);
        var now = Brightness(current, width, place);
        double shift = 0;
        for (var at = 0; at < then.Length; at++)
        {
            shift += now[at] - then[at];
        }
        if (then.Length == 0 || Math.Abs(shift / then.Length) > settings.Shade)
        {
            return false;
        }
        var tile = Math.Max(1, settings.Tile);
        for (var top = 0; top < boxHeight; top += tile)
        {
            for (var left = 0; left < boxWidth; left += tile)
            {
                double sum = 0;
                var count = 0;
                for (var y = top; y < Math.Min(boxHeight, top + tile); y++)
                {
                    for (var x = left; x < Math.Min(boxWidth, left + tile); x++)
                    {
                        sum += Math.Abs(now[y * boxWidth + x] - then[y * boxWidth + x]);
                        count++;
                    }
                }
                if (count > 0 && sum / count > settings.Difference)
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static AndroidRelocation Missing(string reason) => new(AndroidRelocationOutcome.NotFound, null, 0, 0, [], reason);

    private static string Describe(AndroidNodeBounds box) => $"[{box.Left},{box.Top},{box.Right},{box.Bottom}]";

    private static bool[] Mask(int width, int height, IReadOnlyList<AndroidNodeBounds> leaveOut)
    {
        var left = new bool[width * height];
        foreach (var box in leaveOut)
        {
            for (var y = Math.Max(0, box.Top); y < Math.Min(height, box.Bottom); y++)
            {
                for (var x = Math.Max(0, box.Left); x < Math.Min(width, box.Right); x++)
                {
                    left[y * width + x] = true;
                }
            }
        }
        return left;
    }

    private static float[] Brightness(AndroidLivePreviewFrame frame, int width, AndroidNodeBounds region)
    {
        var rgb = frame.Rgb.Span;
        var regionWidth = region.Right - region.Left;
        var values = new float[regionWidth * (region.Bottom - region.Top)];
        for (var y = region.Top; y < region.Bottom; y++)
        {
            for (var x = region.Left; x < region.Right; x++)
            {
                var at = (y * width + x) * 3;
                values[(y - region.Top) * regionWidth + x - region.Left] = 0.299f * rgb[at] + 0.587f * rgb[at + 1] + 0.114f * rgb[at + 2];
            }
        }
        return values;
    }

    private static bool[] Kept(bool[] left, int width, AndroidNodeBounds region)
    {
        var regionWidth = region.Right - region.Left;
        var kept = new bool[regionWidth * (region.Bottom - region.Top)];
        for (var y = region.Top; y < region.Bottom; y++)
        {
            for (var x = region.Left; x < region.Right; x++)
            {
                kept[(y - region.Top) * regionWidth + x - region.Left] = !left[y * width + x];
            }
        }
        return kept;
    }

    // Correlation of the target with the plane at a place, over pixels kept in both, or null when less than the share is
    // kept. When every pixel of both is kept, the plane's sums come from its running totals and only the products are
    // added up, in vector lanes.
    private static double? Correlate(Plane target, Plane plane, int left, int top, double share)
    {
        if (target.AllKept && plane.KeptIn(left, top, target.Width, target.Height) == (long)target.Width * target.Height)
        {
            var n = (double)target.Width * target.Height;
            var (sum, squares) = plane.SumsIn(left, top, target.Width, target.Height);
            var spread = squares - sum * sum / n;
            if (spread <= 1e-6 || target.CenteredSquares <= 0)
            {
                return 0;
            }
            var centered = target.Centered;
            double dot = 0;
            for (var y = 0; y < target.Height; y++)
            {
                dot += Dot(centered.AsSpan(y * target.Width, target.Width),
                    plane.Values.AsSpan((top + y) * plane.Width + left, target.Width));
            }
            return dot / Math.Sqrt(target.CenteredSquares * spread);
        }
        var need = share * target.Width * target.Height;
        double count = 0, a = 0, b = 0, aa = 0, bb = 0, ab = 0;
        for (var y = 0; y < target.Height; y++)
        {
            var targetRow = y * target.Width;
            var planeRow = (top + y) * plane.Width + left;
            for (var x = 0; x < target.Width; x++)
            {
                if (!target.Kept[targetRow + x] || !plane.Kept[planeRow + x])
                {
                    continue;
                }
                double p = target.Values[targetRow + x], q = plane.Values[planeRow + x];
                count++;
                a += p;
                b += q;
                aa += p * p;
                bb += q * q;
                ab += p * q;
            }
        }
        if (count < need)
        {
            return null;
        }
        var spreadA = count * aa - a * a;
        var spreadB = count * bb - b * b;
        return spreadA <= 0 || spreadB <= 1e-6 ? 0 : (count * ab - a * b) / Math.Sqrt(spreadA * spreadB);
    }

    private static double Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        var lanes = System.Numerics.Vector<float>.Count;
        var total = System.Numerics.Vector<float>.Zero;
        var i = 0;
        for (; i + lanes <= a.Length; i += lanes)
        {
            total += new System.Numerics.Vector<float>(a.Slice(i, lanes)) * new System.Numerics.Vector<float>(b.Slice(i, lanes));
        }
        double sum = System.Numerics.Vector.Sum(total);
        for (; i < a.Length; i++)
        {
            sum += a[i] * b[i];
        }
        return sum;
    }

    private sealed class Plane(int width, int height, float[] values, bool[] kept)
    {
        private double[]? _sums;
        private double[]? _squares;
        private long[]? _kept;
        private float[]? _centered;
        private double? _centeredSquares;

        public int Width { get; } = width;
        public int Height { get; } = height;
        public float[] Values { get; } = values;
        public bool[] Kept { get; } = kept;
        public bool AllKept { get; } = Array.TrueForAll(kept, k => k);

        // The values less their mean, and the sum of their squares, for a target with every pixel kept.
        public float[] Centered
        {
            get
            {
                if (_centered is null)
                {
                    var mean = Values.Length == 0 ? 0 : Values.Average(v => (double)v);
                    _centered = Values.Select(v => (float)(v - mean)).ToArray();
                }
                return _centered;
            }
        }

        public double CenteredSquares => _centeredSquares ??= Centered.Sum(v => (double)v * v);

        public long KeptIn(int left, int top, int width, int height)
        {
            Totals();
            return Rectangle(_kept!, left, top, width, height);
        }

        public (double Sum, double Squares) SumsIn(int left, int top, int width, int height)
        {
            Totals();
            return (Rectangle(_sums!, left, top, width, height), Rectangle(_squares!, left, top, width, height));
        }

        private T Rectangle<T>(T[] totals, int left, int top, int width, int height) where T : System.Numerics.INumber<T>
        {
            var stride = Width + 1;
            return totals[(top + height) * stride + left + width] - totals[top * stride + left + width] -
                totals[(top + height) * stride + left] + totals[top * stride + left];
        }

        // Running totals over the plane, so any rectangle's sum, sum of squares and kept count take four reads.
        private void Totals()
        {
            if (_sums is not null)
            {
                return;
            }
            var stride = Width + 1;
            var sums = new double[stride * (Height + 1)];
            var squares = new double[sums.Length];
            var kept = new long[sums.Length];
            for (var y = 0; y < Height; y++)
            {
                double row = 0, rowSquares = 0;
                long rowKept = 0;
                for (var x = 0; x < Width; x++)
                {
                    var v = Values[y * Width + x];
                    row += v;
                    rowSquares += (double)v * v;
                    rowKept += Kept[y * Width + x] ? 1 : 0;
                    var at = (y + 1) * stride + x + 1;
                    sums[at] = sums[at - stride] + row;
                    squares[at] = squares[at - stride] + rowSquares;
                    kept[at] = kept[at - stride] + rowKept;
                }
            }
            (_sums, _squares, _kept) = (sums, squares, kept);
        }

        // Block means; a block holding any pixel left out is left out.
        public Plane Shrink(int step)
        {
            if (step == 1)
            {
                return this;
            }
            var w = Width / step;
            var h = Height / step;
            var values = new float[w * h];
            var kept = new bool[w * h];
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    float sum = 0;
                    var all = true;
                    for (var dy = 0; dy < step; dy++)
                    {
                        var row = (y * step + dy) * Width + x * step;
                        for (var dx = 0; dx < step; dx++)
                        {
                            sum += Values[row + dx];
                            all &= Kept[row + dx];
                        }
                    }
                    values[y * w + x] = sum / (step * step);
                    kept[y * w + x] = all;
                }
            }
            return new(w, h, values, kept);
        }

        // Mean and deviation of this plane under the target's size at a place, over pixels kept in both.
        public (double Count, double Mean, double Deviation) Stats(int left, int top, Plane target)
        {
            double count = 0, sum = 0, squares = 0;
            for (var y = 0; y < target.Height; y++)
            {
                for (var x = 0; x < target.Width; x++)
                {
                    var at = (top + y) * Width + left + x;
                    if (!Kept[at] || !target.Kept[y * target.Width + x])
                    {
                        continue;
                    }
                    count++;
                    sum += Values[at];
                    squares += (double)Values[at] * Values[at];
                }
            }
            var mean = count == 0 ? 0 : sum / count;
            return (count, mean, count == 0 ? 0 : Math.Sqrt(Math.Max(0, squares / count - mean * mean)));
        }
    }
}
