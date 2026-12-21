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
    /// <summary>Ends the headline when targets need review; a summary of several screens leaves it out.</summary>
    public const string ListedBelow = "Each is listed below under the method that did not verify it.";
    /// <summary>
    /// Begins the headline when the model proposed no targets; a reason given for no input that begins with it, as an
    /// exploration's that says how many segments the model read, is the headline.
    /// </summary>
    public const string NoTargets = "The model proposed no vision targets";
    public const string LookAlikeGroup = "Looks like a control, but isn't";
    public const string ChangesGroup = "Changes without input";
    public const string HiddenGroup = "Reached but not shown on screen";
    public const string UnfocusedScrollGroup = "Scrolled by a swipe that moved no focus";
    public const string ValuesGroup = "A value a tap changed and the recorder did not put back";
    public const string BehindGroup = "Reached behind the panel";
    public const string ElsewhereGroup = "Tested on another segment";
    public const string LookAlikeNote = "Android declares no touch action where these were tapped, and nothing " +
        "responded to the tap. Each may be a control that does not work, or something that should not look like a control.";

    /// <summary>
    /// What a target's details say for each method when the target is the same as one seen more whole on another segment
    /// and was tested there: that segment, rather than that the target was not tested. Null for a target tested here.
    /// </summary>
    public static string? ElsewhereDetail(IReadOnlyDictionary<int, string>? elsewhere, int index) =>
        elsewhere is not null && elsewhere.TryGetValue(index, out var other)
            ? $"Tested on {other}, where the same target was seen more whole, so its results are given there." : null;

    /// <summary>
    /// Reads only the structured outcomes the run recorded. A target is listed for review when
    /// a method did not verify it, whether it was not reached, unclear, skipped or not tested.
    /// A target that looks like a control to the model, with no Android touch action at any
    /// tapped point and no response to the tap, is also listed in its own group. On a long screen tested segment by
    /// segment, <paramref name="elsewhere"/> gives the targets that are the same as one seen more whole on another
    /// segment, with that segment in words, such as "segment 2": they are tested there, listed in their own group and
    /// not counted here. <paramref name="swipeAndTab"/>, for a segment further down, says in words where TalkBack swipe
    /// and Tab ran, as they run once for the whole screen from its start, and how their stops were tied to its targets.
    /// </summary>
    public static AndroidInvestigationSummary Build(IReadOnlyList<AndroidVisionProposal> proposals,
        AndroidProposalTreeReport? tree, AndroidInvestigationReport? input, string? inputUnavailable,
        IReadOnlyDictionary<int, string>? elsewhere = null, string? swipeAndTab = null)
    {
        var elsewhereTargets = new List<string>();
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
        var lookAlikes = new List<string>();
        var behindTargets = new List<string>();
        int swipeReached = 0, exploreReached = 0, tabReached = 0, clicked = 0, closedPanel = 0, review = 0, swipeHidden = 0,
            tabHidden = 0;
        for (var index = 0; index < proposals.Count; index++)
        {
            var number = index + 1;
            var target = $"{number}. {proposals[index].Label}";
            findings.TryGetValue(index, out var finding);
            if (elsewhere is not null && elsewhere.TryGetValue(index, out var other))
            {
                // The same target, seen more whole on another segment, where it was tested.
                var there = $"On {other}";
                rows.Add(new(number, proposals[index].Label, Match(tree, index), there, there, there, there));
                elsewhereTargets.Add($"{target}: the same target was seen more whole on {other}, so it was tested there.");
                continue;
            }
            var swipe = finding?.SwipeOutcome ?? AndroidReachOutcome.NotRun;
            var explore = finding?.ExploreOutcome ?? AndroidReachOutcome.NotRun;
            var keyboard = finding?.TabOutcome ?? AndroidReachOutcome.NotRun;
            var tap = finding?.TouchOutcome ?? AndroidTouchOutcome.NotRun;
            rows.Add(new(number, proposals[index].Label, Match(tree, index),
                Word(swipe), Word(explore), Word(keyboard), Word(tap)));
            if (finding?.Behind is { } under)
            {
                // A target on the screen behind a panel is that screen's, where its taps were tested: whether focus
                // reaches it while the panel is open is a finding about the panel, not a gap in the target's testing.
                behindTargets.Add($"{target}: on {under}, behind the panel, where its taps were tested. While the panel was " +
                    $"open: swipe {Word(swipe).ToLowerInvariant()}; Explore by Touch {Word(explore).ToLowerInvariant()}; " +
                    $"Tab {Word(keyboard).ToLowerInvariant()}.");
                continue;
            }
            swipeReached += swipe == AndroidReachOutcome.Reached ? 1 : 0;
            exploreReached += explore == AndroidReachOutcome.Reached ? 1 : 0;
            tabReached += keyboard == AndroidReachOutcome.Reached ? 1 : 0;
            swipeHidden += swipe == AndroidReachOutcome.ReachedHidden ? 1 : 0;
            tabHidden += keyboard == AndroidReachOutcome.ReachedHidden ? 1 : 0;
            clicked += tap == AndroidTouchOutcome.Click ? 1 : 0;
            closedPanel += tap == AndroidTouchOutcome.ClosedPanel ? 1 : 0;
            review += swipe != AndroidReachOutcome.Reached || keyboard != AndroidReachOutcome.Reached ||
                explore != AndroidReachOutcome.Reached || !Verified(tap) ? 1 : 0;

            if (swipe != AndroidReachOutcome.Reached || explore != AndroidReachOutcome.Reached)
            {
                talkBack.Add($"{target}: swipe {Phrase(swipe, finding?.SwipeReason)}; " +
                    $"Explore by Touch {Phrase(explore, finding?.ExploreReason)}.");
            }
            if (keyboard != AndroidReachOutcome.Reached)
            {
                tab.Add($"{target}: {Phrase(keyboard, finding?.TabReason)}.");
            }
            if (!Verified(tap))
            {
                touch.Add($"{target}: {Phrase(tap, finding?.TouchReason)}.");
            }
            if (tap == AndroidTouchOutcome.NoResponse && finding?.TouchDeclaredAtTap == false)
            {
                lookAlikes.Add($"{target}: no Android touch action at the tapped point; no response to the tap.");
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
        if (lookAlikes.Count > 0)
        {
            groups.Add(new(LookAlikeGroup, lookAlikes));
        }
        var watched = input?.QuietWatch?.Items ?? [];
        var changes = watched.Where(item => item.ReviewFor is not null).Select(item => $"{item.Name}: {Trim(item.ReviewFor!)}.").ToList();
        if (input?.Interruption is { } interruption)
        {
            changes.Add(interruption.Sentence + " It interrupted the first investigation, so the screen was investigated again from the start.");
        }
        if (input?.Appeared is { } appeared)
        {
            changes.Add(appeared.Sentence + " Testing of the screen stopped there.");
        }
        if (changes.Count > 0)
        {
            groups.Add(new(ChangesGroup, changes));
        }
        var left = (input?.Values ?? []).Where(value => !value.Restored).Select(value => $"{value.Target}: {Trim(value.Detail)}.").ToList();
        if (left.Count > 0)
        {
            groups.Add(new(ValuesGroup, left));
        }
        var hidden = input?.HiddenStops ?? [];
        if (hidden.Count > 0)
        {
            groups.Add(new(HiddenGroup, hidden));
        }
        if (input?.UnfocusedScrolls is { Count: > 0 } unfocused)
        {
            groups.Add(new(UnfocusedScrollGroup, unfocused));
        }
        var behind = input?.BehindPanel ?? [];
        if (behind.Count > 0 || behindTargets.Count > 0)
        {
            groups.Add(new(BehindGroup, [.. behindTargets, .. behind]));
        }
        if (elsewhereTargets.Count > 0)
        {
            groups.Add(new(ElsewhereGroup, elsewhereTargets));
        }
        var behindNote = behind.Count == 0 ? "" : $" {(behind.Count == 1 ? "1 swipe, Explore by Touch or Tab stop" :
            $"{behind.Count} swipe, Explore by Touch or Tab stops")} landed outside the panel, on the screen behind it, listed " +
            $"under {BehindGroup}.";
        var hiddenNote = behindNote + (hidden.Count == 0 ? "" : $" {(hidden.Count == 1 ? "1 swipe or Tab stop" : $"{hidden.Count} swipe or Tab stops")} " +
            $"landed on content Android reported as not visible on screen, listed under {HiddenGroup}.") +
            (input?.UnfocusedScrolls is not { Count: > 0 } scrolls ? "" : $" {(scrolls.Count == 1 ? "1 swipe" : $"{scrolls.Count} swipes")} " +
                $"scrolled content with TalkBack's focus moved nowhere, listed under {UnfocusedScrollGroup}.");

        var targetsNote = behindTargets.Count == 0 ? "" : $" {(behindTargets.Count == 1 ? "1 vision target lies" :
            $"{behindTargets.Count} vision targets lie")} on the screen behind the panel, where {(behindTargets.Count == 1 ? "its" :
            "their")} taps were tested, so {(behindTargets.Count == 1 ? "it is" : "they are")} listed under {BehindGroup} " +
            "and not counted here.";
        var elsewhereNote = elsewhereTargets.Count == 0 ? "" : $" {(elsewhereTargets.Count == 1 ? "1 vision target is" :
            $"{elsewhereTargets.Count} vision targets are")} the same as one seen more whole on another segment, where " +
            $"{(elsewhereTargets.Count == 1 ? "it was" : "they were")} tested, so {(elsewhereTargets.Count == 1 ? "it is" : "they are")} " +
            $"listed under {ElsewhereGroup} and not counted here.";
        hiddenNote = targetsNote + elsewhereNote + hiddenNote;
        var total = proposals.Count - behindTargets.Count - elsewhereTargets.Count;
        string headline;
        if (proposals.Count == 0)
        {
            // An exploration that read more than one segment says how many, and what was tested further down.
            headline = inputUnavailable is { } why && why.StartsWith(NoTargets, StringComparison.Ordinal) ? why :
                NoTargets + ", so nothing was tested.";
        }
        else if (input is null)
        {
            headline = $"No input was tested on the {Targets(total)}. " + (inputUnavailable ?? "");
        }
        else if (total == 0 && behindTargets.Count == 0)
        {
            headline = "Every vision target here was tested on another segment." + hiddenNote;
        }
        else if (total == 0)
        {
            headline = "No vision target lies on the panel itself." + hiddenNote;
        }
        else if (review == 0)
        {
            const string methods = "TalkBack swipe, Explore by Touch and Tab";
            headline = (total == 1 ? $"The 1 vision target was reached by {methods}, and its tap " :
                    $"All {total} vision targets were reached by {methods}, and each tap ") +
                (closedPanel == 0 ? "produced an Android click on the matched control." : closedPanel == total ?
                    $"closed the panel it was on, which Android reports without a click event." :
                    $"produced an Android click on the matched control or closed the panel it was on.") +
                (changes.Count > 0 ? $" {Changes(changes.Count)} without input {(changes.Count == 1 ? "needs" : "need")} manual review, " +
                    $"listed under {ChangesGroup}." : "") + hiddenNote;
        }
        else
        {
            headline = $"{review} of {Targets(total)} {(review == 1 ? "needs" : "need")} manual review" +
                (changes.Count > 0 ? $", and so {(changes.Count == 1 ? "does" : "do")} {Changes(changes.Count).ToLowerInvariant()} without input. " :
                    ". ") + ListedBelow + hiddenNote;
        }
        var counts = total == 0 || input is null ? Array.Empty<string>() : new string?[]
        {
            $"{SwipeMethod}: {swipeReached} of {total} reached{HiddenCount(swipeHidden)}.",
            $"{ExploreMethod}: {exploreReached} of {total} reached.",
            $"{TabMethod}: {tabReached} of {total} reached{HiddenCount(tabHidden)}.",
            swipeAndTab is null ? null : $"{SwipeMethod} and {TabMethod}: {swipeAndTab}",
            $"{TouchMethod}: {clicked} of {total} produced an Android click on the matched control" +
                (closedPanel == 0 ? "." : $", and {closedPanel} closed the panel {(closedPanel == 1 ? "it was" : "they were")} on."),
            $"{LookAlikeGroup}: {lookAlikes.Count} of {total} had no Android touch action and no response to a tap."
        }.OfType<string>().ToArray();
        if (input?.QuietWatch is { InheritedFrom: { } from } && counts.Length > 0)
        {
            counts = [.. counts, $"{ChangesGroup}: not watched again; what changes by itself here is reported once, on {from}."];
        }
        else if (input?.QuietWatch is { } watch && counts.Length > 0)
        {
            counts = [.. counts, $"{ChangesGroup}: the quiet watch found {Items(watch.Items.Count)} that changed by " +
                $"{(watch.Items.Count == 1 ? "itself" : "themselves")} in {AndroidWindowAppearance.Seconds(watch.Seconds)}; " +
                $"{watched.Count(item => item.ReviewFor is not null)} listed for review" +
                (input.Appeared is null && input.Interruption is null ? "." : ", and a window appeared without input.") +
                string.Concat(watched.Where(item => item.SlideShow is { Count: not null, Named: true }).Select(item =>
                    $" {item.Name} was recognised as a slide show of {item.SlideShow!.Count} slides."))];
        }
        return new(headline.TrimEnd(), counts, groups, rows);

        static string Targets(int count) => count == 1 ? "1 vision target" : $"{count} vision targets";
        static string Changes(int count) => count == 1 ? "1 change" : $"{count} changes";
        static string Items(int count) => count == 1 ? "1 item" : $"{count} items";
        static string HiddenCount(int count) => count == 0 ? "" :
            $", and {count} more reached only while Android reported {(count == 1 ? "it" : "them")} as not visible on screen";
    }

    /// <summary>
    /// Whether a tap is verified: an Android click on the matched control, or the panel under test closing, which Android
    /// reports without a click event because the tapped control is gone when it would be sent.
    /// </summary>
    private static bool Verified(AndroidTouchOutcome outcome) =>
        outcome is AndroidTouchOutcome.Click or AndroidTouchOutcome.ClosedPanel;

    public static string Word(AndroidReachOutcome outcome) => outcome switch
    {
        AndroidReachOutcome.Reached => "Reached",
        AndroidReachOutcome.ReachedHidden => "Reached only while not shown",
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
        AndroidTouchOutcome.AppMessage => "App message only",
        AndroidTouchOutcome.LeftScreen => "Opened another screen or app",
        AndroidTouchOutcome.ClosedPanel => "Closed its panel",
        AndroidTouchOutcome.OpenedPicker => "Opened a picker, cancelled",
        AndroidTouchOutcome.Unclear => "Unclear",
        AndroidTouchOutcome.NoResponse => "No response",
        AndroidTouchOutcome.Skipped => "Skipped",
        _ => "Not tested"
    };

    private static string Phrase(AndroidReachOutcome outcome, string? reason) =>
        Word(outcome).ToLowerInvariant() + (outcome != AndroidReachOutcome.Reached && reason is { Length: > 0 } ? $" ({Trim(reason)})" : "");

    private static string Phrase(AndroidTouchOutcome outcome, string? reason) =>
        Word(outcome).ToLowerInvariant() + (!Verified(outcome) && reason is { Length: > 0 } ? $" ({Trim(reason)})" : "");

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
            AndroidProposalTreeMatchKind.Ambiguous when match.Note is not null => "Ambiguous (the tree and the picture disagree)",
            AndroidProposalTreeMatchKind.Ambiguous => $"Ambiguous ({match.PlausibleCount} candidates)",
            _ => "No clear match"
        };

        static string Describe(AndroidInteractionCandidate item) =>
            $"{item.Label} ({(string.IsNullOrWhiteSpace(item.Role) ? "Android node" : item.Role)}, node {item.NodeIndex})";
    }
}
