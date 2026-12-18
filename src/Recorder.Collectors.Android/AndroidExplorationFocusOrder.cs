using System.Globalization;
using System.Text;
using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>
/// The model's judgement on focus order departures (plan: explorer on the timeline and focus order, feature 2). When a
/// screen's swipe or Tab order departs from its visual order, the model is asked once for the screen, covering both
/// passes, whether each departure harms meaning. The rule is strict: every departure stays a failure of WCAG 2.4.3,
/// whatever the model says, and its judgement is added as inference from the model.
/// </summary>
public sealed partial class AndroidInteractionExploration
{
    private Func<AndroidFocusQuestion, CancellationToken, Task<AndroidFocusReply>>? _judgeFocusWith;

    /// <summary>
    /// How the recorder asks the model whether a screen's focus order departures harm meaning. Without it, each departure
    /// is reported with the measurement only.
    /// </summary>
    public void JudgeFocusWith(Func<AndroidFocusQuestion, CancellationToken, Task<AndroidFocusReply>>? ask) => _judgeFocusWith = ask;

    /// <summary>
    /// Asks the model about each of <paramref name="report"/>'s focus orders with departures that it has not been asked
    /// about, both passes in one question, and records its judgement, or why there is none, on each. The reply is a marker.
    /// </summary>
    internal async Task JudgeFocusAsync(AndroidScreenNode screen, AndroidInvestigationReport? report, Func<string, bool> marker,
        IProgress<string>? progress, string tag, CancellationToken token)
    {
        if (_judgeFocusWith is not { } ask || report is null)
        {
            return;
        }
        while (true)
        {
            // One order per pass in a question; a pass measured again on a later visit is asked about in the next.
            var batch = report.FocusOrders.Where(order => order.Departures.Count > 0 && order.Judging is null)
                .GroupBy(order => order.Method).Select(group => group.First()).ToArray();
            if (batch.Length == 0)
            {
                return;
            }
            if (FocusQuestion(screen, batch) is not { } question)
            {
                foreach (var order in batch)
                {
                    order.Judging = new("no picture of the screen was kept as testing began, so the model was not asked", null, []);
                }
                continue;
            }
            progress?.Report($"Asking the model whether the focus order on {screen.Name} harms meaning.");
            var reply = await ask(question, token).ConfigureAwait(false);
            foreach (var order in batch)
            {
                order.Judging = reply.Answer is { } answer
                    ? new(null, reply.Model, [.. answer.Verdicts.Where(verdict => verdict.Pass == order.Method)])
                    : new(reply.Problem ?? "no usable answer", reply.Model, []);
            }
            var said = reply.Answer is { } judged
                ? string.Join("; ", judged.Verdicts.Select(verdict => $"{verdict.Pass} stop {verdict.Stop.ToString(CultureInfo.InvariantCulture)}: " +
                    $"{AndroidFocusAnswer.Words(verdict.Judgement)} ({verdict.Confidence} confidence), {verdict.Evidence}"))
                : "no usable answer, " + reply.Problem;
            marker($"Recorder app exploration {tag}: asked the model whether the focus order departures on {screen.Name} harm meaning: " +
                $"{said} (inference from the model). Every departure stays a failure of WCAG 2.4.3. Reply: {reply.ToJson()}");
        }
    }

    /// <summary>
    /// The question for <paramref name="orders"/>, one per pass: a picture of the screen as testing began for each, its
    /// stops numbered in focus order, with each order and its departures in words. Null when no picture was kept.
    /// </summary>
    internal AndroidFocusQuestion? FocusQuestion(AndroidScreenNode screen, IReadOnlyList<AndroidFocusOrderResult> orders)
    {
        var place = _places?.PlaceOf(screen);
        return FocusQuestion(place is null ? screen.Name : $"{screen.Name} ({place.Named})", place?.Understanding?.DescriptionJson(), orders);
    }

    /// <summary>
    /// The question for <paramref name="orders"/> on <paramref name="place"/>, in words, with the place's description as
    /// the model gave it, or null with none. Null when no picture was kept.
    /// </summary>
    internal static AndroidFocusQuestion? FocusQuestion(string place, string? description, IReadOnlyList<AndroidFocusOrderResult> orders)
    {
        if (orders.Select(order => order.Picture).FirstOrDefault(picture => picture is not null) is not { } seen)
        {
            return null;
        }
        var pictures = new List<(string, AndroidLivePreviewFrame)>();
        var words = new StringBuilder();
        foreach (var order in orders)
        {
            var departing = order.Departures.Select(departure => departure.Stop.Number).ToHashSet();
            var picture = order.Picture ?? seen;
            var boxes = order.Order.Where(stop => stop.Shown is not null && stop.NotCompared is null)
                .Select(stop => (stop.Shown!, stop.Number, departing.Contains(stop.Number))).ToArray();
            pictures.Add((order.Method, AndroidPictureNumbers.Numbered(picture.Picture, boxes, picture.Rows.Top, picture.Rows.Width)));
            words.Append(FocusPassWords(order, pictures.Count - 1, departing));
        }
        return new(pictures, seen.Tree, seen.Rows, place, description, words.ToString(),
            [.. orders.SelectMany(order => order.Departures.Select(departure => (order.Method, departure.Stop.Number)))]);
    }

    /// <summary>One pass's order and departures, in words, for the focus order question.</summary>
    internal static string FocusPassWords(AndroidFocusOrderResult order, int picture, IReadOnlySet<int> departing)
    {
        static string Box(AndroidNodeBounds box) => string.Create(CultureInfo.InvariantCulture,
            $"[{box.Left},{box.Top},{box.Right},{box.Bottom}]");
        var how = order.Method == "Tab"
            ? "Tab: the keyboard's Tab key, moving the input focus from control to control"
            : "Swipe: TalkBack's swipe right and left, moving the screen reader's focus from item to item; stops reached by " +
              "swiping left from the first focus come first";
        var text = new StringBuilder();
        text.Append($"Pass \"{order.Method}\". {how}. Picture {picture.ToString(CultureInfo.InvariantCulture)} shows its stops numbered in focus ")
            .Append($"order. {order.Order.Count.ToString(CultureInfo.InvariantCulture)} stops in focus order (observation from Android's focus events):\n");
        foreach (var stop in order.Order)
        {
            text.Append($"{stop.Number.ToString(CultureInfo.InvariantCulture)}. \"{stop.Label}\"");
            text.Append(stop.Shown is { } shown ? $" at {Box(shown)}" : stop.Frame is { } frame ?
                $", not on the picture: read after the list had scrolled, at {Box(frame)} along the joined list" : ", not on the picture");
            if (stop.NotCompared is { } why)
            {
                text.Append($"; not compared: {why}");
            }
            if (departing.Contains(stop.Number))
            {
                text.Append("; out of the visual order");
            }
            text.Append('\n');
        }
        text.Append($"Departures from the visual order ({order.Direction}), the fewest stops that would have to move for the orders to match:\n");
        foreach (var departure in order.Departures)
        {
            text.Append(departure.Words).Append('\n');
        }
        return text.Append('\n').ToString();
    }
}
