using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// What the model saw on one mapped segment of a long screen, for merging the targets seen in more than one segment:
/// the segment's number, the model's proposals on its picture, the picture's size, the mapped container's box on the
/// phone's screen in that segment, and how far the content had moved on from the first segment, in pixels.
/// </summary>
internal sealed record AndroidSegmentSight(int Number, IReadOnlyList<AndroidVisionProposal> Proposals, int Width, int Height,
    AndroidNodeBounds Container, int OffsetX, int OffsetY)
{
    /// <summary>
    /// For each proposal, whether the Android node it was matched to lies inside the mapped container in the tree, so it
    /// moves with the content (true), or outside it, as a button drawn over the list (false); null where there is no
    /// single match, and the proposal's place on the picture decides. Null for none known.
    /// </summary>
    public IReadOnlyList<bool?>? Moves { get; init; }
}

/// <summary>
/// Where one proposal of a segment is tested: on its own segment, or, as the same target seen in another segment, there.
/// </summary>
internal sealed record AndroidSegmentTarget(int Segment, int Proposal, AndroidSegmentTarget? SameAs = null)
{
    /// <summary>True when the proposal is tested on its own segment.</summary>
    public bool Kept => SameAs is null;
}

/// <summary>
/// Merges the targets the model saw on more than one segment of a mapped screen (stage 3, step 5 of
/// docs/architecture/android-screen-understanding-plan.md). Each proposal is placed in the stitched screen: a proposal
/// matched to a node inside the mapped container in Android's tree moves with the content, by its segment's offset, and
/// one matched to a node outside it, as a button drawn over the list, stays where it was on the phone's screen; without a
/// single match, a proposal whose centre lies in the container moves and one outside it, as on a bar, stays. Two proposals from different segments are the same target when they have the
/// same words, ignoring case and spaces at the ends, and overlap there by at least half of the smaller one. The one kept is
/// the one the model saw largest, as the one least cut by the edge of the screen or of the list; on a tie, the earlier
/// segment's. This is inference from the model's boxes, the tree matches and the stitched offsets.
/// </summary>
internal static class AndroidSegmentTargets
{
    internal static IReadOnlyList<IReadOnlyList<AndroidSegmentTarget>> Merge(IReadOnlyList<AndroidSegmentSight> sights)
    {
        var placed = new List<(AndroidSegmentTarget Target, string Label, AndroidNodeBounds Box, long Area)>();
        var result = sights.Select(sight => new AndroidSegmentTarget[sight.Proposals.Count]).ToArray();
        for (var at = 0; at < sights.Count; at++)
        {
            var sight = sights[at];
            for (var index = 0; index < sight.Proposals.Count; index++)
            {
                var proposal = sight.Proposals[index];
                var box = proposal.ImageBounds(sight.Width, sight.Height);
                var moves = (sight.Moves is { } known && index < known.Count ? known[index] : null) ?? Inside(sight.Container, box);
                var stitched = moves ?
                    new AndroidNodeBounds(box.Left + sight.OffsetX, box.Top + sight.OffsetY, box.Right + sight.OffsetX, box.Bottom + sight.OffsetY) : box;
                var label = proposal.Label.Trim();
                var area = Area(box);
                var target = new AndroidSegmentTarget(sight.Number, index);
                var same = placed.FindIndex(entry => entry.Target.Segment != sight.Number &&
                    string.Equals(entry.Label, label, StringComparison.OrdinalIgnoreCase) && Overlapping(entry.Box, stitched));
                if (same < 0)
                {
                    placed.Add((target, label, stitched, area));
                    result[at][index] = target;
                    continue;
                }
                var kept = placed[same];
                if (area > kept.Area)
                {
                    // This one was seen more whole: it is tested here, and the one kept before is the same target.
                    placed[same] = (target, label, stitched, area);
                    result[at][index] = target;
                    var before = Array.FindIndex(sights.ToArray(), entry => entry.Number == kept.Target.Segment);
                    result[before][kept.Target.Proposal] = kept.Target with { SameAs = target };
                    // Proposals that were the same as the one replaced follow it.
                    for (var segment = 0; segment < result.Length; segment++)
                    {
                        for (var other = 0; other < result[segment].Length; other++)
                        {
                            if (result[segment][other]?.SameAs is { } owner && owner == kept.Target)
                            {
                                result[segment][other] = result[segment][other] with { SameAs = target };
                            }
                        }
                    }
                }
                else
                {
                    result[at][index] = target with { SameAs = kept.Target };
                }
            }
        }
        return result;
    }

    private static bool Inside(AndroidNodeBounds container, AndroidNodeBounds box)
    {
        var x = (box.Left + box.Right) / 2;
        var y = (box.Top + box.Bottom) / 2;
        return x >= container.Left && x < container.Right && y >= container.Top && y < container.Bottom;
    }

    private static long Area(AndroidNodeBounds box) => (long)Math.Max(0, box.Right - box.Left) * Math.Max(0, box.Bottom - box.Top);

    private static bool Overlapping(AndroidNodeBounds first, AndroidNodeBounds second)
    {
        var smaller = Math.Min(Area(first), Area(second));
        return smaller > 0 && AndroidInteractionInventory.Intersection(first, second) is { } both && 2 * Area(both) >= smaller;
    }
}
