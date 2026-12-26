using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Phase 1, step 2 of docs/architecture/android-exploration-pre-retest-plan.md: picture relocation finds a box from an
/// earlier picture in the current one by its look, and answers found here, not unique or not found. Every picture here
/// is synthetic and at a phone's own size: a textured map above a sheet of rows, each row an icon, words drawn as
/// glyphs, a chevron and a divider, as rows of one design are drawn on real apps.
/// </summary>
public sealed class AndroidPictureRelocationTests
{
    private const int Width = 1080;
    private const int Height = 2400;
    private const int RowHeight = 140;
    private static readonly AndroidNodeBounds App = new(0, 80, Width, 2320);
    private static readonly AndroidRelocationSettings Settings = new();

    private sealed class Picture
    {
        public readonly byte[] Rgb = new byte[Width * Height * 3];

        public Picture Fill(AndroidNodeBounds box, byte r, byte g, byte b)
        {
            for (var y = Math.Max(0, box.Top); y < Math.Min(Height, box.Bottom); y++)
            {
                for (var x = Math.Max(0, box.Left); x < Math.Min(Width, box.Right); x++)
                {
                    var at = (y * Width + x) * 3;
                    (Rgb[at], Rgb[at + 1], Rgb[at + 2]) = (r, g, b);
                }
            }
            return this;
        }

        // A map-like texture: blocks of varied grey with lighter roads, the same for the same seed.
        public Picture Map(AndroidNodeBounds box, int seed)
        {
            var random = new Random(seed);
            for (var y = box.Top; y < box.Bottom; y += 24)
            {
                for (var x = box.Left; x < box.Right; x += 24)
                {
                    var shade = (byte)random.Next(150, 215);
                    Fill(new(x, y, Math.Min(box.Right, x + 24), Math.Min(box.Bottom, y + 24)), shade, shade, (byte)(shade - 20));
                }
            }
            for (var road = 0; road < 6; road++)
            {
                var y = random.Next(box.Top, box.Bottom - 12);
                Fill(new(box.Left, y, box.Right, y + 12), 245, 240, 220);
            }
            return this;
        }

        // Words drawn as glyphs: each character a fixed 5 by 7 pattern of its own, so one character changes the look.
        public Picture Words(int left, int top, string words, int scale = 5)
        {
            for (var i = 0; i < words.Length; i++)
            {
                if (words[i] == ' ')
                {
                    continue;
                }
                var bits = words[i] * 0x9E3779B97F4A7C15UL;
                for (var bit = 0; bit < 35; bit++)
                {
                    if ((bits >> (bit + 12) & 1) == 1)
                    {
                        var x = left + i * 6 * scale + bit % 5 * scale;
                        var y = top + bit / 5 * scale;
                        Fill(new(x, y, x + scale, y + scale), 40, 40, 40);
                    }
                }
            }
            return this;
        }

        // A row: its words, and after a "|" a second, smaller line near the row's foot, as arrival times are shown.
        public Picture Row(int top, string words)
        {
            var lines = words.Split('|');
            Fill(new(0, top, Width, top + RowHeight), 255, 255, 255);
            Fill(new(40, top + 30, 120, top + 110), 30, 110, 200);
            Fill(new(60, top + 50, 100, top + 90), 255, 255, 255);
            Words(160, top + 30, lines[0]);
            if (lines.Length > 1)
            {
                Words(160, top + 100, lines[1], 4);
            }
            Fill(new(990, top + 55, 1010, top + 85), 120, 120, 120);
            Fill(new(0, top + RowHeight - 2, Width, top + RowHeight), 220, 220, 220);
            return this;
        }

        // A sheet over the map from sheetTop down, holding the rows in order.
        public Picture Sheet(int sheetTop, params string[] rows)
        {
            Fill(new(0, sheetTop, Width, App.Bottom), 255, 255, 255);
            Fill(new(480, sheetTop + 20, 600, sheetTop + 32), 200, 200, 200);
            for (var i = 0; i < rows.Length && sheetTop + 60 + i * RowHeight < App.Bottom; i++)
            {
                Row(sheetTop + 60 + i * RowHeight, rows[i]);
            }
            return this;
        }

        // A dimming backdrop: every pixel of the box darkened to the given share, as a modal scrim draws it.
        public Picture Dim(AndroidNodeBounds box, double share)
        {
            for (var y = box.Top; y < box.Bottom; y++)
            {
                for (var x = box.Left; x < box.Right; x++)
                {
                    var at = (y * Width + x) * 3;
                    for (var c = 0; c < 3; c++)
                    {
                        Rgb[at + c] = (byte)(Rgb[at + c] * share);
                    }
                }
            }
            return this;
        }

