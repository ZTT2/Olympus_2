using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// UI check (AGENTS §5) of the database encryption screens (D148): the Unlock Database page, the recovery key dialog (new
/// key, and the password step from Administration) and the backup recovery key dialog, in both themes at the default window
/// size. Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).
/// </summary>
public sealed class EncryptionScreensScreenshotTests
{
    private static string? Folder()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) return null;
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void Save(Control content, ThemeVariant theme, string file)
    {
        var window = new Window { Width = 1456, Height = 819, Content = content, RequestedThemeVariant = theme };
        window.Show();
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(Path.Combine(Folder()!, file), new PngBitmapEncoderOptions());
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public void Screenshots_of_the_encryption_screens(string themeName)
    {
        if (Folder() is null) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        using var db = TestDatabase.Create();
        var theme = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;

        var unlock = new UnlockDatabaseViewModel { RecoveryKeyText = "7K3QD-2" };
        Save(new UnlockDatabaseView { DataContext = unlock }, theme, $"unlock-{themeName}.png");
        unlock.ValidationMessage = "That recovery key has a typing mistake in it. Check each group.";
        Save(new UnlockDatabaseView { DataContext = unlock }, theme, $"unlock-error-{themeName}.png");

        var newKey = RecoveryKeyViewModel.ForNewKey(new DialogManager());
        newKey.Status = "Copied. Paste it somewhere safe, then clear the clipboard.";
        Save(new RecoveryKeyView { DataContext = newKey }, theme, $"recovery-key-new-{themeName}.png");

        var admin = RecoveryKeyViewModel.ForAdministrator(new DialogManager());
        Save(new RecoveryKeyView { DataContext = admin }, theme, $"recovery-key-password-{themeName}.png");

        var backup = new BackupRecoveryKeyViewModel(new DialogManager(), "x.db", "Olympus backup 2026-11-30 080000.db");
        Save(new BackupRecoveryKeyView { DataContext = backup }, theme, $"backup-recovery-key-{themeName}.png");
    }
}
