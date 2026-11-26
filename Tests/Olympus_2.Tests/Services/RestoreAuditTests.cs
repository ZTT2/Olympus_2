using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.Services;

/// <summary>WP-03d (M03-3): a restore is recorded in the restored database's own audit trail.</summary>
public class RestoreAuditTests
{
    private static void ResetBackups()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(BackupService.Folder))
            foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
    }

    // On the UI thread: a restore signs out every open MainViewModel, which updates bound views.
    [AvaloniaFact]
    public void The_restored_audit_log_ends_with_a_restored_row_naming_the_backup_and_the_user()
    {
        using var db = TestDatabase.Create();
        ResetBackups();
        SignInAsAdmin(db);
        try
        {
            var backup = BackupService.CreateBackup(BackupService.ManualPrefix, DateTime.Now.AddMinutes(-1));
            db.AddSiteAndUnit("After Backup", "SN-AFTER");

            BackupService.Restore(backup.Path, DateTime.Now);

            var last = AuditTrail.Recent(1).Single();
            Assert.Equal("Restored", last.Action);
            Assert.Equal("Admin", last.UserName);
            Assert.Contains(backup.FileName, last.NewValue);
            Assert.Contains(backup.Created.ToUniversalTime().ToString("yyyy-MM-dd HH:mm"), last.NewValue);
            Assert.DoesNotContain(AuditTrail.Recent(10000), e => (e.NewValue ?? "").Contains("After Backup"));   // the restored log, not the replaced one
        }
        finally
        {
            GlobalConfig.currentUser = null;
            ResetBackups();
        }
    }
}
