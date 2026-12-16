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
public sealed partial class ShellQolScreenshotTests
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

    private sealed class ReadyHello : IWindowsHello
    {
        public string? WindowsUser => "S-1-5-21-1";
        public string? Computer => "computer-1";
        public Task<bool> IsAvailableAsync() => Task.FromResult(true);
        public Task<HelloResult> ConfirmAsync(string message) => Task.FromResult(HelloResult.Confirmed);
    }

    [AvaloniaFact]
    public async Task Screenshots_of_windows_hello()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-hello-" + Guid.NewGuid().ToString("N"));
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var admin = UserManager.GetUsers().Single(u => u.Username == "Admin");
        GlobalConfig.currentUser = admin;
        var hello = new HelloUnlock(new ReadyHello(), new HelloStore(() => Path.Combine(folder, HelloStore.FileName)), new PasswordSession(TimeProvider.System));
        var off = new WindowsHelloViewModel(_ => { }, hello);
        await off.Load();
        Assert.Null(await hello.TurnOnAsync(admin, "any", (_, _) => Task.FromResult<bool?>(true)));
        InBothThemes((shots, theme) =>
        {
            GlobalConfig.currentUser = admin;
            Shoot(new Window { Width = 620, Height = 420, Content = new WindowsHelloView { DataContext = off, Margin = new Avalonia.Thickness(24) } }, shots, "hello-settings", theme);
            var signer = new SignTestViewModel(new ShadUI.DialogManager(), "Sign Test", "Annual survey of 2026-12-15 · Pass", null, (_, _, _) => { }, hello: hello);
            Shoot(new Window { Width = 900, Height = 760, Content = new SignTestView { DataContext = signer } }, shots, "hello-sign", theme);
            signer.SwitchMethodCommand.Execute(null);
            Shoot(new Window { Width = 900, Height = 760, Content = new SignTestView { DataContext = signer } }, shots, "hello-sign-password", theme);
            var idle = new IdleLockViewModel(new IdleLock(TimeProvider.System, () => true, () => false, 15), () => admin, () => { }, hello: hello);
            idle.Lock.LockNow();
            Shoot(new Window { Width = 1000, Height = 800, Content = new IdleLockView { DataContext = idle } }, shots, "hello-lock", theme);
        });
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }

    [AvaloniaFact]
    public void Screenshots_of_two_practices()
    {
        var root = Path.Combine(Path.GetTempPath(), "olympus-practices-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "Olympus2"));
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

            File.WriteAllText(Path.Combine(root, PracticeStore.FileName), "damaged");
            Practices.OpenAtStart(root, Path.Combine(root, "Olympus2"), _ => { });
            Shoot(new PracticeQuestionWindow { DataContext = new PracticeQuestionViewModel(() => { }) }, folder, "practice-question", theme);
            File.Copy(Path.Combine(root, PracticeStore.FileName + ".bak"), Path.Combine(root, PracticeStore.FileName), overwrite: true);
            Practices.OpenAtStart(root, Path.Combine(root, "Olympus2"), _ => { });

            Directory.CreateDirectory(BackupService.Folder);
            var backups = new[] { "Olympus auto 2026-12-14 181203.db", "Olympus backup 2026-12-01 090000.db" }.Select(n => Path.Combine(BackupService.Folder, n)).ToList();
            foreach (var backup in backups) File.WriteAllText(backup, new string('x', 900_000));
            Shoot(new Window { Width = 1000, Height = 1000, DataContext = main, Content = new MissingDatabaseView { DataContext = new MissingDatabaseViewModel { Message = "This computer has no key for this backup. Enter the recovery key that an administrator saved.", NeedsRecoveryKey = true } } },
                folder, "missing-database", theme);
            Shoot(new Window { Width = 1000, Height = 800, DataContext = main, Content = new InterruptedJoinView { DataContext = new InterruptedJoinViewModel(new(new("Olympus before joining 2026-12-15 091500.db", "Admin"), HasAccounts: true, Unsent: 3)) } },
                folder, "interrupted-join", theme);
            foreach (var backup in backups) File.Delete(backup);
            GlobalConfig.currentUser = null;
        });
        Directory.Delete(root, recursive: true);
    }
}
