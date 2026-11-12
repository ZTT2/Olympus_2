using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Chart keys and slices take the new theme's colours on a theme change, without reopening the page.</summary>
public class ChartThemeTests
{
    [AvaloniaFact]
    public void Dashboard_modality_key_takes_the_new_themes_colour_on_a_theme_change()
    {
        var theme = UiScaleService.Settings.Theme;
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            db.AddSiteAndUnit();
            ThemeService.Apply("Dark");
            Dispatcher.UIThread.RunJobs();
            var page = new DashboardViewModel();
            Assert.NotEmpty(page.ModalityBreakdown);
            var dark = page.ModalityBreakdown[0].Color;
            Assert.Equal(ChartStyle.PaletteColor(0), dark, ignoreCase: true);

            ThemeService.Apply("Nord Dark");   // Dark and Light share ChartSeries1; Nord does not
            Dispatcher.UIThread.RunJobs();

            var nord = page.ModalityBreakdown[0].Color;
            Assert.Equal(ChartStyle.PaletteColor(0), nord, ignoreCase: true);
            Assert.NotEqual(dark.ToUpperInvariant(), nord.ToUpperInvariant());
        }
        finally
        {
            ThemeService.Apply(theme);
            GlobalConfig.currentUser = null;
        }
    }
}
