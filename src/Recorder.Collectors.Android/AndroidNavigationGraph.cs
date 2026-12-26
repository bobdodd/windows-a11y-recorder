using Recorder.Contracts;

namespace Recorder.Collectors.Android;

/// <summary>How an action in the navigation graph was taken.</summary>
public enum AndroidNavigationMethod
{
    /// <summary>A direct tap on the control.</summary>
    Touch,

    /// <summary>TalkBack activation (double tap) with the control focused.</summary>
    TalkBack,

    /// <summary>A keyboard activation (Enter) with the control focused.</summary>
    Keyboard,

    /// <summary>Android Back, sent only on a screen other than home.</summary>
    Back,

    /// <summary>Opening the app again from its launcher entry, after another app came to the front.</summary>
    Launcher,

    /// <summary>The tester put the app back on a screen, after the recorder asked for help.</summary>
    Tester,

    /// <summary>A window of the app appeared over a screen while the recorder was waiting, with no input to cause it.</summary>
    WithoutInput
}

/// <summary>How much of a screen the exploration has investigated.</summary>
public enum AndroidScreenProgress { NotInvestigated, Investigated, PartlyInvestigated, NotExplored }

/// <summary>A screen, dialog or other app found while exploring, numbered in the order it was found.</summary>
public sealed class AndroidScreenNode
{
    internal AndroidScreenNode(int number, AndroidScreenSignature signature, string label)
    {
        Number = number;
        Signature = signature;
        Label = label;
        Progress = signature.Kind == AndroidScreenKind.OutsideApp ? AndroidScreenProgress.NotExplored : AndroidScreenProgress.NotInvestigated;
    }

    /// <summary>
    /// 1 for the window the exploration started on, then in the order found. Markers name screens by this number only. A
    /// panel found again over another screen (<see cref="SameAs"/>) takes the number of the overlay it is.
    /// </summary>
    public int Number { get; internal set; }
    public AndroidScreenSignature Signature { get; }
    public string Label { get; }
    public AndroidScreenKind Kind => Signature.Kind;
    public AndroidScreenProgress Progress { get; internal set; }

    /// <summary>The action that first reached this screen; null for home.</summary>
    public AndroidNavigationEdge? FoundBy { get; internal set; }

    /// <summary>
    /// Proposal indices whose direct tap was planned but not sent, because an earlier tap went back to a screen
    /// on the way here and Back cannot return. A later visit taps only these.
    /// </summary>
    public IReadOnlySet<int> Pending { get; internal set; } = new HashSet<int>();

    /// <summary>
    /// The investigation methods that had not begun when a check that the screen was still under test stopped its
    /// testing. A later visit, once the screen is found again, runs only these.
    /// </summary>
    public AndroidInvestigationPasses PendingPasses { get; internal set; }

    /// <summary>
    /// For each later visit that ran the methods left when testing stopped, in order: the methods it began, and whether
    /// its testing also stopped early. For the screen's note.
    /// </summary>
    internal List<(AndroidInvestigationPasses Begun, bool Stopped)> LaterMethods { get; } = [];

    /// <summary>
    /// True while mapped segments further down the screen are still to be tested, as when a tap on one left for a
    /// screen Back cannot return from. Makes the screen a route target again (stage 3, step 6).
    /// </summary>
    public bool SegmentsPending { get; internal set; }

    /// <summary>True when the screen is partly investigated only because segments further down are still to be tested.</summary>
    internal bool PartlyForSegments { get; set; }

    /// <summary>
    /// True once testing of this screen lost work no later visit will do: a method stopped before its end, taps neither
    /// sent nor left for later, or methods left that were then not run. The screen stays partly investigated, however
    /// its later visits end, until it is tested again from the start.
    /// </summary>
    public bool CutShort { get; internal set; }

    /// <summary>How many times this screen was investigated, including later visits.</summary>
    public int Visits { get; internal set; }

    /// <summary>Why the screen was not explored or not fully investigated, for the report.</summary>
    public string? Note { get; internal set; }

    /// <summary>When the window appeared without input, its timing; null for a window reached by an action.</summary>
    public AndroidWindowAppearance? Appeared { get; internal set; }

    /// <summary>The screen it appeared over, for a window that appeared without input.</summary>
    public AndroidScreenNode? AppearedOver { get; internal set; }

    /// <summary>
    /// The areas of the screen's slide shows and other moving content, from its quiet watch. Arrivals are matched to
    /// the screen with the nodes inside these areas left out, so it is the same screen whichever slide is shown.
    /// </summary>
    public IReadOnlyList<AndroidNodeBounds> MovingAreas { get; private set; } = [];

    /// <summary>Whether an arrival was matched to this screen only with its moving areas left out.</summary>
    public bool MatchedWithoutMoving { get; internal set; }

    /// <summary>The Android window the screen was last read from, when Android gave one.</summary>
    internal int? LastWindow { get; set; }

    internal string? SteadyShape { get; private set; }

    internal void Moving(IReadOnlyList<AndroidNodeBounds> areas)
    {
        MovingAreas = areas;
        SteadyShape = areas.Count == 0 ? null : Signature.ShapeWithout(areas);
        ListShape = ListTarget is { } target ? Signature.ShapeAround(MovingAreas, target) : null;
    }

    /// <summary>
    /// The main container its map scrolled, and the items with words mapping saw whole in it; null when the screen was not
    /// mapped or its container did not scroll.
    /// </summary>
    internal AndroidScrollTarget? ListTarget { get; private set; }
    internal IReadOnlySet<string> ListItems { get; private set; } = new HashSet<string>();

    /// <summary>
    /// The shape with the nodes inside the mapped list, and inside the moving areas, left out, and the list and the views
    /// that hold it kept (see <see cref="AndroidScreenSignature.ShapeAround"/>); null when the list is not in the screen's
    /// own tree.
    /// </summary>
    internal string? ListShape { get; private set; }

    /// <summary>Whether an arrival was matched to this screen only with the nodes inside its mapped list left out.</summary>
    public bool MatchedScrolled { get; internal set; }

    /// <summary>
    /// Whether an arrival was matched to this screen only with the nodes Android reported as not visible to the user left
    /// out, those with no visible node below them.
    /// </summary>
    public bool MatchedUnseen { get; internal set; }

    internal void Listed(AndroidScrollTarget target, IReadOnlySet<string> items)
    {
        ListTarget = target;
        ListItems = items;
        ListShape = Signature.ShapeAround(MovingAreas, target);
    }

    /// <summary>How many times the screen was investigated again from the start after a window interrupted it.</summary>
    public int Restarts { get; internal set; }

    /// <summary>
    /// The container whose mapping step was taken as a change of layout, as a panel that slides, as first seen, and the
    /// way it moves; null when mapping saw none.
    /// </summary>
    internal AndroidScrollTarget? LayoutTarget { get; private set; }
    internal AndroidScrollAxis LayoutAxis { get; private set; }

    internal void LayoutMoves(AndroidScrollTarget target, AndroidScrollAxis axis) => (LayoutTarget, LayoutAxis) = (target, axis);

    /// <summary>What mapping saw drawn over the screen's mapped container, by <see cref="AndroidScrollContainers.BranchesOver"/>.</summary>
    internal IReadOnlySet<string> MappedOver { get; private set; } = new HashSet<string>();

    internal void SawOver(IReadOnlySet<string> over) => MappedOver = MappedOver.Union(over).ToHashSet();

    /// <summary>
    /// Forgets what a map taught about the screen, for a map whose setup input left the screen: what it read after that
    /// was of another place, so arrivals are not matched by it.
    /// </summary>
    internal void Unmapped()
    {
        ListTarget = null;
        ListItems = new HashSet<string>();
        ListShape = null;
        LayoutTarget = null;
        LayoutAxis = default;
        MappedOver = new HashSet<string>();
    }

    /// <summary>
    /// Where mapping left the phone, in words, when the setup input of mapping the screen on its first visit left it on
    /// another place, or on one the host did not know, as a card over a screen that a scroll closes. Nothing was tested
    /// on that visit; a later visit investigates the screen from the start as it is reached, without mapping, so the same
    /// input cannot leave it again. Null while the screen is mapped as usual.
    /// </summary>
    public string? MappingLeft { get; internal set; }

    /// <summary>
    /// Whether nothing is drawn over the container in the arrival that the screen as first seen, or mapping, did not show
    /// there. A match with the container's area left out leaves out what is drawn over it too, so without this a drawer
    /// or sheet that opened over the container in the same window, with the screen's own content still in the tree
    /// behind it, would be taken for the screen with its content moved.
    /// </summary>
    internal bool NothingNewOver(AndroidScreenSignature arrival, AndroidScrollTarget target)
    {
        var known = AndroidScrollContainers.BranchesOver(Signature.Nodes, target);
        return AndroidScrollContainers.BranchesOver(arrival.Nodes, target).All(branch => known.Contains(branch) || MappedOver.Contains(branch));
    }

    /// <summary>True while the screen waits to be investigated again from the start.</summary>
    public bool Restarting { get; internal set; }

    /// <summary>
    /// The targets on this screen whose direct tap was skipped because their label holds a risky word, by proposal index:
    /// the label, the word in its listed form, the tester's answer (null until the tester is asked, at the end of the
    /// exploration), whether an allowed tap was sent, and why an allowed tap was refused when it was not (Decision 2 of the
    /// rule register).
    /// </summary>
    public Dictionary<int, (string Label, string Word, bool? Allowed, bool Tapped, string? NotSent)> Risky { get; internal set; } = [];

    /// <summary>
    /// For a screen first found in the same Android window as the screen it was reached from, whether it looks like a
    /// panel over that screen or another tab beside it. Inference, stated in the report; not part of the signature.
    /// </summary>
    public AndroidScreenRelation Relation { get; internal set; }

    /// <summary>For an overlay or a tab, the screen it was found from: the screen under the panel, or the tab beside it.</summary>
    public AndroidScreenNode? Parent { get; internal set; }

    /// <summary>For an overlay, the panel's area on the screen, in phone pixels.</summary>
    public AndroidNodeBounds? Panel { get; internal set; }

    /// <summary>For an overlay, whether it is a window of its own, not a panel inside the window of the screen it is over.</summary>
    public bool OwnWindow { get; internal set; }

    /// <summary>
    /// For an overlay that is a picker, as a date or time picker, the picker in words. It is cancelled each time it opens and
    /// not explored (stage 3a, change 9 of docs/architecture/android-screen-understanding-plan.md).
    /// </summary>
    public string? Picker { get; internal set; }

    /// <summary>For an overlay, the node the panel was recognised by; mapping scrolls only containers in its part of the tree.</summary>
    internal AndroidScrollTarget? PanelNode { get; set; }

    /// <summary>For a tab, the tab that was selected on its parent, which is tapped to go back.</summary>
    public AndroidNavigationControl? ReturnControl { get; internal set; }

    /// <summary>The reasons the relation was inferred, each marked as observation, measurement or declaration.</summary>
    public IReadOnlyList<string> RelationSignals { get; internal set; } = [];

    /// <summary>For an overlay over a darkened background, the median darkening outside the panel, as a percentage.</summary>
    public int? Darkened { get; internal set; }

