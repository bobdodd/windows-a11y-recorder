namespace Recorder.Collectors.Android;

/// <summary>
/// The rules of docs/architecture/android-exploration-rules.md that place inputs, by their id in the register and their
/// words, as a step records them (see <see cref="AndroidInputDecision"/>). One place holds the words, so a step's rule can
/// be read against the register, and a rule's words change in one place when the register's do. Inputs of a test pass are
/// placed by the pass's own rule; the others by the rule of the work they belong to.
/// </summary>
internal static class AndroidExplorerRules
{
    /// <summary>
    /// The start of a rule that places inputs but has no id in the register yet: written so, not given an id the register
    /// does not hold, so the gap shows in the records.
    /// </summary>
    public const string Unregistered = "not in the register: ";

    // Test passes.
    public const string SwipePass = "E1: swipe right until no new stop, then left; then swipe right back to the starting focus";
    public const string SwipeFocusRecovery = "E2: lost focus is recovered by Explore by Touch";
    public const string SwipeStartFocus = "E4: starting focus is placed by Explore by Touch";
    public const string SwipeSweep = "E3: the pass sweeps from the other end and handles wrap-round";
    public const string SwipeRightFromLeftFirst = "E7: one swipe right is sent from the first left stop";
    public const string SwipeUndone = "E6: a swipe the app undid is noted as such";
    public const string SwipeToShown = "E5: slides not reached are swiped to again";
    public const string SwipeAfterList = "E10: content after a list the swipes ended in is reached by swiping on from it";
    public const string TabPass = "F6: the Tab pass presses Tab to move input focus through the screen's stops";
    public const string TabAfterGone = "F2: keys go on when a stop is gone";
    public const string TabShiftAfterEndless = "F4: Shift+Tab is used after an endless list";
    public const string TabToShown = "F7: slides the Tab pass did not reach are reached by Tab again";
    public const string ExploreByTouchPass = "G5: each target is touched with Explore by Touch for TalkBack to read it";
    public const string ExploreByTouchMoved = "G4: points are moved with content that moved";
    public const string DirectTouchPass = "H12: direct touch taps each target, groups that look like controls among them (H2)";
    public const string DirectTouchCloseLast = "H11: direct touch taps a place's close control last";
    public const string TesterProbe = "H13: the tester's own probe of a candidate by direct touch";

    // Setting the phone's modes.
    public const string ModesForPass = "Q1: TalkBack is on for the TalkBack passes and off for Tab and direct touch";
    public const string ModesRestored = "Q2: the phone's accessibility modes are put back as they were when testing is over";
    public const string ModesForRoute = "K1: route taps are sent with TalkBack off";

    // Leaving and returning.
    public const string ReturnByBack = "J1: the return to the place under test is by Back";
    public const string ReturnByLauncher = "J19: outside an exploration, a tap that left the screen under test is returned from by the app's launcher entry, not Back";
    public const string ReopenAfterBackLeft = "J2: when Back closes the app, it is reopened once from the launcher";
    public const string OtherAppByLauncher = "J20: another app's screen not listed inside the app's task, or whose task cannot be read, is left by the app's launcher entry";
    public const string OtherAppByBack = "J3: another app's screen inside the app's task is left by one Back per page";
    public const string TabTappedBack = "J4: a tab change is undone by tapping the previous tab, never by Back";
    public const string NewPlaceLeftByBack = "J8: a new place after a test tap is left by one Back and placed again";
    public const string BackAgain = "J11: when Back changed only a state, Back is sent again while the state keeps changing";
    public const string PickerBack = "J12: a picker is cancelled by Back, repeated only after a Back that closed another window";
    public const string SetupWindowBack = "J13: a window that mapping opened is closed by Back";
    public const string SetupWindowOutside = "J13: a window that mapping opened is closed by a tap outside it";
    public const string PanelOutside = "H5: one tap outside a panel is tried";
    public const string KeyboardBack = "J14: a keyboard that testing raised is closed by Back";
    public const string TesterHome = "J15: the tester is asked to bring the phone home";
    public const string WaysOff = "J17: the ways off the place not yet known to fail there are tried in order";
    public const string WayOffClose = "J17: a way off: the place's own close control";
    public const string WayOffBack = "J17: a way off: Back";
    public const string WayOffLauncher = "J17: a way off: the app's launcher entry";
    public const string WayOffRestart = "J17: a way off: closing the app fully and opening it again";

    // Routes.
    public const string RouteStep = "K1: a route step taps its single matching saved control";
    public const string RouteBack = "J6: a route step by Back to a screen further down";
    public const string RouteStateRestored = "K3: state is restored before a control counts as not found";
    public const string RouteOffWayBack = "K6: a route step that lands somewhere else is left by Back";
    public const string SlideShown = "O4: a slide is shown by tapping the slide show's control that steps it";
    public const string SlideShowPaused = "O5: the slide show is stopped by its pause control while its slides are investigated";

    // Mapping and content position.
    public const string Mapping = "L1: a screen's scroll containers are mapped before testing, by measured drags (L2)";
    public const string MappingToStart = "M5: the list is stepped back to its start";
    public const string MappingToSegment = "M5: the list is brought to the mapped segment tested next";
    public const string MappingValueBack = "L6: value controls are not scrolled; a step that changed one is undone by the opposite action";
    public const string PutBack = "M2: a put-back stops as close as drags land when it cannot be exact";
    public const string ContentForPlace = "J16: content is moved back once per placement before the tester is asked";
    public const string TabStateContent = "M14: content a tab state moved is moved back when placed on the screen or its states";
    public const string ValueBack = "H4: value controls are put back after a tap";
    public const string SlideShowRestarted = "O6: the slide show is started again by its control";
    public const string SlideControlCheck = "O7: whether a control of the slide show steps its slides is checked by tapping it";
}
