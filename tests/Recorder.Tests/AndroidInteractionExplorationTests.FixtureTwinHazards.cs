using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

// Phase 2 of docs/architecture/android-exploration-pre-retest-plan.md (Rule A): switches that add to the test-side copy of the
// explore fixture the hazards the rule is built against. Each is off by default, so the copy's other tests are unchanged.
// Everything here is synthetic.
public sealed partial class AndroidInteractionExplorationTests
{
    /// <summary>
    /// The Rule A hazards the fixture's copy can add. Pictures: each place is drawn and published as the screen's picture.
    /// Readings: the stub placement model answers each question with its reading of the layers and drawing areas, as the
    /// real model does. SheetRaisedAtAsk: the tester's answer to the held taps takes long enough for the sheet to be raised
    /// by 200 pixels, so five more rows show and each held point holds another control (L54). DrawnShare: the sheet shows a
    /// risky-word control drawn with no node. BackdropNode: the drawer's backdrop is a node that takes taps over the whole
    /// window. DimmedProposals: on the drawer, the stub model also names home's controls it sees dimmed beside it.
    /// DrawerPanelHidden: the drawer's panel is drawn with no node, as a badly written app can leave it.
    /// </summary>
    private sealed record TwinHazards
    {
        public bool Pictures { get; init; }
        public bool Readings { get; init; }
        public bool SheetRaisedAtAsk { get; init; }
        public bool DrawnShare { get; init; }
        public bool BackdropNode { get; init; }
        public bool DimmedProposals { get; init; }

        /// <summary>The drawer's panel is drawn but has no node: its heading and rows hang from the window's root.</summary>
        public bool DrawerPanelHidden { get; init; }

        /// <summary>Whether home's sheet has a container of its own, as with either sheet hazard.</summary>
        public bool Sheet => SheetRaisedAtAsk || DrawnShare;
    }

    private sealed partial class FixtureTwin
    {
        private readonly TwinHazards _hazards;
        private bool _sheetRaised;
        private ulong _frame = 1;

        /// <summary>The number of taps sent before the tester was asked about the held taps, or null when not asked.</summary>
        public int? AskedAt { get; private set; }

        /// <summary>For each tap in <see cref="Taps"/>, the words of the control it reached, or null when it reached none.</summary>
        public List<string?> Reached { get; } = [];

        /// <summary>The placement questions the stub model answered.</summary>
        public int Readings { get; private set; }

        /// <summary>The words of every control drawn under the drawer's backdrop that a person sees dimmed beside the drawer.</summary>
        public static readonly string[] Dimmed = ["Search places", "Layers", "Your place", "Add favourite place", "Stop 1, Fixture Street",
            "Lines", "Share this stop", "Line 1", "Nearby"];

        private List<(string Words, AndroidNodeBounds Box, int Order)> HomeDrawn() =>
            _hazards.DrawnShare ? [("Share this stop", new(200, 410, 300, 450), 11)] : [];

        /// <summary>The model's further targets with the hazards on: the drawn control, and home's controls dimmed beside the drawer.</summary>
        private void AddHazardProposals(Place place, IReadOnlyList<AndroidTreeNode> nodes, List<AndroidVisionProposal> proposals,
            List<AndroidProposalTreeMatch> matches)
        {
            var drawer = Current is "drawer" or "drawer-lines";
            if (!drawer)
            {
                foreach (var drawn in place.Drawn)
                {
                    proposals.Add(Proposal(drawn.Words, new(drawn.Box.Left + 3, drawn.Box.Top + 2, drawn.Box.Right - 3, drawn.Box.Bottom - 2)));
                    matches.Add(NoMatch);
                }
                return;
            }
            if (!_hazards.DimmedProposals)
            {
                return;
            }
            // A person sees home's controls dimmed to the right of the drawer, and a model names them as it would any control.
            const int edge = 205;
            foreach (var node in nodes.Where(node => node.Clickable && node.ClassName != "android.view.TextureView" &&
                node.ViewId != "fixture:id/drawer_scrim" && Order(place, node) < 20 && node.Bounds.Right > edge + 10 && Words(node) is not null))
            {
                proposals.Add(Proposal(Words(node), new(Math.Max(node.Bounds.Left, edge) + 3, node.Bounds.Top + 2, node.Bounds.Right - 3,
                    node.Bounds.Bottom - 2)));
                matches.Add(Match(node));
            }
            foreach (var drawn in place.Drawn.Where(drawn => drawn.Box.Right > edge + 10))
            {
                proposals.Add(Proposal(drawn.Words, new(Math.Max(drawn.Box.Left, edge) + 3, drawn.Box.Top + 2, drawn.Box.Right - 3,
                    drawn.Box.Bottom - 2)));
                matches.Add(NoMatch);
            }
        }

