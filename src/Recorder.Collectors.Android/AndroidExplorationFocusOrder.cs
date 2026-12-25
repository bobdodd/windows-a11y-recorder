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
    /// Asks the model about each of <paramref name="report"/>'s focus orders with something to ask about (departures,
    /// stops that may be hidden, texts the swipes never reached) that it has not been asked about, both passes in one
    /// question, and records its judgement, or why there is none, on each. The reply is a marker.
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
            var batch = report.FocusOrders.Where(order => order.Askable && order.Judging is null)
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
            progress?.Report($"Asking the model about the focus on {screen.Name}.");
            var reply = await AskInFormAsync(ask, question, $"about the focus on {screen.Name}", marker, tag, token).ConfigureAwait(false);
            if (reply.Answer is null && token.IsCancellationRequested)
            {
                // A question the tester's stop cut off is left unasked, so the run that carries on asks it.
                throw new OperationCanceledException(token);
            }
            foreach (var order in batch)
            {
                order.Judging = reply.Answer is { } answer
                    ? new(null, reply.Model, [.. answer.Verdicts.Where(verdict => verdict.Pass == order.Method)])
                    {
                        Hidden = [.. answer.Hidden.Where(verdict => verdict.Pass == order.Method)],
                        Unreached = order.Reach is null ? [] : answer.Unreached
                    }
                    : new(reply.Problem ?? "no usable answer", reply.Model, []);
            }
            marker($"Recorder app exploration {tag}: asked the model about the focus on {screen.Name}: {Said(reply)} (inference from the " +
                $"model). Every departure stays a failure of {AndroidFocusCriteria.FocusOrder}. Reply: {reply.ToJson()}");
        }
    }

    /// <summary>The model's answer in words, for the recording's marker.</summary>
    private static string Said(AndroidFocusReply reply)
    {
        if (reply.Answer is not { } judged)
        {
            return "no usable answer, " + reply.Problem;
        }
        var parts = judged.Verdicts.Select(verdict => $"{verdict.Pass} stop {verdict.Stop.ToString(CultureInfo.InvariantCulture)}: " +
                $"{AndroidFocusAnswer.Words(verdict.Judgement)} ({verdict.Confidence} confidence), {verdict.Evidence}")
            .Concat(judged.Hidden.Select(verdict => $"{verdict.Pass} stop {verdict.Stop.ToString(CultureInfo.InvariantCulture)}: " +
                $"{verdict.Visibility.Replace('_', ' ')}, overlay {verdict.Overlay.Replace('_', ' ')} ({verdict.Confidence} confidence), {verdict.Evidence}"))
            .Concat(judged.Unreached.Select(verdict => $"unreached text {verdict.Item.ToString(CultureInfo.InvariantCulture)}: " +
                $"overlay {verdict.Overlay.Replace('_', ' ')}, information {verdict.Information.Replace('_', ' ')} ({verdict.Confidence} confidence), {verdict.Evidence}"))
            .ToArray();
        return parts.Length == 0 ? "nothing to judge" : string.Join("; ", parts);
    }

    /// <summary>
    /// The question for <paramref name="orders"/>, one per pass: a picture of the screen as testing began for each, its
    /// stops numbered in focus order, a picture with the texts the swipes never reached numbered, and each pass in words.
    /// Null when no picture was kept.
    /// </summary>
    internal AndroidFocusQuestion? FocusQuestion(AndroidScreenNode screen, IReadOnlyList<AndroidFocusOrderResult> orders)
    {
        var place = _places?.PlaceOf(screen);
        var name = place is null ? screen.Name : $"{screen.Name} ({place.Named})";
        return FocusQuestion(name + OverlayWords(screen), place?.Understanding?.DescriptionJson(), orders);
    }

    /// <summary>What the explorer took the place to be when it is an overlay, in words for the question, or nothing.</summary>
    internal static string OverlayWords(AndroidScreenNode screen)
    {
        static string Box(AndroidNodeBounds box) => string.Create(CultureInfo.InvariantCulture,
            $"[{box.Left},{box.Top},{box.Right},{box.Bottom}]");
        if (screen.Relation != AndroidScreenRelation.Overlay || screen.Parent is not { } under)
        {
            return "";
        }
        if (screen.Panel is { } panel && !screen.OwnWindow)
        {
            return $"; the explorer took it to be an overlay drawn inside the window over {under.Name}, its panel at {Box(panel)} " +
                "(inference from the trees and pictures)" + (screen.Darkened is { } darkened ?
                    $", with the screen outside the panel darkened by {darkened.ToString(CultureInfo.InvariantCulture)} percent (measurement from the pictures)" : "");
        }
        return $"; the explorer took it to be an overlay in a window of its own over {under.Name} (inference from the trees)";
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
            var hidden = order.Hidden.Select(stop => stop.Number).ToHashSet();
            var picture = order.Picture ?? seen;
            var boxes = order.Order.Where(stop => stop.Shown is not null && (stop.NotCompared is null || hidden.Contains(stop.Number)))
                .Select(stop => (stop.Shown!, stop.Number, departing.Contains(stop.Number) ? AndroidNumberMark.Departure :
                    hidden.Contains(stop.Number) ? AndroidNumberMark.Hidden : AndroidNumberMark.Stop)).ToArray();
            pictures.Add((order.Method, AndroidPictureNumbers.Numbered(picture.Picture, boxes, picture.Rows.Top, picture.Rows.Width)));
            words.Append(FocusPassWords(order, pictures.Count - 1, departing));
        }
        var unreached = orders.FirstOrDefault(order => order.Reach?.Unreached.Count > 0);
        if (unreached is not null)
        {
            var picture = unreached.Picture ?? seen;
            pictures.Add(("Unreached", AndroidPictureNumbers.Numbered(picture.Picture,
                [.. unreached.Reach!.Unreached.Select(text => (text.Box, text.Item, AndroidNumberMark.Unreached))], picture.Rows.Top, picture.Rows.Width)));
            words.Append(UnreachedWords(unreached.Reach, pictures.Count - 1));
        }
        return new(pictures, seen.Tree, seen.Rows, place, description, words.ToString(),
            [.. orders.SelectMany(order => order.Departures.Select(departure => (order.Method, departure.Stop.Number)))])
        {
            AskedHidden = [.. orders.SelectMany(order => order.Hidden.Select(stop => (order.Method, stop.Number)))],
            AskedUnreached = unreached is null ? [] : [.. unreached.Reach!.Unreached.Select(text => text.Item)],
            PassNames = [.. orders.Select(order => order.Method)]
        };
    }

    private static string Brackets(AndroidNodeBounds box) => string.Create(CultureInfo.InvariantCulture,
        $"[{box.Left},{box.Top},{box.Right},{box.Bottom}]");

    /// <summary>One pass's order, how it ended, its departures and the stops asked about as hidden, in words.</summary>
    internal static string FocusPassWords(AndroidFocusOrderResult order, int picture, IReadOnlySet<int> departing)
    {
        var how = order.Method == "Tab"
            ? "Tab: the keyboard's Tab key, moving the input focus from control to control"
            : "Swipe: TalkBack's swipe right and left, moving the screen reader's focus from item to item; stops reached by " +
              "swiping left from the first focus come first";
        var hidden = order.Hidden.Select(stop => stop.Number).ToHashSet();
        var text = new StringBuilder();
        text.Append($"Pass \"{order.Method}\". {how}. Picture {picture.ToString(CultureInfo.InvariantCulture)} shows its stops numbered in focus ")
            .Append($"order. {order.Order.Count.ToString(CultureInfo.InvariantCulture)} stops in focus order (observation from Android's focus events):\n");
        foreach (var stop in order.Order)
        {
            text.Append($"{stop.Number.ToString(CultureInfo.InvariantCulture)}. \"{stop.Label}\"");
            text.Append(stop.Shown is { } shown ? $" at {Brackets(shown)}" : stop.Frame is { } frame ?
                $", not on the picture: read after the list had scrolled, at {Brackets(frame)} along the joined list" : ", not on the picture");
            if (stop.NotCompared is { } why)
            {
                text.Append($"; not compared: {why}");
            }
            if (departing.Contains(stop.Number))
            {
                text.Append("; out of the visual order");
            }
            if (hidden.Contains(stop.Number))
            {
                text.Append("; asked about as possibly hidden");
            }
            text.Append('\n');
        }
        if (order.Order.FirstOrDefault(stop => stop.Number == order.Began) is { } began)
        {
            text.Append(order.Method == "Swipe"
                ? $"The swipes began on stop {began.Number.ToString(CultureInfo.InvariantCulture)}, \"{began.Label}\", the screen reader's focus as testing began. "
                : $"The keys began with stop {began.Number.ToString(CultureInfo.InvariantCulture)}, \"{began.Label}\", the first the Tab key reached. ");
        }
        text.Append(order.Ended is { } ended
            ? $"The pass did not run to its end: {ended}. Do not infer from this pass that content it did not reach cannot be reached.\n"
            : order.Method == "Swipe"
                ? "The pass ran to its end: in each direction the swipes reached a stop past which a swipe moved the focus nowhere, or went round.\n"
                : "The pass ran to its end: the keys went round to a stop already reached.\n");
        if (order.Departures.Count > 0)
        {
            text.Append($"Departures from the visual order ({order.Direction}), the fewest stops that would have to move for the orders to match:\n");
            foreach (var departure in order.Departures)
            {
                text.Append(departure.Words).Append('\n');
            }
        }
        if (order.Hidden.Count > 0)
        {
            text.Append("Stops that may be hidden or outside an open overlay, from the tree as focus reached them:\n");
            foreach (var stop in order.Hidden)
            {
                text.Append(HiddenWords(order.Method, stop)).Append('\n');
            }
        }
        return text.Append('\n').ToString();
    }

    /// <summary>Why a stop is asked about as possibly hidden, in words with its evidence.</summary>
    internal static string HiddenWords(string method, AndroidFocusStop stop)
    {
        var parts = new List<string>();
        if (stop.Cover is { } cover)
        {
            parts.Add($"content drawn after it covers {cover.Percent.ToString(CultureInfo.InvariantCulture)} percent of its box, most of it " +
                $"{cover.Label} at {Brackets(cover.Box)} (measurement from the tree's drawing order and bounds)");
        }
        if (stop.Outside)
        {
            parts.Add("it lies outside the open panel the place was investigated as (measurement from the tree)");
        }
        return $"{method} stop {stop.Number.ToString(CultureInfo.InvariantCulture)}, \"{stop.Label}\": {string.Join("; ", parts)}.";
    }

    /// <summary>The texts a complete swipe pass never reached, in words.</summary>
    internal static string UnreachedWords(AndroidFocusReachResult reach, int picture)
    {
        var text = new StringBuilder();
        text.Append($"Texts the swipes never reached. Picture {picture.ToString(CultureInfo.InvariantCulture)} shows them numbered, white on dark ")
            .Append($"green. The swipe pass ran to its end, and {reach.How}. Of {reach.Checked.ToString(CultureInfo.InvariantCulture)} visible ")
            .Append("texts on the screen as testing began, these were not reached:\n");
        foreach (var item in reach.Unreached)
        {
            text.Append($"{item.Item.ToString(CultureInfo.InvariantCulture)}. \"{item.Words}\" at {Brackets(item.Box)}")
                .Append(item.NotImportant ? "; Android reports it as not important for accessibility" : "").Append('\n');
        }
        return text.Append('\n').ToString();
    }
}
