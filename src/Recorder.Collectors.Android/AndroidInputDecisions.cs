using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>The decisions the explorer's sends state most often, built in one place (see <see cref="AndroidInputDecision"/>).</summary>
public sealed partial class AndroidInteractionExploration
{
    private const string ByProposal = "the model's proposal, matched in the tree";
    private const string ByTreeCandidate = "the tree's candidate";
    private const string BySavedControl = "a saved route control, found in the tree now";
    private const string ByChosenPoint = "a point the explorer chose";

    /// <summary>A decision of <paramref name="activity"/> under <paramref name="rule"/>, with no target.</summary>
    private static AndroidInputDecision Decide(string activity, string rule, string? purpose = null) => new(activity, purpose, rule, null);

    /// <summary>The targets tested at a point: their names, the box the point was placed in, and where they came from.</summary>
    private static AndroidPlannedTarget Planned(IReadOnlyList<Finding> targets, AndroidNodeBounds box) =>
        new(string.Join(", ", targets.Select(TargetName)), box,
            targets.Any(target => target.Candidate.ProposalIndex is not null) ? ByProposal : ByTreeCandidate);

    /// <summary>A saved control found in the tree now, as a route step or a way back taps it.</summary>
    private static AndroidPlannedTarget Planned(AndroidTreeNode node, string by = BySavedControl) => AndroidPlannedTarget.Of(node, by);

    /// <summary>A point the explorer chose with no control at it, such as a point outside a panel or a drag's start.</summary>
    private static AndroidPlannedTarget ChosenPoint(string words, AndroidInteractionPoint point) =>
        new(words, new AndroidNodeBounds(point.X, point.Y, point.X + 1, point.Y + 1), ByChosenPoint);

    /// <summary>A key or mode input of a test pass, with no target.</summary>
    private static AndroidInputDecision Preparing(string rule = AndroidExplorerRules.ModesForPass, string? purpose = null) =>
        Decide(AndroidExplorerRecords.PreparingModes, rule, purpose);
}
