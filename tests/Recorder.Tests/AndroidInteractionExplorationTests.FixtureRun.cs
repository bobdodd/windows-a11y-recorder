using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// The Dynamic Fixture's screen and dialog as the phone run of 2026-12-01 at aca4aa9 found them, scaled to the rig's
/// 300 by 500 picture: the faults that run showed in the slide show report, the dialog's slides and the swipe and Tab
/// passes, reproduced so each fix is checked against the same layout.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>
    /// The fixture's first screen: a carousel of 4 slides whose words are in the tree but for which Android sends no
    /// change event, with Pause slides below it, and a pager of 3 pages that moves every 3 seconds and has no pause.
    /// A text node at the pager's right edge, 2 px wide, changes its text with the pages, as the edge of a page caught
    /// mid-slide did on the phone. Phone time moves on only when the recorder waits.
    /// </summary>
    private sealed class FixtureRunScreen
    {
        public static readonly AndroidNodeBounds CardBox = new(11, 156, 289, 234);
        public static readonly AndroidNodeBounds PagerBox = new(11, 256, 288, 316);
        public static readonly AndroidNodeBounds PageText = new(11, 256, 286, 276);
        public static readonly AndroidNodeBounds Edge = new(286, 256, 288, 276);
        public static readonly string[] Texts = ["Slide 1 of 4: Morning offers", "Slide 2 of 4: Weekend events",
            "Slide 3 of 4: New arrivals", ""];
        private static readonly byte[][] Shades = [[30, 90, 170], [40, 125, 50], [105, 30, 155], [160, 60, 30]];
        private static readonly byte[][] Pages = [[0, 105, 92], [120, 70, 20], [55, 71, 79]];
        public readonly Rig Rig = new();
        public readonly AndroidTreeNode Card = Node(1, CardBox) with
        {
            ClassName = "android.widget.TextView", ViewId = "fixture:id/slide_text"
        };
        public readonly AndroidTreeNode Pause = Node(2, new(104, 236, 196, 252)) with
        {
            Text = "Pause slides", Clickable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/pause"
        };
        /// <summary>When set, the button opens another screen in front instead of pausing the slides.</summary>
        public bool LeavesOnTap { get; init; }
        /// <summary>
        /// When set, the pager's pages share one resource name, as pages a pager recycles do, so the visible page's text
        /// node keeps its place while its text changes with the pages.
        /// </summary>
        public bool PagesShareId { get; }
        /// <summary>
        /// When set, the second slide holds a real button, in the tree only while that slide is shown, as See events on the
        /// Dynamic Fixture's carousel; the screen starts on that slide, as the model's screenshot showed it.
        /// </summary>
        public bool SlideButton { get; }
        public static readonly AndroidNodeBounds SlideButtonBox = new(120, 205, 180, 225);
        public readonly AndroidTreeNode Events = Node(7, SlideButtonBox) with
        {
            Text = "See events", Clickable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/see_events"
        };
        /// <summary>
        /// When set, the fourth slide only shows a button in its picture, with no node, where See events would be, as Join
        /// now on the Dynamic Fixture's carousel; the screen starts on that slide, as the model's screenshot showed it.
        /// </summary>
        public bool DrawnButton { get; }
        public long Phone = Started - 50_000_000;
        public int Slide, Page, Taps, AwayFrames, EventsTaps, DrawnTaps;
        /// <summary>The node TalkBack's focus is on, when a test moves it.</summary>
        public int? Focus;
        public bool Paused, Away;
        private long _lastSlide = Started - 50_000_000, _lastPage = Started - 50_000_000, _pressedUntil = long.MinValue;
        private ulong _frame = 1;
        private long _tree = 2;

        /// <summary>
        /// How far right of its settled place the slide's button is in the tree until phone time first moves, as when a
        /// read catches its slide still sliding in.
        /// </summary>
        public int EventsShift { get; private set; }

        /// <summary>
        /// When set, each of the pager's pages holds a real button, as See delivery, See gift cards and See discount on the
        /// Dynamic Fixture's pager; the buttons of pages not shown stay in the tree, not visible to the user, as a pager
        /// keeps its pages off the screen.
        /// </summary>
        public bool PageButtons { get; }
        public static readonly AndroidNodeBounds PageButtonBox = new(120, 290, 180, 310);
        /// <summary>The page buttons, the first page's first.</summary>
        public AndroidTreeNode[] Offers { get; } = Enumerable.Range(0, 3).Select(page => Node(8 + page, PageButtonBox) with
        {
            Text = $"See offer {page + 1}", Clickable = true, Focusable = true, ClassName = "android.widget.Button",
            ViewId = $"fixture:id/see_offer_{page + 1}"
        }).ToArray();
        /// <summary>The node input focus is on, when a test moves it.</summary>
        public int? InputFocus;

        public FixtureRunScreen(bool pagesShareId = false, bool slideButton = false, bool drawnButton = false, int eventsShift = 0,
            bool pageButtons = false)
        {
            PageButtons = pageButtons;
            EventsShift = eventsShift;
            PagesShareId = pagesShareId;
            SlideButton = slideButton;
            DrawnButton = drawnButton;
            Slide = slideButton ? 1 : drawnButton ? 3 : 0;
            Rig.Publish(_tree, nodes: Nodes());
            Show();
        }

        public AndroidTreeNode[] Nodes() => Focus is null && InputFocus is null ? Items() :
            Items().Select(node => node with { AccessibilityFocused = node.Index == Focus, Focused = node.Index == InputFocus }).ToArray();

        private AndroidTreeNode[] Items() =>
        [
            Node(0, Viewport),
            Card with { Text = Texts[Slide] },
            Pause with { Text = LeavesOnTap ? "See offer" : Paused ? "Play slides" : "Pause slides" },
            .. Enumerable.Range(0, 3).Select(page => Node(3 + page, PageText) with
            {
                Text = $"Offer {page + 1} of 3", ClassName = "android.widget.TextView", ViewId = PagesShareId ? "fixture:id/offer" : $"fixture:id/offer_{page + 1}",
                VisibleToUser = page == Page
            }),
            Node(6, Edge) with
            {
                Text = $"Offer {(Page + 1) % 3 + 1} of 3", ClassName = "android.widget.TextView", ViewId = "fixture:id/offer_edge"
            },
            .. EventsShown ? [EventsShift == 0 ? Events : Events with
            {
                Bounds = new(SlideButtonBox.Left + EventsShift, SlideButtonBox.Top, SlideButtonBox.Right + EventsShift, SlideButtonBox.Bottom)
            }] : Array.Empty<AndroidTreeNode>(),
            .. PageButtons ? Offers.Select((offer, page) => offer with { VisibleToUser = page == Page }) : Array.Empty<AndroidTreeNode>()
        ];

        public bool EventsShown => SlideButton && Slide == 1;

        public bool DrawnShown => DrawnButton && Slide == 3;

        /// <summary>The items shown, in TalkBack's swipe order: top to bottom, then left to right.</summary>
        public AndroidTreeNode[] SwipeOrder() => Nodes().Where(node => node.Index > 0 && node.VisibleToUser)
            .OrderBy(node => node.Bounds.Top).ThenBy(node => node.Bounds.Left).ToArray();

        /// <summary>Moves TalkBack's focus to <paramref name="node"/>, with a focus event, as TalkBack does.</summary>
        public void FocusOn(AndroidTreeNode node)
        {
            Phone += 1_000_000;
            Focus = node.Index;
            Rig.Event(AndroidTalkBackSignals.Focus, node, Phone + 20_000_000);
            Rig.Publish(++_tree, nodes: Nodes(), at: Phone + 100_000_000, accessibilityFocused: true);
        }

        /// <summary>
        /// The slide with the button starts to slide away: the next tree, read after <paramref name="nanoseconds"/>, has
        /// the button still shown and still focused, <paramref name="shift"/> pixels from its place, as part way through
        /// the slide's move. Its next turn is counted from then.
        /// </summary>
        public void SlideEventsAway(long nanoseconds, int shift)
        {
            Phone += nanoseconds;
            _lastSlide = Phone;
            EventsShift = shift;
            Rig.Publish(++_tree, nodes: Nodes(), at: Phone, accessibilityFocused: Focus is not null);
            Show();
        }

        /// <summary>Moves input focus to <paramref name="node"/>, with a focus event, as a Tab key does.</summary>
        public void TabTo(AndroidTreeNode node)
        {
            Phone += 1_000_000;
            InputFocus = node.Index;
            Rig.Event(AndroidInteractionExploration.InputFocus, node, Phone + 20_000_000);
            Rig.Publish(++_tree, nodes: Nodes(), at: Phone + 100_000_000);
        }

        /// <summary>The carousel shows slide <paramref name="slide"/> now, as its own timing or a step control does.</summary>
        public void ShowSlide(int slide)
        {
            Phone += 1_000_000;
            _lastSlide = Phone;
            Slide = slide;
            Rig.Publish(++_tree, nodes: Nodes(), at: Phone, accessibilityFocused: Focus is not null);
            Show();
        }

        /// <summary>The pager shows page <paramref name="page"/> now, as its own timing does.</summary>
        public void ShowPage(int page)
        {
            Phone += 1_000_000;
            _lastPage = Phone;
            Page = page;
            Rig.Publish(++_tree, nodes: Nodes(), at: Phone, accessibilityFocused: Focus is not null);
            Show();
        }

        public void Advance(long nanoseconds)
        {
            Phone += nanoseconds;
            if (Away)
            {
                ShowAway();
                return;
            }
            var changed = EventsShift != 0;
            EventsShift = 0;
            if (!Paused && Phone - _lastSlide >= 2_000_000_000)
            {
                _lastSlide = Phone;
                Slide = (Slide + 1) % 4;
                changed = true;
            }
            if (Phone - _lastPage >= 3_000_000_000)
            {
                _lastPage = Phone;
                Page = (Page + 1) % 3;
                changed = true;
            }
            if (changed)
            {
                // The tree has the new words, but Android sends no change event for them, as on the phone.
                Rig.Publish(++_tree, nodes: Nodes(), at: Phone, accessibilityFocused: Focus is not null);
            }
            Show();
        }

        public void Tap(AndroidInteractionPoint? point = null)
        {
            if (point is { } at && EventsShown && AndroidInteractionInventory.Contains(SlideButtonBox, new(at.X, at.Y, at.X + 1, at.Y + 1)))
            {
                EventsTaps++;
                Rig.Event("TYPE_VIEW_CLICKED", Events, Phone + 20_000_000);
                return;
            }
            if (point is { } on && DrawnButton && AndroidInteractionInventory.Contains(SlideButtonBox, new(on.X, on.Y, on.X + 1, on.Y + 1)))
            {
                // The card handles a touch on its drawn button only while that slide is shown; Android sends no click.
                DrawnTaps += DrawnShown ? 1 : 0;
                return;
            }
            Taps++;
            if (LeavesOnTap)
            {
                // Another screen of the app comes to the front, its picture where the card was changing once after 1.2 s
                // and then holding still; the recorder's frames keep arriving while it is shown.
                Away = true;
                Rig.PublishInFront(++_tree, 40, PackageName, at: Phone);
                for (var frame = 0; frame < 12; frame++)
                {
                    Phone += 200_000_000;
                    ShowAway();
                }
                return;
            }
            Paused = !Paused;
            _lastSlide = Phone;
            _pressedUntil = Phone + 800_000_000;
            Rig.Publish(++_tree, nodes: Nodes(), at: Phone, accessibilityFocused: Focus is not null);
            Rig.Event("TYPE_VIEW_CLICKED", Nodes()[2], Phone + 20_000_000);
        }

        /// <summary>The app's own screen again, as the launcher entry brings it back.</summary>
        public void Return()
        {
            Away = false;
            Phone += 100_000_000;
            Rig.Publish(++_tree, nodes: Nodes(), at: Phone, accessibilityFocused: Focus is not null);
            Show();
        }

        private void ShowAway()
        {
            AwayFrames++;
            var picture = Paint();
            var shade = Phone / 1_200_000_000 % 2 == 0 ? (byte)250 : (byte)10;
            Colour(picture, new(0, 120, 300, 340), shade, 250, (byte)(260 - shade));
            Rig.Preview.Publish(1, ++_frame, 300, 500, picture, Phone);
        }

        private void Show()
        {
            var picture = Paint();
            Colour(picture, CardBox, Shades[Slide][0], Shades[Slide][1], Shades[Slide][2]);
            if (EventsShown)
            {
                Colour(picture, SlideButtonBox, 214, 214, 214);
            }
            if (DrawnShown)
            {
                Colour(picture, SlideButtonBox, 250, 250, 250);
            }
            Colour(picture, PagerBox, Pages[Page][0], Pages[Page][1], Pages[Page][2]);
            if (Phone < _pressedUntil)
            {
                Colour(picture, Pause.Bounds, 150, 150, 150);
            }
            Rig.Preview.Publish(1, ++_frame, 300, 500, picture, Phone);
        }
    }

    /// <summary>
    /// Fixes 1 and 2 of the aca4aa9 phone run: each slide's words are taken from the tree reads made while it was shown,
    /// so different words are not reported as the same, and the 2 px strip at the pager's edge is too small to follow,
    /// so it is not reported as stopped by Pause slides. The carousel is still found stopped by the control, and the
    /// pager is still reported against WCAG 2.2.2, with the tap that stopped the carousel named as stopping other
    /// moving content but not the pager.
    /// </summary>
    [Fact]
    public async Task TheFixtureRunsCarouselTakesEachSlidesWordsFromTheTreeAndThePagerEdgeIsNotFollowed()
    {
        var screen = new FixtureRunScreen();
        var service = screen.Rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(screen.Pause.Text, screen.Pause.Bounds)],
            new("Fixture tree", [Match(screen.Pause)]));
        var modes = new ModeRig();
        var testing = false;
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            testing = true;
            if (kind == AndroidInvestigationInput.Tap)
            {
                screen.Tap();
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                screen.Phone + 10_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", screen.Phone + 5_000_000)));
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            // The watch sees 3.5 s of phone time, so the slide and the page have both changed once when it ends.
            screen.Advance(testing ? 250_000_000 : ++waits <= 7 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        var items = report.QuietWatch!.Items;
        var card = Assert.Single(items, item => item.Bounds == FixtureRunScreen.CardBox);
        var show = card.SlideShow!;
        Assert.Equal(4, show.Count);
        Assert.Equal(FixtureRunScreen.Texts.Order(), show.Slides.Select(slide => slide.Text).Order());
        Assert.All(show.Slides, slide => Assert.False(slide.TextUnavailable));
        Assert.Contains(show.Lines, line => line.StartsWith("Its text in the Android tree when each slide was taken: ", StringComparison.Ordinal) &&
            line.EndsWith("(observation from the tree reads taken while each slide was shown; Android sent no change event for it).",
                StringComparison.Ordinal));
        Assert.DoesNotContain(show.Reviews, review => review.Contains("have the same text", StringComparison.Ordinal));
        var empty = show.Slides.Single(slide => slide.Text == "").Number;
        Assert.Contains(show.Reviews, review => review.StartsWith($"slide {empty} has no text in the Android tree", StringComparison.Ordinal));
        Assert.Contains(show.Lines, line => line.StartsWith("After the direct tap on \"Pause slides\", it did not change for ", StringComparison.Ordinal) &&
            line.EndsWith("(observation): the control stopped it.", StringComparison.Ordinal));

        var edge = Assert.Single(items, item => item.Bounds == FixtureRunScreen.Edge);
        Assert.True(edge.Moving);
        var unfollowed = Assert.Single(edge.SlideShow!.Lines);
        Assert.StartsWith("Its slides were not followed: 0 picture tiles inside its bounds, 2 by 20 px, could be compared", unfollowed,
            StringComparison.Ordinal);
        Assert.Null(edge.SlideShow.Count);
        Assert.Empty(edge.SlideShow.Reviews);

        var pager = Assert.Single(items, item => item.Kind == AndroidSelfChangeKind.Picture);
        Assert.Equal(3, pager.SlideShow!.Count);
        Assert.Contains(pager.SlideShow.Lines, line => line.StartsWith("After the direct tap on \"Pause slides\", it changed again ",
            StringComparison.Ordinal));
        // The tap stopped the carousel but not the pager, so the pager's item says so rather than naming the tap as if
        // it were the pager's own control.
        Assert.Contains("it moved by itself for more than 5 seconds, and the tap on \"Pause slides\" stopped other moving content " +
            $"on the screen ({card.Name}) but not this one, and no other control was seen to stop it; review it against WCAG 2.2.2 " +
            "Pause, Stop, Hide", pager.SlideShow.Reviews);
        Assert.Equal(2, screen.Taps);
    }

    /// <summary>
    /// Fix 3a of the aca4aa9 phone run: the fixture's dialog leaves a thin transparent edge at its top, where the
    /// carousel on the screen below shows through and changes. That is not a moving item of the dialog: it is counted
    /// as the screen below showing through, left out of the dialog's picture checks, and said so in the summary.
    /// </summary>
    [Fact]
    public async Task TheFixtureRunsDialogLeavesTheCarouselShowingThroughItsEdgeOutOfItsMovingItems()
    {
        var rig = new Rig();
        var dialogBox = new AndroidNodeBounds(8, 205, 292, 400);
        var cardBox = new AndroidNodeBounds(12, 213, 288, 400);
        var below = App with
        {
            Id = 30, Layer = 0, Active = false, Focused = false, TransitionTimeMilliseconds = 1,
            Items = [Node(0, Viewport) with { WindowId = 30 }, Node(1, FixtureRunScreen.CardBox) with { WindowId = 30, Text = "Slide 1 of 4" }]
        };
        var title = Node(1, new(20, 230, 280, 260)) with { Text = "Session ending" };
        var ok = Node(2, new(100, 350, 200, 380)) with
        {
            Text = "Continue", Clickable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/continue"
        };
        var dialog = App with
        {
            Bounds = dialogBox, Layer = 1, Focused = true, TransitionTimeMilliseconds = 1,
            Items = [Node(0, dialogBox), Node(3, cardBox), title, ok]
        };
        rig.PublishWindows(2, [below, dialog]);
        long phone = Started - 50_000_000;
        ulong frame = 1;
        byte[][] shades = [[30, 90, 170], [40, 125, 50], [105, 30, 155], [160, 60, 30]];
        void Show()
        {
            var shade = shades[(int)(phone / 2_000_000_000 % 4)];
            var picture = Paint();
            Colour(picture, FixtureRunScreen.CardBox, shade[0], shade[1], shade[2]);
            Colour(picture, cardBox, 230, 230, 230);
            Colour(picture, ok.Bounds, 0, 90, 160);
            rig.Preview.Publish(1, ++frame, 300, 500, picture, phone);
        }
        // Once the dialog has been shown for longer than the preview's sampling interval, its picture is the baseline.
        Show();
        phone += 500_000_000;
        Show();
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        Assert.Equal(App.Id, start.App.Window.Id);
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(ok.Text, ok.Bounds)], new("Fixture tree", [Match(ok)]));
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
                kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", phone + 10_000_000)),
            () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", phone + 5_000_000)));
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            phone += 500_000_000;
            Show();
            await Task.Delay(15, token);
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        var watch = report.QuietWatch!;
        Assert.DoesNotContain(watch.Items, item => item.Kind == AndroidSelfChangeKind.Picture);
        Assert.Contains("taken to be the screen below showing through", watch.Summary);
        Assert.DoesNotContain(report.Findings[0].DirectTouch, line => line.Contains("picture changed", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Fix 3b of the aca4aa9 phone run: a tap that opens another screen in front pauses the slide show, so the other
    /// screen's changing content is not taken as more slides; on return, the slides are followed again and the count is
    /// still the carousel's 4.
    /// </summary>
    [Fact]
    public async Task TheFixtureRunsCarouselTakesNoSlidesWhileATapHasLeftTheScreen()
    {
        var screen = new FixtureRunScreen { LeavesOnTap = true };
        var service = screen.Rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var see = screen.Nodes()[2];
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(see.Text, see.Bounds)], new("Fixture tree", [Match(see)]));
        var modes = new ModeRig { OnReopen = screen.Return };
        var testing = false;
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            testing = true;
            var sent = screen.Phone + 10_000_000;
            if (kind == AndroidInvestigationInput.Tap)
            {
                screen.Tap();
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", sent));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", screen.Phone + 5_000_000)));
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            screen.Advance(testing ? 250_000_000 : ++waits <= 7 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        Assert.Single(modes.Reopened);
        Assert.True(screen.AwayFrames >= 12);
        var card = Assert.Single(report.QuietWatch!.Items, item => item.Bounds == FixtureRunScreen.CardBox);
        var show = card.SlideShow!;
        Assert.Equal(4, show.Count);
        Assert.Equal(4, show.Slides.Count);
        Assert.All(show.Slides, slide => Assert.Contains(slide.Text, FixtureRunScreen.Texts));
    }

    /// <summary>
    /// Fix 4 of the aca4aa9 phone run: TalkBack swipes and Tab stop on two pager pages that Android reports as not
    /// visible on screen. Each such stop is counted as a stop, listed for review, and the passes go on to reach the
    /// Previous offer and Next offer buttons after them.
    /// </summary>
    [Fact]
    public async Task TheFixtureRunsSwipeAndTabPassesGoOnPastStopsNotShownOnScreen()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var title = Node(1, new(20, 100, 280, 140)) with { Text = "Dynamic fixture" };
        AndroidTreeNode Button(int index, string label, AndroidNodeBounds box, bool visible = true) => Node(index, box) with
        {
            Text = label, Clickable = true, Focusable = true, ClassName = "android.widget.Button", VisibleToUser = visible,
            ViewId = "fixture:id/button_" + index
        };
        var see = Button(2, "See discount", new(20, 260, 140, 300));
        var page2 = Button(3, "Offer 2 of 3", new(11, 256, 148, 316), visible: false);
        var page3 = Button(4, "Offer 3 of 3", new(150, 256, 286, 316), visible: false);
        var previous = Button(5, "Previous offer", new(20, 330, 140, 370));
        var next = Button(6, "Next offer", new(160, 330, 280, 370));
        AndroidTreeNode[] nodes = [root, title, see, page2, page3, previous, next];
        AndroidTreeNode[] order = [title, see, page2, page3, previous, next];
        AndroidTreeNode[] targets = [see, previous, next];
        int tree = 2, explored = 0, at = -1, tabbed = 0;
        long started = Started;
        rig.Publish(tree, nodes: nodes);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var proposals = targets.Select(target => Proposal(target.Text, target.Bounds)).ToArray();
        var matching = new AndroidProposalTreeReport("Fixture tree", targets.Select(Match).ToArray());
        var plan = AndroidProposalInputPlan.Build(start, proposals, matching);
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabbed < order.Length)
                {
                    Focus(order[tabbed], AndroidInteractionExploration.InputFocus, false);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            started += 2_000_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                var target = targets[explored++ % targets.Length];
                at = Array.IndexOf(order, target);
                Focus(target, AndroidTalkBackSignals.Focus, true);
                rig.Event(AndroidInteractionExploration.ExploreEnd, null, started);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", started));
        }, () => modes, _ =>
        {
            rig.Publish(++tree, nodes: nodes, layer: modes.Changes[^1] == "on" ? 2 : 0);
            rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, started, windowChanges: 0x90);
            return Task.CompletedTask;
        }, (right, _, _) =>
        {
            started += 2_000_000_000;
            var to = at + (right ? 1 : -1);
            if (to >= 0 && to < order.Length)
            {
                Focus(order[at = to], AndroidTalkBackSignals.Focus, true);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.All(report.Findings, finding => Assert.Equal(AndroidReachOutcome.Reached, finding.SwipeOutcome));
        Assert.All(report.Findings, finding => Assert.Equal(AndroidReachOutcome.Reached, finding.TabOutcome));
        Assert.Contains(report.HiddenStops, stop => stop.Contains("\"Offer 2 of 3\"", StringComparison.Ordinal) &&
            stop.Contains("not visible on screen", StringComparison.Ordinal));
        Assert.Contains(report.HiddenStops, stop => stop.Contains("\"Offer 3 of 3\"", StringComparison.Ordinal));
        var summary = AndroidInvestigationSummary.Build(proposals, matching, report, null);
        Assert.Contains(summary.NeedsReview, group => group.Method == AndroidInvestigationSummary.HiddenGroup);
        Assert.Contains("landed on content Android reported as not visible on screen", summary.Headline);

        void Focus(AndroidTreeNode target, string eventName, bool accessibility)
        {
            rig.Event(eventName, target, started);
            rig.Publish(++tree, nodes: nodes.Select(node => node with
            {
                AccessibilityFocused = accessibility && node.Index == target.Index,
                Focused = !accessibility && node.Index == target.Index
            }).ToArray(), at: started + 70_000_000, accessibilityFocused: accessibility, layer: accessibility ? 2 : 0);
        }
    }

    /// <summary>
    /// Run 162208 at 5c36cdf: one swipe's focus event reports its button shown on screen, and the one tree read after it
    /// reports every node of the window but its root as not visible, placed below the screen. The read contradicts the
    /// event, so the stop is the event's, shown, at the event's place: the button is reached by swipe and nothing is
    /// listed as reached while not shown.
    /// </summary>
    [Fact]
    public async Task AFocusStopIsNotTakenAsNotShownFromATreeReadThatShowsNothingOfTheWindowButItsRoot()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var title = Node(1, new(20, 100, 280, 140)) with { Text = "Fixture screen" };
        AndroidTreeNode Button(int index, string label, AndroidNodeBounds box) => Node(index, box) with
        {
            Text = label, Clickable = true, Focusable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/button_" + index
        };
        var first = Button(2, "First action", new(20, 260, 280, 300));
        var second = Button(3, "Second action", new(20, 330, 280, 370));
        var third = Button(4, "Third action", new(20, 400, 280, 440));
        AndroidTreeNode[] order = [title, first, second, third];
        AndroidTreeNode[] targets = [first, second, third];
        var blankFor = -1;
        int tree = 2, explored = 0, at = -1, tabbed = 0;
        long started = Started;
        rig.Publish(tree, nodes: Nodes());
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var proposals = targets.Select(target => Proposal(target.Text, target.Bounds)).ToArray();
        var matching = new AndroidProposalTreeReport("Fixture tree", targets.Select(Match).ToArray());
        var plan = AndroidProposalInputPlan.Build(start, proposals, matching);
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabbed < order.Length)
                {
                    Focus(order[tabbed], AndroidInteractionExploration.InputFocus, false);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            started += 2_000_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                var target = targets[explored++ % targets.Length];
                at = Array.IndexOf(order, target);
                Focus(target, AndroidTalkBackSignals.Focus, true);
                rig.Event(AndroidInteractionExploration.ExploreEnd, null, started);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", started));
        }, () => modes, _ =>
        {
            rig.Publish(++tree, nodes: Nodes(), layer: modes.Changes[^1] == "on" ? 2 : 0);
            rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, started, windowChanges: 0x90);
            return Task.CompletedTask;
        }, (right, _, _) =>
        {
            started += 2_000_000_000;
            var to = at + (right ? 1 : -1);
            if (to >= 0 && to < order.Length)
            {
                // The first swipe onto the third button is followed by one read with the window's content below the screen.
                blankFor = blankFor != -1 ? -2 : order[to] == third ? third.Index : -1;
                Focus(order[at = to], AndroidTalkBackSignals.Focus, true);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.True(blankFor != -1, "the blank read was not published");
        var reached = report.Findings.Single(finding => finding.Item.Label.Contains("Third action", StringComparison.Ordinal));
        Assert.True(reached.SwipeOutcome == AndroidReachOutcome.Reached, report.Swipe + " | " + string.Join(" | ", reached.Swipe));
        Assert.True(reached.Swipe.Any(line => line.Contains("the tree read disagreed with it", StringComparison.Ordinal)),
            report.Swipe + " | " + string.Join(" | ", reached.Swipe) + " | " + string.Join(" | ", report.HiddenStops));
        Assert.Empty(report.HiddenStops);
        Assert.All(report.Findings, finding => Assert.Equal(AndroidReachOutcome.Reached, finding.SwipeOutcome));
        var summary = AndroidInvestigationSummary.Build(proposals, matching, report, null);
        Assert.DoesNotContain(summary.NeedsReview, group => group.Method == AndroidInvestigationSummary.HiddenGroup);

        AndroidTreeNode[] Nodes(int? focusedIndex = null, bool accessibility = false) => new[] { root }.Concat(order)
            .Select(node => (focusedIndex is { } index && index == blankFor && node != root ?
                    node with { VisibleToUser = false, Bounds = node.Bounds with { Top = node.Bounds.Top + 500, Bottom = node.Bounds.Bottom + 500 } } :
                    node) with
            {
                Parent = node == root ? null : 0,
                AccessibilityFocused = accessibility && node.Index == focusedIndex,
                Focused = !accessibility && node.Index == focusedIndex
            }).ToArray();
        void Focus(AndroidTreeNode target, string eventName, bool accessibility)
        {
            rig.Event(eventName, target, started);
            rig.Publish(++tree, nodes: Nodes(target.Index, accessibility), at: started + 70_000_000,
                accessibilityFocused: accessibility, layer: accessibility ? 2 : 0);
        }
    }

    /// <summary>
    /// Fix 3 of the aa515b3 phone run: a target matched on a pager's page that was shown at the start is reached by
    /// swipe and by Tab only once its page has gone off the screen. Each method reports it as reached only while not
    /// shown, with the input, event and tree, rather than as not reached, and the summary counts and words say so.
    /// </summary>
    [Fact]
    public async Task ATargetReachedOnlyWhileNotShownIsReportedSoForSwipeAndTab()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var title = Node(1, new(20, 100, 280, 140)) with { Text = "Dynamic fixture" };
        AndroidTreeNode Button(int index, string label, AndroidNodeBounds box) => Node(index, box) with
        {
            Text = label, Clickable = true, Focusable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/button_" + index
        };
        var see = Button(2, "See discount", new(20, 260, 140, 300));
        var previous = Button(3, "Previous offer", new(20, 330, 140, 370));
        var next = Button(4, "Next offer", new(160, 330, 280, 370));
        AndroidTreeNode[] order = [title, see, previous, next];
        AndroidTreeNode[] targets = [see, previous, next];
        var turned = false;
        int tree = 2, explored = 0, at = -1, tabbed = 0;
        long started = Started;
        rig.Publish(tree, nodes: Nodes());
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var proposals = targets.Select(target => Proposal(target.Text, target.Bounds)).ToArray();
        var matching = new AndroidProposalTreeReport("Fixture tree", targets.Select(Match).ToArray());
        var plan = AndroidProposalInputPlan.Build(start, proposals, matching);
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabbed < order.Length)
                {
                    Focus(order[tabbed], AndroidInteractionExploration.InputFocus, false);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            started += 2_000_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                var target = targets[explored++ % targets.Length];
                at = Array.IndexOf(order, target);
                Focus(target, AndroidTalkBackSignals.Focus, true);
                rig.Event(AndroidInteractionExploration.ExploreEnd, null, started);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", started));
        }, () => modes, _ =>
        {
            rig.Publish(++tree, nodes: Nodes(), layer: modes.Changes[^1] == "on" ? 2 : 0);
            rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, started, windowChanges: 0x90);
            return Task.CompletedTask;
        }, (right, _, _) =>
        {
            started += 2_000_000_000;
            // The page that holds See discount has gone off the screen by the time the swipes begin.
            turned = true;
            var to = at + (right ? 1 : -1);
            if (to >= 0 && to < order.Length)
            {
                Focus(order[at = to], AndroidTalkBackSignals.Focus, true);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var discount = report.Findings.Single(finding => finding.Item.Label.Contains("See discount", StringComparison.Ordinal));
        Assert.True(discount.SwipeOutcome == AndroidReachOutcome.ReachedHidden, report.Swipe + " | " + string.Join(" | ", discount.Swipe));
        Assert.Equal(AndroidReachOutcome.ReachedHidden, discount.TabOutcome);
        Assert.Contains(discount.Tab, line => line.StartsWith("Reached on Tab 1 only while Android reported it as not visible on screen; " +
            "input focus (event ", StringComparison.Ordinal));
        Assert.Contains(discount.Swipe, line => line.Contains("only while Android reported it as not visible on screen; accessibility focus",
            StringComparison.Ordinal));
        Assert.Equal("reached on Tab 1 only while Android reported it as not visible on screen", discount.TabReason);
        Assert.All(report.Findings.Where(finding => finding != discount), finding => Assert.Equal(AndroidReachOutcome.Reached, finding.TabOutcome));
        var summary = AndroidInvestigationSummary.Build(proposals, matching, report, null);
        Assert.Equal("Reached only while not shown", summary.Rows[0].Tab);
        Assert.Equal("Reached only while not shown", summary.Rows[0].Swipe);
        Assert.Contains($"{AndroidInvestigationSummary.TabMethod}: 2 of 3 reached, and 1 more reached only while Android reported it " +
            "as not visible on screen.", summary.Counts);
        Assert.Contains(summary.NeedsReview, group => group.Method == AndroidInvestigationSummary.TabMethod &&
            group.Targets.Any(line => line.Contains("reached only while not shown (reached on Tab 1 only while", StringComparison.Ordinal)));

        AndroidTreeNode[] Nodes(int? focusedIndex = null, bool accessibility = false) => new[] { root }.Concat(order)
            .Select(node => (turned && node == see ? node with { VisibleToUser = false, Bounds = new(-260, 260, -140, 300) } : node) with
            {
                AccessibilityFocused = accessibility && node.Index == focusedIndex,
                Focused = !accessibility && node.Index == focusedIndex
            }).ToArray();
        void Focus(AndroidTreeNode target, string eventName, bool accessibility)
        {
            rig.Event(eventName, turned && target == see ? see with { VisibleToUser = false, Bounds = new(-260, 260, -140, 300) } : target,
                started);
            rig.Publish(++tree, nodes: Nodes(target.Index, accessibility), at: started + 70_000_000,
                accessibilityFocused: accessibility, layer: accessibility ? 2 : 0);
        }
    }
}
