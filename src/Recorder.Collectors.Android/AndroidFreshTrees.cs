using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// Fresh tree reads for content that moves by itself (android-screen-understanding-plan.md, fixes after run 115204).
/// The companion reads the app's tree when Android sends an event, and a pager or carousel turning its page can send
/// one content change as the turn starts and none when it ends, so the last read can show the page before the turn
/// for as long as nothing else happens. Before the model's screenshot of a slide is matched to the tree, and before any
/// input on a target inside an area that moves by itself, the recorder asks the companion to read every window again,
/// and takes the read only when it started after the picture it is for and the area's picture did not change from
/// then until a picture shown after the read started.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    /// <summary>Asks the companion to read every window again; null when it cannot be asked.</summary>
    private Func<CancellationToken, Task>? _requestTrees;

    /// <summary>How many rounds of the watch wait a fresh read is waited for, about 2 seconds.</summary>
    private const int FreshTreeRounds = 8;

    /// <summary>How many times a read is asked for when the area moved while one was taken.</summary>
    private const int FreshTreeTries = 3;

    internal void ConfigureTreeRequests(Func<CancellationToken, Task>? request) => _requestTrees = request;

    /// <summary>
    /// A screen whose app tree read started after the picture shown when it was asked for, with <paramref name="area"/>
    /// unchanged in the picture from then until a picture shown after the read started, so the tree holds what the
    /// area shows. Asked for again when the area moved meanwhile, up to 3 times. Null when the companion cannot be
    /// asked, or no such read came.
    /// </summary>
    private async Task<AndroidInteractionSnapshot?> FreshTreeAsync(AndroidNodeBounds area, CancellationToken token)
    {
        if (_requestTrees is not { } request)
        {
            return null;
        }
        for (var attempt = 0; attempt < FreshTreeTries; attempt++)
        {
            if (Capture() is not { Frame: { ShownPhoneNanoseconds: { } shown } frame })
            {
                return null;
            }
            var crop = AndroidInvestigationPictures.Pixels(frame, area);
            await request(token).ConfigureAwait(false);
            var moved = false;
            for (var round = 0; round < FreshTreeRounds && !moved; round++)
            {
                await _watchWait(token).ConfigureAwait(false);
                if (Capture() is not { Frame: { ShownPhoneNanoseconds: { } now } later } current)
                {
                    continue;
                }
                if (AndroidSlideShow.Differs(crop, AndroidInvestigationPictures.Pixels(later, area)) is not <= SameArea)
                {
                    moved = true;
                }
                else if (current.App.Items is { StartedPhoneNanoseconds: > 0 and var started } && started >= shown && now >= started)
                {
                    return current;
                }
            }
        }
        return null;
    }

    /// <summary>The share of an area's sampled points that may differ while it still counts as unchanged.</summary>
    private const double SameArea = 0.05;

    /// <summary>The area that moves by itself holding most of <paramref name="box"/>, or null when none does.</summary>
    private static AndroidNodeBounds? MovingAreaOf(InvestigationViewport viewport, AndroidNodeBounds box) =>
        viewport.WatchedAreas.FirstOrDefault(area => HeldInside(box, area));

    /// <summary>
    /// Before input on <paramref name="box"/>: when it lies mostly inside an area that moves by itself and the companion
    /// can be asked, waits for a fresh tree read of the area (see <see cref="FreshTreeAsync"/>). Returns false when the
    /// read was needed and did not come, so the tree in use may be older than the picture.
    /// </summary>
    private async Task<bool> FreshForInputAsync(InvestigationViewport viewport, AndroidNodeBounds box, CancellationToken token) =>
        _requestTrees is null || MovingAreaOf(viewport, box) is not { } area ||
        await FreshTreeAsync(area, token).ConfigureAwait(false) is not null;

    /// <summary>The note for a target whose input went ahead without a fresh tree read of its moving area.</summary>
    private const string StaleTreeNote = "Its area moves by itself, and no Android tree read was taken while the area was still before " +
        "this input, so the tree it was checked against may be older than the picture (observation from the tree's read time and the picture).";
}