        /// <summary>
        /// Raises home's sheet by 200 pixels, as a person's drag or the app would: its rows move up, five more rows show
        /// below them, and the point each row was at now holds another row or a covered button.
        /// </summary>
        private void RaiseSheet()
        {
            if (_sheetRaised)
            {
                return;
            }
            _sheetRaised = true;
            static AndroidNodeBounds Up(AndroidNodeBounds box) => box with { Top = box.Top - 200, Bottom = box.Bottom - 200 };
            foreach (var name in new[] { "home", "card", "drawer" })
            {
                var place = _places[name];
                var sheet = place.Nodes.FirstOrDefault(node => node.ViewId == "fixture:id/sheet");
                var nodes = place.Nodes.Select(node => node.ViewId switch
                {
                    "fixture:id/sheet" => node with { Bounds = node.Bounds with { Top = node.Bounds.Top - 200 } },
                    "fixture:id/sheet_row" => node with { Bounds = Up(node.Bounds) },
                    _ => node,
                }).ToList();
                for (var row = 2; row <= 6; row++)
                {
                    var words = $"Stop {row}, Fixture Street";
                    nodes.Add(Node(900 + row, new(0, 250 + (row - 2) * 40, 300, 290 + (row - 2) * 40)) with
                    {
                        WindowId = HomeWindow, Text = words, Clickable = true, ViewId = "fixture:id/sheet_row", ClassName = "android.widget.Button",
                        Parent = sheet?.Index ?? 0, DrawingOrder = 10, ImportantForAccessibility = true
                    });
                    if (name != "drawer")
                    {
                        place.Opens[words] = "stop";
                    }
                }
                _places[name] = place with { Nodes = [.. nodes], Drawn = [.. place.Drawn.Select(drawn => drawn with { Box = Up(drawn.Box) })] };
            }
            Show(Current);
        }

        /// <summary>
        /// Draws a place as its picture: a textured map under home, each control with a pattern of its own made from its
        /// words, panels flat, all in drawing order; the drawer's backdrop darkens everything under the drawer.
        /// </summary>
        private void PublishPicture(string name)
        {
            var place = _places[name];
            var rgb = new byte[300 * 500 * 3];
            if (name == "launcher")
            {
                Colour(rgb, Viewport, 20, 30, 80);
            }
            else if (place.Window == HomeWindow)
            {
                for (var y = 0; y < 500; y++)
                {
                    for (var x = 0; x < 300; x++)
                    {
                        var at = (y * 300 + x) * 3;
                        rgb[at] = (byte)(80 + (x / 16 + y / 16) % 2 * 30 + (x * 7 + y * 13) % 20);
                        rgb[at + 1] = (byte)(150 + x * y % 30);
                        rgb[at + 2] = 90;
                    }
                }
            }
            else
            {
                Colour(rgb, Viewport, 250, 250, 250);
            }
            var items = place.Nodes.Where(node => node.ClassName != "android.view.TextureView")
                .Select(node => (Order: Order(place, node), Node: (AndroidTreeNode?)node, Words: Words(node), Box: node.Bounds))
                .Concat(place.Drawn.Select(drawn => (drawn.Order, Node: (AndroidTreeNode?)null, Words: (string?)drawn.Words, drawn.Box)))
                // The drawer's panel is drawn whether or not it has a node.
                .Concat((place.Outside is not null && place.Panel is { } drawerPanel ? new[] { drawerPanel } : [])
                    .Select(box => (Order: 29, Node: (AndroidTreeNode?)null, Words: (string?)null, Box: box)))
                .OrderBy(item => item.Order).ToArray();
            var darkened = place.Outside is null;
            foreach (var item in items)
            {
                if (!darkened && item.Order >= 29)
                {
                    Darken(rgb);
                    darkened = true;
                }
                if (item.Node?.ViewId == "fixture:id/drawer_scrim")
                {
                    continue;
                }
                var box = new AndroidNodeBounds(Math.Max(0, item.Box.Left), Math.Max(0, item.Box.Top), Math.Min(300, item.Box.Right),
                    Math.Min(500, item.Box.Bottom));
                if (box.Left >= box.Right || box.Top >= box.Bottom)
                {
                    continue;
                }
                if (item.Words is null)
                {
                    Colour(rgb, box, 236, 236, 240);
                    continue;
                }
                Pattern(rgb, box, item.Words);
            }
            _rig.Preview.Publish(1, ++_frame, 300, 500, rgb, Started - 40_000_000);
        }

