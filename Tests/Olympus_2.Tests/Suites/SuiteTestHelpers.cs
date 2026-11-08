using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Suites;

/// <summary>Small helpers shared by the suite storage and seeder tests.</summary>
internal static class SuiteTestHelpers
{
    public static bool HasTable(TestDatabase db, string table) => Scalar(db, $"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '{table}'") > 0;

    public static bool HasColumn(TestDatabase db, string table, string column)
    {
        using var c = db.Open();
        return Db.HasColumn(c, table, column);
    }

    public static long Scalar(TestDatabase db, string sql)
    {
        using var c = db.Open();
        return Db.ScalarLong(c, sql);
    }

    public static string? Text(TestDatabase db, string sql)
    {
        using var c = db.Open();
        using var command = c.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() as string;
    }

    /// <summary>Adds a session for a made-up unit with the given (raw) unit type; returns its id.</summary>
    public static int AddSession(string unitType, string status = TestSession.Complete)
    {
        var session = new TestSession { UnitId = 1, UnitType = unitType, ProtocolName = "Old", Status = status, TestDate = new DateTime(2026, 1, 5) };
        TestManager.SaveSession(session);
        return session.Id!.Value;
    }

    /// <summary>Starts a test with an empty Backups folder.</summary>
    public static void ResetBackups()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(BackupService.Folder)) File.Delete(BackupService.Folder);
        if (Directory.Exists(BackupService.Folder))
            foreach (var file in Directory.GetFiles(BackupService.Folder)) File.Delete(file);
    }

    public static List<BackupInfo> UpgradeBackups() => BackupService.GetBackups().Where(b => b.IsBeforeUpgrade).ToList();

    /// <summary>Makes backups impossible (a file sits where the Backups folder should be); dispose to undo.</summary>
    public static IDisposable BlockBackups()
    {
        ResetBackups();
        if (Directory.Exists(BackupService.Folder)) Directory.Delete(BackupService.Folder, recursive: true);
        File.WriteAllText(BackupService.Folder, "in the way");
        return new Unblock();
    }

    private sealed class Unblock : IDisposable
    {
        public void Dispose()
        {
            if (File.Exists(BackupService.Folder)) File.Delete(BackupService.Folder);
        }
    }

    /// <summary>Points the protocol service at a temporary folder (with files written from the built-in ones); dispose to restore.</summary>
    public static IDisposable ProtocolFolder(out string folder)
    {
        var scope = new ProtocolScope();
        folder = TestProtocolService.Folder;
        return scope;
    }

    private sealed class ProtocolScope : IDisposable
    {
        private readonly string _previous = TestProtocolService.Folder;

        public ProtocolScope()
        {
            TestProtocolService.Folder = Path.Combine(TestEnvironment.Root, "protocols_" + Guid.NewGuid().ToString("N"));
            TestProtocolService.Reload();
        }

        public void Dispose()
        {
            TestProtocolService.Folder = _previous;
            TestProtocolService.Reload();
        }
    }
}
