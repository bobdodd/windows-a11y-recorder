using System.Text;
using System.Text.Json;
using Recorder.Analysis;
using Recorder.Analysis.Summary;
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
/// testing by swipe or by Tab count. Every result is labelled an estimate. With --shots and --model (see
/// <see cref="StoredAnswers"/>), each investigation's departures are put to the model as the explorer asks, with the
/// screenshot taken last before the investigation began and the tree then, and each finding is written with its
/// judgement; the replay has no place description. Nothing here knows any app.
/// </summary>
public static class FocusReplay
{
    private const string Events = "accessibility.android.events";
    private const string Markers = "session.annotations";
    private const string Explorer = AndroidExplorerRecords.Channel;
    private const string TalkBackLog = "screen-reader.talkback.log";
    private const string Trees = "accessibility.android.tree";
    private const string Shots = AndroidScreenshotRecords.Channel;
    private const string DescriptionMarker = "Recorder project description for app exploration: ";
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

        /// <summary>The nodes the pass's stops read, by bounds and words, for check B.</summary>
        public HashSet<string> Reads { get; } = [];

        /// <summary>The phone time of the pass's first stop, in nanoseconds, from which TalkBack's speech counts.</summary>
        public long? From { get; set; }
    }

    public static int Run(string[] args)
    {
        var positional = new List<string>();
        string? shotsFolder = null, modelFolder = null, descriptionFile = null;
        var assumeComplete = false;
        var cached = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--shots" when i + 1 < args.Length: shotsFolder = args[++i]; break;
                case "--model" when i + 1 < args.Length: modelFolder = args[++i]; break;
                case "--description" when i + 1 < args.Length: descriptionFile = args[++i]; break;
                case "--assume-complete": assumeComplete = true; break;
                case "--cached-order": cached = true; break;
                default: positional.Add(args[i]); break;
            }
        }
        if (positional.Count != 2 || (shotsFolder is null) != (modelFolder is null))
        {
            Console.Error.WriteLine("Usage: ExploreReplay focus RECORDING_FILE OUTPUT_FILE [--shots PNG_FOLDER --model ANSWER_FOLDER [--description JSON_FILE] [--cached-order]] [--assume-complete]");
            return 2;
        }
        args = [.. positional];
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        using var reader = RecordingFileReader.Open(args[0]);
        var messages = new List<RecordingFileMessage>();
        try
        {
            messages.AddRange(reader.ReadAll().Where(message => message.Channel.Topic is Events or Markers or Explorer or TalkBackLog or Trees or Shots));
        }
        catch (InvalidDataException exception)
        {
            Console.Error.WriteLine($"Stopped after {messages.Count} messages: {exception.Message}");
        }
        // TalkBack's log lines reach the recorder later than the events, so swipes are matched on the phone's clock: each
        // recognized swipe, with whether it went to the next item, and each touch on the screen.
        var gestures = new List<(long Phone, bool Next)>();
        var spoken = new List<(long Phone, string Text)>();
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
            else if (message.Channel.Topic == TalkBackLog && item.TryGetProperty("message", out var said) && said.GetString() is { } speech &&
                item.TryGetProperty("phoneMicroseconds", out var saidAt) && saidAt.TryGetInt64(out var saidPhone) &&
                SpokenText(speech) is { } words)
            {
                spoken.Add((saidPhone * 1000, words));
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
        // With stored answers, the model is asked about each investigation's departures as the explorer asks it, with the
        // screenshot taken last before the investigation began and the tree then; the replay has no place description.
        var shots = new List<(long Time, string Path)>();
        foreach (var message in messages.Where(message => message.Channel.Topic == Shots))
        {
            if (Payload(message) is { } shot && shot.TryGetProperty("path", out var path) && path.GetString() is { } file)
            {
                shots.Add((message.LogTime, file));
            }
        }
        shots.Sort((a, b) => a.Time.CompareTo(b.Time));
        var model = modelFolder is null ? null : new StoredAnswers(modelFolder);
        ProjectDescription? description = descriptionFile is null ? null : Description(File.ReadAllText(descriptionFile));
        var live = new AndroidLiveTree();
        AndroidLiveTreeSnapshot? startTree = null;
        long startTime = 0;
        var asked = 0;
        var judged = new Dictionary<string, int>();
        long endPhone = 0;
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
        // The screen as the investigation began: the screenshot taken last before it, cut to the app's rows of the tree then.
        AndroidFocusPicture? Picture()
        {
            if (shotsFolder is null || startTree is null || AndroidTalkBackScope.ActiveApp(startTree) is not { } front ||
                shots.LastOrDefault(shot => shot.Time <= startTime).Path is not { } recorded)
            {
                return null;
            }
            var file = Path.Combine(shotsFolder, Path.GetFileNameWithoutExtension(recorded) + ".png");
            if (!File.Exists(file) || Decode(File.ReadAllBytes(file)) is not { } frame)
            {
                return null;
            }
            var bars = startTree.Windows.Select(entry => entry.Window).ToArray();
            return new(AndroidPictureArea.AppPart(frame, bars), AndroidPictureArea.AppRows(bars) ?? (0, frame.Height, frame.Width, frame.Height),
                AndroidScreenBrief.Tree(front));
        }
        // Check B as a replay estimate: whether the swipe pass ran to its end is not recorded, so it is not checked unless
        // --assume-complete says to treat it as complete; the texts are those on the window's tree as the investigation began.
        AndroidFocusReachResult? Reach(Pass pass)
        {
            if (startTree?.Windows.FirstOrDefault(entry => entry.Window.Id == window) is not { Items: { } items } start)
            {
                return new("the tree as testing began was not recorded (replay estimate)", 0, [], "");
            }
            var heard = pass.From is { } from ? spoken.Where(said => said.Phone >= from && said.Phone <= endPhone).Select(said => said.Text).ToArray() : [];
            var nodes = items.Nodes;
            return AndroidFocusReach.Check(assumeComplete ? null : "replay estimate: whether the swipe pass ran to its end is not recorded",
                nodes, start.Window.Bounds, null, _ => false, node => pass.Reads.Contains(Key(node)), heard, speechCut: false);
        }
        void Finish()
        {
            if (investigation is null)
            {
                return;
            }
            var rightToLeft = AndroidFocusOrder.RightToLeft(texts);
            var results = new List<AndroidFocusOrderResult>();
            foreach (var pass in new[] { swipe, tab })
            {
                var order = pass.Before.AsEnumerable().Reverse().Concat(pass.Stops)
                    .Select((stop, index) => stop with { Number = index + 1 }).ToArray();
                if (order.Length > 0)
                {
                    var result = AndroidFocusOrder.Measure(pass.Method, order, rightToLeft) with { Began = pass.Before.Count + 1 };
                    if (pass.Method == "Swipe")
                    {
                        result = result with { Reach = Reach(pass) };
                    }
                    results.Add(result);
                }
            }
            if (model is not null && results.Any(result => result.Askable) && Picture() is { } picture)
            {
                results = [.. results.Select(result => result.Askable ? result with { Picture = picture } : result)];
                var question = AndroidInteractionExploration.FocusQuestion($"window {window} (investigation {investigation})", null,
                    [.. results.Where(result => result.Askable)])!;
                var request = AndroidFocusVision.Request(description, [.. question.Pictures.Select(shown => Png(shown.Picture))], question.Tree,
                    AndroidScreenBrief.FlagKey, question.Rows.Top, question.Rows.Bottom, question.Rows.Width, question.Place, question.Description,
                    question.Passes, question.PassNames, AndroidFocusAnswer.Judgements, AndroidFocusAnswer.Visibilities, AndroidFocusAnswer.Overlays,
                    AndroidFocusAnswer.Informations, AndroidFocusAnswer.Confidences, AndroidFocusAnswer.EvidenceLimit, AndroidFocusAnswer.HiddenByLimit,
                    cached);
                var (_, content) = model.Get(request, $"focus on window {window}");
                asked++;
                var (answer, problem) = AndroidFocusAnswer.Parse(content, question.Asked, question.AskedHidden, question.AskedUnreached);
                foreach (var result in results.Where(result => result.Askable))
                {
                    result.Judging = new(problem, "stored", answer is null ? [] : [.. answer.Verdicts.Where(verdict => verdict.Pass == result.Method)])
                    {
                        Hidden = answer is null ? [] : [.. answer.Hidden.Where(verdict => verdict.Pass == result.Method)],
                        Unreached = answer is null || result.Reach is null ? [] : answer.Unreached
                    };
                    foreach (var departure in result.Departures)
                    {
                        var key = result.VerdictOf(departure)?.Judgement ?? "no usable answer";
                        judged[key] = judged.GetValueOrDefault(key) + 1;
                    }
                    foreach (var stop in result.Hidden)
                    {
                        var key = result.HiddenVerdictOf(stop) is { } verdict ? $"{verdict.Visibility}/{verdict.Overlay}" : "hidden: no usable answer";
                        judged[key] = judged.GetValueOrDefault(key) + 1;
                    }
                    foreach (var text in result.Reach?.Unreached ?? [])
                    {
                        var key = "text " + (result.TextVerdictOf(text) is { } said ? $"{said.Overlay}/{said.Information}" : "no usable answer");
                        judged[key] = judged.GetValueOrDefault(key) + 1;
                    }
                }
            }
            foreach (var result in results)
            {
                var order = result.Order;
                passes++;
                output.WriteLine(JsonSerializer.Serialize(new
                {
                    investigation, window, method = result.Method, estimate = true, stops = order.Count, compared = result.Compared,
                    departures = result.Departures.Count, summary = result.Summary,
                    words = result.Departures.Select(departure => departure.Words),
                    findings = result.Judging is null ? null : result.Departures.Select(departure => AndroidFocusOrderReport.Finding(result, departure)),
                    hidden = AndroidFocusOrderReport.HiddenFindings(result).Select(finding => new { finding.List, finding.Text }),
                    reach = AndroidFocusOrderReport.ReachLine(result),
                    unreached = AndroidFocusOrderReport.UnreachedFindings(result).Select(finding => new { finding.Kind, finding.Text }),
                    order = order.Select(stop => new { stop.Number, stop.Label, stop.Frame, stop.NotCompared, stop.Cover })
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
            // The stop in the latest tree of its window, for what is drawn over it and what it reads.
            var tree = live.Current.Windows.FirstOrDefault(entry => entry.Window.Id == window)?.Items?.Nodes ?? [];
            var found = tree.FirstOrDefault(item => item.Bounds == node.Bounds && item.ClassName == node.ClassName &&
                item.Text == node.Text && item.ContentDescription == node.ContentDescription);
            if (found is not null)
            {
                foreach (var read in AndroidFocusReach.Reads(found, tree))
                {
                    into.Reads.Add(Key(read));
                }
            }
            var stop = new AndroidFocusStop(0, label, scrolled ? null : node.Bounds, 0,
                scrolled ? "read after Android reported the screen scrolling (replay estimate)" :
                !node.VisibleToUser ? "on content Android reported as not visible on screen" :
                outside ? "lying mostly outside the app's window" : null, Shown: scrolled ? null : node.Bounds,
                Cover: found is null || scrolled ? null : AndroidFocusReach.Cover(found, tree));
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
            if (message.Channel.Topic == Shots)
            {
                continue;
            }
            if (message.Channel.Topic == Trees)
            {
                if (payload.Deserialize<AndroidAccessibilityTree>(options) is { } read)
                {
                    live.Publish(read);
                }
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
                if (description is null && note is not null && note.StartsWith(DescriptionMarker, StringComparison.Ordinal))
                {
                    description = Description(note[DescriptionMarker.Length..]);
                }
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
                    (swipe, tab, scrolled, texts, lastFocus, windowBounds, endPhone) = (new("Swipe"), new("Tab"), false, [], null, null, 0);
                    (startTree, startTime) = (live.Current, message.LogTime);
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
            if (PhoneTime(payload) is { } latest)
            {
                endPhone = Math.Max(endPhone, latest);
            }
            var swiped = type == AccessibilityFocused && PhoneTime(payload) is { } phoneAt ? SwipeOf(phoneAt) : null;
            if (swiped is { } gesture && (!explorerSeen || activity == AndroidExplorerRecords.TestingBySwipe))
            {
                // The focus TalkBack held at the pass's first swipe is where the pass began.
                if (swipe.Stops.Count == 0 && swipe.Before.Count == 0 && lastFocus is { } begun)
                {
                    Add(swipe, begun, forward: true);
                }
                swipe.From ??= gesture.Phone;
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
        if (model is not null)
        {
            Console.Error.WriteLine($"{asked} focus order questions; judgements: " +
                string.Join(", ", judged.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key} {pair.Value}")) +
                $"; {model.Reused} answers reused, {model.Waited} waited for.");
        }
        return 0;
    }

    private static string Key(AndroidAccessibilityNode node) =>
        $"{node.Bounds.Left},{node.Bounds.Top},{node.Bounds.Right},{node.Bounds.Bottom}|{node.ClassName}|{node.Text}|{node.ContentDescription}";

    /// <summary>The text of a TalkBack log line that speaks a fragment, or null for any other line.</summary>
    private static string? SpokenText(string line)
    {
        const string start = "Speaking fragment text=\"";
        var at = line.IndexOf(start, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }
        var end = line.IndexOf("\", utteranceId=", at + start.Length, StringComparison.Ordinal);
        return end < 0 ? null : line[(at + start.Length)..end];
    }

    private static ProjectDescription? Description(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }
            string? Part(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            return new(Part("purpose"), Part("example_content"), Part("instructions"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static AndroidLivePreviewFrame? Decode(byte[] png)
    {
        if (PngKey.Decode(png) is not { } pixels)
        {
            return null;
        }
        var step = pixels.Wide ? 2 : 1;
        var rgb = new byte[pixels.Width * pixels.Height * 3];
        for (var y = 0; y < pixels.Height; y++)
        {
            var row = pixels.Rows[y];
            for (var x = 0; x < pixels.Width; x++)
            {
                for (var c = 0; c < 3; c++)
                {
                    rgb[(y * pixels.Width + x) * 3 + c] = row[(x * 4 + c) * step];
                }
            }
        }
        return new(0, pixels.Width, pixels.Height, rgb);
    }

    private static byte[] Png(AndroidLivePreviewFrame frame) => PngWriter.Encode(frame.Width, frame.Height, frame.Rgb.Span);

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
