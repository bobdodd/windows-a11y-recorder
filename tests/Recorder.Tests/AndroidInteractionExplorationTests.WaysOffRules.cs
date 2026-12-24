using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Decision 1 (L39): which part of a place is its close control, and the restart of the app.
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>The model's part is a close control only by its words: close, cancel or an X, as whole words.</summary>
    [Theory]
    [InlineData("Close button", "button", 0, true, true)]
    [InlineData("Close (X) button", "button", 0, true, true)]
    [InlineData("Cancel", "button", 0, true, true)]
    [InlineData("X button", "image button", 0, true, true)]
    [InlineData("Dismiss icon", "close button", 0, true, true)]
    [InlineData("Closed captions toggle", "switch", 0, true, false)]
    [InlineData("Layers card", "panel", 0, true, false)]
    [InlineData("Close button", "button", 1, true, false)]
    [InlineData("Close button", "button", 0, false, false)]
    public void AModelPartIsACloseControlOnlyWhenItsNameOrRoleSaysCloseOrCancel(string name, string role, int picture, bool inTree,
        bool close) =>
        Assert.Equal(close, AndroidCloseControl.Names(new AndroidScreenUnderstanding.Part(name, role, picture, new(0, 0, 100, 100), inTree)));

    /// <summary>
    /// A node is the place's close control when it is shown inside the place and is named Close or Cancel, by its own words
    /// or by those of a node below it, or is an image button with no words in the place's top right corner.
    /// </summary>
    [Fact]
    public void ANodeIsAPlacesCloseControlWhenNamedCloseOrCancelOrAnUnnamedImageButtonInItsTopRightCorner()
    {
        var place = new AndroidNodeBounds(0, 100, 1000, 1100);
        AndroidTreeNode Button(int index, AndroidNodeBounds bounds) => Node(index, bounds) with
            { Clickable = true, ClassName = "android.widget.ImageButton", Parent = 0 };
        var named = Button(1, new(20, 120, 120, 220)) with { ContentDescription = "Close" };
        var holder = Button(2, new(880, 120, 980, 220)) with { ClassName = "android.widget.FrameLayout" };
        var held = Node(3, new(890, 130, 970, 210)) with { Parent = 2, Text = "Cancel" };
        var topRight = Button(4, new(880, 120, 980, 220));
        var topLeft = Button(5, new(20, 120, 120, 220));
        var settings = Button(6, new(880, 120, 980, 220)) with { ContentDescription = "Settings" };
        var hidden = named with { Index = 7, VisibleToUser = false };
        var outside = named with { Index = 8, Bounds = new(20, 1200, 120, 1300) };
        var low = Button(9, new(880, 900, 980, 1000));
        IReadOnlyList<AndroidTreeNode> nodes = [Node(0, place), named, holder, held, topRight, topLeft, settings, hidden, outside, low];

        Assert.Equal("it is named Close", AndroidCloseControl.Why(named, nodes, place));
        Assert.Equal("it is named Cancel", AndroidCloseControl.Why(holder, nodes, place));
        Assert.Equal("it is an image button with no words in the top right corner of the place",
            AndroidCloseControl.Why(topRight, nodes, place));
        Assert.Null(AndroidCloseControl.Why(topLeft, nodes, place));
        Assert.Null(AndroidCloseControl.Why(settings, nodes, place));
        Assert.Null(AndroidCloseControl.Why(hidden, nodes, place));
        Assert.Null(AndroidCloseControl.Why(outside, nodes, place));
        Assert.Null(AndroidCloseControl.Why(low, nodes, place));
    }

    [Fact]
    public async Task ARestartForceStopsTheAppThenOpensItFromItsLauncherEntry()
    {
        var adb = new SettingsAdb();
        var modes = new AndroidInvestigationModes(adb, "fixture");
        var token = TestContext.Current.CancellationToken;
        // A package name that could not be one sends nothing to the phone.
        Assert.Contains("was not verified", (await modes.RestartAsync("org.example.synthetic' ; reboot ; '", token)).Problem);
        Assert.Empty(adb.Commands);
        var restarted = await modes.RestartAsync(PackageName, token);
        Assert.Null(restarted.Problem);
        var stop = adb.Commands.FindIndex(command => command.EndsWith($"am force-stop --user 10 {PackageName}", StringComparison.Ordinal));
        var start = adb.Commands.FindIndex(command => command.Contains("am start --user 10 -W", StringComparison.Ordinal));
        Assert.True(stop >= 0 && start > stop);
        Assert.DoesNotContain(adb.Commands, command => command.Contains("pm clear", StringComparison.Ordinal) ||
            command.Contains("KEYCODE_BACK", StringComparison.Ordinal));
        Assert.StartsWith("Android closed the app fully", restarted.Detail, StringComparison.Ordinal);
    }
}
