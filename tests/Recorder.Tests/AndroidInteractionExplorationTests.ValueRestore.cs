using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3a, rule 3 and changes 7 and 9 of docs/architecture/android-screen-understanding-plan.md: a value a direct tap
// changed is put back and checked, and a picker a tap opened, in a window of its own or as a panel in the app's window, is kept
// as an overlay of the screen and cancelled with Back, not explored.
public sealed partial class AndroidInteractionExplorationTests
{
    [Theory]
    [InlineData("{\"kind\":\"time\",\"confidence\":\"high\",\"evidence\":\"Hour and minute fields with Cancel and OK\"}", "a time picker")]
    [InlineData("{\"kind\":\"not_a_picker\",\"confidence\":\"medium\",\"evidence\":\"A list of options\"}", null)]
    public void APickerAnswerIsReadToTheSchema(string content, string? words)
    {
        var (answer, problem) = AndroidPickerAnswer.Parse(content);

        Assert.Null(problem);
        Assert.NotNull(answer);
        Assert.Equal(words, answer.Words);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"kind\":\"time\",\"confidence\":\"high\"}")]
    [InlineData("{\"kind\":\"clock\",\"confidence\":\"high\",\"evidence\":\"A clock\"}")]
    [InlineData("{\"kind\":\"time\",\"confidence\":\"certain\",\"evidence\":\"A clock\"}")]
    [InlineData("{\"kind\":\"time\",\"confidence\":\"high\",\"evidence\":\"\"}")]
    public void APickerAnswerOfAnotherFormIsNotUsed(string content)
    {
        var (answer, problem) = AndroidPickerAnswer.Parse(content);

        Assert.Null(answer);
        Assert.NotNull(problem);
    }

    [Fact]
    public async Task ASwitchADirectTapTurnedOnIsPutBackAndChecked()
    {
        var app = new ValueApp(new Rig());

        var report = await app.ExploreAsync();

        var values = report.Screens.SelectMany(visit => visit.Input?.Values ?? []).ToArray();
        var value = Assert.Single(values);
        Assert.True(value.Restored, value.Detail);
        Assert.Equal("unchecked", app.Option);
        Assert.Single(report.Graph!.Screens);
    }

    [Fact]
    public async Task ASwitchWhoseTapsSendAClickIsPutBackWithoutStoppingTesting()
    {
        // As Android's switches do, each tap sends TYPE_VIEW_CLICKED, the put-back tap's too: that click is the put-back's
        // own response, not an unexpected action (ledger L42).
        var rig = new Rig();
        var app = new ValueApp(rig) { Clicks = true };

        var report = await app.ExploreAsync();

        var status = $"{report.Status} | {string.Join(" | ", rig.Markers)}";
        Assert.DoesNotContain("unexpected action", status, StringComparison.Ordinal);
        var value = Assert.Single(report.Screens.SelectMany(visit => visit.Input?.Values ?? []));
        Assert.True(value.Restored, value.Detail);
        Assert.Contains("click", value.Detail, StringComparison.Ordinal);
        Assert.Equal("unchecked", app.Option);
        Assert.Equal(2, app.Clicked);
        var finding = Assert.Single(report.Screens[0].Input!.Findings, finding => finding.Item.Label == "Fixture option");
        Assert.True(finding.TouchOutcome == AndroidTouchOutcome.Click, status);
    }

    [Fact]
    public async Task ASwitchThatDoesNotGoBackIsLeftForReview()
    {
        var app = new ValueApp(new Rig()) { Sticks = true };

        var report = await app.ExploreAsync();

        var value = Assert.Single(report.Screens.SelectMany(visit => visit.Input?.Values ?? []));
        Assert.False(value.Restored, value.Detail);
        Assert.Equal("checked", app.Option);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APickerATapOpenedIsAnOverlayOfTheScreenCancelledWithBack(bool keyboardFirst)
    {
        var app = new ValueApp(new Rig()) { WithPicker = true, KeyboardFirst = keyboardFirst };

        var report = await app.ExploreAsync();

        var graph = report.Graph!;
        var status = $"{report.Status} | {string.Join(" | ", graph.Describe())}";
        AssertPicker(graph, ownWindow: true, status);
        Assert.True(app.PickerOpened > 0, status);
        Assert.True(app.Current == "home", status);
        var finding = Assert.Single(report.Screens[0].Input!.Findings, finding => finding.Item.Label == "Fixture date");
        Assert.True(finding.TouchOutcome == AndroidTouchOutcome.OpenedPicker, status);
        Assert.True(app.BackOnHome == 0, status);
    }

    [Fact]
    public async Task APickerPanelInTheAppsWindowIsAnOverlayOfTheScreenCancelledWithBack()
    {
        var app = new ValueApp(new Rig()) { WithPicker = true, InWindow = true };

        var report = await app.ExploreAsync();

        var graph = report.Graph!;
        var status = $"{report.Status} | {string.Join(" | ", graph.Describe())}";
        AssertPicker(graph, ownWindow: false, status);
        Assert.True(app.PickerOpened > 0, status);
        Assert.True(app.Current == "home", status);
        var finding = Assert.Single(report.Screens[0].Input!.Findings, finding => finding.Item.Label == "Fixture date");
        Assert.True(finding.TouchOutcome == AndroidTouchOutcome.OpenedPicker, status);
        Assert.True(app.BackOnHome == 0, status);
    }

    [Fact]
    public async Task APanelOverAScreenThatAlreadyHoldsAPickerIsNotTakenAsOne()
    {
        // Only what the tap added counts: the inline date field the screen held before is not the panel's.
        var app = new ValueApp(new Rig()) { WithPicker = true, InWindow = true, Inline = true, PanelWithoutPicker = true };

        var report = await app.ExploreAsync();

        var graph = report.Graph!;
        var status = $"{report.Status} | {string.Join(" | ", graph.Describe())}";
        Assert.True(graph.Screens.All(screen => screen.Picker is null), status);
        Assert.Contains(graph.Screens, screen => screen.Relation == AndroidScreenRelation.Overlay &&
            screen.Progress != AndroidScreenProgress.NotExplored);
    }

    [Fact]
    public async Task AScreenOfItsOwnThatHoldsADateFieldIsNotTakenAsAPickerByTheTree()
    {
        // A window as large as the display may be a screen with a date field inline; without the model, it is explored.
        var app = new ValueApp(new Rig()) { WithPicker = true, FullSize = true };

        var report = await app.ExploreAsync();

        var graph = report.Graph!;
        var status = $"{report.Status} | {string.Join(" | ", graph.Describe())}";
        Assert.True(graph.Screens.Count == 2 && graph.Screens.All(screen => screen.Picker is null), status);
    }

    [Fact]
    public async Task APickerThatStaysOpenAfterBackIsNotLeftBehindUnnoticed()
    {
        var rig = new Rig();
        var app = new ValueApp(rig) { WithPicker = true, PickerStays = true };

        var report = await app.ExploreAsync(asked: () => app.Show("home"));

        var graph = report.Graph!;
        // The picker is kept as an overlay, and the tester is asked, as for any return that fails.
        AssertPicker(graph, ownWindow: true, string.Join(" | ", graph.Describe()));
        Assert.True(app.Asked > 0, string.Join("\n", rig.Markers));
    }

    private static void AssertPicker(AndroidNavigationGraph graph, bool ownWindow, string status)
    {
        Assert.True(graph.Screens.Count == 2, status);
        var picker = Assert.Single(graph.Screens, screen => !ReferenceEquals(screen, graph.Home));
        Assert.True(picker.Picker == "a date picker", status);
        Assert.True(picker.Relation == AndroidScreenRelation.Overlay && ReferenceEquals(picker.Parent, graph.Home), status);
        Assert.True(picker.OwnWindow == ownWindow, status);
        Assert.True(picker.Progress == AndroidScreenProgress.NotExplored, status);
        Assert.StartsWith($"Overlay {picker.Number} over {graph.Home.Name}", picker.Name, StringComparison.Ordinal);
        Assert.Contains(graph.Edges, edge => ReferenceEquals(edge.From, graph.Home) && ReferenceEquals(edge.To, picker) &&
            edge.Method == AndroidNavigationMethod.Touch);
        Assert.Contains(graph.Describe(), line => line.Contains("1 picker, kept as overlays", StringComparison.Ordinal));
    }

    /// <summary>
    /// A small app for the value tests: one screen with a switch, and with <see cref="WithPicker"/> a button that opens a
    /// date picker in a window of its own over the screen, or with <see cref="InWindow"/> as a titled panel in the screen's
    /// window, which Back closes, after the keyboard when it opens with one. With <see cref="Inline"/>, the screen itself
    /// holds a date field, and with <see cref="PanelWithoutPicker"/> the panel holds plain buttons.
    /// </summary>
    private sealed class ValueApp(Rig rig)
    {
        private static readonly AndroidNodeBounds SwitchBox = new(10, 20, 290, 70);
        private static readonly AndroidNodeBounds DateBox = new(10, 80, 290, 130);
        private static readonly AndroidNodeBounds PickerBounds = new(30, 150, 270, 450);
        private long _index = 1;
        private bool _keyboard;
        private int _taps;

        public bool Sticks { get; init; }
        public bool WithPicker { get; init; }
        public bool KeyboardFirst { get; init; }
        public bool PickerStays { get; init; }
        public bool InWindow { get; init; }
        public bool Inline { get; init; }
        public bool PanelWithoutPicker { get; init; }
        public bool FullSize { get; init; }
        public bool Clicks { get; init; }
        public int Clicked { get; private set; }
        public string Option { get; private set; } = "unchecked";
        public string Current { get; private set; } = "home";
        public int PickerOpened { get; private set; }
        public int BackOnHome { get; private set; }
        public int Asked { get; private set; }

        public async Task<AndroidAppExplorationReport> ExploreAsync(Action? asked = null)
        {
            Show("home");
            var modes = new ModeRig { OnBack = Back, OnReopen = () => Show(Current) };
            var service = rig.Service(() => throw new InvalidOperationException());
            service.ConfigureInvestigation((_, point, kind, _) =>
            {
                if (kind == AndroidInvestigationInput.Tap)
                {
                    Tap(point);
                }
                return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                    Started + 200_000_000));
            }, () => modes, _ => Task.CompletedTask, (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched",
                Started + 50_000_000)), _ => Task.CompletedTask);
            service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(150), token => Task.Delay(20, token));
            return await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) => Task.FromResult(Discover(snapshot)),
                (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
                (_, _) =>
                {
                    Asked++;
                    (asked ?? (() => Show("home")))();
                    return Task.FromResult(true);
                }, rig.Marker, null, TestContext.Current.CancellationToken));
        }

        public void Show(string name)
        {
            Current = name;
            _keyboard = name == "picker" && _keyboard;
            var home = HomeWindow(active: name == "home" || InWindow, panel: name == "picker" && InWindow);
            List<AndroidAccessibilityWindow> windows = [home];
            if (name == "picker" && !InWindow)
            {
                windows.Add(App with
                {
                    Id = 31, Bounds = FullSize ? Viewport : PickerBounds, Layer = 1, Active = true, Focused = true, AccessibilityFocused = true,
                    TransitionTimeMilliseconds = 1,
                    Items =
                    [
                        Node(0, FullSize ? Viewport : PickerBounds) with { WindowId = 31, PackageName = PackageName },
                        Node(1, new(40, 160, 260, 400)) with { WindowId = 31, ClassName = "android.widget.DatePicker", Text = "Fixture month" },
                        Node(2, new(40, 400, 260, 440)) with
                        {
                            WindowId = 31, ClassName = "android.widget.Button", Text = "Fixture cancel", Clickable = true,
                            ViewId = "fixture:id/cancel"
                        }
                    ]
                });
                if (_keyboard)
                {
                    windows.Add(Keyboard with { Layer = 2 });
                }
            }
            rig.PublishWindows(++_index, windows);
        }

        private AndroidAccessibilityWindow HomeWindow(bool active, bool panel = false)
        {
            List<AndroidTreeNode> items =
            [
                Node(0, Viewport) with { PackageName = PackageName },
                SwitchNode()
            ];
            if (WithPicker)
            {
                items.Add(Node(2, DateBox) with
                {
                    Text = "Fixture date", ClassName = "android.widget.Button", Clickable = true, ViewId = "fixture:id/date"
                });
            }
            if (Inline)
            {
                items.Add(Node(3, new(10, 460, 290, 600)) with { ClassName = "android.widget.DatePicker", Text = "Fixture day" });
            }
            if (panel)
            {
                items.Add(Node(4, PickerBounds) with { PaneTitle = "Fixture pane", ClassName = "android.widget.FrameLayout" });
                items.Add(PanelWithoutPicker ?
                    Node(5, new(40, 160, 260, 220)) with { ClassName = "android.widget.Button", Text = "Fixture first", Clickable = true } :
                    Node(5, new(40, 160, 260, 400)) with { ClassName = "android.widget.DatePicker", Text = "Fixture month" });
                items.Add(Node(6, new(40, 400, 260, 440)) with
                {
                    ClassName = "android.widget.Button", Text = "Fixture cancel", Clickable = true, ViewId = "fixture:id/cancel"
                });
            }
            return App with
            {
                Layer = 0, Active = active, Focused = active, AccessibilityFocused = active, TransitionTimeMilliseconds = 1, Items = items
            };
        }

        private AndroidTreeNode SwitchNode() => Node(1, SwitchBox) with
        {
            Text = "Fixture option", ClassName = "android.widget.Switch", Clickable = true, Checkable = true, Checked = Option,
            ViewId = "fixture:id/option", AccessibilityFocused = true
        };

        private void Tap(AndroidInteractionPoint point)
        {
            if (Current != "home")
            {
                return;
            }
            if (Inside(SwitchBox, point))
            {
                _taps++;
                Option = Sticks && _taps > 1 ? Option : Option == "checked" ? "unchecked" : "checked";
                Show("home");
                if (Clicks)
                {
                    // Sent after the switch changed, as Android does, at the time the tap reply gives.
                    Clicked++;
                    rig.Event("TYPE_VIEW_CLICKED", SwitchNode(), Started + 200_000_000);
                }
            }
            else if (WithPicker && Inside(DateBox, point))
            {
                PickerOpened++;
                _keyboard = KeyboardFirst;
                Show("picker");
            }
        }

        private void Back()
        {
            if (Current != "picker")
            {
                BackOnHome++;
                return;
            }
            if (_keyboard)
            {
                _keyboard = false;
                Show("picker");
                return;
            }
            if (!PickerStays)
            {
                Show("home");
            }
        }

        private static bool Inside(AndroidNodeBounds box, AndroidInteractionPoint point) =>
            point.X >= box.Left && point.X < box.Right && point.Y >= box.Top && point.Y < box.Bottom;

        private static AndroidScreenDiscovery Discover(AndroidInteractionSnapshot snapshot)
        {
            var buttons = snapshot.App.Items!.Nodes.Where(node => node.Clickable).ToArray();
            return new(buttons.Select(node => Proposal(node.Text, node.Bounds)).ToArray(),
                new("Fixture tree", buttons.Select(Match).ToArray()), null);
        }
    }
}
