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
// With "decisions" first, it writes one line per decision the explorer recorded instead (see DecisionsReplay).
if (args.Length > 0 && args[0] == "decisions")
{
    return DecisionsReplay.Run(args[1..]);
}
if (args.Length is < 2 or > 3)
{
    Console.Error.WriteLine("Usage: ExploreReplay RECORDING_FILE OUTPUT_FILE [PACKAGE]");
    Console.Error.WriteLine("       ExploreReplay decisions RECORDING_FILE OUTPUT_FILE");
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
