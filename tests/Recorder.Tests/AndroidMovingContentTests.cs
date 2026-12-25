using Recorder.Collectors.Android;
using Recorder.Contracts;

namespace Recorder.Tests;

/// <summary>
/// Moving content that is not a slide show: the tree's two rules, the model's answer, and how a slide show is named.
/// </summary>
public sealed class AndroidMovingContentTests
{
    private static readonly AndroidNodeBounds Window = new(0, 0, 1000, 2000);
    private static readonly AndroidNodeBounds Region = new(400, 300, 600, 450);

    private static AndroidTreeNode Node(int index, int? parent, AndroidNodeBounds bounds, string className = "android.view.View",
        int children = 0, string? text = null) => new()
    {
        Index = index, Parent = parent, WindowId = 1, Bounds = bounds, ClassName = className, ChildCount = children, Text = text,
        VisibleToUser = true, Checked = "unchecked", Enabled = true
    };

    /// <summary>A map view under a sheet whose list starts below the map, as the screen first looked.</summary>
    private static AndroidTreeNode[] MapWithSheet(int sheetTop) =>
    [
        Node(0, null, Window, "android.widget.FrameLayout", 2),
        Node(1, 0, new(0, 0, 1000, 1000), "android.view.TextureView"),
        Node(2, 0, new(0, sheetTop, 1000, sheetTop + 1200), "android.widget.LinearLayout", 1),
        Node(3, 2, new(0, sheetTop, 1000, sheetTop + 400), "android.widget.TextView", text: "Row one")
    ];

    [Fact]
    public void ASheetThatSlidOverTheRegionCoversItByTheTree()
    {
        var first = MapWithSheet(1000);
        var now = MapWithSheet(100);
        Assert.True(AndroidMovingContent.Covered(Region, Window, first, now));
    }

    [Fact]
    public void ContentThatMovedAwayWithTheMapForASheetIsCoveringContent()
    {
        AndroidTreeNode[] Moved(int by) =>
        [
            Node(0, null, Window, "android.widget.FrameLayout", 2),
            Node(1, 0, new(0, -by, 1000, 1000 - by), "android.view.TextureView"),
            Node(2, 0, new(0, 1000 - by, 1000, 1800 - by), "android.widget.TextView", text: "Row one")
        ];
        Assert.True(AndroidMovingContent.Covered(Region, Window, Moved(0), Moved(900)));
    }

    [Fact]
    public void ACardCarouselWhoseNextCardWasPartlyShownIsNotCovered()
    {
        AndroidTreeNode[] Cards(int by) =>
        [
            Node(0, null, Window, "android.widget.FrameLayout", 1),
            Node(1, 0, new(0, 250, 1000, 500), "androidx.recyclerview.widget.RecyclerView", 2),
            Node(2, 1, new(300 - by, 250, 700 - by, 500), "android.widget.TextView", text: "Card one"),
            Node(3, 1, new(750 - by, 250, 1000, 500), "android.widget.TextView", text: "Card two")
        ];
        Assert.False(AndroidMovingContent.Covered(Region, Window, Cards(0), Cards(450)));
    }

    [Fact]
    public void ACarouselWhoseContainerStaysOverTheRegionIsNotCovered()
    {
        AndroidTreeNode[] Show(string text) =>
        [
            Node(0, null, Window, "android.widget.FrameLayout", 1),
            Node(1, 0, new(300, 250, 700, 500), "androidx.viewpager.widget.ViewPager", 1),
            Node(2, 1, new(300, 250, 700, 500), "android.widget.TextView", text: text)
        ];
        Assert.False(AndroidMovingContent.Covered(Region, Window, Show("Slide one"), Show("Slide two")));
    }

    [Fact]
    public void ANewPageNotShownBeforeIsNotTakenForCoveringContent()
    {
        AndroidTreeNode[] first = [Node(0, null, Window, "android.widget.FrameLayout", 1), Node(1, 0, new(300, 250, 700, 500), text: "Old")];
        AndroidTreeNode[] now = [Node(0, null, Window, "android.widget.FrameLayout", 1), Node(5, 0, new(300, 250, 700, 500), text: "New")];
        Assert.False(AndroidMovingContent.Covered(Region, Window, first, now));
    }

    [Fact]
    public void WithNothingOverTheRegionAtTheFirstLookTheTreeSaysNothing()
    {
        AndroidTreeNode[] first = [Node(0, null, Window, "android.widget.FrameLayout", 1), Node(1, 0, new(0, 1500, 1000, 1800), text: "Row")];
        AndroidTreeNode[] now = [Node(0, null, Window, "android.widget.FrameLayout", 1), Node(1, 0, new(0, 200, 1000, 600), text: "Row")];
        Assert.False(AndroidMovingContent.Covered(Region, Window, first, now));
    }

