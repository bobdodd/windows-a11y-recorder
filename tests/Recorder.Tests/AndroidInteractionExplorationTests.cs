using System.Text.Json;
using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

public sealed partial class AndroidInteractionExplorationTests
{
    private const string PackageName = "org.example.synthetic";
    private const long Started = 2_000_000_000;
    private static readonly AndroidNodeBounds Viewport = new(0, 0, 300, 500);
    private static readonly AndroidNodeBounds Canvas = new(75, 145, 175, 177);
    private static readonly AndroidAccessibilityWindow App = new()
    {
        Id = 11, DisplayId = 0, Type = 1, TypeName = "TYPE_APPLICATION", Active = true, Bounds = Viewport
    };

    [Fact]
    public void DeclarationUsesActionsRatherThanFocusOrRoleAlone()
    {
        var snapshot = Window(
            Node(0, Viewport) with { Focusable = true, Actions = [new(64, null), new(0x01020036, null)] },
            Node(1, new(10, 30, 80, 90)) with { Text = "Fixture control", LongClickable = true, Checkable = true, Enabled = false },
            Node(2, new(10, 91, 80, 139)) with
            {
                Editable = true, Scrollable = true,
                Actions = [new(0x0102003a, null), new(0x0102003d, null), new(0x01020049, null), new(0x00ffffff, "Fixture task")]
            },
            Node(3, new(10, 140, 200, 200)) with
            {
                Text = "Open help", Links =
                [new(5, 9, "clickable", null, "located", 4, [new(50, 150, 70, 190)]),
                    new(0, 4, "url", null, "not-requested", null, [])]
            },
            Node(4, new(0, 600, 100, 700)) with { Clickable = true },
            Node(5, new(10, 220, 80, 260)) with { Editable = true, Password = true, Text = "Fixture secret", Hint = "Password" });
        var entries = AndroidInteractionInventory.Declared(snapshot);
        Assert.DoesNotContain(entries, item => item.NodeIndex is 0 or 4);
        var native = Assert.Single(entries, item => item.NodeIndex == 1);
        Assert.False(native.Enabled);
        Assert.Contains("Long press", native.Evidence);
        Assert.Contains("Checkable", native.Evidence);
        var editable = Assert.Single(entries, item => item.NodeIndex == 2);
        foreach (var expected in new[] { "Editable", "Scroll down", "Set progress", "Page right", "Fixture task" })
        {
            Assert.Contains(expected, editable.Evidence);
        }
        Assert.Equal(new AndroidNodeBounds(50, 150, 70, 190), Assert.Single(Assert.Single(entries, item => item.Label == "help").Boxes));
        Assert.Empty(Assert.Single(entries, item => item.Label == "Open").Boxes);
        Assert.Equal("Password", Assert.Single(entries, item => item.NodeIndex == 5).Label);
    }

    [Fact]
    public void LocalPictureEvidencePicksUpFixtureBackgroundChangeWithoutNewTextInTheCrop()
    {
        var surface = new AndroidNodeBounds(16, 130, 284, 185);
        var before = new AndroidLivePreviewFrame(1, 300, 500, Paint(surface, 38, 56, 80));
        var after = new AndroidLivePreviewFrame(2, 300, 500, Paint(surface, 41, 74, 61));
        var compressionNoise = new AndroidLivePreviewFrame(2, 300, 500, Paint(surface, 42, 58, 78));
        Assert.True(AndroidInteractionExploration.PixelsChanged(before, after, Canvas));
        Assert.False(AndroidInteractionExploration.PixelsChanged(before, compressionNoise, Canvas));
    }

    [Theory]
    [InlineData("canvas response", "Pixels at the test target changed", false)]
    [InlineData("matched click", "Android reported a click", true)]
    [InlineData("background response", "No target response was corroborated", false)]
    [InlineData("other source", "No target response was corroborated", false)]
    [InlineData("early frame", "No target response was corroborated", false)]
    [InlineData("event loss", "missing evidence", false)]
    [InlineData("physical overlap", "other touch input", false)]
    [InlineData("scrolled", "viewport changed", false)]
    [InlineData("refused", "Tap refused", false)]
    public async Task ProbeOutcomeDistinguishesObservedActionsFromUnknowns(string kind, string expected, bool matched)
    {
        var rig = new Rig();
        var service = rig.Service(() =>
        {
            switch (kind)
            {
                case "canvas response": rig.Preview.Publish(1, 2, 300, 500, Paint(Canvas), Started + 70_000_000); break;
                case "background response": rig.Preview.Publish(1, 2, 300, 500, Paint(new(5, 250, 80, 290)), Started + 70_000_000); break;
                case "early frame": rig.Preview.Publish(1, 2, 300, 500, Paint(Canvas), Started - 100); break;
                case "matched click": rig.Event("TYPE_VIEW_CLICKED", Node(1, Canvas)); break;
                case "other source": rig.Event("TYPE_VIEW_CLICKED", Node(1, new(30, 30, 50, 50))); break;
                case "event loss": rig.Signals.Observe(null); break;
                case "physical overlap": rig.Input = new(2, 0, true); break;
                case "scrolled": rig.Event("TYPE_VIEW_SCROLLED", null); break;
                case "refused": return new(1, "scope-changed", 0);
            }
            return new(1, "dispatched", Started);
        });
        var baseline = Assert.IsType<AndroidInteractionSnapshot>(service.Capture());
        Assert.Equal(0, rig.Dispatched);
        var result = await service.TapAsync(baseline, Canvas, 1, rig.Marker, TestContext.Current.CancellationToken);
        Assert.Contains(expected, result.Evidence);
        Assert.Equal(matched, result.ClickEvent.HasValue);
        Assert.Equal(kind == "canvas response", result.AfterFrame.HasValue);
        Assert.Equal(1, rig.Dispatched);
        Assert.Equal(2, rig.Markers.Count);
        Assert.Contains("started; candidate 1", rig.Markers[0]);
        Assert.Contains("ended.", rig.Markers[1]);
    }

    [Theory]
    [InlineData("new frame", "picture")]
    [InlineData("no monitoring", "monitoring")]
    [InlineData("new tree", "tree")]
    [InlineData("physical touch", "physical input")]
    [InlineData("covering window", "covered")]
    [InlineData("different size", "mapped")]
    [InlineData("outside display", "bounds")]
    [InlineData("marker rejected", "No tap was sent")]
    public async Task ProbeDoesNotDispatchWithUncertainScope(string kind, string expected)
    {
        var rig = new Rig();
        if (kind == "covering window") rig.Publish(2, overlay: true);
        if (kind == "different size") rig.Display = rig.Display with { ShownWidth = 400 };
        var service = rig.Service(() => new(1, "dispatched", Started));
        var baseline = Assert.IsType<AndroidInteractionSnapshot>(service.Capture());
        switch (kind)
        {
            case "new frame": rig.Preview.Publish(1, 2, 300, 500, Paint(Canvas), Started); break;
            case "new tree": rig.Publish(2); break;
            case "no monitoring": rig.Ready = false; break;
            case "physical touch": rig.Input = new(1, 0, false); break;
        }
        var result = await service.TapAsync(baseline, kind == "outside display" ? Canvas with { Right = 400 } : Canvas, 1,
            kind == "marker rejected" ? _ => false : rig.Marker, TestContext.Current.CancellationToken);
        Assert.Contains(expected, result.Evidence);
        Assert.Equal(0, rig.Dispatched);
        Assert.Empty(rig.Markers);
    }

    [Fact]
    public void ProtocolCarriesScopePointAndLogicalDisplaySeparatelyFromTalkBack()
    {
        using var request = JsonDocument.Parse(CompanionProtocol.InteractionProbeRequest(5, new(App, PackageName),
            new(45, 75, 500, 300, 90)));
        var json = request.RootElement;
        Assert.Equal("interaction-probe", json.GetProperty("type").GetString());
        Assert.Equal(PackageName, json.GetProperty("packageName").GetString());
        Assert.Equal(11, json.GetProperty("windowId").GetInt32());
        Assert.Equal(300, json.GetProperty("bounds").GetProperty("right").GetInt32());
        Assert.Equal(90, json.GetProperty("rotation").GetInt32());
        Assert.Equal(45, json.GetProperty("x").GetInt32());
        Assert.Equal(75, json.GetProperty("y").GetInt32());
        Assert.False(json.TryGetProperty("direction", out _));
        Assert.Equal(new CompanionNavigationReply(5, "dispatched", 2),
            CompanionProtocol.Parse("""{"type":"interaction-probe","id":5,"status":"dispatched","started":2}"""));
        var display = Assert.IsType<CompanionDisplay>(CompanionProtocol.Parse("""
            {"type":"display","reason":"changed","rotation":90,"modeWidth":300,"modeHeight":500,"shownWidth":500,"shownHeight":300,"time":2}
            """));
        Assert.Equal((500, 300), (display.ShownWidth, display.ShownHeight));
        using var archive = JsonDocument.Parse(JsonSerializer.Serialize(
            new AndroidDisplayState(display.Reason, display.Rotation, display.ModeWidth, display.ModeHeight)
            { ShownWidth = display.ShownWidth, ShownHeight = display.ShownHeight }, JsonSerializerOptions.Web));
        Assert.False(archive.RootElement.TryGetProperty("shownWidth", out _));
        Assert.False(archive.RootElement.TryGetProperty("shownHeight", out _));
    }

    [Theory]
    [InlineData("Explore", "interaction-explore", "dispatched")]
    [InlineData("Tab", "interaction-tab-guard", "ready")]
    public void InvestigationProtocolUsesDistinctRequests(string kind, string type, string status)
    {
        using var request = JsonDocument.Parse(CompanionProtocol.InteractionProbeRequest(5, new(App, PackageName),
            new(45, 75, 300, 500, 0), Enum.Parse<AndroidInvestigationInput>(kind)));
        Assert.Equal(type, request.RootElement.GetProperty("type").GetString());
        Assert.False(request.RootElement.TryGetProperty("direction", out _));
        Assert.Equal(new CompanionNavigationReply(5, status, 2),
            CompanionProtocol.Parse(JsonSerializer.Serialize(new { type, id = 5, status, started = 2 })));
    }