    /// <summary>For an overlay, how many nodes of the screen behind it Android still reported as important for accessibility.</summary>
    public int BehindInTree { get; internal set; }

    /// <summary>For an overlay, the input methods that reached the screen behind the panel while it was open.</summary>
    public IReadOnlyList<string> ReachedBehind { get; internal set; } = [];

    /// <summary>For an overlay, what a tap outside the panel did, for the report; null when it was not tried.</summary>
    public string? OutsideTap { get; internal set; }

    /// <summary>
    /// An investigated overlay whose tap outside the panel is still to be tried, as when a tap inside it closed the
    /// panel during its investigation. The walk comes back to it for that one tap.
    /// </summary>
    public bool OutsidePending => Relation == AndroidScreenRelation.Overlay && Panel is not null && OutsideTap is null &&
        Progress == AndroidScreenProgress.Investigated;

    /// <summary>
    /// For an overlay, the shape of the panel's own part of the tree: the node it was recognised by and every node under
    /// it. Null when the panel was not recognised by a node, or nothing is under that node.
    /// </summary>
    internal string? PanelShape { get; set; }

    /// <summary>
    /// For an overlay found over one screen whose panel has the same shape as an overlay found before over another, that
    /// overlay: the same panel, as an app-wide menu opened from each tab is. Its controls were tested there, so it is not
    /// investigated again. Inference from the trees, stated in the report.
    /// </summary>
    public AndroidScreenNode? SameAs { get; internal set; }

    /// <summary>
    /// For a state of a screen, that screen: the same place with another tab selected (step 3 part 4d of
    /// docs/architecture/android-screen-understanding-plan.md). Its panel is investigated as a state visit of the screen, and
    /// the report shows it under the screen; it takes the screen's number and is not counted, matched or named as a place.
    /// </summary>
    public AndroidScreenNode? StateOf { get; internal set; }

    /// <summary>For a state of a screen, the tabs selected in it, in words.</summary>
    public string? StateTab { get; internal set; }

    /// <summary>For a slide, the slide show's area on its parent screen, in phone pixels.</summary>
    public AndroidNodeBounds? SlideArea { get; internal set; }

    /// <summary>For a slide, its number in its show, in the order first seen, from 1.</summary>
    public int SlideNumber { get; internal set; }

    /// <summary>For a slide, which of its parent's slide shows it belongs to, from 1.</summary>
    public int ShowNumber { get; internal set; }

    /// <summary>For a slide, the crop of the show's area taken while it was shown.</summary>
    public AndroidLivePreviewFrame? SlidePicture { get; internal set; }

    /// <summary>For a screen with slide shows, what investigating each show's slides found, for the report.</summary>
    public IReadOnlyList<string> SlideShowNotes { get; internal set; } = [];

    /// <summary>
    /// The place's name in markers, progress and the report: its number, then the model's name for it once given, then for
    /// an overlay with a name, the place it is over. Before the model names it, or with no name, the number alone, as
    /// markers have always given it.
    /// </summary>
    public string Name => Kind switch
    {
        _ when Relation == AndroidScreenRelation.Slide && Parent is { } parent => $"{parent.Name}, slide show {ShowNumber}, slide {SlideNumber}",
        _ when StateOf is { } screen => $"{screen.Name}, tab \"{StateTab}\"",
        _ when Picker is not null && Parent is { } opener => Given is null ? $"{Numbered} over {opener.Name}" : $"{Numbered}, {Given}, over {opener.Name}",
        AndroidScreenKind.Dialog or AndroidScreenKind.OutsideApp => Given is null ? Numbered : $"{Numbered}, {Given}",
        _ when Relation == AndroidScreenRelation.Overlay && SameAs is { } same && Parent is { } under =>
            same.Given is null ? $"{same.Name} over {under.Name}" : $"{same.Numbered}, {same.Given}, over {under.Name}",
        _ when Relation == AndroidScreenRelation.Overlay && Given is not null && Parent is { } under => $"{Numbered}, {Given}, over {under.Name}",
        _ => Given is null ? Numbered : $"{Numbered}, {Given}"
    };

    /// <summary>The place's kind and number alone, such as "Screen 12" or "Overlay 4": the identifier other records refer to.</summary>
    public string Numbered => Kind switch
    {
        _ when StateOf is { } screen => $"{screen.Numbered}, tab \"{StateTab}\"",
        _ when Picker is not null => $"Overlay {Number}",
        AndroidScreenKind.Dialog => $"Dialog {Number}",
        AndroidScreenKind.OutsideApp => $"Other app {Number}",
        _ when Relation == AndroidScreenRelation.Overlay => $"Overlay {Number}",
        _ => $"Screen {Number}"
    };

    /// <summary>
    /// What the model judged the place to be, asked once on its first visit (stage 3b, change 2 of
    /// docs/architecture/android-screen-understanding-plan.md); null when it was not asked or gave no usable answer.
    /// Inference.
    /// </summary>
    public AndroidScreenUnderstanding? Understanding { get; internal set; }

    /// <summary>The name the model gave the place, kept once given; null for none. Inference.</summary>
    public string? Given { get; internal set; }

    /// <summary>Why the place has no understanding, or no name, when the model was asked and gave none; null otherwise.</summary>
    public string? UnderstandingProblem { get; internal set; }

    /// <summary>Whether the model has been asked about the place, so it is never asked again.</summary>
    public bool UnderstandingAsked { get; internal set; }

    /// <summary>The model that gave the understanding, for the report.</summary>
    public string? UnderstandingModel { get; internal set; }

    /// <summary>The pictures the model was shown, in the question's order, for the report's crops.</summary>
    public IReadOnlyList<AndroidLivePreviewFrame> UnderstandingPictures { get; internal set; } = [];

    /// <summary>
    /// The place the model gave the same name, when asking again did not give this place a name of its own; the number
    /// tells them apart. Null otherwise.
    /// </summary>
    public AndroidScreenNode? NamedLike { get; internal set; }

    /// <summary>Whether the name came from the question asked again because the first name given was another place's.</summary>
    public bool RenamedOnce { get; internal set; }
}

/// <summary>
/// An action that was taken on one screen, and the screen it left the phone on. An action that stayed on the
/// same screen is an edge from and to the same node. Each method that took the action is a separate edge, so
/// the graph shows which input methods reach which screens.
/// </summary>
public sealed record AndroidNavigationEdge(AndroidScreenNode From, string Action, AndroidNavigationMethod Method,
    AndroidScreenNode To)
{
    /// <summary>The control the action was taken on, so a route can take it again; null for Back and the recorder's returns.</summary>
    public AndroidNavigationControl? Control { get; init; }

    /// <summary>For Back, the screen it was expected to return to; null for other methods.</summary>
    public AndroidScreenNode? Expected { get; init; }

    /// <summary>
    /// For a Back that left the phone on the place it was sent on, true when the app window Back was sent in was still the
    /// app's active window after it, as the trees showed; false otherwise, and for an edge saved before this was kept.
    /// </summary>
    public bool WindowKept { get; init; }

    public bool Unexpected => Expected is not null && !ReferenceEquals(Expected, To);
    public bool StaysOnScreen => ReferenceEquals(From, To);
    public int Times { get; internal set; } = 1;
}

/// <summary>
/// The control an action was taken on: the label shown for it, where it was on the screen, and the Android node
/// matched to it, if any. A route finds the one node on the current screen with the same class, view id, text and
/// description, and uses the box only when the control had no Android node. When more than one node has those, as rows
/// of a list whose words are on their children, it is the one whose children's words are the control's.
/// </summary>
public sealed record AndroidNavigationControl(string Label, AndroidNodeBounds Box)
{
    public string? ClassName { get; init; }
    public string? ViewId { get; init; }
    public string? Text { get; init; }
    public string? Description { get; init; }

    /// <summary>
    /// For a node with no text or description of its own: the words of the nodes below it, in tree order, as TalkBack
    /// reads a row whose words are on its children. Null when the node has words of its own or none are below it.
    /// </summary>
    public string? Words { get; init; }

    public bool HasNode => ClassName is not null || ViewId is not null || Text is not null || Description is not null;

    /// <summary>The words below a node with none of its own, as <see cref="Words"/> keeps them; null otherwise.</summary>
    internal static string? WordsBelow(AndroidTreeNode node, IReadOnlyList<AndroidTreeNode> nodes)
    {
        if (!string.IsNullOrWhiteSpace(node.Text) || !string.IsNullOrWhiteSpace(node.ContentDescription))
        {
            return null;
        }
        var below = nodes.Where(entry => entry.Parent is not null).ToLookup(entry => entry.Parent!.Value);
        var words = new List<string>();
        var seen = new HashSet<int> { node.Index };
        void Walk(int index)
        {
            foreach (var child in below[index].OrderBy(entry => entry.Index))
            {
                if (!seen.Add(child.Index))
                {
                    continue;
                }
                var said = !string.IsNullOrWhiteSpace(child.Text) ? child.Text : child.ContentDescription;
                if (!string.IsNullOrWhiteSpace(said))
                {
                    words.Add(said.Trim());
                }
                Walk(child.Index);
            }
        }
        Walk(node.Index);
        return words.Count == 0 ? null : string.Join(" ", words);
    }

    /// <summary>
    /// The control's node among the visible nodes of a tree: the one with its class, view id, text and description, or,
    /// when more than one has them, the one of those whose <see cref="WordsBelow"/> are the control's. Two that cannot be
    /// told apart are not guessed between.
    /// </summary>
    internal AndroidTreeNode? NodeIn(IReadOnlyList<AndroidTreeNode> nodes)
    {
        var same = nodes.Where(node => node.VisibleToUser && node.ClassName == ClassName && node.ViewId == ViewId &&
            node.Text == Text && node.ContentDescription == Description).ToArray();
        if (same is [var only])
        {
            return only;
        }
        return same.Length > 1 && Words is { } words && same.Where(node => WordsBelow(node, nodes) == words).Take(2).ToArray()
            is [var worded] ? worded : null;
    }
}

/// <summary>One step of a route: Back to the screen below, or an action that first reached the next screen.</summary>
public sealed record AndroidNavigationStep(AndroidNavigationMethod Method, string Action, AndroidScreenNode Expected)
{
    public AndroidNavigationControl? Control { get; init; }

    /// <summary>
    /// For a step onto or off a slide: the slide. When <see cref="Expected"/> is the slide, the slide is shown in its
    /// show's area; when it is the slide's parent, the step only leaves the slide, with no input.
    /// </summary>
    public AndroidScreenNode? Slide { get; init; }
}

/// <summary>The steps from where the phone is to the next screen to investigate, each checked on arrival.</summary>
public sealed record AndroidNavigationRoute(AndroidScreenNode Target, IReadOnlyList<AndroidNavigationStep> Steps);

/// <summary>Whether a screen was reached from home with one input method.</summary>
public enum AndroidMethodReach { Reached, NotReached, NotTested }

/// <summary>
/// The app's screens and the actions between them, as an investigation found them. The starting screen is home.
/// Exploration is breadth first: a screen is finished before any screen it leads to is investigated, and the next
/// screen is the unfinished one with the shortest route, found first on a tie. Routes go back down the screens
/// that led to the current one with Back, never from home, then forward along the actions that first reached the
/// target. Every step is checked on arrival by the caller, and an arrival that differs is recorded as its own edge.
/// </summary>
public sealed class AndroidNavigationGraph
{
    private static readonly AndroidNavigationMethod[] Activations =
        [AndroidNavigationMethod.Touch, AndroidNavigationMethod.TalkBack, AndroidNavigationMethod.Keyboard];

