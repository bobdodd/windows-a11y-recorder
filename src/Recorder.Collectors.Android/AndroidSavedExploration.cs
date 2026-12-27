using System.Text.Json;
using System.Text.Json.Nodes;

namespace Recorder.Collectors.Android;

/// <summary>
/// What an exploration knew when it ended, saved in the recording's folder so the project's next recording carries the
/// same exploration on: one exploration split over several recordings, with one report that grows with each. It holds
/// the graph, with its screens, edges and the decisions made on them; every screen's visits, with their proposals,
/// pictures, maps and results, and the order the report gives them in; the slide shows' runs; the places, with their
/// reference trees, pictures, names and descriptions; the route failures; and the values put back and the controls learnt
/// to hold a value. So a later recording goes on as one long run would: finished work is not done again, and a screen
/// with work left does only that, on a later visit. Only the screen whose testing ended without its results kept, at an
/// error or a stop before its testing began, is tested again from the start.
/// </summary>
public sealed class AndroidSavedExploration
{
    /// <summary>The saved form; a state saved in another form is refused.</summary>
    public const int Format = 3;

    /// <summary>The form before visits were saved, refused with its own reason.</summary>
    private const int FormWithoutVisits = 1;

    /// <summary>
    /// The form before each screen kept whether its testing was cut short, refused with its own reason: without it, a later
    /// visit that did the work left could mark investigated a screen that a stopped method left partly tested.
    /// </summary>
    private const int FormWithoutCutShort = 2;

    /// <summary>The folder in a recording's folder that holds its saved state.</summary>
    public const string FolderName = "exploration-state";

    private const string StateFile = "state.json";
    private const string RemovedFile = "removed.json";
    private const string PictureFolder = "pictures";

    /// <summary>The app's package.</summary>
    public required string Package { get; init; }

    /// <summary>The name of the recording's folder the state was saved in.</summary>
    public required string Recording { get; init; }

    /// <summary>The recording the run that saved this continued from, or null for a run that began anew.</summary>
    public string? ContinuedFrom { get; init; }

    /// <summary>The recordings the exploration has run over, in the order they were made, the one that saved this last.</summary>
    public IReadOnlyList<string> Recordings { get; init; } = [];

    /// <summary>How the run that saved this ended, in its report's words.</summary>
    public required string Ended { get; init; }

    internal AndroidNavigationGraph Graph { get; init; } = null!;

    /// <summary>
    /// The screen being tested when the run ended whose results could not be kept, so it is tested again from the start;
    /// null when the run ended between screens, or the screen under test kept its visit.
    /// </summary>
    internal AndroidScreenNode? Interrupted { get; init; }

    /// <summary>Every screen's visit, its first visit's results with later visits' merged in, each naming the recording it was made in.</summary>
    internal Dictionary<AndroidScreenNode, AndroidScreenVisit> Visits { get; init; } = [];

    /// <summary>The screens with visits, in the order the report gives them.</summary>
    internal List<AndroidScreenNode> Order { get; init; } = [];

    /// <summary>The slide show run each slide is shown with, so a later visit can show the slide again.</summary>
    internal Dictionary<AndroidScreenNode, AndroidInteractionExploration.SlideShowRun> SlideRuns { get; init; } = [];

    /// <summary>The slide shows whose notes are written again from their runs when the exploration ends.</summary>
    internal List<(AndroidScreenNode Parent, AndroidInteractionExploration.SlideShowRun Run, AndroidScreenNode[] Slides, AndroidInvestigationReport Input)> Noted
    { get; init; } = [];

    /// <summary>How many times a route to each screen went astray, so a route that keeps failing is not followed without end.</summary>
    internal Dictionary<AndroidScreenNode, int> Failures { get; init; } = [];

    internal List<AndroidPlace> Places { get; init; } = [];

    internal AndroidPlace? LastScreen { get; init; }

    internal Dictionary<AndroidPlace, (AndroidScreenNode Node, string? Tabs)> PlaceNodes { get; init; } = [];

    internal Dictionary<(AndroidPlace Place, string Tabs), AndroidScreenNode> PlaceTabs { get; init; } = [];

    internal Dictionary<AndroidScreenNode, AndroidPlace> NodePlaces { get; init; } = [];

    internal HashSet<(AndroidScreenNode Screen, string Content, AndroidScreenProgress Progress, AndroidInvestigationPasses Pending)> PutBack { get; init; } = [];

    internal HashSet<(AndroidScreenNode Screen, string Content)> PutBackFailed { get; init; } = [];

    /// <summary>What each move back outside mapping left the window showing, which a later visit does not move back again.</summary>
    internal HashSet<string> MovedBackTo { get; init; } = [];

    internal HashSet<string> ValueControls { get; init; } = [];

    /// <summary>The screen the continued run tests again from the start: the one whose testing ended without its results kept.</summary>
    internal IReadOnlyList<AndroidScreenNode> TestedAgain() => Interrupted is { Kind: not AndroidScreenKind.OutsideApp } screen &&
        screen.Progress != AndroidScreenProgress.NotInvestigated ? [screen] : [];