    [Fact]
    public void ASmallRegionInsideOneChildlessViewIsADrawing()
    {
        var sentence = AndroidMovingContent.Drawing(Region, MapWithSheet(1000));
        Assert.NotNull(sentence);
        Assert.StartsWith("Its area is a small part of one TextureView with no child nodes, at 0,0 to 1000,1000", sentence, StringComparison.Ordinal);
        Assert.Contains("(observation from the tree)", sentence, StringComparison.Ordinal);
        Assert.EndsWith("not taken for a slide show from the picture alone (inference).", sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void APictureViewTheSizeOfTheRegionOrNodesInsideItAreNotADrawing()
    {
        AndroidTreeNode[] picture = [Node(0, null, Window, "android.widget.FrameLayout", 1), Node(1, 0, new(395, 295, 605, 455), "android.widget.ImageView")];
        Assert.Null(AndroidMovingContent.Drawing(Region, picture));
        AndroidTreeNode[] inside = [.. MapWithSheet(1000), Node(9, 0, new(450, 320, 550, 420), "android.widget.ImageButton")];
        Assert.Null(AndroidMovingContent.Drawing(Region, inside));
    }

    [Fact]
    public void TheModelsJudgementNamesASlideShowAndWithoutOneTheTreeDecides()
    {
        var show = new AndroidSlideShowReport([], [], []) { Drawing = "Its area is a drawing." };
        Assert.False(show.Named);
        Assert.Null(show.Judged);
        Assert.Equal("Its area is a drawing. The model gave no usable answer on what it is, so it is reported as moving content, not a slide show.",
            show.NotNamed);
        show.Judgement = new("slide_show", "high", "Three cards step in turn.");
        Assert.True(show.Named);
        Assert.Null(show.NotNamed);
        Assert.Equal("The model judged it a slide show or carousel (high confidence): Three cards step in turn (inference from the model).", show.Judged);

        var plain = new AndroidSlideShowReport([], [], []);
        Assert.True(plain.Named);
        plain.Judgement = new("map_content", "medium", "A vehicle marker moved on the map.");
        Assert.False(plain.Named);
        Assert.EndsWith("So it is reported as moving content, not a slide show.", plain.NotNamed, StringComparison.Ordinal);
        var item = new AndroidSelfChange(AndroidSelfChangeKind.Picture, Region, 2) { SlideShow = plain, Review = "slide show review" };
        Assert.Equal(AndroidSlideShowReport.MovingReview, item.ReviewFor);
        Assert.Equal("slide show review", (item with { SlideShow = new([], [], []) }).ReviewFor);
    }

    [Theory]
    [InlineData("{\"kind\":\"map_content\",\"confidence\":\"high\",\"evidence\":\"A marker on a map.\"}", null)]
    [InlineData("not json", "its answer was not JSON")]
    [InlineData("{\"kind\":\"map_content\",\"confidence\":\"high\"}", "its answer did not have exactly the fields kind, confidence, evidence")]
    [InlineData("{\"kind\":\"map_content\",\"confidence\":\"high\",\"evidence\":\"x\",\"more\":1}", "its answer did not have exactly the fields kind, confidence, evidence")]
    [InlineData("{\"kind\":\"carousel\",\"confidence\":\"high\",\"evidence\":\"x\"}", "its kind was not one of slide_show, map_content, video, animation, loading, covered, other, unclear: it was \"carousel\"")]
    [InlineData("{\"kind\":\"video\",\"confidence\":\"certain\",\"evidence\":\"x\"}", "its confidence was not one of high, medium, low: it was \"certain\"")]
    [InlineData("{\"kind\":\"video\",\"confidence\":\"low\",\"evidence\":\"two\\nlines\"}", "its evidence was empty, not on one line, or longer than 600 characters: it was not on one line")]
    [InlineData("{\"kind\":\"video\",\"confidence\":\"low\",\"evidence\":\" \"}", "its evidence was empty, not on one line, or longer than 600 characters: it was empty")]
    // The rule comes before the colon and the exact fault after it (L50).
    public void TheModelsAnswerIsHeldToItsSchemaAndNothingIsRepaired(string content, string? problem)
    {
        var (answer, why) = AndroidMovingAnswer.Parse(content);
        Assert.Equal(problem, why);
        Assert.Equal(problem is null, answer is not null);
        var tooLong = $"{{\"kind\":\"video\",\"confidence\":\"low\",\"evidence\":\"{new string('a', AndroidMovingAnswer.EvidenceLimit + 1)}\"}}";
        Assert.Null(AndroidMovingAnswer.Parse(tooLong).Answer);
    }
}