    private readonly List<AndroidScreenNode> _screens = [];
    // Slides are children of their parent screen, not screens of their own: they are never route targets, are not
    // matched by signature, and are not counted with the screens.
    private readonly List<AndroidScreenNode> _slides = [];
    private readonly Dictionary<string, AndroidScreenNode> _byKey = [];
    private readonly List<AndroidNavigationEdge> _edges = [];
    private readonly Dictionary<(AndroidScreenNode Screen, AndroidNavigationControl Control), int> _notFound = new();

    /// <summary>How many times a control on a screen is not found there again before routes stop using it.</summary>
    public const int LostAfter = 2;
    private readonly HashSet<(AndroidScreenNode, string, AndroidNavigationMethod)> _attempts = [];

    public AndroidNavigationGraph(AndroidScreenSignature home, string label)
    {
        Home = Add(home, label);
        Start = Home;
    }

    // For reading a saved state (AndroidSavedFields), which sets every field after; the field initialisers run first, so a
    // field added later starts as a new graph's does.
    private AndroidNavigationGraph()
    {
        Home = null!;
        Start = null!;
    }

    /// <summary>
    /// Leaves a screen to be tested again from the start, as one not yet investigated, in a run that continues from a saved
    /// state: the visit records that a later visit continues from are not saved. What the graph learnt from it is kept.
    /// </summary>
    internal void Unfinish(AndroidScreenNode screen)
    {
        if (screen.Kind == AndroidScreenKind.OutsideApp)
        {
            return;
        }
        screen.Progress = AndroidScreenProgress.NotInvestigated;
        screen.Pending = new HashSet<int>();
        screen.PendingPasses = AndroidInvestigationPasses.None;
        screen.SegmentsPending = false;
        screen.PartlyForSegments = false;
        screen.CutShort = false;
        screen.LaterMethods.Clear();
        screen.Restarting = false;
        screen.Note = null;
    }

    /// <summary>
    /// The screen routes start from and the tester is asked to return to. It is the window the exploration started
    /// on, unless that was a dialog that has since closed (<see cref="Rehome"/>).
    /// </summary>
    public AndroidScreenNode Home { get; private set; }

    /// <summary>The window the exploration started on.</summary>
    public AndroidScreenNode Start { get; }

    /// <summary>
    /// Whether the exploration started on a dialog that closed, so a screen of the app was taken as home instead.
    /// </summary>
    public bool Rehomed => !ReferenceEquals(Start, Home);

    /// <summary>
    /// Takes a screen of the app as home when the exploration started on a dialog and the dialog has closed onto
    /// it. A dialog cannot be brought back on request, by Back or by the tester, so routes start from the screen
    /// instead, and Back is never sent there. Screens reached only through the dialog have no route now. False,
    /// with nothing changed, when home is not the starting dialog or the screen is a dialog or another app.
    /// </summary>
    public bool Rehome(AndroidScreenNode screen)
    {
        if (Rehomed || Home.Kind != AndroidScreenKind.Dialog || screen.Kind != AndroidScreenKind.Screen ||
            !_screens.Contains(screen))
        {
            return false;
        }
        var dialog = Home;
        var through = _screens.Where(other => !ReferenceEquals(other, screen) && !ReferenceEquals(other, dialog) &&
            other.Kind != AndroidScreenKind.OutsideApp && PathTo(other).Contains(dialog) && !PathTo(other).Contains(screen)).ToArray();
        Home = screen;
        screen.FoundBy = null;
        dialog.Pending = new HashSet<int>();
        dialog.PendingPasses = AndroidInvestigationPasses.None;
        foreach (var other in through)
        {
            GiveUp(other, $"it was reached only from {dialog.Name}, which closed and cannot be brought back on request");
        }
        return true;
    }
    public IReadOnlyList<AndroidScreenNode> Screens => _screens;

    /// <summary>Every slide of every slide show, as a child of its parent screen, in the order added.</summary>
    public IReadOnlyList<AndroidScreenNode> Slides => _slides;

    /// <summary>
    /// The node for slide <paramref name="number"/> of slide show <paramref name="show"/> on <paramref name="parent"/>,
    /// added once. It shares its parent's signature, as the phone shows the same screen whichever slide is shown.
    /// </summary>
    public AndroidScreenNode Slide(AndroidScreenNode parent, int show, AndroidNodeBounds area, int number, AndroidLivePreviewFrame? picture)
    {
        if (_slides.FirstOrDefault(slide => ReferenceEquals(slide.Parent, parent) && slide.ShowNumber == show && slide.SlideNumber == number)
            is { } known)
        {
            return known;
        }
        var slide = new AndroidScreenNode(parent.Number, parent.Signature, $"slide {number} of {parent.Label}")
        {
            Relation = AndroidScreenRelation.Slide,
            Parent = parent,
            SlideArea = area,
            SlideNumber = number,
            ShowNumber = show,
            SlidePicture = picture,
            LastWindow = parent.LastWindow
        };
        _slides.Add(slide);
        return slide;
    }

    /// <summary>
    /// The screen whose report section holds <paramref name="screen"/>'s, one level down: a slide's parent, a tab state's
    /// screen; null for a screen, overlay, dialog or other app, which has a section of its own.
    /// </summary>
    public static AndroidScreenNode? Under(AndroidScreenNode screen) =>
        screen.Relation == AndroidScreenRelation.Slide ? screen.Parent : screen.StateOf;

    /// <summary>The node whose screen the phone shows when it is on <paramref name="screen"/>: a slide's parent, else the screen itself.</summary>
    public static AndroidScreenNode Shown(AndroidScreenNode screen) =>
        screen.Relation == AndroidScreenRelation.Slide && screen.Parent is { } parent ? parent : screen;
    public IReadOnlyList<AndroidNavigationEdge> Edges => _edges;

    /// <summary>The node for a screen the phone is on, added when no screen with the same signature is known.</summary>
    public (AndroidScreenNode Screen, bool Found) Arrive(AndroidScreenSignature signature, string label) =>
        Find(signature) is { } known ? (known, false) : (Add(signature, label), true);

    /// <summary>
    /// The known screen with this signature, or null; nothing is added. When no screen has the same signature, a
    /// screen with moving areas whose shape matches with the nodes inside those areas left out is the one, as a
    /// screen showing another slide of its slide show is. Last, a screen in the same window parts whose shape matches
    /// with the nodes Android reports as not visible to the user left out, those with no visible node below them, is the
    /// one (see <see cref="AndroidScreenSignature.SeenShape"/>).
    /// </summary>
    public AndroidScreenNode? Find(AndroidScreenSignature signature)
    {
        if (_byKey.TryGetValue(signature.Key, out var known))
        {
            return Seen(known, signature);
        }
        var steady = _screens.FirstOrDefault(screen => screen.SteadyShape is { } shape && screen.Signature.SameWindow(signature) &&
            signature.ShapeWithout(screen.MovingAreas) == shape);
        if (steady is not null)
        {
            steady.MatchedWithoutMoving = true;
            return Seen(steady, signature);
        }
        // A screen whose list was mapped is the same screen scrolled to another place in its list, or with other items in
        // it: its shape with the list's nodes left out matches, and the list still shows an item mapping saw there whole,
        // so another screen with a list of its own in the same window is not taken for it, and nothing new is drawn over
        // the list, so a drawer or sheet opened over it is not either.
        var listed = _screens.FirstOrDefault(screen => screen.ListShape is { } shape && screen.ListTarget is { } target &&
            screen.Signature.SameWindow(signature) && signature.ShapeAround(screen.MovingAreas, target) == shape &&
            AndroidListWatch.Items(signature.Nodes, target).Any(item => !item.Cut && screen.ListItems.Contains(item.Key)) &&
            screen.NothingNewOver(signature, target));
        if (listed is not null)
        {
            listed.MatchedScrolled = true;
            return Seen(listed, signature);
        }
        // A screen is the same screen when what Android reports the user can see has the same shape: an app can keep views
        // nobody can see in its tree, as the page of a tab not selected, depending on which screens were opened before.
        var seen = signature.Kind == AndroidScreenKind.OutsideApp ? null : _screens.FirstOrDefault(screen =>
            screen.Signature.SameWindow(signature) && screen.Signature.Nodes.Count > 0 &&
            screen.Signature.SeenShape(screen.MovingAreas) is { } shape && signature.SeenShape(screen.MovingAreas) == shape);
        if (seen is not null)
        {
            seen.MatchedUnseen = true;
        }
        return seen is null ? null : Seen(seen, signature);
    }

    /// <summary>
    /// Notes the list a screen's map scrolled, with the items mapping saw whole in it, for matching later arrivals. A map
    /// whose container did not scroll, or whose items had no words, is not used: an arrival could then not be told from
    /// another screen with a list in the same window.
    /// </summary>
    internal void Mapped(AndroidScreenNode screen, AndroidScreenMap map)
    {
        if (map.Scrolls && map.Target is { } target && map.MappedItems.Count > 0)
        {
            screen.Listed(target, map.MappedItems);
        }
        if (map.LayoutTarget is { } moves)
        {
            screen.LayoutMoves(moves, map.Axis);
        }
        screen.SawOver(map.Over);
    }

    /// <summary>
    /// A known screen whose mapping took a step of its container as a change of layout, as a panel that slides, that this
    /// arrival may be with the container's content left elsewhere, though <see cref="Find"/> did not take it as that
    /// screen: moving such content can bring nodes into the tree or take them out, as views a panel uncovers or covers,
    /// so the shape changes. It is so when the arrival is in the same window parts, has the screen's shape with the nodes
    /// inside the container left out, and the container's items with words, paired with those of the screen as first
    /// seen, moved together (see <see cref="AndroidScrollMovement.Split"/>), with nothing new drawn over the container (see
    /// <see cref="AndroidScreenNode.NothingNewOver"/>). This is only a reason to move the content
    /// back: the arrival is taken as the screen only when, after that, <see cref="Find"/> takes it so. Null when there is
    /// none.
    /// </summary>
    internal AndroidScreenNode? MovedLike(AndroidScreenSignature signature, IReadOnlyList<AndroidTreeNode> nodes) =>
        _screens.FirstOrDefault(screen => screen.LayoutTarget is { } target && screen.Kind == AndroidScreenKind.Screen &&
            screen.Signature.SameWindow(signature) && screen.Signature.Nodes.Count > 0 &&
            signature.ShapeAround(screen.MovingAreas, target) == screen.Signature.ShapeAround(screen.MovingAreas, target) &&
            AndroidScrollMovement.Split(screen.Signature.Nodes, nodes, target) is { Moved.Count: > 0 } && screen.NothingNewOver(signature, target));

