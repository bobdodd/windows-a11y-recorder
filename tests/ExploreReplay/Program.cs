using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Recorder.Collectors.Android;
using Recorder.Contracts;
using Recorder.Database.RecordingFiles;
using Recorder.ExploreReplay;

// Replays the accessibility trees of a recording through the same live tree and screen identity the explorer uses,
// and writes one line of JSON per tree: the window the explorer would take as the app's, the screen signature it would
// read from it, and what the tree shows, for checking matching and recovery against past runs. The recording and the
// output stay outside the repository; nothing here knows any app.
// With "decisions" first, it writes one line per decision the explorer recorded instead (see DecisionsReplay); with
// "shadow" first, it runs the placement resolver in shadow at each decision (see ShadowReplay); with "nodes" first, it
// writes every node of the app window at the given trees, for diagnosing identity rules; with "focus" first, it
// estimates each investigation's swipe and Tab orders against the screen's layout (see FocusReplay); with "checks"
// first, it checks every input against the trees and events recorded with it (see CorpusChecks).
if (args.Length > 0 && args[0] == "decisions")
{
    return DecisionsReplay.Run(args[1..]);
}
if (args.Length > 0 && args[0] == "shadow")
{
    return ShadowReplay.Run(args[1..]);
}
if (args.Length > 0 && args[0] == "focus")
{
    return FocusReplay.Run(args[1..]);
}
if (args.Length > 0 && args[0] == "checks")
{
    return CorpusChecks.Run(args[1..]);
}
if (args.Length > 0 && args[0] == "nodes")
{
    // Every node of the app window at the given tree indices, with every flag, for diagnosing identity rules.
    var wanted = args[3..].Select(long.Parse).ToHashSet();
    var opts = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    using var source = RecordingFileReader.Open(args[1]);
    var tree0 = new AndroidLiveTree();
    using var sink = new StreamWriter(args[2], false, new UTF8Encoding(false));
    foreach (var message in source.ReadAll().Where(message => message.Channel.Topic == "accessibility.android.tree"))
    {
        using var document = JsonDocument.Parse(message.Data);
        if (document.RootElement.GetProperty("event").GetProperty("payload").Deserialize<AndroidAccessibilityTree>(opts) is not { } read)
        {
            continue;
        }
        tree0.Publish(read);
        var now = tree0.Current;
        var front = AndroidTalkBackScope.ActiveApp(now);
        var frontPackage = front?.Items?.Nodes.FirstOrDefault()?.PackageName;
        var signature = front is null || frontPackage is null ? null : AndroidScreenSignature.Of(front, frontPackage, now.Windows);
        var visible = front?.Items?.Nodes.Where(node => node.VisibleToUser) ?? [];
        var content = string.Join("|", visible.Select(node => $"{AndroidScreenSignature.Part(node)} {node.Text} {node.ContentDescription} {node.Bounds.Left},{node.Bounds.Top},{node.Bounds.Right},{node.Bounds.Bottom}"));
        sink.WriteLine("@@ " + JsonSerializer.Serialize(new
        {
            tree = read.Index, time = message.LogTime, window = front?.Window.Id, package = frontPackage,
            kind = signature?.Kind.ToString(), type = front?.Window.TypeName, title = front?.Window.Title,
            partial = signature?.Partial, key = signature?.Key, content = Short(content),
            windows = now.Windows.Select(entry => new { id = entry.Window.Id, type = entry.Window.Type, typeName = entry.Window.TypeName,
                layer = entry.Window.Layer, bounds = entry.Window.Bounds, package = entry.Items?.Nodes.FirstOrDefault()?.PackageName })
        }, opts));
        if (front is null || !(wanted.Contains(read.Index) || wanted.Contains(-1)))
        {
            continue;
        }
        sink.WriteLine($"== tree {read.Index}");
        foreach (var node in front.Items?.Nodes ?? [])
        {
            sink.WriteLine(JsonSerializer.Serialize(node, opts));
        }
    }
    return 0;
}
if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("Usage: ExploreReplay RECORDING_FILE OUTPUT_FILE [PACKAGE]");
    Console.Error.WriteLine("       ExploreReplay decisions RECORDING_FILE OUTPUT_FILE");
    Console.Error.WriteLine("       ExploreReplay checks RECORDING_FILE OUTPUT_FILE [--allowance PIXELS]");
    Console.Error.WriteLine("       ExploreReplay focus RECORDING_FILE OUTPUT_FILE [--shots PNG_FOLDER --model ANSWER_FOLDER [--description JSON_FILE]]");
    return 2;
}

