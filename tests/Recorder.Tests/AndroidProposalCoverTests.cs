using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Rule A, part A2, of docs/architecture/android-exploration-pre-retest-plan.md: a target the model's reading of the layers
// shows covered at its tap point is never chosen, and the tap outside a panel is placed on the backdrop the model read.
// The readings here are synthetic: a 300 by 500 phone whose picture is read in thousandths.
public sealed class AndroidProposalCoverTests
{
    private static AndroidPlacementModelAnswer.Layer Layer(string kind, string name, params int[] box) => new(kind, name, box, "modal");

    private static AndroidPlaceReading Reading(IReadOnlyList<AndroidPlacementModelAnswer.Layer> layers,
        params AndroidPlacementModelAnswer.DrawingArea[] areas) => new(layers, areas, 0, 500, 300);

    // A drawer over the left two thirds and a backdrop under it over the whole screen, as a menu drawer is drawn.
    private static readonly AndroidPlaceReading Drawer =
        Reading([Layer("drawer", "Menu", 0, 0, 666, 1000), Layer("backdrop", "Dimmed backdrop", 0, 0, 1000, 1000)]);

    [Fact]
    public void AControlDimmedUnderABackdropIsCoveredAndTheReasonNamesTheBackdrop()
    {
        var reason = AndroidProposalInputPlan.CoveredBy(Drawer, new AndroidNodeBounds(220, 140, 290, 170));
        Assert.NotNull(reason);
        Assert.Contains("backdrop \"Dimmed backdrop\"", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TheBackdropItselfAndAControlOnTheDrawerAreNotCovered()
    {
        // The backdrop's visible part is 100 by 500 beside the drawer; a target over a quarter of it is the backdrop.
        Assert.Null(AndroidProposalInputPlan.CoveredBy(Drawer, new AndroidNodeBounds(205, 100, 295, 400)));
        Assert.Null(AndroidProposalInputPlan.CoveredBy(Drawer, new AndroidNodeBounds(10, 60, 190, 90)));
    }

    [Fact]
    public void AControlWhosePointIsUnderASheetItDoesNotLieOnIsCoveredByTheSheet()
    {
        var sheet = Reading([Layer("sheet", "Nearby stops", 0, 660, 1000, 900)]);
        // Half of it is on the sheet's box, and its centre is too: a tap there reaches the sheet.
        var reason = AndroidProposalInputPlan.CoveredBy(sheet, new AndroidNodeBounds(10, 320, 100, 350));
        Assert.NotNull(reason);
        Assert.Contains("sheet \"Nearby stops\"", reason, StringComparison.Ordinal);
        // Wholly on the sheet, or on no layer at all, it is not covered.
        Assert.Null(AndroidProposalInputPlan.CoveredBy(sheet, new AndroidNodeBounds(10, 340, 100, 370)));
        Assert.Null(AndroidProposalInputPlan.CoveredBy(sheet, new AndroidNodeBounds(10, 200, 100, 240)));
    }

    [Fact]
    public void TheTapOutsideTheDrawerIsOnTheBackdropAwayFromThePanelEvenOverAMapItDims()
    {
        var window = new AndroidNodeBounds(0, 0, 300, 500);
        var panel = new AndroidNodeBounds(0, 0, 200, 500);
        // A map on the content under every layer is covered by the backdrop.
        var map = Reading(Drawer.Layers, new AndroidPlacementModelAnswer.DrawingArea("Map", [0, 0, 1000, 1000], 0, "map"));
        var point = AndroidInWindow.BackdropPoint(map, [], window, panel);
        Assert.NotNull(point);
        Assert.True(point.Left >= panel.Right + 40, point.ToString());
    }

    [Fact]
    public void NoTapOutsideTheDrawerIsPlacedWhereADrawingAreaIsOnTheBackdropOrWithNoBackdropRead()
    {
        var window = new AndroidNodeBounds(0, 0, 300, 500);
        var panel = new AndroidNodeBounds(0, 0, 200, 500);
        // Drawn on the backdrop's own layer, the second from the top, the area would take the tap.
        var drawnOn = Reading(Drawer.Layers, new AndroidPlacementModelAnswer.DrawingArea("Picture", [600, 0, 1000, 1000], 2, "none"));
        Assert.Null(AndroidInWindow.BackdropPoint(drawnOn, [], window, panel));
        Assert.Null(AndroidInWindow.BackdropPoint(Reading([Layer("drawer", "Menu", 0, 0, 666, 1000)]), [], window, panel));
    }
}
