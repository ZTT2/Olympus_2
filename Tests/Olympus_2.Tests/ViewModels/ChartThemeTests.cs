using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.Media;
using Olympus_2.Controls;
using Olympus_2.Services;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Dashboard bars take the new theme's colours on a theme change, without rebuilding anything (DSH-20).</summary>
public class ChartThemeTests
{
    [AvaloniaFact]
    public void A_dashboard_bar_takes_the_new_themes_colour_on_a_theme_change()
    {
        var theme = UiScaleService.Settings.Theme;
        var bar = new MiniBar { Width = 100, Height = 10, Parts = [new BarPart(1, "ChartSeries1")] };
        var window = new Avalonia.Controls.Window { Content = bar };
        window.Show();
        try
        {
            ThemeService.Apply("Dark");
            Dispatcher.UIThread.RunJobs();
            var dark = Assert.IsAssignableFrom<ISolidColorBrush>(bar.BrushFor("ChartSeries1")).Color;

            ThemeService.Apply("Nord Dark");   // Nord has its own chart ramp
            Dispatcher.UIThread.RunJobs();
            var nord = Assert.IsAssignableFrom<ISolidColorBrush>(bar.BrushFor("ChartSeries1")).Color;
            Assert.NotEqual(dark, nord);
            Assert.Equal("ErrorForegroundColor", MiniBar.BrushKey("Bad"));                    // status tones use the pill colours
            Assert.NotNull(bar.BrushFor("Ok"));
        }
        finally
        {
            window.Close();
            ThemeService.Apply(theme);
        }
    }
}
