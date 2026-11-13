using Olympus_2.Models.Imaging;
using Xunit;

namespace Olympus_2.Tests.Imaging;

public class SidePanelLayoutTests
{
    [Theory]
    [InlineData(2000, 900)]     // 45 %
    [InlineData(1400, 630)]     // 45 %, panes keep 770
    [InlineData(1300, 585)]     // 45 %, panes keep 715
    [InlineData(1100, 580)]     // 45 % would be 495: never narrower than docked
    [InlineData(700, 580)]      // never narrower than docked
    public void Expanded_width(double available, double expected)
        => Assert.Equal(expected, SidePanelLayout.ExpandedWidth(available), 3);
}
