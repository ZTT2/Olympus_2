using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The picked Administration ideas: audit trail CSV (ADM.01), same sites as another client (ADM.02), backups kept forever
/// with a label (ADM.04), the low-disk warning (ADM.05), sorting by last sign-in (ADM.06) and Verify (ADM.07).
/// </summary>
public class AdminIdeasTests
{
    private static void ResetBackups()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(BackupService.Folder))
            foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
        BackupService.Settings.AutomaticBackups = true;
        BackupService.Settings.KeepCount = 10;
    }

    private static Sites AddSite(string name)
    {
        EquipmentManager.AddSite(new Sites
        {
            Name = name, FacilityName = "F", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501", Shortcode = "S"
        });
        return EquipmentManager.GetSites().Single(s => s.Name == name);
    }

    [Fact]
    public void The_audit_csv_holds_every_filtered_entry_with_its_values()
    {
        using var db = TestDatabase.Create();
        using (var connection = Db.Open())
        using (var transaction = connection.BeginTransaction())
        {
            for (var i = 0; i < 250; i++)
                AuditTrail.Record(transaction, "Unit", i.ToString(System.Globalization.CultureInfo.InvariantCulture), AuditTrail.Changed, "Room", "A", "B, C");
            AuditTrail.Record(transaction, "User", "7", AuditTrail.Created, null, null, "jlee, Client");
            transaction.Commit();
        }

        var units = AuditTrail.Filtered(entity: "Unit");
        Assert.Equal(250, units.Count);   // more than one page of the Security tab

        var csv = CsvWriter.AuditTrail(AuditTrail.Filtered(entity: "User")).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("Time,Time (UTC),User,Record,Record ID,Action,Field,Old value,New value", csv[0]);
        Assert.Contains(csv, l => l.Contains(",User,7,Created,,,\"jlee, Client\"", StringComparison.Ordinal));
        Assert.Equal("Audit trail 2026-12-11.csv", AdminAuditTrailViewModel.ExportFileName(new DateTime(2026, 12, 11)));
    }

    [Fact]
    public void Last_sign_in_sorts_by_time_with_never_first()
    {
        var never = new User { Username = "a" };
        var early = new User { Username = "b", LastLogin = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc) };
        var late = new User { Username = "c", LastLogin = new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc) };
        var sorted = new[] { late, never, early }.ToList();
        sorted.Sort(AdminViewModel.CompareLastSignIn);
        Assert.Equal(new[] { "a", "b", "c" }, sorted.Select(u => u.Username));
    }

    [AvaloniaFact]
    public void Same_sites_as_another_client_ticks_exactly_its_sites()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignInAsAdmin(db);
            var north = AddSite("North Clinic");
            var lake = AddSite("Lakeshore Hospital");
            AddSite("Other");
            var model = AddAccount("model", AccessLevels.Client);
            ClientAccess.SetSites(model.UserId!.Value, new[] { north.SiteID!.Value, lake.SiteID!.Value });
            AddAccount("empty", AccessLevels.Client);   // no sites: not offered

            var editor = new UserEditorViewModel(new DialogManager(), null) { AccessLevelName = "Client" };
            var source = Assert.Single(editor.SiteSourceChoices);
            Assert.Equal("model (2 sites)", source.Label);
            editor.SiteChoices.Single(c => c.Name == "Other").IsSelected = true;

            editor.SelectedSiteSource = source;

            Assert.Equal(new[] { "Lakeshore Hospital", "North Clinic" }, editor.SiteChoices.Where(c => c.IsSelected).Select(c => c.Name).OrderBy(n => n));
            Assert.Null(editor.SelectedSiteSource);   // ready to pick again
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact]
    public void A_backup_kept_forever_survives_cleanup_and_keeps_its_label()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            BackupService.Settings.KeepCount = 2;
            var start = new DateTime(2026, 3, 1, 9, 0, 0);
            var oldest = BackupService.CreateBackup(BackupService.AutomaticPrefix, start);
            for (var i = 1; i <= 4; i++) BackupService.CreateBackup(BackupService.AutomaticPrefix, start.AddDays(i));
            BackupNotes.SetPinned(BackupService.Folder, oldest.FileName, true);
            BackupNotes.SetLabel(BackupService.Folder, oldest.FileName, "  Year-end 2026  ");

            BackupService.Prune();

            var backups = BackupService.GetBackups();
            Assert.Equal(3, backups.Count);   // the two newest, and the pinned one does not count towards them
            var kept = Assert.Single(backups, b => b.IsPinned);
            Assert.Equal(oldest.FileName, kept.FileName);
            Assert.Equal("Year-end 2026", kept.Label);

            BackupNotes.SetPinned(BackupService.Folder, oldest.FileName, false);
            BackupService.Prune();
            Assert.Equal(2, BackupService.GetBackups().Count);
            BackupNotes.SetLabel(BackupService.Folder, BackupService.GetBackups()[0].FileName, null);
            Assert.Empty(BackupNotes.Read(BackupService.Folder));   // the note of a removed backup went at the next write
        }
        finally { ResetBackups(); }
    }

    [Fact]
    public void An_unreadable_notes_file_reads_as_no_notes()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            Directory.CreateDirectory(BackupService.Folder);
            File.WriteAllText(Path.Combine(BackupService.Folder, BackupNotes.FileName), "{ not json");
            Assert.Empty(BackupNotes.Read(BackupService.Folder));
            Assert.Null(BackupNotes.CleanLabel("   "));
            Assert.Equal(BackupNotes.MaxLabelLength, BackupNotes.CleanLabel(new string('x', 99))!.Length);
        }
        finally { ResetBackups(); }
    }

    [AvaloniaFact]
    public async Task Verify_keeps_the_result_with_the_backup()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            SignInAsAdmin(db);
            var good = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now);
            var bad = Path.Combine(BackupService.Folder, "Olympus backup broken.db");
            await File.WriteAllTextAsync(bad, "not a database at all");

            var page = new AdminViewModel();
            await page.OpenTabAsync(AdminViewModel.BackupsTab);
            Assert.Equal("Not checked", page.Backups.Single(b => b.Path == good.Path).VerifiedText);

            page.SelectedBackup = page.Backups.Single(b => b.Path == good.Path);
            await page.VerifyBackup();
            var verified = page.Backups.Single(b => b.Path == good.Path);
            Assert.True(verified.IsVerified);
            Assert.Equal("Verified today", verified.VerifiedText);
            Assert.Contains("accounts", verified.VerifiedTip, StringComparison.Ordinal);
            Assert.Same(verified, page.SelectedBackup);

            page.SelectedBackup = page.Backups.Single(b => b.Path == bad);
            await page.VerifyBackup();
            Assert.True(page.Backups.Single(b => b.Path == bad).VerifyFailed);
            page.Dispose();
        }
        finally
        {
            GlobalConfig.currentUser = null;
            ResetBackups();
        }
    }

    [Theory]
    [InlineData(null, 0L, false)]
    [InlineData(50L, 1L, false)]   // 50 GB free, 1 GB backups
    [InlineData(9L, 1L, true)]     // under 10 GB
    [InlineData(20L, 8L, true)]    // three more 8 GB backups will not fit
    public void The_backups_drive_warns_when_nearly_full(long? freeGb, long newestGb, bool warns)
    {
        const long gb = 1024L * 1024 * 1024;
        Assert.Equal(warns, BackupService.DiskWarning(freeGb * gb, newestGb * gb) is not null);
    }

    [AvaloniaFact]
    public async Task A_nearly_full_drive_shows_on_the_database_backup_tile()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        try
        {
            SignInAsAdmin(db);
            var page = new AdminViewModel { FreeBytes = () => 2L * 1024 * 1024 * 1024 };
            await page.OpenTabAsync(AdminViewModel.BackupsTab);
            var tile = page.ProtectionTiles[0];
            Assert.StartsWith("Low disk: 2 GB free", tile.Value, StringComparison.Ordinal);
            Assert.NotNull(page.DiskWarning);
            page.Dispose();
        }
        finally
        {
            GlobalConfig.currentUser = null;
            ResetBackups();
        }
    }
}