    /// <summary>
    /// Why the state cannot be carried on, or null when it can: every screen left with taps, methods, segments or a tap
    /// outside its panel to test must have its visit, which the later visit goes on from, and every screen in the report's
    /// order must have its visit. Nothing missing is filled in.
    /// </summary>
    internal string? Incomplete()
    {
        foreach (var node in Graph.Screens.Where(node => !ReferenceEquals(node, Interrupted) && !Visits.ContainsKey(node)))
        {
            if (node.Pending.Count > 0 || node.PendingPasses != AndroidInvestigationPasses.None || node.SegmentsPending || node.OutsidePending)
            {
                return $"{node.Name} has testing left but the state holds no visit of it to go on from";
            }
        }
        if (Order.FirstOrDefault(node => !Visits.ContainsKey(node)) is { } unvisited)
        {
            return $"the report's order names {unvisited.Name}, whose visit the state does not hold";
        }
        if (Visits.Keys.FirstOrDefault(node => !Order.Contains(node)) is { } unordered)
        {
            return $"the state holds a visit of {unordered.Name} that the report's order does not name";
        }
        if (Recordings.Count == 0 || Recordings[^1] != Recording)
        {
            return "the state's list of recordings does not end with the recording it was saved in";
        }
        return null;
    }

    /// <summary>
    /// The newest of a project's recordings that holds a saved state, from their folders in the order they were made,
    /// or null when none does. The recording in progress is left out by the caller.
    /// </summary>
    public static string? NewestIn(IEnumerable<string> recordings) => recordings.LastOrDefault(recording => IsSavedIn(recording) && !IsRemoved(recording));

    /// <summary>
    /// How many of a project's recordings after <paramref name="newest"/>, from their folders in the order they were
    /// made, hold a saved state that was removed from the exploration.
    /// </summary>
    public static int RemovedAfter(IEnumerable<string> recordings, string newest) =>
        recordings.SkipWhile(recording => !string.Equals(recording, newest, StringComparison.Ordinal)).Skip(1)
            .Count(recording => IsSavedIn(recording) && IsRemoved(recording));

    /// <summary>
    /// What Explore app found when it looked for the project's saved exploration, in words, for the Explorer lane and the
    /// report: the project, each of its recordings in the order they were made, and for each whether its folder holds a
    /// saved state and whether that state was removed from the exploration. The recording in progress,
    /// <paramref name="current"/>, is named as left out, as a run carries on only from an earlier one.
    /// </summary>
    public static string Lookup(string? project, IReadOnlyList<string> recordings, string? current)
    {
        static string Name(string folder) => Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        bool Current(string folder) => current is not null && string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(current)), StringComparison.OrdinalIgnoreCase);
        string Found(string folder) => Current(folder) ? "the recording in progress, left out" :
            !Directory.Exists(folder) ? "its folder is not in the recordings folder, so it could not be looked in" :
            !IsSavedIn(folder) ? "no saved exploration state" :
            IsRemoved(folder) ? "a saved state, removed from the exploration" : "a saved state";
        var named = project is null ? "this project" : $"project \"{project}\"";
        if (recordings.Count == 0)
        {
            return $"Explore app looked for a saved exploration in {named}, whose catalog lists no recordings.";
        }
        return $"Explore app looked for a saved exploration in {named}, whose catalog lists " +
            (recordings.Count == 1 ? "1 recording" : $"{recordings.Count} recordings") + ", in the order they were made: " +
            string.Join("; ", recordings.Select(folder => $"{Name(folder)}: {Found(folder)}")) + ".";
    }

    /// <summary>Whether a recording was removed from its project's exploration.</summary>
    public static bool IsRemoved(string recording) => File.Exists(Path.Combine(FolderOf(recording), RemovedFile));

    /// <summary>
    /// Removes a recording from its project's exploration, as a run that went wrong is: a note saying when is written in
    /// its state's folder, so the exploration carries on from the recording before it, and its state is refused. The
    /// recording and its state are kept, so the run can still be played back and looked into. A later save in the same
    /// recording replaces the folder, note and all, with a new state.
    /// </summary>
    public static void Remove(string recording, DateTimeOffset when)
    {
        if (!IsSavedIn(recording))
        {
            throw new AndroidSavedStateException("the recording's folder holds no saved exploration state");
        }
        File.WriteAllText(Path.Combine(FolderOf(recording), RemovedFile),
            new JsonObject { ["removed"] = when.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }.ToJsonString());
    }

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
        if (IsRemoved(recording))
        {
            throw new AndroidSavedStateException("this recording was removed from the project's exploration");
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
        if (saved["format"] is JsonValue earlier && earlier.TryGetValue<int>(out var form) && form == FormWithoutVisits)
        {
            throw new AndroidSavedStateException($"the state was saved in form {FormWithoutVisits}, by a recorder that kept no screen's results, " +
                "so an exploration carried on from it could not report the screens already tested; start a new exploration instead");
        }
        if (saved["format"] is JsonValue before && before.TryGetValue<int>(out var kept) && kept == FormWithoutCutShort)
        {
            throw new AndroidSavedStateException($"the state was saved in form {FormWithoutCutShort}, by a recorder that did not keep which " +
                "screens had testing cut short, so an exploration carried on from it could mark such a screen investigated; start a new " +
                "exploration instead");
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
        if (state.Incomplete() is { } missing)
        {
            throw new AndroidSavedStateException($"the saved state is not whole: {missing}");
        }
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
