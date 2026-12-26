using System.Reflection;
using System.Text.Json;
using Recorder.Collectors.Android;
using Recorder.Contracts;
using Recorder.Session;

namespace Recorder.Tests;

// Phase 1, step 3 of docs/architecture/android-exploration-pre-retest-plan.md: a decision record for every input (Rule D
// of the F5 review, HR5). Each send states its own activity, the rule that placed it and its planned target, so an input
// never takes its purpose from the work around it (L59), and a step can be read beside what was on top at its point and
// what came of it (the records whose lack left L55 and L60 unchecked). Everything here is synthetic.
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>The explorer's records as written, in order, for a test to read.</summary>
    private sealed class ExplorerLog
    {
        private readonly List<(string Type, JsonElement Payload)> _records = [];

        public Action<AndroidInteractionExploration> Attach => service =>
        {
            long clock = 1_000;
            service.ConfigureExplorerLog(() => clock += 10, (type, payload, _) =>
            {
                lock (_records)
                {
                    _records.Add((type, JsonSerializer.SerializeToElement(payload, payload.GetType(), Web)));
                }
                return true;
            });
        };

        public IReadOnlyList<(string Type, JsonElement Payload)> Records
        {
            get
            {
                lock (_records)
                {
                    return [.. _records];
                }
            }
        }

        public IReadOnlyList<JsonElement> Steps =>
            [.. Records.Where(record => record.Type == AndroidExplorerRecords.StepEventType).Select(record => record.Payload)];

        public IReadOnlyList<JsonElement> Outcomes =>
            [.. Records.Where(record => record.Type == AndroidExplorerRecords.OutcomeEventType).Select(record => record.Payload)];

        public void AllValid()
        {
            foreach (var (type, payload) in Records)
            {
                var issues = new List<EventValidationIssue>();
                EventPayloadValidator.Validate(AndroidExplorerRecords.Channel, type, payload, 0, issues);
                Assert.True(issues.Count == 0, type + ": " + string.Join("; ", issues.Select(issue => issue.ToString())) + " in " + payload);
            }
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static JsonElement? Object(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    private static string Words(IEnumerable<JsonElement> steps) => string.Join("\n", steps.Select(step => step.ToString()));

    [Fact]
    public void EverySendStatesItsDecisionSoASendWithoutOneDoesNotBuild()
    {
        // Rule D: the activity, the rule and the planned target are required arguments of every send, and no activity is
        // held for the code a piece of work calls, so a new send that states none fails to build rather than inheriting a
        // wrong label (L59). Read by reflection, so this test builds on code without them and fails there.
        var assembly = typeof(AndroidInteractionExploration).Assembly;
        var decision = assembly.GetType("Recorder.Collectors.Android.AndroidInputDecision");
        Assert.True(decision is not null, "there is no decision record type");
        var made = decision.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .OrderByDescending(constructor => constructor.GetParameters().Length).First().GetParameters();
        foreach (var name in new[] { "activity", "purpose", "rule", "planned" })
        {
            var parameter = made.SingleOrDefault(entry => entry.Name == name);
            Assert.True(parameter is not null && !parameter.HasDefaultValue, $"the decision record does not require {name}");
        }

        var inputs = assembly.GetType("Recorder.Collectors.Android.IAndroidExplorerInputs");
        Assert.True(inputs is not null, "there is no interface for the explorer's mode and key inputs that takes a decision");
        var sending = inputs.GetMethods().Where(method => method.Name is not ("ShiftTabUnsupportedAsync" or "FrontTaskAsync")).ToArray();
        Assert.NotEmpty(sending);
        Assert.All(sending, method => Assert.True(method.GetParameters().Any(parameter => parameter.ParameterType == decision &&
            !parameter.HasDefaultValue), $"{method.Name} does not require a decision"));

        var explorer = typeof(AndroidInteractionExploration);
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        Assert.DoesNotContain(explorer.GetFields(flags), field => field.FieldType.IsGenericType &&
            field.FieldType.GetGenericTypeDefinition() == typeof(AsyncLocal<>));
        var steps = explorer.GetMethods(flags).Where(method => method.Name == "StepAsync" &&
            method.GetParameters().Any(parameter => parameter.ParameterType == typeof(string) && parameter.Name == "input")).ToArray();
        Assert.NotEmpty(steps);
        Assert.All(steps, method => Assert.True(method.GetParameters().Any(parameter => parameter.ParameterType == decision &&
            !parameter.HasDefaultValue), "a StepAsync does not require a decision"));
    }

    [Fact]
    public async Task InputsSentToReturnInsideADirectTouchTestAreRecordedAsReturningNotAsTests()
    {
        // L59, F1, F4 and F5: the Back sent again of J11 and the tab tapped back of J4 were sent inside a direct-touch
        // test and recorded as tests. The first Back on the panel moves the tab under it and leaves the panel open; the
        // tab selected before is tapped, the row ignores the tap, and Back is sent again, which closes the panel.
        var rig = new Rig();
        var app = TabbedPanelApp(rig);
        var log = new ExplorerLog();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        await app.ExploreAsync(modes, () => { }, configure: log.Attach);

        var steps = log.Steps;
        var status = Words(steps);
        var backs = steps.Where(step => Text(step, "input") == AndroidExplorerRecords.BackKey).ToArray();
        Assert.True(backs.Length >= 2, status);
        Assert.All(backs, back => Assert.True(Text(back, "activity") == AndroidExplorerRecords.Returning &&
            !back.GetProperty("evidence").GetBoolean(), back.ToString()));
        // The tap that follows the first Back on the panel is the tab tapped back: a return, not a test.
        var first = steps.ToList().FindIndex(step => Text(step, "input") == AndroidExplorerRecords.BackKey);
        var tabBack = steps.Skip(first + 1).First(step => Text(step, "input") == AndroidExplorerRecords.Tap);
        Assert.Contains("Fixture tab one", Text(tabBack, "target") ?? "", StringComparison.Ordinal);
        Assert.True(Text(tabBack, "activity") == AndroidExplorerRecords.Returning && !tabBack.GetProperty("evidence").GetBoolean(),
            tabBack.ToString());
        Assert.Equal("J4", Text(tabBack, "rule")?.Split(':')[0]);
        log.AllValid();
    }

    [Theory(Timeout = 240_000)]
    [InlineData(150, 20, 0)]
    [InlineData(60, 5, 12)]
    public async Task EveryInputInTheFixturesWholeExplorationHasItsDecisionAndNoReturnIsATest(int quietMs, int settleMs, int top)
    {
        var log = new ExplorerLog();
        var (twin, graph) = await ExploreTwinAsync(quietMs, settleMs, top, configure: log.Attach);

        var steps = log.Steps;
        Assert.NotEmpty(steps);
        var failed = new List<string>();
        foreach (var step in steps)
        {
            var input = Text(step, "input");
            // Every input names the rule that placed it, and whether that rule has another form (none has yet).
            if (Text(step, "rule") is not { Length: > 0 })
            {
                failed.Add("no rule: " + step);
            }
            if (Text(step, "ruleForm") != "only")
            {
                failed.Add("no rule form: " + step);
            }
            // Leaving a place, or returning to one, is never test evidence (L59).
            if (input is AndroidExplorerRecords.BackKey or AndroidExplorerRecords.ReopenApp or AndroidExplorerRecords.RestartApp &&
                step.GetProperty("evidence").GetBoolean())
            {
                failed.Add("a way back recorded as evidence: " + step);
            }
            // A point input states what it was meant to reach, and where that came from; its point is inside the planned box.
            if (input is AndroidExplorerRecords.Tap or AndroidExplorerRecords.ExploreByTouch or AndroidExplorerRecords.Drag)
            {
                if (Object(step, "planned") is not { } planned || Text(planned, "words") is not { Length: > 0 } || Text(planned, "by") is not { Length: > 0 })
                {
                    failed.Add("no planned target: " + step);
                }
                else if (planned.TryGetProperty("left", out var left) && left.ValueKind == JsonValueKind.Number && input != AndroidExplorerRecords.Drag)
                {
                    var (x, y) = (step.GetProperty("x").GetInt32(), step.GetProperty("y").GetInt32());
                    if (x < left.GetInt32() || x >= planned.GetProperty("right").GetInt32() || y < planned.GetProperty("top").GetInt32() ||
                        y >= planned.GetProperty("bottom").GetInt32())
                    {
                        failed.Add("the point is outside the planned box: " + step);
                    }
                }
            }
        }
        // The tab tapped back on the card after Back moved it (L14) is a return.
        var nearby = steps.Where(step => Text(step, "input") == AndroidExplorerRecords.Tap &&
            (Text(step, "target") ?? "").Contains("Nearby", StringComparison.Ordinal) &&
            Text(step, "activity") == AndroidExplorerRecords.Returning).ToArray();
        if (nearby.Length == 0)
        {
            failed.Add("no tap on Nearby was recorded as a return");
        }
        // Every direct-touch test tap has its outcome, naming its step.
        var tests = steps.Where(step => Text(step, "activity") == AndroidExplorerRecords.TestingByDirectTouch &&
            Text(step, "input") == AndroidExplorerRecords.Tap).Select(step => step.GetProperty("step").GetInt64()).ToHashSet();
        var judged = log.Outcomes.Select(outcome => outcome.GetProperty("step").GetInt64()).ToHashSet();
        if (tests.Count == 0 || !tests.IsSubsetOf(judged))
        {
            failed.Add($"{tests.Except(judged).Count()} of {tests.Count} direct-touch test taps have no outcome");
        }
        Assert.True(failed.Count == 0, string.Join("\n", failed.Take(20)) + "\n\n" + string.Join("\n", twin.Log));
        log.AllValid();
        Assert.NotEmpty(graph.Screens);
    }

    [Fact]
    public async Task AStepRecordsWhatTheLatestReadingShowsOnTopAtItsPointAndNoneOnceAPlacementHasNoReading()
    {
        // Home's first placement has the model's reading; every later one has no usable answer. A tap on home in that first
        // visit records what the reading shows at its point, beside the tree's item there. A tap on the panel, placed with
        // no reading, records none: the reading of an earlier placement is not carried over as if it were current.
        var (app, _) = StayAndPanelApp();
        var questions = new List<AndroidPlacementQuestion>();
        var log = new ExplorerLog();
        var modes = new ModeRig { OnBack = app.Back, OnReopen = app.Reshow };
        // The banner is read across the very top, clear of the stay control's point: a layer read over a control's point
        // would keep it from being chosen at all (Rule A, part A2).
        var content = PlacementAnswerWithReading("new",
            """[{"kind":"banner","name":"Offline notice","box":[0,0,1000,25],"modal":"not_modal"}]""",
            """[{"name":"Route map","box":[0,100,1000,1000],"layer":0,"map":"map"}]""", newKind: "screen");
        var model = ModelAnswersFirst(content, questions);
        await app.ExploreAsync(modes, () => { }, configure: service =>
        {
            model(service);
            log.Attach(service);
        });

        var steps = log.Steps;
        var status = Words(steps);
        var stay = steps.First(step => Text(step, "input") == AndroidExplorerRecords.Tap &&
            (Text(step, "target") ?? "").Contains("Fixture stay", StringComparison.Ordinal));
        var read = Text(stay, "onTopByReading");
        Assert.True(read is not null && (read.Contains("Offline notice", StringComparison.Ordinal) ||
            read.Contains("Route map", StringComparison.Ordinal) || read.Contains("under every layer", StringComparison.Ordinal)), status);
        var close = steps.Where(step => Text(step, "input") == AndroidExplorerRecords.Tap &&
            (Text(step, "target") ?? "").Contains("Fixture close", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(close);
        Assert.All(close, step => Assert.Null(Text(step, "onTopByReading")));
        // The planned target of a test tap is the control tested, matched in the tree from the model's proposal.
        var planned = Object(stay, "planned");
        Assert.True(planned is { } box && (Text(box, "words") ?? "").Contains("Fixture stay", StringComparison.Ordinal), stay.ToString());
        log.AllValid();
    }

    [Fact]
    public async Task APutBackDragRecordsTheLayoutItPutsBackToAndTheClosestLayoutSoFar()
    {
        // L60 and L58: the reference a put-back measures against, and the closest layout it reached, were not recorded, so
        // a put-back that moved content already back could only be inferred. Each put-back input now names both.
        var list = new ScrollingList(items: 30);
        var service = list.Build();
        var log = new ExplorerLog();
        log.Attach(service);
        var first = service.Capture()!;
        var main = AndroidScrollContainers.Find(first.App.Items!.Nodes).First(container => container.Main);
        list.Move(300);

        var (_, restored, _, inputs, _, _) = await service.RestoreLayoutAsync(service.Capture()!, first.App.Items!.Nodes, main.Target,
            main.Axis, "the layout the investigation started from", TestContext.Current.CancellationToken);

        Assert.True(restored);
        var steps = log.Steps.Where(step => Text(step, "activity") == AndroidExplorerRecords.PuttingContentBack).ToArray();
        Assert.Equal(inputs, steps.Length);
        Assert.NotEmpty(steps);
        var status = Words(steps);
        Assert.All(steps, step =>
        {
            var back = Object(step, "putBack");
            Assert.True(back is { } layouts && Text(layouts, "reference") is { } reference &&
                reference.StartsWith("the layout the investigation started from", StringComparison.Ordinal), status);
            Assert.True(Text(back!.Value, "closest") is { Length: > 0 }, status);
            Assert.Equal("M2", Text(step, "rule")?.Split(':')[0]);
        });
        // The first input is sent with the list 300 pixels from the reference; that is the closest so far.
        Assert.Contains("300 pixels", Text(Object(steps[0], "putBack")!.Value, "closest"), StringComparison.Ordinal);
        // Each put-back input has its outcome: how far the content then was from the reference.
        var judged = log.Outcomes.ToDictionary(outcome => outcome.GetProperty("step").GetInt64(), outcome => Text(outcome, "outcome"));
        Assert.All(steps, step => Assert.True(judged.TryGetValue(step.GetProperty("step").GetInt64(), out var words) &&
            words is { Length: > 0 }, status));
        log.AllValid();
    }

    [Fact]
    public void AStepFromBeforeDecisionRecordsIsStillValidAndAnOutcomeNeedsItsStep()
    {
        // Recordings made before this step have steps with no decision fields; they stay valid.
        var old = JsonSerializer.SerializeToElement(new
        {
            step = 1, input = "tap", activity = "testing-direct-touch", evidence = true, intent = "Tap \"Save\", to test it.",
            place = (string?)null, target = (string?)null, x = 10, y = 10, toX = (int?)null, toY = (int?)null, action = (string?)null,
            reply = "sent", detail = (string?)null, phoneStartedNanoseconds = (long?)null, endedAtNanoseconds = 5L
        }, Web);
        var issues = new List<EventValidationIssue>();
        EventPayloadValidator.Validate(AndroidExplorerRecords.Channel, AndroidExplorerRecords.StepEventType, old, 0, issues);
        Assert.Empty(issues);

        var whole = JsonSerializer.SerializeToElement(new AndroidExplorerOutcome(1, "Android reported a click."), Web);
        EventPayloadValidator.Validate(AndroidExplorerRecords.Channel, AndroidExplorerRecords.OutcomeEventType, whole, 0, issues);
        Assert.Empty(issues);

        var missing = JsonSerializer.SerializeToElement(new { outcome = "Android reported a click." }, Web);
        EventPayloadValidator.Validate(AndroidExplorerRecords.Channel, AndroidExplorerRecords.OutcomeEventType, missing, 0, issues);
        Assert.NotEmpty(issues);
    }

    [Fact]
    public void EveryRuleAStepRecordsNamesAnIdTheRegisterHolds()
    {
        // A step names the rule that placed it by its register id, so each rule the code states must be in the register.
        var register = File.ReadAllText(RegisterPath());
        var rules = typeof(AndroidExplorerRules).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.Name != nameof(AndroidExplorerRules.Unregistered))
            .Select(field => (field.Name, Text: (string)field.GetRawConstantValue()!))
            .ToList();
        Assert.NotEmpty(rules);
        Assert.All(rules, rule =>
        {
            var id = System.Text.RegularExpressions.Regex.Match(rule.Text, "^([A-Z][0-9]+): ");
            Assert.True(id.Success, $"{rule.Name} has no register id: {rule.Text}");
            Assert.True(register.Contains($"| {id.Groups[1].Value} |", StringComparison.Ordinal),
                $"{rule.Name} names {id.Groups[1].Value}, which the register does not hold");
        });
    }

    private static string RegisterPath()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "windows-a11y-recorder.slnx")))
            {
                return Path.Combine(directory.FullName, "docs", "architecture", "android-exploration-rules.md");
            }
        }
        throw new InvalidOperationException("The repository was not found above " + AppContext.BaseDirectory);
    }
}
