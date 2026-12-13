using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// UI check (AGENTS §5) of Recover a Record… (ADM.19): a changed unit compared side by side, and a deleted unit with what comes
/// back with it, in both themes at the default window size. Set OLYMPUS_UI_SHOTS to an output folder to save the .png files
/// (skipped otherwise).
/// </summary>
public sealed class RecordRecoveryScreenshotTests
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
    public void Screenshots_of_recover_a_record(string themeName)
    {
        if (Folder() is null) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        try
        {
            var theme = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            var (_, unit) = db.AddSiteAndUnit("North Clinic", "CT-2041");
            var (_, gone) = db.AddSiteAndUnit("North Clinic Annex", "DR-3307");
            TestingTestData.CompleteSession(gone, new DateTime(2026, 10, 3));
            var path = Path.Combine(TestEnvironment.Root, "record-recovery-shots", Guid.NewGuid().ToString("N"), "Olympus backup 2026-12-01 080200.db");
            BackupService.BackupTo(path);
            unit.Room = "12";
            unit.Notes = "Moved to the new wing";
            EquipmentManager.EditUnit(unit);
            EquipmentManager.DeleteUnit(gone.id);
            var info = new BackupInfo(path, new DateTime(2026, 12, 1, 8, 2, 0), new FileInfo(path).Length);

            var vm = new RecoverRecordViewModel(new DialogManager(), [info], info);
            vm.SelectedRecord = vm.Records.Single(r => r.State == RecoveryState.Changed);
            Save(new RecoverRecordView { DataContext = vm }, theme, $"recover-record-changed-{themeName}.png");

            vm.SelectedRecord = vm.Records.Single(r => r.State == RecoveryState.Deleted);
            Save(new RecoverRecordView { DataContext = vm }, theme, $"recover-record-deleted-{themeName}.png");

            Save(new RecoverRecordView { DataContext = new RecoverRecordViewModel(new DialogManager(), [info], info) }, theme, $"recover-record-empty-{themeName}.png");
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
