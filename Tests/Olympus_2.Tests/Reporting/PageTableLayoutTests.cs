using System.Collections.Generic;
using System.Linq;
using Olympus_2.Services.Reporting.Blocks;
using Xunit;

namespace Olympus_2.Tests.Reporting;

public class PageTableLayoutTests
{
    private const double Label = 80;

    private static List<PageColumnSpec> Readings(int n) =>
        Enumerable.Repeat(new PageColumnSpec(PageColumnKind.Reading), n).ToList();

    [Fact]
    public void LetterPortrait_SevenFit_EightSplit()
    {
        // 525.6 - 80 = 445.6 usable: 7 x 60 = 420 fits, 8 x 60 = 480 does not.
        Assert.Single(PageTableLayout.Plan(525.6, Label, Readings(7)));
        var split = PageTableLayout.Plan(525.6, Label, Readings(8));
        Assert.Equal(new[] { 4, 4 }, split.Select(g => g.ColumnIndexes.Count));
    }

    [Fact]
    public void LetterLandscape_FitsTen()
    {
        // 705.6 - 80 = 625.6 usable: 10 x 60 = 600 fits, 11 x 60 = 660 does not.
        Assert.Single(PageTableLayout.Plan(705.6, Label, Readings(10)));
        Assert.Equal(2, PageTableLayout.Plan(705.6, Label, Readings(11)).Count);
    }

    [Fact]
    public void A4Portrait_508_9_SevenFit_EightSplit()
    {
        // 508.9 - 80 = 428.9 usable.
        Assert.Single(PageTableLayout.Plan(508.9, Label, Readings(7)));
        Assert.Equal(2, PageTableLayout.Plan(508.9, Label, Readings(8)).Count);
    }

    [Fact]
    public void A4Landscape_755_9_FitsEleven()
    {
        // 755.9 - 80 = 675.9 usable: 11 x 60 = 660 fits, 12 x 60 = 720 does not.
        Assert.Single(PageTableLayout.Plan(755.9, Label, Readings(11)));
        Assert.Equal(2, PageTableLayout.Plan(755.9, Label, Readings(12)).Count);
    }

    [Fact]
    public void NineColumns_SplitFiveAndFour()
    {
        var groups = PageTableLayout.Plan(525.6, Label, Readings(9));
        Assert.Equal(new[] { 5, 4 }, groups.Select(g => g.ColumnIndexes.Count));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, groups[0].ColumnIndexes);
        Assert.Equal(new[] { 5, 6, 7, 8 }, groups[1].ColumnIndexes);
    }

    [Fact]
    public void TextColumns_ShareTheRest_AtLeastTwelvePercent()
    {
        var cols = new List<PageColumnSpec>
        {
            new(PageColumnKind.Reading),
            new(PageColumnKind.Text),
            new(PageColumnKind.Text),
        };
        var g = Assert.Single(PageTableLayout.Plan(525.6, Label, cols));
        Assert.Equal(60, g.WidthsPt[0], 6);
        Assert.Equal((445.6 - 60) / 2, g.WidthsPt[1], 6);
        Assert.Equal(g.WidthsPt[1], g.WidthsPt[2], 6);
        Assert.True(g.WidthsPt[1] >= 0.12 * 525.6);

        // Many text columns: each is held at 12 % of the table, so they split instead of shrinking further.
        var many = Enumerable.Repeat(new PageColumnSpec(PageColumnKind.Text), 8).ToList();
        var groups = PageTableLayout.Plan(525.6, Label, many);
        Assert.True(groups.Count > 1);
        Assert.All(groups.SelectMany(x => x.WidthsPt), w => Assert.True(w >= 0.12 * 525.6 - 1e-9));
    }

    [Fact]
    public void TableThatFits_IsOneGroupFillingTheUsableWidth()
    {
        var cols = new List<PageColumnSpec>
        {
            new(PageColumnKind.Reading),
            new(PageColumnKind.Choice, 400),
            new(PageColumnKind.Text),
        };
        var g = Assert.Single(PageTableLayout.Plan(525.6, Label, cols));
        Assert.Equal(new[] { 0, 1, 2 }, g.ColumnIndexes);
        Assert.Equal(0.25 * 525.6, g.WidthsPt[1], 6); // choice capped at 25 %
        Assert.Equal(445.6, g.WidthsPt.Sum(), 6);
    }
}
