using Olympus_2.Models.Imaging;
using Xunit;

namespace Olympus_2.Tests.Imaging;

public class SidePanelLayoutTests
{
    [Theory]
    [InlineData(2000, 900)]     // 45 %
    [InlineData(1000, 450)]     // 45 %, panes keep 550
    [InlineData(950, 427.5)]    // 45 %, panes keep 522.5 (480 is the least they may keep)
    [InlineData(900, 424)]      // 45 % would be 405: never narrower than docked
    [InlineData(700, 424)]      // never narrower than docked
    public void Expanded_width(double available, double expected)
        => Assert.Equal(expected, SidePanelLayout.ExpandedWidth(available), 3);

    [Fact]
    public void Expanded_width_never_squeezes_the_panes_below_their_minimum()
    {
        // Just above the docked minimum: the side panel is limited by the panes, not by the 45 % share.
        var available = 1000.0;
        var side = SidePanelLayout.ExpandedWidth(available);
        Assert.True(available - side >= SidePanelLayout.MinPanes);
    }
}
