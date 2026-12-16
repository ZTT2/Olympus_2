using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Shell;
using Olympus_2.ViewModels;
using Olympus_2.Views;

namespace Olympus_2.Tests.Ui;

/// <summary>Pictures of the shell and sign-in items (QoL E1) in both themes, for the visual review: OLYMPUS_UI_SHOTS is the output folder.</summary>
public sealed class ShellQolScreenshotTests
{
    private static void Settle()
    {
        for (var i = 0; i < 12; i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(40);
        }
    }

    private static void InBothThemes(Action<string, string> shoot)
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        Directory.CreateDirectory(folder);
        var (mode, colours) = (UiScaleService.Settings.Theme, UiScaleService.Settings.Colours);
        try
        {
            PageScreenshotTests.ApplyShotStyle();
            foreach (var theme in new[] { "Dark", "Light" })
            {
                ThemeService.Apply(theme, colours);
                shoot(folder, theme);
            }
        }
        finally
        {
            ThemeService.Apply(mode, colours);
            PageScreenshotTests.RestoreStyle();
            GlobalConfig.currentUser = null;
        }
    }

    private static void Shoot(Window window, string folder, string name, string theme)
    {
        window.Show();
        Settle();
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(folder, $"Shell-{name}-{theme.ToLowerInvariant()}.png"), new PngBitmapEncoderOptions());
        window.Content = null;
        window.Close();
    }

    [AvaloniaFact]
    public void Screenshots_of_two_practices()
    {
        var root = Path.Combine(Path.GetTempPath(), "olympus-practices-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var store = new PracticeStore(root, Path.Combine(root, "Olympus2"));
        store.Rename(PracticeStore.FirstId, "Alaska Medical Physics");
        store.Add("Northwest Imaging Physics");
        store.Remove(store.Add("Old Training Practice").Id);
        using var scope = Practices.UseForTests(store);
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        InBothThemes((folder, theme) =>
        {
            var main = SwitchPracticeTests.Shell();
            Shoot(new Window { Width = 1000, Height = 900, DataContext = main, Content = new LoginView { DataContext = new LoginViewModel() } }, folder, "practice-sign-in", theme);

            GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
            main.CurrentUser = GlobalConfig.currentUser;
            main.GoToHomeCommand.Execute(null);
            Shoot(new Window { Width = 2133, Height = 700, DataContext = main, Content = new HomeView { DataContext = main.CurrentPage } }, folder, "practice-header", theme);

            var card = new PracticesOnComputerViewModel((_, _, _) => { }, (_, _, _, _) => { }, () => null);
            card.Load();
            Shoot(new Window { Width = 1500, Height = 620, Content = new PracticesOnComputerView { DataContext = card } }, folder, "practice-card", theme);
            GlobalConfig.currentUser = null;
        });
        Directory.Delete(root, recursive: true);
    }
}
