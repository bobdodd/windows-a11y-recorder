using System.Globalization;
using System.Text;
using Recorder.Contracts;
using Area = (int Left, int Top, int Right, int Bottom);

namespace Recorder.Collectors.Android;

/// <summary>
/// The model's reading of a place at one decision (phase 1, step 1 of
/// docs/architecture/android-exploration-pre-retest-plan.md): the layers it sees drawn over other content, the place's
/// own parts as well as what was opened, top first, and the areas the app draws itself, each marked map or not, as the
/// placement answer gave them, with the app's rows of the phone so that its boxes are in phone pixels. It is the record
/// a later input is placed from: what is on top at a point is the model's reading of the picture, never the tree's
/// alone. Which controls a layer covers is worked out from the boxes, not asked for. All of it is model inference.
/// </summary>
public sealed record AndroidPlaceReading(IReadOnlyList<AndroidPlacementModelAnswer.Layer> Layers,
    IReadOnlyList<AndroidPlacementModelAnswer.DrawingArea> DrawingAreas, int Top, int Bottom, int Width)
{
    /// <summary>
    /// What is on top at a point of the phone, as the model read the picture: the top layer there, or null for the
    /// content under every layer; the drawing area there on that layer, or null for none; and whether the point is
    /// outside the app's rows, on Android's own bars, where the model read nothing.
    /// </summary>
    public sealed record Hit(AndroidPlacementModelAnswer.Layer? Layer, AndroidPlacementModelAnswer.DrawingArea? Area, bool Outside)
    {
        /// <summary>Whether the point is on the content under every layer, with no layer over it and nothing drawn there.</summary>
        public bool Plain => !Outside && Layer is null && Area is null;

        /// <summary>Whether the point is on an area the model read as a map. A map is not tapped or dragged for now.</summary>
        public bool OnMap => Area?.Map == "map";
    }

    /// <summary>
    /// The reading of a placement answer, with the app's rows from Android's window list, or null when the answer carries
    /// no reading (the question in the order before caching) or the windows do not give the app's rows.
    /// </summary>
    public static AndroidPlaceReading? Of(AndroidPlacementModelAnswer answer, IReadOnlyList<AndroidAccessibilityWindow> windows)
    {
        ArgumentNullException.ThrowIfNull(windows);
        return AndroidPictureArea.AppRows(windows) is var (top, bottom, width, _) ? Of(answer, (top, bottom, width)) : null;
    }

    /// <summary>The reading of a placement answer over the app's rows, or null when the answer carries no reading.</summary>
    public static AndroidPlaceReading? Of(AndroidPlacementModelAnswer answer, (int Top, int Bottom, int Width) rows)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Layers is { } layers && answer.DrawingAreas is { } areas ? new(layers, areas, rows.Top, rows.Bottom, rows.Width) : null;
    }

    /// <summary>A box in thousandths of picture 0, the app's part of the phone, in phone pixels.</summary>
    public Area PhoneBox(IReadOnlyList<int> box)
    {
        ArgumentNullException.ThrowIfNull(box);
        var height = Bottom - Top;
        return ((int)Math.Round(box[0] * (double)Width / 1000), Top + (int)Math.Round(box[1] * (double)height / 1000),
            (int)Math.Round(box[2] * (double)Width / 1000), Top + (int)Math.Round(box[3] * (double)height / 1000));
    }

    /// <summary>
    /// What is on top at a point in phone pixels: the first layer, top first, whose box holds it, and the first drawing area
    /// on that layer whose box holds it; with no layer there, the first drawing area on the content under every layer there.
    /// </summary>
    public Hit At(int x, int y)
    {
        if (y < Top || y >= Bottom || x < 0 || x >= Width)
        {
            return new(null, null, Outside: true);
        }
        var layer = Layers.Select((entry, at) => (entry, at)).FirstOrDefault(item => Holds(PhoneBox(item.entry.Box), x, y));
        var on = layer.entry is null ? 0 : layer.at + 1;
        var area = DrawingAreas.FirstOrDefault(entry => entry.On == on && Holds(PhoneBox(entry.Box), x, y));
        return new(layer.entry, area, Outside: false);
    }

    /// <summary>The layers whose boxes overlap a box in phone pixels, top first: those that may cover what is in it.</summary>
    public IReadOnlyList<AndroidPlacementModelAnswer.Layer> Over(Area box) =>
        [.. Layers.Where(layer => PhoneBox(layer.Box) is var (left, top, right, bottom) &&
            left < box.Right && box.Left < right && top < box.Bottom && box.Top < bottom)];

    /// <summary>The reading in words, for the decision's line in the recording, with boxes in phone pixels.</summary>
    public string Line
    {
        get
        {
            if (Layers.Count == 0 && DrawingAreas.Count == 0)
            {
                return "the model read no layer and no drawing area";
            }
            var text = new StringBuilder("the model read ");
            text.Append(Layers.Count == 0 ? "no layer" :
                string.Create(CultureInfo.InvariantCulture, $"{Layers.Count} layer{(Layers.Count == 1 ? "" : "s")}, top first: ") +
                string.Join("; ", Layers.Select(layer => $"{layer.Kind} \"{layer.Name}\" {Words(PhoneBox(layer.Box))}, " +
                    (layer.Modal switch { "modal" => "modal", "not_modal" => "not modal", _ => "modal or not unclear" }))));
            text.Append("; ").Append(DrawingAreas.Count == 0 ? "no drawing area" :
                string.Create(CultureInfo.InvariantCulture, $"{DrawingAreas.Count} drawing area{(DrawingAreas.Count == 1 ? "" : "s")}: ") +
                string.Join("; ", DrawingAreas.Select(area => $"\"{area.Name}\" {Words(PhoneBox(area.Box))} " +
                    (area.On == 0 ? "on the content under every layer" : string.Create(CultureInfo.InvariantCulture, $"on layer {area.On}")) + ", " +
                    (area.Map switch { "map" => "a map", "not_map" => "not a map", _ => "a map or not unclear" }))));
            return text.ToString();
        }
    }

    private static bool Holds(Area box, int x, int y) => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom;

    private static string Words(Area box) => string.Create(CultureInfo.InvariantCulture, $"[{box.Left},{box.Top},{box.Right},{box.Bottom}]");
}
