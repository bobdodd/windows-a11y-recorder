using System.Globalization;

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
        return (order.Method == "Tab" ? "Keyboard Tab" : "TalkBack swipe") + (order.Later ? ", later visit" : "");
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

    private static string Count(int count, string one, string many) =>
        count.ToString(CultureInfo.InvariantCulture) + " " + (count == 1 ? one : many);
}
