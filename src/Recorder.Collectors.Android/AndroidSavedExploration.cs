using System.Text.Json;
using System.Text.Json.Nodes;

namespace Recorder.Collectors.Android;

/// <summary>
/// What an exploration knew when it ended, saved in the recording's folder so a run in a later recording continues from
/// there, for developing the recorder in short runs. It holds the graph, with its screens, edges and the decisions made
/// on them; the places, with their reference trees, pictures, names and descriptions; the route failures; and the values
/// put back and the controls learnt to hold a value. A run's visits, which its report is made from, are not held: the
/// continued run reports the screens it tests. So the screen being tested when the run ended, and every screen left with
/// taps, methods or segments to test, are tested again from the start in the continued run; a screen finished is not.
/// </summary>
public sealed class AndroidSavedExploration
{
    /// <summary>The saved form; a state saved in another form is refused.</summary>
    public const int Format = 1;

    /// <summary>The folder in a recording's folder that holds its saved state.</summary>
    public const string FolderName = "exploration-state";

    private const string StateFile = "state.json";
    private const string PictureFolder = "pictures";

    /// <summary>The app's package.</summary>
    public required string Package { get; init; }

    /// <summary>The name of the recording's folder the state was saved in.</summary>
    public required string Recording { get; init; }

    /// <summary>The recording the run that saved this continued from, or null for a run that began anew.</summary>
    public string? ContinuedFrom { get; init; }

    /// <summary>How the run that saved this ended, in its report's words.</summary>
    public required string Ended { get; init; }

    internal AndroidNavigationGraph Graph { get; init; } = null!;

    /// <summary>The screen being tested when the run ended, or null when it ended between screens.</summary>
    internal AndroidScreenNode? Interrupted { get; init; }

    /// <summary>How many times a route to each screen went astray, so a route that keeps failing is not followed without end.</summary>
    internal Dictionary<AndroidScreenNode, int> Failures { get; init; } = [];

    internal List<AndroidPlace> Places { get; init; } = [];

    internal AndroidPlace? LastScreen { get; init; }

    internal Dictionary<AndroidPlace, (AndroidScreenNode Node, string? Tabs)> PlaceNodes { get; init; } = [];

    internal Dictionary<(AndroidPlace Place, string Tabs), AndroidScreenNode> PlaceTabs { get; init; } = [];

    internal Dictionary<AndroidScreenNode, AndroidPlace> NodePlaces { get; init; } = [];

    internal HashSet<(AndroidScreenNode Screen, string Content, AndroidScreenProgress Progress, AndroidInvestigationPasses Pending)> PutBack { get; init; } = [];

    internal HashSet<(AndroidScreenNode Screen, string Content)> PutBackFailed { get; init; } = [];

    internal HashSet<string> ValueControls { get; init; } = [];

    /// <summary>
    /// The screens the continued run tests again from the start: the one being tested when the run ended, and those left
    /// with taps, methods or segments to test, whose visits are not saved.
    /// </summary>
    internal IReadOnlyList<AndroidScreenNode> TestedAgain() => Graph.Screens.Where(node => node.Kind != AndroidScreenKind.OutsideApp &&
        (ReferenceEquals(node, Interrupted) && node.Progress != AndroidScreenProgress.NotInvestigated ||
            node.Pending.Count > 0 || node.PendingPasses != AndroidInvestigationPasses.None || node.SegmentsPending)).ToArray();

    /// <summary>The folder of a recording's saved state.</summary>
    public static string FolderOf(string recording) => Path.Combine(recording, FolderName);

    /// <summary>Whether a recording's folder holds a saved state.</summary>
    public static bool IsSavedIn(string recording) => File.Exists(Path.Combine(FolderOf(recording), StateFile));

    /// <summary>
    /// Saves the state in the recording's folder, in place of one saved there before. It is written beside the folder
    /// first and moved there when whole, so a save that fails leaves no part of a state to be read.
    /// </summary>
    internal static void Save(string recording, AndroidSavedExploration state)
    {
        var final = FolderOf(recording);
        var writing = final + ".writing";
        if (Directory.Exists(writing))
        {
            Directory.Delete(writing, recursive: true);
        }
        Directory.CreateDirectory(Path.Combine(writing, PictureFolder));
        var pictures = new List<(string Name, AndroidLivePreviewFrame Frame)>();
        var writer = new AndroidSavedFields.Writer(frame =>
        {
            var name = $"{PictureFolder}/{pictures.Count + 1:D5}.png";
            pictures.Add((name, frame));
            return name;
        });
        var saved = new JsonObject { ["format"] = Format, ["state"] = writer.Write(state) };
        Parallel.ForEach(pictures, picture => File.WriteAllBytes(Path.Combine(writing, picture.Name),
            PngWriter.Encode(picture.Frame.Width, picture.Frame.Height, picture.Frame.Rgb.Span)));
        using (var file = File.Create(Path.Combine(writing, StateFile)))
        using (var json = new Utf8JsonWriter(file))
        {
            saved.WriteTo(json);
        }
        if (Directory.Exists(final))
        {
            Directory.Delete(final, recursive: true);
        }
        Directory.Move(writing, final);
    }

    /// <summary>
    /// Reads the state saved in a recording's folder. A state that cannot be read whole is refused with the reason, as an
    /// <see cref="AndroidSavedStateException"/>; nothing in it is repaired or guessed.
    /// </summary>
    public static AndroidSavedExploration Load(string recording)
    {
        var folder = FolderOf(recording);
        var path = Path.Combine(folder, StateFile);
        if (!File.Exists(path))
        {
            throw new AndroidSavedStateException("the recording's folder holds no saved exploration state");
        }
        JsonObject saved;
        try
        {
            saved = JsonNode.Parse(File.ReadAllBytes(path)) as JsonObject ?? throw new AndroidSavedStateException("the saved state is not an object");
        }
        catch (JsonException ex)
        {
            throw new AndroidSavedStateException($"the saved state is not whole JSON: {ex.Message}");
        }
        catch (IOException ex)
        {
            throw new AndroidSavedStateException($"the saved state could not be read: {ex.Message}");
        }
        if (saved["format"] is not JsonValue format || format.GetValue<int>() != Format)
        {
            throw new AndroidSavedStateException($"the state was saved in form {saved["format"]?.ToJsonString() ?? "unknown"}, and this recorder reads form {Format}");
        }
        var reader = new AndroidSavedFields.Reader(saved["state"] as JsonObject ?? throw new AndroidSavedStateException("the saved state is empty"),
            name =>
            {
                var file = Path.GetFullPath(Path.Combine(folder, name));
                if (!file.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(file))
                {
                    throw new AndroidSavedStateException($"the picture {name} is not in the saved state's folder");
                }
                try
                {
                    return PngReader.Decode(File.ReadAllBytes(file)).Rgb;
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException or EndOfStreamException)
                {
                    throw new AndroidSavedStateException($"the picture {name} could not be read: {ex.Message}");
                }
            });
        var state = reader.Read<AndroidSavedExploration>();
        foreach (var frame in reader.All<AndroidLivePreviewFrame>())
        {
            if (frame.Rgb.Length != (long)frame.Width * frame.Height * 3)
            {
                throw new AndroidSavedStateException($"a saved picture is not the size its state gives, {frame.Width} by {frame.Height}");
            }
        }
        return state;
    }
}
