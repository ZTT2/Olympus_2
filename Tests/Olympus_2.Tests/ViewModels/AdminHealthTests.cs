using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The health check (ADM.13) and the recent errors read from the log (ADM.14).</summary>
public class AdminHealthTests
{
    private const string Log = """
        2026-12-10 08:00:00.000 [INFO] Started
        2026-12-10 12:49:24.976 [ERROR] Unhandled error on the UI thread
        System.InvalidOperationException: Custom dialog is not registered.
           at ShadUI.DialogBuilder`1.CreateDialog(TContext context)
        2026-12-10 12:50:00.000 [WARN] Something odd
        2026-12-10 13:00:00.000 [ERROR] Backup failed
        """;

    [Fact]
    public void Errors_are_read_with_their_stack_traces()
    {
        var errors = LogReader.Parse(Log).ToList();
        Assert.Equal(2, errors.Count);
        Assert.Equal("Unhandled error on the UI thread", errors[0].Message);
        Assert.Equal("System.InvalidOperationException: Custom dialog is not registered.", errors[0].FirstDetail);
        Assert.Contains("at ShadUI.DialogBuilder", errors[0].Details, StringComparison.Ordinal);
        Assert.DoesNotContain("Something odd", errors[0].Details, StringComparison.Ordinal);
        Assert.Equal(string.Empty, errors[1].Details);
        Assert.StartsWith("2026-12-10 13:00:00.000 [ERROR] Backup failed", errors[1].FullText, StringComparison.Ordinal);
    }

    [Fact]
    public void Recent_errors_come_newest_first_from_the_days_asked_for()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-logreader-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "olympus-2026-12-10.log"), Log);
            File.WriteAllText(Path.Combine(folder, "olympus-2026-11-01.log"), "2026-11-01 09:00:00.000 [ERROR] Old one\n");
            var errors = LogReader.RecentErrors(new DateTime(2026, 12, 4), 10, folder);
            Assert.Equal(new[] { "Backup failed", "Unhandled error on the UI thread" }, errors.Select(e => e.Message));
            Assert.Single(LogReader.RecentErrors(new DateTime(2026, 12, 4), 1, folder));
            Assert.Equal(3, LogReader.CountErrors(new DateTime(2026, 1, 1), folder));
            var text = AdminViewModel.ErrorsText(errors);
            Assert.Contains("[ERROR] Backup failed", text, StringComparison.Ordinal);
            Assert.StartsWith("Olympus ", text, StringComparison.Ordinal);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Each_health_line_judges_its_fact()
    {
        var now = new DateTime(2026, 12, 11, 9, 0, 0);
        const long gb = 1024L * 1024 * 1024;
        var good = HealthCheck.Lines(new HealthFacts
        {
            IntegrityChecked = true, DatabaseBytes = 220 * 1024 * 1024, DatabaseBytesMonthAgo = 200 * 1024 * 1024, LastBackup = now.AddHours(-2),
            FreeBytes = 80 * gb, NewestBackupBytes = gb / 4, SyncSetUp = true, LastSynced = now.AddMinutes(-2), ErrorsLastWeek = 0
        }, now);
        Assert.Equal(7, good.Count);
        Assert.All(good.Where(l => l.Title != "Database size"), l => Assert.Equal(StatusBadgeCell.Ok, l.Tone));
        Assert.Equal("220 MB (+20 MB in 30 days)", good.Single(l => l.Title == "Database size").Value);
        Assert.Equal("2 min ago", good.Single(l => l.Title == "Sync lag").Value);

        var bad = HealthCheck.Lines(new HealthFacts
        {
            IntegrityChecked = true, IntegrityProblem = "row 3 missing", OrphanReportFiles = 2, FreeBytes = 9 * gb, SyncSetUp = true,
            SyncError = "The service is unreachable.", ErrorsLastWeek = 4
        }, now);
        Assert.Equal(HealthFix.OpenBackups, bad.Single(l => l.Title == "Database integrity").Fix);
        Assert.Equal("2 files", bad.Single(l => l.Title == "Orphan files").Value);
        Assert.Equal(StatusBadgeCell.Bad, bad.Single(l => l.Title == "Last backup").Tone);
        Assert.Equal(StatusBadgeCell.Warn, bad.Single(l => l.Title == "Free disk (Backups)").Tone);
        Assert.Equal(HealthFix.SyncNow, bad.Single(l => l.Title == "Sync lag").Fix);
        Assert.Equal(HealthFix.ShowErrors, bad.Single(l => l.Title == "Errors in 7 days").Fix);
    }

    [Fact]
    public void A_report_file_no_unit_report_names_is_an_orphan()
    {
        using var db = TestDatabase.Create();
        Directory.CreateDirectory(GlobalConfig.assetPath_Reports);
        var stray = Path.Combine(GlobalConfig.assetPath_Reports, "stray-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllText(stray, "x");
        try
        {
            Assert.Contains(HealthCheck.OrphanReportFiles(), f => string.Equals(Path.GetFullPath(f), Path.GetFullPath(stray), StringComparison.OrdinalIgnoreCase));
        }
        finally { File.Delete(stray); }
    }

    [AvaloniaFact]
    public async Task The_maintenance_tab_reads_the_health_check()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel();
            await page.OpenTabAsync(AdminViewModel.MaintenanceTab);
            Assert.Equal(7, page.HealthLines.Count);
            Assert.StartsWith("Checked ", page.HealthCheckedText, StringComparison.Ordinal);
            await page.CheckHealthNow();
            Assert.Equal("OK", page.HealthLines.Single(l => l.Title == "Database integrity").Value);
            page.Dispose();
        }
        finally { GlobalConfig.currentUser = null; }
    }
}
