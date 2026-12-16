using System.Text;
using System.Text.Json;
using Recorder.Collectors.Android;
using Recorder.Contracts;
using Recorder.Database.RecordingFiles;

namespace Recorder.ExploreReplay;

/// <summary>
/// Runs the placement resolver in shadow over a recording: at each decision the explorer recorded about where the phone
/// was (see <see cref="ExploreDecisions"/>), it places the tree in front with its own set of places, learns from it, and
/// writes one line of JSON with the verdict, the place, the ranked scores, the margin, the state facts and the reason,
/// then one line per place. Nothing acts on it. A tree's settling is read from the trees after it, as a live wait would
/// see them. Where the tree channel cannot decide, the place it learns from is the tree channel's own choice, marked as
/// undecided, as the picture and model channel is not in the replay. Nothing here knows any app.
/// </summary>
public static class ShadowReplay
{
    private const string Trees = "accessibility.android.tree";
    private const string Markers = "session.annotations";

    public static int Run(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Usage: ExploreReplay shadow RECORDING_FILE OUTPUT_FILE");
            return 2;
        }
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var settings = new AndroidPlacementSettings();
        using var reader = RecordingFileReader.Open(args[0]);
        var messages = new List<RecordingFileMessage>();
        try
        {
            messages.AddRange(reader.ReadAll().Where(message => message.Channel.Topic is Trees or Markers));
        }
        catch (InvalidDataException exception)
        {
            Console.Error.WriteLine($"Stopped after {messages.Count} messages: {exception.Message}");
        }
        var live = new AndroidLiveTree();
        var readings = new List<AndroidSettle.Reading>();
        var decisions = new List<(int Id, long Time, ExploreDecision Decision, int Reading, AndroidPlaceEvidence? Evidence)>();
        AndroidPlaceEvidence? current = null;
        string? appPackage = null;
        var id = 0;
        foreach (var message in messages.OrderBy(message => message.LogTime))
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
                current = front is null || package is null ? AndroidPlaceEvidence.Outside(read.Index, package, front?.Window.Id) :
                    AndroidPlaceEvidence.Of(read.Index, front, package, tree.Windows, settled: false);
                continue;
            }
            if (Payload(message) is not { } note || ExploreDecisions.NoteOf(note) is not { } text ||
                ExploreDecisions.Read(text) is not { } decision)
            {
                continue;
            }
            id++;
            appPackage ??= current?.Package;
            decisions.Add((id, message.LogTime, decision, readings.Count - 1, current));
        }
        var resolver = new AndroidPlacementResolver(appPackage ?? "", settings);
        using var output = new StreamWriter(args[1], false, new UTF8Encoding(false));
        var counts = new Dictionary<AndroidPlacementVerdict, int>();
        foreach (var (decisionId, time, decision, reading, evidence) in decisions)
        {
            if (evidence is null || reading < 0)
            {
                output.WriteLine(JsonSerializer.Serialize(new { line = "shadow", id = decisionId, type = decision.Type, claim = decision.Claim, verdict = "no tree" }, options));
                continue;
            }
            var tree = evidence with { Settled = AndroidSettle.Settled(readings, reading, settings.SettleWait) };
            var placement = resolver.Place(tree);
            var decided = placement.Verdict is AndroidPlacementVerdict.Known or AndroidPlacementVerdict.New or AndroidPlacementVerdict.OtherApp;
            var chosen = decided ? placement.Place : resolver.TreeOnlyChoice(placement);
            var place = resolver.Learn(tree, chosen, decided, time / 100, $"decision {decisionId} ({decision.Type})");
            counts[placement.Verdict] = counts.GetValueOrDefault(placement.Verdict) + 1;
            output.WriteLine(JsonSerializer.Serialize(new
            {
                line = "shadow",
                id = decisionId,
                tree = tree.Tree,
                type = decision.Type,
                claim = decision.Claim,
                verdict = placement.Verdict.ToString(),
                place = place.Label,
                kind = place.Kind.ToString(),
                over = place.Over,
                top = Math.Round(placement.Top, 3),
                margin = Math.Round(placement.Margin, 3),
                ranked = placement.Ranked.Take(3).Select(entry => new { place = entry.Place.Label, score = Math.Round(entry.Score, 3), states = entry.States }),
                facts = tree.FactLine,
                settled = tree.Settled,
                reason = placement.Reason
            }, options));
        }
        foreach (var place in resolver.Places)
        {
            output.WriteLine(JsonSerializer.Serialize(new
            {
                line = "place", place = place.Label, kind = place.Kind.ToString(), over = place.Over, why = place.KindReason,
                references = place.References.Select(reference => new { tree = reference.Evidence.Tree, reference.Reason, reference.Settled, facts = reference.Evidence.FactLine })
            }, options));
        }
        Console.WriteLine($"DECISIONS={decisions.Count} PLACES={resolver.Places.Count} " +
            string.Join(" ", counts.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}={pair.Value}")));
        return 0;
    }

    private static JsonElement? Payload(RecordingFileMessage message)
    {
        using var document = JsonDocument.Parse(message.Data);
        return document.RootElement.TryGetProperty("event", out var e) && e.TryGetProperty("payload", out var payload) ?
            payload.Clone() : null;
    }
}
