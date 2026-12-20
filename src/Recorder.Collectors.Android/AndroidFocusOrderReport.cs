using System.Globalization;
using System.Text;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The report's words for focus order (plan: explorer on the timeline and focus order, feature 2): each departure as an
/// atomic failure of WCAG 2.4.3 with its evidence, the model's judgement added to it as inference, the stops not compared
/// and why, and the run's count.
/// </summary>
public static class AndroidFocusOrderReport
{
    /// <summary>The heading for a pass's focus order.</summary>
    public static string Heading(AndroidFocusOrderResult order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return (order.Method == "Tab" ? "Keyboard Tab" : "TalkBack swipe") + (!order.Later ? "" : order.LaterIn is null ? ", later visit" : $", later visit in recording {order.LaterIn}");
    }

    /// <summary>The order focus took, one stop a line, each with where it lies or why it was not compared.</summary>
    public static IReadOnlyList<string> Stops(AndroidFocusOrderResult order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var departing = order.Departures.Select(departure => departure.Stop.Number).ToHashSet();
        return [.. order.Order.Select(stop => $"{stop.Number.ToString(CultureInfo.InvariantCulture)}. \"{stop.Label}\"" +
            (stop.NotCompared is { } why ? $": not compared, {why}" : departing.Contains(stop.Number) ? ": out of the visual order" : ""))];
    }

