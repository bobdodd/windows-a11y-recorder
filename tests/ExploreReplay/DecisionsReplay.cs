using System.Text;
using System.Text.Json;
using Recorder.Collectors.Android;
using Recorder.Contracts;
using Recorder.Database.RecordingFiles;

namespace Recorder.ExploreReplay;

/// <summary>
/// Writes one line of JSON per decision the explorer recorded about where the phone was (see
/// <see cref="ExploreDecisions"/>), with the tree in front when it was made and the screenshot of that tree, and one
/// line per place with the name the model gave it. A placement rule can then be replayed at each decision and its
/// answer compared with ground truth kept outside the repository. Nothing here knows any app.
/// </summary>
public static class DecisionsReplay
{
    private const string Trees = "accessibility.android.tree";
    private const string Markers = "session.annotations";
    private const string Shots = AndroidScreenshotRecords.Channel;

    /// <summary>How long after a decision a screenshot still counts as showing it, when one was taken.</summary>
    private static readonly long ShotAfter = TimeSpan.FromSeconds(3).Ticks * 100;

    public static int Run(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Usage: ExploreReplay decisions RECORDING_FILE OUTPUT_FILE");
            return 2;
        }
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        using var reader = RecordingFileReader.Open(args[0]);
        var messages = new List<RecordingFileMessage>();
        try
        {
            messages.AddRange(reader.ReadAll().Where(message => message.Channel.Topic is Trees or Markers or Shots));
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
        var lines = new List<Dictionary<string, object?>>();
        var places = new Dictionary<string, Dictionary<string, object?>>();
        string? under = null;
        long? tree = null;
        long? treeTime = null;
        (int? Window, string? Package, string? Key) app = (null, null, null);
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
                var current = live.Current;
                var front = AndroidTalkBackScope.ActiveApp(current);
                var package = front?.Items?.Nodes.FirstOrDefault()?.PackageName;
                tree = read.Index;
                treeTime = message.LogTime;
                app = front is null || package is null ? (front?.Window.Id, null, null) :
                    (front.Window.Id, package, AndroidScreenSignature.Of(front, package, current.Windows).Key);
                continue;
            }
            if (Payload(message) is not { } note || ExploreDecisions.NoteOf(note) is not { } text)
            {
                continue;
            }
            if (ExploreDecisions.Name(text) is { } named && places.TryGetValue(named.Place, out var place))
            {
                place["name"] = named.Name;
            }
            if (ExploreDecisions.Read(text) is not { } decision)
            {
                continue;
            }
            if (decision.Type == "investigating")
            {
                under = decision.Claim;
            }
            id++;
            if (decision.Type is "started" or "found" or "routefail" && decision.Claim is { } claim && !places.ContainsKey(claim))
            {
                places[claim] = new() { ["line"] = "place", ["place"] = claim, ["decision"] = id, ["tree"] = tree, ["name"] = null };
            }
            lines.Add(new()
            {
                ["line"] = "decision",
                ["id"] = id,
                ["logTime"] = message.LogTime,
                ["type"] = decision.Type,
                ["claim"] = decision.Claim,
                ["from"] = decision.From,
                ["expected"] = decision.Expected,
                ["under"] = under,
                ["tree"] = tree,
                ["window"] = app.Window,
                ["package"] = app.Package,
                ["key"] = app.Key?[..Math.Min(12, app.Key.Length)],
                ["treeTime"] = treeTime,
                ["shot"] = ShotFor(shots, treeTime ?? message.LogTime),
                ["marker"] = ExploreDecisions.Body(text)
            });
        }
        using var output = new StreamWriter(args[1], false, new UTF8Encoding(false));
        foreach (var place in places.Values)
        {
            output.WriteLine(JsonSerializer.Serialize(place, options));
        }
        foreach (var line in lines)
        {
            output.WriteLine(JsonSerializer.Serialize(line, options));
        }
        Console.WriteLine($"DECISIONS={lines.Count} PLACES={places.Count}");
        return 0;
    }

    /// <summary>
    /// The screenshot that shows a tree: the first taken at or after it, within a few seconds, as the explorer asks for
    /// one once the screen settles; else the last one taken before it. A decision's screenshot is its tree's, not the
    /// one at its marker, as some markers are written only after the explorer has left the place they record.
    /// </summary>
    public static string? ShotFor(IReadOnlyList<(long Time, string Path)> shots, long time)
    {
        var after = shots.FirstOrDefault(shot => shot.Time >= time);
        if (after.Path is not null && after.Time - time <= ShotAfter)
        {
            return after.Path;
        }
        return shots.LastOrDefault(shot => shot.Time < time).Path ?? after.Path;
    }

    private static JsonElement? Payload(RecordingFileMessage message)
    {
        using var document = JsonDocument.Parse(message.Data);
        return document.RootElement.TryGetProperty("event", out var e) && e.TryGetProperty("payload", out var payload) ?
            payload.Clone() : null;
    }
}
