using System.Text;
using System.Text.Json;
using Recorder.Analysis;
using Recorder.Analysis.Summary;
using Recorder.Collectors.Android;
using Recorder.Contracts;
using Recorder.Database.RecordingFiles;

namespace Recorder.ExploreReplay;

/// <summary>
/// Runs the placement host (<see cref="AndroidPlacementHost"/>), the explorer's own code, in shadow over a recording: at
/// each decision the explorer recorded about where the phone was (see <see cref="ExploreDecisions"/>), it places the tree
/// in front with its own set of places, learns from it, and
/// writes one line of JSON with the verdict, the place, the ranked scores, the margin, the state facts and the reason,
/// then one line per place. Nothing acts on it. A tree's settling is read from the trees after it, as a live wait would
/// see them.
/// Without pictures, where the tree channel cannot decide, the place it learns from is the tree channel's own choice,
/// marked as undecided. With --shots (the recording's screenshots as PNG, by file name) and --model (stored answers, see
/// <see cref="StoredAnswers"/>), the model is asked at every decision in the app, matching by the places' descriptions,
/// and its answer decides as <see cref="AndroidPlacementResolver.Decide"/> says; each new place is understood and named
/// as step 2 does. --description gives the project description where the recording has none. Nothing here knows any app.
/// </summary>
public static class ShadowReplay
{
    private const string Trees = "accessibility.android.tree";
    private const string Markers = "session.annotations";
    // Recordings made since the Explorer lane keep the explorer's notes on its own channel; older ones keep them as markers.
    private const string Explorer = AndroidExplorerRecords.Channel;
    private const string Shots = AndroidScreenshotRecords.Channel;
    private const string DescriptionMarker = "Recorder project description for app exploration: ";