    [Fact]
    public async Task OneInvestigationSeparatesThreeInputsAndRestoresTalkBack()
    {
        var rig = new Rig();
        var control = Node(1, new(15, 35, 120, 85)) with { ClassName = "android.widget.Button", Clickable = true, Focusable = true, Text = "Fixture control" };
        int picture = 1, nativeTaps = 0, canvasTaps = 0, touchTests = 0, tabs = 0, tree = 2;
        long started = Started;
        rig.Publish(tree, nodes: [Node(0, Viewport), control], accessibilityFocused: true);
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs == 1)
                {
                    rig.Event(AndroidInteractionExploration.InputFocus, control, started);
                    rig.Publish(++tree, nodes: [Node(0, Viewport), control with { Focused = true }], at: started + 70_000_000);
                }
                else if (tabs == 2)
                {
                    // A fresh accessibility focus event during a real Tab is not input-focus evidence.
                    rig.Event(AndroidTalkBackSignals.Focus, control, started);
                    rig.Publish(++tree, nodes: [Node(0, Viewport), control with { AccessibilityFocused = true, Focused = true }],
                        at: started + 70_000_000, accessibilityFocused: true);
                }
            }
        };
        var service = rig.Service(() => throw new InvalidOperationException());
        service.ConfigureInvestigation((_, point, action, _) =>
        {
            started += 2_000_000_000;
            if (action == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                if (++touchTests == 1)
                {
                    rig.Event(AndroidTalkBackSignals.Focus, control, started);
                    rig.Publish(++tree, nodes: [Node(0, Viewport), control with { AccessibilityFocused = true }],
                        at: started + 70_000_000, accessibilityFocused: true);
                }
                rig.Event(AndroidInteractionExploration.ExploreEnd, null, started);
            }
            else if (action == AndroidInvestigationInput.Tap)
            {
                if (point.Y < 100)
                {
                    nativeTaps++;
                    rig.Event("TYPE_VIEW_CLICKED", control, started);
                }
                else
                {
                    canvasTaps++;
                    rig.Preview.Publish(1, (ulong)++picture, 300, 500, Paint(Canvas), started + 80_000_000);
                }
            }
            return Task.FromResult(new CompanionNavigationReply(1, action == AndroidInvestigationInput.Tab ? "ready" : "dispatched", started));
        }, () => modes, _ => Task.CompletedTask);
        var model = new TaskCompletionSource<IReadOnlyList<(AndroidNodeBounds, string)>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = service.InvestigateAsync(async (snapshot, token) =>
        {
            var suggestions = await model.Task.WaitAsync(token);
            var mapping = AndroidInvestigationCandidates.Map(snapshot, suggestions);
            Assert.Equal(2, mapping.Duplicates);
            return new(mapping.Candidates, "Fixture image model.");
        }, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Single(rig.Markers);
        Assert.Empty(modes.Changes);
        Assert.Equal((0, 0, 0, 0), (touchTests, tabs, nativeTaps, canvasTaps));
        model.SetResult([(new(77, 148, 101, 175), "Canvas icon"), (new(20, 42, 55, 70), "Native icon"),
            (control.Bounds, "Fixture control"), (Canvas, "Canvas target")]);
        var result = await run;

        Assert.Equal("Investigation finished on the selected viewport.", result.Status);
        Assert.Equal(new[] { "on", "off", "restored" }, modes.Changes);
        Assert.Equal((2, 3, 1, 1), (touchTests, tabs, nativeTaps, canvasTaps));
        Assert.Contains("2 corroborated as touch exploration", result.TalkBack);
        Assert.Contains("1 items verified", result.Tab);
        Assert.Contains("1 matched clicks; 1 picture-only responses (no Android click)", result.DirectTouch);
        Assert.Contains("matched to Android", result.Findings[0].Item.Evidence);
        Assert.Contains("no matching Android tree node", result.Findings[1].Item.Evidence);
        Assert.Contains("Reached at", Assert.Single(result.Findings[0].ExploreByTouch));
        Assert.Contains("input focus", Assert.Single(result.Findings[0].Tab));
        Assert.Contains("Android click source", Assert.Single(result.Findings[0].DirectTouch));
        Assert.Contains("touch exploration was observed, but no TalkBack accessibility focus event followed", Assert.Single(result.Findings[1].ExploreByTouch));
        Assert.Equal("Not reached: the Tab pass ended without reaching it.", Assert.Single(result.Findings[1].Tab));
        Assert.Contains("no Android click was matched", Assert.Single(result.Findings[1].DirectTouch));
        Assert.Equal(1UL, result.StartingPicture?.Sequence);
        Assert.Equal(control.Bounds, Assert.Single(result.Findings[0].StartingLocation!.Outlines));
        Assert.Empty(result.Findings[0].TapPictures);
        Assert.Equal(Canvas, Assert.Single(result.Findings[1].StartingLocation!.Outlines));
        var pair = Assert.Single(result.Findings[1].TapPictures);
        Assert.Equal((1UL, 2UL), (pair.Before.Sequence, pair.After.Sequence));
        Assert.Equal((pair.Before.Width, pair.Before.Height), (pair.After.Width, pair.After.Height));
        Assert.Equal(Canvas, Assert.Single(pair.Crop.Outlines));
        var target = ((Canvas.Top - pair.Crop.Region.Top) * pair.Before.Width + Canvas.Left - pair.Crop.Region.Left) * 3;
        Assert.Equal(0, pair.Before.Rgb.Span[target]);
        Assert.Equal(255, pair.After.Rgb.Span[target]);
        Assert.Equal(0, pair.After.Rgb.Span[0]); // The crop preserves surrounding pixels, without marking them.
        Assert.Equal(2, rig.Markers.Count);
        Assert.Equal(rig.Markers[0].Split(' ')[3], rig.Markers[1].Split(' ')[3]);
    }

    [Fact]
    public void ReportCropClipsToTheViewportAndOutlinesLinkFragmentsIndividually()
    {
        var rig = new Rig();
        var first = new AndroidNodeBounds(-5, 20, 30, 32);
        var second = new AndroidNodeBounds(10, 34, 55, 46);
        var snapshot = rig.Service(() => throw new InvalidOperationException()).Capture()!;
        var crop = Assert.IsType<AndroidInvestigationCrop>(
            AndroidInvestigationPictures.Locate(snapshot, [first, second, new(301, 2, 320, 12), second]));

        Assert.Equal(new AndroidNodeBounds(0, 7, 68, 59), crop.Region);
        Assert.Equal(new[] { new AndroidNodeBounds(0, 20, 30, 32), second }, crop.Outlines);
    }

    [Fact]
    public void ReportCropOmitsCoveredUnmappedAndPasswordPixels()
    {
        var rig = new Rig();
        var service = rig.Service(() => throw new InvalidOperationException());
        var adjacent = new AndroidNodeBounds(75, 126, 175, 144);
        rig.Publish(2, overlay: true);
        Assert.Null(AndroidInvestigationPictures.Locate(service.Capture()!, [Canvas]));
        // Preserve the target when only the surrounding context would include protected pixels.
        Assert.Equal(adjacent, AndroidInvestigationPictures.Locate(service.Capture()!, [adjacent])?.Region);

        rig.Publish(3, nodes: [Node(0, Viewport), Node(1, Canvas) with { Password = true }]);
        Assert.Null(AndroidInvestigationPictures.Locate(service.Capture()!, [Canvas]));
        Assert.Equal(adjacent, AndroidInvestigationPictures.Locate(service.Capture()!, [adjacent])?.Region);

        rig.Display = rig.Display with { ShownWidth = 301 };
        Assert.Null(AndroidInvestigationPictures.Locate(service.Capture()!, [adjacent]));
    }

    [Fact]
    public void ARepeatOfTheSamePictureAfterTheWindowSettlesAlignsTheStillScreen()
    {
        // Back slid the window into place 27 ms after the last new picture; the screen then stayed still, so the phone
        // only repeated that picture. The repeat is the evidence that the settled window looked like it.
        var rig = new Rig();
        var service = rig.Service(() => throw new InvalidOperationException());
        rig.Preview.Publish(1, 2, 300, 500, Paint(Viewport), Started);
        rig.Publish(2, at: Started + 40_000_000, transition: (Started + 27_000_000) / 1_000_000);
        Assert.False(service.Capture()!.HasScreenCoordinates);

        rig.Preview.Repeated(1, 1, Started + 100_000_000);
        rig.Preview.Repeated(2, 2, Started + 100_000_000);
        Assert.False(service.Capture()!.HasScreenCoordinates);

        rig.Preview.Repeated(1, 2, Started + 100_000_000);
        var still = service.Capture()!;
        Assert.True(still.HasScreenCoordinates);
        Assert.Equal((Started, Started + 100_000_000), (still.Frame!.PhoneNanoseconds, still.Frame.ShownPhoneNanoseconds));

        // A repeat never moves the picture's time back.
        rig.Preview.Repeated(1, 2, Started + 50_000_000);
        Assert.Equal(Started + 100_000_000, service.Capture()!.Frame!.ShownPhoneNanoseconds);
    }

    [Fact]
    public void TapPicturePairBoundsPixelCostAndRequiresMatchingFrameGeometry()
    {
        var rig = new Rig();
        var service = rig.Service(() => throw new InvalidOperationException());
        rig.Preview.Publish(1, 2, 800, 1000, new byte[800 * 1000 * 3], Started);
        rig.Display = rig.Display with { ShownWidth = 800, ShownHeight = 1000 };
        rig.Publish(2, bounds: new(0, 0, 800, 1000));
        var before = service.Capture()!;
        rig.Preview.Publish(1, 3, 800, 1000, new byte[800 * 1000 * 3], Started + 100_000_000);
        var box = new AndroidNodeBounds(100, 100, 700, 800);
        var pair = Assert.IsType<AndroidInvestigationTapPictures>(AndroidInvestigationPictures.TapPair(before, service.Capture()!, box));
        Assert.Equal((417, 480), (pair.Before.Width, pair.Before.Height));
        Assert.Equal(pair.Before.Rgb.Length, pair.After.Rgb.Length);
        Assert.Equal(box, Assert.Single(pair.Crop.Outlines));

        rig.Display = rig.Display with { Rotation = 180 };
        var rotated = service.Capture()!;
        Assert.Equal(0, before.Display!.Rotation);
        Assert.Equal(180, rotated.Display!.Rotation);
        Assert.True(rotated.HasScreenCoordinates);
        Assert.Null(AndroidInvestigationPictures.TapPair(before, rotated, box));
    }

    [Theory]
    [InlineData("navigation")]
    [InlineData("physical input")]
    [InlineData("no exploration events")]
    [InlineData("cancel")]
    public async Task InvestigationDoesNotSubstituteOrContinueOnLostScope(string failure)
    {
        var rig = new Rig();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var dispatched = new List<AndroidInvestigationInput>();
        var modes = new ModeRig();
        var service = rig.Service(() => throw new InvalidOperationException());
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            dispatched.Add(kind);
            if (kind == AndroidInvestigationInput.Explore)
            {
                switch (failure)
                {
                    case "navigation": rig.Event(AndroidAccessibilityRecords.WindowStateChangedName, null); break;
                    case "physical input": rig.Input = new(1, 0, true); break;
                    case "cancel": cancellation.Cancel(); break;
                }
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ?
                "direct-touch-unavailable" : "dispatched", Started));
        }, () => modes, token => { token.ThrowIfCancellationRequested(); return Task.CompletedTask; });
        var result = await service.InvestigateAsync((_, _) => Task.FromResult(new AndroidInvestigationInventory(
            [new(new("Canvas target", "Outline", [Canvas], null, null), true, true)], "")),
            rig.Marker, null, cancellation.Token);
        Assert.Equal("restored", modes.Changes[^1]);
        Assert.Equal(2, rig.Markers.Count);
        if (failure == "no exploration events")
        {
            Assert.Contains("touch-exploration events were not verified", Assert.Single(result.Findings[0].ExploreByTouch));
            Assert.Equal(AndroidInvestigationInput.Explore, dispatched[0]);
        }
        else
        {
            Assert.Equal(new[] { AndroidInvestigationInput.Explore }, dispatched);
            Assert.Equal("Not run.", result.Tab);
            Assert.Equal("Not run.", result.DirectTouch);
        }
    }

    [Fact]
    public void ModelSuggestionsAreMatchedWithoutTurningNoisyFeedPixelsOrStaticTextIntoTargets()
    {
        var rig = new Rig();
        var native = new AndroidNodeBounds(10, 35, 100, 85);
        var link = new AndroidNodeBounds(25, 290, 71, 315);
        var image = Paint();
        // Synthetic feed full of high-contrast shapes that are not controls.
        for (var y = 320; y < 490; y++)
        {
            for (var x = 10; x < 290; x++)
            {
                image.AsSpan((y * 300 + x) * 3, 3).Fill((byte)(((x / 11 + y / 13) % 2) * 255));
            }
        }
        rig.Preview.Publish(1, 2, 300, 500, image, Started);
        rig.Publish(3, nodes:
        [
            Node(0, Viewport) with { Scrollable = true, ChildCount = 5 },
            Node(1, native) with { Clickable = true, Text = "Native", ContentDescription = "Native fixture action" },
            Node(2, new(10, 210, 170, 243)) with { Text = "Status", Focusable = true },
            Node(3, new(5, 275, 280, 317)) with { Text = "See help", Links = [new(4, 8, "url", null, "located", 4, [link])] },
            Node(4, new(230, 10, 270, 50)) with { Clickable = true, Text = "Tree only" },
            Node(5, new(110, 90, 240, 128)) with { Text = "Settings" }
        ]);
        var baseline = rig.Service(() => throw new InvalidOperationException()).Capture()!;
        var scan = AndroidInvestigationCandidates.Map(baseline, [
            (new(18, 48, 73, 72), "Native"), (Canvas, "Canvas control"), (Canvas, "Duplicate canvas"),
            (link, "help"), (new(126, 94, 205, 120), "Settings"), (Viewport, "Container"),
            (new(12, 320, 15, 325), "Too small")]);
        Assert.Equal((3, 1, 2, 3), (scan.Matched, scan.ModelOnly, scan.TreeOnly, scan.NotUsed));
        Assert.Equal(1, scan.Duplicates);
        var candidate = Assert.Single(scan.Candidates, row => row.Item.Label == "Canvas control");
        Assert.True(candidate.Tap);
        Assert.Null(candidate.Item.NodeIndex);
        Assert.Contains("no matching", candidate.Item.Evidence);
        Assert.Contains("matched to Android", Assert.Single(scan.Candidates, row => row.Item.NodeIndex == 1).Item.Evidence);
        Assert.Contains("matched to Android", Assert.Single(scan.Candidates, row => row.Item.Role == "Inline link").Item.Evidence);
        Assert.Contains("no declared action", Assert.Single(scan.Candidates, row => row.Item.NodeIndex == 5).Item.Evidence);
        Assert.DoesNotContain(scan.Candidates, row => row.Item.NodeIndex == 2);

        var unavailable = AndroidInvestigationCandidates.Map(baseline, []);
        Assert.Equal((0, 0, 4), (unavailable.Matched, unavailable.ModelOnly, unavailable.TreeOnly));
        Assert.All(unavailable.Candidates, row => Assert.Contains("Android tree only", row.Item.Evidence));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NestedAndShiftedProposalsUseOneWholeTargetButKeepRepeatedControlsAtDifferentLocations(bool reverse)
    {
        var rig = new Rig();
        var whole = new AndroidNodeBounds(60, 150, 180, 210);
        var repeated = new AndroidNodeBounds(60, 250, 180, 310);
        (AndroidNodeBounds, string)[] proposals =
        [
            (new(70, 158, 106, 190), "Illustration detail"),
            (new(112, 172, 128, 188), "Small center symbol"),
            (new(66, 154, 177, 212), "Alternate thumbnail"),
            (whole, "Thumbnail"),
            (repeated, "Thumbnail")
        ];
        var snapshot = rig.Service(() => throw new InvalidOperationException()).Capture()!;
        var map = AndroidInvestigationCandidates.Map(snapshot, reverse ? proposals.Reverse().ToArray() : proposals);
        Assert.Equal((0, 2, 0, 3), (map.Matched, map.ModelOnly, map.TreeOnly, map.Duplicates));
        Assert.All(map.Candidates, row => Assert.Equal("Thumbnail", row.Item.Label));
        Assert.Equal(new[] { whole, repeated }, map.Candidates.SelectMany(row => row.Item.Boxes).OrderBy(box => box.Top));
    }

    [Fact]
    public void IndependentlyDeclaredMenuAndSurfaceKeepTheirDistinctTapLocations()
    {
        var rig = new Rig();
        var surface = new AndroidNodeBounds(40, 125, 176, 210);
        var menu = new AndroidNodeBounds(146, 132, 175, 182);
        rig.Publish(3, nodes:
        [
            Node(0, Viewport) with { ChildCount = 2 },
            Node(1, surface) with { Clickable = true, Text = "Image" },
            Node(2, menu) with { Clickable = true, Text = "Menu" }
        ]);
        var snapshot = rig.Service(() => throw new InvalidOperationException()).Capture()!;
        var map = AndroidInvestigationCandidates.Map(snapshot, [(menu, "Menu"), (surface, "Image")]);
        Assert.Equal((2, 0, 0, 0), (map.Matched, map.ModelOnly, map.TreeOnly, map.Duplicates));
        Assert.Equal(new int?[] { 1, 2 }, map.Candidates.Select(row => row.Item.NodeIndex).Order());
        Assert.All(map.Candidates, row => Assert.True(row.Tap));
    }

    [Fact]
    public void SuppressedAliasDoesNotHideConsequentialActionFromTheTapGuard()
    {
        var rig = new Rig();
        var icon = new AndroidNodeBounds(90, 150, 132, 177);
        var snapshot = rig.Service(() => throw new InvalidOperationException()).Capture()!;
        var map = AndroidInvestigationCandidates.Map(snapshot, [(icon, "Send"), (Canvas, "Paper plane control")]);
        var row = Assert.Single(map.Candidates);
        Assert.Equal(1, map.Duplicates);
        Assert.Equal("Paper plane control", row.Item.Label);
        Assert.False(row.Tap);
        Assert.Contains("potentially consequential", row.DuplicateTapRestriction);
    }

    [Fact]
    public void AmbiguousMatchesAndProtectedAreasDoNotBecomeUnrestrictedDirectTaps()
    {
        var rig = new Rig();
        var ambiguous = new AndroidNodeBounds(20, 40, 100, 80);
        var unique = new AndroidNodeBounds(20, 90, 100, 130);
        var password = new AndroidNodeBounds(20, 240, 100, 280);
        rig.Publish(3, overlay: true, nodes:
        [
            Node(0, Viewport) with { ChildCount = 4 },
            Node(1, ambiguous) with { Clickable = true, Text = "First" },
            Node(2, ambiguous) with { Clickable = true, Enabled = false, Text = "Second" },
            Node(3, unique) with { Clickable = true, Enabled = false, Text = "Disabled" },
            Node(4, password) with { Password = true, Text = "Secret", Editable = true }
        ]);
        var snapshot = rig.Service(() => throw new InvalidOperationException()).Capture()!;
        var map = AndroidInvestigationCandidates.Map(snapshot, [(ambiguous, "An icon"), (unique, "Disabled"),
            (Canvas, "Covered"), (password, "Private")]);
        Assert.Equal((1, 1, 3, 2), (map.Matched, map.ModelOnly, map.TreeOnly, map.NotUsed));
        var unresolved = Assert.Single(map.Candidates, row => row.Item.NodeIndex is null);
        Assert.Contains("ambiguous", unresolved.Item.Evidence);
        Assert.False(unresolved.Tap);
        Assert.False(Assert.Single(map.Candidates, row => row.Item.NodeIndex == 3).Item.Enabled);
        Assert.DoesNotContain(map.Candidates, row => row.VisionLabel is "Covered" or "Private");
        Assert.DoesNotContain(map.Candidates, row => row.Item.Label.Contains("Secret", StringComparison.Ordinal));
    }

    [Fact]
    public void LargeUnexplainedPictureChangeStopsRemainingTapTargets()
    {
        var before = new AndroidLivePreviewFrame(1, 300, 500, Paint());
        Assert.True(AndroidInteractionExploration.FrameChangedOutside(before,
            new(2, 300, 500, Paint(new(0, 260, 300, 500))), Viewport, Canvas));
        Assert.False(AndroidInteractionExploration.FrameChangedOutside(before,
            new(2, 300, 500, Paint(Canvas)), Viewport, Canvas));
    }

    [Fact]
    public async Task ModesUseRealTabAndOnlyChangeTheKnownTalkBackComponentForTheSelectedUser()
    {
        var adb = new SettingsAdb();
        var original = adb.Services;
        var modes = new AndroidInvestigationModes(adb, "fixture");
        var token = TestContext.Current.CancellationToken;
        Assert.Null(await modes.SetTalkBackAsync(true, token));
        Assert.Equal(original + ":" + SettingsAdb.TalkBack, adb.Services);
        Assert.Null(await modes.SetTalkBackAsync(false, token));
        Assert.Equal(original, adb.Services);
        Assert.Null(await modes.TabAsync(token));
        Assert.Null(await modes.RestoreAsync());
        Assert.Single(adb.Commands, command => command.EndsWith("input -d 0 keyevent KEYCODE_TAB", StringComparison.Ordinal));
        Assert.Null(await modes.ShiftTabUnsupportedAsync(token));
        Assert.Null(await modes.ShiftTabAsync(token));
        Assert.Single(adb.Commands, command => command.EndsWith("input -d 0 keycombination KEYCODE_SHIFT_LEFT KEYCODE_TAB", StringComparison.Ordinal));
        adb.Sdk = "33";
        Assert.Null(await modes.ShiftTabUnsupportedAsync(token));
        adb.Sdk = "32";
        Assert.Equal("the phone's Android (API level 32) sends a key combination with no Shift state on the Tab key, as Android does " +
            "before Android 13, so Shift+Tab was not sent", await modes.ShiftTabUnsupportedAsync(token));
        adb.Sdk = "unknown";
        Assert.StartsWith("the phone's Android version could not be read", await modes.ShiftTabUnsupportedAsync(token));
        Assert.All(adb.Commands.Where(command => command.Contains("settings", StringComparison.Ordinal)), command =>
            Assert.Contains("settings --user 10", command));
        Assert.DoesNotContain(adb.Commands, command => command.Contains(" secure accessibility_enabled", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RestorationDoesNotClobberAnIndependentServiceChange(bool changed)
    {
        var adb = new SettingsAdb();
        var original = adb.Services = SettingsAdb.TalkBack + ":" + adb.Services;
        var modes = new AndroidInvestigationModes(adb, "fixture");
        Assert.Null(await modes.SetTalkBackAsync(false, TestContext.Current.CancellationToken));
        if (changed)
        {
            adb.Services += ":org.example.synthetic/.OtherService";
        }
        var before = adb.Services;
        var restored = await modes.RestoreAsync();
        if (changed)
        {
            Assert.Contains("without overwriting a separate change", restored);
            Assert.Equal(before, adb.Services);
        }
        else
        {
            Assert.Null(restored);
            Assert.Equal(original, adb.Services);
        }
    }

    [Fact]
    public async Task RestorationReportsIndependentChangeAfterTalkBackReturnedToItsStartingMode()
    {
        var adb = new SettingsAdb();
        var modes = new AndroidInvestigationModes(adb, "fixture");
        var token = TestContext.Current.CancellationToken;
        Assert.Null(await modes.SetTalkBackAsync(true, token));
        Assert.Null(await modes.SetTalkBackAsync(false, token));
        adb.Services += ":org.example.synthetic/.OtherService";
        var expected = adb.Services;
        Assert.Contains("without overwriting a separate change", await modes.RestoreAsync());
        Assert.Equal(expected, adb.Services);
    }

    private static AndroidLiveWindowSnapshot Window(params AndroidTreeNode[] nodes) =>
        new(App, new(1, 0, nodes, false, 0, Started - 30_000_000));

    private static AndroidTreeNode Node(int index, AndroidNodeBounds bounds) => new()
    {
        Index = index, WindowId = App.Id, Bounds = bounds, PackageName = PackageName,
        VisibleToUser = true, Checked = "unchecked", Enabled = true
    };

    [Theory]
    [InlineData("empty", "No model proposals")]
    [InlineData("physical", "Physical phone input was detected")]
    [InlineData("scroll", "Android reported an app view scrolling (event")]
    [InlineData("picture", "picture changed substantially during discovery")]
    [InlineData("feeds", "starting app tree or input evidence feed was incomplete")]
    [InlineData("unaligned", "No model proposals")]
    [InlineData("window", "app window moved or resized")]
    [InlineData("transition", "new transition for the active app window")]
    [InlineData("rotation", "phone display rotated")]
    [InlineData("display", "could not be aligned")]
    [InlineData("stream", "video stream stopped or changed")]
    [InlineData("navigation", "Android reported a window change")]
    [InlineData("missing event", "Accessibility events were missing")]
    public async Task FrozenModelInvestigationDoesNotSendInputIfStartingEvidenceIsLost(string failure, string reason)
    {
        var rig = new Rig { Ready = failure != "feeds" };
        var modes = new ModeRig();
        var service = rig.Service(() => throw new InvalidOperationException());
        service.ConfigureInvestigation((_, _, _, _) => throw new InvalidOperationException("Unexpected input"),
            () => modes, _ => Task.CompletedTask);
        var model = new TaskCompletionSource<IReadOnlyList<AndroidVisionProposal>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = service.Capture()!;
        var run = AfterModelAsync();
        Assert.Empty(modes.Changes);
        Assert.Empty(rig.Markers);
        switch (failure)
        {
            case "physical": rig.Input = new(1, 0, false); break;
            case "scroll": rig.Event("TYPE_VIEW_SCROLLED", null); break;
            case "picture": rig.Preview.Publish(1, 2, 300, 500, Paint(Viewport), Started); break;
            case "feeds": rig.Ready = true; break;
            case "window": rig.Publish(2, bounds: new(0, 10, 300, 500)); break;
            case "transition": rig.Publish(2, transition: Started / 1_000_000); break;
            case "rotation": rig.Display = rig.Display with { Rotation = 90 }; break;
            case "display": rig.Display = rig.Display with { ShownWidth = 299 }; break;
            case "stream":
                rig.Preview.BeginSession(2);
                rig.Preview.Publish(2, 2, 300, 500, Paint(), Started);
                break;
            case "navigation": rig.Event(AndroidAccessibilityRecords.WindowStateChangedName, null); break;
            case "missing event": rig.Signals.Observe(null); break;
        }
        model.SetResult(failure == "empty" ? [] : [Proposal("Canvas switch", Canvas)]);
        var report = await run;
        Assert.Empty(modes.Changes);
        Assert.Contains(reason, report.Status);
        Assert.Equal("Not run.", report.Swipe);
        Assert.Equal("Not run.", report.TalkBack);
        Assert.Equal("Not run.", report.Tab);
        Assert.Equal("Not run.", report.DirectTouch);
        if (failure is "unaligned" or "empty")
        {
            Assert.Empty(report.Findings);
        }
        else
        {
            var finding = Assert.Single(report.Findings);
            Assert.Equal(0, finding.ProposalIndex);
            // A pass that never ran gives the word the results table gives it.
            Assert.Equal(AndroidReachOutcome.NotRun, finding.ExploreOutcome);
            Assert.Equal(["Not tested in this run."], finding.ExploreByTouch);
        }

        async Task<AndroidInvestigationReport> AfterModelAsync()
        {
            var proposals = await model.Task.WaitAsync(TestContext.Current.CancellationToken);
            var matches = failure == "unaligned"
                ? new AndroidProposalTreeReport("Not aligned", [])
                : new AndroidProposalTreeReport("Fixture tree", proposals.Select(_ => NoMatch).ToArray());
            var plan = AndroidProposalInputPlan.Build(start, proposals, matches);
            return await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task ProposalInputObservationsUseExactNodeAndSourceAndKeepFourMethodsSeparate()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var first = Node(1, new(15, 35, 120, 85)) with { Text = "First switch", Clickable = true, Focusable = true };
        var second = Node(2, Canvas) with { Text = "Second switch", Clickable = true, Focusable = true };
        var other = Node(3, new(40, 245, 120, 295)) with { Text = "Fixture other", Focusable = true };
        var refreshed = new[] { root, other with { Text = "Fixture updated detail", Index = 1 },
            second with { Depth = 3 }, first with { Index = 3, Depth = 2 } };
        int tree = 2, tab = 0;
        long started = Started;
        rig.Publish(tree, nodes: [root, first, second, other]);
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                switch (++tab)
                {
                    case 1: Focus(first, AndroidTalkBackSignals.Focus, true); break;
                    case 2: Focus(second, AndroidInteractionExploration.InputFocus, false); break;
                }
            }
        };
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        AndroidVisionProposal[] proposals =
            [Proposal(first.Text, first.Bounds), Proposal(second.Text, second.Bounds), Proposal("Overlay glyph", first.Bounds)];
        var matching = new AndroidProposalTreeReport("Fixture tree", [Match(first), Match(second), NoMatch]);
        var plan = AndroidProposalInputPlan.Build(start, proposals, matching);
        // A fresh tree during discovery reindexes siblings, changes depth and
        // refreshes an unrelated focusable label outside the proposal points.
        rig.Publish(++tree, nodes: refreshed);
        int explored = 0, swipe = 0, tap = 0;
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            started += 2_000_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                Focus(++explored == 1 ? first : second, AndroidTalkBackSignals.Focus, true);
                rig.Event(AndroidInteractionExploration.ExploreEnd, null, started);
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                // Only the first click comes from its matched Android node.
                rig.Event("TYPE_VIEW_CLICKED", ++tap == 1 ? first : root, started);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", started));
        }, () => modes, _ =>
        {
            var enabling = modes.Changes[^1] == "on";
            rig.Publish(++tree, nodes: refreshed, layer: enabling ? 2 : 0);
            rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, started, windowChanges: 0x90);
            return Task.CompletedTask;
        }, (right, _, _) =>
        {
            started += 2_000_000_000;
            // Swipe 5 returns right, because the left swipes never reached the starting focus.
            Assert.Equal(swipe is < 2 or 4, right);
            switch (++swipe)
            {
                case 1: Focus(refreshed[1], AndroidTalkBackSignals.Focus, true); break;
                case 2: Focus(second, AndroidInteractionExploration.HoverEnter, true); break;
                case 3: Focus(first, AndroidTalkBackSignals.Focus, true); break;
                case 4: Focus(first, AndroidTalkBackSignals.Focus, true); break; // same focus re-emitted
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });
        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        // The right swipes did not come back to the starting focus, so the check after the pass touched the first left stop;
        // that touch put the focus elsewhere, so no swipe was sent.
        Assert.Equal((3, 5, 4, 2), (explored, swipe, tab, tap));
        Assert.Contains("the first stop the left swipes reached, to swipe right once from there to the starting focus, but Explore " +
            "by Touch at (", report.Swipe);
        Assert.Contains("did not verifiably put the focus there, so no swipe was sent", report.Swipe);
        Assert.Equal(["on", "off", "restored"], modes.Changes);
        Assert.Equal([0, 1, 2], report.Findings.Select(finding => finding.ProposalIndex!.Value));
        Assert.Contains("2 focus stops observed; 1 matched", report.Swipe);
        Assert.Contains("left", Assert.Single(report.Findings[0].Swipe));
        Assert.Equal("Not reached: the swipe pass ended without reaching it.", Assert.Single(report.Findings[1].Swipe));
        Assert.Contains("reached at", Assert.Single(report.Findings[0].ExploreByTouch));
        Assert.Contains("this proposal was not verified", Assert.Single(report.Findings[2].ExploreByTouch));
        Assert.StartsWith("Not ", Assert.Single(report.Findings[0].Tab));
        Assert.Contains("on Tab 2; input focus", Assert.Single(report.Findings[1].Tab));
        Assert.Contains("click on the matched node", Assert.Single(report.Findings[0].DirectTouch));
        Assert.Contains("click on another starting node", Assert.Single(report.Findings[1].DirectTouch));
        Assert.Contains("overlaps proposal 1", Assert.Single(report.Findings[2].DirectTouch));
        // A target not tapped is led by the word the results table gives it.
        Assert.StartsWith("Skipped: ", report.Findings[2].DirectTouch[0], StringComparison.Ordinal);
        Assert.All(rig.Markers, marker => Assert.DoesNotContain("Fixture other", marker));

        // The structured outcomes behind the summary come from the same observations, not from the text.
        Assert.Equal((AndroidReachOutcome.Reached, AndroidReachOutcome.Reached, AndroidReachOutcome.NotReached, AndroidTouchOutcome.Click),
            Outcomes(report.Findings[0]));
        Assert.Equal((AndroidReachOutcome.NotReached, AndroidReachOutcome.Reached, AndroidReachOutcome.Reached, AndroidTouchOutcome.ClickElsewhere),
            Outcomes(report.Findings[1]));
        Assert.Equal((AndroidReachOutcome.NoTreeMatch, AndroidReachOutcome.Unclear, AndroidReachOutcome.NoTreeMatch, AndroidTouchOutcome.Skipped),
            Outcomes(report.Findings[2]));
        Assert.StartsWith("TalkBack focused First switch", report.Findings[2].ExploreReason);
        Assert.Contains("overlaps proposal 1", report.Findings[2].TouchReason);

        var summary = AndroidInvestigationSummary.Build(proposals, matching, report, null);
        Assert.Equal("3 of 3 vision targets need manual review. Each is listed below under the method that did not verify it.", summary.Headline);
        Assert.Equal([
            "TalkBack swipe: 1 of 3 reached.",
            "TalkBack Explore by Touch: 2 of 3 reached.",
            "Keyboard Tab: 1 of 3 reached.",
            "Direct touch: 1 of 3 produced an Android click on the matched control.",
            "Looks like a control, but isn't: 0 of 3 had no Android touch action and no response to a tap."], summary.Counts);
        Assert.Equal(["TalkBack: swipe or Explore by Touch", "Keyboard Tab", "Direct touch"],
            summary.NeedsReview.Select(group => group.Method));
        Assert.Equal([
            "2. Second switch: swipe not reached; Explore by Touch reached.",
            "3. Overlay glyph: swipe no tree match (no clear Android tree match, so a swipe stop could not be tied to it); " +
                "Explore by Touch unclear (TalkBack focused First switch (item) at the point)."], summary.NeedsReview[0].Targets);
        Assert.Equal("1. First switch: not reached.", summary.NeedsReview[1].Targets[0]);
        Assert.Equal("2. Second switch: click on another control.", summary.NeedsReview[2].Targets[0]);
        Assert.StartsWith("3. Overlay glyph: skipped (", summary.NeedsReview[2].Targets[1]);
        Assert.Equal(new AndroidInvestigationSummaryRow(3, "Overlay glyph", "No clear match", "No tree match", "Unclear", "No tree match", "Skipped"),
            summary.Rows[2]);
        Assert.Equal("Reached", summary.Rows[0].Explore);
        Assert.StartsWith("First switch (", summary.Rows[0].TreeMatch);

        void Focus(AndroidTreeNode target, string eventName, bool accessibility)
        {
            rig.Event(eventName, target, started);
            rig.Publish(++tree, nodes: refreshed.Select(node => node with
            {
                AccessibilityFocused = accessibility && node.Bounds == target.Bounds,
                Focused = !accessibility && node.Bounds == target.Bounds
            }).ToArray(), at: started + 70_000_000, accessibilityFocused: accessibility, layer: accessibility ? 2 : 0);
        }
    }

    [Fact]
    public async Task APanelOverAnUnnamedDarkeningLayerIsReachedByTouchAndTabAndItsFocusChangeIsNotAWindowChange()
    {
        // The darkening layer under the panel has the class and bounds of the window's own containers and no words, so
        // it is told apart from them by its place in the tree. When keyboard focus leaves the panel's card, Android
        // reports it as a window state change from the card, because the card has a pane title.
        var rig = new Rig();
        AndroidTreeNode Frame(int index, int? parent) => Node(index, Viewport) with
        {
            Parent = parent, Depth = parent is null ? 0 : 1, ClassName = "android.widget.FrameLayout"
        };
        var root = Frame(0, null);
        var content = Frame(1, 0);
        var layer = Frame(2, 0) with { Clickable = true };
        var card = Node(3, new(30, 150, 270, 350)) with
        {
            Parent = 2, Depth = 2, ClassName = "android.widget.LinearLayout", PaneTitle = "Fixture panel", Clickable = true,
            Focusable = true
        };
        var close = Node(4, new(50, 250, 250, 300)) with
        {
            Parent = 3, Depth = 3, ClassName = "android.widget.Button", Text = "Fixture close", Clickable = true, Focusable = true
        };
        AndroidTreeNode[] nodes = [root, content, layer, card, close];
        int tree = 2, tab = 0;
        long started = Started;
        rig.Publish(tree, nodes: nodes);
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                switch (++tab)
                {
                    case 1: Focus(card, AndroidInteractionExploration.InputFocus, false); break;
                    case 2:
                        Focus(close, AndroidInteractionExploration.InputFocus, false);
                        rig.Event(AndroidAccessibilityRecords.WindowStateChangedName, card with { Focused = false }, started);
                        break;
                }
            }
        };
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        AndroidVisionProposal[] proposals = [Proposal(close.Text, close.Bounds)];
        var plan = AndroidProposalInputPlan.Build(start, proposals, new("Fixture tree", [Match(close)]));
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            started += 2_000_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                Focus(close, AndroidTalkBackSignals.Focus, true);
                rig.Event(AndroidInteractionExploration.ExploreEnd, null, started);
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event("TYPE_VIEW_CLICKED", close, started);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", started));
        }, () => modes, _ =>
        {
            rig.Publish(++tree, nodes: nodes, layer: modes.Changes[^1] == "on" ? 2 : 0);
            rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, started, windowChanges: 0x90);
            return Task.CompletedTask;
        }, (_, _, _) =>
        {
            started += 2_000_000_000;
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });
        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        var status = report.Status + " | " + string.Join(" | ", rig.Markers);
        Assert.True(!status.Contains("window change", StringComparison.Ordinal), status);
        var finding = Assert.Single(report.Findings);
        Assert.True(finding.ExploreByTouch.Any(line => line.Contains("reached at", StringComparison.Ordinal)),
            string.Join(" | ", finding.ExploreByTouch) + " | " + status);
        Assert.True(finding.Tab.Any(line => line.Contains("on Tab 2", StringComparison.Ordinal)), string.Join(" | ", finding.Tab) + " | " + status);
        Assert.True(tab >= 2, status);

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

    [Fact]
    public void APanesOwnStateChangeIsNotAWindowChangeButItsOpeningClosingOrRenamingIs()
    {
        var card = Node(3, new(30, 150, 270, 350)) with { ClassName = "android.widget.LinearLayout", PaneTitle = "Fixture panel" };
        AndroidInteractionSnapshot Snapshot(params AndroidTreeNode[] nodes)
        {
            var rig = new Rig();
            rig.Publish(2, nodes: nodes);
            return rig.Service(() => throw new InvalidOperationException()).Capture()!;
        }
        var snapshot = Snapshot(Node(0, Viewport), card);
        AndroidAccessibilityEvent Change(int types, AndroidAccessibilityNode source, int window = 0) => new()
        {
            Index = 1, EventType = 32, EventTypeName = AndroidAccessibilityRecords.WindowStateChangedName, EventTimeMilliseconds = 1,
            ReceivedPhoneNanoseconds = 1, HandledPhoneNanoseconds = 1, WindowId = window == 0 ? App.Id : window,
            PackageName = PackageName, Source = source, ContentChangeTypes = types
        };
        Assert.True(AndroidInteractionExploration.PaneStateChange(Change(0, card), snapshot, snapshot));
        Assert.True(AndroidInteractionExploration.PaneStateChange(Change(0x40, card), snapshot, snapshot));
        Assert.False(AndroidInteractionExploration.PaneStateChange(Change(0x10, card), snapshot, snapshot));
        Assert.False(AndroidInteractionExploration.PaneStateChange(Change(0x20, card), snapshot, snapshot));
        Assert.False(AndroidInteractionExploration.PaneStateChange(Change(0x8, card), snapshot, snapshot));
        Assert.False(AndroidInteractionExploration.PaneStateChange(Change(0, card, window: App.Id + 1), snapshot, snapshot));
        Assert.False(AndroidInteractionExploration.PaneStateChange(Change(0, card with { PaneTitle = null }), snapshot, snapshot));
        Assert.False(AndroidInteractionExploration.PaneStateChange(Change(0, card with { Bounds = Viewport }), snapshot, snapshot));
        // A pane that was not on the starting screen is a window change.
        var before = Snapshot(Node(0, Viewport));
        Assert.False(AndroidInteractionExploration.PaneStateChange(Change(0, card), before, snapshot));
    }

    [Fact]
    public async Task ASwipePassStartingOnTheLastStopReturnsRightToReachIt()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var title = Node(1, new(20, 100, 280, 140)) with { Text = "Fixture title" };
        var cancel = Node(2, new(150, 210, 210, 290)) with { Text = "Fixture cancel", Clickable = true, Focusable = true };
        var ok = Node(3, new(215, 210, 275, 290)) with { Text = "Fixture ok", Clickable = true, Focusable = true };
        AndroidTreeNode[] nodes = [root, title, cancel, ok];
        AndroidTreeNode[] order = [title, cancel, ok];
        int tree = 2, explored = 0, swipes = 0, at = -1;
        long started = Started;
        rig.Publish(tree, nodes: nodes);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(cancel.Text, cancel.Bounds), Proposal(ok.Text, ok.Bounds)],
            new("Fixture tree", [Match(cancel), Match(ok)]));
        var modes = new ModeRig();
        var directions = new List<bool>();
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            started += 2_000_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                // Explore by Touch leaves TalkBack focus on OK, the last stop in swipe order.
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                Focus(at = ++explored);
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
            swipes++;
            directions.Add(right);
            var next = at + (right ? 1 : -1);
            if (next >= 0 && next < order.Length)
            {
                Focus(at = next);
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", started));
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Equal([true, false, false, false, true, true], directions);
        Assert.Contains("on swipe 2 (left)", Assert.Single(report.Findings[0].Swipe, line => line.Contains("left", StringComparison.Ordinal)));
        Assert.Contains("on swipe 6 (right); accessibility focus", Assert.Single(report.Findings[1].Swipe));
        Assert.Equal(AndroidReachOutcome.Reached, report.Findings[1].SwipeOutcome);
        // The starting focus is named, so a reader knows which item the swipes returned to.
        Assert.Matches(@"The left swipes ended without reaching the starting TalkBack focus, [^,]+ \(\w+\), so right swipes returned to it\.$",
            report.Swipe);

        void Focus(int index)
        {
            var target = order[index];
            rig.Event(AndroidTalkBackSignals.Focus, target, started);
            rig.Publish(++tree, nodes: nodes.Select(node => node with { AccessibilityFocused = node.Bounds == target.Bounds }).ToArray(),
                at: started + 70_000_000, accessibilityFocused: true, layer: 2);
        }
    }

    [Fact]
    public async Task WholeWindowHoverTrailingSkipAndScrollAfterTabAreReportedWithTheirCause()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var first = Node(1, new(15, 35, 103, 75)) with { Text = "First switch", Clickable = true };
        var second = Node(2, Canvas) with { Text = "Second switch", Clickable = true };
        rig.Publish(2, nodes: [root, first, second]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(first.Text, first.Bounds), Proposal(second.Text, second.Bounds)],
            new("Fixture tree", [Match(first), Match(second)]));
        long started = Started;
        var explored = 0;
        var modes = new ModeRig
        {
            // A pager brings off-screen content in after the key: no focus
            // event, only a scroll of a view covering the whole window.
            OnTab = () => rig.Event("TYPE_VIEW_SCROLLED", root, started, maxScrollX: 300)
        };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            started += 2_000_000_000;
            if (kind == AndroidInvestigationInput.Explore)
            {
                explored++;
                rig.Event(AndroidInteractionExploration.ExploreStart, null, started);
                rig.Event(AndroidInteractionExploration.HoverEnter, root, started);
                rig.Event(AndroidInteractionExploration.ExploreEnd, null, started);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", started));
        }, () => modes, _ => Task.CompletedTask);
        // The later point no longer matches uniquely, so it is skipped after
        // the only sampled point.
        rig.Publish(3, nodes: [root, first, second with { Bounds = new(75, 300, 175, 332) }]);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Equal(1, explored);
        Assert.Contains("1 point samples completed; 1 corroborated as touch exploration; 0 mapped focus observations.", report.TalkBack);
        Assert.Contains("At 1 of them, Android reported the hover only on a view covering the whole app window", report.TalkBack);
        Assert.Contains("1 points skipped", report.TalkBack);
        Assert.DoesNotContain("not yet sampled", report.TalkBack);
        Assert.Contains("hover only on a view covering the whole app window, not on an item at the point, " +
            "and no TalkBack accessibility focus event followed", Assert.Single(report.Findings[0].ExploreByTouch));
        Assert.Contains("Android reported a view covering the whole app window scrolling sideways (event", report.Status);
        Assert.EndsWith("Remaining input was not sent. The last action before this stop was Tab 1.", report.Status);
        Assert.Contains("1 Tab keys sent", report.Tab);
        Assert.Equal("Not run.", report.DirectTouch);
        Assert.Equal(["on", "off", "restored"], modes.Changes);
        // A pass that stopped early, or never ran, is "not tested" rather than "not reached".
        Assert.Equal((AndroidReachOutcome.NotRun, AndroidReachOutcome.NotReached, AndroidReachOutcome.NotRun, AndroidTouchOutcome.NotRun),
            Outcomes(report.Findings[0]));
        Assert.Equal("Android reported the hover only on a view covering the whole app window", report.Findings[0].ExploreReason);
        Assert.Equal(AndroidReachOutcome.Skipped, report.Findings[1].ExploreOutcome);
        Assert.NotNull(report.Findings[1].ExploreReason);
        // The skipped target's line leads with the word the results table gives it.
        Assert.Equal($"{AndroidInvestigationSummary.Word(AndroidReachOutcome.Skipped)}: {report.Findings[1].ExploreReason}.",
            Assert.Single(report.Findings[1].ExploreByTouch));
    }

    private static (AndroidReachOutcome, AndroidReachOutcome, AndroidReachOutcome, AndroidTouchOutcome) Outcomes(
        AndroidInvestigationFinding finding) => (finding.SwipeOutcome, finding.ExploreOutcome, finding.TabOutcome, finding.TouchOutcome);

    [Fact]
    public void AStopOffTheScreenGivesItsBoundsAsAndroidReportedThemAndSaysWhenTheyHaveNoArea()
    {
        AndroidTreeNode Button(int left, int right) => new()
        {
            Index = 3,
            ClassName = "android.widget.Button",
            Bounds = new AndroidNodeBounds(left, 1370, right, 1487),
            Text = "Fixture offer",
            ImportantForAccessibility = true,
            VisibleToUser = false,
            Enabled = true,
            Actions = [],
            Checked = "unchecked"
        };

        var inverted = AndroidInteractionExploration.HiddenStop("Tab 6", Button(1403, 1041), 423, 252);
        var placed = AndroidInteractionExploration.HiddenStop("Tab 6", Button(39, 330), 423, 252);

        Assert.StartsWith("Tab 6 reached \"Fixture offer\" (Button; Android reported its bounds as 1403,1370 to 1041,1487, which " +
            "have no area, so they mark no place on the screen), which Android reported as not visible on screen", inverted);
        Assert.StartsWith("Tab 6 reached \"Fixture offer\" (Button; Android reported its bounds as 39,1370 to 330,1487), which " +
            "Android reported as not visible on screen", placed);
    }

    [Fact]
    public void SummaryReportsEveryTargetReachedOnlyWhenAllFourMethodsVerifiedIt()
    {
        var item = new AndroidInteractionCandidate("Fixture play", "Click", [new(0, 0, 10, 10)], true, 4, "Button");
        AndroidInvestigationFinding Finding(int index, AndroidTouchOutcome touch) => new(item, [], [], [])
        {
            ProposalIndex = index,
            SwipeOutcome = AndroidReachOutcome.Reached,
            ExploreOutcome = AndroidReachOutcome.Reached,
            TabOutcome = AndroidReachOutcome.Reached,
            TouchOutcome = touch
        };
        AndroidVisionProposal[] proposals = [Proposal("Fixture play", new(0, 0, 10, 10)), Proposal("Fixture stop", new(10, 0, 20, 10))];
        AndroidInvestigationReport Run(params AndroidInvestigationFinding[] findings) =>
            new("Investigation finished on the selected viewport.", "", "", "", "", findings, null, null, null);

        var all = AndroidInvestigationSummary.Build(proposals, null,
            Run(Finding(0, AndroidTouchOutcome.Click), Finding(1, AndroidTouchOutcome.Click)), null);
        Assert.StartsWith("All 2 vision targets were reached by TalkBack swipe, Explore by Touch and Tab, and each tap", all.Headline);
        Assert.Empty(all.NeedsReview);
        var one = AndroidInvestigationSummary.Build([proposals[0]], null, Run(Finding(0, AndroidTouchOutcome.Click)), null);
        Assert.StartsWith("The 1 vision target was reached by TalkBack swipe, Explore by Touch and Tab, and its tap produced " +
            "an Android click on the matched control.", one.Headline);
        Assert.All(all.Rows, row => Assert.Equal("Not compared", row.TreeMatch));

        var pictureOnly = AndroidInvestigationSummary.Build(proposals, null,
            Run(Finding(0, AndroidTouchOutcome.Click), Finding(1, AndroidTouchOutcome.PictureOnly) with { TouchReason = null }), null);
        Assert.StartsWith("1 of 2 vision targets needs manual review.", pictureOnly.Headline);
        Assert.Equal("2. Fixture stop: picture change only.", Assert.Single(Assert.Single(pictureOnly.NeedsReview).Targets));

        // Only a tap with no Android touch action at the point and no response is a look-alike.
        var silent = AndroidInvestigationSummary.Build(proposals, null,
            Run(Finding(0, AndroidTouchOutcome.NoResponse) with { TouchDeclaredAtTap = true },
                Finding(1, AndroidTouchOutcome.NoResponse) with { TouchDeclaredAtTap = false }), null);
        Assert.Equal([AndroidInvestigationSummary.TouchMethod, AndroidInvestigationSummary.LookAlikeGroup],
            silent.NeedsReview.Select(group => group.Method));
        Assert.Equal("2. Fixture stop: no Android touch action at the tapped point; no response to the tap.",
            Assert.Single(silent.NeedsReview[1].Targets));
        Assert.EndsWith("1 of 2 had no Android touch action and no response to a tap.", silent.Counts[^1]);
        var untapped = AndroidInvestigationSummary.Build(proposals, null,
            Run(Finding(0, AndroidTouchOutcome.Click), Finding(1, AndroidTouchOutcome.NoResponse)), null);
        Assert.DoesNotContain(AndroidInvestigationSummary.LookAlikeGroup, untapped.NeedsReview.Select(group => group.Method));

        // A proposal with no input finding at all is listed, never assumed reached.
        var missing = AndroidInvestigationSummary.Build(proposals, null, Run(Finding(0, AndroidTouchOutcome.Click)), null);
        Assert.Equal(new AndroidInvestigationSummaryRow(2, "Fixture stop", "Not compared", "Not tested", "Not tested", "Not tested", "Not tested"),
            missing.Rows[1]);
        Assert.Equal(3, missing.NeedsReview.Count);

        var untested = AndroidInvestigationSummary.Build(proposals, null, null, "No phone input was sent.");
        Assert.Equal("No input was tested on the 2 vision targets. No phone input was sent.", untested.Headline);
        Assert.Empty(untested.Counts);
    }

    [Theory]
    [InlineData(0, 400, 0, 0, 300, 500, "Android reported a view covering the whole app window scrolling vertically (event 7).")]
    [InlineData(300, 0, 0, 0, 300, 500, "Android reported a view covering the whole app window scrolling sideways (event 7).")]
    [InlineData(300, 400, 0, 0, 300, 500, "Android reported a view covering the whole app window scrolling (event 7).")]
    [InlineData(0, 400, 0, 100, 300, 300, "Android reported an app view scrolling vertically (event 7).")]
    public void ScrollStopsDescribeTheScrolledViewWithoutGuessingTheAxis(int maxX, int maxY, int left, int top, int right,
        int bottom, string expected)
    {
        var entry = new AndroidAccessibilityEvent
        {
            Index = 7, EventType = 4096, EventTypeName = "TYPE_VIEW_SCROLLED", EventTimeMilliseconds = 1, ReceivedPhoneNanoseconds = 1,
            HandledPhoneNanoseconds = 1, WindowId = App.Id, MaxScrollX = maxX, MaxScrollY = maxY, ScrollDeltaX = -1, ScrollDeltaY = -1,
            Source = Node(0, new(left, top, right, bottom))
        };
        Assert.Equal(expected, AndroidInteractionExploration.ScrollReport(entry, App.Bounds));
    }

    [Theory]
    [InlineData("moved", "Android match could not be uniquely reverified")]
    [InlineData("duplicate", "Android match could not be uniquely reverified")]
    [InlineData("local pixels", "picture at this point changed")]
    [InlineData("new hit", "Android touch targets at this point changed")]
    public async Task ProposalWithLocalDriftIsSkippedWithoutBlockingAnUnchangedPoint(string change, string reason)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var first = Node(1, new(15, 35, 103, 75)) with { Text = "First switch", Clickable = true };
        var second = Node(2, Canvas) with { Text = "Second switch", Clickable = true };
        rig.Publish(2, nodes: [root, first, second]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(first.Text, first.Bounds), Proposal(second.Text, second.Bounds)],
            new("Fixture tree", [change == "new hit" ? NoMatch : Match(first), Match(second)]));
        var modes = new ModeRig();
        var points = new List<AndroidInvestigationInput>();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind is AndroidInvestigationInput.Explore or AndroidInvestigationInput.Tap)
            {
                Assert.Equal((125, 161), (point.X, point.Y));
                points.Add(kind);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask);
        switch (change)
        {
            case "moved":
                rig.Publish(3, nodes: [root, first with { Bounds = new(15, 80, 103, 120) }, second]);
                break;
            case "duplicate":
                rig.Publish(3, nodes: [root, first, second, first with { Index = 3 }]);
                break;
            case "local pixels":
                rig.Preview.Publish(1, 2, 300, 500, Paint(first.Bounds), Started);
                break;
            case "new hit":
                rig.Publish(3, nodes: [root, first, second, Node(3, first.Bounds) with { Clickable = true, Text = "New switch" }]);
                break;
        }

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Equal([AndroidInvestigationInput.Explore, AndroidInvestigationInput.Tap], points);
        Assert.Contains("2 Tab keys sent", report.Tab);
        Assert.Contains(reason, Assert.Single(report.Findings[0].ExploreByTouch));
        Assert.Contains(reason, Assert.Single(report.Findings[0].DirectTouch));
        Assert.Equal(["on", "off", "restored"], modes.Changes);
    }

    [Theory]
    [InlineData("labels and identifiers")]
    [InlineData("video positions")]
    [InlineData("tree-only positions")]
    public async Task BottomVideoAndUnverifiableTreeMatchesDoNotStopStableControls(string change)
    {
        var rig = new Rig();
        var video = new AndroidNodeBounds(0, 360, 300, 500);
        var first = Node(1, new(15, 35, 104, 75)) with { Text = "First fixture switch", Clickable = true };
        var second = Node(2, Canvas) with { Text = "Second fixture switch", Clickable = true };
        var boxes = Enumerable.Range(0, 3).Select(i =>
            new AndroidNodeBounds(10 + i * 90, change == "video positions" ? 375 : 230, 85 + i * 90,
                change == "video positions" ? 405 : 260)).ToArray();
        var changing = boxes.Select((box, i) => Node(i + 3, box) with
            { Text = $"Fixture item {i}", UniqueId = $"fixture-original-{i}", Clickable = true }).ToArray();
        var root = Node(0, Viewport);
        AndroidTreeNode[] original = [first, second, .. changing];
        var updated = changing.Select((node, i) => change == "labels and identifiers"
            ? i switch
            {
                0 => node with { Text = "Updated fixture item" },
                1 => node with { UniqueId = "fixture-recreated" },
                _ => node with { ContentDescription = "Updated fixture description" }
            }
            : node with
            {
                Bounds = node.Bounds with { Top = node.Bounds.Top + 60, Bottom = node.Bounds.Bottom + 60 }
            }).ToArray();
        long tree = 2;
        rig.Publish(tree, nodes: [root, .. original]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, original.Select(node => Proposal(node.Text, node.Bounds)).ToArray(),
            new("Fixture tree", original.Select(Match).ToArray()));
        ulong frame = 1;
        for (int i = 0; i < 6; i++)
        {
            PublishVideo();
        }
        var explore = new List<int>();
        var taps = new List<int>();
        var tabs = 0;
        long actionTime = Started;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs == 1)
                {
                    rig.Event(AndroidInteractionExploration.InputFocus, second, actionTime);
                    PublishTree(focusSecond: true);
                }
            }
        };
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            actionTime += 2_000_000_000;
            PublishVideo();
            if (kind == AndroidInvestigationInput.Explore)
            {
                explore.Add(point.Y);
                // The first sample causes a refresh. Three of five original
                // exact keys disappear while the static picture is unchanged.
                if (explore.Count == 1)
                {
                    PublishTree();
                }
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                taps.Add(point.Y);
                rig.Event("TYPE_VIEW_CLICKED", point.Y == 55 ? first : second, actionTime);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", actionTime));
        }, () => modes, _ => Task.CompletedTask, (_, _, _) => throw new InvalidOperationException("No starting TalkBack focus"));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        Assert.Contains("Repeated visual motion", report.MotionNotice);
        Assert.Contains("no single starting TalkBack focus", report.Swipe);
        // The Explore by Touch pass samples the two stable controls; the swipe pass then touches each target with a node
        // shown once to give TalkBack a starting focus, and no focus event follows in this rig.
        Assert.Equal([55, 161], explore.Take(2));
        Assert.Contains("did not give a single TalkBack focus to start from", report.Swipe);
        Assert.Contains("on Tab 1; input focus", Assert.Single(report.Findings[1].Tab));
        Assert.Equal([55, 161], taps);
        Assert.All(report.Findings.Take(2), finding => Assert.Contains("click on the matched node", Assert.Single(finding.DirectTouch)));
        Assert.All(report.Findings.Skip(2), finding =>
        {
            Assert.Contains("Android match could not be uniquely reverified", Assert.Single(finding.ExploreByTouch));
            Assert.Contains("Android match could not be uniquely reverified", Assert.Single(finding.DirectTouch));
        });
        Assert.Equal(["on", "off", "restored"], modes.Changes);

        void PublishTree(bool focusSecond = false) =>
            rig.Publish(++tree, nodes: [root, first, second with { Focused = focusSecond }, .. updated], at: actionTime + 70_000_000);

        void PublishVideo()
        {
            var level = frame % 2 == 1 ? (byte)220 : (byte)60;
            rig.Preview.Publish(1, ++frame, 300, 500, Paint(video, level, level, level), Started + (long)frame * 180_000_000);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PictureChangesJustAfterEachSpeechLineAreReportedApartFromVideo(bool afterSpeech)
    {
        var rig = new Rig();
        // A box at the bottom of the window whose content changes just after
        // TalkBack begins each speech line, as its speech output shown on
        // screen does; or, without speech, as a video would.
        var box = new AndroidNodeBounds(40, 440, 260, 480);
        var first = Node(1, new(15, 35, 104, 75)) with { Text = "First fixture switch", Clickable = true };
        var second = Node(2, Canvas) with { Text = "Second fixture switch", Clickable = true };
        rig.Publish(2, nodes: [Node(0, Viewport), first, second]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var spoken = new List<AndroidTalkBackFragment>();
        service.ConfigureQuietWatch(TimeSpan.Zero, speech: () => afterSpeech ? spoken.ToArray() : []);
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(first.Text, first.Bounds), Proposal(second.Text, second.Bounds)],
            new("Fixture tree", [Match(first), Match(second)]));
        ulong frame = 1;
        for (int i = 0; i < 6; i++)
        {
            PublishBox();
        }
        long actionTime = Started;
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            actionTime += 2_000_000_000;
            PublishBox();
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event("TYPE_VIEW_CLICKED", point.Y == 55 ? first : second, actionTime);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", actionTime));
        }, () => modes, _ => Task.CompletedTask, (_, _, _) => throw new InvalidOperationException("No starting TalkBack focus"));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        Assert.All(report.Findings, finding => Assert.Contains("click on the matched node", Assert.Single(finding.DirectTouch)));
        if (afterSpeech)
        {
            Assert.Null(report.MotionNotice);
            Assert.Contains("within 0.6 s after TalkBack began speaking, as TalkBack's own speech output shown on screen does",
                report.SpeechOutputNotice);
        }
        else
        {
            Assert.Contains("Repeated visual motion", report.MotionNotice);
            Assert.Null(report.SpeechOutputNotice);
        }

        void PublishBox()
        {
            var level = frame % 2 == 1 ? (byte)220 : (byte)60;
            var time = Started + (long)(frame + 1) * 180_000_000;
            spoken.Add(new($"fixture-{frame}", "Fixture speech", null, null, null, "event", (time - 100_000_000) / 1000, time, 1));
            rig.Preview.Publish(1, ++frame, 300, 500, Paint(box, level, level, level), time);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PictureChangesJustAfterEachInputAreReportedApartFromVideo(bool afterInput)
    {
        var rig = new Rig();
        // A box whose content flickers for half a second just after each
        // input, as press feedback or a transition does; or, without that,
        // keeps changing through each input, as a video would.
        var box = new AndroidNodeBounds(40, 440, 260, 480);
        var first = Node(1, new(15, 35, 104, 75)) with { Text = "First fixture switch", Clickable = true };
        var second = Node(2, Canvas) with { Text = "Second fixture switch", Clickable = true };
        rig.Publish(2, nodes: [Node(0, Viewport), first, second]);
        var service = rig.Service(() => throw new InvalidOperationException());
        service.ConfigureQuietWatch(TimeSpan.Zero);
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(first.Text, first.Bounds), Proposal(second.Text, second.Bounds)],
            new("Fixture tree", [Match(first), Match(second)]));
        ulong frame = 1;
        long actionTime = Started;
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            actionTime += 2_000_000_000;
            var (from, until) = afterInput ? (100_000_000L, 600_000_000L) : (-1_200_000_000L, 500_000_000L);
            for (var time = actionTime + from; time <= actionTime + until; time += 160_000_000)
            {
                var level = frame % 2 == 1 ? (byte)220 : (byte)60;
                rig.Preview.Publish(1, ++frame, 300, 500, Paint(box, level, level, level), time);
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event("TYPE_VIEW_CLICKED", point.Y == 55 ? first : second, actionTime);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", actionTime));
        }, () => modes, _ => Task.CompletedTask, (_, _, _) => throw new InvalidOperationException("No starting TalkBack focus"));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        Assert.All(report.Findings, finding => Assert.Contains("click on the matched node", Assert.Single(finding.DirectTouch)));
        if (afterInput)
        {
            Assert.Null(report.MotionNotice);
            Assert.Contains("within 1 s after the recorder sent input and stopped within 1 s, as press feedback",
                report.InputResponseNotice);
        }
        else
        {
            Assert.Contains("Repeated visual motion", report.MotionNotice);
            Assert.Null(report.InputResponseNotice);
        }
        Assert.Null(report.SpeechOutputNotice);
    }

    [Fact]
    public async Task VideoStartingDuringASwipeDoesNotPreventTabOrDirectTouch()
    {
        var rig = new Rig();
        var video = new AndroidNodeBounds(0, 240, 300, 500);
        var root = Node(0, Viewport);
        var button = Node(1, Canvas) with { Text = "Fixture switch", Clickable = true, AccessibilityFocused = true };
        var playerControl = Node(2, new(160, 300, 250, 365)) with { Text = "Fixture media control", Clickable = true };
        var uncertain = new AndroidNodeBounds(45, 300, 125, 365);
        rig.Publish(2, nodes: [root, button, playerControl], accessibilityFocused: true);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start,
            [Proposal(button.Text, button.Bounds), Proposal(playerControl.Text, playerControl.Bounds), Proposal("Fixture painted glyph", uncertain)],
            new("Fixture tree", [Match(button), Match(playerControl), NoMatch]));
        var modes = new ModeRig();
        var taps = new List<(int, int)>();
        int swipes = 0, tabs = 0, observations = 0;
        ulong frame = 1;
        long phoneTime = Started;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tab)
            {
                tabs++;
                PublishVideo();
                return Task.FromResult(new CompanionNavigationReply(1, "ready", phoneTime));
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                taps.Add((point.X, point.Y));
                var actionTime = phoneTime;
                if (point.Y < video.Top)
                {
                    rig.Event("TYPE_VIEW_CLICKED", button, actionTime);
                }
                PublishVideo();
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", actionTime));
            }
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", phoneTime));
        }, () => modes, _ => Task.CompletedTask, (_, _, _) =>
        {
            swipes++;
            PublishVideo();
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", phoneTime));
        }, settleMotion: _ =>
        {
            observations++;
            Assert.Equal(1, swipes);
            Assert.Equal(0, tabs);
            Assert.Empty(taps);
            for (int i = 0; i < 4; i++)
            {
                PublishVideo();
            }
            return Task.CompletedTask;
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Equal(1, observations);
        Assert.Equal(2, swipes);
        Assert.Equal(2, tabs);
        Assert.Equal([(125, 161), (205, 332)], taps);
        Assert.Contains("Investigation finished", report.Status);
        Assert.Contains("Repeated visual motion", report.MotionNotice);
        Assert.Contains("3 point samples completed", report.TalkBack);
        Assert.Contains("2 swipes completed", report.Swipe);
        Assert.Contains("2 Tab keys sent", report.Tab);
        Assert.Contains("2 completed taps", report.DirectTouch);
        Assert.Contains("click on the matched node", Assert.Single(report.Findings[0].DirectTouch));
        Assert.Contains("motion at the sampled region prevented", Assert.Single(report.Findings[1].DirectTouch));
        Assert.Empty(report.Findings[1].TapPictures);
        Assert.Contains("fixed Android touch target could not be verified", Assert.Single(report.Findings[2].DirectTouch));
        Assert.Equal(["on", "off", "restored"], modes.Changes);

        void PublishVideo()
        {
            var level = frame % 2 == 1 ? (byte)210 : (byte)60;
            phoneTime += 180_000_000;
            rig.Preview.Publish(1, ++frame, 300, 500, Paint(video, level, level, level), phoneTime);
        }
    }

    [Theory]
    [InlineData("static replacement", "picture changed substantially during discovery")]
    [InlineData("navigation during observation", "Android reported a window change")]
    [InlineData("navigation", "Android reported a window change")]
    [InlineData("scroll", "Android reported an app view scrolling (event")]
    [InlineData("physical input", "Physical phone input was detected")]
    public async Task DetectedMotionDoesNotPermitUnrelatedDriftOrLostScope(string change, string reason)
    {
        var rig = new Rig();
        var video = new AndroidNodeBounds(0, 240, 300, 500);
        var button = Node(1, Canvas) with { Text = "Fixture switch", Clickable = true };
        rig.Publish(2, nodes: [Node(0, Viewport), button]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(button.Text, button.Bounds)], new("Fixture tree", [Match(button)]));
        var modes = new ModeRig();
        int observations = 0;
        var observe = change is "static replacement" or "navigation during observation";
        service.ConfigureInvestigation((_, _, _, _) => throw new InvalidOperationException("Input was not safe"),
            () => modes, _ => Task.CompletedTask, settleMotion: _ =>
            {
                observations++;
                if (change == "navigation during observation")
                {
                    rig.Event(AndroidAccessibilityRecords.WindowStateChangedName, null);
                }
                return Task.CompletedTask;
            });
        for (ulong frame = 2; frame <= 7; frame++)
        {
            var picture = Paint(video, frame % 2 == 0 ? (byte)220 : (byte)60);
            if (observe && frame == 7)
            {
                Colour(picture, new(0, 0, 300, 120), 255, 255, 255);
            }
            rig.Preview.Publish(1, frame, 300, 500, picture, Started + (long)frame * 180_000_000);
        }
        Assert.True(rig.Preview.MotionAt(rig.Preview.Current)!.AtPixel(150, 420));
        Assert.False(rig.Preview.MotionAt(rig.Preview.Current)!.AtPixel(150, 60));
        switch (change)
        {
            case "navigation": rig.Event(AndroidAccessibilityRecords.WindowStateChangedName, null); break;
            case "scroll": rig.Event("TYPE_VIEW_SCROLLED", null); break;
            case "physical input": rig.Input = new(1, 0, true); break;
        }

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains(reason, report.Status);
        Assert.Equal("Not run.", report.Tab);
        Assert.Equal("Not run.", report.DirectTouch);
        Assert.Equal(observe ? 1 : 0, observations);
        Assert.Empty(modes.Changes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CardVideoWithCutsDuringDiscoveryDoesNotStopStableControls(bool staticChange)
    {
        var rig = new Rig();
        // A feed card player. Its scenes change every 1.2 seconds, so the
        // short history never sees three transitions with a reversal.
        var video = new AndroidNodeBounds(50, 250, 250, 420);
        var root = Node(0, Viewport);
        var first = Node(1, new(15, 35, 103, 75)) with { Text = "First switch", Clickable = true };
        var second = Node(2, Canvas) with { Text = "Second switch", Clickable = true };
        rig.Publish(2, nodes: [root, first, second]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(first.Text, first.Bounds), Proposal(second.Text, second.Bounds)],
            new("Fixture tree", [Match(first), Match(second)]));
        byte[] scenes = [30, 140, 230, 90, 200, 60];
        ulong frame = 1;
        long phoneTime = Started;
        // Discovery: the model call takes several seconds while the video plays.
        for (int i = 0; i < 48; i++)
        {
            PublishVideo(staticChange && i >= 20);
        }
        Assert.False(rig.Preview.MotionAt(rig.Preview.Current)!.AtPixel(150, 330));
        var modes = new ModeRig();
        var taps = new List<int>();
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            PublishVideo(staticChange);
            if (kind == AndroidInvestigationInput.Tap)
            {
                taps.Add(point.Y);
                rig.Event("TYPE_VIEW_CLICKED", point.Y == 55 ? first : second, phoneTime);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", phoneTime));
        }, () => modes, _ => Task.CompletedTask, (_, _, _) => throw new InvalidOperationException("No starting TalkBack focus"),
            settleMotion: _ =>
            {
                PublishVideo(staticChange);
                return Task.CompletedTask;
            });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        if (staticChange)
        {
            Assert.Contains("picture changed substantially during discovery. About", report.Status);
            var area = System.Text.RegularExpressions.Regex.Match(report.Status, @"within \((\d+), (\d+)\) to \((\d+), (\d+)\)");
            Assert.True(area.Success, report.Status);
            Assert.InRange(int.Parse(area.Groups[2].Value), 450, 460);
            Assert.InRange(int.Parse(area.Groups[4].Value), 490, 500);
            Assert.Equal("Not run.", report.TalkBack);
            Assert.Equal("Not run.", report.Tab);
            Assert.Equal("Not run.", report.DirectTouch);
            Assert.Empty(modes.Changes);
            return;
        }
        Assert.Contains("Investigation finished", report.Status);
        Assert.Contains("Repeated visual motion, such as video or animation, was detected over about", report.MotionNotice);
        Assert.Contains("2 point samples completed", report.TalkBack);
        Assert.DoesNotContain("Not run.", report.Tab);
        Assert.Equal([55, 161], taps);
        Assert.All(report.Findings, finding => Assert.Contains("click on the matched node", Assert.Single(finding.DirectTouch)));
        Assert.Equal(["on", "off", "restored"], modes.Changes);

        void PublishVideo(bool changedFooter)
        {
            phoneTime += 150_000_000;
            var level = scenes[(int)(frame++ / 8 % (ulong)scenes.Length)];
            var picture = Paint(video, level, level, level);
            if (changedFooter)
            {
                Colour(picture, new(0, 450, 300, 500), 255, 255, 255);
            }
            rig.Preview.Publish(1, frame, 300, 500, picture, phoneTime);
        }
    }

    [Theory]
    [InlineData("same place", "click on the matched node (event")]
    [InlineData("other bounds", "the matched Android node was not uniquely identified")]
    public async Task ClickFromAControlThatRelabelledItselfIsAttributedOnlyByItsExactPlace(string source, string expected)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var pause = Node(1, new(15, 35, 103, 75)) with { Text = "Pause motion", Clickable = true };
        rig.Publish(2, nodes: [root, pause]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(pause.Text, pause.Bounds)], new("Fixture tree", [Match(pause)]));
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                // The click handler relabels the button before Android reports the click.
                var resumed = pause with { Text = "Resume motion" };
                rig.Event("TYPE_VIEW_CLICKED", source == "same place" ? resumed : resumed with { Bounds = new(15, 35, 103, 76) }, Started);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => new ModeRig(), _ => Task.CompletedTask, (_, _, _) => throw new InvalidOperationException("No starting TalkBack focus"));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var touch = Assert.Single(Assert.Single(report.Findings).DirectTouch);
        Assert.Contains(expected, touch);
        Assert.Equal(source == "same place", touch.Contains("label changed from \"Pause motion\" to \"Resume motion\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FocusHighlightsAndroidReportsDoNotBlockTapPoints(bool reported)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var title = Node(1, new(15, 35, 285, 75)) with { Text = "Fixture title", AccessibilityFocused = reported };
        var button = Node(2, new(100, 100, 200, 140)) with { Text = "Fixture action", Clickable = true };
        // The starting picture has TalkBack's outline around the title.
        var outlined = Paint(Viewport, 250, 250, 250);
        Colour(outlined, title.Bounds, 0, 200, 0);
        Colour(outlined, new(19, 39, 281, 71), 250, 250, 250);
        rig.Preview.Publish(1, 2, 300, 500, outlined, Started - 40_000_000);
        rig.Publish(2, nodes: [root, title, button], accessibilityFocused: reported);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(title.Text, title.Bounds), Proposal(button.Text, button.Bounds)],
            new("Fixture tree", [Match(title), Match(button)]));
        var taps = new List<int>();
        ulong frame = 2;
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tab && frame == 2)
            {
                // TalkBack is off: its outline is gone and the button shows keyboard focus shading.
                var shaded = Paint(Viewport, 250, 250, 250);
                Colour(shaded, button.Bounds, 190, 190, 190);
                rig.Preview.Publish(1, ++frame, 300, 500, shaded, Started + 100_000_000);
                rig.Publish(3, nodes: [root, title, button with { Focused = reported }], at: Started + 100_000_000,
                    accessibilityFocused: reported);
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                taps.Add(point.Y);
                rig.Event("TYPE_VIEW_CLICKED", point.Y < 80 ? title : button, Started + 200_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => new ModeRig(), _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        if (reported)
        {
            Assert.Equal([55, 120], taps);
            Assert.All(report.Findings, finding =>
                Assert.EndsWith("Focus highlighting reported by Android was left out of the picture check at this point.",
                    Assert.Single(finding.DirectTouch)));
        }
        else
        {
            Assert.Empty(taps);
            Assert.All(report.Findings, finding =>
                Assert.Equal("Skipped: the picture at this point changed outside detected motion.", Assert.Single(finding.DirectTouch)));
        }
    }

    [Fact]
    public async Task AStopForAPictureChangeNamesTheContainerWhoseContentTheTreeShowsMoved()
    {
        // The input moves a container's content, as TalkBack does to bring an item into view, or as a panel that slides.
        var rig = new Rig();
        var root = Node(0, Viewport);
        var button = Node(1, new(100, 20, 200, 50)) with { Text = "Fixture action", Clickable = true };
        var page = Node(2, new(0, 60, 300, 460)) with
        {
            Parent = 0, ClassName = "android.widget.ScrollView", ViewId = "org.example:id/page", Scrollable = true,
            Actions = [new AndroidNodeAction(AndroidScrollContainers.ScrollForwardId, null)]
        };
        AndroidTreeNode[] Items(int top) =>
        [
            Node(3, new(0, top, 100, top + 40)) with { Parent = 2, Text = "Saved" },
            Node(4, new(100, top, 200, top + 40)) with { Parent = 2, Text = "Times" },
            Node(5, new(200, top, 300, top + 40)) with { Parent = 2, Text = "Routes" },
        ];
        rig.Publish(2, nodes: [root, button, page, .. Items(100)]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(button.Text, button.Bounds)], new("Fixture tree", [Match(button)]));
        var moved = false;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (moved)
                {
                    return;
                }
                moved = true;
                var picture = Paint();
                Colour(picture, new(0, 60, 300, 460), 190, 190, 190);
                rig.Preview.Publish(1, 2, 300, 500, picture, Started + 100_000_000);
                rig.Publish(3, nodes: [root, button, page, .. Items(400)], at: Started + 100_000_000);
            },
        };
        service.ConfigureInvestigation((_, _, kind, _) => Task.FromResult(new CompanionNavigationReply(1,
            kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        // A key that only moves focus changed the layout: the tree check stops at it before the picture check, and says so.
        Assert.Contains("The screen's layout changed with no scroll event: between tree 2, read when the investigation began, and " +
            "tree 3, the content of the ScrollView (view id page) holding \"Saved\", \"Times\" and \"Routes\" is 300 pixels further " +
            "down: \"Saved\" had its top at y 100 and now has it at y 400, and Android reported no scroll event from that container " +
            "(observation from the trees and the events).", report.Status);
        Assert.DoesNotContain("picture changed", report.Status, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task KeyboardFocusShadingAcrossAFocusedViewDoesNotStopInputUnlessItCoversMostOfTheApp(bool large)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var button = Node(1, new(100, 20, 200, 50)) with { Text = "Fixture action", Clickable = true };
        // A transparent clickable layer, which Android shades whole when it has keyboard focus.
        var layer = Node(2, large ? new(0, 60, 300, 460) : new(20, 200, 280, 330)) with { Clickable = true };
        rig.Publish(2, nodes: [root, button, layer]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(button.Text, button.Bounds)], new("Fixture tree", [Match(button)]));
        var shaded = false;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (shaded)
                {
                    return;
                }
                shaded = true;
                var picture = Paint();
                Colour(picture, layer.Bounds, 190, 190, 190);
                rig.Preview.Publish(1, 2, 300, 500, picture, Started + 100_000_000);
                rig.Publish(3, nodes: [root, button, layer with { Focused = true }], at: Started + 100_000_000);
            },
        };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event("TYPE_VIEW_CLICKED", button, Started + 200_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        if (large)
        {
            Assert.Contains("The app picture changed substantially during input testing.", report.Status);
            Assert.Contains("The last action before this stop was Tab", report.Status);
        }
        else
        {
            Assert.Contains("Investigation finished", report.Status);
            Assert.Equal(AndroidTouchOutcome.Click, Assert.Single(report.Findings).TouchOutcome);
        }
    }

    private static readonly AndroidAccessibilityWindow Keyboard = App with
    {
        Id = 30, Type = 2, TypeName = "TYPE_INPUT_METHOD", Title = "Fixture keyboard", Layer = 1, Active = false, Focused = false,
        Bounds = new(0, 300, 300, 500),
        Items = [Node(0, new(0, 300, 300, 500)) with { WindowId = 30, PackageName = "org.example.keyboard" }]
    };

    /// <summary>
    /// A screen with a text field, where Tab raises Android's on-screen keyboard, in its own input-method window over the
    /// lower part of the screen, with the events Android sends as it shows. Back closes it when <paramref name="backCloses"/>.
    /// </summary>
    private static (AndroidInteractionExploration Service, AndroidInteractionSnapshot Start, AndroidInvestigationInventory Plan, ModeRig Modes)
        KeyboardScreen(Rig rig, bool focused, bool backCloses = true, bool openAtStart = false, bool windowLate = false,
            SoftKeyboardRig? soft = null)
    {
        var root = Node(0, Viewport);
        var field = Node(1, new(20, 20, 280, 60)) with
        {
            ClassName = "android.widget.EditText", Editable = true, Focusable = true, ViewId = "fixture:id/field"
        };
        var button = Node(2, new(100, 100, 200, 140)) with { Text = "Fixture action", Clickable = true };
        AndroidTreeNode[] nodes = [root, field, button];
        AndroidTreeNode[] typing = [root, field with { Focused = focused }, button];
        long tree = 1;
        ulong frame = 2;
        void Show(bool keyboard, bool listed, long at = Started + 100_000_000)
        {
            rig.Preview.Publish(1, frame++, 300, 500, keyboard ? Paint(Keyboard.Bounds, 60, 60, 60) : Paint(), at);
            var app = App with { Items = keyboard ? typing : nodes, Focused = true, Layer = 0 };
            rig.PublishWindows(++tree, keyboard && listed ? [app, Keyboard] : [app]);
        }
        Show(openAtStart, listed: true, at: Started - 40_000_000);
        var raised = openAtStart;
        var late = windowLate;
        var settles = 0;
        var service = rig.Service(() => throw new InvalidOperationException(), _ =>
        {
            // Android lists the keyboard's window two settle times after its events: after the settle that follows Tab,
            // the recorder has seen the keyboard's events but not its window.
            if (late && raised && ++settles == 2)
            {
                late = false;
                Show(keyboard: true, listed: true);
            }
            return Task.CompletedTask;
        });
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(button.Text, button.Bounds)], new("Fixture tree", [Match(button)]));
        ModeRig? modes = null;
        modes = new ModeRig
        {
            OnTab = () =>
            {
                if (raised || soft is { Hidden: true, ShowsAnyway: false })
                {
                    // Android does not show a keyboard its soft keyboard controller has hidden.
                    return;
                }
                raised = true;
                rig.Event(AndroidAccessibilityRecords.WindowStateChangedName, null, Started + 100_000_000, windowId: Keyboard.Id,
                    package: "org.example.keyboard", className: "android.inputmethodservice.SoftInputWindow");
                rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, Started + 100_000_000, windowChanges: 0x1,
                    windowId: Keyboard.Id, package: "org.example.keyboard");
                rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, Started + 100_000_000, windowChanges: 0x10);
                Show(keyboard: true, listed: !late);
            },
            OnBack = () =>
            {
                if (backCloses && !openAtStart)
                {
                    rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, Started + 150_000_000, windowChanges: 0x2,
                        windowId: Keyboard.Id, package: "org.example.keyboard");
                    Show(keyboard: false, listed: false);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event("TYPE_VIEW_CLICKED", button, Started + 200_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => modes, _ => Task.CompletedTask, (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));
        if (soft is not null)
        {
            service.ConfigureSoftKeyboard((hidden, _) =>
            {
                soft.Requests.Add(hidden);
                var status = hidden ? soft.HideStatus : soft.RestoreStatus;
                soft.Hidden = hidden ? status == "hidden" : status != "restored" && soft.Hidden;
                return Task.FromResult(new CompanionNavigationReply(1, status, 0));
            });
        }
        return (service, start, plan, modes);
    }

    /// <summary>The companion's answers to the recorder's requests to hide the on-screen keyboard and show it again.</summary>
    private sealed class SoftKeyboardRig
    {
        public string HideStatus { get; init; } = "hidden";
        public string RestoreStatus { get; init; } = "restored";
        /// <summary>True for a keyboard that shows although Android reported it hidden.</summary>
        public bool ShowsAnyway { get; init; }
        public bool Hidden { get; set; }
        public List<bool> Requests { get; } = [];
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AKeyboardThatTabRaisesIsAndroidsAndIsClosedWithBackSoTestingGoesOn(bool focused, bool windowLate)
    {
        var rig = new Rig();
        var (service, start, plan, modes) = KeyboardScreen(rig, focused, windowLate: windowLate);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.True(report.Status.Contains("Investigation finished", StringComparison.Ordinal), report.Status);
        Assert.True(modes.Backs == 1, string.Join(" | ", report.Keyboard) + " | " + string.Join(" | ", rig.Markers));
        Assert.Equal(AndroidTouchOutcome.Click, Assert.Single(report.Findings).TouchOutcome);
        var note = Assert.Single(report.Keyboard);
        Assert.StartsWith("After Tab", note, StringComparison.Ordinal);
        Assert.Contains("Android listed an input method window \"Fixture keyboard\" over (0, 300) to (300, 500): the on-screen keyboard " +
            "(observation from Android's window list).", note, StringComparison.Ordinal);
        Assert.Contains(focused
            ? "Android reported input focus on EditText, view id field, which it reports as editable (observation from the tree)."
            : "No node in the app's tree had input focus, though 1 node was reported as editable, so the tree did not show what " +
              "the keyboard was for (observation from the tree).", note, StringComparison.Ordinal);
        Assert.Contains("the keyboard's window closed (observation from Android's window list); testing went on from there", note,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task AKeyboardThatStaysOpenAfterBackStopsTheInvestigationAndSaysSo()
    {
        var rig = new Rig();
        var (service, start, plan, modes) = KeyboardScreen(rig, focused: true, backCloses: false);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.Equal(1, modes.Backs);
        Assert.Contains("but Android still listed the keyboard's window after it. Remaining input was not sent.", report.Status,
            StringComparison.Ordinal);
        Assert.Empty(report.Keyboard);
    }

    [Fact]
    public async Task TheOnScreenKeyboardIsHiddenForTheKeyboardPassSoTabNeedsNoBackAndItIsShownAgainAfter()
    {
        var rig = new Rig();
        var soft = new SoftKeyboardRig();
        var (service, start, plan, modes) = KeyboardScreen(rig, focused: false, soft: soft);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.True(report.Status.Contains("Investigation finished", StringComparison.Ordinal), report.Status);
        Assert.Equal([true, false], soft.Requests);
        Assert.Equal(0, modes.Backs);
        Assert.Equal(AndroidTouchOutcome.Click, Assert.Single(report.Findings).TouchOutcome);
        var note = Assert.Single(report.Keyboard);
        Assert.Equal("Before the keyboard pass the recorder asked Android to hide the on-screen keyboard, as Android does by default " +
            "with a physical keyboard, for which Tab stands in, and Android reported it hidden (observation from the companion's " +
            "reply). The setting changes only whether the keyboard is shown; no input reached the app. After the pass Android " +
            "reported the keyboard's setting put back as the phone had it (observation from the companion's reply).", note);
    }

    [Fact]
    public async Task AKeyboardThatShowsWhileAndroidReportsItHiddenStopsTestingWithoutBack()
    {
        var rig = new Rig();
        var soft = new SoftKeyboardRig { ShowsAnyway = true };
        var (service, start, plan, modes) = KeyboardScreen(rig, focused: false, soft: soft);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.Equal(0, modes.Backs);
        Assert.Contains("Android had reported the keyboard hidden for the keyboard pass, but still listed the keyboard's window. " +
            "Back was not sent, as Back goes to the app when the keyboard does not take it. Remaining input was not sent.",
            report.Status, StringComparison.Ordinal);
        // The setting is put back when testing ends, whatever stopped it.
        Assert.Equal([true, false], soft.Requests);
    }

    [Fact]
    public async Task AKeyboardAndroidWouldNotHideIsClosedWithBackAsBeforeAndTheNoteSaysSo()
    {
        var rig = new Rig();
        var soft = new SoftKeyboardRig { HideStatus = "soft-keyboard-refused" };
        var (service, start, plan, modes) = KeyboardScreen(rig, focused: true, soft: soft);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.True(report.Status.Contains("Investigation finished", StringComparison.Ordinal), report.Status);
        Assert.Equal([true], soft.Requests);
        Assert.Equal(1, modes.Backs);
        Assert.Equal(2, report.Keyboard.Count);
        Assert.Equal("Before the keyboard pass the recorder asked Android to hide the on-screen keyboard, and Android did not report " +
            "it hidden (Android refused the change), so a keyboard that Tab raised would be closed with Back.", report.Keyboard[0]);
        Assert.StartsWith("After Tab", report.Keyboard[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AKeyboardSettingAndroidDoesNotPutBackStopsTestingBeforeDirectTaps()
    {
        var rig = new Rig();
        var soft = new SoftKeyboardRig { RestoreStatus = "restore-failed" };
        var (service, start, plan, _) = KeyboardScreen(rig, focused: false, soft: soft);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.StartsWith("Android did not report the on-screen keyboard's setting put back as the phone had it after the keyboard " +
            "pass (Android reported a different setting after the change). Remaining input was not sent, as a tap on a text field " +
            "could not show the keyboard.", report.Status, StringComparison.Ordinal);
        Assert.NotEqual(AndroidTouchOutcome.Click, Assert.Single(report.Findings).TouchOutcome);
        Assert.Equal([true, false], soft.Requests);
    }

    [Fact]
    public async Task AKeyboardAlreadyOpenWhenTheInvestigationBeginsIsLeftAlone()
    {
        var rig = new Rig();
        var soft = new SoftKeyboardRig();
        var (service, start, plan, modes) = KeyboardScreen(rig, focused: true, openAtStart: true, soft: soft);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.True(report.Status.Contains("Investigation finished", StringComparison.Ordinal), report.Status);
        Assert.Equal(0, modes.Backs);
        Assert.Empty(report.Keyboard);
        // The setting is left as it is too: hiding the open keyboard would change the screen under test.
        Assert.Empty(soft.Requests);
    }

    /// <summary>
    /// A screen where the first Tab brings a window state change from another app's window, as a system service's window
    /// that is never drawn. Android lists that window afterwards when <paramref name="listed"/>, the app's picture changes
    /// when <paramref name="painted"/>, the event comes from <paramref name="package"/>, and a tree is read after the event
    /// when <paramref name="read"/>.
    /// </summary>
    private static (AndroidInteractionExploration Service, AndroidInteractionSnapshot Start, AndroidInvestigationInventory Plan)
        ServiceWindowScreen(Rig rig, bool listed = false, bool painted = false, string package = "org.example.services",
            bool read = true)
    {
        var button = Node(2, new(100, 100, 200, 140)) with { Text = "Fixture action", Clickable = true };
        AndroidTreeNode[] nodes = [Node(0, Viewport), button];
        var app = App with { Items = nodes, Focused = true, Layer = 0 };
        var serviceWindow = App with
        {
            Id = 77, Type = 3, TypeName = "TYPE_SYSTEM", Title = "Fixture service", Layer = 2, Active = false, Focused = false,
            Bounds = new(0, 0, 300, 40), Items = [Node(0, new(0, 0, 300, 40)) with { WindowId = 77, PackageName = package }]
        };
        long tree = 1;
        ulong frame = 2;
        rig.Preview.Publish(1, frame++, 300, 500, Paint(), Started - 40_000_000);
        rig.PublishWindows(++tree, [app]);
        var service = rig.Service(() => throw new InvalidOperationException(), _ => Task.CompletedTask);
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(button.Text, button.Bounds)], new("Fixture tree", [Match(button)]));
        var raised = false;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (raised)
                {
                    return;
                }
                raised = true;
                rig.Event(AndroidAccessibilityRecords.WindowStateChangedName, null, Started + 100_000_000, windowId: 77,
                    package: package, className: "android.widget.FrameLayout");
                if (painted)
                {
                    rig.Preview.Publish(1, frame++, 300, 500, Paint(new(0, 0, 300, 250), 60, 60, 60), Started + 100_000_000);
                }
                if (read)
                {
                    // Read after the event, which Android received at Started + 161 ms.
                    rig.PublishWindows(++tree, listed ? [app, serviceWindow] : [app], Started + 180_000_000);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event("TYPE_VIEW_CLICKED", button, Started + 200_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => modes, _ => Task.CompletedTask, (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));
        return (service, start, plan);
    }

    [Fact]
    public async Task AWindowEventFromAnotherAppForAWindowNoListShowedIsANoteWhenThePictureIsUnchanged()
    {
        var rig = new Rig();
        var (service, start, plan) = ServiceWindowScreen(rig);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.True(report.Status.Contains("Investigation finished", StringComparison.Ordinal), report.Status);
        Assert.Equal(AndroidTouchOutcome.Click, Assert.Single(report.Findings).TouchOutcome);
        var note = Assert.Single(report.ListScrolling, line => line.Contains("window 77", StringComparison.Ordinal));
        Assert.Equal("After Tab 1, Android reported a window state change from another app, org.example.services, class " +
            "FrameLayout, for window 77, which no window list Android gave since the recording began showed, including one " +
            "read after the event, and the picture of the app's window then passed the same check as after every input " +
            "(observation from Android's events, its window lists and the picture). A window no list shows that leaves the " +
            "picture as it was is not a change of the screen under test, so testing went on.", note);
    }

    [Theory]
    [InlineData(true, false, "org.example.services", true, "Android reported a window change.")]
    [InlineData(false, true, "org.example.services", true, "The app picture changed substantially during input testing.")]
    [InlineData(false, false, PackageName, true, "Testing was interrupted by a window that appeared")]
    [InlineData(false, false, "org.example.services", false, "Android reported a window change.")]
    public async Task AWindowEventStillStopsTestingWhenAListShowsTheWindowThePictureChangedItIsTheAppsOwnOrNoTreeCameAfter(
        bool listed, bool painted, string package, bool read, string stop)
    {
        var rig = new Rig();
        var (service, start, plan) = ServiceWindowScreen(rig, listed, painted, package, read);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        Assert.StartsWith(stop, report.Status, StringComparison.Ordinal);
        Assert.DoesNotContain(report.ListScrolling, line => line.Contains("window 77", StringComparison.Ordinal));
        Assert.NotEqual(AndroidTouchOutcome.Click, Assert.Single(report.Findings).TouchOutcome);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FocusShadingInTheStartingPictureDoesNotStopInputOnceFocusMovesOn(bool startFocused)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        // A dialog's button bar, shaded whole in the starting picture because it holds input focus.
        var bar = Node(1, new(20, 200, 280, 300)) with { Focusable = true, Focused = startFocused };
        var cancel = Node(2, new(150, 210, 210, 290)) with { Text = "Fixture cancel", Clickable = true, Focusable = true };
        var ok = Node(3, new(215, 210, 275, 290)) with { Text = "Fixture ok", Clickable = true, Focusable = true };
        rig.Preview.Publish(1, 2, 300, 500, Paint(bar.Bounds, 190, 190, 190), Started - 40_000_000);
        rig.Publish(2, nodes: [root, bar, cancel, ok]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(cancel.Text, cancel.Bounds), Proposal(ok.Text, ok.Bounds)],
            new("Fixture tree", [Match(cancel), Match(ok)]));
        ulong frame = 2;
        long tree = 2;
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                // Focus moves to a button: the bar loses its shading, and the focused button is shaded.
                var focused = ++tabs == 1 ? cancel : ok;
                rig.Preview.Publish(1, ++frame, 300, 500, Paint(focused.Bounds, 190, 190, 190), Started + 100_000_000);
                rig.Publish(++tree, nodes: [root, bar with { Focused = false }, cancel with { Focused = focused == cancel },
                    ok with { Focused = focused == ok }], at: Started + 100_000_000);
                rig.Event("TYPE_VIEW_FOCUSED", focused, Started + 40_000_000);
            }
        };
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                rig.Event("TYPE_VIEW_CLICKED", point.X < 213 ? cancel : ok, Started + 200_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        if (startFocused)
        {
            Assert.Contains("Investigation finished", report.Status);
            Assert.StartsWith("2 Tab keys sent", report.Tab);
            Assert.All(report.Findings, finding => Assert.Equal(AndroidTouchOutcome.Click, finding.TouchOutcome));
        }
        else
        {
            // Shading that Android does not explain by focus is still a change of screen.
            Assert.Contains("changed outside detected motion", report.Status);
            Assert.Contains("The last action before this stop was Tab 1.", report.Status);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task AScrollEventWithNoMovementOfAFullyShownListDoesNotStopInput(bool wholeList, bool itemsMove)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var list = Node(1, new(20, 100, 280, 400)) with { ClassName = "android.widget.ListView", Focusable = true };
        AndroidTreeNode Item(int index, int top) => Node(index + 2, new(20, top, 280, top + 50)) with
            { Text = $"Fixture item {index + 1}", Clickable = true };
        AndroidTreeNode[] items = [Item(0, 100), Item(1, 150), Item(2, 200)];
        rig.Publish(2, nodes: [root, list, .. items]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, items.Select(item => Proposal(item.Text, item.Bounds)).ToArray(),
            new("Fixture tree", items.Select(Match).ToArray()));
        var tabs = 0;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                if (++tabs > 1)
                {
                    return;
                }
                // Keyboard focus lays the list out, and Android's list reports a scroll with no distance.
                rig.Publish(3, nodes: [root, list with { Focused = true },
                    .. itemsMove ? items.Select(item => item with { Bounds = item.Bounds with { Top = item.Bounds.Top + 5 } }) : items],
                    at: Started + 100_000_000);
                rig.Event("TYPE_VIEW_FOCUSED", list, Started + 40_000_000);
                rig.Event("TYPE_VIEW_SCROLLED", list, Started + 40_000_000, itemCount: 3, toIndex: wholeList ? 2 : 1);
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) =>
            Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000)), () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        if (wholeList && !itemsMove)
        {
            Assert.DoesNotContain("scrolling", report.Status);
            Assert.True(tabs > 1);
            Assert.StartsWith("Android reported a list scrolling (event ", report.StillScrollNotice);
        }
        else
        {
            Assert.Contains("Android reported an app view scrolling", report.Status);
            Assert.Contains("The last action before this stop was Tab 1.", report.Status);
            Assert.Null(report.StillScrollNotice);
        }
    }

    [Fact]
    public async Task ATapOnTextWithNoTouchActionIsReportedAsALookAlike()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var styled = Node(1, new(20, 100, 200, 150)) with { Text = "Fixture start" };
        var button = Node(2, new(20, 200, 200, 250)) with { Text = "Fixture action", Clickable = true };
        rig.Publish(2, nodes: [root, styled, button]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        AndroidVisionProposal[] proposals = [Proposal(styled.Text, styled.Bounds), Proposal(button.Text, button.Bounds)];
        var plan = AndroidProposalInputPlan.Build(start, proposals, new("Fixture tree", [Match(styled), Match(button)]));
        // Neither tap gets a response: one has no Android touch action, the other does.
        service.ConfigureInvestigation((_, _, kind, _) =>
            Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000)), () => new ModeRig(), _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        Assert.Equal([(AndroidTouchOutcome.NoResponse, (bool?)false), (AndroidTouchOutcome.NoResponse, true)],
            report.Findings.Select(finding => (finding.TouchOutcome, finding.TouchDeclaredAtTap)));
        var summary = AndroidInvestigationSummary.Build(proposals, null, report, null);
        var group = Assert.Single(summary.NeedsReview, entry => entry.Method == AndroidInvestigationSummary.LookAlikeGroup);
        Assert.Equal("1. Fixture start: no Android touch action at the tapped point; no response to the tap.", Assert.Single(group.Targets));
    }

    [Fact]
    public async Task ReopeningUsesTheLauncherEntryOfTheSameAppAndNeverBack()
    {
        var adb = new SettingsAdb();
        var modes = new AndroidInvestigationModes(adb, "fixture");
        var token = TestContext.Current.CancellationToken;
        // A package name that could not be one sends nothing to the phone, not even the user check.
        Assert.Contains("was not verified", (await modes.ReopenAsync("org.example.synthetic' ; reboot ; '", token)).Problem);
        Assert.Empty(adb.Commands);
        // As in the phone run at 3a8445f: app exploration's own controls reopen the app before they have ever switched
        // TalkBack, so they verify the active user themselves.
        var reopened = await modes.ReopenAsync(PackageName, token);
        Assert.Equal("am get-current-user", adb.Commands[0]);
        Assert.Null(reopened.Problem);
        Assert.Equal("Android brought the app's existing task to the front.", reopened.Detail);
        Assert.Contains(adb.Commands, command => command.EndsWith(
            "am start --user 10 -W -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -f 0x10200000 " +
            $"-n '{PackageName}/.FixtureActivity'", StringComparison.Ordinal));
        Assert.DoesNotContain(adb.Commands, command => command.Contains("KEYCODE_BACK", StringComparison.Ordinal) ||
            command.Contains("force-stop", StringComparison.Ordinal));
        Assert.Single(adb.Commands, command => command == "am get-current-user");

        adb.Launcher = "org.example.elsewhere/.FixtureActivity";
        var count = adb.Commands.Count;
        Assert.Contains("no launcher entry", (await modes.ReopenAsync(PackageName, token)).Problem);
        Assert.Equal(count + 1, adb.Commands.Count);
        Assert.NotNull((await modes.ReopenAsync("org.example.synthetic' ; reboot ; '", token)).Problem);
        Assert.Equal(count + 1, adb.Commands.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATapThatLeavesTheScreenIsReportedAndTheAppIsOpenedAgainFromItsLauncherEntry(bool anotherApp)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var opener = Node(1, new(20, 100, 200, 150)) with { Text = "Fixture opener", Clickable = true };
        var button = Node(2, new(20, 200, 200, 250)) with { Text = "Fixture action", Clickable = true };
        rig.Publish(2, nodes: [root, opener, button]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        AndroidVisionProposal[] proposals = [Proposal(opener.Text, opener.Bounds), Proposal(button.Text, button.Bounds)];
        var plan = AndroidProposalInputPlan.Build(start, proposals, new("Fixture tree", [Match(opener), Match(button)]));
        var taps = 0;
        // Another app comes back in the same app window; another screen of the app stays in front.
        var modes = new ModeRig { OnReopen = () => { if (anotherApp) rig.Publish(4, nodes: [root, opener, button], transition: 1); } };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap && ++taps == 1)
            {
                rig.PublishInFront(3, 30, anotherApp ? "org.example.elsewhere" : PackageName);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Equal([PackageName], modes.Reopened);
        var left = report.Findings[0];
        Assert.Equal(AndroidTouchOutcome.LeftScreen, left.TouchOutcome);
        var where = anotherApp ? "another app, org.example.elsewhere, came to the front" : "another window of this app came to the front";
        Assert.Equal(where, left.TouchReason);
        Assert.Contains($"No Android click was matched; after the tap {where}.", left.DirectTouch[0]);
        Assert.All(rig.Markers, marker => Assert.DoesNotContain("org.example", marker));
        Assert.DoesNotContain("org.example", report.Status);
        Assert.Contains(rig.Markers, marker => marker.Contains("opened the app again from its launcher entry. Android brought", StringComparison.Ordinal));
        var summary = AndroidInvestigationSummary.Build(proposals, null, report, null);
        Assert.DoesNotContain(summary.NeedsReview, entry => entry.Method == AndroidInvestigationSummary.LookAlikeGroup);
        Assert.Equal("Opened another screen or app", summary.Rows[0].Touch);
        if (anotherApp)
        {
            Assert.Contains("Investigation finished", report.Status);
            Assert.Contains("starting screen was confirmed", left.DirectTouch[1]);
            Assert.Contains("1 tap left the screen; the app was opened again from its launcher entry and the starting screen was confirmed.",
                report.DirectTouch);
            Assert.Equal(AndroidTouchOutcome.NoResponse, report.Findings[1].TouchOutcome);
            Assert.Equal(2, taps);
        }
        else
        {
            Assert.Contains("The starting screen was not confirmed: the app came back in a different window", report.Status);
            Assert.Contains("The last action before this stop was opening the app again after the direct tap", report.Status);
            Assert.Contains("not confirmed after this tap, so testing stopped here", left.DirectTouch[1]);
            Assert.DoesNotContain(left.DirectTouch, line => line.Contains("starting screen was confirmed", StringComparison.Ordinal));
            Assert.EndsWith("1 tap left the screen; the starting screen was not confirmed after it, so testing stopped.", report.DirectTouch);
            Assert.Equal(AndroidTouchOutcome.NotRun, report.Findings[1].TouchOutcome);
            Assert.Equal(1, taps);
        }
    }

    [Theory]
    [InlineData("unique")]
    [InlineData("ambiguous")]
    [InlineData("elsewhere")]
    [InlineData("moved")]
    [InlineData("moved-mismatch")]
    public async Task AClickWhoseWindowClosedFirstIsMatchedByItsWindowClassAndText(string kind)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var ok = Node(1, new(20, 200, 200, 250)) with { ClassName = "android.widget.Button", Text = "Fixture ok", Clickable = true };
        // The same label on another visible button makes the event ambiguous; a label elsewhere does not cover the point.
        var other = Node(2, new(20, 300, 200, 350)) with { ClassName = "android.widget.Button", Clickable = true,
            Text = kind == "ambiguous" ? "Fixture ok" : "Fixture other" };
        rig.Publish(2, nodes: [root, ok, other]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        AndroidVisionProposal[] proposals = [Proposal(ok.Text, ok.Bounds)];
        var plan = AndroidProposalInputPlan.Build(start, proposals, new("Fixture tree", [Match(ok)]));
        service.ConfigureInvestigation((_, _, input, _) =>
        {
            if (input == AndroidInvestigationInput.Tap)
            {
                // The dialog closes before Android can read the clicked node, so the event has no source; or the
                // window is sliding away, so the source's bounds have moved off the point.
                var source = kind.StartsWith("moved", StringComparison.Ordinal) ? ok with
                    { Bounds = new(20, 2800, 200, 2850), Text = kind == "moved" ? ok.Text : "Fixture other" } : null;
                rig.Event("TYPE_VIEW_CLICKED", source, Started + 200_000_000, className: "android.widget.Button",
                    text: [kind == "elsewhere" ? "Fixture other" : "Fixture ok"]);
                rig.PublishInFront(3, 30, PackageName);
            }
            return Task.FromResult(new CompanionNavigationReply(1, input == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => new ModeRig(), _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var finding = Assert.Single(report.Findings);
        if (kind is "unique" or "moved")
        {
            Assert.Equal(AndroidTouchOutcome.Click, finding.TouchOutcome);
            Assert.Contains("Android reported a click on the matched node (event ", finding.DirectTouch[0]);
            Assert.Contains(kind == "moved" ? "The event source's bounds had moved off the point, so this is matched"
                : "The event had no source node, so this is matched", finding.DirectTouch[0]);
            Assert.Contains("matched by the event's window, class and text, not by the node itself", finding.DirectTouch[0]);
        }
        else
        {
            Assert.Equal(AndroidTouchOutcome.LeftScreen, finding.TouchOutcome);
            Assert.Contains("Android reported a click, but its source could not be tied to the sampled point. After the tap ",
                finding.DirectTouch[0]);
        }
    }

    [Theory]
    [InlineData("exact", AndroidTouchOutcome.Click)]
    [InlineData("left", AndroidTouchOutcome.Click)]
    [InlineData("right", AndroidTouchOutcome.Click)]
    [InlineData("down", AndroidTouchOutcome.Click)]
    [InlineData("ambiguous", AndroidTouchOutcome.Unclear)]
    [InlineData("elsewhere", AndroidTouchOutcome.Unclear)]
    [InlineData("relabelled", AndroidTouchOutcome.Unclear)]
    public async Task AClickWhoseSourceWasReadWhileItsControlMovedIsMatchedByItsFields(string kind, AndroidTouchOutcome outcome)
    {
        // A drawer row's click closes the drawer, which slides away; Android reads the clicked row a few pixels from where
        // the tree had it, still covering the point. Every row has the same view id and no text of its own.
        var rig = new Rig();
        var root = Node(0, Viewport);
        var row = Node(1, new(20, 200, 280, 260)) with { ClassName = "android.widget.LinearLayout", Clickable = true, Parent = 0,
            ViewId = "fixture:id/row" };
        var label = Node(2, new(90, 200, 280, 260)) with { ClassName = "android.widget.TextView", Text = "Fixture notices",
            Parent = 1 };
        var other = Node(3, new(20, 300, 280, 360)) with { ClassName = "android.widget.LinearLayout", Clickable = true, Parent = 0,
            ViewId = "fixture:id/row" };
        var otherLabel = Node(4, new(90, 300, 280, 360)) with { ClassName = "android.widget.TextView", Parent = 3,
            Text = kind == "ambiguous" ? "Fixture notices" : "Fixture other" };
        rig.Publish(2, nodes: [root, row, label, other, otherLabel]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var match = new AndroidProposalTreeMatch(AndroidProposalTreeMatchKind.Matched,
            [new(new("Fixture notices", "Activate", [row.Bounds], row.Enabled, row.Index), row.Bounds)]);
        var plan = AndroidProposalInputPlan.Build(start, [Proposal("Fixture notices", row.Bounds)], new("Fixture tree", [match]));
        service.ConfigureInvestigation((_, _, input, _) =>
        {
            if (input == AndroidInvestigationInput.Tap)
            {
                AndroidNodeBounds read = kind switch
                {
                    "exact" => row.Bounds,
                    "right" => new(22, 200, 282, 260),
                    "down" => new(20, 203, 280, 263),
                    _ => new(18, 200, 278, 260)
                };
                var source = kind == "relabelled" ? row with { Bounds = read, ContentDescription = "Fixture changed" } :
                    row with { Bounds = read };
                rig.Event("TYPE_VIEW_CLICKED", source, Started + 200_000_000, className: "android.widget.LinearLayout",
                    text: [kind == "elsewhere" ? "Fixture other" : "Fixture notices"]);
            }
            return Task.FromResult(new CompanionNavigationReply(1, input == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => new ModeRig(), _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var finding = Assert.Single(report.Findings);
        Assert.Equal(outcome, finding.TouchOutcome);
        var touch = finding.DirectTouch[0];
        Assert.Equal(kind is "left" or "right" or "down",
            touch.Contains("source's bounds were no node's, as when its control is moving", StringComparison.Ordinal));
        if (outcome == AndroidTouchOutcome.Unclear)
        {
            Assert.Contains("the matched Android node was not uniquely identified", touch);
        }
    }

    [Theory]
    [InlineData("unique")]
    [InlineData("ambiguous")]
    [InlineData("elsewhere")]
    public async Task AClickWhoseWindowClosedFirstIsMatchedByTheTextItsChildrenGaveIt(string kind)
    {
        // A row with no text of its own: Android fills its click event with the text of the row's children, in order,
        // so the event's text is the child's, not the row's.
        var rig = new Rig();
        var root = Node(0, Viewport);
        var row = Node(1, new(20, 200, 280, 260)) with { ClassName = "android.widget.LinearLayout", Clickable = true, Parent = 0 };
        var icon = Node(2, new(20, 200, 80, 260)) with { ClassName = "android.widget.ImageView", Parent = 1 };
        var label = Node(3, new(90, 200, 280, 260)) with { ClassName = "android.widget.TextView", Text = "Fixture notices",
            Parent = 1 };
        var other = Node(4, new(20, 300, 280, 360)) with { ClassName = "android.widget.LinearLayout", Clickable = true, Parent = 0 };
        var otherLabel = Node(5, new(90, 300, 280, 360)) with { ClassName = "android.widget.TextView", Parent = 4,
            Text = kind == "ambiguous" ? "Fixture notices" : "Fixture other" };
        rig.Publish(2, nodes: [root, row, icon, label, other, otherLabel]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        AndroidVisionProposal[] proposals = [Proposal("Fixture notices", row.Bounds)];
        // The match names the row by the text inside it, as a match to a row with no label of its own does.
        var match = new AndroidProposalTreeMatch(AndroidProposalTreeMatchKind.Matched,
            [new(new("Fixture notices", "Activate", [row.Bounds], row.Enabled, row.Index), row.Bounds)]);
        var plan = AndroidProposalInputPlan.Build(start, proposals, new("Fixture tree", [match]));
        service.ConfigureInvestigation((_, _, input, _) =>
        {
            if (input == AndroidInvestigationInput.Tap)
            {
                // The panel is gone before Android can read the clicked row, so the event has no source.
                rig.Event("TYPE_VIEW_CLICKED", null, Started + 200_000_000, className: "android.widget.LinearLayout",
                    text: [kind == "elsewhere" ? "Fixture other" : "Fixture notices"]);
                rig.PublishInFront(3, 30, PackageName);
            }
            return Task.FromResult(new CompanionNavigationReply(1, input == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => new ModeRig(), _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var finding = Assert.Single(report.Findings);
        if (kind == "unique")
        {
            Assert.Equal(AndroidTouchOutcome.Click, finding.TouchOutcome);
            Assert.Contains("The event had no source node, so this is matched", finding.DirectTouch[0]);
            Assert.Contains("matched by the event's window, class and the text its children hold, not by the node itself",
                finding.DirectTouch[0]);
        }
        else
        {
            Assert.Equal(AndroidTouchOutcome.LeftScreen, finding.TouchOutcome);
            Assert.Contains("Android reported a click, but its source could not be tied to the sampled point. After the tap ",
                finding.DirectTouch[0]);
        }
    }

    [Theory]
    [InlineData("named")]
    [InlineData("cross")]
    [InlineData("corner-image")]
    [InlineData("plain")]
    public async Task APlacesCloseControlIsTappedAfterItsOtherControls(string kind)
    {
        // A tap on a close control ends the visit, as it closes the place; its other controls are tapped first. A close
        // control is a button named close or cancel, one the model named as an X, or an image button with no words in the
        // place's top right corner (register H, L49). The order of everything else is kept.
        var rig = new Rig();
        var root = Node(0, Viewport);
        var first = (kind == "corner-image" ? Node(1, new(240, 10, 290, 60)) with { ClassName = "android.widget.ImageButton" } :
            Node(1, new(20, 40, 200, 90)) with { ClassName = "android.widget.Button", Text = kind switch
            {
                "named" => "Fixture cancel",
                "cross" => null,
                _ => "Fixture first"
            } }) with { Clickable = true };
        var ok = Node(2, new(20, 200, 200, 250)) with { ClassName = "android.widget.Button", Text = "Fixture ok", Clickable = true };
        rig.Publish(2, nodes: [root, first, ok]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var firstName = kind switch { "cross" => "X", "corner-image" => "Fixture image", _ => first.Text! };
        AndroidVisionProposal[] proposals = [Proposal(firstName, first.Bounds), Proposal(ok.Text, ok.Bounds)];
        var plan = AndroidProposalInputPlan.Build(start, proposals, new("Fixture tree", [
            new(AndroidProposalTreeMatchKind.Matched, [new(new(firstName, "Activate", [first.Bounds], true, first.Index), first.Bounds)]),
            Match(ok)]));
        var taps = new List<int>();
        service.ConfigureInvestigation((_, point, input, _) =>
        {
            if (input == AndroidInvestigationInput.Tap)
            {
                taps.Add(point.Y);
                rig.Event("TYPE_VIEW_CLICKED", point.Y < 100 ? first : ok, Started + 200_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, input == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => new ModeRig(), _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);

        var firstY = (first.Bounds.Top + first.Bounds.Bottom) / 2;
        var okY = (ok.Bounds.Top + ok.Bounds.Bottom) / 2;
        Assert.Equal(kind == "plain" ? [firstY, okY] : [okY, firstY], taps);
    }

    [Theory]
    [InlineData("late")]
    [InlineData("early-selected")]
    [InlineData("early-unselected")]
    [InlineData("outside")]
    public async Task ItemsATabKeySelectsInTheFocusedListAreReportedAsSelectionStops(string kind)
    {
        var inList = kind != "outside";
        var rig = new Rig();
        var root = Node(0, Viewport);
        var list = Node(1, inList ? new(20, 100, 280, 260) : new(20, 300, 280, 350)) with
            { ClassName = "android.widget.ListView", Focusable = true };
        AndroidTreeNode Item(int index) => Node(index + 2, new(20, 100 + index * 50, 280, 150 + index * 50)) with
            { ClassName = "android.widget.TextView", Text = $"Fixture item {index + 1}", Clickable = true };
        AndroidTreeNode[] items = [Item(0), Item(1), Item(2)];
        rig.Publish(2, nodes: [root, list, .. items]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, items.Select(item => Proposal(item.Text, item.Bounds)).ToArray(),
            new("Fixture tree", items.Select(Match).ToArray()));
        var tabs = 0;
        var now = Started;
        var modes = new ModeRig
        {
            OnTab = () =>
            {
                // The list takes input focus on the first key; each key then moves the list's selection.
                // The companion refreshes the tree for focus, so on the first key its tree can come before the selection
                // event; it still counts when that tree already shows the item selected.
                var early = ++tabs == 1 && kind != "late";
                rig.Publish(2 + tabs, nodes: [root, list with { Focused = true },
                    .. items.Select((item, index) => item with { Selected = early && kind == "early-selected" && index == 0 })],
                    at: now + (early ? 50_000_000 : 100_000_000));
                if (tabs == 1)
                {
                    // Received before either tree, as the focus event that makes the companion read one.
                    rig.Event("TYPE_VIEW_FOCUSED", list, now - 30_000_000);
                }
                if (tabs <= 3)
                {
                    rig.Event("TYPE_VIEW_SELECTED", items[tabs - 1], now);
                    rig.Event("TYPE_VIEW_SELECTED", list, now);
                }
            }
        };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            now += 2_000_000_000;
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", now));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) =>
            {
                now += 2_000_000_000;
                return Task.FromResult(new CompanionNavigationReply(1, "dispatched", now));
            });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        if (kind == "early-unselected")
        {
            Assert.Equal("Not reached: the Tab pass ended without reaching it.", Assert.Single(report.Findings[0].Tab));
            Assert.All(report.Findings.Skip(1), finding => Assert.Contains("selected in the list that had input focus", Assert.Single(finding.Tab)));
        }
        else if (inList)
        {
            Assert.Equal([1, 2, 3], report.Findings.Select(finding => Assert.Single(finding.Tab)).Select(line =>
            {
                Assert.Contains("selected in the list that had input focus (event ", line);
                return int.Parse(line[(line.IndexOf("on Tab ", StringComparison.Ordinal) + 7)..].Split(';')[0]);
            }));
            Assert.StartsWith("5 Tab keys sent; 4 items verified. Two successive keys did not establish a new input-focus or " +
                "list-selection stop.", report.Tab);
        }
        else
        {
            // A selection outside the node with input focus is not a Tab stop.
            Assert.All(report.Findings, finding => Assert.Equal("Not reached: the Tab pass ended without reaching it.", Assert.Single(finding.Tab)));
            Assert.StartsWith("3 Tab keys sent; 1 items verified.", report.Tab);
        }
    }

    [Fact]
    public async Task AFailedReturnAfterAConfirmedOneIsNotReportedAsConfirmed()
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var opener = Node(1, new(20, 100, 200, 150)) with { Text = "Fixture opener", Clickable = true };
        var next = Node(2, new(20, 200, 200, 250)) with { Text = "Fixture next", Clickable = true };
        var button = Node(3, new(20, 300, 200, 350)) with { Text = "Fixture action", Clickable = true };
        rig.Publish(2, nodes: [root, opener, next, button]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        AndroidVisionProposal[] proposals =
            [Proposal(opener.Text, opener.Bounds), Proposal(next.Text, next.Bounds), Proposal(button.Text, button.Bounds)];
        var plan = AndroidProposalInputPlan.Build(start, proposals, new("Fixture tree", [Match(opener), Match(next), Match(button)]));
        var taps = 0;
        // The first tap opens another app, which the reopen sends behind the app; the second opens another screen of the app.
        var modes = new ModeRig { OnReopen = () => { if (taps == 1) rig.Publish(4, nodes: [root, opener, next, button], transition: 1); } };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap && ++taps <= 2)
            {
                rig.PublishInFront(taps == 1 ? 3 : 5, taps == 1 ? 30 : 31, taps == 1 ? "org.example.elsewhere" : PackageName);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)));

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Equal(2, taps);
        Assert.Contains("The starting screen was not confirmed", report.Status);
        Assert.Contains("starting screen was confirmed before testing continued", report.Findings[0].DirectTouch[1]);
        Assert.Contains("not confirmed after this tap, so testing stopped here", report.Findings[1].DirectTouch[1]);
        Assert.EndsWith("2 taps left the screen; the starting screen was confirmed after the first and not after the last, so testing stopped.",
            report.DirectTouch);
        Assert.Equal(AndroidTouchOutcome.NotRun, report.Findings[2].TouchOutcome);
    }

    [Fact]
    public async Task MotionAwayFromAStaticTapDoesNotHideItsLocalPictureEvidence()
    {
        var rig = new Rig();
        var video = new AndroidNodeBounds(0, 240, 300, 500);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start,
            [Proposal("Fixture canvas control", Canvas), Proposal("Fixture painted glyph", new(45, 300, 125, 365))],
            new("Fixture tree", [NoMatch, NoMatch]));
        for (ulong frame = 2; frame <= 7; frame++)
        {
            rig.Preview.Publish(1, frame, 300, 500, Paint(video, frame % 2 == 0 ? (byte)220 : (byte)60),
                Started + (long)frame * 180_000_000);
        }
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            var actionTime = Started + 7 * 180_000_000;
            if (kind is AndroidInvestigationInput.Explore or AndroidInvestigationInput.Tap)
            {
                Assert.Equal((125, 161), (point.X, point.Y));
            }
            if (kind == AndroidInvestigationInput.Tap)
            {
                var picture = Paint(video, 220);
                Colour(picture, Canvas, 255, 255, 255);
                rig.Preview.Publish(1, 8, 300, 500, picture, actionTime + 180_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", actionTime));
        }, () => new ModeRig(), _ => Task.CompletedTask);

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        var finding = report.Findings[0];
        Assert.Contains("Pixels at the target changed after the tap", Assert.Single(finding.DirectTouch));
        Assert.Single(finding.TapPictures);
        Assert.Contains("1 picture-only responses (no Android click)", report.DirectTouch);
        Assert.Contains("motion covers the point", Assert.Single(report.Findings[1].ExploreByTouch));
        Assert.Contains("motion covers the point", Assert.Single(report.Findings[1].DirectTouch));
    }

    [Theory]
    [InlineData(false, "Most tracked controls changed position in the Android tree, with matching picture changes")]
    [InlineData(true, "Android reported a window change")]
    public async Task InvestigationDoesNotSendInputWhenTheScreenChangesWhileTalkBackSettles(bool navigation, string reason)
    {
        var rig = new Rig();
        var root = Node(0, Viewport);
        var first = Node(1, new(15, 35, 103, 75)) with { Text = "First switch", Clickable = true };
        var second = Node(2, Canvas) with { Text = "Second switch", Clickable = true };
        rig.Publish(2, nodes: [root, first, second]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(first.Text, first.Bounds), Proposal(second.Text, second.Bounds)],
            new("Fixture tree", [Match(first), Match(second)]));
        var modes = new ModeRig();
        int observations = 0;
        service.ConfigureInvestigation((_, _, _, _) => throw new InvalidOperationException("Unexpected input"), () => modes, _ =>
        {
            if (navigation)
            {
                rig.Event(AndroidAccessibilityRecords.WindowStateChangedName, null, windowId: 12, package: "org.example.other");
            }
            else
            {
                rig.Publish(3, nodes: [root, first with { Bounds = new(15, 80, 103, 120) },
                    second with { Bounds = new(80, 190, 170, 230) }]);
                // Small local changes (less than 6% of the viewport) support
                // the move independently of the broad picture-change guard.
                var picture = Paint(new(19, 40, 98, 70));
                Colour(picture, new(91, 152, 156, 169), 255, 255, 255);
                rig.Preview.Publish(1, 2, 300, 500, picture, Started);
            }
            return Task.CompletedTask;
        }, settleMotion: _ =>
        {
            observations++;
            return Task.CompletedTask;
        });
        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains(reason, report.Status);
        Assert.Equal("Not run.", report.TalkBack);
        Assert.Equal("Not run.", report.Tab);
        Assert.Equal(navigation ? 0 : 1, observations);
        Assert.Equal(["on", "restored"], modes.Changes);
    }

    [Fact]
    public async Task DirectTouchRejectsConsequentialUnderlyingNodeAndUnmatchedOverlappingAlias()
    {
        var rig = new Rig();
        var top = Node(1, new(15, 35, 120, 85)) with { Clickable = true, Actions = [new(16, "Follow")] };
        var bottom = Node(2, Canvas) with { Clickable = true, Text = "Fixture switch" };
        var badge = new AndroidNodeBounds(110, 156, 140, 167);
        rig.Publish(2, nodes: [Node(0, Viewport), top, bottom]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start,
            [Proposal("Top symbol", top.Bounds), Proposal(bottom.Text, bottom.Bounds), Proposal("Share", badge)],
            new("Fixture tree", [NoMatch, Match(bottom), NoMatch]));
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            Assert.NotEqual(AndroidInvestigationInput.Tap, kind);
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", Started));
        }, () => new ModeRig(), _ => Task.CompletedTask);
        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Android control at the point suggests a consequential action", Assert.Single(report.Findings[0].DirectTouch));
        Assert.Contains("label suggests a consequential action", Assert.Single(report.Findings[1].DirectTouch));
        Assert.Contains("overlaps proposal 2", Assert.Single(report.Findings[2].DirectTouch));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InterruptedSwipeStopsOtherInputsAndStillRestoresTalkBack(bool cancelledByUser)
    {
        var rig = new Rig();
        var node = Node(1, Canvas) with { AccessibilityFocused = true, Text = "Fixture switch", Clickable = true };
        rig.Publish(2, nodes: [Node(0, Viewport), node], accessibilityFocused: true);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var modes = new ModeRig();
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(node.Text, node.Bounds)], new("Fixture tree", [Match(node)]));
        service.ConfigureInvestigation((_, _, input, _) =>
        {
            Assert.Equal(AndroidInvestigationInput.Explore, input);
            return Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started));
        }, () => modes, _ => Task.CompletedTask, (_, _, _) =>
        {
            if (cancelledByUser)
            {
                cancel.Cancel();
            }
            return Task.FromResult(new CompanionNavigationReply(1, "gesture-cancelled", Started));
        });
        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, cancel.Token);
        Assert.Contains(cancelledByUser ? "Investigation stopped" : "Android cancelled the gesture", report.Status);
        Assert.Equal("Not run.", report.Tab);
        Assert.Equal("Not run.", report.DirectTouch);
        Assert.Equal(["on", "restored"], modes.Changes);
        Assert.Equal(2, rig.Markers.Count);
    }

    [Fact]
    public void NestedTapPlanKeepsSeparateControlsAndPreservesDuplicateProposals()
    {
        var rig = new Rig();
        var outer = Node(1, Canvas) with { Clickable = true, Text = "Large switch" };
        var inner = Node(2, new(77, 148, 96, 174)) with { Clickable = true, Text = "Small switch" };
        rig.Publish(2, nodes: [Node(0, Viewport), outer, inner]);
        var plan = AndroidProposalInputPlan.Build(rig.Service(() => throw new InvalidOperationException()).Capture()!,
            [Proposal(outer.Text, outer.Bounds), Proposal(inner.Text, inner.Bounds), Proposal(inner.Text, inner.Bounds)],
            new("Fixture tree", [Match(outer), Match(inner), Match(inner)]));
        Assert.Equal([0, 1, 2], plan.Candidates.Select(candidate => candidate.ProposalIndex!.Value));
        Assert.All(plan.Candidates, candidate => Assert.True(candidate.Tap));
        Assert.Equal(plan.Candidates[1].Item.Boxes, plan.Candidates[2].Item.Boxes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EdgeBadgeGetsSeparateTapOnlyWithSeparateAndroidControl(bool separatelyDeclared)
    {
        var rig = new Rig();
        var outer = Node(1, Canvas) with { Clickable = true, Text = "Large switch" };
        var edge = Node(2, new(156, 150, 188, 172)) with { Clickable = true, Text = "Small switch" };
        rig.Publish(2, nodes: separatelyDeclared ? [Node(0, Viewport), outer, edge] : [Node(0, Viewport), outer]);
        var plan = AndroidProposalInputPlan.Build(rig.Service(() => throw new InvalidOperationException()).Capture()!,
            [Proposal(outer.Text, outer.Bounds), Proposal(edge.Text, edge.Bounds)],
            new("Fixture tree", [Match(outer), separatelyDeclared ? Match(edge) : NoMatch]));
        Assert.Equal(2, plan.Candidates.Count);
        Assert.True(plan.Candidates[0].Tap);
        Assert.Equal(separatelyDeclared, plan.Candidates[1].Tap);
    }

    [Fact]
    public async Task ExplorationInvestigatesEachScreenReturnsByBackAndNeverSendsBackOnHome()
    {
        var (rig, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"), ("dialog", "Fixture show dialog", "dialog"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"));
        app.Add("dialog", 31, new(30, 150, 270, 350), "home", "home", ("ok", "Fixture dialog OK", "home"));
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal("Exploration finished: every screen found in the app was investigated.", report.Status);
        var graph = report.Graph!;
        Assert.Equal(["Screen 1", "Screen 2", "Dialog 3"], graph.Screens.Select(screen => screen.Name));
        Assert.All(graph.Screens, screen => Assert.Equal(AndroidScreenProgress.Investigated, screen.Progress));
        Assert.Equal(["Screen 1", "Screen 2", "Dialog 3"], report.Screens.Select(visit => visit.Screen.Name));
        // Back closed the new screen and the dialog during home's investigation; the up-taps were never followed by Back.
        Assert.Equal(2, modes.Backs);
        Assert.Equal(0, app.BackOnHome);
        Assert.Contains(graph.Edges, edge => edge is { Method: AndroidNavigationMethod.Back, Unexpected: false } &&
            edge.From.Name == "Screen 2" && edge.To.Name == "Screen 1");
        Assert.Contains(graph.Edges, edge => edge.Method == AndroidNavigationMethod.Touch && edge.From.Name == "Dialog 3" &&
            edge.To.Name == "Screen 1" && edge.Action == "Fixture dialog OK");
        Assert.Equal(graph.Screens[0], graph.Screens[1].FoundBy!.From);
        Assert.EndsWith("1 tap left the screen; it went to a screen on the way here, and no planned taps were left.", report.Screens[1].Input!.DirectTouch);
        // The tap that went up was the last planned one, so the screen and the dialog finished rather than stopped.
        Assert.Equal("Investigation finished on the selected viewport.", report.Screens[1].Input!.Status);
        Assert.Equal("Investigation finished on the selected viewport.", report.Screens[2].Input!.Status);
        Assert.EndsWith("was the last planned tap, so testing of this screen ended there with nothing left to send.",
            Assert.Single(report.Screens[2].Input!.Findings).DirectTouch[^1], StringComparison.Ordinal);
        Assert.Contains("Back was sent on the screen the tap opened", report.Screens[0].Input!.DirectTouch);
        Assert.Equal(["off", "restored"], modes.Changes.Where(change => change != "on").Distinct());
        Assert.All(rig.Markers, marker => Assert.DoesNotContain("Fixture", marker));
        Assert.Contains(rig.Markers, marker => marker.Contains("a tap on Screen 1 led to Screen 2, found now.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExplorationThatStartsOnADialogTakesTheScreenItClosesOntoAsHomeAndNeverAsksForTheDialog()
    {
        // As in the phone run: the fixture's Session ending dialog was in front when exploration started, and its
        // Continue closed it. The dialog cannot be brought back, so the screen below becomes home.
        var (rig, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"));
        app.Add("detail", 30, Viewport, null, "home", ("stay", "Fixture stay", null));
        app.Add("dialog", 31, new(30, 150, 270, 350), "home", "home", ("continue", "Fixture continue", "home"));
        app.Show("dialog");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal("Exploration finished: every screen found in the app was investigated.", report.Status);
        var graph = report.Graph!;
        Assert.Equal(["Dialog 1", "Screen 2", "Screen 3"], graph.Screens.Select(screen => screen.Name));
        Assert.Same(graph.Screens[0], graph.Start);
        Assert.Same(graph.Screens[1], graph.Home);
        Assert.True(graph.Rehomed);
        Assert.Null(graph.Home.FoundBy);
        Assert.Same(graph.Home, graph.Screens[2].FoundBy!.From);
        Assert.All(graph.Screens, screen => Assert.Equal(AndroidScreenProgress.Investigated, screen.Progress));
        Assert.Equal(["Dialog 1", "Screen 2", "Screen 3"], report.Screens.Select(visit => visit.Screen.Name));
        Assert.Equal(0, app.Asked);
        Assert.Equal(0, app.BackOnHome);
        // The only Back closed Screen 3; none was sent on the screen the dialog closed onto.
        Assert.Equal(1, modes.Backs);
        Assert.Contains(graph.Edges, edge => edge.Method == AndroidNavigationMethod.Touch && edge.From.Name == "Dialog 1" &&
            edge.To.Name == "Screen 2" && edge.Action == "Fixture continue");
        Assert.Equal("This tap closed the dialog that was open when exploration started and was the last planned tap, so testing " +
            "of the dialog ended there with nothing left to send.", Assert.Single(report.Screens[0].Input!.Findings).DirectTouch[^1]);
        Assert.EndsWith("1 tap left the screen; it closed the dialog that was open when exploration started, and no planned taps " +
            "were left.", report.Screens[0].Input!.DirectTouch, StringComparison.Ordinal);
        Assert.Equal("Investigation finished on the selected viewport.", report.Screens[0].Input!.Status);
        var lines = graph.Describe();
        Assert.StartsWith("Found 2 screens and 1 dialog in the app, starting from Dialog 1, Untitled screen, a dialog that was open " +
            "when exploration started. It closed onto Screen 2, Untitled screen, which was taken as home, because a dialog " +
            "cannot be brought back on request.", lines[0], StringComparison.Ordinal);
        Assert.Contains(lines, line => line.StartsWith("Dialog 1, Untitled screen: open when exploration started; investigated.",
            StringComparison.Ordinal) && line.EndsWith("No input method reached it; it was already open.", StringComparison.Ordinal));
        Assert.Contains(rig.Markers, marker => marker.Contains("Dialog 1, open when exploration started, closed onto Screen 2, which is home now.",
            StringComparison.Ordinal));
        Assert.All(rig.Markers, marker => Assert.DoesNotContain("Fixture", marker));
    }

    [Fact]
    public async Task ExplorationThatStartsOnADialogTakesHomeFromWhereTheLauncherEntryOpensTheApp()
    {
        var (_, app, service, _) = ExplorationRig();
        app.AddOutside("browser", 40);
        app.Add("home", 11, Viewport, null, null, ("stay", "Fixture stay", null));
        app.Add("dialog", 31, new(30, 150, 270, 350), "home", "home", ("leave", "Fixture open browser", "browser"));
        app.ReopensOn = "home";
        app.Show("dialog");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        Assert.Equal(0, app.Asked);
        Assert.Equal(0, app.BackOnHome);
        Assert.True(graph.Rehomed);
        Assert.Equal("Dialog 1", graph.Start.Name);
        Assert.Equal(AndroidScreenKind.Screen, graph.Home.Kind);
        Assert.Equal(AndroidScreenProgress.Investigated, graph.Home.Progress);
        Assert.Equal("Exploration finished: every screen found in the app was investigated.", report.Status);
    }

    [Fact]
    public async Task WhileHomeIsTheStartingDialogTheTesterIsAskedForAScreenNeverTheDialog()
    {
        // The launcher entry opens the app on another dialog, so nothing can be taken as home without the tester.
        var (_, app, service, _) = ExplorationRig();
        app.AddOutside("browser", 40);
        app.Add("home", 11, Viewport, null, null, ("stay", "Fixture stay", null));
        app.Add("dialog", 31, new(30, 150, 270, 350), "home", "home", ("leave", "Fixture open browser", "browser"));
        app.Add("notice", 32, new(30, 100, 270, 300), "home", "home", ("ok", "Fixture notice OK", "home"));
        app.ReopensOn = "notice";
        app.Show("dialog");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var message = Assert.Single(app.Messages);
        Assert.StartsWith("Exploration started on \"Untitled screen\" (Dialog 1), a dialog, and the recorder cannot bring a dialog back. ",
            message, StringComparison.Ordinal);
        Assert.Contains("Please put the app on one of its screens; the recorder takes it as home.", message, StringComparison.Ordinal);
        Assert.DoesNotContain("Please go to", message, StringComparison.Ordinal);
        Assert.True(graph.Rehomed);
        Assert.Equal(AndroidScreenKind.Screen, graph.Home.Kind);
        Assert.Equal(AndroidScreenProgress.Investigated, graph.Home.Progress);
    }

    [Fact]
    public async Task TapsLeftAfterGoingUpAreSentOnALaterTouchOnlyVisit()
    {
        var (_, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"), ("stay", "Fixture stay", null));
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var detail = report.Graph!.Screens[1];
        Assert.Equal(AndroidScreenProgress.Investigated, detail.Progress);
        Assert.Equal(2, detail.Visits);
        Assert.Empty(detail.Pending);
        var input = report.Screens[1].Input!;
        Assert.Equal([AndroidTouchOutcome.LeftScreen, AndroidTouchOutcome.NoResponse], input.Findings.Select(finding => finding.TouchOutcome));
        Assert.Contains(input.Findings[1].DirectTouch, line => line.StartsWith("Later visit. ", StringComparison.Ordinal));
        Assert.Contains("Later visit:", input.DirectTouch);
        // Explore by Touch sampled both of detail's targets on the first visit, and the swipe pass touched both again to
        // give TalkBack a starting focus, which this app never reports; nothing was touched on the later visit.
        Assert.Equal(4, app.Explored.Count(name => name == "detail"));
        Assert.Contains("Explore by Touch on 2 targets did not give a single TalkBack focus", report.Screens[1].Input!.Swipe);
    }

    [Fact]
    public async Task ATouchOnlyVisitThatStopsBeforeItsFirstTapFinishesTheScreenAndLeavesNoMethodToRunLater()
    {
        // Screen 2's first tap goes up to Screen 1, so its other tap is left for a later visit that sends only the taps left.
        // That visit stops before its first tap, on Android's report of a window added elsewhere as TalkBack is switched off
        // for the taps. Its direct touch pass is not left as a method to run later: that would send the tap that leaves the
        // screen again, and a screen can then go back and forth between the two kinds of visit without end.
        var (rig, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"), ("stay", "Fixture stay", null));
        var reported = false;
        modes.Switched = on =>
        {
            if (!on && !reported && rig.Markers.Any(marker => marker.Contains("remaining taps only", StringComparison.Ordinal)))
            {
                reported = true;
                rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, windowChanges: 0x1, windowId: App.Id + 7,
                    package: "org.example.system");
            }
        };
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var detail = report.Graph!.Screens[1];
        Assert.Single(rig.Markers, marker => marker.Contains("investigating Screen 2, remaining taps only.", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Markers, marker => marker.Contains("remaining methods only", StringComparison.Ordinal));
        Assert.Equal(AndroidScreenProgress.PartlyInvestigated, detail.Progress);
        Assert.Equal(AndroidInvestigationPasses.None, detail.PendingPasses);
        Assert.Empty(detail.Pending);
        Assert.Equal("testing stopped early; see its section; the taps left for it that this visit did not send were not tried", detail.Note);
        Assert.Equal([AndroidTouchOutcome.LeftScreen, AndroidTouchOutcome.NotRun], report.Screens[1].Input!.Findings.Select(finding => finding.TouchOutcome));
        Assert.Contains("Android reported a window change", report.Screens[1].Input!.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATouchOnlyVisitThatStopsAfterSendingEveryTapLeftDoesNotSayTapsWereLeftUntried()
    {
        // As above, Screen 2's other tap is left for a visit that sends only the taps left. Android reports a window added
        // elsewhere just after that tap, so the visit stops, but no tap left for it was left unsent.
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture return home", "home"), ("stay", "Fixture stay", null));
        var reported = false;
        app.Tapped = label =>
        {
            if (label == "Fixture stay" && !reported &&
                rig.Markers.Any(marker => marker.Contains("remaining taps only", StringComparison.Ordinal)))
            {
                reported = true;
                rig.Event(AndroidAccessibilityRecords.WindowsChangedName, null, windowChanges: 0x1, windowId: App.Id + 7,
                    package: "org.example.system");
            }
        };
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var detail = report.Graph!.Screens[1];
        Assert.True(reported);
        Assert.Contains("Android reported a window change", report.Screens[1].Input!.Status, StringComparison.Ordinal);
        Assert.Empty(detail.Pending);
        Assert.Equal("testing stopped early; see its section", detail.Note);
    }

    [Fact]
    public async Task ABackThatOpensADialogHasTheDialogInvestigatedWhereItIsAndIsNeverSentThereAgainToGoBack()
    {
        var (_, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("caught", "Fixture open caught", "caught"), ("stay", "Fixture stay", null));
        app.Add("caught", 32, Viewport, null, "leave", ("nothing", "Fixture nothing", null));
        app.Add("leave", 33, new(30, 150, 270, 350), "caught", "caught", ("stay-here", "Fixture stay here", "caught"));
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        var unexpected = Assert.Single(graph.Edges, edge => edge.Unexpected);
        Assert.Equal(("Screen 2", "Dialog 3", "Screen 1"), (unexpected.From.Name, unexpected.To.Name, unexpected.Expected!.Name));
        // The Back that opened the dialog is how it was found, and the dialog is investigated where it is, without the tester.
        Assert.Same(unexpected, graph.Screens[2].FoundBy);
        Assert.Contains("Back on Screen 2 went to Dialog 3, not Screen 1 as expected.", graph.Describe());
        Assert.All(graph.Screens, screen => Assert.Equal(AndroidScreenProgress.Investigated, screen.Progress));
        Assert.Equal(["Screen 1", "Dialog 3", "Screen 2"], report.Screens.Select(visit => visit.Screen.Name));
        Assert.Equal(0, app.BackOnHome);
        // Back on Screen 2 is not sent again to go back to Screen 1, which no control there reaches; the tester is asked once.
        Assert.Equal(1, app.Asked);
        Assert.Contains(graph.Edges, edge => edge.Method == AndroidNavigationMethod.Tester && edge.To == graph.Home);
        var lines = graph.Describe();
        Assert.Contains(lines, line => line.StartsWith("Dialog 3, ", StringComparison.Ordinal) &&
            line.Contains(": first reached with Back on Screen 2, which opened it, not Screen 1 as expected; investigated.",
                StringComparison.Ordinal));
        Assert.Contains("Screen 1 > Screen 2 > Dialog 3: a dialog opened from Screen 2 by Back.", graph.Hierarchy());
    }

    [Fact]
    public async Task AReturnThatLandsOnAScreenAlreadyInvestigatedGoesOnFromItWithoutTheTester()
    {
        // Home leads to two screens; the first is investigated first. Back on the screen the second's tap opens goes to
        // the first, not back to the second: the phone is then on a screen already investigated, off the way there.
        var (rig, app, service, _) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("first", "Fixture open first", "first"), ("second", "Fixture open second", "second"));
        app.Add("first", 30, Viewport, null, "home", ("stay", "Fixture stay", null));
        app.Add("second", 31, Viewport, null, "home", ("deeper", "Fixture open deeper", "deeper"));
        app.Add("deeper", 32, Viewport, null, "first", ("rest", "Fixture rest", null));
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        var graph = report.Graph!;
        Assert.Equal("Exploration finished: every screen found in the app was investigated.", report.Status);
        Assert.Equal(["Screen 1", "Screen 2", "Screen 3", "Screen 4"], graph.Screens.Select(screen => screen.Name));
        Assert.All(graph.Screens, screen => Assert.Equal(AndroidScreenProgress.Investigated, screen.Progress));
        var unexpected = Assert.Single(graph.Edges, edge => edge.Unexpected);
        Assert.Equal(("Screen 4", "Screen 2", "Screen 3"), (unexpected.From.Name, unexpected.To.Name, unexpected.Expected!.Name));
        // The exploration went on from Screen 2 by Back, along the way home first reached it, without asking the tester.
        Assert.Equal(0, app.Asked);
        Assert.Equal(0, app.BackOnHome);
        Assert.Contains(rig.Markers, marker => marker.Contains("the app is on Screen 2, already known, reached from Screen 1; going on from there.",
            StringComparison.Ordinal));
        Assert.Contains(graph.Edges, edge => edge is { Method: AndroidNavigationMethod.Back, Unexpected: false, Times: > 1 } &&
            edge.From.Name == "Screen 2" && edge.To.Name == "Screen 1");
        Assert.DoesNotContain(graph.Edges, edge => edge.Method == AndroidNavigationMethod.Tester);
    }

    /// <summary>
    /// A screen whose progress line and message count change by themselves, slowly enough that motion is never learned.
    /// Each step moves the progress bar and its text and, every other step, the message count.
    /// </summary>
    private sealed class SelfChangingScreen
    {
        public readonly Rig Rig = new();
        public readonly AndroidTreeNode Root = Node(0, Viewport);
        public readonly AndroidTreeNode Progress = Node(1, new(15, 35, 285, 75)) with { Text = "Download progress: 10%", LiveRegion = 1 };
        public readonly AndroidTreeNode Messages = Node(2, new(15, 400, 285, 440)) with { Text = "New messages: 1" };
        public readonly AndroidTreeNode Button = Node(3, new(100, 200, 200, 240)) with { Text = "Fixture action", Clickable = true };
        public static readonly AndroidNodeBounds Card = new(15, 260, 285, 390);
        public long Phone = Started - 50_000_000;
        public int Percent = 10, Count = 1, Steps;
        public readonly List<AndroidTalkBackFragment> Speech = [];
        private ulong _frame = 1;
        private long _tree = 2;

        public SelfChangingScreen()
        {
            Rig.Publish(_tree, nodes: Nodes());
        }

        public AndroidTreeNode[] Nodes() =>
            [Root, Progress with { Text = $"Download progress: {Percent}%" }, Messages with { Text = $"New messages: {Count}" }, Button];

        public void Step()
        {
            Steps++;
            Percent += 10;
            Count += Steps % 2;
            Phone += 1_000_000_000;
            var picture = Paint();
            Colour(picture, new(15, 35, 15 + Percent * 2, 75), 30, 30, 200);
            Colour(picture, new(15, 400, 15 + Count * 20, 440), 200, 30, 30);
            // A card with no Android node whose whole picture changes, as a carousel's slide does.
            var shade = (byte)(Steps % 2 == 1 ? 60 : 180);
            Colour(picture, Card, shade, shade, shade);
            Rig.Preview.Publish(1, ++_frame, 300, 500, picture, Phone);
            Rig.Publish(++_tree, nodes: Nodes(), at: Phone);
            var nodes = Nodes();
            Rig.Event(AndroidTalkBackSignals.ContentChanged, nodes[1], Phone, contentChanges: 2);
            // TalkBack speaks the polite live region, caused by the change event.
            Speech.Add(new("fixture", nodes[1].Text!, "event", AndroidTalkBackSignals.ContentChanged, Phone / 1_000_000 + 60, "",
                (Phone + 200_000_000) / 1000, 0, 1));
            if (Steps % 2 == 1)
            {
                Rig.Event(AndroidTalkBackSignals.ContentChanged, nodes[2], Phone, contentChanges: 2);
            }
            if (Steps == 3)
            {
                // TalkBack reads the unannounced line when its focus reaches it, which is not speech of the change.
                Speech.Add(new("fixture", nodes[2].Text!, "event", "TYPE_VIEW_ACCESSIBILITY_FOCUSED", Phone / 1_000_000 + 300, "",
                    (Phone + 300_000_000) / 1000, 0, 1));
            }
            Rig.Preview.Publish(1, ++_frame, 300, 500, picture, Phone + 100_000_000);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheQuietWatchLetsTestingGoOnPastTextThatChangesByItselfAndReportsItsSpeech(bool watched)
    {
        var screen = new SelfChangingScreen();
        var service = screen.Rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(screen.Button.Text, screen.Button.Bounds)],
            new("Fixture tree", [Match(screen.Button)]));
        var modes = new ModeRig { OnTab = screen.Step };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                screen.Rig.Event("TYPE_VIEW_CLICKED", screen.Nodes()[3], screen.Phone + 20_000_000);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                screen.Phone + 10_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", screen.Phone + 5_000_000)));
        if (!watched)
        {
            // The same changes during the model's discovery, with no watch to learn them.
            screen.Step();
            screen.Step();
        }
        var waits = watched ? 0 : 2;
        service.ConfigureQuietWatch(watched ? TimeSpan.FromMilliseconds(400) : TimeSpan.Zero, async token =>
        {
            if (waits++ < 2)
            {
                screen.Step();
            }
            await Task.Delay(30, token);
        }, () => screen.Speech);

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, null, TestContext.Current.CancellationToken);
        if (!watched)
        {
            Assert.StartsWith("The app picture changed substantially during discovery", report.Status, StringComparison.Ordinal);
            Assert.Null(report.QuietWatch);
            return;
        }
        Assert.Contains("Investigation finished", report.Status);
        Assert.Equal(AndroidTouchOutcome.Click, Assert.Single(report.Findings).TouchOutcome);
        var watch = report.QuietWatch!;
        Assert.Equal("The screen was watched for 0.4 s before any input. 3 items changed by themselves, so their changes are not " +
            "credited to any input and their areas were left out of the picture check while they went on changing.", watch.Summary);
        Assert.Equal("At (150, 220): Android reported a click on the matched node (event 7).", Assert.Single(report.Findings[0].DirectTouch));
        var progress = Assert.Single(watch.Items, item => item.Label?.StartsWith("Download progress", StringComparison.Ordinal) == true);
        Assert.Equal(["Download progress: 10%", "Download progress: 20%", "Download progress: 30%", "Download progress: 40%",
            "Download progress: 50%"], progress.Values);
        Assert.Equal((2, 2), (progress.WatchChanges, progress.LaterChanges));
        Assert.False(progress.Moving);
        Assert.Equal(1.0, progress.PeriodSeconds!.Value, 2);
        Assert.Equal("Declared a polite live region (declaration).", progress.Declaration);
        Assert.Equal("TalkBack spoke the new text after 4 of its 4 changes (observation from TalkBack's log).", progress.Speech);
        Assert.Null(progress.Review);
        var messages = Assert.Single(watch.Items, item => item.Label?.StartsWith("New messages", StringComparison.Ordinal) == true);
        Assert.Equal("Declared no live region (declaration).", messages.Declaration);
        Assert.Equal("TalkBack did not speak the new text after any of the 2 changes it was known to be on for " +
            "(observation from TalkBack's log). TalkBack read its text after 1 change only because its focus or a touch reached it, " +
            "which is not speech of the change (observation from TalkBack's log).", messages.Speech);
        Assert.Equal($"Text last read as \"{messages.Label}\"", messages.Name);
        Assert.Equal("it changed without input and was not announced: no live region, no TalkBack speech of it and no announcement event",
            messages.Review);
        var card = Assert.Single(watch.Items, item => item.Kind == AndroidSelfChangeKind.Picture);
        Assert.True(card.Moving);
        Assert.Null(card.Review);
        Assert.Equal(1.0, card.PeriodSeconds!.Value, 2);
        Assert.Equal("The model proposed no control whose label suggests it pauses or stops this content (inference from the labels).",
            card.PauseControl);

        var summary = AndroidInvestigationSummary.Build([Proposal(screen.Button.Text, screen.Button.Bounds)],
            new("Fixture tree", [Match(screen.Button)]), report, null);
        var group = Assert.Single(summary.NeedsReview, group => group.Method == AndroidInvestigationSummary.ChangesGroup);
        Assert.StartsWith($"Text last read as \"{messages.Label}\": it changed without input", Assert.Single(group.Targets), StringComparison.Ordinal);
        Assert.Contains(summary.Counts, line => line.StartsWith(
            "Changes without input: the quiet watch found 3 items that changed by themselves in 0.4 s; 1 listed for review",
            StringComparison.Ordinal));
        Assert.Contains("and so does 1 change without input", summary.Headline, StringComparison.Ordinal);
    }

    /// <summary>
    /// A card that moves to the next of three slides, changing colour and text, every 2 seconds of phone time, with a
    /// button that pauses and restarts it. Phone time moves on only when the recorder waits.
    /// </summary>
    private sealed class SlideShowScreen
    {
        public readonly Rig Rig = new();
        public readonly AndroidNodeBounds CardBox;
        public readonly AndroidTreeNode Card;
        public readonly AndroidTreeNode Pause;
        /// <summary>
        /// The Dynamic Fixture's layout of 2026-12-01: the card's words are only drawn, and it ends just above Pause slides,
        /// inside the same tile row, so the picture area found moving takes in the button's top. The button is drawn, and
        /// shows pressed for 0.8 s after a tap.
        /// </summary>
        private readonly bool _beside;
        private long _pressedUntil = long.MinValue;
        private static readonly string[] Names = ["Morning offers", "Weekend events", "New arrivals"];
        private static readonly byte[][] Shades = [[30, 90, 170], [40, 125, 50], [105, 30, 155]];
        public long Phone = Started - 50_000_000;
        public int Slide, Taps;
        public bool Paused;
        private long _lastSlide = Started - 50_000_000;
        private ulong _frame = 1;
        private long _tree = 2;

        public SlideShowScreen(bool beside = false)
        {
            _beside = beside;
            CardBox = beside ? new(15, 260, 285, 378) : new(15, 260, 285, 390);
            Card = Node(1, CardBox) with { Text = "Slide 1 of 3: Morning offers", ClassName = "android.widget.TextView" };
            Pause = Node(2, beside ? new(100, 380, 200, 420) : new(100, 400, 200, 440)) with { Text = "Pause slides", Clickable = true };
            Rig.Publish(_tree, nodes: Nodes());
            Show();
        }

        public AndroidTreeNode[] Nodes() => [Node(0, Viewport),
            Card with { Text = _beside ? "Slide card" : $"Slide {Slide + 1} of 3: {Names[Slide]}" },
            Pause with { Text = Paused ? "Play slides" : "Pause slides" }];

        public void Advance(long nanoseconds)
        {
            Phone += nanoseconds;
            if (!Paused && Phone - _lastSlide >= 2_000_000_000)
            {
                _lastSlide = Phone;
                Slide = (Slide + 1) % 3;
                if (!_beside)
                {
                    Rig.Publish(++_tree, nodes: Nodes(), at: Phone);
                    Rig.Event(AndroidTalkBackSignals.ContentChanged, Nodes()[1], Phone, contentChanges: 2);
                }
            }
            Show();
        }

        public void Tap()
        {
            Taps++;
            Paused = !Paused;
            _lastSlide = Phone;
            _pressedUntil = Phone + 800_000_000;
            Rig.Publish(++_tree, nodes: Nodes(), at: Phone);
            Rig.Event("TYPE_VIEW_CLICKED", Nodes()[2], Phone + 20_000_000);
        }

        private void Show()
        {
            var picture = Paint();
            Colour(picture, CardBox, Shades[Slide][0], Shades[Slide][1], Shades[Slide][2]);
            if (_beside)
            {
                // Drawn like the background until pressed, so the button's first picture does not join it to the slides.
                if (Phone < _pressedUntil)
                {
                    Colour(picture, Pause.Bounds, 150, 150, 150);
                }
            }
            Rig.Preview.Publish(1, ++_frame, 300, 500, picture, Phone);
        }
    }

    [Fact]
    public async Task AControlThatPausesASlideShowIsCheckedAndTappedAgainAndTheSlidesAreCounted()
    {
        var screen = new SlideShowScreen();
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
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            // The watch is timed by the clock; later waits by the phone's picture time.
            screen.Advance(testing ? 250_000_000 : 500_000_000);
            await Task.Delay(15, token);
        });

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        Assert.Equal(2, screen.Taps);
        Assert.False(screen.Paused);
        var finding = Assert.Single(report.Findings);
        Assert.Contains(finding.DirectTouch, line => line.StartsWith("Its label suggests it pauses moving content, and the moving " +
            "content did not change for 5.0 s after the tap (observation from the picture). The recorder tapped it again at (150, 420) " +
            "to start the content moving again; Android reported a click (event ", StringComparison.Ordinal));
        var card = Assert.Single(report.QuietWatch!.Items, item => item.Moving);
        var show = card.SlideShow!;
        Assert.Equal(3, show.Count);
        Assert.Equal(["Slide 1 of 3: Morning offers", "Slide 2 of 3: Weekend events", "Slide 3 of 3: New arrivals"],
            show.Slides.Select(slide => slide.Text).Distinct().Order());
        Assert.All(show.Slides, slide => Assert.NotNull(slide.Picture));
        Assert.Contains(show.Lines, line => line.StartsWith("Recognised as a slide show of 3 slides: slide ", StringComparison.Ordinal));
        Assert.Contains(show.Lines, line => line == "After the direct tap on \"Pause slides\", it did not change for 5.0 s, " +
            "twice its period plus 1 s (observation): the control stopped it.");
        Assert.Contains(show.Lines, line => line.StartsWith("The recorder tapped \"Pause slides\" again to start it moving again; " +
            "Android reported a click (event ", StringComparison.Ordinal) && line.Contains(", and it moved again ", StringComparison.Ordinal));
        Assert.DoesNotContain(show.Reviews, review => review.Contains("2.2.2", StringComparison.Ordinal));
        Assert.Null(card.Stopped);
        var summary = AndroidInvestigationSummary.Build([Proposal(screen.Pause.Text, screen.Pause.Bounds)],
            new("Fixture tree", [Match(screen.Pause)]), report, null);
        Assert.Contains(summary.Counts, line => line.EndsWith($"{card.Name} was recognised as a slide show of 3 slides.", StringComparison.Ordinal));
    }

    /// <summary>
    /// The carousel count and pause check of the Dynamic Fixture run of 2026-12-01, again: the slide area's bottom tile row
    /// takes in the top of Pause slides, whose press shows for 0.8 s after the tap. The press is not a slide change, so
    /// the control is found to stop the slides and is tapped again, and every slide is counted.
    /// </summary>
    [Fact]
    public async Task APauseControlBesideTheSlidesIsFoundToStopThemThoughItsPressShowsInTheSlideArea()
    {
        var screen = new SlideShowScreen(beside: true);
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
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(500), async token =>
        {
            screen.Advance(testing ? 250_000_000 : 500_000_000);
            await Task.Delay(15, token);
        });

        var report = await service.InvestigateProposalsAsync(start, plan, screen.Rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        var card = Assert.Single(report.QuietWatch!.Items, item => item.Moving);
        Assert.Equal(AndroidSelfChangeKind.Picture, card.Kind);
        var show = card.SlideShow!;
        Assert.Equal(3, show.Count);
        Assert.Contains(show.Lines, line => line.StartsWith("Recognised as a slide show of 3 slides: slide ", StringComparison.Ordinal));
        Assert.Contains(show.Lines, line => line == "After the direct tap on \"Pause slides\", it did not change for 5.0 s, " +
            "twice its period plus 1 s (observation): the control stopped it.");
        Assert.Contains(show.Lines, line => line.StartsWith("The recorder tapped \"Pause slides\" again to start it moving again; " +
            "Android reported a click (event ", StringComparison.Ordinal) && line.Contains(", and it moved again ", StringComparison.Ordinal));
        Assert.DoesNotContain(show.Reviews, review => review.Contains("2.2.2", StringComparison.Ordinal));
        Assert.Equal(2, screen.Taps);
        Assert.False(screen.Paused);
    }

    [Fact]
    public async Task ATapOnAControlThatChangesByItselfIsStillSentButItsOwnChangeIsNotCountedAsAResponse()
    {
        var rig = new Rig();
        var skip = Node(1, new(100, 200, 200, 240)) with { Text = "Skip in 5", Clickable = true };
        rig.Publish(2, nodes: [Node(0, Viewport), skip]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(skip.Text, skip.Bounds)], new("Fixture tree", [Match(skip)]));
        long phone = Started - 50_000_000;
        ulong frame = 1;
        var left = 5;
        long tree = 2;
        void Step()
        {
            left--;
            phone += 1_000_000_000;
            var picture = Paint();
            var shade = (byte)(left % 2 == 0 ? 40 : 200);
            Colour(picture, skip.Bounds, shade, shade, shade);
            var now = skip with { Text = $"Skip in {left}" };
            rig.Preview.Publish(1, ++frame, 300, 500, picture, phone);
            rig.Publish(++tree, nodes: [Node(0, Viewport), now], at: phone);
            rig.Event(AndroidTalkBackSignals.ContentChanged, now, phone, contentChanges: 2);
            rig.Preview.Publish(1, ++frame, 300, 500, picture, phone + 100_000_000);
        }
        var modes = new ModeRig { OnTab = Step };
        service.ConfigureInvestigation((_, _, kind, _) =>
        {
            var started = phone + 10_000_000;
            if (kind == AndroidInvestigationInput.Tap)
            {
                // No click: only the control's own countdown changes the picture after the tap.
                Step();
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched", started));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", phone + 5_000_000)));
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(300), async token =>
        {
            if (waits++ < 2)
            {
                Step();
            }
            await Task.Delay(30, token);
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        Assert.Contains("Investigation finished", report.Status);
        var finding = Assert.Single(report.Findings);
        Assert.Equal(AndroidTouchOutcome.NoResponse, finding.TouchOutcome);
        Assert.Contains("No Android click was matched; the picture here changes by itself, as the quiet watch saw, so a change " +
            "after the tap was not counted as a response.", Assert.Single(finding.DirectTouch), StringComparison.Ordinal);
        var item = Assert.Single(report.QuietWatch!.Items);
        Assert.StartsWith("Skip in ", item.Label, StringComparison.Ordinal);
        Assert.Equal("Skip in 5", item.Values[0]);
    }

    [Fact]
    public async Task AWindowThatAppearsDuringTheQuietWatchStopsTestingAndSaysWhenItCame()
    {
        var rig = new Rig();
        var button = Node(1, new(100, 200, 200, 240)) with { Text = "Fixture action", Clickable = true };
        rig.Publish(2, nodes: [Node(0, Viewport), button]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var start = service.Capture()!;
        var plan = AndroidProposalInputPlan.Build(start, [Proposal(button.Text, button.Bounds)], new("Fixture tree", [Match(button)]));
        var modes = new ModeRig();
        service.ConfigureInvestigation((_, _, _, _) => throw new InvalidOperationException("No input during the watch"),
            () => modes, _ => Task.CompletedTask);
        var waits = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(300), async token =>
        {
            if (++waits == 2)
            {
                rig.PublishInFront(3, 31, PackageName);
                rig.Event(AndroidAccessibilityRecords.WindowStateChangedName, null, Started + 100_000_000, windowId: 31);
            }
            await Task.Delay(20, token);
        });

        var report = await service.InvestigateProposalsAsync(start, plan, rig.Marker, null, TestContext.Current.CancellationToken);
        var appeared = report.Appeared!;
        Assert.Equal("the quiet watch", appeared.Pass);
        Assert.Null(appeared.SinceInput);
        Assert.StartsWith("Testing was interrupted by a window that appeared without input: Another window of this app appeared " +
            "without input about ", report.Status, StringComparison.Ordinal);
        Assert.Contains("after the recorder arrived on the screen, before any input.", report.Status, StringComparison.Ordinal);
        Assert.Empty(modes.Changes);
        var summary = AndroidInvestigationSummary.Build([Proposal(button.Text, button.Bounds)], null, report, null);
        Assert.Contains(summary.NeedsReview, group => group.Method == AndroidInvestigationSummary.ChangesGroup &&
            group.Targets.Any(line => line.EndsWith("Testing of the screen stopped there.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task AWindowThatAppearsWithoutInputIsItsOwnNodeAndTheScreenItInterruptedIsInvestigatedAgain()
    {
        var (_, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("stay", "Fixture stay", null));
        app.Add("ending", 31, new(30, 150, 270, 350), "home", "home", ("continue", "Fixture continue", "home"));
        app.Show("home");
        var watches = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(150), async token =>
        {
            if (++watches == 1)
            {
                app.Show("ending");
            }
            await Task.Delay(20, token);
        });

        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);
        var graph = report.Graph!;
        Assert.Equal(["Screen 1", "Dialog 2"], graph.Screens.Select(screen => screen.Name));
        var dialog = graph.Screens[1];
        Assert.NotNull(dialog.Appeared);
        Assert.Same(graph.Home, dialog.AppearedOver);
        Assert.Contains(graph.Edges, edge => edge.Method == AndroidNavigationMethod.WithoutInput && edge.From == graph.Home && edge.To == dialog);
        Assert.Null(dialog.FoundBy);
        Assert.Equal(1, graph.Home.Restarts);
        Assert.Equal(AndroidScreenProgress.Investigated, graph.Home.Progress);
        var home = Assert.Single(report.Screens, visit => visit.Screen == graph.Home);
        Assert.NotNull(home.Interrupted?.Appeared);
        Assert.Contains("Investigation finished", home.Input!.Status);
        Assert.Null(home.Input.Appeared);
        // The dialog that interrupted the first investigation is still a change without input to review.
        Assert.Same(home.Interrupted!.Appeared, home.Input.Interruption);
        Assert.NotNull(home.Rematch);
        var summary = AndroidInvestigationSummary.Build(home.Discovery.Proposals!, home.Rematch, home.Input, null);
        Assert.Contains(summary.NeedsReview, group => group.Method == AndroidInvestigationSummary.ChangesGroup &&
            group.Targets.Any(line => line.EndsWith("It interrupted the first investigation, so the screen was investigated again from the start.",
                StringComparison.Ordinal)));
        var lines = graph.Describe();
        Assert.Contains(lines, line => line.StartsWith("Dialog 2, ", StringComparison.Ordinal) &&
            line.Contains(": appeared without input over Screen 1, about ", StringComparison.Ordinal) &&
            line.Contains(", before any input, during the quiet watch;", StringComparison.Ordinal) &&
            line.EndsWith("No input method reached it; it appeared by itself.", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("Screen 1, ", StringComparison.Ordinal) &&
            line.Contains(" Dialog 2 appeared over it without input.", StringComparison.Ordinal) &&
            line.Contains("investigated again from the start", StringComparison.Ordinal) && !line.Contains("Leads to", StringComparison.Ordinal));
        Assert.Contains("Dialog 2 closed onto Screen 1, the screen it appeared over. Back was not sent there, because a dialog " +
            "cannot be brought back on request.", lines);
        Assert.Equal(0, app.BackOnHome);
        Assert.Equal(0, modes.Backs);
        Assert.Equal(0, app.Asked);
    }

    [Fact]
    public void AProposalWhoseTextChangedKeepsTheNodeAtItsPlaceWhenMatchedAgain()
    {
        var rig = new Rig();
        var slide = Node(1, new(15, 260, 285, 390)) with { Text = "Slide 3 of 3", ClassName = "android.widget.TextView" };
        var button = Node(2, new(100, 400, 200, 440)) with { Text = "Fixture pause", Clickable = true };
        rig.Publish(2, nodes: [Node(0, Viewport), slide, button]);
        var service = rig.Service(() => throw new InvalidOperationException());
        var before = service.Capture()!;
        var described = AndroidInteractionInventory.Describe(before.App, includeWithoutActions: true, redactPasswords: false);
        AndroidProposalTreeMatch Earlier(AndroidTreeNode node) => new(AndroidProposalTreeMatchKind.Matched,
            [new(described.Single(item => item.NodeIndex == node.Index), node.Bounds)]);
        var earlier = new AndroidProposalTreeReport("Earlier", [Earlier(slide), Earlier(button)]);

        // Later the slide's words are different, so matching by name alone finds it ambiguous.
        rig.Publish(3, nodes: [Node(0, Viewport), slide with { Text = "Slide 1 of 3" }, button]);
        var current = service.Capture()!;
        var now = new AndroidProposalTreeReport("Now", [new(AndroidProposalTreeMatchKind.Ambiguous, []), Earlier(button)]);
        var kept = AndroidProposalTreeMatching.KeepPlaces(earlier, now, current);

        Assert.Equal(AndroidProposalTreeMatchKind.Matched, kept.Matches[0].Kind);
        Assert.Equal(slide.Index, kept.Matches[0].Candidates[0].Item.NodeIndex);
        Assert.Equal("Slide 1 of 3", kept.Matches[0].Candidates[0].Item.Label);
        Assert.Same(now.Matches[1], kept.Matches[1]);
        Assert.EndsWith("1 of them was matched by place alone, to the node of the same kind at the place matched earlier, " +
            "because its words had changed (inference).", kept.Summary, StringComparison.Ordinal);

        // A node of another kind at that place is not taken for it.
        rig.Publish(4, nodes: [Node(0, Viewport), slide with { Text = "Slide 2 of 3", ClassName = "android.widget.Button" }, button]);
        var other = AndroidProposalTreeMatching.KeepPlaces(earlier, now, service.Capture()!);
        Assert.Equal(AndroidProposalTreeMatchKind.Ambiguous, other.Matches[0].Kind);
    }

    [Fact]
    public void AnotherPackagesWindowChangeNearAToastIsTheToastsWindow()
    {
        var rig = new Rig();
        var start = rig.Service(() => throw new InvalidOperationException()).Capture()!;
        AndroidAccessibilityEvent Change(long at, string package = "com.android.systemui", int window = 99) => new()
        {
            Index = 9, EventType = 0x400000, EventTypeName = AndroidAccessibilityRecords.WindowsChangedName,
            EventTimeMilliseconds = at / 1_000_000, ReceivedPhoneNanoseconds = at, HandledPhoneNanoseconds = at,
            WindowId = window, PackageName = package
        };
        long[] toasts = [Started];
        Assert.True(AndroidInteractionExploration.ToastWindow(Change(Started - 500_000_000), start, toasts));
        Assert.True(AndroidInteractionExploration.ToastWindow(Change(Started + 5_500_000_000), start, toasts));
        Assert.False(AndroidInteractionExploration.ToastWindow(Change(Started + 7_000_000_000), start, toasts));
        Assert.False(AndroidInteractionExploration.ToastWindow(Change(Started, PackageName, 31), start, toasts));
        Assert.False(AndroidInteractionExploration.ToastWindow(Change(Started), start, []));
    }

    /// <summary>
    /// As in the phone run at 3a8445f: the Session ending dialog appeared by itself over the fixture's only screen, its
    /// Continue closed it, and the screen it closed onto, in the same Android window, was not matched to the screen below.
    /// Back was sent there and ended the app. A dialog that appeared without input cannot be brought back, so once its
    /// window is gone Back is never sent. The screen it closed onto is listed in the Android window the screen below was
    /// last read from, so it is that screen with other content, and the report says how its tree differed, as inference.
    /// </summary>
    [Fact]
    public async Task ADialogThatAppearedWithoutInputAndClosedIsNeverFollowedByBack()
    {
        var (_, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("stay", "Fixture stay", null));
        app.Add("ending", 31, new(30, 150, 270, 350), "home", "home", ("continue", "Fixture continue", "lookalike"));
        app.Add("lookalike", 11, Viewport, null, "launcher", ("stay", "Fixture stay", null), ("extra", "Fixture extra", null));
        app.AddOutside("launcher", 40);
        app.Show("home");
        var watches = 0;
        service.ConfigureQuietWatch(TimeSpan.FromMilliseconds(150), async token =>
        {
            if (++watches == 1)
            {
                app.Show("ending");
            }
            await Task.Delay(20, token);
        });

        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);
        Assert.Equal(0, modes.Backs);
        Assert.Equal(0, app.BackOnHome);
        Assert.Empty(modes.Reopened);
        var graph = report.Graph!;
        Assert.Equal(["Screen 1", "Dialog 2"], graph.Screens.Select(screen => screen.Name));
        var dialog = Assert.Single(report.Screens, visit => visit.Screen == graph.Screens[1]);
        Assert.Contains("This tap closed the dialog that appeared without input and was the last planned tap, so testing of the " +
            "dialog ended there with nothing left to send.", dialog.Input!.Findings[0].DirectTouch);
        Assert.Equal(AndroidScreenProgress.Investigated, graph.Screens[1].Progress);
        Assert.Contains("Dialog 2 closed onto Screen 1, the screen it appeared over. Back was not sent there, because " +
            "a dialog cannot be brought back on request.", graph.Describe());
        Assert.Contains("When Dialog 2 closed, the screen below it was matched to Screen 1 by Android window 11, the window Screen 1 " +
            "was last read from; its tree differed, so its content changed in that window: nodes only in the tree read when the " +
            "dialog closed: 1 Button#extra!n. This is inferred from the window; the trees did not match.", graph.Describe());
        Assert.DoesNotContain(graph.Describe(), line => line.Contains("as expected", StringComparison.Ordinal));
        // The phone was already on home, which was then investigated again from the start; the tester was not asked.
        Assert.Equal(0, app.Asked);
        Assert.Equal(AndroidScreenProgress.Investigated, graph.Home.Progress);
    }

    /// <summary>Back that left the app, and a launcher entry that could not open it again: Android's reason is in the report.</summary>
    [Fact]
    public async Task BackThatLeavesTheAppSaysWhyTheLauncherEntryCouldNotOpenIt()
    {
        var (app, service, modes) = BackLeavesTheAppRig();
        modes.ReopenProblem = "Android did not confirm opening the app from its launcher entry.";
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Single(modes.Reopened);
        Assert.Equal(1, app.Asked);
        Assert.Contains("Back on Screen 2 left the app, which Back does on the first screen of an app's task; the recorder could not " +
            "open the app again from its launcher entry: Android did not confirm opening the app from its launcher entry.",
            report.Graph!.Describe());
    }

    /// <summary>
    /// Exploration started on a screen above the app's first screen; a tap went down to the first screen, where Back closes
    /// the app. The app is opened again once from its launcher entry, as from its icon, and never force-stopped.
    /// </summary>
    private static (FakeApp App, AndroidInteractionExploration Service, ModeRig Modes) BackLeavesTheAppRig()
    {
        var (_, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, "first", ("start", "Fixture return to start", "first"));
        app.Add("first", 12, Viewport, null, "launcher", ("nothing", "Fixture first nothing", null));
        app.AddOutside("launcher", 40);
        // A screen no action reaches, as one the app restores from an earlier session.
        app.Add("elsewhere", 13, Viewport, null, null, ("elsewhere", "Fixture elsewhere nothing", null));
        app.Show("home");
        return (app, service, modes);
    }

    [Fact]
    public async Task BackThatLeavesTheAppReopensItOnceAndAScreenNotYetInvestigatedIsInvestigatedThere()
    {
        var (app, service, modes) = BackLeavesTheAppRig();
        app.ReopensOn = "first";
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Single(modes.Reopened);
        Assert.Equal(0, app.Asked);
        var graph = report.Graph!;
        Assert.Contains(graph.Edges, edge => edge.Method == AndroidNavigationMethod.Launcher &&
            edge.From.Kind == AndroidScreenKind.OutsideApp && edge.To.Name == "Screen 2");
        Assert.Contains("Back on Screen 2 left the app, which Back does on the first screen of an app's task; the recorder " +
            "opened the app again from its launcher entry, and it opened on Screen 2, not Screen 1.", graph.Describe());
        Assert.All(graph.Screens.Where(screen => screen.Kind != AndroidScreenKind.OutsideApp),
            screen => Assert.Equal(AndroidScreenProgress.Investigated, screen.Progress));
        Assert.Equal(0, app.BackOnHome);
    }

    [Fact]
    public async Task BackThatLeavesTheAppReopensItOnceAndNamesWhereThePhoneIsForTheTester()
    {
        var (app, service, modes) = BackLeavesTheAppRig();
        app.ReopensOn = "elsewhere";
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        // The launcher entry, which has just opened the app there, is not tried again as a way off; a restart is, and this
        // phone cannot do one, so the tester is asked (Decision 1).
        Assert.Single(modes.Reopened);
        Assert.Equal([PackageName], modes.Restarted);
        Assert.Equal(1, app.Asked);
        var message = Assert.Single(app.Messages);
        Assert.StartsWith("Exploration started on \"Untitled screen\" (Screen 1), so that screen is home", message, StringComparison.Ordinal);
        Assert.Contains("The app is on Screen 4, \"Untitled screen\".", message, StringComparison.Ordinal);
        Assert.Contains("open it from its icon, but do not force-stop it or clear its data", message, StringComparison.Ordinal);
        Assert.DoesNotContain("home screen", message, StringComparison.Ordinal);
        var graph = report.Graph!;
        Assert.Contains(graph.Edges, edge => edge.Method == AndroidNavigationMethod.Launcher &&
            edge.From.Kind == AndroidScreenKind.OutsideApp && edge.To.Name == "Screen 4");
        Assert.Contains("Back on Screen 2 left the app, which Back does on the first screen of an app's task; the recorder " +
            "opened the app again from its launcher entry, and it opened on Screen 4, not Screen 1.", graph.Describe());
        Assert.Equal(0, app.BackOnHome);
        Assert.DoesNotContain(app.Messages, text => text.Contains("org.example.launcher", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BackThatLeavesTheAppNeedsNoTesterWhenTheLauncherEntryOpensHome()
    {
        var (app, service, modes) = BackLeavesTheAppRig();
        app.ReopensOn = "home";
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Single(modes.Reopened);
        Assert.Equal(0, app.Asked);
        Assert.Contains("Back on Screen 2 left the app, which Back does on the first screen of an app's task; the recorder " +
            "opened the app again from its launcher entry, and it opened on Screen 1, home.", report.Graph!.Describe());
        Assert.Equal(AndroidScreenProgress.Investigated, report.Graph!.Home.Progress);
    }

    [Fact]
    public async Task EachRequestToTheTesterSaysWhereThePhoneWasAndTheStopNamesIt()
    {
        var (app, service, _) = BackLeavesTheAppRig();
        app.ReopensOn = "elsewhere";
        app.TesterLeaves = "elsewhere";
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal(3, app.Asked);
        Assert.StartsWith("The app was still not on \"Untitled screen\" (Screen 1) when Continue was selected. " +
            "The app is on Screen 4, \"Untitled screen\".", app.Messages[1], StringComparison.Ordinal);
        Assert.Contains("Screen 1 was not confirmed after 3 requests to the tester. Each time Continue was selected: " +
            "The app is on Screen 4.", report.Status, StringComparison.Ordinal);
    }

    /// <summary>
    /// Screen 2 of the app has a tap that opens another app's screen inside the app's own task, as a sign-in library opens
    /// a browser's Custom Tab: Android lists an activity of the app below it, so Back closes it, as the launcher entry
    /// would not.
    /// </summary>
    private static (Rig Rig, FakeApp App, AndroidInteractionExploration Service, ModeRig Modes) InsideTaskRig(string opens)
    {
        var (rig, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("account", "Fixture account", "account"));
        app.Add("account", 30, Viewport, null, "home", ("signin", "Fixture sign in", opens), ("stay", "Fixture stay", null));
        app.Show("home");
        return (rig, app, service, modes);
    }

    [Fact]
    public async Task AnotherAppOpenedInsideTheAppsTaskIsClosedWithBackNotTheLauncherEntry()
    {
        var (rig, app, service, modes) = InsideTaskRig("web");
        app.AddInside("web", 40, "account");
        var backsOnWeb = 0;
        app.Showing = (from, _) => backsOnWeb += from == "web" ? 1 : 0;
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Empty(modes.Reopened);
        Assert.Equal(0, app.Asked);
        Assert.Equal(1, backsOnWeb);
        Assert.Equal(0, app.BackOnHome);
        var graph = report.Graph!;
        Assert.Contains(graph.Edges, edge => edge.Method == AndroidNavigationMethod.Back &&
            edge.From.Kind == AndroidScreenKind.OutsideApp && edge.To.Name == "Screen 2" && !edge.Unexpected);
        Assert.DoesNotContain(graph.Edges, edge => edge.Method == AndroidNavigationMethod.Launcher);
        Assert.All(graph.Screens.Where(screen => screen.Kind != AndroidScreenKind.OutsideApp),
            screen => Assert.Equal(AndroidScreenProgress.Investigated, screen.Progress));
        Assert.Contains(rig.Markers, marker => marker.Contains("sent Back on the other app's screen, which Android " +
            "listed in the app's own task above an activity of the app", StringComparison.Ordinal) &&
            marker.Contains("Android accepted the Back key.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnotherAppOpenedInsideTheAppsTaskOnALaterPageTakesOneBackPerPage()
    {
        var (rig, app, service, modes) = InsideTaskRig("page2");
        app.AddInside("page1", 40, "account");
        app.AddInside("page2", 41, "page1");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Empty(modes.Reopened);
        Assert.Equal(0, app.Asked);
        Assert.Contains(report.Graph!.Edges, edge => edge.Method == AndroidNavigationMethod.Back &&
            edge.From.Kind == AndroidScreenKind.OutsideApp && edge.To.Name == "Screen 2");
        Assert.Contains(rig.Markers, marker => marker.Contains("Android accepted 2 Back keys; each one before the " +
            "last changed what the other app showed.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnotherAppOpenedInsideTheAppsTaskThatIgnoresBackIsLeftToTheTesterWhoIsToldWhereItIs()
    {
        var (rig, app, service, modes) = InsideTaskRig("web");
        app.AddInside("web", 40, "web");
        var backsOnWeb = 0;
        var back = modes.OnBack!;
        modes.OnBack = () =>
        {
            backsOnWeb += app.Current == "web" ? 1 : 0;
            back();
        };
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal(1, backsOnWeb);
        Assert.Empty(modes.Reopened);
        Assert.Equal(1, app.Asked);
        var message = Assert.Single(app.Messages);
        Assert.Contains("Another app's screen is in front, opened inside the app: Android lists an activity of the app " +
            "below it in the same task (observation from Android's task list). Closing that screen, with Back or its own " +
            "close button, should show the app again (inference).", message, StringComparison.Ordinal);
        Assert.DoesNotContain("may have closed", message, StringComparison.Ordinal);
        Assert.Contains(rig.Markers, marker => marker.Contains("Back on the other app's screen, opened inside the app's " +
            "task, changed nothing it showed, so no further Back was sent.", StringComparison.Ordinal));
        Assert.Equal(AndroidScreenProgress.PartlyInvestigated, report.Graph!.Screens[1].Progress);
    }

    [Fact]
    public async Task BackOnAnotherAppsPagesStopsAtTheFirstPageThatKeepsBackToItself()
    {
        var (rig, app, service, modes) = InsideTaskRig("page2");
        app.AddInside("page1", 40, "page1");
        app.AddInside("page2", 41, "page1");
        var backsOutside = 0;
        var back = modes.OnBack!;
        modes.OnBack = () =>
        {
            backsOutside += app.Current.StartsWith("page", StringComparison.Ordinal) ? 1 : 0;
            back();
        };
        await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal(2, backsOutside);
        Assert.Empty(modes.Reopened);
        Assert.Equal(1, app.Asked);
        Assert.Contains(rig.Markers, marker => marker.Contains("changed nothing it showed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BackStopsWhenAndroidNoLongerListsTheAppBelowTheOtherAppsScreen()
    {
        var (rig, app, service, modes) = InsideTaskRig("web");
        app.AddInside("web", 40, "browser");
        app.AddOutside("browser", 41);
        var backsOnBrowser = 0;
        var back = modes.OnBack!;
        modes.OnBack = () =>
        {
            backsOnBrowser += app.Current == "browser" ? 1 : 0;
            back();
        };
        await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Equal(0, backsOnBrowser);
        Assert.Empty(modes.Reopened);
        Assert.Contains(rig.Markers, marker => marker.Contains("After Back, Android no longer listed an activity of the app " +
            "below the screen in front in the same task, so no further Back was sent.", StringComparison.Ordinal));
        Assert.Contains("Android does not list the app below it", Assert.Single(app.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnotherAppInItsOwnTaskIsStillLeftByTheLauncherEntryAndTheTesterIsToldTheAppIsNotBelowIt()
    {
        var (rig, app, service, modes) = InsideTaskRig("browser");
        app.AddOutside("browser", 40);
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Single(modes.Reopened);
        Assert.Equal(1, app.Asked);
        var message = Assert.Single(app.Messages);
        Assert.Contains("Another app is in front, and Android does not list the app below it in the same task " +
            "(observation from Android's task list); the app may be in the background, or it may have closed.", message,
            StringComparison.Ordinal);
        var other = Assert.Single(report.Graph!.Describe(), line => line.StartsWith("Other app ", StringComparison.Ordinal));
        Assert.DoesNotContain("stayed on it", other, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhenAndroidsTaskListCannotBeReadTheLauncherEntryIsUsedAndTheTesterIsNotToldMoreThanIsKnown()
    {
        var (rig, app, service, modes) = InsideTaskRig("web");
        app.AddInside("web", 40, "account");
        modes.FrontTask = null;
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Single(modes.Reopened);
        Assert.Equal(1, app.Asked);
        var message = Assert.Single(app.Messages);
        Assert.Contains("Another app is in front of the app; the app may be in the background, or it may have closed.",
            message, StringComparison.Ordinal);
        Assert.DoesNotContain("task list", message, StringComparison.Ordinal);
        Assert.NotNull(report.Graph);
    }

    [Fact]
    public async Task ARouteTapThatOpensAnotherAppInsideTheAppsTaskIsLeftWithBack()
    {
        var (rig, app, service, modes) = ExplorationRig();
        app.Add("home", 11, Viewport, null, null, ("open", "Fixture open detail", "detail"), ("stay", "Fixture stay", null));
        app.Add("detail", 30, Viewport, null, "home", ("up", "Fixture up", "home"), ("nothing", "Fixture nothing", null));
        app.AddInside("web", 40, "home");
        // Once the first visit to detail has gone up to home, the tap that opened detail opens the other app instead.
        app.Showing = (from, to) =>
        {
            if (from == "detail" && to == "home")
            {
                app.Retarget("home", 0, "web");
            }
        };
        app.Show("home");
        var report = await app.ExploreAsync(service, TestContext.Current.CancellationToken);

        Assert.Empty(modes.Reopened);
        Assert.Equal(0, app.Asked);
        Assert.Equal(0, app.BackOnHome);
        Assert.Contains(report.Graph!.Edges, edge => edge.Method == AndroidNavigationMethod.Back &&
            edge.From.Kind == AndroidScreenKind.OutsideApp && edge.To.Name == "Screen 1");
        Assert.DoesNotContain(rig.Markers, marker => marker.Contains("was not returned to from the other app",
            StringComparison.Ordinal));
    }

    [Fact]
    public void ARouteTapFindsTheOneMatchingNodeAndRefusesToGuess()
    {
        var rig = new Rig();
        var one = Node(1, new(20, 100, 200, 150)) with { Text = "Fixture item", ViewId = "fixture:id/item", ClassName = "android.widget.Button" };
        var two = Node(2, new(20, 200, 200, 250)) with { Text = "Fixture other", ViewId = "fixture:id/item", ClassName = "android.widget.Button" };
        rig.Publish(2, nodes: [Node(0, Viewport), one, two]);
        var snapshot = rig.Service(() => throw new InvalidOperationException()).Capture()!;
        var control = new AndroidNavigationControl("Fixture item", new(0, 0, 10, 10))
        {
            ClassName = one.ClassName, ViewId = one.ViewId, Text = one.Text
        };
        Assert.Equal(one.Bounds, AndroidInteractionExploration.Locate(snapshot, control));
        Assert.Null(AndroidInteractionExploration.Locate(snapshot, control with { Text = null }));
        Assert.Equal(new AndroidNodeBounds(0, 0, 10, 10), AndroidInteractionExploration.Locate(snapshot,
            new AndroidNavigationControl("Fixture picture", new(0, 0, 10, 10))));
    }

    private static (Rig Rig, FakeApp App, AndroidInteractionExploration Service, ModeRig Modes) ExplorationRig()
    {
        var rig = new Rig();
        var app = new FakeApp(rig);
        var modes = new ModeRig { OnBack = app.Back, OnReopen = () => app.Show(app.ReopensOn ?? app.Current), FrontTask = app.FrontTask };
        var service = rig.Service(() => throw new InvalidOperationException());
        service.ConfigureInvestigation((_, point, kind, _) =>
        {
            if (kind == AndroidInvestigationInput.Tap)
            {
                app.Tap(point);
            }
            else if (kind == AndroidInvestigationInput.Explore)
            {
                app.Explored.Add(app.Current);
            }
            return Task.FromResult(new CompanionNavigationReply(1, kind == AndroidInvestigationInput.Tab ? "ready" : "dispatched",
                Started + 200_000_000));
        }, () => modes, _ => Task.CompletedTask,
            (_, _, _) => Task.FromResult(new CompanionNavigationReply(1, "dispatched", Started + 50_000_000)),
            _ => Task.CompletedTask);
        return (rig, app, service, modes);
    }

    /// <summary>A small app of screens and dialogs whose buttons and Back move between them.</summary>
    private sealed class FakeApp(Rig rig)
    {
        private readonly Dictionary<string, (int Window, AndroidNodeBounds Bounds, string? Over, string? Back,
            (AndroidTreeNode Node, string? Opens)[] Buttons)> _screens = [];
        private long _index = 1;
        public string Current { get; private set; } = "";
        public List<string> Explored { get; } = [];
        public int Asked { get; private set; }
        public int BackOnHome { get; private set; }
        public List<string> Messages { get; } = [];
        /// <summary>Where the launcher entry opens the app; the screen in front when unset.</summary>
        public string? ReopensOn { get; set; }
        /// <summary>Where the tester leaves the phone on Continue; home when unset.</summary>
        public string? TesterLeaves { get; set; }
        private readonly HashSet<string> _outside = [];

        private readonly HashSet<string> _inside = [];

        /// <summary>Adds another app's window, such as the launcher that Back on an app's first screen reveals.</summary>
        public void AddOutside(string name, int window)
        {
            Add(name, window, Viewport, null, null);
            _outside.Add(name);
        }

        /// <summary>
        /// Adds another app's window that the app opens inside its own task, as a browser's in-app tab: Android lists an
        /// activity of the app below it, and Back shows <paramref name="back"/>, another of its pages or the app again.
        /// </summary>
        public void AddInside(string name, int window, string back)
        {
            Add(name, window, Viewport, null, back);
            _outside.Add(name);
            _inside.Add(name);
        }

        /// <summary>The task in front: the other app above the app when opened inside it, else that app or the app alone.</summary>
        public AndroidFrontTask FrontTask() =>
            _inside.Contains(Current) ? new(7, [Launcher, PackageName]) :
            _outside.Contains(Current) ? new(8, [Launcher]) : new(7, [PackageName]);

        public void Add(string name, int window, AndroidNodeBounds bounds, string? over, string? back,
            params (string Id, string Label, string? Opens)[] buttons) =>
            _screens[name] = (window, bounds, over, back, buttons.Select((button, at) => (Node(at + 1,
                new(bounds.Left + 10, bounds.Top + 20 + at * 60, bounds.Right - 10, bounds.Top + 70 + at * 60)) with
            {
                WindowId = window, Text = button.Label, Clickable = true, ViewId = "fixture:id/" + button.Id,
                ClassName = "android.widget.Button"
            }, button.Opens)).ToArray());

        /// <summary>When it gives an error for the screen in front, model discovery of that screen throws it, as a recorder fault.</summary>
        public Func<string, Exception?>? Fails { get; set; }

        /// <summary>Called before each screen is shown, with the screen in front and the one about to be shown.</summary>
        public Action<string, string>? Showing { get; set; }

        /// <summary>Points a button of a screen at another screen, as an app whose content changed between visits.</summary>
        public void Retarget(string screen, int button, string opens) =>
            _screens[screen].Buttons[button] = (_screens[screen].Buttons[button].Node, opens);

        private readonly Dictionary<string, AndroidTreeNode> _surfaces = [];

        /// <summary>
        /// Adds a drawing surface over the whole screen, as a map, drawn under its buttons, which are then held by the
        /// screen's root in drawing order.
        /// </summary>
        public void AddSurface(string screen, string words) =>
            _surfaces[screen] = Node(40, _screens[screen].Bounds) with
            {
                WindowId = _screens[screen].Window, Parent = 0, ClassName = "org.example.FixtureTextureView", ContentDescription = words
            };

        /// <summary>Draws the screen's surface over its buttons from now on, as a map that comes to the front.</summary>
        public void Raise(string screen) => _surfaces[screen] = _surfaces[screen] with { DrawingOrder = 100 };

        /// <summary>Gives a button of a screen another label, as an app whose wording changed between visits.</summary>
        public void Relabel(string screen, int button, string label) =>
            _screens[screen].Buttons[button] = (_screens[screen].Buttons[button].Node with { Text = label },
                _screens[screen].Buttons[button].Opens);

        public void Show(string name)
        {
            Showing?.Invoke(Current, name);
            Current = name;
            var screen = _screens[name];
            var windows = new List<AndroidAccessibilityWindow>();
            if (screen.Over is { } below)
            {
                windows.Add(Window(_screens[below], active: false, layer: 0, outside: _outside.Contains(below)));
            }
            windows.Add(Window(screen, active: true, layer: 1, outside: _outside.Contains(name)));
            rig.PublishWindows(++_index, windows);
        }

        public void Tap(AndroidInteractionPoint point)
        {
            var hit = _screens[Current].Buttons.FirstOrDefault(button => point.X >= button.Node.Bounds.Left &&
                point.X < button.Node.Bounds.Right && point.Y >= button.Node.Bounds.Top && point.Y < button.Node.Bounds.Bottom);
            if (hit.Opens is { } to)
            {
                Show(to);
            }
            if (hit.Node is { } node)
            {
                Tapped?.Invoke(Shown(node)!);
            }
        }

        /// <summary>Called after each tap that lands on a button, with the button's label.</summary>
        public Action<string>? Tapped { get; set; }

        /// <summary>The screen in front at each Back sent, in order.</summary>
        public List<string> BackOn { get; } = [];

        public void Back()
        {
            BackOn.Add(Current);
            if (Current == "home")
            {
                BackOnHome++;
                return;
            }
            Show(_screens[Current].Back!);
        }

        public Task<AndroidAppExplorationReport> ExploreAsync(AndroidInteractionExploration service, CancellationToken token,
            AndroidSavedExploration? continuing = null, string? saveIn = null) =>
            NoInputWithoutActivity(service.ExploreAppAsync(service.Capture(), (snapshot, _) => Fails?.Invoke(Current) is { } error ? throw error :
                    Task.FromResult(Discover(snapshot)),
                (snapshot, proposals, _) => Task.FromResult<AndroidProposalTreeReport?>(Rematch(snapshot, proposals, Shown)),
                (message, _) =>
                {
                    Asked++;
                    Messages.Add(message);
                    Show(TesterLeaves ?? "home");
                    return Task.FromResult(true);
                }, rig.Marker, null, token, continuing, saveIn,
                (message, items, _) =>
                {
                    Permissions.Add((message, items));
                    return Task.FromResult(Permit?.Invoke(items));
                }));

        /// <summary>
        /// The tester's answer to each request for permission to tap controls with risky words: one choice for each item
        /// listed, or null for Stop exploration. Every item is refused when unset.
        /// </summary>
        public Func<IReadOnlyList<string>, IReadOnlyList<bool>?>? Permit { get; set; } = items => items.Select(_ => false).ToArray();

        /// <summary>Each request for permission to tap controls with risky words, with the items it listed.</summary>
        public List<(string Message, IReadOnlyList<string> Items)> Permissions { get; } = [];

        /// <summary>Labels of buttons the model's discovery leaves out, as a control it did not propose.</summary>
        public HashSet<string> Unproposed { get; } = [];

        /// <summary>
        /// Takes the words off a button of a screen, as a row whose words are drawn but not given to Android: the tree
        /// names it only by its view id, while the model reads <paramref name="label"/> in the picture and proposes it so.
        /// </summary>
        public void Unword(string screen, string label)
        {
            var buttons = _screens[screen].Buttons;
            var at = Array.FindIndex(buttons, button => button.Node.Text == label);
            _drawnWords[buttons[at].Node.ViewId!] = label;
            buttons[at] = (buttons[at].Node with { Text = null }, buttons[at].Opens);
        }

        private readonly Dictionary<string, string> _drawnWords = [];

        /// <summary>The words a button shows: its text, or the words drawn on it when the tree has none.</summary>
        private string? Shown(AndroidTreeNode node) => node.Text ?? (node.ViewId is { } id ? _drawnWords.GetValueOrDefault(id) : null);

        /// <summary>Marks a button of a screen as not visible to the user, as a control behind a card.</summary>
        public void Hide(string screen, string label)
        {
            var buttons = _screens[screen].Buttons;
            var at = Array.FindIndex(buttons, button => button.Node.Text == label);
            buttons[at] = (buttons[at].Node with { VisibleToUser = false }, buttons[at].Opens);
        }

        private AndroidScreenDiscovery Discover(AndroidInteractionSnapshot snapshot)
        {
            var buttons = snapshot.App.Items!.Nodes.Where(node => node.Clickable && !Unproposed.Contains(Shown(node) ?? "")).ToArray();
            return new(buttons.Select(node => Proposal(Shown(node), node.Bounds)).ToArray(),
                new("Fixture tree", buttons.Select(Match).ToArray()), null);
        }

        private AndroidAccessibilityWindow Window((int Window, AndroidNodeBounds Bounds, string? Over, string? Back,
            (AndroidTreeNode Node, string? Opens)[] Buttons) screen, bool active, int layer, bool outside) =>
            App with
            {
                Id = screen.Window, Bounds = screen.Bounds, Layer = layer, Active = active, Focused = active,
                TransitionTimeMilliseconds = 1,
                Items = [Node(0, screen.Bounds) with { WindowId = screen.Window, PackageName = outside ? Launcher : PackageName },
                    .. _surfaces.TryGetValue(Name(screen), out var surface) ?
                        [surface, .. screen.Buttons.Select((button, at) => button.Node with { Parent = 0, DrawingOrder = at + 1 })] :
                        screen.Buttons.Select(button => button.Node)]
            };

        private string Name((int Window, AndroidNodeBounds Bounds, string? Over, string? Back,
            (AndroidTreeNode Node, string? Opens)[] Buttons) screen) =>
            _screens.First(entry => entry.Value.Window == screen.Window && entry.Value.Buttons == screen.Buttons).Key;

        private const string Launcher = "org.example.launcher";
    }

    private static AndroidVisionProposal Proposal(string? label, AndroidNodeBounds box) =>
        new(label!, new(box.Left * 10 / 3, box.Top * 2, (box.Right * 10 + 2) / 3, box.Bottom * 2));

    // The tree's label, as the inventory gives it: the node's text, or its view id when it has none.
    private static AndroidProposalTreeMatch Match(AndroidTreeNode node) =>
        new(AndroidProposalTreeMatchKind.Matched,
            [new(new(node.Text ?? node.ViewId!, "Activate", [node.Bounds], node.Enabled, node.Index), node.Bounds)]);

    private static AndroidProposalTreeMatch NoMatch { get; } = new(AndroidProposalTreeMatchKind.NoMatch, []);

    /// <summary>
    /// Earlier proposals matched again to the screen now shown, one match for each proposal in order, as the model's
    /// matching gives: the clickable node with the proposal's text, or no match.
    /// </summary>
    private static AndroidProposalTreeReport Rematch(AndroidInteractionSnapshot snapshot, IReadOnlyList<AndroidVisionProposal> proposals,
        Func<AndroidTreeNode, string?>? shown = null)
    {
        var buttons = snapshot.App.Items!.Nodes.Where(node => node.Clickable).ToArray();
        return new("Fixture tree", proposals.Select(proposal => buttons.FirstOrDefault(node =>
            (shown?.Invoke(node) ?? node.Text) == proposal.Label) is { } node ?
            Match(node) : NoMatch).ToArray());
    }

    private static byte[] Paint(AndroidNodeBounds? box = null, byte r = 255, byte g = 255, byte b = 255)
    {
        var rgb = new byte[300 * 500 * 3];
        if (box is not null)
        {
            Colour(rgb, box, r, g, b);
        }
        return rgb;
    }

    private static void Colour(byte[] rgb, AndroidNodeBounds box, byte r, byte g, byte b)
    {
        for (int row = box.Top; row < box.Bottom; row++)
        {
            for (int col = box.Left; col < box.Right; col++)
            {
                var pos = (row * 300 + col) * 3;
                rgb[pos] = r;
                rgb[pos + 1] = g;
                rgb[pos + 2] = b;
            }
        }
    }

    private sealed class Rig
    {
        internal readonly AndroidLivePreview Preview = new();
        internal readonly AndroidTalkBackSignals Signals = new();
        internal readonly List<string> Markers = [];
        internal AndroidTalkBackInput Input;
        internal AndroidDisplayState Display = new("start", 0, 300, 500) { ShownWidth = 300, ShownHeight = 500 };
        internal int Dispatched;
        internal bool Ready = true;
        private long _eventIndex;
        private readonly AndroidLiveTree _tree = new();

        internal Rig()
        {
            Preview.BeginSession(1);
            Preview.Publish(1, 1, 300, 500, Paint(), Started - 50_000_000);
            Publish(1);
        }

        /// <param name="settle">The wait after an input, as the phone's settle time; by default no phone time passes.</param>
        internal AndroidInteractionExploration Service(Func<CompanionNavigationReply> dispatch, Func<CancellationToken, Task>? settle = null) =>
            new(Preview, _tree, Signals, () => Ready, () => Input, _ => Display, (scope, point, _) =>
            {
                Assert.Equal(App.Id, scope.Window.Id);
                Assert.Equal(PackageName, scope.PackageName);
                Assert.Equal((125, 161, 300, 500, 0), (point.X, point.Y, point.Width, point.Height, point.Rotation));
                Dispatched++;
                return Task.FromResult(dispatch());
            }, settle ?? (_ => Task.CompletedTask));

        internal void Publish(long index, bool overlay = false, IReadOnlyList<AndroidTreeNode>? nodes = null,
            long at = Started - 30_000_000, bool accessibilityFocused = false, AndroidNodeBounds? bounds = null,
            int layer = 0, long? transition = null, int missingChildren = 0)
        {
            var app = App with { Items = nodes ?? [Node(0, Viewport)], Focused = true, MissingChildren = missingChildren,
                AccessibilityFocused = accessibilityFocused, Bounds = bounds ?? App.Bounds, Layer = layer,
                TransitionTimeMilliseconds = transition };
            _tree.Publish(new AndroidAccessibilityTree
            {
                Index = index, EveryWindow = true, StartedPhoneNanoseconds = at,
                FinishedPhoneNanoseconds = at + 10_000_000, Windows = overlay
                    ? [app, App with { Id = 12, Layer = 1, Active = false, Bounds = Canvas }]
                    : [app]
            });
        }

        /// <summary>Publishes another window in front of the app under test, as after a tap that opens another screen or app.</summary>
        internal void PublishInFront(long index, int windowId, string package, long at = Started + 100_000_000)
        {
            var front = App with { Id = windowId, Layer = 1, Focused = true,
                Items = [Node(0, Viewport) with { WindowId = windowId, PackageName = package }] };
            _tree.Publish(new AndroidAccessibilityTree
            {
                Index = index, EveryWindow = true, StartedPhoneNanoseconds = at, FinishedPhoneNanoseconds = at + 10_000_000,
                Windows = [front, App with { Active = false, Items = [Node(0, Viewport)] }]
            });
        }

        /// <summary>Publishes the given app windows; the last is the active one in front.</summary>
        internal void PublishWindows(long index, IReadOnlyList<AndroidAccessibilityWindow> windows, long at = Started - 30_000_000) =>
            _tree.Publish(new AndroidAccessibilityTree
            {
                Index = index, EveryWindow = true, StartedPhoneNanoseconds = at,
                FinishedPhoneNanoseconds = at + 10_000_000, Windows = windows
            });

        internal void Event(string name, AndroidAccessibilityNode? source, long started = Started,
            int windowChanges = 0, int? windowId = null, string package = PackageName, int maxScrollX = 0,
            int itemCount = 0, int toIndex = 0, string? className = null, IReadOnlyList<string>? text = null,
            int contentChanges = 0, int scrollY = 0, int maxScrollY = 0, int fromIndex = 0, int scrollDeltaY = 0) => Signals.Observe(new()
        {
            ContentChangeTypes = contentChanges, MaxScrollX = maxScrollX, ItemCount = itemCount, ToIndex = toIndex, ScrollDeltaY = scrollDeltaY,
            ScrollY = scrollY, MaxScrollY = maxScrollY, FromIndex = fromIndex, ClassName = className, Text = text ?? [],
            Index = ++_eventIndex, EventType = 1, EventTypeName = name, EventTimeMilliseconds = started / 1_000_000 + 60,
            ReceivedPhoneNanoseconds = started + 61_000_000, HandledPhoneNanoseconds = started + 63_000_000,
            WindowId = windowId ?? App.Id, DisplayId = 0, PackageName = package, Source = source, WindowChanges = windowChanges
        });

        /// <summary>The phone app's event feed loses this many events: the next event's index skips them.</summary>
        internal void Skip(int events) => _eventIndex += events;

        internal bool Marker(string marker)
        {
            Markers.Add(marker);
            return true;
        }
    }

    private sealed class ModeRig : IAndroidInvestigationModes
    {
        public Action? OnTab { get; init; }
        public List<string> Changes { get; } = [];

        /// <summary>Called as TalkBack is turned on or off, before the change is reported.</summary>
        public Action<bool>? Switched { get; set; }

        public Task<string?> SetTalkBackAsync(bool on, CancellationToken cancellation)
        {
            Switched?.Invoke(on);
            Changes.Add(on ? "on" : "off");
            return Task.FromResult<string?>(null);
        }

        public Task<string?> TabAsync(CancellationToken cancellation)
        {
            OnTab?.Invoke();
            return Task.FromResult<string?>(null);
        }

        public Action? OnShiftTab { get; set; }
        public int ShiftTabs { get; private set; }

        /// <summary>When set, the reason Shift+Tab is not sent on this phone.</summary>
        public string? ShiftTabUnsupported { get; set; }

        public Task<string?> ShiftTabUnsupportedAsync(CancellationToken cancellation) => Task.FromResult(ShiftTabUnsupported);

        public Task<string?> ShiftTabAsync(CancellationToken cancellation)
        {
            ShiftTabs++;
            OnShiftTab?.Invoke();
            return Task.FromResult<string?>(null);
        }

        public Task<string?> RestoreAsync()
        {
            Changes.Add("restored");
            return Task.FromResult<string?>(null);
        }

        public Action? OnReopen { get; init; }
        public List<string> Reopened { get; } = [];

        /// <summary>When set, reopening fails with this problem and nothing is opened.</summary>
        public string? ReopenProblem { get; set; }

        public Task<AndroidReopenResult> ReopenAsync(string package, CancellationToken cancellation)
        {
            Reopened.Add(package);
            if (ReopenProblem is { } problem)
            {
                return Task.FromResult(new AndroidReopenResult(problem, ""));
            }
            OnReopen?.Invoke();
            return Task.FromResult(new AndroidReopenResult(null, "Android brought the app's existing task to the front."));
        }

        /// <summary>What a restart of the app shows; when unset, the restart fails as on a phone that cannot restart it.</summary>
        public Action? OnRestart { get; set; }
        public List<string> Restarted { get; } = [];

        public Task<AndroidReopenResult> RestartAsync(string package, CancellationToken cancellation)
        {
            Restarted.Add(package);
            if (OnRestart is not { } restart)
            {
                return Task.FromResult(new AndroidReopenResult("The fixture phone cannot restart the app.", ""));
            }
            restart();
            return Task.FromResult(new AndroidReopenResult(null, "Android closed the app fully and started its launcher activity."));
        }

        public Action? OnBack { get; set; }
        public int Backs { get; private set; }

        /// <summary>The task in front, as Android's task list would give it; unreadable when unset.</summary>
        public Func<AndroidFrontTask?>? FrontTask { get; set; }
        public int FrontTaskReads { get; private set; }

        public Task<AndroidFrontTask?> FrontTaskAsync(CancellationToken cancellation)
        {
            FrontTaskReads++;
            return Task.FromResult(FrontTask?.Invoke());
        }

        public Task<string?> BackAsync(CancellationToken cancellation)
        {
            Backs++;
            OnBack?.Invoke();
            return Task.FromResult<string?>(null);
        }
    }

    private sealed class SettingsAdb : IAdb
    {
        public const string TalkBack = AndroidDeviceChecks.TalkBackPackage + "/.TalkBackService";
        private const string SuiteSibling = AndroidDeviceChecks.TalkBackPackage + "/.AnotherService";
        public string Services { get; set; } = CompanionProtocol.ServiceComponent + ":" + SuiteSibling;
        public List<string> Commands { get; } = [];
        public string Launcher { get; set; } = PackageName + "/.FixtureActivity";
        public string Sdk { get; set; } = "37";
        public string Path => "fixture-adb";

        public Task<AdbResult> RunAsync(IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellation)
        {
            var command = arguments[3];
            Commands.Add(command);
            var result = command switch
            {
                "am get-current-user" => new AdbResult(0, "10\n", ""),
                "settings --user 10 get secure enabled_accessibility_services" => new(0, Services + "\n", ""),
                _ when command.StartsWith("cmd package query-services --user 10", StringComparison.Ordinal) =>
                    new(0, SuiteSibling + "\n" + TalkBack + "\n", ""),
                _ when command.Contains("settings --user 10 put secure", StringComparison.Ordinal) => Write(command),
                _ when command == """[ "$(am get-current-user)" = '10' ] && input -d 0 keyevent KEYCODE_TAB""" => new(0, "", ""),
                _ when command == """[ "$(am get-current-user)" = '10' ] && input -d 0 keycombination KEYCODE_SHIFT_LEFT KEYCODE_TAB""" =>
                    new(0, "", ""),
                "getprop ro.build.version.sdk" => new(0, Sdk + "\n", ""),
                _ when command.StartsWith("""[ "$(am get-current-user)" = '10' ] && cmd package resolve-activity --brief --user 10 """ +
                    "-a android.intent.action.MAIN -c android.intent.category.LAUNCHER ", StringComparison.Ordinal) =>
                    new(0, "priority=0 preferredOrder=0 match=0x108000 specificIndex=-1 isDefault=false\n" + Launcher + "\n", ""),
                _ when command == $"""[ "$(am get-current-user)" = '10' ] && am force-stop --user 10 {PackageName}""" =>
                    new(0, "", ""),
                _ when command.StartsWith("""[ "$(am get-current-user)" = '10' ] && am start --user 10 -W """, StringComparison.Ordinal) =>
                    new(0, "Starting: Intent { act=android.intent.action.MAIN }\nStatus: ok\n",
                        "Warning: Activity not started, its current task has been brought to the front\n"),
                _ => throw new InvalidOperationException()
            };
            return Task.FromResult(result);
        }

        private AdbResult Write(string command)
        {
            var fields = command.Split('\'');
            if (fields[1] != Services)
            {
                return new(1, "", "");
            }
            Services = fields[3];
            return new(0, "", "");
        }

        public Task<int> StartServerAsync(TimeSpan timeout, CancellationToken cancellation) => throw new InvalidOperationException();
    }
}