        private static void Darken(byte[] rgb)
        {
            for (var at = 0; at < rgb.Length; at++)
            {
                rgb[at] = (byte)(rgb[at] * 2 / 5);
            }
        }

        /// <summary>
        /// A control's own pattern, so a picture of it can be told from others as its drawn words would let it be: each
        /// letter of its words, in turn across the box, is a column 4 pixels wide whose brightness comes from the letter,
        /// with stripes across it, in a tint from the words. Picture relocation compares brightness, so two controls with
        /// different words differ in brightness, not only in colour.
        /// </summary>
        private static void Pattern(byte[] rgb, AndroidNodeBounds box, string words)
        {
            var hash = words.Aggregate(17, (sum, letter) => unchecked(sum * 31 + letter)) & 0x7fffffff;
            for (var y = box.Top; y < box.Bottom; y++)
            {
                for (var x = box.Left; x < box.Right; x++)
                {
                    var letter = words[(x - box.Left) / 4 % words.Length];
                    var band = (y - box.Top) / (2 + hash % 3) % 2;
                    var level = 50 + letter * 37 % 150 + band * 30;
                    var at = (y * 300 + x) * 3;
                    rgb[at] = (byte)Math.Clamp(level + hash % 31 - 15, 0, 255);
                    rgb[at + 1] = (byte)Math.Clamp(level + (hash >> 5) % 31 - 15, 0, 255);
                    rgb[at + 2] = (byte)Math.Clamp(level + (hash >> 10) % 31 - 15, 0, 255);
                }
            }
        }

        /// <summary>The state a place shows to the stub model: a tab state or the card or drawer over one is the same place.</summary>
        private string StateKey => Current switch
        {
            "lines" => "home",
            "card-lines" => "card",
            "drawer-lines" => "drawer",
            var other => other,
        };

        /// <summary>A box in thousandths of the app's picture, from phone pixels.</summary>
        private static string Thousandths(int left, int top, int right, int bottom) =>
            $"[{Math.Clamp(left * 10 / 3, 0, 1000)},{Math.Clamp(top * 2, 0, 1000)},{Math.Clamp(right * 10 / 3, 0, 1000)},{Math.Clamp(bottom * 2, 0, 1000)}]";

        private static string Layer(string kind, string name, string box, string modal) =>
            $$"""{"kind":"{{kind}}","name":"{{name}}","box":{{box}},"modal":"{{modal}}"}""";

