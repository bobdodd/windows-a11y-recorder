using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// A fresh tree read before a point is skipped (android-screen-understanding-plan.md, slice 33). Android can hand the
/// companion one read that disagrees with the screen: in one phone run, a read taken just after another for the same
/// change placed the app's content far below the screen and marked it not visible, while the picture had not moved and
/// the next read was right again. The companion reads the tree when Android sends an event, and a skipped point sends
/// no input, so with nothing else happening that read stays the latest and every later point is judged on it. Before a
/// point is skipped for a reason judged from the tree, the recorder asks the companion to read every window again, once
/// for each read, and judges the point on the fresh read.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    internal const string TargetsChanged = "the Android touch targets at this point changed or were not unique";
    internal const string ExploreOutside = "the point is outside the app or covered";
    internal const string TapOutside = "the point was covered or outside the app";

    /// <summary>The latest tree read a recheck was asked for or was given, so each read is rechecked once.</summary>
    private long _recheckedTree = -1;

    /// <summary>Whether a point's problem was judged from the tree, so a fresh read could judge it otherwise.</summary>
    private static bool TreeJudged(string? problem) =>
        problem is InvestigationViewport.NotReverified or TargetsChanged or ExploreOutside or TapOutside;

    /// <summary>
    /// The screen on a fresh tree read of every window, started after the picture shown when it was asked for, with the
    /// picture at <paramref name="box"/> unchanged meanwhile, and checked as any screen before input is. Null when the
    /// companion cannot be asked, the read in use was already rechecked or came from a recheck, or no fresh read came.
    /// </summary>
    private async Task<AndroidInteractionSnapshot?> RecheckTreeAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot current, AndroidNodeBounds box, CancellationToken token,
        AndroidLivePreviewFrame? pictureBaseline = null)
    {
        if (_requestTrees is null || current.App.Items is not { SnapshotIndex: var judged } || judged <= _recheckedTree)
        {
            return null;
        }
        _recheckedTree = judged;
        if (await FreshTreeAsync(box, token).ConfigureAwait(false) is not { App.Items.SnapshotIndex: var read } || read <= judged)
        {
            return null;
        }
        var verified = await VerifyAsync(viewport, current.Cursor, token, pictureBaseline: pictureBaseline).ConfigureAwait(false);
        _recheckedTree = Math.Max(_recheckedTree, verified.App.Items?.SnapshotIndex ?? read);
        return verified;
    }

    /// <summary>The note for a point judged again on a fresh tree read.</summary>
    private static string RecheckNote(long judged, long read, bool cleared) => cleared ?
        $"The tree read in use (tree {judged}) did not agree with the start at this point, and the recorder asked Android to read " +
        $"the app again before skipping it: the fresh read (tree {read}) did agree, so the point was judged on it (observation from " +
        "the trees)." :
        $"The recorder asked Android to read the app again before skipping this point: the fresh read (tree {read}) did not " +
        "agree with the start at this point either (observation from the trees).";
}
