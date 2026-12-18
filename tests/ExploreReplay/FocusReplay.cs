using System.Text;
using System.Text.Json;
using Recorder.Collectors.Android;
using Recorder.Contracts;
using Recorder.Database.RecordingFiles;

namespace Recorder.ExploreReplay;

/// <summary>
/// Measures, for each screen investigation in a recording, the swipe and Tab orders against the screen's visual order
/// (see <see cref="AndroidFocusOrder"/>), from the focus events recorded, and writes one line of JSON per pass. Recordings
/// made before the explorer kept its own channel say only when an investigation started and ended, so the passes are
/// estimated: the first accessibility focus event in the investigated window after TalkBack's log recognized a swipe to
/// the next or previous item, on the phone's clock, within 2 seconds and with no touch on the screen between, is a swipe
/// stop, going forward or back as the swipe did; the focus TalkBack held at the pass's first swipe is its start; and an
/// input focus change is a Tab stop. Once Android reports a scroll in that window,
/// later stops are not compared. Where the Explorer channel says what the explorer was doing, only stops reached while
/// testing by swipe or by Tab count. Every result is labelled an estimate. Nothing here knows any app.
/// </summary>
public static class FocusReplay
{
    private const string Events = "accessibility.android.events";
    private const string Markers = "session.annotations";
    private const string Explorer = AndroidExplorerRecords.Channel;
    private const string TalkBackLog = "screen-reader.talkback.log";
    private const string Trees = "accessibility.android.tree";
    private const int InputFocused = 8;
    private const int AccessibilityFocused = 32768;
    private const int Scrolled = 4096;

    private const int TouchStarted = 1048576;

    /// <summary>How long after a swipe TalkBack recognized, on the phone's clock, its focus event can come.</summary>
    private const long Following = 2_000_000_000;

    private sealed class Pass(string method)
    {
        public string Method { get; } = method;
        public List<AndroidFocusStop> Stops { get; } = [];
        public HashSet<string> Seen { get; } = [];
        public List<AndroidFocusStop> Before { get; } = [];
    }