        public Picture CopyFrom(Picture other, AndroidNodeBounds from, int toLeft, int toTop)
        {
            for (var y = from.Top; y < from.Bottom; y++)
            {
                Array.Copy(other.Rgb, (y * Width + from.Left) * 3, Rgb, ((toTop + y - from.Top) * Width + toLeft) * 3,
                    (from.Right - from.Left) * 3);
            }
            return this;
        }

        public AndroidLivePreviewFrame Frame(ulong sequence = 1) => new(sequence, Width, Height, Rgb);
    }

    private static readonly string[] Stops = ["Stop 51 Rue Sherbrooke", "Stop 52 Rue Sherbrooke", "Stop 53 Rue Sherbrooke",
        "Stop 54 Rue Sherbrooke", "Stop 55 Rue Sherbrooke", "Stop 56 Rue Sherbrooke", "Stop 57 Rue Sherbrooke"];

    private static Picture Screen(int sheetTop, params string[] rows) =>
        new Picture().Fill(new(0, 0, Width, Height), 0, 0, 0).Map(new(0, App.Top, Width, App.Bottom), 7).Sheet(sheetTop, rows);

    private static AndroidNodeBounds RowBox(int sheetTop, int index) =>
        new(0, sheetTop + 60 + index * RowHeight, Width, sheetTop + 60 + (index + 1) * RowHeight);

    private static AndroidRelocation Find(Picture before, AndroidNodeBounds box, Picture after,
        IReadOnlyList<AndroidNodeBounds>? leaveOut = null) =>
        AndroidPictureRelocation.Find(before.Frame(), box, after.Frame(2), App, leaveOut ?? [], Settings);

    [Fact]
    public void AControlOnAnUnchangedScreenIsFoundWhereItWas()
    {
        var screen = Screen(1400, Stops);
        var found = Find(screen, RowBox(1400, 1), screen);

        Assert.Equal(AndroidRelocationOutcome.Found, found.Outcome);
        Assert.Equal(RowBox(1400, 1), found.Box);
        Assert.True(found.Score > 0.99, found.Reason);
    }

    [Fact]
    public void AFlatControlShownAsItWasWhereItWasIsUnchangedThoughItCannotBeFoundElsewhere()
    {
        // Rule A, part A1: a box with too little detail to be found is still known not to have moved when its place looks
        // the same; once the sheet moves, its place looks different.
        var flat = new AndroidNodeBounds(100, 600, 500, 700);
        var screen = new Picture().Fill(new(0, 0, Width, Height), 240, 240, 240);
        Assert.Equal(AndroidRelocationOutcome.NotUnique, Find(screen, flat, screen).Outcome);
        Assert.True(AndroidPictureRelocation.Unchanged(screen.Frame(), flat, screen.Frame(2), App, Settings));
        Assert.True(AndroidPictureRelocation.Unchanged(Screen(1400, Stops).Frame(), RowBox(1400, 1), Screen(1400, Stops).Frame(2), App, Settings));
        Assert.False(AndroidPictureRelocation.Unchanged(Screen(1400, Stops).Frame(), RowBox(1400, 1), Screen(1000, Stops).Frame(2), App, Settings));
    }

    [Fact]
    public void AControlUnderANewlyDimmedBackdropIsNotUnchanged()
    {
        // Its look is the same but darker: the shade setting tells it has changed.
        var dim = Screen(1400, Stops);
        for (var at = 0; at < dim.Rgb.Length; at++)
        {
            dim.Rgb[at] = (byte)(dim.Rgb[at] * 2 / 5);
        }
        Assert.False(AndroidPictureRelocation.Unchanged(Screen(1400, Stops).Frame(), RowBox(1400, 1), dim.Frame(2), App, Settings));
    }

    [Fact]
    public void AControlMovedWithinASheetIsFoundAtItsNewPlace()
    {
        var found = Find(Screen(1400, Stops), RowBox(1400, 1), Screen(1000, Stops));

        Assert.Equal(AndroidRelocationOutcome.Found, found.Outcome);
        Assert.Equal(RowBox(1000, 1), found.Box);
        Assert.True(found.Score > 0.95, found.Reason);
    }