    /// <summary>
    /// Adds the list items with words that testing saw whole in a screen's mapped list, in trees it judged to be that
    /// screen, to those mapping saw, for matching later arrivals: testing can leave the list showing items mapping never
    /// reached, as when it moved on by itself or input took it past the mapped part. Nothing is added to a screen whose
    /// list was not noted from its map.
    /// </summary>
    internal void SeenInList(AndroidScreenNode screen, IEnumerable<string> items)
    {
        if (screen.ListTarget is { } target)
        {
            screen.Listed(target, screen.ListItems.Union(items).ToHashSet());
        }
    }

    /// <summary>
    /// A known screen with a mapped list that this arrival has the shape of, with the list's nodes and its moving areas
    /// left out, and the list and the views that hold it kept, so the arrival has the list too, in the same window parts,
    /// though <see cref="Find"/> did not take it as that screen: no item mapping or
    /// testing saw whole there is in view, and nothing new is drawn over the list. It may be that screen with its list
    /// scrolled to items not seen before, or another screen with a list of its own; null when there is none.
    /// </summary>
    internal AndroidScreenNode? ScrolledLike(AndroidScreenSignature signature) =>
        _screens.FirstOrDefault(screen => screen.ListShape is { } shape && screen.ListTarget is { } target &&
            screen.Signature.SameWindow(signature) && signature.ShapeAround(screen.MovingAreas, target) == shape &&
            screen.NothingNewOver(signature, target));

    /// <summary>
    /// Whether a screen with a mapped list shows none of the items mapping or testing saw whole there, as a list scrolled past
    /// what was seen; false for a screen whose list was not noted from its map.
    /// </summary>
    internal static bool ScrolledPast(AndroidScreenNode screen, AndroidScreenSignature signature) =>
        screen.ListTarget is { } target && !AndroidListWatch.Items(signature.Nodes, target).Any(item => !item.Cut && screen.ListItems.Contains(item.Key));

    /// <summary>Notes the window a screen was last read in, for a placement that took this tree as that screen.</summary>
    internal static AndroidScreenNode Seen(AndroidScreenNode screen, AndroidScreenSignature signature)
    {
        screen.LastWindow = signature.WindowId ?? screen.LastWindow;
        return screen;
    }

    /// <summary>
    /// The node for the screen the phone is on after a dialog closed, when Android no longer lists the dialog's window.
    /// A screen with the same signature is that screen, as for any arrival. Otherwise, when Android lists the screen in
    /// the same window the screen below the dialog was last read from, with the same package, kind, type and title, it is
    /// that screen: the dialog closed onto it, and its content changed in the same window, as a slide show's does. The
    /// window is Android's own evidence; the tree is not compared. This tree is then known as that screen, and the report
    /// says how it differed, as inference. Anything else is a new screen.
    /// </summary>
    public (AndroidScreenNode Screen, bool Found) ArriveAfterDialog(AndroidScreenNode dialog, AndroidScreenNode? below,
        AndroidScreenSignature signature, string label)
    {
        if (Find(signature) is { } known)
        {
            return (known, false);
        }
        if (below is not null && below.Kind != AndroidScreenKind.OutsideApp && !ReferenceEquals(below, dialog) &&
            signature.WindowId is { } window && below.LastWindow == window && below.Signature.SameWindow(signature) &&
            !signature.Partial)
        {
            _held.Add((dialog, below, window, Difference(below, signature, "the tree read when the dialog closed",
                $"{below.Name} as first read", window: false)));
            _byKey[signature.Key] = below;
            return (below, false);
        }
        return (Add(signature, label), true);
    }

    /// <summary>
    /// Notes, for the report, that after <paramref name="dialog"/> closed the placement took this tree as
    /// <paramref name="below"/>, the screen below it, though its signature differs from the one first read there, as
    /// <see cref="ArriveAfterDialog"/> does when Android's window alone says so. Nothing is decided here.
    /// </summary>
    internal void HeldAfterDialog(AndroidScreenNode dialog, AndroidScreenNode below, AndroidScreenSignature signature)
    {
        if (signature.Key != below.Signature.Key && signature.WindowId is { } window)
        {
            _held.Add((dialog, below, window, Difference(below, signature, "the tree read when the dialog closed",
                $"{below.Name} as first read", window: false)));
        }
    }

    /// <summary>
    /// Whether Android's window says the phone is on <paramref name="below"/> after <paramref name="dialog"/> closed: the
    /// screen is listed in the window the screen below was last read from, with the same package, kind, type and title,
    /// and the tree is whole (the window rule of <see cref="ArriveAfterDialog"/>, as evidence only).
    /// </summary>
    internal static bool WindowSaysBelow(AndroidScreenNode dialog, AndroidScreenNode? below, AndroidScreenSignature signature) =>
        below is not null && below.Kind != AndroidScreenKind.OutsideApp && !ReferenceEquals(below, dialog) &&
        signature.WindowId is { } window && below.LastWindow == window && below.Signature.SameWindow(signature) && !signature.Partial;

    /// <summary>
    /// A new node for a place the placement host found new: nothing known is matched, as the host has decided. The
    /// signature is kept for the report and for the relations made from the trees.
    /// </summary>
    internal AndroidScreenNode Make(AndroidScreenSignature signature, string label) => Add(signature, label);

    /// <summary>
    /// Adds a state of <paramref name="screen"/>: the same place with <paramref name="selected"/> the tabs selected. It is a
    /// route target with its own progress and visits, takes the screen's number and is not counted with the screens.
    /// </summary>
    internal AndroidScreenNode State(AndroidScreenNode screen, AndroidScreenSignature signature, string label, string selected)
    {
        var state = new AndroidScreenNode(screen.Number, signature, label)
        {
            LastWindow = signature.WindowId,
            StateOf = screen,
            StateTab = selected
        };
        _screens.Add(state);
        return state;
    }

    /// <summary>Every state of every screen, in the order found.</summary>
    public IReadOnlyList<AndroidScreenNode> States => _screens.Where(screen => screen.StateOf is not null).ToArray();

    /// <summary>
    /// Notes how a screen first found in the same window as <paramref name="from"/> relates to it: a panel over it or
    /// another tab beside it. Only a screen just found takes a relation, and never home or the starting window. When
    /// <paramref name="from"/> is a panel and the tap took that panel out of the tree, as a menu item closes its menu, the
    /// panel has closed, so what came is over or beside the screen the panel was over, not the panel. A screen with no
    /// tree of its own recorded says nothing about the panel.
    /// </summary>
    public void InWindow(AndroidScreenNode screen, AndroidScreenNode from, AndroidInWindowArrival arrival)
    {
        var closed = from is { Relation: AndroidScreenRelation.Overlay, Parent: { } under, PanelNode: { } panel } &&
            screen.Signature.Nodes.Count > 0 &&
            AndroidScrollContainers.Locate(screen.Signature.Nodes, panel, exactBounds: false) is not { VisibleToUser: true } ? under : null;
        var host = closed ?? from;
        if (arrival.Relation == AndroidScreenRelation.None || screen.Relation != AndroidScreenRelation.None ||
            screen.Kind != AndroidScreenKind.Screen || ReferenceEquals(screen, Home) || ReferenceEquals(screen, Start) ||
            ReferenceEquals(screen, from) || ReferenceEquals(screen, host))
        {
            return;
        }
        screen.Relation = arrival.Relation;
        screen.Parent = host;
        screen.Panel = arrival.Panel;
        screen.PanelNode = arrival.PanelNode;
        screen.ReturnControl = arrival.ReturnControl;
        screen.RelationSignals = closed is null ? arrival.Signals : [.. arrival.Signals,
            $"{from.Name}'s panel, which the tap was on, was no longer shown in the tree after it, so the tap closed it and " +
            $"this is over {host.Name}, not {from.Name} (observation from the tree)"];
        screen.Darkened = arrival.Darkened;
        screen.BehindInTree = arrival.BehindInTree;
        if (arrival.Relation != AndroidScreenRelation.Overlay || arrival.PanelNode is not { } target ||
            AndroidScreenSignature.PartShape(screen.Signature.Nodes, target) is not { } shape)
        {
            return;
        }
        screen.PanelShape = shape;
        // The earliest such overlay is the first found, never one found again, because overlays are kept in the order found.
        if (_screens.FirstOrDefault(other => !ReferenceEquals(other, screen) &&
            other.Relation == AndroidScreenRelation.Overlay && other.PanelShape == shape &&
            other.Signature.SameWindow(screen.Signature)) is not { } known)
        {
            return;
        }
        // The same panel over another screen: it keeps the first one's number, and is not a route target, because its
        // controls were tested there.
        screen.SameAs = known;
        screen.Number = known.Number;
        screen.Progress = AndroidScreenProgress.NotExplored;
        screen.Note = $"its own part of the tree has the same shape as {known.Name}'s panel, so it is taken as the same panel, " +
            $"opened over {host.Name}; its controls were tested on {known.Name} and are not tested again here (inference from the trees)";
    }

    /// <summary>
    /// Makes <paramref name="node"/>, just found after a tap on <paramref name="over"/>, a picker overlay over it: an overlay
    /// in a window of its own or, with <paramref name="arrival"/>, a panel in the window, which is cancelled each time it
    /// opens and is not explored (stage 3a, change 9). Home, the start and a state are never made one.
    /// </summary>
    public void Picker(AndroidScreenNode node, AndroidScreenNode over, string words, string evidence, AndroidInWindowArrival? arrival)
    {
        if (ReferenceEquals(node, Home) || ReferenceEquals(node, Start) || ReferenceEquals(node, over) || node.StateOf is not null ||
            node.Kind == AndroidScreenKind.OutsideApp || node.Relation is AndroidScreenRelation.Tab or AndroidScreenRelation.Slide)
        {
            return;
        }
        var signals = node.Relation == AndroidScreenRelation.Overlay ? node.RelationSignals : arrival?.Signals ?? [];
        node.Relation = AndroidScreenRelation.Overlay;
        node.Parent = over;
        node.OwnWindow = arrival is null;
        node.Panel ??= arrival?.Panel;
        node.PanelNode ??= arrival?.PanelNode;
        node.RelationSignals = [.. signals, $"it is {words}: {evidence}"];
        node.Picker = words;
        node.Pending = new HashSet<int>();
        node.PendingPasses = AndroidInvestigationPasses.None;
        node.Progress = AndroidScreenProgress.NotExplored;
        node.Note = $"it is {words}, which the recorder cancels with Back each time it opens, without choosing a value; its parts are " +
            "not tested yet";
    }

    /// <summary>Notes the areas of a screen's moving content, from its quiet watch, for matching later arrivals.</summary>
    public void Moving(AndroidScreenNode screen, IEnumerable<AndroidNodeBounds> areas)
    {
        var known = screen.MovingAreas.Concat(areas).Distinct().ToArray();
        if (known.Length > screen.MovingAreas.Count)
        {
            screen.Moving(known);
        }
    }

