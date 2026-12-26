using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>Plans input for the original proposals only. It does not revise model or tree evidence.</summary>
public static class AndroidProposalInputPlan
{
    /// <summary>
    /// The share of a backdrop's visible part, the part no layer above it covers, that a target's box must cover to be taken
    /// as the backdrop itself rather than a control the backdrop is drawn over.
    /// </summary>
    internal const double BackdropShare = 0.25;

    /// <summary>
    /// The share of a target's box that must lie inside the layer the model read on top at its point for the target to be
    /// taken as that layer's own, rather than as content under it.
    /// </summary>
    internal const double OnLayerShare = 0.85;

    /// <summary>
    /// The plan for the model's proposals. With the model's reading of the place (Rule A, part A2), a target the reading
    /// shows covered at its tap point is never chosen: under a backdrop, only the backdrop itself is a target, and under any
    /// other layer, only a target lying on that layer. Its skip reason names the layer. Without a reading the plan is made
    /// from the proposals and the tree as before, which the model's proposals, not the tree alone, decide. With
    /// <paramref name="only"/>, only those proposals are planned.
    /// </summary>
    public static AndroidInvestigationInventory Build(AndroidInteractionSnapshot start,
        IReadOnlyList<AndroidVisionProposal> proposals, AndroidProposalTreeReport tree, AndroidPlaceReading? reading = null,
        IReadOnlySet<int>? only = null)
    {
        if (!start.HasScreenCoordinates || start.Frame is not { } frame || start.App.Items is not { } items ||
            tree.Matches.Count != proposals.Count)
        {
            return new([], "Input testing unavailable. The proposals could not be aligned to the starting app tree.");
        }
        var nodes = items.Nodes.ToDictionary(node => node.Index);
        var entries = proposals.Select((proposal, index) =>
        {
            var match = tree.Matches[index];
            var declared = match.Kind == AndroidProposalTreeMatchKind.Matched ? match.Candidates[0].Item : null;
            var box = proposal.ImageBounds(frame.Width, frame.Height);
            var item = declared is null ? new AndroidInteractionCandidate(proposal.Label, "", [box], null, null) :
                declared with { Boxes = [box] };
            // Never enlarge a model-selected location into a larger declared hit area.
            if (match.Kind == AndroidProposalTreeMatchKind.Matched &&
                AndroidInteractionInventory.Intersection(match.Candidates[0].Bounds, box) is { } common)
            {
                item = item with { Boxes = [common] };
            }
            var direct = item.Role == "Inline link" || item.NodeIndex is { } id && AcceptsTouch(nodes[id]);
            var reason = match.Kind == AndroidProposalTreeMatchKind.Ambiguous ? match.Note is not null
                    ? "the Android tree and the picture disagree about what is at this place" : "the Android tree match is ambiguous" :
                item.Enabled == false ? "Android reports disabled" : null;
            reason ??= reading is null ? null : CoveredBy(reading, item.Boxes[0]);
            // On a later visit only the taps still pending are planned; the others keep the boxes the model read, which
            // may be stale, so they take no part in the overlap ranking.
            reason ??= only is not null && !only.Contains(index) ? "not planned on this visit" : null;
            return new Entry(new(item, true, reason is null) { ProposalIndex = index, VisionLabel = proposal.Label,
                OriginalProposalBox = box, TapSkipReason = reason }, box, direct);
        }).ToArray();

        // No geometry-only deduplication of the raw report. Refuse redundant
        // physical taps when overlapping suggestions cannot be separated.
        var ranked = entries.OrderByDescending(entry => entry.Direct).ThenBy(entry => Area(entry.Box))
            .ThenBy(entry => entry.Plan.ProposalIndex).ToArray();
        var kept = new List<Entry>();
        foreach (var entry in ranked)
        {
            if (!entry.Plan.Tap)
            {
                continue;
            }
            var overlap = kept.FirstOrDefault(other => Aliases(other, entry));
            if (overlap is not null)
            {
                // Exact repetitions can share one probe and its evidence.
                if (overlap.Box == entry.Box && overlap.Plan.Item.Boxes[0] == entry.Plan.Item.Boxes[0] &&
                    string.Equals(overlap.Plan.VisionLabel, entry.Plan.VisionLabel, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                entry.Plan = entry.Plan with { Tap = false, TapSkipReason =
                    $"overlaps proposal {overlap.Plan.ProposalIndex!.Value + 1} without a clearly separate touch target" };
                continue;
            }
            kept.Add(entry);
        }
        return new(entries.Select(entry => entry.Plan).ToArray(), "Only the original model proposals were selected for point tests.")
        {
            ProposalsOnly = true
        };
    }

    /// <summary>
    /// Why the model's reading shows a target's box covered at its tap point, its centre, or null when it is not: the
    /// point is on no layer, or on the layer the target lies on, or the target is the backdrop on top there. All model
    /// inference: the reading cannot tell a control on a layer from one wholly under it, which the tree's check of what a
    /// tap reaches still decides.
    /// </summary>
    internal static string? CoveredBy(AndroidPlaceReading reading, AndroidNodeBounds box)
    {
        var point = AndroidInteractionExploration.Center(box);
        if (reading.At(point.X, point.Y) is not { Layer: { } layer, Outside: false })
        {
            return null;
        }
        var layerBox = Bounds(reading.PhoneBox(layer.Box));
        var on = AndroidInteractionInventory.Intersection(box, layerBox) is { } common ? Area(common) : 0;
        if (layer.Kind == "backdrop")
        {
            // The backdrop's visible part: its box less what the layers above it cover of it.
            var above = reading.Layers.TakeWhile(other => !ReferenceEquals(other, layer));
            var visible = Area(layerBox) - above.Sum(other =>
                AndroidInteractionInventory.Intersection(Bounds(reading.PhoneBox(other.Box)), layerBox) is { } hidden ? Area(hidden) : 0);
            return visible > 0 && on >= BackdropShare * visible ? null :
                $"it is under the backdrop \"{layer.Name}\" the model read over it, which takes any touch there; only the backdrop " +
                "itself is tapped where it covers a point";
        }
        return on >= OnLayerShare * Area(box) ? null :
            $"its point is under the {layer.Kind} \"{layer.Name}\" the model read over it, which the target does not lie on, so a tap " +
            $"there would reach the {layer.Kind}";
    }

    private static AndroidNodeBounds Bounds((int Left, int Top, int Right, int Bottom) box) => new(box.Left, box.Top, box.Right, box.Bottom);

    internal static bool AcceptsTouch(AndroidTreeNode node) => node.Clickable || node.Checkable || node.Editable ||
        node.LongClickable || node.ContextClickable || node.Actions.Any(action => action.Id is 16 or 32 or 0x0102003c);

    private static bool Aliases(Entry a, Entry b)
    {
        if (AndroidInteractionInventory.Intersection(a.Box, b.Box) is not { } common)
        {
            return false;
        }
        var aId = a.Plan.Item.NodeIndex;
        var bId = b.Plan.Item.NodeIndex;
        var centerA = AndroidInteractionExploration.Center(a.Plan.Item.Boxes[0]);
        var centerB = AndroidInteractionExploration.Center(b.Plan.Item.Boxes[0]);
        var distinctControls = a.Direct && b.Direct && aId.HasValue && bId.HasValue && aId != bId;
        var distinctLinks = a.Direct && b.Direct && a.Plan.Item.Role == "Inline link" && b.Plan.Item.Role == "Inline link" &&
            !string.Equals(a.Plan.Item.Label, b.Plan.Item.Label, StringComparison.Ordinal);
        var smaller = Area(a.Box) <= Area(b.Box) ? a : b;
        var larger = smaller == a ? b : a;
        var smallerArea = Area(smaller.Box);
        var overlapArea = Area(common);
        // A small badge can straddle a larger proposal's edge instead of sitting fully inside it.
        var nested = overlapArea >= .85 * smallerArea ||
            smallerArea <= Area(larger.Box) / 3 && overlapArea >= .5 * smallerArea;
        if ((distinctControls || distinctLinks) && centerA != centerB)
        {
            // Do not probe a larger declaration at a point also inside the smaller one.
            // A separate declared control is only tested if its chosen point stands apart.
            var largerCenter = smaller == a ? centerB : centerA;
            return nested && AndroidInteractionInventory.Contains(smaller.Box, new(largerCenter.X, largerCenter.Y,
                    largerCenter.X + 1, largerCenter.Y + 1));
        }
        return centerA == centerB || nested ||
            aId.HasValue && aId == bId && a.Plan.Item.Role != "Inline link" && b.Plan.Item.Role != "Inline link";
    }

    private static long Area(AndroidNodeBounds box) => (long)(box.Right - box.Left) * (box.Bottom - box.Top);

    private sealed record Entry(AndroidInvestigationCandidate Candidate, AndroidNodeBounds Box, bool Direct)
    {
        public AndroidInvestigationCandidate Plan { get; set; } = Candidate;
    }
}
