using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// A window of the app that appears without input, as a timer's dialog does, can come during any part of a screen's
/// investigation, and Android can list it in more than one way while it opens: already in front, with no app window
/// active for a moment, or with two app windows active at once. Whatever the phase and whichever scope check sees it
/// first, it is a node of its own, the screen it came over is investigated again, the tester is not asked, and Back is
/// never sent on home. The dialog's button closes it onto the screen it came over, unchanged or with a slide show
/// showing other content in the same Android window.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    public enum ArrivalPhase { ModelCall, QuietWatch, TalkBackSwitch, Explore, Swipe, Tab, Touch }

    public enum ArrivalListing { InFront, NoActiveWindow, TwoActiveWindows }

    public static TheoryData<ArrivalPhase, ArrivalListing, bool> Arrivals()
    {
        var data = new TheoryData<ArrivalPhase, ArrivalListing, bool>();
        foreach (var phase in Enum.GetValues<ArrivalPhase>())
        {
            foreach (var listing in Enum.GetValues<ArrivalListing>())
            {
                data.Add(phase, listing, false);
                data.Add(phase, listing, true);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Arrivals))]
    public async Task AWindowThatAppearsWithoutInputIsItsOwnNodeWhateverThePhaseAndHowAndroidListsIt(ArrivalPhase phase,
        ArrivalListing listing, bool closesOntoOtherContent)
    {
        var rig = new Rig();
        var app = new ArrivalApp(rig);
        app.Add("home", 11, Viewport, null, ("stay", "Fixture stay"), ("more", "Fixture more"));
        app.Add("ending", 31, new(30, 150, 270, 350), "home", ("continue", "Fixture continue"));
        // The same Android window as home, with other content where a slide show was: another slide.
        app.Add("other slide", 11, Viewport, null, ("stay", "Fixture stay"), ("more", "Fixture more"), ("join", "Fixture join"));
        app.Opens("ending", "continue", closesOntoOtherContent ? "other slide" : "home");
        app.Show("home");
        var fired = false;
        void Arrive(ArrivalPhase now)
        {
            if (now != phase || fired || app.Current != "home")
            {
                return;
            }
            fired = true;
            app.Appear("ending", listing);
        }
        var modes = new ModeRig
        {
            OnTab = () => Arrive(ArrivalPhase.Tab),
            OnBack = app.Back,
            OnReopen = () => app.Show(app.Current)
        };
        modes.Switched = on =>
        {
            if (on)
            {
                Arrive(ArrivalPhase.TalkBackSwitch);
            }
            else
            {
                app.Settle();
            }
        };
        var service = rig.Service(() => throw new InvalidOperationException());
        Task Wait(CancellationToken token)
        {
            app.Waited();
            return Task.CompletedTask;
        }
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                var before = fired;
                Arrive(ArrivalPhase.Touch);
                if (before == fired)
                {
                    app.Tap(point);
                }
            }
            else if (kind == AndroidInvestigationInput.Explore)
            {
                Arrive(ArrivalPhase.Explore);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => modes, Wait, (_, _, _) =>
        {
            Arrive(ArrivalPhase.Swipe);
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000));
        }, Wait);
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(150), async token =>
        {
            Arrive(ArrivalPhase.QuietWatch);
            app.Waited();
            await Task.Delay(20, token);
        });
        var asked = 0;
        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) =>
            {
                var found = ArrivalApp.Discover(snapshot);
                Arrive(ArrivalPhase.ModelCall);
                return Task.FromResult(found);
            },
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
            (_, _) =>
            {
                asked++;
                app.Show("home");
                return Task.FromResult(true);
            }, rig.Marker, null, TestContext.Current.CancellationToken));

        var graph = report.Graph!;
        var status = $"{report.Status} | {string.Join(" | ", report.Screens.Select(visit => visit.Input?.Status ?? visit.InputUnavailable))}" +
            $" | {string.Join(" | ", report.Screens.Select(visit => visit.Input?.Swipe))}" +
            $" | {string.Join(" | ", graph.Describe())}";
        Assert.True(fired, status);
        Assert.True(asked == 0, status);
        Assert.True(app.BackOnHome == 0, status);
        var dialog = Assert.Single(graph.Screens, screen => screen.Kind == AndroidScreenKind.Dialog);
        Assert.True(graph.Screens.Count(screen => screen.Kind == AndroidScreenKind.Screen) == 1, status);
        if (phase != ArrivalPhase.Touch)
        {
            // A tap in flight can be what opened a window, so only then is it not counted as appearing by itself.
            Assert.True(dialog.Appeared is not null, status);
            Assert.True(ReferenceEquals(graph.Home, dialog.AppearedOver), status);
            Assert.True(graph.Home.Restarts == 1, status);
            Assert.True(dialog.Progress == AndroidScreenProgress.Investigated, status);
        }
        Assert.True(graph.Home.Progress == AndroidScreenProgress.Investigated, status);
    }

    /// <summary>
    /// The other side of matching by window: a dialog that closes onto a screen in another Android window, as a new
    /// activity is, with a tree unlike the screen below, is a new screen. Only the window the screen below was read from
    /// makes a changed tree the same screen.
    /// </summary>
    [Fact]
    public async Task ADialogThatClosesOntoAnotherAndroidWindowLeadsToANewScreen()
    {
        var rig = new Rig();
        var app = new ArrivalApp(rig);
        app.Add("home", 11, Viewport, null, ("stay", "Fixture stay"), ("more", "Fixture more"));
        app.Add("ending", 31, new(30, 150, 270, 350), "home", ("continue", "Fixture continue"));
        // Another screen, in a window of its own: with no model answer, a screen with the same controls as home and one more
        // would be home in another state, so it differs as another screen of an app does.
        app.Add("next", 12, Viewport, null, ("join", "Fixture join"), ("leave", "Fixture leave"));
        app.Opens("ending", "continue", "next");
        app.Show("home");
        var watches = 0;
        var modes = new ModeRig { OnBack = app.Back, OnReopen = () => app.Show(app.Current) };
        var service = rig.Service(() => throw new InvalidOperationException());
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                app.Tap(point);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => modes, _ => Task.CompletedTask, (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched",
            Started + 50_000_000)), _ => Task.CompletedTask);
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(150), async token =>
        {
            if (++watches == 1)
            {
                app.Appear("ending", ArrivalListing.InFront);
            }
            await Task.Delay(20, token);
        });
        var report = await NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) => Task.FromResult(ArrivalApp.Discover(snapshot)),
            (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals)),
            (_, _) =>
            {
                app.Show("home");
                return Task.FromResult(true);
            }, rig.Marker, null, TestContext.Current.CancellationToken));

        var graph = report.Graph!;
        Assert.Equal(["Screen 1", "Dialog 2", "Screen 3"], graph.Screens.Select(screen => screen.Name));
        Assert.Contains("Dialog 2 closed onto Screen 3, not Screen 1, the screen it appeared over. Back was not sent there, because " +
            "a dialog cannot be brought back on request. Screen 3 was not matched to Screen 1: it was read from Android window 12, " +
            "not Screen 1's window 11; nodes only in Screen 3: 1 Button#join!n, 1 Button#leave!n; nodes only in Screen 1: " +
            "1 Button#more!n, 1 Button#stay!n.", graph.Describe());
        Assert.DoesNotContain(graph.Describe(), line => line.Contains("was last read from", StringComparison.Ordinal));
        Assert.Equal(0, modes.Backs);
        Assert.Equal(0, app.BackOnHome);
    }

    /// <summary>
    /// A small app for <see cref="AWindowThatAppearsWithoutInputIsItsOwnNodeWhateverThePhaseAndHowAndroidListsIt"/>: one
    /// screen, a dialog that appears over it by itself, and the screen's own window showing other content.
    /// </summary>
    private sealed class ArrivalApp(Rig rig)
    {
        private readonly Dictionary<string, (int Window, AndroidNodeBounds Bounds, string? Over, AndroidTreeNode[] Buttons)> _screens = [];
        private readonly Dictionary<(string Screen, string Button), string> _opens = [];
        private long _index = 1;
        private int _waits;
        private Action? _pending;
        public string Current { get; private set; } = "";
        public int BackOnHome { get; private set; }

        public void Add(string name, int window, AndroidNodeBounds bounds, string? over, params (string Id, string Label)[] buttons) =>
            _screens[name] = (window, bounds, over, buttons.Select((button, at) => Node(at + 1,
                new(bounds.Left + 10, bounds.Top + 20 + at * 60, bounds.Right - 10, bounds.Top + 70 + at * 60)) with
            {
                WindowId = window, Text = button.Label, Clickable = true, ViewId = "fixture:id/" + button.Id,
                ClassName = "android.widget.Button", AccessibilityFocused = at == 0
            }).ToArray());

        public void Opens(string screen, string button, string to) => _opens[(screen, button)] = to;

        public void Show(string name)
        {
            _pending = null;
            Current = name;
            var screen = _screens[name];
            var windows = new List<AndroidAccessibilityWindow>();
            if (screen.Over is { } below)
            {
                windows.Add(Window(below, active: false, layer: 0));
            }
            windows.Add(Window(name, active: true, layer: 1));
            rig.PublishWindows(++_index, windows);
        }

        /// <summary>
        /// The dialog opens: Android sends its window event, and lists it in front at once, or first with the screen below
        /// inactive and the dialog not yet listed, or with both active. A listing that is not yet in front settles after a few
        /// waits, as a later tree read would show it, or when TalkBack is turned off.
        /// </summary>
        public void Appear(string name, ArrivalListing listing)
        {
            var over = _screens[name].Over!;
            rig.Event(AndroidAccessibilityRecords.WindowStateChangedName, null, Started + 100_000_000, windowId: _screens[name].Window);
            if (listing == ArrivalListing.InFront)
            {
                Show(name);
                return;
            }
            Current = name;
            rig.PublishWindows(++_index, listing == ArrivalListing.NoActiveWindow ?
                [Window(over, active: false, layer: 0)] :
                [Window(over, active: true, layer: 0), Window(name, active: true, layer: 1)]);
            _waits = 0;
            _pending = () => Show(name);
        }

        public void Waited()
        {
            if (_pending is not null && ++_waits >= 4)
            {
                Settle();
            }
        }

        public void Settle()
        {
            if (_pending is { } settle)
            {
                _pending = null;
                settle();
            }
        }

        public void Tap(AndroidInteractionPoint point)
        {
            Settle();
            var hit = _screens[Current].Buttons.FirstOrDefault(button => point.X >= button.Bounds.Left &&
                point.X < button.Bounds.Right && point.Y >= button.Bounds.Top && point.Y < button.Bounds.Bottom);
            if (hit is not null && _opens.TryGetValue((Current, hit.ViewId!.Split('/')[^1]), out var to))
            {
                Show(to);
            }
        }

        public void Back()
        {
            Settle();
            if (_screens[Current].Over is { } below)
            {
                Show(below);
                return;
            }
            BackOnHome++;
        }

        public static AndroidScreenDiscovery Discover(AndroidInteractionSnapshot snapshot)
        {
            var buttons = snapshot.App.Items!.Nodes.Where(node => node.Clickable).ToArray();
            return new(buttons.Select(node => Proposal(node.Text, node.Bounds)).ToArray(),
                new("Fixture tree", buttons.Select(Match).ToArray()), null);
        }

        private AndroidAccessibilityWindow Window(string name, bool active, int layer)
        {
            var screen = _screens[name];
            return App with
            {
                Id = screen.Window, Bounds = screen.Bounds, Layer = layer, Active = active, Focused = active,
                AccessibilityFocused = active, TransitionTimeMilliseconds = 1,
                Items = [Node(0, screen.Bounds) with { WindowId = screen.Window, PackageName = PackageName }, .. screen.Buttons]
            };
        }
    }
}
