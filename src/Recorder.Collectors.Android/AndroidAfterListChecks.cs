namespace Recorder.Collectors.Android;

/// <summary>
/// The checks after the swipe and Tab passes for targets outside a mapped list that keeps loading more, or whose content
/// repeats, when the pass ended in that list: the pass ends at the first item past the mapped part, so a target after the
/// list in the pass's order is never reached by it. TalkBack can put its focus on such a target by Explore by Touch, so
/// each one shown on screen is checked as a target on a slide is: Explore by Touch on it, a swipe left to the stop before
/// it, and a swipe right back, which alone can credit it. Tab keys move input focus only forwards, and no input the
/// recorder sends puts input focus on a control without pressing it, so such a target that can take input focus is
/// reported as not tested by Tab, with the reason.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private async Task<(AndroidInteractionSnapshot Current, string? Summary)> SwipeAfterListAsync(InvestigationViewport viewport,
        AndroidInteractionSnapshot current, IReadOnlyList<Finding> rows, IProgress<string>? progress, CancellationToken token)
    {
        var due = rows.Where(row => !row.SwipeReached && row.Candidate.Item.Boxes.Count > 0 && viewport.OutsideList(row)).ToArray();
        if (due.Length == 0)
        {
            return (current, null);
        }
        var opening = $"Checked after the pass, as the right swipes ended in {viewport.ListGoesOn} before reaching it: ";
        var gap = $"the right swipes ended in {viewport.ListGoesOn} before reaching it, and it was not shown on screen after the " +
            "pass to be checked";
        int reached = 0, unshown = 0;
        foreach (var row in due)
        {
            current = await VerifyAsync(viewport, current.Cursor, token).ConfigureAwait(false);
            if (viewport.Shown(row) is null)
            {
                row.SwipeUntested(gap);
                unshown++;
                continue;
            }
            progress?.Report($"Checking {TargetName(row)} by swipe after the pass. Leave the phone untouched.");
            var check = await SwipeCheckAsync(viewport, current, row, opening, token).ConfigureAwait(false);
            current = check.Current;
            row.Swipe.Add(check.Line);
            if (check.Reached)
            {
                reached++;
                row.Swiped();
            }
        }
        var checkedCount = due.Length - unshown;
        var parts = new List<string>();
        if (checkedCount > 0)
        {
            parts.Add($"{checkedCount} checked after the pass by Explore by Touch, a swipe left and a swipe right back, of which {reached} " +
                $"{(reached == 1 ? "was" : "were")} reached by that swipe right");
        }
        if (unshown > 0)
        {
            parts.Add($"{unshown} not shown on screen to be checked, so not tested by swipe");
        }
        return (current, $"The right swipes ended in {viewport.ListGoesOn}, so anything after the list in TalkBack's order is " +
            "reached by right swipes only past every item the list goes on to give (inference from the map). Of the " +
            $"{(due.Length == 1 ? "one target" : $"{due.Length} targets")} outside the list that the swipes did not reach, {string.Join(", and ", parts)}; see each " +
            "target's details.");
    }

    /// <summary>
    /// For the Tab pass that ended in the list: each target outside it that the keys did not reach and that Android
    /// reports can take input focus is not tested by Tab, with the reason. Returns a sentence for the pass summary, or
    /// null when there are none.
    /// </summary>
    private static string? TabAfterList(InvestigationViewport viewport, IReadOnlyList<Finding> rows)
    {
        var due = rows.Where(row => !row.TabReached && viewport.OutsideList(row) && viewport.Original(row) is { Focusable: true })
            .ToArray();
        if (due.Length == 0)
        {
            return null;
        }
        var reason = $"the Tab keys ended in {viewport.ListGoesOn} before reaching it; Tab keys move input focus only forwards, " +
            "and no input the recorder sends puts input focus on a control without pressing it, so it could not be tabbed to " +
            "from past the list";
        foreach (var row in due)
        {
            row.TabUntested(reason);
        }
        return $"{Plural(due.Length, "target")} outside the list that Android reports can take input focus {(due.Length == 1 ? "was" : "were")} " +
            "not reached by the keys, and so not tested by Tab: anything after the list in the Tab order is reached by Tab keys only " +
            "past every item the list goes on to give (inference from the map and the tree).";
    }
}