    /// <summary>
    /// Records that an action taken with one method left the phone on a screen. The first edge that reaches a
    /// screen by an activation is how the screen was found, and routes use it. So is a Back on an app screen other
    /// than home that opened an app screen or dialog other than the one expected, as an app that asks before
    /// leaving does: the route takes the same Back there again. Other Backs, the launcher and the tester do not.
    /// </summary>
    public AndroidNavigationEdge Record(AndroidScreenNode from, string action, AndroidNavigationMethod method,
        AndroidScreenNode to, AndroidScreenNode? expected = null, AndroidNavigationControl? control = null, bool windowKept = false)
    {
        _attempts.Add((from, action, method));
        if (_edges.FirstOrDefault(edge => ReferenceEquals(edge.From, from) && edge.Action == action && edge.Method == method &&
            ReferenceEquals(edge.To, to) && ReferenceEquals(edge.Expected, expected)) is { } same)
        {
            same.Times++;
            return same;
        }
        var edge = new AndroidNavigationEdge(from, action, method, to)
        {
            Expected = method == AndroidNavigationMethod.Back ? expected : null,
            Control = Activations.Contains(method) ? control : null,
            WindowKept = method == AndroidNavigationMethod.Back && windowKept && ReferenceEquals(from, to)
        };
        _edges.Add(edge);
        if (to.FoundBy is null && !ReferenceEquals(to, Home) && !ReferenceEquals(to, Start) && !ReferenceEquals(from, to) &&
            (Activations.Contains(method) || method == AndroidNavigationMethod.Back && edge.Unexpected &&
                !ReferenceEquals(from, Home) && from.Kind != AndroidScreenKind.OutsideApp && to.Kind != AndroidScreenKind.OutsideApp))
        {
            to.FoundBy = edge;
        }
        return edge;
    }

    /// <summary>
    /// Takes back one record of an edge that was found wrong, as a tap first taken as staying on its screen that the check
    /// after it found had opened a panel: the edge loses one of its times, and goes when it had only that one. How a screen
    /// was found never rests on an edge that stays on its screen, so nothing else changes.
    /// </summary>
    public void Withdraw(AndroidNavigationEdge edge)
    {
        if (edge.Times > 1)
        {
            edge.Times--;
        }
        else
        {
            _edges.Remove(edge);
        }
    }

    /// <summary>
    /// Marks a screen investigated, or partly investigated. Pending taps, or methods that had not begun when testing
    /// stopped, make a partly investigated screen a route target again, until a later visit has run them. Work this visit
    /// lost for good, <paramref name="lost"/>, keeps the screen partly investigated on every later visit; when not given,
    /// a partly investigated screen with nothing left for later lost it. A note that spoke of work left for a later visit
    /// is out of date once none is left, so it gives way to this visit's note, or to one saying what was cut short.
    /// </summary>
    public void Finish(AndroidScreenNode screen, bool partly = false, IEnumerable<int>? pending = null, string? note = null,
        AndroidInvestigationPasses passes = AndroidInvestigationPasses.None, bool? lost = null)
    {
        var left = pending?.ToHashSet() ?? [];
        var waited = screen.Pending.Count > 0 || screen.PendingPasses != AndroidInvestigationPasses.None;
        var nothingLeft = left.Count == 0 && passes == AndroidInvestigationPasses.None;
        screen.Pending = left;
        screen.PendingPasses = passes;
        screen.Visits++;
        screen.CutShort |= lost ?? partly && nothingLeft;
        screen.Progress = partly || screen.CutShort || !nothingLeft ?
            AndroidScreenProgress.PartlyInvestigated : AndroidScreenProgress.Investigated;
        screen.Note = note ?? (waited && nothingLeft ? screen.CutShort ? CutShortNote : null : screen.Note);
    }

    /// <summary>The note of a screen whose later visits did all that was left for them, after earlier testing was cut short.</summary>
    internal const string CutShortNote = "testing stopped early on an earlier visit, and what it cut short is not tested again; " +
        "see its section; what was left for a later visit has been tested";

    /// <summary>
    /// A window that appeared without input interrupted the screen's testing: it is investigated again from the
    /// start, once. False when it already was, and the screen stays partly investigated.
    /// </summary>
    public bool Restart(AndroidScreenNode screen, int limit = 1)
    {
        if (screen.Restarts >= limit)
        {
            return false;
        }
        screen.Restarts++;
        screen.Visits++;
        screen.Restarting = true;
        screen.Pending = new HashSet<int>();
        screen.PendingPasses = AndroidInvestigationPasses.None;
        screen.CutShort = false;
        screen.LaterMethods.Clear();
        screen.Progress = AndroidScreenProgress.NotInvestigated;
        return true;
    }

    /// <summary>Records that a window appeared over a screen without input.</summary>
    public void AppearedOver(AndroidScreenNode over, AndroidScreenNode window, AndroidWindowAppearance appearance)
    {
        Record(over, "Appeared without input", AndroidNavigationMethod.WithoutInput, window);
        if (window.Appeared is null && window.FoundBy is null)
        {
            window.Appeared = appearance;
            window.AppearedOver = over;
        }
    }

    /// <summary>
    /// Records that a dialog that appeared without input closed onto a screen, and Back was not sent, because a dialog
    /// cannot be brought back on request. Screens reached only through the dialog have no route now. When the screen
    /// is not the one the dialog appeared over, the report says how its tree differed from that screen's.
    /// </summary>
    public void Closed(AndroidScreenNode dialog, AndroidScreenNode onto, AndroidScreenSignature arrived)
    {
        var over = dialog.AppearedOver;
        var difference = over is not null && !ReferenceEquals(onto, over) && onto.Kind != AndroidScreenKind.OutsideApp ?
            Difference(over, arrived, onto) : null;
        _closed.Add((dialog, onto, difference));
        foreach (var other in _screens.Where(other => !ReferenceEquals(other, dialog) && other.Kind != AndroidScreenKind.OutsideApp &&
            other.Progress == AndroidScreenProgress.NotInvestigated && PathTo(other).Contains(dialog)).ToArray())
        {
            GiveUp(other, $"it was reached only from {dialog.Name}, which closed and cannot be brought back on request");
        }
    }

    /// <summary>
    /// How an arrival's signature differs from a known screen's, for the report: the window parts, an incomplete tree,
    /// and the kinds of node outside the known screen's moving areas that only one of them has. Observation from the trees.
    /// </summary>
    internal static string Difference(AndroidScreenNode known, AndroidScreenSignature arrived, AndroidScreenNode named) =>
        Difference(known, arrived, named.Name, known.Name, window: true);

