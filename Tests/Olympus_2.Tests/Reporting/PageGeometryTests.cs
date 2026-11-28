using Olympus_2.Services.Reporting.Blocks;
using Xunit;

namespace Olympus_2.Tests.Reporting;

public class PageGeometryTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(150)]
    public void The_picture_estimate_clamps_margins_the_way_the_page_does(double margins)
    {
        var inRange = ReportTestContext.Sample();
        inRange.Layout.Page.Margins = margins < 18 ? 18 : margins > 72 ? 72 : margins;
        var outOfRange = ReportTestContext.Sample();
        outOfRange.Layout.Page.Margins = margins;

        Assert.Equal(ReportStyle.PageCapHeight(inRange), ReportStyle.PageCapHeight(outOfRange));
    }
}