        /// <summary>Home's own layers as the model reads them, top first: the search bar, the map's buttons, the sheet and the tabs.</summary>
        private List<string> HomeLayers(bool lines)
        {
            var sheet = lines ? Thousandths(0, 330, 300, 370) :
                _sheetRaised ? Thousandths(0, 130, 300, 450) : Thousandths(0, 330, 300, _hazards.Sheet ? 450 : 410);
            var bar = Layer("other", "Search bar", Thousandths(10, 10 + _top, 290, 50 + _top), "not_modal");
            var buttons = Layer("other", "Map buttons", Thousandths(250, 150 + _top, 290, 240 + _top), "not_modal");
            var sheetLayer = Layer("sheet", lines ? "Lines" : "Nearby stops", sheet, "not_modal");
            var tabs = Layer("other", "Tabs", Thousandths(0, 450, 300, 500), "not_modal");
            // A raised sheet is drawn over the map's buttons.
            return _sheetRaised && !lines ? [bar, sheetLayer, buttons, tabs] : [bar, buttons, sheetLayer, tabs];
        }

        /// <summary>The stub model's reading of the place now shown: its layers, top first, and its drawing areas.</summary>
        private (string Layers, string Areas) Reading()
        {
            const string map = """[{"name":"Map","box":[0,0,1000,1000],"layer":0,"map":"map"}]""";
            var lines = Current is "lines" or "card-lines" or "drawer-lines";
            switch (StateKey)
            {
                case "home":
                    return ("[" + string.Join(",", HomeLayers(lines)) + "]", map);
                case "card":
                    var panel = _places[Current].Panel!;
                    return ("[" + string.Join(",", [Layer("card", "Map layers", Thousandths(panel.Left, panel.Top, panel.Right, panel.Bottom), "not_modal"),
                        .. HomeLayers(lines)]) + "]", map);
                case "drawer":
                    return ("[" + string.Join(",", [Layer("drawer", "Fixture menu", Thousandths(0, 0, 200, 500), "modal"),
                        Layer("backdrop", "Dimmed backdrop", "[0,0,1000,1000]", "modal"), .. HomeLayers(lines)]) + "]", map);
                case "prompt":
                    return ("[" + Layer("dialog", "Create your account", "[0,0,1000,1000]", "modal") + "]", "[]");
                default:
                    return ("[]", "[]");
            }
        }

        private static string ReadingAnswer(string answer, int place, int over, string newKind, string layers, string areas) =>
            $$"""{"answer":"{{answer}}","place":{{place}},"over":{{over}},"new_kind":"{{newKind}}","overlays_open":[],"state":[],"differs":"","runner_up":0,"confidence":"high","evidence":"Scripted for the test.","waiting":"none","indicator":"","indicator_box":[],"layers":{{layers}},"drawing_areas":{{areas}}}""";

        /// <summary>
        /// The stub placement model: each state is answered new until the host has numbered it, then known by that number,
        /// as <see cref="ModelKnowsStates"/> does; the card, the drawer and the prompt are overlays over home. Every answer
        /// carries the model's reading of the place shown.
        /// </summary>
        private void Read(AndroidInteractionExploration service)
        {
            var numbers = new Dictionary<string, int>();
            string? lastNew = null;
            service.PlaceScreensWith((question, _) =>
            {
                Readings++;
                var fresh = question.Numbers.Where(number => !numbers.ContainsValue(number)).ToArray();
                if (lastNew is not null && fresh.Length == 1)
                {
                    numbers[lastNew] = fresh[0];
                    lastNew = null;
                }
                var (layers, areas) = Reading();
                string content;
                if (Current == "launcher")
                {
                    content = ReadingAnswer("other_app", 0, 0, "none", "[]", "[]");
                }
                else if (numbers.TryGetValue(StateKey, out var known) && question.Numbers.Contains(known))
                {
                    content = ReadingAnswer("known", known, 0, "none", layers, areas);
                }
                else
                {
                    lastNew = StateKey;
                    var overlay = StateKey is "card" or "drawer" or "prompt";
                    var over = overlay && numbers.TryGetValue("home", out var home) && question.Numbers.Contains(home) ? home : 0;
                    content = ReadingAnswer("new", 0, over, overlay ? "overlay" : "screen", layers, areas);
                }
                var (answer, problem) = AndroidPlacementModelAnswer.Parse(content, question.Numbers, layers: true);
                return Task.FromResult(new AndroidPlacementModelReply(problem, "stub model") { Answer = answer, Content = content });
            });
        }
    }
}