    public static int Run(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Usage: ExploreReplay focus RECORDING_FILE OUTPUT_FILE");
            return 2;
        }
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        using var reader = RecordingFileReader.Open(args[0]);
        var messages = new List<RecordingFileMessage>();
        try
        {
            messages.AddRange(reader.ReadAll().Where(message => message.Channel.Topic is Events or Markers or Explorer or TalkBackLog or Trees));
        }
        catch (InvalidDataException exception)
        {
            Console.Error.WriteLine($"Stopped after {messages.Count} messages: {exception.Message}");
        }
        // TalkBack's log lines reach the recorder later than the events, so swipes are matched on the phone's clock: each
        // recognized swipe, with whether it went to the next item, and each touch on the screen.
        var gestures = new List<(long Phone, bool Next)>();
        var touches = new List<long>();
        foreach (var message in messages)
        {
            if (Payload(message) is not { } item)
            {
                continue;
            }
            if (message.Channel.Topic == TalkBackLog && item.TryGetProperty("message", out var logged) && logged.GetString() is { } line &&
                line.StartsWith("GestureController: Recognized gesture", StringComparison.Ordinal) &&
                item.TryGetProperty("phoneMicroseconds", out var micros) && micros.TryGetInt64(out var phone) &&
                (line.EndsWith("action: [NEXT]", StringComparison.Ordinal) || line.EndsWith("action: [PREVIOUS]", StringComparison.Ordinal)))
            {
                gestures.Add((phone * 1000, line.EndsWith("[NEXT]", StringComparison.Ordinal)));
            }
            else if (message.Channel.Topic == Events && item.TryGetProperty("eventType", out var kind) && kind.TryGetInt32(out var touched) &&
                touched == TouchStarted && PhoneTime(item) is { } at)
            {
                touches.Add(at);
            }
        }
        gestures.Sort();
        touches.Sort();
        var used = new HashSet<long>();
        // The swipe whose focus this is: the latest swipe before it, when no touch came between and no focus event was
        // already taken as that swipe's.
        (long Phone, bool Next)? SwipeOf(long phone)
        {
            var at = gestures.FindLastIndex(gesture => gesture.Phone <= phone);
            if (at < 0 || phone - gestures[at].Phone > Following || used.Contains(gestures[at].Phone) ||
                touches.Any(touch => touch > gestures[at].Phone && touch <= phone))
            {
                return null;
            }
            used.Add(gestures[at].Phone);
            return gestures[at];
        }
        using var output = new StreamWriter(args[1], false, new UTF8Encoding(false));
        string? investigation = null;
        int? window = null;
        var explorerSeen = messages.Any(message => message.Channel.Topic == Explorer);
        string? activity = null;
        AndroidAccessibilityNode? lastFocus = null;
        AndroidNodeBounds? windowBounds = null;
        var scrolled = false;
        Pass swipe = new("Swipe"), tab = new("Tab");
        var texts = new List<string?>();
        var passes = 0;
        void Finish()
        {
            if (investigation is null)
            {
                return;
            }
            var rightToLeft = AndroidFocusOrder.RightToLeft(texts);
            foreach (var pass in new[] { swipe, tab })
            {
                var order = pass.Before.AsEnumerable().Reverse().Concat(pass.Stops)
                    .Select((stop, index) => stop with { Number = index + 1 }).ToArray();
                if (order.Length == 0)
                {
                    continue;
                }
                var result = AndroidFocusOrder.Measure(pass.Method, order, rightToLeft);
                passes++;
                output.WriteLine(JsonSerializer.Serialize(new
                {
                    investigation, window, method = pass.Method, estimate = true, stops = order.Length, compared = result.Compared,
                    departures = result.Departures.Count, summary = result.Summary,
                    words = result.Departures.Select(departure => departure.Words),
                    order = order.Select(stop => new { stop.Number, stop.Label, stop.Frame, stop.NotCompared })
                }, options));
            }
            investigation = null;
        }
        // Adds a stop the first time a pass reaches it: after the starting focus when reached going forward, before it,
        // nearest last, when reached by a swipe to the previous item.
        void Add(Pass into, AndroidAccessibilityNode node, bool forward)
        {
            var label = Label(node);
            texts.Add(node.Text);
            texts.Add(node.ContentDescription);
            if (!into.Seen.Add($"{label}|{node.Bounds.Left},{node.Bounds.Top},{node.Bounds.Right},{node.Bounds.Bottom}"))
            {
                return;
            }
            var outside = windowBounds is { } app && 2 * Area(Overlap(node.Bounds, app)) < Area(node.Bounds);
            var stop = new AndroidFocusStop(0, label, scrolled ? null : node.Bounds, 0,
                scrolled ? "read after Android reported the screen scrolling (replay estimate)" :
                !node.VisibleToUser ? "on content Android reported as not visible on screen" :
                outside ? "lying mostly outside the app's window" : null);
            (forward ? into.Stops : into.Before).Add(stop);
        }
        foreach (var message in messages.OrderBy(message => message.LogTime))
        {
            if (Payload(message) is not { } payload)
            {
                continue;
            }
            if (message.Channel.Topic == TalkBackLog)
            {
                continue;
            }
            if (message.Channel.Topic == Trees)
            {
                // The investigated window's bounds, as the latest tree reported them.
                if (window is not null && payload.TryGetProperty("windows", out var windows) && windows.ValueKind == JsonValueKind.Array)
                {
                    foreach (var entry in windows.EnumerateArray())
                    {
                        if (entry.TryGetProperty("id", out var shown) && shown.TryGetInt32(out var shownId) && shownId == window &&
                            entry.TryGetProperty("bounds", out var box))
                        {
                            windowBounds = box.Deserialize<AndroidNodeBounds>(options);
                        }
                    }
                }
                continue;
            }
            if (message.Channel.Topic is Markers or Explorer)
            {
                if (message.Channel.Topic == Explorer && payload.TryGetProperty("activity", out var doing) &&
                    doing.ValueKind == JsonValueKind.String)
                {
                    activity = doing.GetString();
                }
                var note = payload.TryGetProperty("note", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() :
                    payload.TryGetProperty("text", out var words) && words.ValueKind == JsonValueKind.String ? words.GetString() : null;
                if (note is null || !note.StartsWith("Recorder screen investigation ", StringComparison.Ordinal))
                {
                    continue;
                }
                var rest = note["Recorder screen investigation ".Length..];
                var id = rest.Split(':')[0];
                if (rest.Contains(": started;", StringComparison.Ordinal))
                {
                    Finish();
                    investigation = id;
                    var at = rest.IndexOf("window ", StringComparison.Ordinal);
                    window = at >= 0 && int.TryParse(new string(rest[(at + 7)..].TakeWhile(char.IsDigit).ToArray()), out var number) ? number : null;
                    (swipe, tab, scrolled, texts, lastFocus, windowBounds) = (new("Swipe"), new("Tab"), false, [], null, null);
                }
                else if (rest.Contains(": ended", StringComparison.Ordinal) && id == investigation)
                {
                    Finish();
                }
                continue;
            }
            if (investigation is null || !payload.TryGetProperty("eventType", out var typeValue) || !typeValue.TryGetInt32(out var type))
            {
                continue;
            }
            var inWindow = payload.TryGetProperty("windowId", out var windowValue) && windowValue.TryGetInt32(out var eventWindow) &&
                eventWindow == window;
            if (!inWindow)
            {
                continue;
            }
            if (type == Scrolled)
            {
                scrolled = true;
                continue;
            }
            if (type is not (AccessibilityFocused or InputFocused) || !payload.TryGetProperty("source", out var source) ||
                source.ValueKind != JsonValueKind.Object || source.Deserialize<AndroidAccessibilityNode>(options) is not { } node)
            {
                continue;
            }
            var swiped = type == AccessibilityFocused && PhoneTime(payload) is { } phoneAt ? SwipeOf(phoneAt) : null;
            if (swiped is { } gesture && (!explorerSeen || activity == AndroidExplorerRecords.TestingBySwipe))
            {
                // The focus TalkBack held at the pass's first swipe is where the pass began.
                if (swipe.Stops.Count == 0 && swipe.Before.Count == 0 && lastFocus is { } begun)
                {
                    Add(swipe, begun, forward: true);
                }
                Add(swipe, node, gesture.Next);
            }
            else if (type == InputFocused && (!explorerSeen || activity == AndroidExplorerRecords.TestingByTab))
            {
                Add(tab, node, forward: true);
            }
            if (type == AccessibilityFocused)
            {
                lastFocus = node;
            }
        }
        Finish();
        Console.Error.WriteLine($"{passes} passes measured (estimate).");
        return 0;
    }

    private static long Area(AndroidNodeBounds box) => (long)Math.Max(0, box.Right - box.Left) * Math.Max(0, box.Bottom - box.Top);

    private static AndroidNodeBounds Overlap(AndroidNodeBounds a, AndroidNodeBounds b) =>
        new(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top), Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));

    private static long? PhoneTime(JsonElement payload) =>
        payload.TryGetProperty("receivedPhoneNanoseconds", out var phone) && phone.TryGetInt64(out var nanoseconds) ? nanoseconds : null;

    private static string Label(AndroidAccessibilityNode node) =>
        new[] { node.ContentDescription, node.Text, node.ClassName?.Split('.')[^1] }.FirstOrDefault(text => !string.IsNullOrWhiteSpace(text)) ?? "";

    private static JsonElement? Payload(RecordingFileMessage message)
    {
        try
        {
            using var document = JsonDocument.Parse(message.Data);
            return document.RootElement.TryGetProperty("event", out var envelope) && envelope.TryGetProperty("payload", out var payload)
                ? payload.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
