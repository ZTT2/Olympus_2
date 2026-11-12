using Olympus_2.Models.Imaging;
using Xunit;

namespace Olympus_2.Tests.Imaging;

public class SidePanelLayoutTests
{
    [Theory]
    [InlineData(2000, 900)]     // 45 %
    [InlineData(1400, 630)]     // 45 %, panes keep 770
    [InlineData(1200, 540)]     // 45 %, panes keep 660 (480 is the least they may keep)
    [InlineData(1100, 520)]     // 45 % would be 495: never narrower than docked
    [InlineData(700, 520)]      // never narrower than docked
    public void Expanded_width(double available, double expected)
        => Assert.Equal(expected, SidePanelLayout.ExpandedWidth(available), 3);
}