    /// <summary>
    /// One departure as a finding: the measurement, then the model's judgement, which never removes or downgrades it.
    /// </summary>
    public static string Finding(AndroidFocusOrderResult order, AndroidFocusDeparture departure)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(departure);
        var measured = $"Failure of WCAG 2.4.3 Focus Order: {departure.Words}";
        if (order.Judging is not { } judging)
        {
            return measured + " The model was not asked whether it harms meaning.";
        }
        if (order.VerdictOf(departure) is not { } verdict)
        {
            return measured + $" The model gave no usable answer on whether it harms meaning ({judging.Problem ?? "no judgement for this stop"}); " +
                "the failure stands on the measurement.";
        }
        var judged = $"({verdict.Confidence} confidence): {verdict.Evidence.TrimEnd('.')} (inferred by the model).";
        return verdict.Judgement switch
        {
            "harms_meaning" => measured + $" The model judged that it harms meaning {judged}",
            "meaning_kept" => measured + $" The model judged that meaning is kept for someone who sees the whole screen {judged} It stays a " +
                "failure: it still moves the focus away from where someone using magnification expects it.",
            _ => measured + $" The model could not decide whether it harms meaning {judged}"
        };
    }

    /// <summary>
    /// The run's count of focus order failures, and how many the model judged to harm meaning, or null when no pass's
    /// order was measured.
    /// </summary>
    public static string? RunSummary(IEnumerable<IReadOnlyList<AndroidFocusOrderResult>> screens)
    {
        ArgumentNullException.ThrowIfNull(screens);
        var measured = screens.Where(orders => orders.Count > 0).ToArray();
        if (measured.Length == 0)
        {
            return null;
        }
        var departures = measured.SelectMany(orders => orders.SelectMany(order => order.Departures.Select(departure => (order, departure)))).ToArray();
        var places = measured.Count(orders => orders.Any(order => order.Departures.Count > 0));
        if (departures.Length == 0)
        {
            return $"Focus order: no failures of WCAG 2.4.3 Focus Order; the swipe and Tab orders matched the visual order on every one of " +
                $"the {Count(measured.Length, "screen", "screens")} whose order was measured (measurement from the trees).";
        }
        var verdicts = departures.Select(pair => pair.order.VerdictOf(pair.departure)).ToArray();
        var harms = verdicts.Count(verdict => verdict?.Judgement == "harms_meaning");
        var kept = verdicts.Count(verdict => verdict?.Judgement == "meaning_kept");
        var unclear = verdicts.Count(verdict => verdict?.Judgement == "unclear");
        var none = verdicts.Count(verdict => verdict is null);
        return $"Focus order: {Count(departures.Length, "failure", "failures")} of WCAG 2.4.3 Focus Order on {Count(places, "screen", "screens")} of " +
            $"the {measured.Length.ToString(CultureInfo.InvariantCulture)} whose order was measured (measurement from the trees). The model judged " +
            $"{harms.ToString(CultureInfo.InvariantCulture)} to harm meaning, {kept.ToString(CultureInfo.InvariantCulture)} to keep meaning for " +
            $"someone who sees the whole screen, and {unclear.ToString(CultureInfo.InvariantCulture)} unclear (inferred by the model)" +
            (none > 0 ? $"; {Count(none, "failure has", "failures have")} no judgement from the model" : "") +
            ". Every one stays a failure.";
    }

    /// <summary>
    /// The findings for the stops asked about as possibly hidden (check A), each atomic: a stop outside an open overlay
    /// the model judged modal is a failure of 2.4.3 (<see cref="AndroidFocusFinding.Outside"/>); a Tab stop the model
    /// judged entirely hidden is a failure of 2.4.11, a swipe stop entirely hidden is listed without a success criterion,
    /// since 2.4.11 is about keyboard focus, and a stop partly hidden is listed for review (<see cref="AndroidFocusFinding.Hidden"/>).
    /// A stop with no judgement is listed for review with its measurement.
    /// </summary>
    public static IReadOnlyList<AndroidFocusFinding> HiddenFindings(AndroidFocusOrderResult order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var findings = new List<AndroidFocusFinding>();
        var focus = order.Method == "Tab" ? "Tab focus" : "TalkBack focus";
        foreach (var stop in order.Hidden)
        {
            var name = $"{focus} reached stop {stop.Number.ToString(CultureInfo.InvariantCulture)}, \"{stop.Label}\"";
            var measured = Measured(stop);
            if (order.Judging is not { } judging || order.HiddenVerdictOf(stop) is not { } verdict)
            {
                var why = order.Judging is { } asked
                    ? $"The model gave no usable answer on whether it is hidden ({asked.Problem ?? "no judgement for this stop"})"
                    : "The model was not asked whether it is hidden";
                findings.Add(new(stop.Outside && stop.Cover is null ? AndroidFocusFinding.Outside : AndroidFocusFinding.Hidden,
                    $"For review: {name}, where {measured}. {why}, so it is not reported as a failure."));
                continue;
            }
            var judged = $"({verdict.Confidence} confidence): {verdict.Evidence.TrimEnd('.')} (inferred by the model)";
            var by = string.IsNullOrWhiteSpace(verdict.HiddenBy) ? "" : $" by {verdict.HiddenBy.Trim().TrimEnd('.')}";
            switch (verdict.Overlay)
            {
                case "modal":
                    findings.Add(new(AndroidFocusFinding.Outside, $"Failure of {AndroidFocusCriteria.FocusOrder}: {name}, outside the open " +
                        $"overlay, where {measured}. The model judged the overlay modal, so focus should stay inside it until it closes {judged}."));
                    break;
                case "not_modal":
                    findings.Add(new(AndroidFocusFinding.Outside, $"Not a failure: {name}, where {measured}. The model judged the open " +
                        $"overlay not modal, so focus may leave it {judged}."));
                    break;
                case "unclear":
                    findings.Add(new(AndroidFocusFinding.Outside, $"For review: {name}, where {measured}. The model could not decide " +
                        $"whether the open overlay is modal {judged}."));
                    break;
            }
            switch (verdict.Visibility)
            {
                case "entirely_hidden" when order.Method == "Tab":
                    findings.Add(new(AndroidFocusFinding.Hidden, $"Failure of {AndroidFocusCriteria.FocusNotObscured}: {name}, which the " +
                        $"model judged entirely hidden{by} {judged}. The tree shows {measured}."));
                    break;
                case "entirely_hidden":
                    findings.Add(new(AndroidFocusFinding.Hidden, $"Listed without a success criterion: {name}, which the model judged " +
                        $"entirely hidden{by} {judged}. The tree shows {measured}. {AndroidFocusCriteria.FocusNotObscured} is about " +
                        "keyboard focus, so it is not applied to the screen reader's focus."));
                    break;
                case "partly_hidden":
                    findings.Add(new(AndroidFocusFinding.Hidden, $"For review, not a failure: {name}, which the model judged partly " +
                        $"hidden{by} {judged}. The tree shows {measured}."));
                    break;
                default:
                    if (stop.Cover is not null)
                    {
                        findings.Add(new(AndroidFocusFinding.Hidden, $"Not a failure: {name}, which the model judged visible although " +
                            $"the tree shows {measured} {judged}."));
                    }
                    break;
            }
        }
        return findings;
    }

    /// <summary>
    /// The findings for check B on a swipe pass: why it was not checked, or each text the complete pass never reached as
    /// an atomic finding. A text the model judged to lie behind an open modal overlay is not a failure, since the swipes
    /// should not reach it while the overlay is open (<see cref="AndroidUnreachedFinding.BehindOverlay"/>); a text with no
    /// judgement from the model is listed for review, since the tree cannot tell text a modal overlay rightly hides from
    /// text the app leaves out (<see cref="AndroidUnreachedFinding.ForReview"/>); any other is a
    /// failure, of 1.3.2 when the tree holds it (<see cref="AndroidUnreachedFinding.Skipped"/>) and of 1.3.1 when Android
    /// hides it from accessibility services (<see cref="AndroidUnreachedFinding.HiddenFromServices"/>), with the model's
    /// judgement on whether it carries information found nowhere else, which never removes it. Empty for Tab and when
    /// every text was reached.
    /// </summary>
    public static IReadOnlyList<AndroidUnreachedFinding> UnreachedFindings(AndroidFocusOrderResult order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.Reach is not { } reach)
        {
            return [];
        }
        if (reach.NotChecked is { } why)
        {
            return [new(AndroidUnreachedFinding.NotChecked, $"Not checked: {why}.")];
        }
        var findings = new List<AndroidUnreachedFinding>();
        foreach (var text in reach.Unreached)
        {
            var where = $"\"{text.Words}\" at {Brackets(text.Box)}";
            var seen = $"(measurement from the tree; observation from the swipes; {reach.How})";
            var verdict = order.TextVerdictOf(text);
            if (verdict is null)
            {
                // The tree cannot tell text an open modal overlay rightly hides from text the app leaves out, so without the
                // model's judgement the text is listed for review.
                var unjudged = order.Judging is { } judging
                    ? $"The model gave no usable answer on whether it lies behind an open modal overlay ({judging.Problem ?? "no judgement for this text"})"
                    : "The model was not asked whether it lies behind an open modal overlay";
                findings.Add(new(AndroidUnreachedFinding.ForReview, $"For review: {where} is shown on the screen" +
                    (text.NotImportant ? ", Android reports it as not important for accessibility," : "") +
                    $" and the swipe pass, which ran to its end, never reached it {seen}. {unjudged}, and the tree alone cannot tell, so it " +
                    "is not reported as a failure."));
                continue;
            }
            if (verdict is { Overlay: "modal" })
            {
                findings.Add(new(AndroidUnreachedFinding.BehindOverlay, $"Not a failure: {where} is shown on the screen and the swipe pass, " +
                    $"which ran to its end, never reached it {seen}, but the model judged that it lies behind an open overlay that is modal, " +
                    $"so the swipes should not reach it while the overlay is open ({verdict.Confidence} confidence): " +
                    $"{verdict.Evidence.TrimEnd('.')} (inferred by the model)."));
                continue;
            }
            var measured = text.NotImportant
                ? $"Failure of {AndroidFocusCriteria.InfoAndRelationships}: {where} is shown on the screen, but Android reports it as not " +
                  $"important for accessibility, which hides it from accessibility services, and the swipe pass, which ran to its end, never reached it {seen}."
                : $"Failure of {AndroidFocusCriteria.MeaningfulSequence}: {where} is shown on the screen and in the accessibility tree, " +
                  $"but the swipe pass, which ran to its end, never reached it {seen}.";
            findings.Add(new(text.NotImportant ? AndroidUnreachedFinding.HiddenFromServices : AndroidUnreachedFinding.Skipped,
                measured + " " + TextJudged(order, text)));
        }
        return findings;
    }

    /// <summary>For a swipe pass, check B in one line: not checked and why, or how many texts were checked and missed.</summary>
    public static string? ReachLine(AndroidFocusOrderResult order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return order.Reach switch
        {
            null => null,
            { NotChecked: { } why } => $"Content the swipes never reached: not checked, {why}.",
            { Unreached.Count: 0 } reach => $"Content the swipes never reached: none; the swipe pass ran to its end and reached all " +
                $"{Count(reach.Checked, "visible text", "visible texts")} on the screen as testing began ({reach.How}).",
            var reach => $"Content the swipes never reached: {Count(reach.Unreached.Count, "text", "texts")} of " +
                $"{reach.Checked.ToString(CultureInfo.InvariantCulture)} visible on the screen as testing began ({reach.How})."
        };
    }

    /// <summary>
    /// The run's counts for focus behind open overlays, on hidden content, and for content the swipes never reached, or
    /// null when no pass was measured.
    /// </summary>
    public static string? ReachSummary(IEnumerable<IReadOnlyList<AndroidFocusOrderResult>> screens)
    {
        ArgumentNullException.ThrowIfNull(screens);
        var orders = screens.SelectMany(list => list).ToArray();
        if (orders.Length == 0)
        {
            return null;
        }
        var hidden = orders.SelectMany(order => order.Hidden.Select(stop => (order, verdict: order.HiddenVerdictOf(stop)))).ToArray();
        var outside = hidden.Count(pair => pair.verdict?.Overlay == "modal");
        var obscured = hidden.Count(pair => pair.verdict?.Visibility == "entirely_hidden" && pair.order.Method == "Tab");
        var swipeHidden = hidden.Count(pair => pair.verdict?.Visibility == "entirely_hidden" && pair.order.Method != "Tab");
        var partly = hidden.Count(pair => pair.verdict?.Visibility == "partly_hidden");
        var unjudged = hidden.Count(pair => pair.verdict is null);
        var swipes = orders.Where(order => order.Reach is not null).ToArray();
        var checkedPasses = swipes.Count(order => order.Reach!.NotChecked is null);
        var found = swipes.SelectMany(UnreachedFindings).ToArray();
        var skipped = found.Count(finding => finding.Kind == AndroidUnreachedFinding.Skipped);
        var hiddenFromServices = found.Count(finding => finding.Kind == AndroidUnreachedFinding.HiddenFromServices);
        var behind = found.Count(finding => finding.Kind == AndroidUnreachedFinding.BehindOverlay);
        var review = found.Count(finding => finding.Kind == AndroidUnreachedFinding.ForReview);
        var text = new StringBuilder();
        if (hidden.Length == 0)
        {
            text.Append("Focus behind open overlays and on hidden content: no stop was under content drawn after it or outside an open " +
                "panel (measurement from the trees). ");
        }
        else
        {
        text.Append($"Focus behind open overlays and on hidden content: {Count(hidden.Length, "stop was", "stops were")} under content " +
            $"drawn after {(hidden.Length == 1 ? "it" : "them")} or outside an open panel (measurement from the trees). Of these, the model judged ");
        text.Append($"{Count(outside, "stop", "stops")} outside an overlay it judged modal, each a failure of {AndroidFocusCriteria.FocusOrder}; ");
        text.Append($"{Count(obscured, "Tab stop", "Tab stops")} entirely hidden, each a failure of {AndroidFocusCriteria.FocusNotObscured}; ");
        text.Append($"{Count(swipeHidden, "swipe stop", "swipe stops")} entirely hidden, listed without a success criterion; and ");
        text.Append($"{Count(partly, "stop", "stops")} partly hidden, listed for review (inferred by the model)");
        text.Append(unjudged > 0 ? $"; {Count(unjudged, "stop has", "stops have")} no judgement from the model and " +
            $"{(unjudged == 1 ? "is" : "are")} listed for review. " : ". ");
        }
        if (swipes.Length > 0)
        {
            text.Append($"Content the swipes never reached: {Count(checkedPasses, "swipe pass", "swipe passes")} of {swipes.Length.ToString(CultureInfo.InvariantCulture)} " +
                (checkedPasses == 1 ? "ran to its end and was checked" : "ran to their end and were checked") + $", finding {Count(skipped, "failure", "failures")} of {AndroidFocusCriteria.MeaningfulSequence} and " +
                $"{Count(hiddenFromServices, "failure", "failures")} of {AndroidFocusCriteria.InfoAndRelationships} (measurement from the trees and " +
                "observation from the swipes)" + (behind > 0 ? $", and {Count(behind, "text", "texts")} the model judged to lie behind an open " +
                "modal overlay, not failures" : "") + (review > 0 ? $", and {Count(review, "text", "texts")} with no judgement from the model on " +
                "whether an open modal overlay hides it, listed for review" : "") + "; the others are not checked, since a pass that did not run to its end says nothing " +
                "about what it could not reach.");
        }
        return text.ToString().TrimEnd();
    }

    private static string TextJudged(AndroidFocusOrderResult order, AndroidUnreachedText text)
    {
        var verdict = order.TextVerdictOf(text)!;
        var judged = $"({verdict.Confidence} confidence): {verdict.Evidence.TrimEnd('.')} (inferred by the model).";
        return verdict.Information switch
        {
            "unique" => $"The model judged that it carries information found nowhere else on the screen {judged}",
            "available_elsewhere" => $"The model judged that its information is available elsewhere on the screen {judged} It stays a " +
                "failure: someone using a screen reader still does not meet it where it is shown.",
            _ => $"The model could not decide whether it carries information found nowhere else on the screen {judged}"
        };
    }

    private static string Measured(AndroidFocusStop stop)
    {
        var parts = new List<string>();
        if (stop.Cover is { } cover)
        {
            parts.Add($"content drawn after it covers {cover.Percent.ToString(CultureInfo.InvariantCulture)} percent of its box, most of " +
                $"it {cover.Label} at {Brackets(cover.Box)} (measurement from the tree's drawing order and bounds)");
        }
        if (stop.Outside)
        {
            parts.Add("it lies outside the open panel the screen was investigated as (measurement from the tree)");
        }
        return string.Join(", and ", parts);
    }

    private static string Brackets(AndroidNodeBounds box) => string.Create(CultureInfo.InvariantCulture,
        $"[{box.Left},{box.Top},{box.Right},{box.Bottom}]");

    private static string Count(int count, string one, string many) =>
        count.ToString(CultureInfo.InvariantCulture) + " " + (count == 1 ? one : many);
}

/// <summary>A finding for a stop asked about as possibly hidden, with the list it belongs in.</summary>
public sealed record AndroidFocusFinding(string List, string Text)
{
    /// <summary>The list of stops outside an open overlay.</summary>
    public const string Outside = "outside";

    /// <summary>The list of stops on hidden content.</summary>
    public const string Hidden = "hidden";
}

/// <summary>A finding of check B, with its kind.</summary>
public sealed record AndroidUnreachedFinding(string Kind, string Text)
{
    /// <summary>The pass was not checked.</summary>
    public const string NotChecked = "not_checked";

    /// <summary>Text in the tree the complete pass never reached: a failure of 1.3.2.</summary>
    public const string Skipped = "skipped";

    /// <summary>Visible text Android hides from accessibility services: a failure of 1.3.1.</summary>
    public const string HiddenFromServices = "hidden_from_services";

    /// <summary>Text with no judgement from the model on whether it lies behind an open modal overlay: listed for review.</summary>
    public const string ForReview = "for_review";

    /// <summary>Text the model judged to lie behind an open modal overlay: not a failure.</summary>
    public const string BehindOverlay = "behind_overlay";
}
