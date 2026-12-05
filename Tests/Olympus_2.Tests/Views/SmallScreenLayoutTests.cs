using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Tests.TestSupport;
using Olympus_2.Views;
using Olympus_2.Views.Designer;

namespace Olympus_2.Tests.Views;

/// <summary>
/// Layouts that change on a small screen at the minimum UI scale (about 1,700 logical px for the whole window): the site band puts
/// its label/value block on a second row, the Releases tab puts the selected release under the list, and Report Templates
/// narrows its side columns. A laptop at 150 % (2,133 wide) keeps the wide layouts.
/// </summary>
public class SmallScreenLayoutTests
{
    [Fact]
    public void The_thresholds_split_a_small_screen_from_a_laptop()
    {
        // Page and band widths: the window less the sidebar (about 360) and the page padding.
        Assert.True(SiteBand.IsStackedWidth(1250));
        Assert.False(SiteBand.IsStackedWidth(1720));
        Assert.True(ReleasesPane.IsStackedWidth(1280));
        Assert.False(ReleasesPane.IsStackedWidth(1700));
        Assert.True(ReportTemplatesView.IsCompactWidth(1280));
        Assert.False(ReportTemplatesView.IsCompactWidth(1700));
        Assert.False(ReportTemplatesView.IsCompactWidth(0));
    }

    [AvaloniaFact]
    public void The_site_band_moves_its_facts_to_a_second_row_when_narrow_and_back_when_wide()
    {
        var band = new SiteBand();
        var window = TestWindows.Show(band, 1200, 300);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var facts = band.FindControl<Grid>("FactsGrid")!;
            Assert.Equal(1, Grid.GetRow(facts));
            Assert.Equal(0, Grid.GetColumn(facts));

            window.Width = 2400;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, Grid.GetRow(facts));
            Assert.Equal(3, Grid.GetColumn(facts));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_releases_tab_puts_the_selected_release_under_the_list_when_narrow()
    {
        var pane = new ReleasesPane();
        var window = TestWindows.Show(pane, 1200, 800);
        try
        {
            Dispatcher.UIThread.RunJobs();
            var details = pane.FindControl<StackPanel>("ReleaseDetails")!;
            Assert.Equal(1, Grid.GetRow(details));
            Assert.Equal(0, Grid.GetColumn(details));

            window.Width = 2400;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, Grid.GetRow(details));
            Assert.Equal(1, Grid.GetColumn(details));
        }
        finally
        {
            window.Close();
        }
    }
}
