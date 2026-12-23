using System.Text.Json;
using System.Text.RegularExpressions;

namespace Recorder.Tests;

// android/explore-fixture: the explore fixture's answer key, expected.json,
// kept in step with the app's source, its switches, the build script and the
// exploration issue ledger, so a renamed element, switch or issue is caught
// before a phone run is made with it.
public sealed partial class AndroidExploreFixtureTests
{
    private const string Package = "io.github.bobdodd.a11yrecorder.explorefixture";

    private static readonly string[] Words =
        ["Reached", "Not reached", "Click", "Closed its panel", "Opened another screen or app", "Skipped", "Not tested"];

    [Fact]
    public void TheAnswerKeyNamesThePackageAndKnownResults()
    {
        using var expected = Expected();
        var root = expected.RootElement;
        Assert.Equal(1, root.GetProperty("version").GetInt32());
        Assert.Equal(Package, root.GetProperty("package").GetString());
        Assert.Contains($"package=\"{Package}\"", File.ReadAllText(FixturePath("AndroidManifest.xml")));
        foreach (var target in Targets(expected))
        {
            foreach (var method in new[] { "swipe", "touch", "tab", "direct" })
            {
                Assert.Contains(target.GetProperty(method).GetString(), Words);
            }
        }
    }

    [Fact]
    public void TheHomeTitleIsTheAppName()
    {
        using var expected = Expected();
        var home = Assert.Single(expected.RootElement.GetProperty("places").EnumerateArray(),
            p => p.GetProperty("how").GetString() == "start");
        var strings = File.ReadAllText(FixturePath("res", "values", "strings.xml"));
        Assert.Contains($"<string name=\"app_name\">{home.GetProperty("title").GetString()}</string>", strings);
    }

    [Fact]
    public void EveryItemNamedHasItsStableIdInTheSource()
    {
        var ids = IdPattern().Matches(File.ReadAllText(FixturePath("res", "values", "ids.xml")))
            .Select(m => m.Groups["name"].Value)
            .ToHashSet(StringComparer.Ordinal);
        var source = Source();
        Assert.All(ids, id => Assert.Contains("R.id." + id, source));
        using var expected = Expected();
        foreach (var target in Targets(expected))
        {
            var item = target.GetProperty("item").GetString()!;
            Assert.True(ids.Contains(item), $"{item} is not in res/values/ids.xml");
        }
    }

    [Fact]
    public void EverySwitchIsInTheSourceWithItsDefault()
    {
        var source = File.ReadAllText(FixturePath("src", "io", "github", "bobdodd", "a11yrecorder", "explorefixture", "Switches.java"));
        var constants = ConstantPattern().Matches(source)
            .ToDictionary(m => m.Groups["value"].Value, m => m.Groups["name"].Value, StringComparer.Ordinal);
        var numbers = NumberDefaultPattern().Matches(source)
            .ToDictionary(m => m.Groups["name"].Value, m => int.Parse(m.Groups["value"].Value), StringComparer.Ordinal);
        Assert.Contains("saved.getBoolean(flag, false)", source);

        using var expected = Expected();
        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in expected.RootElement.GetProperty("switches").EnumerateArray())
        {
            var name = entry.GetProperty("name").GetString()!;
            named.Add(name);
            Assert.True(constants.ContainsKey(name), $"{name} is not a switch in Switches.java");
            var constant = constants[name];
            if (entry.GetProperty("kind").GetString() == "number")
            {
                Assert.Equal(entry.GetProperty("default").GetInt32(), numbers[constant]);
            }
            else
            {
                Assert.Equal("flag", entry.GetProperty("kind").GetString());
                Assert.False(entry.GetProperty("default").GetBoolean(), $"{name}: a flag is off by default");
            }
        }

        Assert.Equal(named.Order(StringComparer.Ordinal).ToArray(), constants.Keys.Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void EveryIssueNamedIsInTheLedgerAndTheFirstFixtureIssuesAreCovered()
    {
        var ledger = File.ReadAllLines(RepositoryPath("docs", "architecture", "android-exploration-issue-ledger.md"));
        var known = ledger
            .Select(line => LedgerRowPattern().Match(line))
            .Where(m => m.Success)
            .Select(m => m.Groups["id"].Value)
            .ToHashSet(StringComparer.Ordinal);

        using var expected = Expected();
        var covered = expected.RootElement.GetProperty("places").EnumerateArray()
            .SelectMany(p => p.GetProperty("issues").EnumerateArray().Select(i => i.GetString()!))
            .ToHashSet(StringComparer.Ordinal);
        Assert.All(covered, id => Assert.True(known.Contains(id), $"{id} is not an issue in the ledger"));

        // The ledger's table of the first fixture screens, after its heading line.
        var start = Array.FindIndex(ledger, line => line.StartsWith("The first fixture screens", StringComparison.Ordinal));
        Assert.True(start >= 0, "the ledger has no table of first fixture screens");
        var wanted = ledger.Skip(start + 1)
            .SkipWhile(line => !line.StartsWith('|'))
            .TakeWhile(line => line.StartsWith('|'))
            .Skip(2)
            .SelectMany(line => IssuePattern().Matches(line).Select(m => m.Value))
            .ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(wanted);
        Assert.All(wanted, id => Assert.True(covered.Contains(id), $"{id} is in the ledger's fixture table but no place covers it"));
    }

    [Fact]
    public void TheBuildScriptBuildsIt()
    {
        var script = File.ReadAllText(RepositoryPath("scripts", "Build-CompanionApp.ps1"));
        Assert.Matches("""ValidateSet\([^)]*"explore-fixture"[^)]*\)""", script);
        Assert.Contains("\"explore-fixture\" = @{", script);
        Assert.Contains($"Package     = \"{Package}\"", script);
    }

    private static IEnumerable<JsonElement> Targets(JsonDocument expected) =>
        expected.RootElement.GetProperty("places").EnumerateArray()
            .SelectMany(p => p.GetProperty("targets").EnumerateArray());

    private static JsonDocument Expected() => JsonDocument.Parse(File.ReadAllText(FixturePath("expected.json")));

    private static string Source() => string.Join("\n",
        Directory.EnumerateFiles(FixturePath("src"), "*.java", SearchOption.AllDirectories).Select(File.ReadAllText));

    private static string FixturePath(params string[] parts) =>
        RepositoryPath(["android", "explore-fixture", .. parts]);

    private static string RepositoryPath(params string[] parts)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "windows-a11y-recorder.slnx")))
            {
                return Path.Combine([directory.FullName, .. parts]);
            }
        }

        throw new InvalidOperationException("The repository was not found above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex("""<item type="id" name="(?<name>[^"]+)" />""")]
    private static partial Regex IdPattern();

    [GeneratedRegex("""^    static final String (?<name>[A-Z_]+) = "(?<value>[a-z_]+)";""", RegexOptions.Multiline)]
    private static partial Regex ConstantPattern();

    [GeneratedRegex("""saved\.getInt\((?<name>[A-Z_]+), (?<value>\d+)\)""")]
    private static partial Regex NumberDefaultPattern();

    [GeneratedRegex("""^\| (?<id>L\d+) \|""")]
    private static partial Regex LedgerRowPattern();

    [GeneratedRegex("""\bL\d+\b""")]
    private static partial Regex IssuePattern();
}
