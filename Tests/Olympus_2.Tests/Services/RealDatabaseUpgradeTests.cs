using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Services;

/// <summary>
/// The one-time encryption upgrade (D148) on a copy of a real database: set OLYMPUS_UPGRADE_DB to a copy of a plain
/// Olympus database (with its -wal file beside it, if any). The test copies it again into a folder of its own, runs
/// <see cref="DatabaseEncryption.Prepare"/>, compares every table's row count with the plain file, runs the schema step
/// over the encrypted file and reports the time. Skipped otherwise. Never point it at a live data folder.
/// </summary>
public class RealDatabaseUpgradeTests(ITestOutputHelper output)
{
    private const string Variable = "OLYMPUS_UPGRADE_DB";

    [Fact]
    public void A_copy_of_a_real_database_is_encrypted_with_every_row_and_then_upgrades()
    {
        var source = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(source), $"Set {Variable} to a copy of a plain database to run this check.");

        var appFolder = GlobalConfig.appFolder;
        var database = GlobalConfig.dbLocation_test;
        var key = GlobalConfig.databaseKey;
        var folder = Path.Combine(TestEnvironment.Root, "real_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            var db = Path.Combine(folder, "Olympus2_Test.db");
            File.Copy(source!, db);
            if (File.Exists(source + "-wal")) File.Copy(source + "-wal", db + "-wal");
            Assert.True(DatabaseEncryption.IsPlainFile(db), "The copy is not a plain database.");

            IReadOnlyDictionary<string, long> before;
            var plainCopy = Path.Combine(folder, "plain-reference.db");
            File.Copy(db, plainCopy);
            if (File.Exists(db + "-wal")) File.Copy(db + "-wal", plainCopy + "-wal");
            using (var c = Db.Open(Db.ConnectionStringFor(plainCopy, null, pooling: false)))
                before = DatabaseEncryption.TableCounts(c);

            DatabaseEncryption.ResetForTests();
            SqliteConnection.ClearAllPools();
            GlobalConfig.appFolder = folder;
            GlobalConfig.dbLocation_test = db;
            GlobalConfig.databaseKey = null;

            var watch = Stopwatch.StartNew();
            Assert.Equal(DatabaseLockState.Ready, DatabaseEncryption.Prepare(new InMemorySecrets(), DateTime.Now));
            var encrypt = watch.Elapsed;

            Assert.False(DatabaseEncryption.IsPlainFile(db));
            using (var c = Db.Open(Db.ConnectionStringFor(db, GlobalConfig.databaseKey, readOnly: true, pooling: false)))
            {
                Assert.Equal(["ok"], Db.Query(c, "PRAGMA integrity_check", r => r.Str(0) ?? ""));
                var after = DatabaseEncryption.TableCounts(c);
                Assert.Equal(before.OrderBy(p => p.Key), after.OrderBy(p => p.Key));
            }

            watch.Restart();
            DatabaseSchema.EnsureCreated(false);
            output.WriteLine($"{before.Count} tables, {before.Values.Sum()} rows, {new FileInfo(db).Length / 1024} KB: encrypted in {encrypt.TotalSeconds:0.0} s, schema step {watch.Elapsed.TotalSeconds:0.0} s");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            DatabaseEncryption.ResetForTests();
            GlobalConfig.appFolder = appFolder;
            GlobalConfig.dbLocation_test = database;
            GlobalConfig.databaseKey = key;
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }
}
