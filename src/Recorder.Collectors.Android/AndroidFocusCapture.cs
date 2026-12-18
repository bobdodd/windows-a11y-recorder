using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// A swipe or Tab stop as the investigation first reached it, for the focus order check: its label, where it was on the
/// screen, whether it comes after the starting focus in the order (false for a stop a left swipe reached first), whether
/// the recorder had put the focus back before it, why it cannot be compared when it cannot, whether it is in the mapped
/// list's content, the list's box then, whether the list had scrolled since the start, and the list view it was read in:
/// null for the list as testing began, -1 when that view is unknown. For the focus checks it also keeps the content drawn
/// over it then, whether it lies outside the open panel, and the nodes it reads, by their stop keys (see
/// <see cref="AndroidFocusReach"/>).
/// </summary>
internal sealed record AndroidFocusCapture(AndroidInvestigationPasses Method, string Label, AndroidNodeBounds Bounds, bool Forward,
    bool Recovered, string? NotCompared, bool InList, AndroidNodeBounds? Container, bool Scrolled, int? View)
{
    public AndroidFocusCover? Cover { get; init; }
    public bool Outside { get; init; }
    public IReadOnlyList<AndroidTalkBackExploration.NodeKey> Reads { get; init; } = [];
}
