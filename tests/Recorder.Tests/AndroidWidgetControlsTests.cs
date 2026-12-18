using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3a, slice 1 of docs/architecture/android-screen-understanding-plan.md: controls that hold a value are not
// containers of content, setup drags are timed and placed for the phone's touch rules, and a control value a setup
// input changed is seen by comparing the trees.
public sealed partial class AndroidWidgetControlsTests
{
    private const string PackageName = "org.example.synthetic";

    [Fact]
    public void ASettingsPageWithASelectorThatScrollsHasNoContainerAndSaysWhatWasLeftOut()
    {
        var nodes = SettingsPage();

        Assert.Empty(AndroidScrollContainers.Find(nodes));
        var left = Assert.Single(AndroidScrollContainers.LeftOut(nodes));
        Assert.Equal(2, left.Node.Index);
        Assert.Contains("android.widget.Spinner", left.Reason);
        // The switches do not scroll, so they are neither containers nor listed as left out.
        Assert.DoesNotContain(AndroidScrollContainers.LeftOut(nodes), entry => entry.Node.Checkable);
    }

    [Fact]
    public void AListOnTheSamePageIsStillTheMainContainer()
    {
        var nodes = SettingsPage().Append(Node(5, 0, new(0, 1200, 1080, 2200)) with
        {
            ClassName = "androidx.recyclerview.widget.RecyclerView", Scrollable = true,
            Actions = [new(AndroidScrollContainers.ScrollForwardId, null)]
        }).ToArray();

        var main = Assert.Single(AndroidScrollContainers.Find(nodes));
        Assert.Equal(5, main.Node);
        Assert.True(main.Main);
    }

    [Theory]
    [InlineData("seek bar", "a range")]
    [InlineData("number picker", "android.widget.NumberPicker")]
    [InlineData("set progress", "set progress")]
    [InlineData("checkable", "checkable")]
    [InlineData("subclass", "android.widget.AbsSeekBar")]
    public void ControlsThatHoldAValueAreLeftOut(string kind, string reason)
    {
        var control = Node(1, 0, new(0, 300, 1080, 600)) with
        {
            ClassName = kind switch
            {
                "number picker" => "android.widget.NumberPicker",
                "subclass" => "android.widget.AbsSeekBar",
                _ => "android.view.View",
            },
            Scrollable = kind != "set progress",
            RangeInfo = kind == "seek bar" ? new(0, 0, 100, 40) : null,
            Checkable = kind == "checkable",
            Actions = kind == "set progress" ? [new(AndroidScrollContainers.SetProgressId, null), new(AndroidScrollContainers.ScrollForwardId, null)] :
                [new(AndroidScrollContainers.ScrollForwardId, null), new(AndroidScrollContainers.ScrollBackwardId, null)]
        };
        AndroidTreeNode[] nodes = [Node(0, null, new(0, 0, 1080, 2400)), control];

        Assert.Empty(AndroidScrollContainers.Find(nodes));
        Assert.Contains(reason, Assert.Single(AndroidScrollContainers.LeftOut(nodes)).Reason);
        // The same view without what makes it hold a value is a container.
        var plain = control with { ClassName = "android.widget.ScrollView", RangeInfo = null, Checkable = false,
            Actions = [new(AndroidScrollContainers.ScrollForwardId, null)], Scrollable = true };
        Assert.Single(AndroidScrollContainers.Find([nodes[0], plain]));
    }

    [Fact]
    public void AControlLearntToHoldAValueIsLeftOutWithTheReasonGiven()
    {
        AndroidTreeNode[] nodes = [Node(0, null, new(0, 0, 1080, 2400)), Node(1, 0, new(0, 300, 1080, 600)) with
        {
            ClassName = "com.example.Dial", Scrollable = true, Actions = [new(AndroidScrollContainers.ScrollForwardId, null)]
        }];

        Assert.Single(AndroidScrollContainers.Find(nodes));
        Assert.Empty(AndroidScrollContainers.Find(nodes, leaveOut: node => node.Index == 1));
        Assert.Contains("changed its value", Assert.Single(AndroidScrollContainers.LeftOut(nodes, leaveOut: node => node.Index == 1)).Reason);
    }