    [Fact]
    public void OneOfSeveralLookAlikeRowsIsFoundByTheWordsDrawnInIt()
    {
        // The list scrolled by less than a row: every row now sits partly where a neighbour of the same design was, and
        // the rows differ only in one character of their words.
        var found = Find(Screen(1400, Stops), RowBox(1400, 2), Screen(1330, Stops));

        Assert.Equal(AndroidRelocationOutcome.Found, found.Outcome);
        Assert.Equal(RowBox(1330, 2), found.Box);
    }

    [Fact]
    public void ARowWhoseNeighboursWordsChangedIsStillFound()
    {
        // Live words such as arrival times change in the rows beside the box, inside its margin; the box itself decides.
        string[] before = ["Stop 51 Rue Sherbrooke|Line 24 in 3 min", "Stop 52 Rue Sherbrooke", "Stop 53 Rue Sherbrooke"];
        string[] after = ["Stop 51 Rue Sherbrooke|Line 24 in 2 min", "Stop 52 Rue Sherbrooke", "Stop 53 Rue Sherbrooke"];

        var found = Find(Screen(1400, before), RowBox(1400, 1), Screen(1400, after));

        Assert.Equal(AndroidRelocationOutcome.Found, found.Outcome);
        Assert.Equal(RowBox(1400, 1), found.Box);
    }

    [Fact]
    public void TwinRowsAreToldApartByTheirNeighbours()
    {
        // The box alone matches both copies; only the second lines of the rows above them, inside the margin, differ.
        string[] rows = ["Stop 52 Rue Sherbrooke|Line 24 in 3 min", "Stop 51 Rue Sherbrooke", "Stop 53 Rue Sherbrooke",
            "Stop 54 Rue Sherbrooke|Line 105 in 7 min", "Stop 51 Rue Sherbrooke", "Stop 55 Rue Sherbrooke"];

        var found = Find(Screen(1400, rows), RowBox(1400, 4), Screen(1330, rows));

        Assert.Equal(AndroidRelocationOutcome.Found, found.Outcome);
        Assert.Equal(RowBox(1330, 4), found.Box);
    }

    [Fact]
    public void RowsThatLookTheSameWithTheSameWordsAreNotUnique()
    {
        // Each copy has the same neighbours above and below it, so the margin around the box cannot tell them apart.
        string[] rows = ["Stop 52 Rue Sherbrooke", "Stop 51 Rue Sherbrooke", "Stop 53 Rue Sherbrooke", "Stop 52 Rue Sherbrooke",
            "Stop 51 Rue Sherbrooke", "Stop 53 Rue Sherbrooke"];
        var screen = Screen(1400, rows);
        var found = Find(screen, RowBox(1400, 1), screen);

        Assert.Equal(AndroidRelocationOutcome.NotUnique, found.Outcome);
        Assert.Null(found.Box);
        Assert.Equal(2, found.Best.Count);
        Assert.Contains(found.Best, place => place.Box == RowBox(1400, 1));
        Assert.Contains(found.Best, place => place.Box == RowBox(1400, 4));
    }

    [Fact]
    public void AControlCoveredByAPanelIsNotFound()
    {
        var after = Screen(1400, Stops);
        after.Fill(new(60, 1500, 1020, 2000), 250, 250, 250).Words(120, 1560, "Map layers").Words(120, 1700, "Transit")
            .Words(120, 1800, "Satellite");

        var found = Find(Screen(1400, Stops), RowBox(1400, 1), after);

        Assert.Equal(AndroidRelocationOutcome.NotFound, found.Outcome);
        Assert.Null(found.Box);
    }

    [Fact]
    public void AControlUnderADimmingBackdropIsNotFoundAsItWasShown()
    {
        // A scrim keeps the control's shape, and correlation alone ignores brightness, so the shade must be compared too.
        var after = Screen(1400, Stops).Dim(App, 0.45);
        after.Fill(new(0, App.Top, 600, App.Bottom), 250, 250, 250).Words(60, 300, "Main menu");

        var found = Find(Screen(1400, Stops), new(700, 1460, Width, 1600), after);

        Assert.Equal(AndroidRelocationOutcome.NotFound, found.Outcome);
        Assert.Null(found.Box);
        Assert.Contains("darker", found.Reason);
    }

    [Fact]
    public void AControlUnderALightDimmingBackdropIsNotFound()
    {
        // A light scrim darkens every tile a little, each by less than the tile setting; the whole box's shade gives it away.
        var after = Screen(1400, Stops).Dim(App, 0.93);

        var found = Find(Screen(1400, Stops), RowBox(1400, 1), after);

        Assert.Equal(AndroidRelocationOutcome.NotFound, found.Outcome);
        Assert.Contains("darker", found.Reason);
    }

