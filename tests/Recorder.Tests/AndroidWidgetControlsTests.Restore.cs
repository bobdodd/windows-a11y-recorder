using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Stage 3a, rule 3 and change 7 of docs/architecture/android-screen-understanding-plan.md: which value controls a tap
// changed, and how a two-state control is put back.
public sealed partial class AndroidWidgetControlsTests
{
    [Fact]
    public void ATwoStateControlThatChangedIsPutBackByTappingItAgain()
    {
        var before = SettingsPage();
        var after = SettingsPage().Select(node => node.Index == 3 ? node with { Checked = "checked" } : node).ToArray();

        var change = Assert.Single(AndroidValueControls.Changes(before, after));
        Assert.True(change.TwoState);
        var plan = AndroidValueControls.Plan([change]);
        Assert.NotNull(plan);
        Assert.Null(plan.Box);
        Assert.Contains("same point again", plan.How);
    }

    [Fact]
    public void ARadioPairIsPutBackByTappingTheOptionChosenBefore()
    {
        AndroidTreeNode Option(int index, int top, string state) => Node(index, 0, new(0, top, 1080, top + 100)) with
        {
            ClassName = "android.widget.RadioButton", Checkable = true, Clickable = true, Checked = state, Text = $"Fixture option {index}"
        };
        AndroidTreeNode[] before = [Node(0, null, new(0, 0, 1080, 2400)), Option(1, 100, "checked"), Option(2, 200, "unchecked")];
        AndroidTreeNode[] after = [Node(0, null, new(0, 0, 1080, 2400)), Option(1, 100, "unchecked"), Option(2, 200, "checked")];

        var plan = AndroidValueControls.Plan(AndroidValueControls.Changes(before, after));

        Assert.NotNull(plan);
        Assert.Equal(new AndroidNodeBounds(0, 100, 1080, 200), plan.Box);
        Assert.Contains("the option chosen before", plan.How);
    }

    [Fact]
    public void AValueInsideAnAreaThatChangesByItselfIsNotTakenAsChangedByTheTap()
    {
        var before = SettingsPage();
        var after = SettingsPage().Select(node => node.Index == 3 ? node with { Checked = "checked" } : node).ToArray();

        Assert.Empty(AndroidValueControls.Changes(before, after, [new(700, 1250, 1080, 1450)]));
    }

    [Fact]
    public void AChangedValueThatIsNotTwoStateHasNoPlanToPutItBack()
    {
        var before = SettingsPage();
        var after = SettingsPage().Select(node => node.Index == 4 ? node with { Text = "Second" } : node).ToArray();

        var change = Assert.Single(AndroidValueControls.Changes(before, after));
        Assert.False(change.TwoState);
        Assert.Null(AndroidValueControls.Plan([change]));
    }
}