var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
using var reader = RecordingFileReader.Open(args[0]);
var live = new AndroidLiveTree();
using var output = new StreamWriter(args[1], false, new UTF8Encoding(false));
string? package = args.Length == 3 ? args[2] : null;
var count = 0;
try
{
    foreach (var message in reader.ReadAll())
    {
        if (message.Channel.Topic != "accessibility.android.tree")
        {
            continue;
        }
        using var document = JsonDocument.Parse(message.Data);
        var payload = document.RootElement.GetProperty("event").GetProperty("payload");
        if (payload.Deserialize<AndroidAccessibilityTree>(options) is not { } tree)
        {
            continue;
        }
        live.Publish(tree);
        var current = live.Current;
        var app = AndroidTalkBackScope.ActiveApp(current);
        var appPackage = app?.Items?.Nodes.FirstOrDefault()?.PackageName;
        var ime = current.Windows.FirstOrDefault(entry => entry.Window.TypeName == "TYPE_INPUT_METHOD");
        var line = new Dictionary<string, object?>
        {
            ["tree"] = tree.Index,
            ["logTime"] = message.LogTime,
            ["reasons"] = tree.Reasons,
            ["everyWindow"] = tree.EveryWindow,
            ["window"] = app?.Window.Id,
            ["windowTitle"] = app?.Window.Title,
            ["package"] = appPackage,
            ["keyboard"] = ime is null ? null : new[] { ime.Window.Bounds.Top, ime.Window.Bounds.Bottom },
            ["windows"] = current.Windows.Select(entry => $"{entry.Window.TypeName}:{entry.Window.Id}:{entry.Items?.Nodes.FirstOrDefault()?.PackageName}").ToArray()
        };
        if (app is not null && appPackage is not null && (package is null || package == appPackage))
        {
            var signature = AndroidScreenSignature.Of(app, appPackage, current.Windows);
            var nodes = signature.Nodes;
            line["kind"] = signature.Kind.ToString();
            line["partial"] = signature.Partial;
            line["key"] = signature.Key[..12];
            line["seen"] = signature.SeenShape([]) is { } seen ? Short(seen) : null;
            line["nodes"] = nodes.Count;
            line["visible"] = nodes.Count(node => node.VisibleToUser);
            line["label"] = AndroidScreenSignature.LabelOf(app);
            line["items"] = nodes.Where(node => node.VisibleToUser).Select(node => new object?[]
            {
                node.Index, node.Parent, node.ClassName?.Split('.').Last(), node.ViewId?.Split('/').Last(),
                node.Text, node.ContentDescription,
                new[] { node.Bounds.Left, node.Bounds.Top, node.Bounds.Right, node.Bounds.Bottom },
                (node.Selected ? "s" : "") + (node.Scrollable ? "r" : "") + (node.Clickable ? "c" : "") + (node.Editable ? "e" : "") +
                    (node.Heading ? "h" : "") + (node.Focused ? "f" : "") + (node.AccessibilityFocused ? "a" : "")
            }).ToArray();
        }
        output.WriteLine(JsonSerializer.Serialize(line, options));
        count++;
    }
}
catch (InvalidDataException exception)
{
    Console.Error.WriteLine($"Stopped after {count} trees: {exception.Message}");
}
Console.WriteLine($"TREES_REPLAYED={count}");
return 0;

static string Short(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];