    [Fact]
    public void ASheetHeaderIsFoundWhenTheMapBehindItsRoundedCornersChanged()
    {
        // A sheet moved over a map: its header's corners are see-through, so a few tiles of the box show other map.
        Picture WithHeader(int top, int seed)
        {
            const int radius = 48;
            // A street map of flat land with white streets, the streets placed by the seed, as a map that panned shows.
            var picture = new Picture().Fill(new(0, 0, Width, Height), 0, 0, 0).Fill(App, 237, 234, 226);
            var random = new Random(seed);
            for (var street = 0; street < 40; street++)
            {
                var at = random.Next(0, Width);
                picture.Fill(street % 2 == 0 ? new(at, App.Top, at + 14, App.Bottom) : new(0, at * 2, Width, at * 2 + 14),
                    255, 255, 255);
            }
            picture.Fill(new(0, top + radius, Width, App.Bottom), 255, 255, 255)
                .Fill(new(radius, top, Width - radius, top + radius), 255, 255, 255);
            foreach (var centre in new[] { radius, Width - radius })
            {
                for (var y = top; y < top + radius; y++)
                {
                    for (var x = centre - radius; x < centre + radius; x++)
                    {
                        if ((x - centre) * (x - centre) + (y - top - radius) * (y - top - radius) <= radius * radius)
                        {
                            picture.Fill(new(x, y, x + 1, y + 1), 255, 255, 255);
                        }
                    }
                }
            }
            return picture.Words(60, top + 50, "Nearby stops");
        }

        var found = Find(WithHeader(1400, 7), new(0, 1400, Width, 1540), WithHeader(1000, 8));

        Assert.True(found.Outcome == AndroidRelocationOutcome.Found, found.Reason);
        Assert.Equal(new AndroidNodeBounds(0, 1000, Width, 1140), found.Box);
    }

    [Fact]
    public void AControlNoLongerShownIsNotFound()
    {
        var after = Screen(1400, "Line 24 Sherbrooke", "Line 105 Sherbrooke", "Line 165 Cote des Neiges", "Line 51 Edouard Montpetit");

        var found = Find(Screen(1400, Stops), RowBox(1400, 2), after);

        Assert.Equal(AndroidRelocationOutcome.NotFound, found.Outcome);
        Assert.Null(found.Box);
    }

    [Fact]
    public void AControlScrolledPartlyOutOfTheAppsPartOfTheScreenIsNotFound()
    {
        // Row 0 is now drawn from 40 pixels above the app's part of the screen, so it is not wholly shown.
        var before = Screen(1400, Stops);
        var after = Screen(App.Top - 100, Stops);

        var found = Find(before, RowBox(1400, 0), after);

        Assert.Equal(AndroidRelocationOutcome.NotFound, found.Outcome);
    }

    [Fact]
    public void ACopyInsideAnAreaLeftOutIsNotTakenAsASecondPlace()
    {
        // A speech box drawn over the map shows the same row with its neighbours; the speech box is left out, so the row
        // is still unique.
        var screen = Screen(1400, Stops);
        var after = Screen(1400, Stops);
        var speech = new AndroidNodeBounds(0, 300, Width, 600);
        var row = RowBox(1400, 1);
        after.CopyFrom(screen, row with { Top = row.Top - 60, Bottom = row.Bottom + 60 }, 0, 320);

        Assert.Equal(AndroidRelocationOutcome.NotUnique, Find(screen, RowBox(1400, 1), after).Outcome);
        var found = Find(screen, RowBox(1400, 1), after, [speech]);
        Assert.Equal(AndroidRelocationOutcome.Found, found.Outcome);
        Assert.Equal(RowBox(1400, 1), found.Box);
    }

    [Fact]
    public void ABoxWithNothingToTellItApartIsNotUnique()
    {
        var screen = new Picture().Fill(new(0, 0, Width, Height), 255, 255, 255);

        var found = Find(screen, new(300, 900, 700, 1100), screen);

        Assert.Equal(AndroidRelocationOutcome.NotUnique, found.Outcome);
        Assert.Null(found.Box);
    }

    [Fact]
    public void PicturesOfDifferentSizesAreNotCompared()
    {
        var before = Screen(1400, Stops).Frame();
        var after = new AndroidLivePreviewFrame(2, Height, Width, new byte[Width * Height * 3]);

        var found = AndroidPictureRelocation.Find(before, RowBox(1400, 1), after, App, [], Settings);

        Assert.Equal(AndroidRelocationOutcome.NotFound, found.Outcome);
        Assert.Contains("size", found.Reason);
    }
}