    public static int Run(string[] args)
    {
        var positional = new List<string>();
        string? shotsFolder = null, modelFolder = null, descriptionFile = null;
        // The placement question in the order for prompt caching; without it, the order before, which the stored answers
        // of past recordings were asked in. Temporary, until the corpus is asked again in the new order.
        var cached = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--shots" when i + 1 < args.Length: shotsFolder = args[++i]; break;
                case "--model" when i + 1 < args.Length: modelFolder = args[++i]; break;
                case "--description" when i + 1 < args.Length: descriptionFile = args[++i]; break;
                case "--cached-order": cached = true; break;
                default: positional.Add(args[i]); break;
            }
        }
        if (positional.Count != 2 || (shotsFolder is null) != (modelFolder is null))
        {
            Console.Error.WriteLine("Usage: ExploreReplay shadow RECORDING_FILE OUTPUT_FILE [--shots PNG_FOLDER --model ANSWER_FOLDER [--description JSON_FILE] [--cached-order]]");
            return 2;
        }
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var settings = new AndroidPlacementSettings();
        using var reader = RecordingFileReader.Open(positional[0]);
        var messages = new List<RecordingFileMessage>();
        try
        {
            messages.AddRange(reader.ReadAll().Where(message => message.Channel.Topic is Trees or Markers or Explorer or Shots));
        }
        catch (InvalidDataException exception)
        {
            Console.Error.WriteLine($"Stopped after {messages.Count} messages: {exception.Message}");
        }
        var shots = new List<(long Time, string Path)>();
        foreach (var message in messages.Where(message => message.Channel.Topic == Shots))
        {
            if (Payload(message) is { } payload && payload.TryGetProperty("path", out var path) && path.GetString() is { } file)
            {
                shots.Add((message.LogTime, file));
            }
        }
        shots.Sort((a, b) => a.Time.CompareTo(b.Time));
        var live = new AndroidLiveTree();
        var readings = new List<AndroidSettle.Reading>();
        var seen = new List<(long Time, string? Key)>();
        var decisions = new List<Point>();
        AndroidLiveTreeSnapshot? snapshot = null;
        long? treeIndex = null;
        string? currentPackage = null;
        string? appPackage = null;
        ProjectDescription? description = null;
        var id = 0;
        foreach (var message in messages.Where(message => message.Channel.Topic != Shots).OrderBy(message => message.LogTime))
        {
            if (message.Channel.Topic == Trees)
            {
                if (Payload(message)?.Deserialize<AndroidAccessibilityTree>(options) is not { } read)
                {
                    continue;
                }
                live.Publish(read);
                var tree = live.Current;
                var front = AndroidTalkBackScope.ActiveApp(tree);
                var package = front?.Items?.Nodes.FirstOrDefault()?.PackageName;
                var nodes = front?.Items?.Nodes ?? [];
                var keyboard = tree.Windows.Any(entry => entry.Window.Type == AndroidKeyboard.WindowType);
                var partial = front is null || package is null || front.Items is null || front.Items.Truncated || front.Items.MissingChildren > 0;
                // Times in ticks, as the settle rule takes them; log times are in nanoseconds.
                readings.Add(new(message.LogTime / 100, AndroidSettle.ContentOf(nodes), keyboard, partial));
                treeIndex = read.Index;
                currentPackage = front is null ? null : package;
                snapshot = tree;
                seen.Add((message.LogTime, front is null || package is null ? $"window {front?.Window.Id}" :
                    AndroidScreenSignature.Of(front, package, tree.Windows).Key));
                continue;
            }
            if (Payload(message) is not { } note || ExploreDecisions.NoteOf(note) is not { } text)
            {
                continue;
            }
            if (description is null && text.StartsWith(DescriptionMarker, StringComparison.Ordinal))
            {
                description = Description(text[DescriptionMarker.Length..]);
            }
            if (ExploreDecisions.Read(text) is not { } decision)
            {
                continue;
            }
            id++;
            appPackage ??= currentPackage;
            decisions.Add(new(id, message.LogTime, decision, readings.Count - 1, treeIndex, snapshot, seen.Count - 1));
        }
        if (description is null && descriptionFile is not null)
        {
            description = Description(File.ReadAllText(descriptionFile));
        }
        var model = modelFolder is null ? null : new StoredAnswers(modelFolder);
        var frames = new Dictionary<string, AndroidLivePreviewFrame?>();
        AndroidLivePreviewFrame? Frame(string? recorded)
        {
            if (shotsFolder is null || recorded is null)
            {
                return null;
            }
            var file = Path.Combine(shotsFolder, Path.GetFileNameWithoutExtension(recorded) + ".png");
            if (!frames.TryGetValue(file, out var frame))
            {
                frame = File.Exists(file) ? Decode(File.ReadAllBytes(file)) : null;
                frames[file] = frame;
            }
            return frame;
        }

        var senses = new Senses(model, description, readings, shots, Frame, settings, cached);
        var host = new AndroidPlacementHost(appPackage ?? "", settings, senses);
        var resolver = host.Resolver;
        using var output = new StreamWriter(positional[1], false, new UTF8Encoding(false));
        var counts = new Dictionary<AndroidPlacementVerdict, int>();
        foreach (var d in decisions)
        {
            if (d.Snapshot is null || d.Reading < 0)
            {
                output.WriteLine(JsonSerializer.Serialize(new { line = "shadow", id = d.Id, type = d.Decision.Type, claim = d.Decision.Claim, verdict = "no tree" }, options));
                continue;
            }
            // The screenshot nearest the moment the decision's tree was read, among those taken before the next tree
            // read, as the live explorer takes its picture at the decision; a marker can be written after the explorer
            // has moved on, and a picture after the next read can show what the explorer did next.
            var treeTime = d.Seen >= 0 ? seen[d.Seen].Time : (long?)null;
            var nextRead = d.Seen >= 0 && d.Seen + 1 < seen.Count ? seen[d.Seen + 1].Time : long.MaxValue;
            var shotFile = treeTime is { } readAt ? DecisionsReplay.NearestShot(shots, readAt, nextRead) : null;
            var observation = AndroidPlacementObservation.Of(d.TreeIndex, d.Snapshot, Frame(shotFile), d.Time / 100);
            senses.Now = d;
            // The recording holds no tree read again after a wait the explorer did not make, so a decision unclear stays
            // open, and the place learnt from is the tree channel's own choice, with no reference; a place still loading or
            // moving into place is learnt from the reading recorded, with its loading state kept.
            var outcome = host.PlaceAsync(observation, arrive: true, $"decision {d.Id} ({d.Decision.Type})", CancellationToken.None).GetAwaiter().GetResult();
            var (placement, decided, place, reply) = (outcome.Tree, outcome.Decision, outcome.Place!, outcome.Reply);
            var tree = observation.Evidence;
            var verdict = decided.Verdict;
            counts[verdict] = counts.GetValueOrDefault(verdict) + 1;
            output.WriteLine(JsonSerializer.Serialize(new
            {
                line = "shadow",
                id = d.Id,
                tree = tree.Tree,
                type = d.Decision.Type,
                claim = d.Decision.Claim,
                verdict = verdict.ToString(),
                by = decided.By,
                agreement = decided.Agreement,
                place = place.Label,
                name = place.Name,
                kind = place.Kind.ToString(),
                over = place.Over,
                shot = shotFile is null ? null : Path.GetFileNameWithoutExtension(shotFile),
                shotGapMilliseconds = shotFile is null || treeTime is null ? (long?)null : (shots.First(shot => shot.Path == shotFile).Time - treeTime.Value) / 1_000_000,
                model = reply?.Answer is { } said ? new
                {
                    said.Answer, said.Place, said.Over, said.NewKind, overlays = said.Overlays, states = said.States.Select(state => $"{state.Fact}: {state.Value}"),
                    said.Confidence, said.RunnerUp
                } : null,
                problem = reply?.Problem,
                question = reply?.Question,
                treeVerdict = placement.Verdict.ToString(),
                treePlace = placement.Place?.Label,
                top = Math.Round(placement.Top, 3),
                margin = Math.Round(placement.Margin, 3),
                ranked = placement.Ranked.Take(3).Select(entry => new { place = entry.Place.Label, score = Math.Round(entry.Score, 3), states = entry.States }),
                facts = tree.FactLine,
                settled = outcome.Settled,
                pictureStill = outcome.Still,
                kept = outcome.Kept,
                reason = decided.Reason,
                marker = outcome.Line
            }, options));
            output.Flush();
        }
        foreach (var place in resolver.Places)
        {
            output.WriteLine(JsonSerializer.Serialize(new
            {
                line = "place", place = place.Label, name = place.Name, kind = place.Kind.ToString(), over = place.Over, why = place.KindReason,
                understood = place.Understanding is not null,
                references = place.References.Select(reference => new
                {
                    tree = reference.Evidence.Tree, reference.Reason, reference.Settled, facts = reference.Evidence.FactLine, picture = reference.Picture is not null
                })
            }, options));
        }
        Console.WriteLine($"DECISIONS={decisions.Count} PLACES={resolver.Places.Count} " +
            string.Join(" ", counts.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}")) +
            (model is null ? "" : $" ASKED={host.Asked} SAME={host.Reused} UNDERSTOOD={senses.Understood} REUSED={model.Reused} WAITED={model.Waited}"));
        return 0;
    }

    private sealed record Point(int Id, long Time, ExploreDecision Decision, int Reading, long? TreeIndex, AndroidLiveTreeSnapshot? Snapshot, int Seen);

    /// <summary>
    /// What the host needs, read from the recording and stored answers: the model's answer by the question's hash, whether
    /// the decision's tree settled from the trees after it, whether the screenshots after it stayed still, no tree read
    /// again, and step 2's understanding of each new place.
    /// </summary>
    private sealed class Senses(StoredAnswers? model, ProjectDescription? description, IReadOnlyList<AndroidSettle.Reading> readings,
        IReadOnlyList<(long Time, string Path)> shots, Func<string?, AndroidLivePreviewFrame?> frame, AndroidPlacementSettings settings, bool cached) : IAndroidPlacementSenses
    {
        public Point? Now { get; set; }
        public int Understood { get; private set; }

        public Task<AndroidPlacementModelReply?> AskAsync(AndroidPlacementQuestion question, AndroidPlacementObservation seen, CancellationToken token)
        {
            if (model is null)
            {
                return Task.FromResult<AndroidPlacementModelReply?>(null);
            }
            var request = AndroidPlacementVision.Request(description, Png(question.Picture), question.Tree, AndroidScreenBrief.FlagKey, question.Windows,
                question.Titles,
                [.. question.Candidates.Select(candidate => new AndroidPlacementVision.Place(candidate.Number, candidate.Held, candidate.Name,
                    candidate.Understanding?.DescriptionJson(), candidate.Picture is null ? null : Png(candidate.Picture), candidate.PictureFacts))],
                AndroidPlacementModelAnswer.Answers, AndroidPlacementModelAnswer.NewKinds, AndroidPlacementModelAnswer.Confidences,
                AndroidPlacementModelAnswer.Waits, Limits, question.Correction?.Content, question.Correction?.Problem, cached);
            var (hash, content) = model.Get(request, $"where is the phone, decision {Now!.Id}" + (question.Correction is null ? "" : ", asked again"));
            var (answer, problem) = AndroidPlacementModelAnswer.Parse(content, question.Numbers, layers: cached);
            return Task.FromResult<AndroidPlacementModelReply?>(new(problem, "stored")
                { Answer = answer, Content = content, Question = hash, Malformed = answer is null });
        }

        public Task<(bool Settled, bool? Still)> SettleAsync(AndroidPlacementObservation seen, CancellationToken token) =>
            Task.FromResult((AndroidSettle.Settled(readings, Now!.Reading, settings.SettleWait),
                seen.Picture is null ? (bool?)null : PictureStill(shots, Now.Time, seen.Windows, frame, settings)));

        public Task<AndroidPlacementObservation?> AgainAsync(AndroidPlacementObservation seen, CancellationToken token) =>
            Task.FromResult<AndroidPlacementObservation?>(null);

        public Task UnderstandAsync(AndroidPlace place, AndroidPlacementObservation seen, IReadOnlyList<AndroidPlace> places, CancellationToken token)
        {
            if (model is not null && seen.Whole is { } whole && seen.Front is { } shown)
            {
                Understand(model, description, places, place, shown, whole, cached);
                Understood++;
            }
            return Task.CompletedTask;
        }
    }

    private static readonly AndroidPlacementVision.Limits Limits = new(AndroidPlacementModelAnswer.OverlayLimit,
        AndroidPlacementModelAnswer.OverlayWordsLimit, AndroidPlacementModelAnswer.StateLimit, AndroidPlacementModelAnswer.FactLimit,
        AndroidPlacementModelAnswer.ValueLimit, AndroidPlacementModelAnswer.DiffersLimit, AndroidPlacementModelAnswer.EvidenceLimit,
        AndroidPlacementModelAnswer.IndicatorLimit);

    private static readonly AndroidScreenUnderstandingVision.Limits UnderstandingLimits = new(AndroidScreenUnderstanding.NameLimit,
        AndroidScreenUnderstanding.OverLimit, AndroidScreenUnderstanding.PurposeLimit, AndroidScreenUnderstanding.PartLimit,
        AndroidScreenUnderstanding.PartWordsLimit, AndroidScreenUnderstanding.RoleLimit, AndroidScreenUnderstanding.StateLimit,
        AndroidScreenUnderstanding.FactLimit, AndroidScreenUnderstanding.ValueLimit, AndroidScreenUnderstanding.SeenLimit,
        AndroidScreenUnderstanding.OpensLimit, AndroidScreenUnderstanding.OpensWordsLimit, AndroidScreenUnderstanding.UnexposedLimit,
        AndroidScreenUnderstanding.UnexposedWordsLimit);

    /// <summary>
    /// Step 2's question for a new place, asked as the live explorer asks it with the whole screenshot, except that how
    /// it was reached is not in the replay and a name another place has is not asked again.
    /// </summary>
    private static void Understand(StoredAnswers model, ProjectDescription? description, IReadOnlyList<AndroidPlace> places, AndroidPlace place,
        AndroidLiveWindowSnapshot shown, AndroidLivePreviewFrame whole, bool cached)
    {
        var names = places.Where(other => other != place && other.Name is not null).Select(other => other.Name!).ToArray();
        var request = AndroidScreenUnderstandingVision.Request(description, place.Label, AndroidScreenBrief.Tree(shown), AndroidScreenBrief.FlagKey,
            AndroidScreenBrief.Titles(shown), "How it was reached was not recorded.", names, [Png(whole)], AndroidScreenUnderstanding.Kinds,
            UnderstandingLimits, cached: cached);
        var (_, content) = model.Get(request, $"understand and name {place.Label}");
        var (understanding, _) = AndroidScreenUnderstanding.Parse(content, 1);
        if (understanding is not null)
        {
            place.Understanding = understanding;
            place.Name = understanding.Name;
        }
    }

    /// <summary>
    /// Whether the app part of the screenshots stayed the same for the settle wait after the decision. Recordings keep
    /// screenshots, not the phone's frame stream, so this is weaker than the live check.
    /// </summary>
    private static bool PictureStill(IReadOnlyList<(long Time, string Path)> shots, long time, IReadOnlyList<AndroidLiveWindowSnapshot> windows,
        Func<string?, AndroidLivePreviewFrame?> frame, AndroidPlacementSettings settings)
    {
        var bars = windows.Select(entry => entry.Window).ToArray();
        var wait = settings.SettleWait.Ticks * 100;
        var near = shots.Where(shot => shot.Time <= time + wait).TakeLast(8)
            .Select(shot => (Time: shot.Time / 100, Picture: frame(shot.Path)))
            .Where(entry => entry.Picture is not null)
            .Select(entry => (entry.Time, AndroidPictureArea.AppPart(entry.Picture!, bars))).ToArray();
        return AndroidPictureArea.Still(near, time / 100, settings.SettleWait, settings.PictureShare, settings.PictureTolerance);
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

    private static JsonElement? Payload(RecordingFileMessage message)
    {
        using var document = JsonDocument.Parse(message.Data);
        return document.RootElement.TryGetProperty("event", out var e) && e.TryGetProperty("payload", out var payload) ?
            payload.Clone() : null;
    }
}
