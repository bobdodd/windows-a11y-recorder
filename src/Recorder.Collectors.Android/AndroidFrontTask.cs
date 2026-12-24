using System.Globalization;
using System.Text.RegularExpressions;

namespace Recorder.Collectors.Android;

/// <summary>
/// The task in front, as Android's activity manager lists it: its number and the package of each of its activities that
/// is not finishing, the top one first. An app can open another app's screen inside its own task, as a browser's in-app
/// tab for a sign-in page is opened; the other app's activity is then on top of the app's own in the one task.
/// </summary>
internal sealed partial record AndroidFrontTask(int Id, IReadOnlyList<string> Packages)
{
    /// <summary>
    /// The class of the activity resumed in front, in full: Android prints a class in the activity's own package from its
    /// dot, which is read as that package's.
    /// </summary>
    public string? TopActivity { get; init; }

    /// <summary>The package of the activity on top of the task, the one in front.</summary>
    public string Top => Packages[0];

    /// <summary>
    /// True when another app's activity is on top of the task and an activity of <paramref name="package"/> is below it in the
    /// same task: the other app's screen was opened inside the app's task. Opening the app from its launcher entry brings that
    /// task back as it is, the other screen still on top; Back finishes the activity on top and shows the one below it.
    /// </summary>
    public bool OpenedInside(string package) =>
        Packages.Count > 1 && Packages[0] != package && Packages.Skip(1).Contains(package, StringComparer.Ordinal);

    /// <summary>
    /// Reads the task in front from what <c>dumpsys activity activities</c> printed: the resumed activity names its task,
    /// and the task's history lines list its activities from the top. Null when no resumed activity, or no history line
    /// for its task, was printed, so nothing is assumed about which task an activity is in.
    /// </summary>
    public static AndroidFrontTask? Parse(string text)
    {
        var lines = text.Split('\n');
        var resumed = lines.Select(line => line.Contains("ResumedActivity", StringComparison.Ordinal) ? Record().Match(line) : Match.Empty)
            .FirstOrDefault(match => match.Success);
        if (resumed is null || !int.TryParse(resumed.Groups["task"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return null;
        }
        var packages = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            if (History().Match(line) is not { Success: true } history || Record().Match(line, history.Index) is not { Success: true } entry ||
                entry.Groups["task"].Value != resumed.Groups["task"].Value || entry.Groups["finishing"].Success ||
                !seen.Add(entry.Groups["hash"].Value))
            {
                continue;
            }
            packages.Add(entry.Groups["package"].Value);
        }
        // The resumed activity is the top of its task; a list that does not start with it is not read as the task in front.
        var package = resumed.Groups["package"].Value;
        var name = resumed.Groups["class"].Value;
        return packages.Count > 0 && packages[0] == package ?
            new(id, packages) { TopActivity = name.StartsWith('.') ? package + name : name } : null;
    }

    [GeneratedRegex(@"ActivityRecord\{(?<hash>[0-9a-f]+) u\d+ (?<package>[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_]+)*)/(?<class>[A-Za-z0-9_.$]+) t(?<task>\d+)(?<finishing> f\})?\}?",
        RegexOptions.CultureInvariant)]
    private static partial Regex Record();

    [GeneratedRegex(@"Hist\s+#\d+:\s", RegexOptions.CultureInvariant)]
    private static partial Regex History();
}
