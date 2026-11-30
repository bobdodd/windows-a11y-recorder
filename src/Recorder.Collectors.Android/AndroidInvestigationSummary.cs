namespace Recorder.Collectors.Android;

/// <summary>One vision target's results, in words, for the summary table.</summary>
public sealed record AndroidInvestigationSummaryRow(int Number, string Target, string TreeMatch,
    string Swipe, string Explore, string Tab, string Touch);

/// <summary>Vision targets one method did not establish, for manual review.</summary>
public sealed record AndroidInvestigationReviewGroup(string Method, IReadOnlyList<string> Targets);

public sealed record AndroidInvestigationSummary(string Headline, IReadOnlyList<string> Counts,
    IReadOnlyList<AndroidInvestigationReviewGroup> NeedsReview, IReadOnlyList<AndroidInvestigationSummaryRow> Rows)
{
    public const string SwipeMethod = "TalkBack swipe";
    public const string ExploreMethod = "TalkBack Explore by Touch";
    public const string TabMethod = "Keyboard Tab";
    public const string TouchMethod = "Direct touch";

    /// <summary>
    /// Reads only the structured outcomes the run recorded. A target is listed for review when
    /// a method did not verify it, whether it was not reached, unclear, skipped or not tested.
    /// </summary>
    public static AndroidInvestigationSummary Build(IReadOnlyList<AndroidVisionProposal> proposals,
        AndroidProposalTreeReport? tree, AndroidInvestigationReport? input, string? inputUnavailable)
    {
        var findings = new Dictionary<int, AndroidInvestigationFinding>();
        foreach (var finding in input?.Findings ?? [])
        {
            if (finding.ProposalIndex is { } index)
            {
                findings[index] = finding;
            }
        }
        var rows = new List<AndroidInvestigationSummaryRow>();
        var talkBack = new List<string>();
        var tab = new List<string>();
        var touch = new List<string>();
        int swipeReached = 0, exploreReached = 0, tabReached = 0, clicked = 0, review = 0;
        for (var index = 0; index < proposals.Count; index++)
        {
            var number = index + 1;
            var target = $"{number}. {proposals[index].Label}";
            findings.TryGetValue(index, out var finding);
            var swipe = finding?.SwipeOutcome ?? AndroidReachOutcome.NotRun;
            var explore = finding?.ExploreOutcome ?? AndroidReachOutcome.NotRun;
            var keyboard = finding?.TabOutcome ?? AndroidReachOutcome.NotRun;
            var tap = finding?.TouchOutcome ?? AndroidTouchOutcome.NotRun;
            swipeReached += swipe == AndroidReachOutcome.Reached ? 1 : 0;
            exploreReached += explore == AndroidReachOutcome.Reached ? 1 : 0;
            tabReached += keyboard == AndroidReachOutcome.Reached ? 1 : 0;
            clicked += tap == AndroidTouchOutcome.Click ? 1 : 0;
            rows.Add(new(number, proposals[index].Label, Match(tree, index),
                Word(swipe), Word(explore), Word(keyboard), Word(tap)));
            review += swipe != AndroidReachOutcome.Reached || explore != AndroidReachOutcome.Reached ||
                keyboard != AndroidReachOutcome.Reached || tap != AndroidTouchOutcome.Click ? 1 : 0;

            if (swipe != AndroidReachOutcome.Reached || explore != AndroidReachOutcome.Reached)
            {
                talkBack.Add($"{target}: swipe {Phrase(swipe, finding?.SwipeReason)}; " +
                    $"Explore by Touch {Phrase(explore, finding?.ExploreReason)}.");
            }
            if (keyboard != AndroidReachOutcome.Reached)
            {
                tab.Add($"{target}: {Phrase(keyboard, finding?.TabReason)}.");
            }
            if (tap != AndroidTouchOutcome.Click)
            {
                touch.Add($"{target}: {Phrase(tap, finding?.TouchReason)}.");
            }
        }

        var groups = new List<AndroidInvestigationReviewGroup>();
        if (talkBack.Count > 0)
        {
            groups.Add(new("TalkBack: swipe or Explore by Touch", talkBack));
        }
        if (tab.Count > 0)
        {
            groups.Add(new(TabMethod, tab));
        }
        if (touch.Count > 0)
        {
            groups.Add(new(TouchMethod, touch));
        }

        var total = proposals.Count;
        string headline;
        if (total == 0)
        {
            headline = "The model proposed no vision targets, so nothing was tested.";
        }
        else if (input is null)
        {
            headline = $"No input was tested on the {Targets(total)}. " + (inputUnavailable ?? "");
        }
        else if (review == 0)
        {
            headline = $"All {Targets(total)} were reached by TalkBack swipe, Explore by Touch and Tab, " +
                "and each tap produced an Android click on the matched control.";
        }
        else
        {
            headline = $"{review} of {Targets(total)} {(review == 1 ? "needs" : "need")} manual review. Each is listed below under the method that did not verify it.";
        }
        var counts = total == 0 || input is null ? Array.Empty<string>() : new[]
        {
            $"{SwipeMethod}: {swipeReached} of {total} reached.",
            $"{ExploreMethod}: {exploreReached} of {total} reached.",
            $"{TabMethod}: {tabReached} of {total} reached.",
            $"{TouchMethod}: {clicked} of {total} produced an Android click on the matched control."
        };
        return new(headline.TrimEnd(), counts, groups, rows);

        static string Targets(int count) => count == 1 ? "1 vision target" : $"{count} vision targets";
    }

    public static string Word(AndroidReachOutcome outcome) => outcome switch
    {
        AndroidReachOutcome.Reached => "Reached",
        AndroidReachOutcome.Unclear => "Unclear",
        AndroidReachOutcome.NotReached => "Not reached",
        AndroidReachOutcome.NoTreeMatch => "No tree match",
        AndroidReachOutcome.Skipped => "Skipped",
        _ => "Not tested"
    };

    public static string Word(AndroidTouchOutcome outcome) => outcome switch
    {
        AndroidTouchOutcome.Click => "Click",
        AndroidTouchOutcome.ClickElsewhere => "Click on another control",
        AndroidTouchOutcome.PictureOnly => "Picture change only",
        AndroidTouchOutcome.Unclear => "Unclear",
        AndroidTouchOutcome.NoResponse => "No response",
        AndroidTouchOutcome.Skipped => "Skipped",
        _ => "Not tested"
    };

    private static string Phrase(AndroidReachOutcome outcome, string? reason) =>
        Word(outcome).ToLowerInvariant() + (outcome != AndroidReachOutcome.Reached && reason is { Length: > 0 } ? $" ({Trim(reason)})" : "");

    private static string Phrase(AndroidTouchOutcome outcome, string? reason) =>
        Word(outcome).ToLowerInvariant() + (outcome != AndroidTouchOutcome.Click && reason is { Length: > 0 } ? $" ({Trim(reason)})" : "");

    private static string Trim(string reason) => reason.Trim().TrimEnd('.');

    private static string Match(AndroidProposalTreeReport? tree, int index)
    {
        if (tree?.Matches is not { } matches || index >= matches.Count)
        {
            return "Not compared";
        }
        var match = matches[index];
        return match.Kind switch
        {
            AndroidProposalTreeMatchKind.Matched when match.Candidates.Count > 0 => Describe(match.Candidates[0].Item),
            AndroidProposalTreeMatchKind.Ambiguous => $"Ambiguous ({match.PlausibleCount} candidates)",
            _ => "No clear match"
        };

        static string Describe(AndroidInteractionCandidate item) =>
            $"{item.Label} ({(string.IsNullOrWhiteSpace(item.Role) ? "Android node" : item.Role)}, node {item.NodeIndex})";
    }
}