    private static string Difference(AndroidScreenNode known, AndroidScreenSignature arrived, string nowName, string wasName, bool window)
    {
        var first = known.Signature;
        var parts = new List<string>();
        if (window)
        {
            parts.Add(first.WindowId is { } id && id == arrived.WindowId ?
                $"it was read from Android window {id}, the same window as {known.Name}" :
                $"it was read from Android window {arrived.WindowId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"}, " +
                $"not {known.Name}'s window {first.WindowId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unknown"}");
        }
        if (first.Kind != arrived.Kind)
        {
            parts.Add($"Android's other windows made it a {arrived.Kind.ToString().ToLowerInvariant()}, where {wasName} is a " +
                $"{first.Kind.ToString().ToLowerInvariant()}");
        }
        if (first.WindowType != arrived.WindowType)
        {
            parts.Add($"its window type is {arrived.WindowType}, not {first.WindowType}");
        }
        if (first.WindowTitle != arrived.WindowTitle)
        {
            parts.Add($"its window title is {Quoted(arrived.WindowTitle)}, not {Quoted(first.WindowTitle)}");
        }
        if (arrived.Partial != first.Partial)
        {
            parts.Add(arrived.Partial ? "Android reported its tree as incomplete when it was read" :
                $"Android had reported {wasName}'s tree as incomplete when it was first read");
        }
        static Dictionary<string, int> Census(IEnumerable<AndroidTreeNode> nodes) => nodes.GroupBy(AndroidScreenSignature.Part)
            .ToDictionary(group => group.Key, group => group.Count());
        var before = Census(first.Kept(known.MovingAreas));
        var now = Census(arrived.Kept(known.MovingAreas));
        static string List(Dictionary<string, int> from, Dictionary<string, int> to)
        {
            var more = from.Where(entry => entry.Value > to.GetValueOrDefault(entry.Key)).OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .Select(entry => $"{entry.Value - to.GetValueOrDefault(entry.Key)} {entry.Key}").ToArray();
            return more.Length <= 8 ? string.Join(", ", more) : string.Join(", ", more.Take(8)) + $" and {more.Length - 8} more kinds";
        }
        var added = List(now, before);
        var gone = List(before, now);
        var outside = known.MovingAreas.Count > 0 ? $" outside {known.Name}'s moving areas" : "";
        if (added.Length > 0)
        {
            parts.Add($"nodes{outside} only in {nowName}: {added}");
        }
        if (gone.Length > 0)
        {
            parts.Add($"nodes{outside} only in {wasName}: {gone}");
        }
        if (added.Length == 0 && gone.Length == 0 && first.SameWindow(arrived) && !arrived.Partial)
        {
            parts.Add($"the same kinds of node{outside}, nested or ordered differently");
        }
        return string.Join("; ", parts);
    }

    private static string Quoted(string? text) => text is null ? "none" : $"\"{text}\"";

    /// <summary>Notes that Back on a screen left the app and the launcher entry could not open it again, with Android's reason.</summary>
    public void ReopenFailed(AndroidScreenNode from, string problem) => _reopenFailures.Add((from, problem));

    /// <summary>Marks a screen the exploration will not route to again, with the reason for the report.</summary>
    public void GiveUp(AndroidScreenNode screen, string note)
    {
        screen.Pending = new HashSet<int>();
        screen.PendingPasses = AndroidInvestigationPasses.None;
        screen.Note = note;
        if (screen.Progress == AndroidScreenProgress.NotInvestigated)
        {
            screen.Progress = AndroidScreenProgress.NotExplored;
        }
    }

    /// <summary>
    /// Notes that a route's control on a screen was not found there again, and returns how many times that control on
    /// that screen has not been found, over every route that used it.
    /// </summary>
    public int NotFound(AndroidScreenNode screen, AndroidNavigationControl control)
    {
        var times = _notFound.GetValueOrDefault((screen, control)) + 1;
        _notFound[(screen, control)] = times;
        return times;
    }

    /// <summary>Whether a control on a screen has not been found there again <see cref="LostAfter"/> times.</summary>
    public bool Lost(AndroidScreenNode screen, AndroidNavigationControl control) =>
        _notFound.GetValueOrDefault((screen, control)) >= LostAfter;

    /// <summary>
    /// Gives up every screen whose path from home takes a control on a screen, as the control is not found there again:
    /// each screen reached through it, not one at a time.
    /// </summary>
    public void GiveUpThrough(AndroidScreenNode screen, AndroidNavigationControl control, string note)
    {
        foreach (var target in _screens.Where(target => PathTo(target).Any(on => on.FoundBy is { } edge &&
            ReferenceEquals(edge.From, screen) && Equals(edge.Control, control))).ToArray())
        {
            GiveUp(target, note);
        }
    }

    /// <summary>Whether Back on a screen has gone somewhere other than <paramref name="expected"/>, staying put among them.</summary>
    public bool BackLeadsElsewhere(AndroidScreenNode screen, AndroidScreenNode expected) => _edges.Any(edge =>
        ReferenceEquals(edge.From, screen) && edge.Method == AndroidNavigationMethod.Back && !ReferenceEquals(edge.To, expected));

    /// <summary>A tap on a screen, with the control it was on, that reached another screen, direct touch first; or null.</summary>
    private AndroidNavigationEdge? ControlTo(AndroidScreenNode screen, AndroidScreenNode to) => _edges
        .Where(edge => ReferenceEquals(edge.From, screen) && ReferenceEquals(edge.To, to) && Activations.Contains(edge.Method) &&
            edge.Control is not null && !Lost(screen, edge.Control))
        .OrderBy(edge => edge.Method == AndroidNavigationMethod.Touch ? 0 : 1).FirstOrDefault();

    /// <summary>The screens from home to this one along the actions that first reached each, home first.</summary>
    public IReadOnlyList<AndroidScreenNode> PathTo(AndroidScreenNode screen)
    {
        var path = new List<AndroidScreenNode> { screen };
        // A slide is reached by showing it on its parent screen.
        static AndroidScreenNode? Before(AndroidScreenNode at) => at.FoundBy?.From ??
            (at.Relation == AndroidScreenRelation.Slide ? at.Parent : null);
        for (var at = screen; Before(at) is { } from && path.Count <= _screens.Count + _slides.Count; at = from)
        {
            path.Insert(0, from);
        }
        return path;
    }

    /// <summary>
    /// The route from the screens that led to where the phone is (home first) to the nearest screen not yet
    /// investigated, or partly investigated with taps, methods or segments pending, or null when none is left. The stack must start at home; after an unexpected arrival the
    /// caller asks the tester to return to home and passes home alone.
    /// </summary>
    public AndroidNavigationRoute? NextRoute(IReadOnlyList<AndroidScreenNode> stack) => NextRoute(stack, out _);

    /// <summary>
    /// The next route, as <see cref="NextRoute(IReadOnlyList{AndroidScreenNode})"/>, choosing only steps not known to be
    /// unusable. Back is taken only on a screen where Back has not gone somewhere other than the screen the step expects,
    /// and a tap only on a control the recorder tapped on that same screen, where it was a visible target, and that was
    /// not lost there since; a hidden control, under a panel or another window, is never one of them. A screen not
    /// reachable by such steps is not a route's target. When none is left and the only screens left need a way off a
    /// screen of the stack whose Back went elsewhere and from which no tap is known to lead down,
    /// <paramref name="noWayOff"/> is that screen, the highest on the stack, so the caller asks the tester without
    /// planning a step that cannot be used; otherwise it is null.
    /// </summary>
    public AndroidNavigationRoute? NextRoute(IReadOnlyList<AndroidScreenNode> stack, out AndroidScreenNode? noWayOff)
    {
        if (stack.Count == 0 || !ReferenceEquals(stack[0], Home))
        {
            throw new ArgumentException("The route must start from home.", nameof(stack));
        }
        noWayOff = null;
        AndroidNavigationRoute? best = null;
        foreach (var target in _screens.Where(screen => screen.Progress == AndroidScreenProgress.NotInvestigated ||
            screen.Progress == AndroidScreenProgress.PartlyInvestigated &&
                (screen.Pending.Count > 0 || screen.PendingPasses != AndroidInvestigationPasses.None) || screen.OutsidePending ||
            screen.SegmentsPending))
        {
            var path = PathTo(target);
            if (!ReferenceEquals(path[0], Home))
            {
                continue;
            }
            var shared = 0;
            while (shared < stack.Count && shared < path.Count && ReferenceEquals(stack[shared], path[shared]))
            {
                shared++;
            }
            var steps = new List<AndroidNavigationStep>();
            // The first screen of the path the route goes forward to: after the screens it shares with the stack, or,
            // when a known tap reaches a screen further down the stack than those, after that screen.
            var onward = shared;
            AndroidScreenNode? stuck = null;
            for (var at = stack.Count - 1; at >= shared && stuck is null; at--)
            {
                if (stack[at].Relation == AndroidScreenRelation.Slide && ReferenceEquals(stack[at].Parent, stack[at - 1]))
                {
                    // Leaving a slide for its parent screen needs no input: the phone already shows that screen.
                    steps.Add(new(AndroidNavigationMethod.Touch, $"Leave {stack[at].Name}", stack[at - 1]) { Slide = stack[at] });
                    continue;
                }
                // Where Back already went somewhere other than the screen below and no control there is known to reach
                // it, a person uses a control known to reach a screen further down, the nearest one, as a close button
                // that goes to the app's first screen, and goes on from that screen. Back does the same where every
                // Back on the screen went to that one screen further down, as an app's page whose Back goes to its first
                // screen, not to the menu it was opened from; a control is taken first at the same screen.
                if (!(stack[at] is { Relation: AndroidScreenRelation.Tab, ReturnControl: not null } tabbed &&
                        ReferenceEquals(tabbed.Parent, stack[at - 1])) &&
                    BackLeadsElsewhere(stack[at], stack[at - 1]) && ControlTo(stack[at], stack[at - 1]) is null &&
                    Enumerable.Range(0, at - 1).Reverse().Select(below => (Below: below, Edge: ControlTo(stack[at], stack[below]),
                            Back: !BackLeadsElsewhere(stack[at], stack[below])))
                        .FirstOrDefault(found => found.Edge is not null || found.Back) is { Below: var lower } further &&
                    (further.Edge is not null || further.Back))
                {
                    steps.Add(further.Edge is { } control ?
                        new(AndroidNavigationMethod.Touch, control.Action, stack[lower]) { Control = control.Control } :
                        new(AndroidNavigationMethod.Back, "Back", stack[lower]));
                    if (lower < shared)
                    {
                        onward = lower + 1;
                        break;
                    }
                    at = lower + 1;
                    continue;
                }
                // Back on a tab would leave the screen the tabs are on; a person taps the tab selected before instead.
                // Where Back already went somewhere other than the screen below, a person uses a control there that
                // is known to reach it.
                // Back that already went somewhere other than the screen below is never planned: with no control known to
                // lead off the screen, it has no known way off, and no target past it is routed to.
                if (stack[at] is { Relation: AndroidScreenRelation.Tab, ReturnControl: { } tab } sibling &&
                    ReferenceEquals(sibling.Parent, stack[at - 1]))
                {
                    steps.Add(new(AndroidNavigationMethod.Touch, tab.Label, stack[at - 1]) { Control = tab });
                }
                else if (!BackLeadsElsewhere(stack[at], stack[at - 1]))
                {
                    steps.Add(new(AndroidNavigationMethod.Back, "Back", stack[at - 1]));
                }
                else if (ControlTo(stack[at], stack[at - 1]) is { } known)
                {
                    steps.Add(new(AndroidNavigationMethod.Touch, known.Action, stack[at - 1]) { Control = known.Control });
                }
                else
                {
                    stuck = stack[at];
                }
            }
            for (var at = onward; at < path.Count && stuck is null; at++)
            {
                if (path[at].FoundBy is not { } edge)
                {
                    steps.Add(new(AndroidNavigationMethod.Touch, $"Show {path[at].Name}", path[at]) { Slide = path[at] });
                    continue;
                }
                if (edge.Method == AndroidNavigationMethod.Back && BackLeadsElsewhere(edge.From, path[at]))
                {
                    // A Back that reached this screen once but has since gone elsewhere is not a step known to reach it.
                    stuck = edge.From;
                    break;
                }
                steps.Add(new(edge.Method, edge.Action, path[at]) { Control = edge.Control });
            }
            if (stuck is not null)
            {
                // The highest screen of the stack with no known way off is the one the tester is asked to leave.
                if (Depth(stuck) >= 0 && (noWayOff is null || Depth(stuck) > Depth(noWayOff)))
                {
                    noWayOff = stuck;
                }
                continue;
            }
            if (best is null || steps.Count < best.Steps.Count)
            {
                best = new(target, steps);
            }
        }
        if (best is not null)
        {
            noWayOff = null;
        }
        return best;

        int Depth(AndroidScreenNode screen)
        {
            for (var at = stack.Count - 1; at >= 0; at--)
            {
                if (ReferenceEquals(stack[at], screen))
                {
                    return at;
                }
            }
            return -1;
        }
    }

    /// <summary>
    /// Whether one activation method reached a screen from home. Back is open to every method. A screen not
    /// reached is NotReached only when every action that reached it by another method was also tried with this
    /// one, from a screen this method reached; otherwise it is NotTested.
    /// </summary>
    public AndroidMethodReach Reach(AndroidScreenNode screen, AndroidNavigationMethod method)
    {
        if (!Activations.Contains(method))
        {
            throw new ArgumentException("Only touch, TalkBack and keyboard activation are input methods.", nameof(method));
        }
        var reached = Reachable(method);
        if (reached.Contains(screen))
        {
            return AndroidMethodReach.Reached;
        }
        var into = _edges.Where(edge => ReferenceEquals(edge.To, screen) && !edge.StaysOnScreen && Activations.Contains(edge.Method));
        return into.All(edge => reached.Contains(edge.From) && _attempts.Contains((edge.From, edge.Action, method))) && into.Any() ?
            AndroidMethodReach.NotReached : AndroidMethodReach.NotTested;
    }

    /// <summary>Plain sentences on what the graph shows, for the report. Other apps are named here only.</summary>
    public IReadOnlyList<string> Describe()
    {
        var lines = new List<string>();
        var states = _screens.Where(screen => screen.StateOf is not null).ToArray();
        var inApp = _screens.Where(screen => screen.Kind != AndroidScreenKind.OutsideApp && screen.SameAs is null && screen.StateOf is null).ToArray();
        var again = _screens.Count(screen => screen.SameAs is not null);
        var pickers = inApp.Count(screen => screen.Picker is not null);
        var dialogs = inApp.Count(screen => screen.Kind == AndroidScreenKind.Dialog && screen.Picker is null);
        var outside = _screens.Count(screen => screen.Kind == AndroidScreenKind.OutsideApp);
        lines.Add($"Found {Count(inApp.Length - dialogs - pickers, "screen")}" +
            (pickers > 0 ? $", {Count(dialogs, "dialog")} and {Count(pickers, "picker")}, kept as overlays and cancelled each time they opened," :
                $" and {Count(dialogs, "dialog")}") + " in the app, starting from " +
            (Rehomed ? $"{Start.Name}, {Start.Label}, a dialog that was open when exploration started. It closed onto " +
                $"{Home.Name}, {Home.Label}, which was taken as home, because a dialog cannot be brought back on request" :
                $"{Home.Name}, {Home.Label}, taken as home") +
            (outside > 0 ? $", and {Count(outside, "other app")} opened from the app." : ".") +
            (again > 0 ? $" {(again == 1 ? "One overlay was" : $"{again} overlays were")} also found again over other screens, " +
                "with the same panel, and not counted again." : "") +
            (states.Length > 0 ? $" {(states.Length == 1 ? "One tab state was" : $"{states.Length} tab states were")} found: a screen " +
                "with another tab selected, whose panel is investigated as a state of that screen and not counted as a screen." : ""));
        lines.Add($"{inApp.Count(screen => screen.Progress == AndroidScreenProgress.Investigated)} investigated, " +
            $"{inApp.Count(screen => screen.Progress == AndroidScreenProgress.PartlyInvestigated)} partly investigated, " +
            $"{inApp.Count(screen => screen.Progress == AndroidScreenProgress.NotInvestigated)} not yet investigated" +
            (inApp.Count(screen => screen.Progress == AndroidScreenProgress.NotExplored) is var skipped and > 0 ? $", {skipped} not explored." : ".") +
            (states.Length > 0 ? $" Of the tab states, {states.Count(state => state.Progress == AndroidScreenProgress.Investigated)} " +
                $"investigated, {states.Count(state => state.Progress == AndroidScreenProgress.PartlyInvestigated)} partly investigated, " +
                $"{states.Count(state => state.Progress == AndroidScreenProgress.NotInvestigated)} not yet investigated" +
                (states.Count(state => state.Progress == AndroidScreenProgress.NotExplored) is var left and > 0 ? $", {left} not explored." : ".") : ""));
        foreach (var screen in _screens)
        {
            var back = _edges.FirstOrDefault(edge => ReferenceEquals(edge.To, screen) && !edge.StaysOnScreen &&
                edge.Method == AndroidNavigationMethod.Back);
            var found = screen.FoundBy is { Method: AndroidNavigationMethod.Back } byBack ?
                    $"first reached with Back on {byBack.From.Name}, which opened it, not {byBack.Expected!.Name} as expected" :
                screen.FoundBy is { } by ? $"first reached from {by.From.Name} by {by.Action} ({Word(by.Method)})" :
                ReferenceEquals(screen, Home) ? "home" :
                ReferenceEquals(screen, Start) ? "open when exploration started" :
                screen.Appeared is { } appeared && screen.AppearedOver is { } over ?
                    $"appeared without input over {over.Name}, {appeared.Timing}" :
                back is not null ? $"first reached with Back on {back.From.Name}" : "reached only by the launcher entry or the tester";
            var line = screen.Kind == AndroidScreenKind.OutsideApp ?
                $"{screen.Name}: {screen.Signature.PackageName}, {found}; not explored." :
                $"{screen.Name}, {screen.Label}: {found}; {Word(screen.Progress)}" +
                (screen.Note is { } note ? $" ({note})." : ".");
            // Returns by the launcher entry or the tester are the recorder's, not the app's, so they neither stay on a
            // screen nor lead anywhere.
            var stays = _edges.Where(edge => ReferenceEquals(edge.From, screen) && edge.StaysOnScreen && !Returns(edge.Method))
                .Select(edge => edge.Action).Distinct().Count();
            var leads = _edges.Where(edge => ReferenceEquals(edge.From, screen) && !edge.StaysOnScreen &&
                edge.Method is not (AndroidNavigationMethod.Launcher or AndroidNavigationMethod.Tester or AndroidNavigationMethod.WithoutInput))
                .Select(edge => edge.To).Distinct().ToArray();
            var appearedOver = _edges.Where(edge => ReferenceEquals(edge.From, screen) && !edge.StaysOnScreen &&
                edge.Method == AndroidNavigationMethod.WithoutInput).Select(edge => edge.To).Distinct().ToArray();
            if (screen.Relation == AndroidScreenRelation.Overlay && screen.Parent is { } host && screen.SameAs is not null)
            {
                line += $" It looks like a panel drawn inside {host.Name}'s window, over it: {string.Join("; ", screen.RelationSignals)}. " +
                    "This is inferred.";
            }
            else if (screen.Relation == AndroidScreenRelation.Overlay && screen.OwnWindow && screen.Parent is { } opener)
            {
                line += $" It is an overlay over {opener.Name} in a window of its own, not a screen: " +
                    $"{string.Join("; ", screen.RelationSignals)}. This is inferred.";
            }
            else if (screen.Relation == AndroidScreenRelation.Overlay && screen.Parent is { } under)
            {
                line += $" It looks like a panel drawn inside {under.Name}'s window, over it, not a screen of its own: " +
                    $"{string.Join("; ", screen.RelationSignals)}. This is inferred.";
                line += screen.BehindInTree > 0 ?
                    $" While it was open, Android still reported {Count(screen.BehindInTree, "node")} of {under.Name} behind the panel as " +
                        "important for accessibility (observation from the tree)." :
                    $" While it was open, Android reported none of {under.Name}'s nodes behind the panel as important for accessibility " +
                        "(observation from the tree).";
                if (screen.ReachedBehind.Count > 0)
                {
                    line += $" {Sentence(string.Join(" and ", screen.ReachedBehind))} reached {under.Name} behind the panel; its section lists " +
                        "each stop.";
                    if (screen.Darkened is not null)
                    {
                        line += " The background is darkened, which suggests it cannot be used, yet it could still be reached: review " +
                            "whether the panel should hide it from accessibility services and the keyboard (inference from the " +
                            "measurement and the stops).";
                    }
                }
                if (screen.OutsideTap is { } outsideTap)
                {
                    line += " " + outsideTap;
                }
            }
            else if (screen.Relation == AndroidScreenRelation.Tab && screen.Parent is { } beside)
            {
                line += (screen.StateOf is { } of ? $" It is a state of {of.Name}: the placement took it to be the same place with " +
                    $"\"{screen.StateTab}\" selected, so its panel is investigated as a state of that screen (inference from the placement). " +
                    "The tap that showed it was on " + $"{beside.Name}, in the same window: " :
                    $" It looks like another tab beside {beside.Name}, shown in the same window: ") +
                    $"{string.Join("; ", screen.RelationSignals)}. This is inferred." +
                    (screen.ReturnControl is not { } tab ? "" :
                        _edges.Any(edge => ReferenceEquals(edge.From, screen) && ReferenceEquals(edge.To, beside) &&
                            edge.Method == AndroidNavigationMethod.Touch && edge.Action == tab.Label) ?
                        $" Tapping \"{tab.Label}\", the tab selected before, showed {beside.Name} again (observation from the trees). " +
                            "The recorder returns this way, as a person would, not with Back, which would leave the screen the tabs are on." :
                        $" The recorder would return to {beside.Name} by tapping \"{tab.Label}\", the tab selected before, not with Back, " +
                            "which would leave the screen the tabs are on; that tap was not observed.");
            }
            if (screen.MatchedWithoutMoving)
            {
                line += $" It was found again showing other content in {(screen.MovingAreas.Count == 1 ? "its slide show or moving area" : "its slide shows or moving areas")}, " +
                    "matched with the nodes inside those areas left out (inference).";
            }
            if (screen.MatchedScrolled)
            {
                line += " It was found again with its mapped list scrolled or showing other items, matched with the nodes inside " +
                    "the list left out, because the list showed at least one item mapping saw there (inference).";
            }
            if (screen.MatchedUnseen)
            {
                line += " It was found again with nodes in its tree that Android reported as not visible to the user, such as the " +
                    "page of a tab not selected, unlike when first seen, or the other way round; it was matched with those nodes " +
                    "left out (inference).";
            }
            if (stays > 0)
            {
                line += $" {Count(stays, "action")} stayed on it.";
            }
            if (leads.Length > 0)
            {
                line += $" Leads to {string.Join(", ", leads.Select(to => to.Name))}.";
            }
            if (appearedOver.Length > 0)
            {
                line += $" {string.Join(" and ", appearedOver.Select(to => to.Name))} appeared over it without input.";
            }
            if (screen.MappingLeft is { } mappingLeft)
            {
                line += " " + mappingLeft;
            }
            if (screen.Restarts > 0)
            {
                line += " A window that appeared without input interrupted its testing, so it was investigated again from the start.";
            }
            if (screen.FoundBy is null && screen.Appeared is not null)
            {
                line += " No input method reached it; it appeared by itself.";
            }
            else if (ReferenceEquals(screen, Start) && Rehomed)
            {
                line += " No input method reached it; it was already open.";
            }
            else if (screen.Kind != AndroidScreenKind.OutsideApp && !ReferenceEquals(screen, Home))
            {
                line += " " + string.Join("; ", Activations.Select(method => $"{Word(method)}: {Word(Reach(screen, method))}")) + ".";
            }
            lines.Add(line);
            lines.AddRange(screen.SlideShowNotes);
            foreach (var slide in _slides.Where(slide => ReferenceEquals(slide.Parent, screen)))
            {
                var slideLine = $"{slide.Name}: a slide of {screen.Name}'s slide show {slide.ShowNumber}, shown in its area and " +
                    $"investigated as a child of {screen.Name}; {Word(slide.Progress)}" + (slide.Note is { } slideNote ? $" ({slideNote})." : ".");
                var slideStays = _edges.Where(edge => ReferenceEquals(edge.From, slide) && edge.StaysOnScreen && !Returns(edge.Method))
                    .Select(edge => edge.Action).Distinct().Count();
                var slideLeads = _edges.Where(edge => ReferenceEquals(edge.From, slide) && !edge.StaysOnScreen &&
                    edge.Method is not (AndroidNavigationMethod.Launcher or AndroidNavigationMethod.Tester or AndroidNavigationMethod.WithoutInput))
                    .Select(edge => edge.To).Distinct().ToArray();
                if (slideStays > 0)
                {
                    slideLine += $" {Count(slideStays, "action")} stayed on it.";
                }
                if (slideLeads.Length > 0)
                {
                    slideLine += $" Leads to {string.Join(", ", slideLeads.Select(to => to.Name))}.";
                }
                lines.Add(slideLine);
            }
        }
        foreach (var edge in _edges.Where(edge => edge.Unexpected))
        {
            lines.Add(ReferenceEquals(edge.To, edge.From) ?
                $"Back on {edge.From.Name} left the phone on it, not on {edge.Expected!.Name} as expected: " + (edge.WindowKept ?
                    "the window Back was sent in was still the app's active window after Back (observation from the trees), and " : "") +
                    $"the placement found {edge.From.Name} still shown after Back (inference from the placement)." :
                $"Back on {edge.From.Name} went to {edge.To.Name}, not {edge.Expected!.Name} as expected.");
        }
        foreach (var (from, arrived) in _reopenedAfterBack)
        {
            lines.Add($"Back on {from.Name} left the app, which Back does on the first screen of an app's task; the recorder opened the app " +
                $"again from its launcher entry, and it opened on {arrived.Name}" +
                (ReferenceEquals(arrived, Home) ? ", home." : $", not {Home.Name}."));
        }
        foreach (var screen in _screens.Where(screen => screen.Risky.Count > 0))
        {
            foreach (var (label, word, allowed, tapped, notSent) in screen.Risky.Values)
            {
                lines.Add($"\"{label}\" on {screen.Name} holds the risky word \"{word}\", so it was held back until nothing else was left " +
                    "to explore; " + (allowed switch
                    {
                        true when tapped => "it was then tapped with the tester's permission.",
                        true when notSent is not null => "the tester allowed the tap, but it was not sent: " + notSent,
                        true => "the tester allowed the tap, but it was not sent before the exploration ended.",
                        false => "the tester did not allow the tap, so it was not tapped.",
                        null => "the exploration ended before it reached that point, so the tester was not asked and it was not tapped."
                    }));
            }
        }
        foreach (var (from, way, arrived) in _wentOff)
        {
            lines.Add($"The recorder had no known way off {from?.Name ?? "a screen of the app not yet known"}; it {way}, and the phone " +
                $"was then on {arrived.Name}" + (ReferenceEquals(arrived, Home) ? ", home." : ", which has a known route from home.") +
                " The tester was not asked.");
        }
        foreach (var (from, problem) in _reopenFailures)
        {
            lines.Add($"Back on {from.Name} left the app, which Back does on the first screen of an app's task; the recorder could not " +
                $"open the app again from its launcher entry: {problem}");
        }
        foreach (var (dialog, onto, difference) in _closed)
        {
            var over = dialog.AppearedOver;
            lines.Add($"{dialog.Name} closed onto {onto.Name}" + (over is null ? "" : ReferenceEquals(onto, over) ?
                    ", the screen it appeared over" : $", not {over.Name}, the screen it appeared over") +
                ". Back was not sent there, because a dialog cannot be brought back on request." +
                (difference is null ? "" : $" {onto.Name} was not matched to {over!.Name}: {difference}."));
        }
        foreach (var (dialog, below, window, difference) in _held)
        {
            lines.Add($"When {dialog.Name} closed, the screen below it was matched to {below.Name} by Android window {window}, the " +
                $"window {below.Name} was last read from; its tree differed, so its content changed in that window: {difference}. " +
                "This is inferred from the window; the trees did not match.");
        }
        foreach (var from in _testerReturns)
        {
            lines.Add($"The recorder asked the tester to return the app to {Home.Name}" +
                (from is null ? "" : $" from {from.Name}") + ", and the tester did so; the recorder confirmed it.");
        }
        return lines;
    }

    /// <summary>
    /// The app's screens as a hierarchy, for the report: each in-app screen with the path to it from home and how it
    /// relates to the screen above it. Overlays sit under the screen they open over and tabs beside the tab selected
    /// before; a screen reached by an action is a child of the screen it was reached from, and a Back that returned
    /// there as expected confirms the link; several items of one screen that open the same screen make it an item
    /// screen of a list there. All of it is inferred from the actions, as each line says.
    /// </summary>
    public IReadOnlyList<string> Hierarchy()
    {
        AndroidScreenNode? Above(AndroidScreenNode screen) => screen.Parent ?? screen.FoundBy?.From ?? screen.AppearedOver;
        string Path(AndroidScreenNode screen)
        {
            var path = new List<string> { screen.Name };
            var seen = new HashSet<AndroidScreenNode> { screen };
            for (var at = Above(screen); at is not null && seen.Add(at); at = Above(at))
            {
                path.Insert(0, at.Name);
            }
            return string.Join(" > ", path);
        }
        var lines = new List<string>();
        foreach (var screen in _screens.Where(screen => screen.Kind != AndroidScreenKind.OutsideApp))
        {
            string relation;
            if (ReferenceEquals(screen, Home))
            {
                relation = "home, where exploration started";
            }
            else if (screen.Relation == AndroidScreenRelation.Overlay && screen.Parent is { } host && screen.SameAs is { } same)
            {
                relation = $"the same panel as {same.Name}, over {host.Name}, in its window";
            }
            else if (screen.Picker is { } picker && screen.Parent is { } chooser)
            {
                relation = $"{picker} over {chooser.Name}, {(screen.OwnWindow ? "in a window of its own" : "in its window")}, cancelled " +
                    "each time it opened";
            }
            else if (screen.Relation == AndroidScreenRelation.Overlay && screen.OwnWindow && screen.Parent is { } opener)
            {
                relation = $"an overlay over {opener.Name}, in a window of its own";
            }
            else if (screen.Relation == AndroidScreenRelation.Overlay && screen.Parent is { } under)
            {
                relation = $"a panel over {under.Name}, in its window";
            }
            else if (screen.StateOf is { } of)
            {
                relation = $"a state of {of.Name}, with \"{screen.StateTab}\" selected, in its window";
            }
            else if (screen.Relation == AndroidScreenRelation.Tab && screen.Parent is { } beside)
            {
                relation = $"a tab beside {beside.Name}, in its window";
            }
            else if (screen.FoundBy is { } by)
            {
                var from = by.From;
                var items = _edges.Where(edge => ReferenceEquals(edge.From, from) && ReferenceEquals(edge.To, screen) &&
                    Activations.Contains(edge.Method)).Select(edge => edge.Action).Distinct().Count();
                var back = _edges.Any(edge => ReferenceEquals(edge.From, screen) && edge.Method == AndroidNavigationMethod.Back &&
                    ReferenceEquals(edge.To, from) && ReferenceEquals(edge.Expected, from));
                relation = (screen.Kind == AndroidScreenKind.Dialog ? $"a dialog opened from {from.Name}" : $"a child of {from.Name}") +
                    (by.Method == AndroidNavigationMethod.Back ? " by Back" : "") +
                    (items > 1 ? $"; {items} different items there open it, so it is an item screen of a list on {from.Name}" : "") +
                    (back ? $"; Back on it returned to {from.Name}, as expected" : "");
            }
            else if (screen.AppearedOver is { } over)
            {
                relation = $"appeared without input over {over.Name}";
            }
            else
            {
                relation = "reached only by the launcher entry, Back or the tester, so its place is not known";
            }
            lines.Add($"{Path(screen)}: {relation}.");
            foreach (var slide in _slides.Where(slide => ReferenceEquals(slide.Parent, screen)))
            {
                lines.Add($"{Path(screen)} > slide show {slide.ShowNumber}, slide {slide.SlideNumber}: a slide of {screen.Name}'s slide " +
                    "show, in its area; every slide is a child of the screen it is shown on (inference from the picture).");
            }
        }
        return lines;
    }

    /// <summary>Notes that the tester put the app back on home when asked, from a screen when one is known.</summary>
    public void TesterReturned(AndroidScreenNode? from) => _testerReturns.Add(from);

    /// <summary>True for the recorder's own returns, by the launcher entry or the tester, which are not the app's actions.</summary>
    private static bool Returns(AndroidNavigationMethod method) =>
        method is AndroidNavigationMethod.Launcher or AndroidNavigationMethod.Tester;

    /// <summary>
    /// Holds back a target of a screen whose direct tap was skipped for a risky word, until the tester is asked whether to
    /// tap it (Decision 2). A target already held keeps its answer.
    /// </summary>
    public void Hold(AndroidScreenNode screen, int index, string label, string word) =>
        screen.Risky.TryAdd(index, (label, word, null, false, null));

    /// <summary>The held targets the tester has not been asked about, in the order their screens were found.</summary>
    public IReadOnlyList<(AndroidScreenNode Screen, int Index, string Label, string Word)> Unasked() =>
        [.. _screens.Where(screen => screen.Kind != AndroidScreenKind.OutsideApp)
            .SelectMany(screen => screen.Risky.Where(entry => entry.Value.Allowed is null).OrderBy(entry => entry.Key)
                .Select(entry => (screen, entry.Key, entry.Value.Label, entry.Value.Word)))];

    /// <summary>
    /// Keeps the tester's answer for a held target. An allowed one becomes a pending tap of its screen, which makes the screen
    /// a route target again, for a visit that sends only its pending taps.
    /// </summary>
    public void Answer(AndroidScreenNode screen, int index, bool allowed)
    {
        var held = screen.Risky[index];
        screen.Risky[index] = held with { Allowed = allowed };
        if (!allowed)
        {
            return;
        }
        screen.Pending = screen.Pending.Append(index).ToHashSet();
        if (screen.Progress == AndroidScreenProgress.Investigated)
        {
            screen.Progress = AndroidScreenProgress.PartlyInvestigated;
        }
    }

    /// <summary>Notes that the allowed tap of a held target was sent.</summary>
    public void TappedHeld(AndroidScreenNode screen, int index) =>
        screen.Risky[index] = screen.Risky[index] with { Tapped = true, NotSent = null };

    /// <summary>Notes that the allowed tap of a held target was refused on its visit, and why.</summary>
    public void HeldNotSent(AndroidScreenNode screen, int index, string reason) =>
        screen.Risky[index] = screen.Risky[index] with { NotSent = reason };

    /// <summary>Notes that Back on a screen left the app and the launcher entry then opened the app on a screen.</summary>
    public void ReopenedAfterBack(AndroidScreenNode from, AndroidScreenNode arrived) => _reopenedAfterBack.Add((from, arrived));

    /// <summary>
    /// Notes that the recorder had no known way off a place, null for one not yet known, and took the phone off it without
    /// the tester by the way given, such as its close control or a restart of the app (Decision 1 of the rule register).
    /// </summary>
    public void WentOff(AndroidScreenNode? from, string way, AndroidScreenNode arrived) => _wentOff.Add((from, way, arrived));
    private readonly List<(AndroidScreenNode? From, string Way, AndroidScreenNode Arrived)> _wentOff = [];
    private readonly List<(AndroidScreenNode From, AndroidScreenNode Arrived)> _reopenedAfterBack = [];
    private readonly List<AndroidScreenNode?> _testerReturns = [];
    private readonly List<(AndroidScreenNode From, string Problem)> _reopenFailures = [];
    private readonly List<(AndroidScreenNode Dialog, AndroidScreenNode Onto, string? Difference)> _closed = [];
    private readonly List<(AndroidScreenNode Dialog, AndroidScreenNode Below, int Window, string Difference)> _held = [];

    private AndroidScreenNode Add(AndroidScreenSignature signature, string label)
    {
        // A panel found again over another screen takes the number of the overlay it is, and a state its screen's, so neither
        // is counted.
        var screen = new AndroidScreenNode(_screens.Count(known => known.SameAs is null && known.StateOf is null) + 1, signature, label) { LastWindow = signature.WindowId };
        _screens.Add(screen);
        _byKey[signature.Key] = screen;
        return screen;
    }

    private HashSet<AndroidScreenNode> Reachable(AndroidNavigationMethod method)
    {
        var reached = new HashSet<AndroidScreenNode> { Home };
        var queue = new Queue<AndroidScreenNode>([Home]);
        while (queue.TryDequeue(out var at))
        {
            foreach (var slide in _slides.Where(slide => ReferenceEquals(slide.Parent, at) && reached.Add(slide)))
            {
                queue.Enqueue(slide);
            }
            foreach (var edge in _edges.Where(edge => ReferenceEquals(edge.From, at) &&
                (edge.Method == method || edge.Method == AndroidNavigationMethod.Back) && reached.Add(edge.To)))
            {
                queue.Enqueue(edge.To);
            }
        }
        return reached;
    }

    private static string Sentence(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private static string Count(int count, string noun) => $"{count} {noun}{(count == 1 ? "" : "s")}";

    private static string Word(AndroidNavigationMethod method) => method switch
    {
        AndroidNavigationMethod.Touch => "direct touch",
        AndroidNavigationMethod.TalkBack => "TalkBack",
        AndroidNavigationMethod.Keyboard => "keyboard",
        AndroidNavigationMethod.Back => "Back",
        AndroidNavigationMethod.Launcher => "the launcher entry",
        AndroidNavigationMethod.WithoutInput => "no input",
        _ => "the tester"
    };

    private static string Word(AndroidScreenProgress progress) => progress switch
    {
        AndroidScreenProgress.Investigated => "investigated",
        AndroidScreenProgress.PartlyInvestigated => "partly investigated",
        AndroidScreenProgress.NotInvestigated => "not yet investigated",
        _ => "not explored"
    };

    private static string Word(AndroidMethodReach reach) => reach switch
    {
        AndroidMethodReach.Reached => "reached",
        AndroidMethodReach.NotReached => "not reached",
        _ => "not tested"
    };
}
