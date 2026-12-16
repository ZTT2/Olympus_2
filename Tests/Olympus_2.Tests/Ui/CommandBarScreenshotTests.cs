using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Ui;

/// <summary>
///     UI check (AGENTS §5) of the command bar over the Dashboard: empty, with a match and with no match, dark and light. Set
///     OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).
/// </summary>
public sealed class CommandBarScreenshotTests
{
    [AvaloniaFact]
    public void Screenshots_of_the_command_bar()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);

        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var mode = UiScaleService.Settings.Theme;
        var colours = UiScaleService.Settings.Colours;
        try
        {
            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme);
                var home = new HomeViewModel(new PageFactory(PageScreenshotTests.Create));
                var window = new Window { Width = 1700, Height = 1060, Content = new HomeView { DataContext = home } };
                window.Show();
                PageScreenshotTests.Settle();
                home.CommandBar.Open();
                foreach (var (name, query) in new[] { ("empty", ""), ("settings", "open set"), ("none", "zzqx") })
                {
                    home.CommandBar.Query = query;
                    PageScreenshotTests.Settle();
                    using var frame = window.CaptureRenderedFrame();
                    frame!.Save(Path.Combine(folder, $"CommandBar-{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
                }
                window.Close();
                (home.CurrentView as IDisposable)?.Dispose();
            }
        }
        finally
        {
            PageScreenshotTests.RestoreStyle();
            ThemeService.Apply(mode, colours);
            GlobalConfig.currentUser = null;
        }
    }
}