    [Fact]
    public void TouchTimingIsReadFromThePhoneWithTheOverrideDensityInUse()
    {
        var timing = AndroidTouchTiming.Parse("@press\n500\n@density\nPhysical density: 480\nOverride density: 420\n");

        Assert.Equal((500, 420), (timing.LongPress, timing.Dpi));
        Assert.Equal((21, 42, 132, 126), (timing.Slop, timing.Shortest, timing.Side, timing.End));
        Assert.Contains("setting", timing.LongPressFrom);
        Assert.Equal(480, AndroidTouchTiming.Parse("@press\n500\n@density\nPhysical density: 480\n").Dpi);
        var unset = AndroidTouchTiming.Parse("@press\nnull\n@density\n");
        Assert.Equal((AndroidTouchTiming.DefaultLongPress, AndroidTouchTiming.AssumedDpi), (unset.LongPress, unset.Dpi));
        Assert.Contains("not set", unset.LongPressFrom);
        Assert.Contains("not read", unset.DpiFrom);
    }

    [Fact]
    public void ADragIsShortenedInTimeSoTheFingerPassesTheSlopWellBeforeTheTouchAndHoldDelay()
    {
        var timing = AndroidTouchTiming.Parse("@press\n500\n@density\nPhysical density: 480\n");

        // Run 170011's drag: 30 pixels over 800 ms is slower than a touch and hold; the slop is 24 pixels.
        var safe = timing.Safe(TimeSpan.FromMilliseconds(800), 30);
        Assert.Equal(156, safe.TotalMilliseconds);
        Assert.True(24 * safe.TotalMilliseconds / 30 <= 500 / 4.0);
        // A drag already fast enough keeps its time, either way.
        Assert.Equal(TimeSpan.FromMilliseconds(300), timing.Safe(TimeSpan.FromMilliseconds(300), -1000));
    }

    [Theory]
    [InlineData(100, 300, 120, 320)]
    [InlineData(300, 100, 320, 120)]
    [InlineData(1000, 1200, 980, 1180)]
    [InlineData(0, 1300, 120, 1180)]
    [InlineData(500, 700, 500, 700)]
    public void ADragIsMovedWholeInsideTheClearSpanAndShortenedOnlyWhereItHasNoRoom(int from, int to, int movedFrom, int movedTo)
    {
        Assert.Equal((movedFrom, movedTo), AndroidInteractionExploration.Inside(from, to, (120, 1180)));
    }

    [Fact]
    public void ControlValuesThatDifferBetweenTwoTreesAreNamed()
    {
        var before = SettingsPage();
        var same = SettingsPage();
        Assert.Empty(AndroidAppExplorationValues(before, same));
        var switched = SettingsPage().Select(node => node.Index == 3 ? node with { Checked = "checked" } : node).ToArray();
        Assert.Contains("unchecked to checked", Assert.Single(AndroidAppExplorationValues(before, switched)));
        // The selector's choice is in a child's text, as a spinner shows it.
        var chosen = SettingsPage().Select(node => node.Index == 4 ? node with { Text = "Second" } : node).ToArray();
        Assert.Contains("\"First\"", Assert.Single(AndroidAppExplorationValues(before, chosen)));
        var gone = SettingsPage().Where(node => node.Index != 3).ToArray();
        Assert.Contains("no longer there", Assert.Single(AndroidAppExplorationValues(before, gone)));
    }

    private static IReadOnlyList<string> AndroidAppExplorationValues(AndroidTreeNode[] before, AndroidTreeNode[] after) =>
        AndroidInteractionExploration.ControlChanges(before, after);

    /// <summary>
    /// A settings page as run 170011 saw: a selector that says it scrolls but offers no scroll action, with its choice in a
    /// child, and a switch; nothing else scrolls.
    /// </summary>
    private static AndroidTreeNode[] SettingsPage() =>
    [
        Node(0, null, new(0, 0, 1080, 2400)),
        Node(1, 0, new(0, 900, 760, 1118)) with { Text = "Option" },
        Node(2, 0, new(761, 1059, 1080, 1118)) with { ClassName = "android.widget.Spinner", Scrollable = true, Clickable = true },
        Node(3, 0, new(800, 1300, 1080, 1400)) with { ClassName = "android.widget.Switch", Checkable = true, Clickable = true },
        Node(4, 2, new(761, 1059, 1019, 1118)) with { ClassName = "android.widget.TextView", Text = "First" },
    ];

    private static AndroidTreeNode Node(int index, int? parent, AndroidNodeBounds bounds) => new()
    {
        Index = index, Parent = parent, WindowId = 11, Bounds = bounds, PackageName = PackageName,
        VisibleToUser = true, Checked = "unchecked", Enabled = true
    };
}
