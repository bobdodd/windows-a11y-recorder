using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Content that moves by itself, as general cases: a pager whose visible page text keeps its place while the picture
/// round it moves, a modal window with a transparent inset over a screen Android does not list, and a focused node
/// that moves between Android's focus event and the next tree read.
/// </summary>
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>
    /// A pager's visible page text keeps its place and changes with the pages, while the picture round it, wider and
    /// taller than the text, changes at the same moments. The watch still reports the text and the picture as
    /// separate items, but they are one moving thing, so the screen is matched again with one area holding both; a
    /// carousel elsewhere, which changes at other moments and does not touch the pager, keeps its own area.
    /// </summary>
    [Fact]
    public async Task APagersTextAndThePictureRoundItAreOneMovingArea()
    {
        var screen = new FixtureRunScreen(pagesShareId: true);
        var service = screen.Rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(screen.Pause.Text, screen.Pause.Bounds)],
            new("Fixture tree", [Match(screen.Pause)]));
        var modes = new ModeRig();
        var testing = false;
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            testing = true;
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                screen.Phone + 10_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", screen.Phone + 5_000_000)));
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            screen.Advance(testing ? 250_000_000 : ++waits <= 7 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, null, TestContext.Current.CancellationToken);
        var watch = report.QuietWatch!;
        Assert.Contains(watch.Items, item => item.Bounds == FixtureRunScreen.PageText && item.Kind == AndroidSelfChangeKind.Text);
        Assert.Contains(watch.Items, item => item.Kind == AndroidSelfChangeKind.Picture);
        var pager = Assert.Single(watch.MovingAreas, area => AndroidInteractionInventory.Contains(area, FixtureRunScreen.PageText));
        Assert.True(AndroidInteractionInventory.Contains(pager, FixtureRunScreen.PagerBox));
        Assert.True(AndroidInteractionInventory.Contains(pager, FixtureRunScreen.Edge));
        Assert.Contains(FixtureRunScreen.CardBox, watch.MovingAreas);
        Assert.False(AndroidInteractionInventory.Contains(pager, FixtureRunScreen.CardBox));
    }

    /// <summary>
    /// A pager's page text, a thin strip across two rows of picture tiles, changes in the quiet watch with the page
    /// picture round it. The watch gives the text the tiles it overlaps, so the picture there is the text's, and the
    /// area left out of the picture check while the pager goes on changing is those tiles, not only the text's box:
    /// the page colour round the text changing while input is tested does not stop testing.
    /// </summary>
    [Fact]
    public async Task APagersTextKeepsThePictureTilesRoundItOutOfThePictureCheck()
    {
        var rig = new Rig();
        var pager = new AndroidNodeBounds(0, 172, 300, 406);
        var text = Node(1, new(0, 202, 300, 205)) with { Text = "Offer 1 of 3", ClassName = "android.widget.TextView" };
        var next = Node(2, new(100, 430, 200, 470)) with { Text = "Next offer", Clickable = true, ClassName = "android.widget.Button" };
        byte[][] pages = [[0, 105, 92], [120, 70, 20], [55, 71, 79]];
        long phone = Started - 50_000_000;
        ulong frame = 1;
        long tree = 2;
        var page = 0;
        AndroidTreeNode[] Nodes() => [Node(0, Viewport), text with { Text = $"Offer {page + 1} of 3" }, next];
        void Show()
        {
            var picture = Paint();
            Colour(picture, pager, pages[page][0], pages[page][1], pages[page][2]);
            Colour(picture, next.Bounds, 214, 214, 214);
            rig.Preview.Publish(1, ++frame, 300, 500, picture, phone);
        }
        void Turn()
        {
            page = (page + 1) % 3;
            phone += 1_000_000_000;
            Show();
            rig.Publish(++tree, nodes: Nodes(), at: phone);
            rig.Event(AndroidTalkBackSignals.ContentChanged, Nodes()[1], phone, contentChanges: 2);
            phone += 100_000_000;
            Show();
        }
        rig.Publish(tree, nodes: Nodes());
        Show();
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(next.Text, next.Bounds)], new("Fixture tree", [Match(next)]));
        var modes = new ModeRig { OnTab = Turn };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            var sent = phone + 10_000_000;
            Turn();
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", sent));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", phone + 5_000_000)));
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(300), async token =>
        {
            if (waits++ < 2)
            {
                Turn();
            }
            await Task.Delay(30, token);
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.Contains(report.QuietWatch!.Items, item => item.Kind == AndroidSelfChangeKind.Text);
        Assert.DoesNotContain("changed substantially", report.Status, StringComparison.Ordinal);
        Assert.Contains("Investigation finished", report.Status);
    }

    /// <summary>
    /// A modal window whose transparent edge below its content is thinner than half a picture tile, so the tiles there
    /// are centred outside the window: the screen beneath changes there while input is being tested. That strip is the
    /// screen beneath showing through, as wider edges are, so testing goes on and the summary says the edge was left out.
    /// </summary>
    [Fact]
    public async Task AModalWindowsThinTransparentEdgeShowsTheScreenBeneathDuringInput()
    {
        var rig = new Rig();
        var dialogBox = new AndroidNodeBounds(8, 297, 292, 397);
        var content = new AndroidNodeBounds(8, 297, 292, 390);
        var title = Node(1, new(20, 310, 280, 330)) with { Text = "Session ending" };
        var ok = Node(2, new(100, 350, 200, 380)) with
        {
            Text = "Continue", Clickable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/continue"
        };
        var dialog = App with
        {
            Bounds = dialogBox, Layer = 1, Focused = true, TransitionTimeMilliseconds = 1,
            Items = [Node(0, dialogBox), Node(3, content), title, ok]
        };
        rig.PublishWindows(2, [dialog]);
        var beneath = new AndroidNodeBounds(0, 380, 300, 430);
        long phone = Started - 50_000_000;
        ulong frame = 1;
        var slide = 0;
        byte[][] shades = [[30, 90, 170], [40, 125, 50], [105, 30, 155], [160, 60, 30]];
        void Show()
        {
            var shade = shades[slide % 4];
            var picture = Paint();
            Colour(picture, beneath, shade[0], shade[1], shade[2]);
            Colour(picture, content, 230, 230, 230);
            Colour(picture, ok.Bounds, 0, 90, 160);
            rig.Preview.Publish(1, ++frame, 300, 500, picture, phone);
        }
        Show();
        phone += 500_000_000;
        Show();
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(ok.Text, ok.Bounds)], new("Fixture tree", [Match(ok)]));
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, kind, _) =>
            {
                // The screen beneath moves to its next slide while each input is sent.
                slide++;
                phone += 200_000_000;
                Show();
                return Task.FromResult(new CompanionNavigationReply(1,
                    kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", phone + 10_000_000));
            },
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
        Assert.Contains("edge round its content", report.QuietWatch!.Summary);
    }

    /// <summary>
    /// A modal window that does not cover the display, with a transparent inset round its content, while Android lists
    /// no window behind it: the picture changing in the inset is the screen beneath showing through, not a moving item
    /// of the modal window.
    /// </summary>
    [Fact]
    public async Task AModalWindowsTransparentInsetShowsTheScreenBeneathWhenNoWindowBehindIsListed()
    {
        var rig = new Rig();
        var dialogBox = new AndroidNodeBounds(8, 205, 292, 400);
        var content = new AndroidNodeBounds(12, 213, 288, 400);
        var title = Node(1, new(20, 230, 280, 260)) with { Text = "Session ending" };
        var ok = Node(2, new(100, 350, 200, 380)) with
        {
            Text = "Continue", Clickable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/continue"
        };
        var dialog = App with
        {
            Bounds = dialogBox, Layer = 1, Focused = true, TransitionTimeMilliseconds = 1,
            Items = [Node(0, dialogBox), Node(3, content), title, ok]
        };
        rig.PublishWindows(2, [dialog]);
        var beneath = new AndroidNodeBounds(11, 156, 289, 234);
        long phone = Started - 50_000_000;
        ulong frame = 1;
        byte[][] shades = [[30, 90, 170], [40, 125, 50], [105, 30, 155], [160, 60, 30]];
        void Show()
        {
            var shade = shades[(int)(phone / 2_000_000_000 % 4)];
            var picture = Paint();
            Colour(picture, beneath, shade[0], shade[1], shade[2]);
            Colour(picture, content, 230, 230, 230);
            Colour(picture, ok.Bounds, 0, 90, 160);
            rig.Preview.Publish(1, ++frame, 300, 500, picture, phone);
        }
        Show();
        phone += 500_000_000;
        Show();
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        Assert.Equal(App.Id, start.App.Window.Id);
        Assert.Single(start.Tree.Windows);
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
        Assert.Empty(watch.MovingAreas);
        Assert.Contains("this window does not cover the screen", watch.Summary);
        Assert.DoesNotContain(report.Findings[0].DirectTouch, line => line.Contains("picture changed", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A list's scrollbar shows as the list scrolls, just before the quiet watch, and fades during it. The strip it is drawn
    /// in changed only after Android reported the list scrolled, so it is not content that changes by itself: no moving
    /// item is made of it, and the summary says why, with what is observed and what is inferred.
    /// </summary>
    [Fact]
    public async Task AScrollbarThatFadesAfterTheListScrolledIsNotContentThatChangesByItself()
    {
        var rig = new Rig();
        var listBox = new AndroidNodeBounds(0, 60, 300, 440);
        var list = Node(1, listBox) with
        {
            Parent = 0, ClassName = "android.widget.ListView", Scrollable = true,
            Actions = [new AndroidNodeAction(AndroidScrollContainers.ScrollForwardId, null)]
        };
        var ok = Node(2, new(100, 450, 200, 490)) with
        {
            Parent = 0, Text = "Continue", Clickable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/continue"
        };
        rig.PublishWindows(2, [App with { Items = [Node(0, Viewport), list, ok] }]);
        var bar = new AndroidNodeBounds(290, 100, 300, 300);
        long phone = Started - 50_000_000;
        ulong frame = 1;
        void Show(bool shown)
        {
            var picture = Paint();
            if (shown)
            {
                Colour(picture, bar, 120, 120, 120);
            }
            rig.Preview.Publish(1, ++frame, 300, 500, picture, phone);
        }
        Show(false);
        phone += 500_000_000;
        // The list scrolls: its bar shows, and Android's scroll event comes 30 ms later.
        Show(true);
        rig.Event("TYPE_VIEW_SCROLLED", list, phone + 30_000_000 - 61_000_000, itemCount: 20, toIndex: 7);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(ok.Text, ok.Bounds)], new("Fixture tree", [Match(ok)]));
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
                kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", phone + 10_000_000)),
            () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", phone + 5_000_000)));
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            phone += 500_000_000;
            // The bar fades 1.5 s after it showed, with no scroll of its own.
            Show(++waits < 3);
            await Task.Delay(15, token);
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        var watch = report.QuietWatch!;
        Assert.DoesNotContain(watch.Items, item => item.Kind == AndroidSelfChangeKind.Picture);
        Assert.Contains("taken to be the list's scrollbar showing and fading, not content changing by itself", watch.Summary);
        Assert.Contains("(observation from the picture and the events; that it is the scrollbar is inference)", watch.Summary);
    }

    /// <summary>
    /// A button on content that keeps moving while TalkBack or input focus is on it: each focus event names the button
    /// where it was, and the next tree read has it a little further on. It is the same stop, the only node with its
    /// window, class, resource name and text, so swipes, Explore by Touch and Tab reach it and the passes go on past it;
    /// the evidence says it was matched that way.
    /// </summary>
    [Fact]
    public async Task AFocusedNodeThatMovesBeforeTheTreeIsReadIsStillTheStop()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var title = Node(1, new(20, 100, 280, 140)) with { Text = "Offers" };
        AndroidTreeNode Button(int index, string label, AndroidNodeBounds box) => Node(index, box) with
        {
            Text = label, Clickable = true, Focusable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/button_" + index
        };
        var see = Button(2, "See delivery", new(60, 260, 200, 300));
        var previous = Button(3, "Previous offer", new(20, 330, 140, 370));
        var next = Button(4, "Next offer", new(160, 330, 280, 370));
        AndroidTreeNode[] nodes = [root, title, see, previous, next];
        AndroidTreeNode[] order = [title, see, previous, next];
        AndroidTreeNode[] targets = [see, previous, next];
        int tree = 2, explored = 0, at = -1, tabbed = 0, shift = 0;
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
            rig.Publish(++tree, nodes: Moved(), layer: modes.Changes[^1] == "on" ? 2 : 0);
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
        Assert.All(report.Findings, finding => Assert.Equal(AndroidReachOutcome.Reached, finding.ExploreOutcome));
        var moving = report.Findings.Single(finding => finding.Item.Label.Contains("See delivery", StringComparison.Ordinal));
        Assert.Contains(moving.Swipe, line => line.Contains("moved between the focus event and the tree read", StringComparison.Ordinal));
        Assert.Contains(moving.Tab, line => line.Contains("moved between the focus event and the tree read", StringComparison.Ordinal));
        Assert.Empty(report.HiddenStops);

        AndroidTreeNode Shifted(AndroidTreeNode node, int by) => node.Index != see.Index ? node :
            node with { Bounds = new(see.Bounds.Left + by, see.Bounds.Top, see.Bounds.Right + by, see.Bounds.Bottom) };
        AndroidTreeNode[] Moved(int? focusedIndex = null, bool accessibility = false) => nodes.Select(node => Shifted(node, shift) with
        {
            AccessibilityFocused = accessibility && node.Index == focusedIndex,
            Focused = !accessibility && node.Index == focusedIndex
        }).ToArray();
        void Focus(AndroidTreeNode target, string eventName, bool accessibility)
        {
            // The content moves on 3 px for every read: the event has the button where it was, the tree where it is now.
            shift += 3;
            rig.Event(eventName, Shifted(target, shift), started);
            shift += 3;
            rig.Publish(++tree, nodes: Moved(target.Index, accessibility), at: started + 70_000_000,
                accessibilityFocused: accessibility, layer: accessibility ? 2 : 0);
        }
    }
    /// <summary>
    /// A screen investigated again from the start after a window interrupted it, while its pager shows another page
    /// than the one the model saw: the button the model found is now on a page off the screen, and another page's
    /// button of the same kind is at its place. That button is not taken for it; the recorder waits, with no input, for
    /// a tree in which the model's button is shown again and has stopped sliding in, at the same place in two reads in
    /// a row, and starts from that tree, and the match's summary says so.
    /// </summary>
    [Fact]
    public async Task AProposalOnAPageNotShownWhenMatchedAgainWaitsForItsPage()
    {
        var rig = new Rig();
        var place = new AndroidNodeBounds(60, 260, 240, 300);
        var away = new AndroidNodeBounds(-250, 260, -70, 300);
        var moving = new AndroidNodeBounds(140, 260, 320, 300);
        AndroidTreeNode PageButton(int index, string label, bool shown, bool sliding = false) =>
            Node(index, !shown ? away : sliding ? moving : place) with
        {
            Text = label, Clickable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/page_button",
            VisibleToUser = shown
        };
        var pause = Node(3, new(100, 400, 200, 440)) with { Text = "Pause slides", Clickable = true, ClassName = "android.widget.Button" };
        AndroidTreeNode[] Page(int shown, bool sliding = false) =>
            [Node(0, Viewport), PageButton(1, "See delivery", shown == 1), PageButton(2, "See discount", shown == 3, sliding), pause];
        long phone = Started;
        ulong frame = 1;
        var tree = 2;
        void Show(int page, bool sliding = false)
        {
            rig.Publish(++tree, nodes: Page(page, sliding));
            rig.Preview.Publish(1, ++frame, 300, 500, Paint(), phone);
        }
        Show(3);
        var service = rig.Service(() => throw new InvalidOperationException());
        var first = service.Capture()!;
        var described = AndroidInteractionInventory.Describe(first.App, includeWithoutActions: true, redactPasswords: false);
        AndroidProposalTreeMatch Matched(AndroidInteractionCandidate item) => new(AndroidProposalTreeMatchKind.Matched, [new(item, item.Boxes[0])]);
        var earlier = new AndroidProposalTreeReport("Earlier", [Matched(described.Single(item => item.Label == "See discount")),
            Matched(described.Single(item => item.Label == "Pause slides"))]);
        AndroidVisionProposal[] proposals = [Proposal("See discount", place), Proposal("Pause slides", pause.Bounds)];
        Task<AndroidProposalTreeReport?> Rematch(AndroidInteractionSnapshot snapshot, IReadOnlyList<AndroidVisionProposal> asked, CancellationToken _)
        {
            var items = AndroidInteractionInventory.Describe(snapshot.App, includeWithoutActions: true, redactPasswords: false);
            return Task.FromResult<AndroidProposalTreeReport?>(new($"Tree {snapshot.App.Items!.SnapshotIndex}.", asked
                .Select(proposal => items.SingleOrDefault(item => item.Label == proposal.Label) is { } item ? Matched(item) : NoMatch).ToArray()));
        }

        // When matched again, the pager shows page 1: its button is at the place the model's button was.
        Show(1);
        var current = service.Capture()!;
        var now = (await Rematch(current, proposals, TestContext.Current.CancellationToken))!;
        var kept = AndroidProposalTreeMatching.KeepPlaces(earlier, now, current);
        Assert.NotEqual(AndroidProposalTreeMatchKind.Matched, kept.Matches[0].Kind);
        Assert.Equal([0], AndroidProposalTreeMatching.NotShown(earlier, kept, current));

        // The pager turns to page 3 on the third wait: the first tree read then catches its button still sliding in, and
        // it stops at its place on the fourth, which the fifth confirms.
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), token =>
        {
            phone += 1_000_000_000;
            Show(++waits >= 3 ? 3 : 1, sliding: waits == 3);
            return Task.CompletedTask;
        });
        var (shown, again) = await service.RematchShownAsync(current, earlier, proposals, Rematch, null, TestContext.Current.CancellationToken);
        Assert.Equal(AndroidProposalTreeMatchKind.Matched, again!.Matches[0].Kind);
        Assert.Equal("See discount", again.Matches[0].Candidates[0].Item.Label);
        Assert.True(shown.App.Items!.SnapshotIndex > current.App.Items!.SnapshotIndex);
        Assert.Contains("only on items Android reported as not visible on screen", again.Summary);
        Assert.Equal(place, again.Matches[0].Candidates[0].Item.Boxes[0]);
        Assert.Contains("The recorder waited 5.0 s, with no input, for it to be shown and to stop moving, and matched the screen " +
            "again then.", again.Summary);
    }

    /// <summary>
    /// A pager turns its page while TalkBack's focus is on the page's text: the focused text is then off the screen,
    /// Android reports it as not visible, and the next swipe moves focus nowhere, with no focus event, as TalkBack on the
    /// phone could not find where to go on from. The swipe pass puts the focus back on the latest stop still shown, by
    /// Explore by Touch, and goes on in the same direction past the stops already reached, so the items before the pager
    /// are reached by swipe; the summary says what happened, and the touch credits no item.
    /// </summary>
    [Fact]
    public async Task SwipesGoOnWhenAPagerTakesTalkBacksFocusOffTheScreen()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        AndroidTreeNode Button(int index, string label, AndroidNodeBounds box) => Node(index, box) with
        {
            Text = label, Clickable = true, Focusable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/button_" + index
        };
        AndroidTreeNode Page(int index, string label) => Node(index, new(20, 200, 280, 230)) with
        {
            Text = label, ClassName = "android.widget.TextView", ViewId = "fixture:id/page_text"
        };
        var title = Node(1, new(20, 60, 280, 90)) with { Text = "Offers", ClassName = "android.widget.TextView" };
        var notice = Button(2, "Show notice", new(20, 120, 280, 160));
        var pageOne = Page(3, "Offer 1 of 3");
        var pageThree = Page(4, "Offer 3 of 3");
        var previous = Button(5, "Previous offer", new(20, 330, 140, 370));
        var next = Button(6, "Next offer", new(160, 330, 280, 370));
        AndroidTreeNode[] sequence = [title, notice, pageOne, pageThree, previous, next];
        AndroidTreeNode[] targets = [notice, previous, next];
        var turned = false;
        int tree = 2, at = -1, tabbed = 0;
        long started = Started;
        rig.Publish(tree, nodes: Nodes());
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var proposals = targets.Select(target => Proposal(target.Text, target.Bounds)).ToArray();
        var matching = new AndroidProposalTreeReport("Fixture tree", targets.Select(Match).ToArray());
        var plan = AndroidProposalInputPlan.Build(start, proposals, matching);
        var shownOrder = () => sequence.Where(Shown).ToArray();
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                var order = shownOrder();
                if (++tabbed < order.Length)
                {
                    Focus(order[tabbed], AndroidInteractionExploration.InputFocus, false);
                }
            }
        };
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            started += 2_000_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                if (shownOrder().FirstOrDefault(node => AndroidInteractionInventory.Contains(node.Bounds,
                    new(point.X, point.Y, point.X + 1, point.Y + 1))) is { } touched)
                {
                    Focus(touched, AndroidTalkBackSignals.Focus, true);
                }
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
            if (at >= 0 && sequence[at] == pageThree && !turned)
            {
                // The pager turns to page 1 while focus is on page 3's text: no focus event follows, as on the phone.
                turned = true;
                rig.Publish(++tree, nodes: Nodes(pageThree.Index, true), at: started + 70_000_000, accessibilityFocused: true, layer: 2);
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
            }
            if (at >= 0 && !Shown(sequence[at]))
            {
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
            }
            var order = shownOrder();
            var from = Array.IndexOf(order, sequence[at]);
            var to = from + (right ? 1 : -1);
            if (to >= 0 && to < order.Length)
            {
                Focus(order[to], AndroidTalkBackSignals.Focus, true);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.True(report.Findings.All(finding => finding.SwipeOutcome == AndroidReachOutcome.Reached), report.Status + " | " + report.Swipe);
        Assert.Contains("which Android reported as not visible on screen, and the swipe moved it nowhere", report.Swipe);
        Assert.Contains("put the focus back on", report.Swipe);
        var shownNotice = report.Findings.Single(finding => finding.Item.Label.Contains("Show notice", StringComparison.Ordinal));
        Assert.DoesNotContain(shownNotice.Swipe, line => line.Contains("Explore", StringComparison.Ordinal));

        bool Shown(AndroidTreeNode node) => node != (turned ? pageThree : pageOne);
        AndroidTreeNode[] Nodes(int? focusedIndex = null, bool accessibility = false) => new[] { root }.Concat(sequence)
            .Select(node => (Shown(node) ? node : node with { VisibleToUser = false, Bounds = new(-260, 200, 0, 230) }) with
            {
                AccessibilityFocused = accessibility && node.Index == focusedIndex,
                Focused = !accessibility && node.Index == focusedIndex
            }).ToArray();
        void Focus(AndroidTreeNode target, string eventName, bool accessibility)
        {
            if (accessibility)
            {
                at = Array.IndexOf(sequence, target);
            }
            rig.Event(eventName, target, started);
            rig.Publish(++tree, nodes: Nodes(target.Index, accessibility), at: started + 70_000_000,
                accessibilityFocused: accessibility, layer: accessibility ? 2 : 0);
        }
    }

    /// <summary>
    /// A pager turns its page each time a swipe leaves TalkBack's focus on the page's text, twice, so the left swipes
    /// lose the focus twice and putting it back a second time would only start them again from the same stop. They
    /// end there, and the recorder swipes right from the start of the screen instead: the items before the pager are
    /// reached by swipe, the sweep meets a stop the left swipes reached, and the touch that started it credits nothing.
    /// </summary>
    [Fact]
    public async Task SwipesSweepFromTheOtherEndWhenMovingContentBlocksThemTwiceAtTheSameStop()
    {
        var report = await PagerThatTurnsUnderTheFocusAsync(turns: 2, titleAnswersTouch: true);
        Assert.True(report.Findings.All(finding => finding.SwipeOutcome == AndroidReachOutcome.Reached), report.Status + " | " + report.Swipe);
        Assert.Contains("would only have started the left swipes again", report.Swipe);
        Assert.Contains("a stop the earlier swipes had reached", report.Swipe);
        Assert.Contains("covered the screen from both sides", report.Swipe);
        Assert.Contains("went on from there to the starting TalkBack focus", report.Swipe);
        Assert.DoesNotContain("not tested by swipe", report.Swipe);
        var notice = report.Findings.Single(finding => finding.Item.Label.Contains("Show notice", StringComparison.Ordinal));
        Assert.Contains(notice.Swipe, line => line.Contains("sweep from the start of the screen", StringComparison.Ordinal));
        Assert.DoesNotContain(notice.Swipe, line => line.Contains("Explore", StringComparison.Ordinal));
    }

    /// <summary>
    /// As above, but TalkBack goes on from one end of its order to the other, as on the phone: the left swipes last
    /// moved the focus nowhere when it was off the screen, so the first left swipe of the sweep from the title goes on
    /// to the last stop, which the left swipes had reached. The sweep does not go round the screen from there: it puts
    /// the focus back on the title by touch and swipes right, so the items before the pager are still reached by
    /// swipe, the stop gone on to is not credited to the left swipe, and the title is reached by one swipe back to it.
    /// </summary>
    [Fact]
    public async Task TheSweepFromTheOtherEndTurnsBackWhenTalkBackGoesOnToTheOtherEnd()
    {
        var report = await PagerThatTurnsUnderTheFocusAsync(turns: 2, titleAnswersTouch: true, wraps: true);
        Assert.True(report.Findings.All(finding => finding.SwipeOutcome == AndroidReachOutcome.Reached), report.Status + " | " + report.Swipe);
        Assert.Contains("as when TalkBack goes on from one end of its order to the other, put the focus back on", report.Swipe);
        Assert.Contains("covered the screen from both sides", report.Swipe);
        Assert.DoesNotContain("not tested by swipe", report.Swipe);
        var notice = report.Findings.Single(finding => finding.Item.Label.Contains("Show notice", StringComparison.Ordinal));
        Assert.Contains(notice.Swipe, line => line.Contains("swipe right of the sweep from the start of the screen", StringComparison.Ordinal));
        var next = report.Findings.Single(finding => finding.Item.Label.Contains("Next offer", StringComparison.Ordinal));
        Assert.DoesNotContain(next.Swipe, line => line.Contains("swipe left of the sweep", StringComparison.Ordinal));
        Assert.Contains("(7 swipes, 5 focus stops, 3 matched to reported items)", report.Swipe);
    }

    /// <summary>
    /// As above, but the touch that would start the sweep from the other end gives TalkBack's focus to nothing, so the
    /// swipes never covered the items before the pager: a target there is not tested by swipe, with the reason, rather
    /// than not reached, and the summary says so.
    /// </summary>
    [Fact]
    public async Task ATargetTheSwipesCouldNotGetToPastMovingContentIsNotTestedBySwipe()
    {
        var report = await PagerThatTurnsUnderTheFocusAsync(turns: 2, titleAnswersTouch: false);
        var notice = report.Findings.Single(finding => finding.Item.Label.Contains("Show notice", StringComparison.Ordinal));
        Assert.Equal(AndroidReachOutcome.NotRun, notice.SwipeOutcome);
        Assert.Equal(AndroidInteractionExploration.SwipeGapReason, notice.SwipeReason);
        Assert.Contains("did not verifiably put TalkBack's focus there", report.Swipe);
        Assert.Contains("listed as not tested by swipe, not as not reached", report.Swipe);
        var previous = report.Findings.Single(finding => finding.Item.Label.Contains("Previous offer", StringComparison.Ordinal));
        Assert.Equal(AndroidReachOutcome.Reached, previous.SwipeOutcome);
    }

    /// <summary>
    /// An item counts as moving only when most of it lies inside an area that changes by itself, so a button that the
    /// area overlaps by a few pixels can still be used to put TalkBack's focus back on screen.
    /// </summary>
    [Fact]
    public void AnItemTouchingAMovingAreaByAFewPixelsIsNotMoving()
    {
        AndroidNodeBounds[] areas = [new(0, 1352, 1080, 1502)];
        Assert.False(AndroidInteractionExploration.MostlyInside(areas, new(40, 1497, 520, 1640)));
        Assert.True(AndroidInteractionExploration.MostlyInside(areas, new(40, 1380, 1040, 1470)));
        Assert.True(AndroidInteractionExploration.MostlyInside(areas, new(40, 1400, 520, 1550)));
        Assert.False(AndroidInteractionExploration.MostlyInside([], new(40, 1400, 520, 1550)));
    }

    /// <summary>
    /// A title, a notice button, a pager whose page text TalkBack reads, and previous and next buttons, in TalkBack's
    /// order. Each time a swipe is sent while TalkBack's focus is on the shown page's text, up to
    /// <paramref name="turns"/> times, the pager turns: the focused text goes off the screen with no focus event and the
    /// next page's text is shown. When <paramref name="titleAnswersTouch"/> is false, Explore by Touch on the title gives
    /// the focus to nothing. When <paramref name="wraps"/> is true, a swipe that moves the focus nowhere, at an end of
    /// the order or with the focus off the screen, is followed by one in the same direction that goes on to the other
    /// end of the order, as TalkBack on the phone does after reporting an end.
    /// </summary>
    private static async Task<AndroidInvestigationReport> PagerThatTurnsUnderTheFocusAsync(int turns, bool titleAnswersTouch,
        bool wraps = false)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        AndroidTreeNode Button(int index, string label, AndroidNodeBounds box) => Node(index, box) with
        {
            Text = label, Clickable = true, Focusable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/button_" + index
        };
        AndroidTreeNode Page(int index, string label) => Node(index, new(20, 200, 280, 230)) with
        {
            Text = label, ClassName = "android.widget.TextView", ViewId = "fixture:id/page_text"
        };
        var title = Node(1, new(20, 60, 280, 90)) with { Text = "Offers", ClassName = "android.widget.TextView" };
        var notice = Button(2, "Show notice", new(20, 120, 280, 160));
        AndroidTreeNode[] pages = [Page(3, "Offer 1 of 3"), Page(4, "Offer 2 of 3"), Page(5, "Offer 3 of 3")];
        var previous = Button(6, "Previous offer", new(20, 330, 140, 370));
        var next = Button(7, "Next offer", new(160, 330, 280, 370));
        AndroidTreeNode[] sequence = [title, notice, .. pages, previous, next];
        AndroidTreeNode[] targets = [notice, previous, next];
        var page = 0;
        int tree = 2, at = -1, tabbed = 0;
        bool? edge = null;
        long started = Started;
        rig.Publish(tree, nodes: Nodes());
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var proposals = targets.Select(target => Proposal(target.Text, target.Bounds)).ToArray();
        var matching = new AndroidProposalTreeReport("Fixture tree", targets.Select(Match).ToArray());
        var plan = AndroidProposalInputPlan.Build(start, proposals, matching);
        var shownOrder = () => sequence.Where(Shown).ToArray();
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                var order = shownOrder();
                if (++tabbed < order.Length)
                {
                    Focus(order[tabbed], AndroidInteractionExploration.InputFocus, false);
                }
            }
        };
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            started += 2_000_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                if (shownOrder().FirstOrDefault(node => AndroidInteractionInventory.Contains(node.Bounds,
                    new(point.X, point.Y, point.X + 1, point.Y + 1))) is { } touched && (titleAnswersTouch || touched != title))
                {
                    Focus(touched, AndroidTalkBackSignals.Focus, true);
                }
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
            if (at >= 0 && sequence[at] == pages[page] && page < turns)
            {
                // The pager turns while focus is on the shown page's text: no focus event follows, as on the phone.
                var focused = pages[page].Index;
                page++;
                rig.Publish(++tree, nodes: Nodes(focused, true), at: started + 70_000_000, accessibilityFocused: true, layer: 2);
                // TalkBack finds nowhere to go on to and reports an end, as its log on the phone shows.
                edge = right;
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
            }
            var order = shownOrder();
            if (at >= 0 && !Shown(sequence[at]))
            {
                // TalkBack reports an end here too; a touch does not clear it.
                edge = right;
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
            }
            var from = Array.IndexOf(order, sequence[at]);
            var to = from + (right ? 1 : -1);
            if (to >= 0 && to < order.Length)
            {
                Focus(order[to], AndroidTalkBackSignals.Focus, true);
                edge = null;
            }
            else if (wraps && edge == right)
            {
                Focus(order[right ? 0 : ^1], AndroidTalkBackSignals.Focus, true);
                edge = null;
            }
            else
            {
                edge = right;
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });

        return await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        bool Shown(AndroidTreeNode node) => !pages.Contains(node) || node == pages[page];
        AndroidTreeNode[] Nodes(int? focusedIndex = null, bool accessibility = false) => new[] { root }.Concat(sequence)
            .Select(node => (Shown(node) ? node : node with { VisibleToUser = false, Bounds = new(-260, 200, 0, 230) }) with
            {
                AccessibilityFocused = accessibility && node.Index == focusedIndex,
                Focused = !accessibility && node.Index == focusedIndex
            }).ToArray();
        void Focus(AndroidTreeNode target, string eventName, bool accessibility)
        {
            if (accessibility)
            {
                at = Array.IndexOf(sequence, target);
            }
            rig.Event(eventName, target, started);
            rig.Publish(++tree, nodes: Nodes(target.Index, accessibility), at: started + 70_000_000,
                accessibilityFocused: accessibility, layer: accessibility ? 2 : 0);
        }
    }

    /// <summary>
    /// A button that is on one slide of a carousel only: Explore by Touch tests it once its slide is shown again, and
    /// the slide then moves on, so the swipe pass goes by while another slide is shown and does not reach it. After the
    /// pass, the recorder waits for its slide, puts TalkBack's focus on it by touch, swipes left once and right once, and
    /// the right swipe brings the focus back to it: it is reached by swipe, and its result says how.
    /// </summary>
    [Fact]
    public async Task ATargetOnASlideTheSwipesWentByIsSwipedToWhenItsSlideIsShownAgain()
    {
        var screen = new FixtureRunScreen(slideButton: true);
        var service = screen.Rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        Assert.True(screen.EventsShown);
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(screen.Events.Text, screen.Events.Bounds),
            Proposal(screen.Pause.Text, screen.Pause.Bounds)], new("Fixture tree", [Match(screen.Events), Match(screen.Pause)]));
        var modes = new ModeRig();
        var waiting = false;
        var movedOn = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            screen.Phone += 1_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                screen.Rig.Event(AndroidInteractionExploration.ExploreStart, null, screen.Phone + 10_000_000);
                if (screen.SwipeOrder().FirstOrDefault(node => AndroidInteractionInventory.Contains(node.Bounds,
                    new(point.X, point.Y, point.X + 1, point.Y + 1)) && node.Clickable) is { } touched)
                {
                    screen.FocusOn(touched);
                }
                screen.Rig.Event(AndroidInteractionExploration.ExploreEnd, null, screen.Phone + 30_000_000);
                if (waiting && !movedOn)
                {
                    // The carousel moves on from the button's slide once Explore by Touch has tested it.
                    waiting = false;
                    movedOn = true;
                    screen.Advance(2_000_000_000);
                }
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                screen.Tap(point);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                screen.Phone + 5_000_000));
        }, () => modes, _ => Task.CompletedTask, (right, _, _) =>
        {
            screen.Phone += 1_000_000;
            var started = screen.Phone + 5_000_000;
            var order = screen.SwipeOrder();
            var from = Array.FindIndex(order, node => node.Index == screen.Focus);
            var to = from + (right ? 1 : -1);
            if (from >= 0 && to >= 0 && to < order.Length)
            {
                screen.FocusOn(order[to]);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            screen.Advance(waiting ? 250_000_000 : modes.Changes.Count == 0 && ++waits <= 7 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });
        var progress = new SynchronousProgress(message => waiting |= message.StartsWith("Waiting up to ", StringComparison.Ordinal));

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, progress, TestContext.Current.CancellationToken);

        var events = report.Findings.Single(finding => finding.Item.Label.Contains("See events", StringComparison.Ordinal));
        Assert.True(events.SwipeOutcome == AndroidReachOutcome.Reached, report.Swipe + " | " + string.Join(" | ", events.Swipe));
        Assert.Contains(events.Swipe, line => line.StartsWith("Checked again by swipe after the pass: ", StringComparison.Ordinal) &&
            line.Contains(", and a swipe right moved it back to the matched Android node, so the check's swipe right reached it; ", StringComparison.Ordinal) &&
            line.Contains("Checked again by swipe after the pass: the recorder waited ", StringComparison.Ordinal) &&
            line.Contains("The touch and the left swipe are not counted as reaching it", StringComparison.Ordinal));
        Assert.Contains("checked again once shown: 1 reached by swipe", report.Swipe);
        var pause = report.Findings.Single(finding => finding.Item.Label.Contains("Pause slides", StringComparison.Ordinal));
        Assert.DoesNotContain(pause.Swipe, line => line.Contains("Checked again", StringComparison.Ordinal));
    }

    /// <summary>
    /// Run 130522: the only target is on a slide, and Explore by Touch tests it once its slide is shown again; the slide
    /// then moves on and takes TalkBack's focus with it, so the swipe pass has no starting focus and no target shown to
    /// touch for one. The recorder waits with no input for the target's slide, touches the target to put the focus on it
    /// and swipes from there, rather than giving up the pass.
    /// </summary>
    [Fact]
    public async Task WhenNoTargetIsShownForTheSwipesStartTheRecorderWaitsForItsSlideAndTouchesIt()
    {
        var screen = new FixtureRunScreen(slideButton: true);
        var service = screen.Rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(screen.Events.Text, screen.Events.Bounds)],
            new("Fixture tree", [Match(screen.Events)]));
        var modes = new ModeRig();
        var waiting = false;
        var movedOn = false;
        var touches = 0;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            screen.Phone += 1_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                touches++;
                screen.Rig.Event(AndroidInteractionExploration.ExploreStart, null, screen.Phone + 10_000_000);
                if (screen.SwipeOrder().FirstOrDefault(node => AndroidInteractionInventory.Contains(node.Bounds,
                    new(point.X, point.Y, point.X + 1, point.Y + 1)) && node.Clickable) is { } touched)
                {
                    screen.FocusOn(touched);
                }
                screen.Rig.Event(AndroidInteractionExploration.ExploreEnd, null, screen.Phone + 30_000_000);
                if (waiting && !movedOn)
                {
                    // The carousel moves on from the button's slide once Explore by Touch has tested it.
                    waiting = false;
                    movedOn = true;
                    screen.Advance(2_000_000_000);
                }
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                screen.Tap(point);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                screen.Phone + 5_000_000));
        }, () => modes, _ => Task.CompletedTask, (right, _, _) =>
        {
            screen.Phone += 1_000_000;
            var started = screen.Phone + 5_000_000;
            var order = screen.SwipeOrder();
            var from = Array.FindIndex(order, node => node.Index == screen.Focus);
            var to = from + (right ? 1 : -1);
            if (from >= 0 && to >= 0 && to < order.Length)
            {
                screen.FocusOn(order[to]);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            screen.Advance(waiting ? 250_000_000 : modes.Changes.Count == 0 && ++waits <= 7 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });
        var progress = new SynchronousProgress(message => waiting |= message.StartsWith("Waiting up to ", StringComparison.Ordinal));

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, progress, TestContext.Current.CancellationToken);

        var events = report.Findings.Single();
        var status = report.Swipe + " | " + string.Join(" | ", events.Swipe);
        Assert.True(movedOn, status);
        Assert.False(report.Swipe.StartsWith("Unavailable", StringComparison.Ordinal), status);
        Assert.True(report.Swipe.Contains("There was no single starting TalkBack focus in the app, so the recorder put it on \"See events\" " +
            "by Explore by Touch at ", StringComparison.Ordinal) && report.Swipe.Contains(" before the first swipe once the recorder had " +
            "waited ", StringComparison.Ordinal) && report.Swipe.Contains(", with no input, for the slide or page that holds ", StringComparison.Ordinal),
            status);
        // Once by the Explore pass and once for the swipes' start.
        Assert.True(touches >= 2, status);
    }

    /// <summary>
    /// Run 130522: Explore by Touch put TalkBack's focus on a button on a carousel's slide, and the tree then showed it
    /// focused at the touched point, but the slide began to slide away within a second, before the usual settle time
    /// ended, and the read after it found the button off the point. Inside an area that moves by itself, the touch's
    /// result is read as soon as a tree shows it, so the button is reached.
    /// </summary>
    [Fact]
    public async Task ATouchOnASlideIsReadBeforeTheSlideMovesTheFocusedButtonOffThePoint()
    {
        var screen = new FixtureRunScreen(slideButton: true);
        var touched = false;
        var slid = 0;
        var service = screen.Rig.Service(() => throw new InvalidOperationException(), _ =>
        {
            // The usual settle time: the slide starts to move away 0.9 s after the touch.
            if (touched)
            {
                touched = false;
                slid++;
                screen.SlideEventsAway(900_000_000, -150);
            }
            return Task.CompletedTask;
        });
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(screen.Events.Text, screen.Events.Bounds),
            Proposal(screen.Pause.Text, screen.Pause.Bounds)], new("Fixture tree", [Match(screen.Events), Match(screen.Pause)]));
        var modes = new ModeRig();
        var waiting = false;
        var explored = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            screen.Phone += 1_000_000;
            touched = false;
            if (kind == AndroidInvestigationInput.Explore)
            {
                screen.Rig.Event(AndroidInteractionExploration.ExploreStart, null, screen.Phone + 10_000_000);
                if (screen.SwipeOrder().FirstOrDefault(node => AndroidInteractionInventory.Contains(node.Bounds,
                    new(point.X, point.Y, point.X + 1, point.Y + 1)) && node.Clickable) is { } hit)
                {
                    screen.FocusOn(hit);
                    touched = !explored && hit.Index == screen.Events.Index;
                    explored |= touched;
                }
                screen.Rig.Event(AndroidInteractionExploration.ExploreEnd, null, screen.Phone + 30_000_000);
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                screen.Tap(point);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                screen.Phone + 5_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", screen.Phone + 5_000_000)));
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            screen.Advance(waiting ? 250_000_000 : modes.Changes.Count == 0 && ++waits <= 7 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });
        var progress = new SynchronousProgress(message => waiting |= message.StartsWith("Waiting up to ", StringComparison.Ordinal));

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, progress, TestContext.Current.CancellationToken);

        var events = report.Findings.Single(finding => finding.Item.Label.Contains("See events", StringComparison.Ordinal));
        var status = $"slid {slid} | {report.TalkBack} | " + string.Join(" | ", events.ExploreByTouch);
        Assert.True(explored, status);
        Assert.True(events.ExploreOutcome == AndroidReachOutcome.Reached, status);
    }

    /// <summary>
    /// Run 130522: the Tab pass found its order while the carousel showed no button, and reached a pager's page buttons
    /// while their pages were not shown. When the check after the pass tabbed to the stop before one, the carousel showed
    /// its button: the first key reached it, a stop the pass had not found, and as the slide moved on, input focus went
    /// back to the first stop with no key. Tabbing a fixed number of keys then ended on the wrong stop. Focus is read after
    /// each key, so the keys go on past the button and from where focus lands, and the target is reached once shown.
    /// </summary>
    [Fact]
    public async Task TheTabCheckGoesPastAStopThePassHadNotFoundAndFollowsFocusThatMovesByItself()
    {
        var screen = new FixtureRunScreen(slideButton: true, pageButtons: true);
        // The model's screenshot shows the pager's second page and its button.
        screen.Advance(3_000_000_000);
        Assert.Equal(1, screen.Page);
        var service = screen.Rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        AndroidTreeNode[] targets = [screen.Offers[1]];
        var plan = AndroidProposalInputPlan.Build(start, targets.Select(target => Proposal(target.Text, target.Bounds)).ToArray(),
            new("Fixture tree", targets.Select(Match).ToArray()));
        var checking = false;
        var buttonShown = false;
        var jumped = 0;
        var keys = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (keys++ == 0)
                {
                    // While the Tab pass finds its order, the carousel shows a slide with no button and the pager another
                    // page, as on the phone.
                    if (screen.EventsShown)
                    {
                        screen.ShowSlide(2);
                    }
                    if (screen.Page == 1)
                    {
                        screen.ShowPage(2);
                    }
                }
                if (screen.InputFocus == screen.Events.Index && screen.EventsShown)
                {
                    // The slide moves on as the next key goes: its button goes, and Android puts input focus on the first stop.
                    jumped++;
                    screen.ShowSlide(2);
                    screen.TabTo(screen.Pause);
                }
                AndroidTreeNode[] order = [screen.Pause, .. screen.EventsShown ? [screen.Events] : Array.Empty<AndroidTreeNode>(),
                    .. screen.Offers];
                var from = Array.FindIndex(order, node => node.Index == screen.InputFocus);
                screen.TabTo(order[(from + 1) % order.Length]);
            }
        };
        var waiting = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            screen.Phone += 1_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                screen.Rig.Event(AndroidInteractionExploration.ExploreStart, null, screen.Phone + 10_000_000);
                if (screen.SwipeOrder().FirstOrDefault(node => AndroidInteractionInventory.Contains(node.Bounds,
                    new(point.X, point.Y, point.X + 1, point.Y + 1)) && node.Clickable) is { } touched)
                {
                    screen.FocusOn(touched);
                }
                screen.Rig.Event(AndroidInteractionExploration.ExploreEnd, null, screen.Phone + 30_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                screen.Phone + 5_000_000));
        }, () => modes, _ => Task.CompletedTask, (right, _, _) =>
        {
            screen.Phone += 1_000_000;
            var started = screen.Phone + 5_000_000;
            var order = screen.SwipeOrder();
            var from = Array.FindIndex(order, node => node.Index == screen.Focus);
            var to = from + (right ? 1 : -1);
            if (from >= 0 && to >= 0 && to < order.Length)
            {
                screen.FocusOn(order[to]);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            screen.Advance(waiting ? 250_000_000 : modes.Changes.Count == 0 && ++waits <= 7 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });
        var progress = new SynchronousProgress(message =>
        {
            waiting |= message.StartsWith("Waiting up to ", StringComparison.Ordinal);
            if (!checking && message.StartsWith("Checking ", StringComparison.Ordinal) && message.Contains(" again by Tab once ", StringComparison.Ordinal))
            {
                // As the check after the pass starts, the carousel turns to its slide with the button.
                checking = true;
                buttonShown = true;
                screen.ShowSlide(1);
            }
        });

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, progress, TestContext.Current.CancellationToken);

        var checkedAgain = report.Findings.Where(finding => finding.Tab.Any(line => line.StartsWith("Checked again by Tab after the pass: ",
            StringComparison.Ordinal))).ToArray();
        var status = report.Status + " || " + report.Tab + " || " + string.Join(" || ", report.Findings.Select(finding => finding.Item.Label + ": " +
            finding.TabOutcome + " :: " + string.Join(" | ", finding.Tab))) + " ## " + string.Join(" | ", report.QuietWatch?.Items.Select(item =>
                $"{item.Name} {item.Bounds} moving {item.PeriodSeconds} {item.Kind}") ?? []) + " ## " + report.QuietWatch?.Summary;
        Assert.True(buttonShown && jumped == 1, status);
        Assert.True(checkedAgain.Length > 0, status);
        Assert.True(checkedAgain.All(finding => finding.TabOutcome == AndroidReachOutcome.Reached), status);
        Assert.True(checkedAgain.Any(finding => finding.Tab.Any(line => line.StartsWith("Checked again by Tab after the pass: 1 Tab key on " +
            "the way reached a stop the pass had not found, as on content that changes by itself, and the recorder went on past it; ",
            StringComparison.Ordinal))), status);
    }

    /// <summary>
    /// As above, but each time the check after the pass swipes left from the button, its slide moves on before the focus
    /// can move: the check is tried once more when the slide comes round again, and when the slide moves on again the
    /// button is not tested by swipe, with the reason, rather than not reached.
    /// </summary>
    [Fact]
    public async Task ATargetWhoseSlideMovesOnDuringTheCheckAfterThePassIsNotTestedBySwipe()
    {
        var screen = new FixtureRunScreen(slideButton: true);
        var service = screen.Rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(screen.Events.Text, screen.Events.Bounds),
            Proposal(screen.Pause.Text, screen.Pause.Bounds)], new("Fixture tree", [Match(screen.Events), Match(screen.Pause)]));
        var modes = new ModeRig();
        var waiting = false;
        var movedOn = false;
        var waitsAnnounced = 0;
        var turnedDuringCheck = 0;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            screen.Phone += 1_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                screen.Rig.Event(AndroidInteractionExploration.ExploreStart, null, screen.Phone + 10_000_000);
                if (screen.SwipeOrder().FirstOrDefault(node => AndroidInteractionInventory.Contains(node.Bounds,
                    new(point.X, point.Y, point.X + 1, point.Y + 1)) && node.Clickable) is { } touched)
                {
                    screen.FocusOn(touched);
                }
                screen.Rig.Event(AndroidInteractionExploration.ExploreEnd, null, screen.Phone + 30_000_000);
                if (waiting && !movedOn)
                {
                    waiting = false;
                    movedOn = true;
                    screen.Advance(2_000_000_000);
                }
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                screen.Tap(point);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                screen.Phone + 5_000_000));
        }, () => modes, _ => Task.CompletedTask, (right, _, _) =>
        {
            screen.Phone += 1_000_000;
            var started = screen.Phone + 5_000_000;
            if (!right && waitsAnnounced >= 2 && screen.Focus == screen.Events.Index)
            {
                // The slide moves on as the swipe goes: the button goes, and the swipe finds nowhere to move from it.
                turnedDuringCheck++;
                screen.Advance(2_000_000_000);
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
            }
            var order = screen.SwipeOrder();
            var from = Array.FindIndex(order, node => node.Index == screen.Focus);
            var to = from + (right ? 1 : -1);
            if (from >= 0 && to >= 0 && to < order.Length)
            {
                screen.FocusOn(order[to]);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            screen.Advance(waiting ? 250_000_000 : modes.Changes.Count == 0 && ++waits <= 7 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });
        var progress = new SynchronousProgress(message =>
        {
            if (message.StartsWith("Waiting up to ", StringComparison.Ordinal))
            {
                waiting = true;
                waitsAnnounced++;
            }
        });

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, progress, TestContext.Current.CancellationToken);

        var events = report.Findings.Single(finding => finding.Item.Label.Contains("See events", StringComparison.Ordinal));
        Assert.True(events.SwipeOutcome == AndroidReachOutcome.NotRun, report.Swipe + " | " + string.Join(" | ", events.Swipe));
        Assert.Equal(AndroidInteractionExploration.PageMovedOnReason, events.SwipeReason);
        Assert.Equal(2, turnedDuringCheck);
        Assert.Contains(events.Swipe, line => line.StartsWith("Checked again by swipe after the pass: ", StringComparison.Ordinal) &&
            line.Contains(" Tried once more: ", StringComparison.Ordinal) &&
            line.Contains("Its slide or page moved on during the check", StringComparison.Ordinal));
        Assert.Contains("1 not tested by swipe, as its slide or page did not stay shown for as long as the check takes", report.Swipe);
    }

    /// <summary>
    /// Tab reaches a button that only one slide of a carousel holds; the slide moves on, the button goes, and Android puts
    /// input focus back on the first item. That is not the traversal coming round again, so the keys go on.
    /// When <paramref name="goneBeforeRead"/> is set, the slide moves on between the focus event and the tree read, so
    /// the button is not in the tree that would verify the stop; the key's focus event still names it, and the keys go on.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TabGoesOnWhenASlideTakesTheFocusedButtonAway(bool goneBeforeRead)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        AndroidTreeNode Button(int index, string label, AndroidNodeBounds box) => Node(index, box) with
        {
            Text = label, Clickable = true, Focusable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/button_" + index
        };
        var title = Node(1, new(20, 60, 280, 90)) with { Text = "Slides", ClassName = "android.widget.TextView" };
        var notice = Button(2, "Show notice", new(20, 120, 280, 160));
        var events = Button(3, "See events", new(100, 240, 200, 280));
        var previous = Button(4, "Previous slide", new(20, 330, 140, 370));
        var next = Button(5, "Next slide", new(160, 330, 280, 370));
        AndroidTreeNode[] sequence = [title, notice, events, previous, next];
        AndroidTreeNode[] targets = [notice, previous, next];
        AndroidTreeNode[] tabbable = [notice, events, previous, next];
        var gone = false;
        int tree = 2, at = -1, tabbed = 0;
        AndroidTreeNode? inputFocus = null;
        long started = Started;
        rig.Publish(tree, nodes: Nodes());
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var proposals = targets.Select(target => Proposal(target.Text, target.Bounds)).ToArray();
        var matching = new AndroidProposalTreeReport("Fixture tree", targets.Select(Match).ToArray());
        var plan = AndroidProposalInputPlan.Build(start, proposals, matching);
        AndroidTreeNode[] Shown() => sequence.Where(node => !gone || node != events).ToArray();
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabbed == 3 && inputFocus == events)
                {
                    // The slide moves on as the key goes: its button goes, and Android puts input focus on the first item.
                    gone = true;
                    Focus(notice, AndroidInteractionExploration.InputFocus, false);
                    return;
                }
                var order = tabbable.Where(node => !gone || node != events).ToArray();
                var from = inputFocus is null ? -1 : Array.IndexOf(order, inputFocus);
                var to = order[(from + 1) % order.Length];
                if (goneBeforeRead && to == events)
                {
                    // Android sends the focus event, then the slide moves on before the tree is read: the button is gone.
                    inputFocus = events;
                    rig.Event(AndroidInteractionExploration.InputFocus, events, started);
                    gone = true;
                    rig.Publish(++tree, nodes: Nodes(), at: started + 70_000_000);
                    return;
                }
                Focus(to, AndroidInteractionExploration.InputFocus, false);
            }
        };
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            started += 2_000_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                if (Shown().FirstOrDefault(node => node != root && AndroidInteractionInventory.Contains(node.Bounds,
                    new(point.X, point.Y, point.X + 1, point.Y + 1))) is { } touched)
                {
                    Focus(touched, AndroidTalkBackSignals.Focus, true);
                }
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
            var order = Shown();
            var to = (at < 0 ? 0 : Array.IndexOf(order, sequence[at])) + (right ? 1 : -1);
            if (to >= 0 && to < order.Length)
            {
                Focus(order[to], AndroidTalkBackSignals.Focus, true);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.All(report.Findings, finding => Assert.Equal(AndroidReachOutcome.Reached, finding.TabOutcome));
        Assert.Contains("After Tab 3, input focus was on", report.Tab);
        Assert.Contains("was no longer shown", report.Tab);
        // No quiet watch ran and the screen has no mapped list, so the note does not say why the button went.
        Assert.Contains("Why it went is not known: no scroll of the mapped list and no content that changes by itself were seen.", report.Tab);
        Assert.Contains("A previous stop was revisited.", report.Tab);
        Assert.Equal(goneBeforeRead, report.Tab!.Contains("Tab 2 moved input focus to", StringComparison.Ordinal));

        AndroidTreeNode[] Nodes(int? focusedIndex = null, bool accessibility = false) => new[] { root }.Concat(Shown())
            .Select(node => node with
            {
                AccessibilityFocused = accessibility && node.Index == focusedIndex,
                Focused = !accessibility && node.Index == focusedIndex
            }).ToArray();
        void Focus(AndroidTreeNode target, string eventName, bool accessibility)
        {
            if (accessibility)
            {
                at = Array.IndexOf(sequence, target);
            }
            else
            {
                inputFocus = target;
            }
            rig.Event(eventName, target, started);
            rig.Publish(++tree, nodes: Nodes(target.Index, accessibility), at: started + 70_000_000,
                accessibilityFocused: accessibility, layer: accessibility ? 2 : 0);
        }
    }

    /// <summary>
    /// A carousel's slide changes its words by itself while focus is on it: the focus event has the words before the
    /// change, the tree read after it the words after, at the same place.
    /// </summary>
    [Fact]
    public async Task AFocusedNodeWhoseWordsChangeBeforeTheTreeIsReadIsStillTheStop()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var title = Node(1, new(20, 100, 280, 140)) with { Text = "Offers" };
        AndroidTreeNode Button(int index, string label, AndroidNodeBounds box) => Node(index, box) with
        {
            Text = label, Clickable = true, Focusable = true, ClassName = "android.widget.Button", ViewId = "fixture:id/button_" + index
        };
        var slide = Button(2, "Slide 1 of 4", new(60, 260, 200, 300));
        var previous = Button(3, "Previous slide", new(20, 330, 140, 370));
        var next = Button(4, "Next slide", new(160, 330, 280, 370));
        AndroidTreeNode[] nodes = [root, title, slide, previous, next];
        AndroidTreeNode[] order = [title, slide, previous, next];
        AndroidTreeNode[] targets = [slide, previous, next];
        int tree = 2, explored = 0, at = -1, tabbed = 0, turn = 0;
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
            rig.Publish(++tree, nodes: Changed(), layer: modes.Changes[^1] == "on" ? 2 : 0);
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
        Assert.All(report.Findings, finding => Assert.Equal(AndroidReachOutcome.Reached, finding.ExploreOutcome));
        var changing = report.Findings.Single(finding => finding.Item.NodeIndex == slide.Index);
        Assert.Contains(changing.Swipe, line => line.Contains("words changed between the focus event and the tree read", StringComparison.Ordinal));
        Assert.Contains(changing.Tab, line => line.Contains("words changed between the focus event and the tree read", StringComparison.Ordinal));
        Assert.Empty(report.HiddenStops);

        AndroidTreeNode Worded(AndroidTreeNode node, int at) => node.Index != slide.Index ? node :
            node with { Text = $"Slide {at % 4 + 1} of 4" };
        AndroidTreeNode[] Changed(int? focusedIndex = null, bool accessibility = false) => nodes.Select(node => Worded(node, turn) with
        {
            AccessibilityFocused = accessibility && node.Index == focusedIndex,
            Focused = !accessibility && node.Index == focusedIndex
        }).ToArray();
        void Focus(AndroidTreeNode target, string eventName, bool accessibility)
        {
            // The slide changes on every read: the event has its words before the change, the tree after.
            turn++;
            rig.Event(eventName, Worded(target, turn), started);
            turn++;
            rig.Publish(++tree, nodes: Changed(target.Index, accessibility), at: started + 70_000_000,
                accessibilityFocused: accessibility, layer: accessibility ? 2 : 0);
        }
    }

    /// <summary>
    /// A button that is on one slide of a carousel only, shown in the model's screenshot: when Explore by Touch and the
    /// direct tap come to it while another slide is shown, it is not in the tree, so each waits, with no input, for its
    /// slide to be shown again and then tests it, instead of skipping it. When the start tree caught its slide still
    /// sliding in, so the button settles a little way from where it was matched, it is still the same button: on moving
    /// content the only node with its identity apart from position is taken as it.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public async Task ATargetOnOneSlideIsTestedWhenItsSlideIsShownAgain(int caughtSliding)
    {
        var screen = new FixtureRunScreen(slideButton: true, eventsShift: caughtSliding);
        var service = screen.Rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        Assert.True(screen.EventsShown);
        var caught = screen.Nodes().Single(node => node.Index == screen.Events.Index);
        Assert.Equal(caughtSliding, caught.Bounds.Left - FixtureRunScreen.SlideButtonBox.Left);
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(screen.Events.Text, screen.Events.Bounds)],
            new("Fixture tree", [Match(caught)]));
        var modes = new ModeRig();
        var explored = new List<bool>();
        var tapped = new List<bool>();
        // Phone time moves only in the quiet watch and while the recorder says it is waiting for the button's slide, so
        // each input pass comes to the button while another slide is shown.
        var waiting = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            var at = new AndroidNodeBounds(point.X, point.Y, point.X + 1, point.Y + 1);
            if (AndroidInteractionInventory.Contains(FixtureRunScreen.SlideButtonBox, at))
            {
                (kind == AndroidInvestigationInput.Tap ? tapped : kind == AndroidInvestigationInput.Explore ? explored : []).Add(screen.EventsShown);
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                screen.Tap(point);
            }
            if (kind == AndroidInvestigationInput.Explore && waiting)
            {
                // The carousel moves on from the button's slide before the direct tap comes to it.
                waiting = false;
                screen.Advance(2_000_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                screen.Phone + 10_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", screen.Phone + 5_000_000)));
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            // The watch sees 3.5 s of phone time, so when it ends the carousel has moved on from the button's slide.
            screen.Advance(waiting ? 250_000_000 : modes.Changes.Count == 0 && ++waits <= 7 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });
        var progress = new SynchronousProgress(message => waiting |= message.StartsWith("Waiting up to ", StringComparison.Ordinal));

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, progress, TestContext.Current.CancellationToken);

        Assert.Contains("Investigation finished", report.Status);
        var finding = Assert.Single(report.Findings);
        // One Explore by Touch for its own test, and one to give the TalkBack swipe pass its start: with no other target
        // on the screen, the swipes start from it, once its slide is shown again. This screen gives TalkBack no focus.
        Assert.Equal([true, true], explored);
        Assert.Contains("Explore by Touch on 1 target did not give a single TalkBack focus to start from", report.Swipe, StringComparison.Ordinal);
        Assert.Equal([true], tapped);
        Assert.Equal(1, screen.EventsTaps);
        Assert.Contains(finding.ExploreByTouch, line => line.StartsWith("The recorder waited ", StringComparison.Ordinal) &&
            line.EndsWith("for the slide or page that holds it to be shown again before testing it (observation from the tree and the picture).",
                StringComparison.Ordinal));
        Assert.Contains(finding.DirectTouch, line => line.StartsWith("The recorder waited ", StringComparison.Ordinal));
        Assert.DoesNotContain(finding.ExploreByTouch, line => line.StartsWith("Not sampled", StringComparison.Ordinal));
        Assert.DoesNotContain(finding.DirectTouch, line => line.StartsWith("Not tapped", StringComparison.Ordinal));
    }

    /// <summary>
    /// A button only drawn on one slide of a carousel, with no Android node, shown in the model's screenshot: when Explore
    /// by Touch and the direct tap come to it while another slide is shown, its place in the picture no longer looks as
    /// the model saw it, so each waits, with no input, for its slide to be shown again, as for a button in the tree.
    /// </summary>
    [Fact]
    public async Task ADrawnTargetOnOneSlideIsTestedWhenItsSlideIsShownAgain()
    {
        var screen = new FixtureRunScreen(drawnButton: true);
        var service = screen.Rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        Assert.True(screen.DrawnShown);
        var plan = AndroidProposalInputPlan.Build(start, [Proposal("Join now", FixtureRunScreen.SlideButtonBox)], new("Fixture tree", [NoMatch]));
        var modes = new ModeRig();
        var explored = new List<bool>();
        var tapped = new List<bool>();
        var waiting = false;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            var at = new AndroidNodeBounds(point.X, point.Y, point.X + 1, point.Y + 1);
            if (AndroidInteractionInventory.Contains(FixtureRunScreen.SlideButtonBox, at))
            {
                (kind == AndroidInvestigationInput.Tap ? tapped : kind == AndroidInvestigationInput.Explore ? explored : []).Add(screen.DrawnShown);
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                screen.Tap(point);
            }
            if (kind == AndroidInvestigationInput.Explore && waiting)
            {
                waiting = false;
                screen.Advance(2_000_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                screen.Phone + 10_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", screen.Phone + 5_000_000)));
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            screen.Advance(waiting ? 250_000_000 : modes.Changes.Count == 0 && ++waits <= 7 ? 500_000_000 : 0);
            await Task.Delay(15, token);
        });
        var progress = new SynchronousProgress(message => waiting |= message.StartsWith("Waiting up to ", StringComparison.Ordinal));

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, progress, TestContext.Current.CancellationToken);

        Assert.Contains("Investigation finished", report.Status);
        var finding = Assert.Single(report.Findings);
        Assert.Equal([true], tapped);
        Assert.Equal(1, screen.DrawnTaps);
        Assert.Contains(finding.DirectTouch, line => line.StartsWith("The recorder waited ", StringComparison.Ordinal));
        Assert.All(explored, shown => Assert.True(shown));
    }

    /// <summary>Reports each message as it is made, unlike <see cref="Progress{T}"/>, which posts it for later.</summary>
    private sealed class SynchronousProgress(Action<string> report) : IProgress<string>
    {
        public void Report(string value) => report(value);
    }

    /// <summary>A proposal whose place the tree and the picture disagree about is not tapped as if it were matched.</summary>
    [Fact]
    public void AProposalTheTreeAndThePictureDisagreeAboutIsNotTapped()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var shown = Node(1, new(60, 260, 200, 300)) with { Text = "See discount", Clickable = true, ClassName = "android.widget.Button" };
        rig.Publish(2, nodes: [root, shown]);
        var start = rig.Service(() => throw new InvalidOperationException()).Capture()!;
        var disagreeing = Match(shown) with
        {
            Kind = AndroidProposalTreeMatchKind.Ambiguous, PlausibleCount = 1, Note = AndroidProposalTreeMatching.Disagreement
        };
        var plan = AndroidProposalInputPlan.Build(start, [Proposal("See delivery", shown.Bounds)], new("Fixture tree", [disagreeing]));
        var candidate = Assert.Single(plan.Candidates);
        Assert.False(candidate.Tap);
        Assert.Null(candidate.Item.NodeIndex);
        Assert.Contains("disagree about what is at this place", candidate.TapSkipReason, StringComparison.Ordinal);
    }
}
