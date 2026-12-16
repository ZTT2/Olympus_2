using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Sync;

/// <summary>
/// An older database, rebuilt from a frozen schema dump plus hand-written rows, is upgraded by
/// <see cref="DatabaseSchema.EnsureCreated(bool)"/> (design OLY-19 §4.4, §16.2). The schema files are written by
/// <c>Fixtures/make_schema_fixture.py</c> from one commit each; the rows are in <c>Fixtures/fixture-data.sql</c>.
/// </summary>
public class FixtureMigrationTests(FixtureMigrationTests.MigratedDatabases migrated, ITestOutputHelper output)
    : IClassFixture<FixtureMigrationTests.MigratedDatabases>
{
    /// <summary>
    /// Each schema file loaded with the fixture rows and upgraded once for the whole class. Only the tests that
    /// merely inspect the upgraded result use these; a test about the act of upgrading (a second start, the backup,
    /// the time taken, a changed row, the schema comparison) upgrades a database of its own.
    /// </summary>
    public sealed class MigratedDatabases : IDisposable
    {
        private readonly List<TestDatabase> _databases = [];
        private readonly Dictionary<string, (TestDatabase Db, Dictionary<string, long> RowCountsBefore)> _bySchema = new();
        private readonly Dictionary<string, List<UpgradeCopy>> _copiesBySchema = new();
        private HashSet<string>? _newDatabaseSchema;

        /// <summary>A before-upgrade backup the first start took, as it was when taken.</summary>
        public sealed record UpgradeCopy(string FileName, bool IsAutomatic, bool HasUid);

        public MigratedDatabases()
        {
            foreach (var schema in new[] { "schema-640dd9b.sql", "schema-post-oly17.sql" })
            {
                var db = OldDatabase(schema);
                _databases.Add(db);
                Dictionary<string, long> before;
                using (var c = db.Open()) before = RowCounts(c);
                var known = PreUpgradeBackups().Select(b => b.Path).ToHashSet();
                DatabaseSchema.EnsureCreated(includeSuites: true);
                _copiesBySchema[schema] = PreUpgradeBackups().Where(b => !known.Contains(b.Path)).Select(b =>
                {
                    using var copy = new SqliteConnection(TestEnvironment.ConnectionStringFor(b.Path, readOnly: true));
                    copy.Open();
                    return new UpgradeCopy(b.FileName, b.IsAutomatic, Db.HasColumn(copy, "Sites", "Uid"));
                }).ToList();
                _bySchema[schema] = (db, before);
            }
        }

        /// <summary>The before-upgrade copies the first start of <paramref name="schema"/> added to the Backups folder.</summary>
        public IReadOnlyList<UpgradeCopy> UpgradeCopies(string schema) => _copiesBySchema[schema];

        /// <summary>The tables, columns, indexes and triggers of a database built as a first start builds it (made once).</summary>
        public HashSet<string> NewDatabaseSchema()
        {
            if (_newDatabaseSchema is not null) return _newDatabaseSchema;
            using var created = TestDatabase.Create(includeSuites: true, fromEmpty: true);
            using var c = created.Open();
            return _newDatabaseSchema = DumpSchema(c);
        }

        /// <summary>Points the current database at the shared upgraded one: another class may have switched it since.</summary>
        public TestDatabase For(string schema, out Dictionary<string, long> rowCountsBefore)
        {
            var (db, before) = _bySchema[schema];
            GlobalConfig.dbLocation_test = db.Path;
            GlobalConfig.currentUser = null;
            rowCountsBefore = before;
            return db;
        }

        public void Dispose()
        {
            for (var i = _databases.Count - 1; i >= 0; i--) _databases[i].Dispose();   // each restores the path it replaced
        }
    }

    public static TheoryData<string> Schemas => new() { "schema-640dd9b.sql", "schema-post-oly17.sql" };

    private static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>A database file made from the fixture, left as an old installation would have it.</summary>
    private static TestDatabase OldDatabase(string schema, bool withData = true)
    {
        var db = TestDatabase.Create();
        foreach (var file in new[] { db.Path, db.Path + "-wal", db.Path + "-shm" }) DeleteOnceFree(file);
        using (var c = db.Open())
        {
            Db.Execute(c, File.ReadAllText(FixturePath(schema)));
            if (withData) Db.Execute(c, File.ReadAllText(FixturePath("fixture-data.sql")));
        }

        SqliteConnection.ClearAllPools();
        return db;
    }

    /// <summary>Deletes a database file. Work that an earlier test left in the background can still read the current database for a moment.</summary>
    private static void DeleteOnceFree(string file)
    {
        for (var attempt = 1; ; attempt++)
        {
            SqliteConnection.ClearAllPools();   // closes only the connections that are not in use
            try
            {
                File.Delete(file);
                return;
            }
            catch (IOException) when (attempt < 50)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static List<BackupInfo> PreUpgradeBackups() =>
        BackupService.GetBackups().Where(b => b.FileName.StartsWith(SyncStore.PreUpgradePrefix)).ToList();

    private static HashSet<string> DumpSchema(SqliteConnection c)
    {
        var lines = new HashSet<string>();
        foreach (var table in Db.Query(c, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'", r => r.GetString(0)))
            foreach (var column in Db.Query(c, $"PRAGMA table_info({table})", r => $"{table}.{r.GetString(1)} {r.GetString(2)} notnull={r.GetInt32(3)} default={r.Str(4)} pk={r.GetInt32(5)}"))
                lines.Add(column);
        foreach (var name in Db.Query(c, "SELECT type || ' ' || name || ' on ' || tbl_name FROM sqlite_master WHERE type IN ('index', 'trigger') AND name NOT LIKE 'sqlite_%'", r => r.GetString(0)))
            lines.Add(name);
        return lines;
    }

    private static Dictionary<string, long> RowCounts(SqliteConnection c) =>
        Db.Query(c, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'", r => r.GetString(0))
            .ToDictionary(t => t, t => Db.ScalarLong(c, $"SELECT COUNT(*) FROM {t}"));

    private static string Uid(SqliteConnection c, string sql) => Db.Query(c, sql, r => r.Str(0)).Single()!;

    [Theory]
    [MemberData(nameof(Schemas))]
    public void An_old_database_gets_a_uid_on_every_row_without_losing_data(string schema)
    {
        var db = migrated.For(schema, out var before);
        using var after = db.Open();
        var counts = RowCounts(after);
        foreach (var (table, count) in before)
            Assert.True(counts[table] >= count, $"{table} lost rows: {count} → {counts[table]}");
        foreach (var table in SyncSchema.Tables.Where(t => t.IsRecord && counts.ContainsKey(t.Name)))
        {
            Assert.Equal(0, Db.ScalarLong(after, $"SELECT COUNT(*) FROM {table.Name} WHERE Uid IS NULL"));
            Assert.Equal(counts[table.Name], Db.ScalarLong(after, $"SELECT COUNT(DISTINCT Uid) FROM {table.Name}"));
            Assert.All(Db.Query(after, $"SELECT Uid FROM {table.Name}", r => r.Str(0)), uid => Assert.True(SyncUid.IsValid(uid), $"{table.Name}: {uid}"));
        }

        Assert.Equal(SyncStore.SchemaVersion, Db.ScalarLong(after, "PRAGMA user_version"));
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void A_renamed_administrator_stays_the_only_account_and_intervals_get_computed_uids(string schema)
    {
        var db = migrated.For(schema, out _);

        using var c = db.Open();
        Assert.Equal(3, Db.ScalarLong(c, "SELECT COUNT(*) FROM Users"));
        Assert.Equal(0, Db.ScalarLong(c, "SELECT COUNT(*) FROM Users WHERE Username = 'Admin'"));
        Assert.Equal(SyncUid.Deterministic("TestIntervals", "ct"), Uid(c, "SELECT Uid FROM TestIntervals WHERE Modality = 'CT'"));
        Assert.Equal(SyncUid.Deterministic("TestIntervals", "mri"), Uid(c, "SELECT Uid FROM TestIntervals WHERE Modality = 'MRI'"));
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void An_old_administrator_row_gets_the_computed_uid(string schema)
    {
        using var db = OldDatabase(schema);
        using (var c = db.Open()) Db.Execute(c, "UPDATE Users SET Username = 'Admin' WHERE ID = 1");

        DatabaseSchema.EnsureCreated(includeSuites: true);

        using var check = db.Open();
        Assert.Equal(SyncUid.Deterministic("Users", "Admin"), Uid(check, "SELECT Uid FROM Users WHERE ID = 1"));
        Assert.Equal(3, Db.ScalarLong(check, "SELECT COUNT(*) FROM Users"));
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void Units_are_linked_to_a_reference_model_with_the_same_make_and_model_during_the_upgrade(string schema)
    {
        var db = migrated.For(schema, out _);

        using var c = db.Open();
        var linked = Db.Query(c, "SELECT ReferenceModelID FROM Units WHERE ID = 1", r => r.Str(0)).Single();
        Assert.Contains(linked, new string?[] { "1", "2" });                // both models match; which one is chosen is UidTests' subject
        Assert.Null(Db.Query(c, "SELECT ReferenceModelID FROM Units WHERE ID = 2", r => r.Str(0)).Single());   // no model for Other Mag 3
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void Follow_ups_get_uids_computed_from_their_session_or_verification(string schema)
    {
        var db = migrated.For(schema, out _);

        using var c = db.Open();
        var sessionUid = Uid(c, "SELECT Uid FROM TestSessions WHERE ID = 1");
        var verificationUid = Uid(c, "SELECT Uid FROM ShieldingVerifications WHERE ID = 1");
        Assert.Equal(SyncUid.Deterministic("TestIssues", $"{sessionUid}:CT-01"), Uid(c, "SELECT Uid FROM TestIssues WHERE ID = 1"));
        Assert.Equal(SyncUid.Deterministic("TestIssues", $"verification:{verificationUid}:north-wall"), Uid(c, "SELECT Uid FROM TestIssues WHERE ID = 2"));
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void Audit_entries_point_at_records_that_still_exist(string schema)
    {
        var db = migrated.For(schema, out _);

        using var c = db.Open();
        Assert.Equal(Uid(c, "SELECT Uid FROM Sites WHERE ID = 1"), Uid(c, "SELECT EntityUid FROM AuditLog WHERE ID = 1"));
        Assert.Equal(Uid(c, "SELECT Uid FROM Units WHERE ID = 1"), Uid(c, "SELECT EntityUid FROM AuditLog WHERE ID = 2"));
        Assert.Equal(Uid(c, "SELECT Uid FROM TestSessions WHERE ID = 1"), Uid(c, "SELECT EntityUid FROM AuditLog WHERE ID = 3"));
        Assert.Null(Db.Query(c, "SELECT EntityUid FROM AuditLog WHERE ID = 4", r => r.Str(0)).Single());   // site 99 was deleted
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void An_old_daily_QC_check_gets_Monday_to_Friday_as_its_working_days(string schema)
    {
        var db = migrated.For(schema, out _);
        using var c = db.Open();

        Assert.Equal(31, Db.ScalarLong(c, "SELECT WorkingDays FROM QcChecks WHERE ID = 1"));   // WP-16 (N5): 'Water phantom', Daily
        Assert.Equal("Water phantom", Db.Query(c, "SELECT Name FROM QcChecks WHERE ID = 1", r => r.Str(0)).Single());
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void An_old_test_session_keeps_the_original_formula_rules(string schema)
    {
        var db = migrated.For(schema, out _);
        using var c = db.Open();

        Assert.True(Db.HasColumn(c, "TestSessions", "FormulaRules"));   // WP-69: NULL is the original rules, no back-fill
        Assert.True(Db.ScalarLong(c, "SELECT COUNT(*) FROM TestSessions") > 0);
        Assert.Equal(0, Db.ScalarLong(c, "SELECT COUNT(*) FROM TestSessions WHERE FormulaRules IS NOT NULL"));
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void A_second_start_changes_nothing(string schema)
    {
        var db = migrated.For(schema, out _);
        Dictionary<string, List<string?>> first;
        using (var c = db.Open())
            first = SyncSchema.Tables.Where(t => t.IsRecord).ToDictionary(t => t.Name,
                t => Db.Query(c, $"SELECT Uid FROM {t.Name} ORDER BY rowid", r => r.Str(0)));
        var backups = BackupService.GetBackups().Count;

        DatabaseSchema.EnsureCreated(includeSuites: true);

        using var again = db.Open();
        foreach (var (table, uids) in first)
            Assert.Equal(uids, Db.Query(again, $"SELECT Uid FROM {table} ORDER BY rowid", r => r.Str(0)));
        Assert.Equal(backups, BackupService.GetBackups().Count);
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void A_database_with_data_is_backed_up_once_before_the_change_and_the_backup_is_kept(string schema)
    {
        var copy = Assert.Single(migrated.UpgradeCopies(schema));
        Assert.False(copy.IsAutomatic);                                    // manual kind: pruning keeps it
        Assert.False(copy.HasUid);                                         // taken before the change

        migrated.For(schema, out _);
        var copies = PreUpgradeBackups().Count;
        DatabaseSchema.EnsureCreated(includeSuites: true);                 // a second start takes no second copy
        Assert.Equal(copies, PreUpgradeBackups().Count);
    }

    [Fact]
    public void A_failed_backup_does_not_stop_the_upgrade()
    {
        using var db = OldDatabase("schema-post-oly17.sql");
        using (Suites.SuiteTestHelpers.BlockBackups())
            DatabaseSchema.EnsureCreated(includeSuites: true);

        using var c = db.Open();
        Assert.Equal(0, Db.ScalarLong(c, "SELECT COUNT(*) FROM Sites WHERE Uid IS NULL"));
        Assert.Equal(2, Db.ScalarLong(c, "SELECT COUNT(*) FROM Sites"));
        Assert.Equal(SyncStore.SchemaVersion, Db.ScalarLong(c, "PRAGMA user_version"));
    }

    [Fact]
    public void A_new_database_is_not_backed_up()
    {
        var before = BackupService.GetBackups().Count(b => b.FileName.StartsWith(SyncStore.PreUpgradePrefix));
        using var db = TestDatabase.Create(includeSuites: true, fromEmpty: true);
        Assert.Equal(before, BackupService.GetBackups().Count(b => b.FileName.StartsWith(SyncStore.PreUpgradePrefix)));
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void A_migrated_database_has_the_same_schema_as_a_new_one(string schema)
    {
        var fresh = migrated.NewDatabaseSchema();
        var db = migrated.For(schema, out _);
        using var c = db.Open();
        var other = DumpSchema(c);

        Assert.Empty(fresh.Except(other));
        Assert.Empty(other.Except(fresh));
    }

    /// <summary>Every table that gains columns after its CREATE TABLE (the <c>Db.EnsureColumns</c> sites), so their column order is pinned.</summary>
    private static readonly string[] OrderedTables =
    [
        "AuditLog", "CalendarTasks", "DoseReports", "ImageAnnotations", "ImageSeriesFiles", "QcChecks", "ReleaseItems",
        "ShieldingBarriers", "ShieldingDesigns", "ShieldingVerificationBarriers", "ShieldingVerificationPoints",
        "ShieldingVerifications", "TestInstruments", "TestIssues", "TestSessions", "Units",
    ];

    private static string ColumnOrder(SqliteConnection c) => string.Join("\n", OrderedTables.Select(t =>
        t + ": " + string.Join(", ", Db.Query(c, $"PRAGMA table_info({t})", r => r.GetString(1)))));

    [Fact]
    public void A_new_database_has_its_added_columns_in_the_recorded_order()
    {
        using var created = TestDatabase.Create(includeSuites: true, fromEmpty: true);
        using var c = created.Open();
        Assert.Equal(FixtureColumnOrder.NewDatabase.ReplaceLineEndings("\n"), ColumnOrder(c));
    }

    [Theory]
    [MemberData(nameof(Schemas))]
    public void A_migrated_database_has_its_added_columns_in_the_recorded_order(string schema)
    {
        var db = migrated.For(schema, out _);
        using var c = db.Open();
        Assert.Equal(FixtureColumnOrder.Migrated(schema).ReplaceLineEndings("\n"), ColumnOrder(c));
    }

    [Fact]
    public void A_large_audit_log_migrates_in_reasonable_time()
    {
        using var db = OldDatabase("schema-post-oly17.sql");
        using (var c = db.Open())
            Db.Execute(c, """
                          WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 50000)
                          INSERT INTO AuditLog (At, UserName, Entity, EntityID, Action, Field, OldValue, NewValue)
                          SELECT '2026-01-01T00:00:00.0000000Z', 'chief', CASE i % 3 WHEN 0 THEN 'Site' WHEN 1 THEN 'Unit' ELSE 'TestSession' END,
                                 CAST(i % 2 + 1 AS TEXT), 'Changed', 'Notes', 'old', 'new'
                          FROM n
                          """);

        var clock = Stopwatch.StartNew();
        DatabaseSchema.EnsureCreated(includeSuites: true);
        clock.Stop();

        output.WriteLine($"Sync schema migration of a database with 50,000 audit entries: {clock.Elapsed.TotalSeconds:F2} s");
        using var check = db.Open();
        Assert.Equal(0, Db.ScalarLong(check, "SELECT COUNT(*) FROM AuditLog WHERE Uid IS NULL"));
        // Site 1-2 and unit 1-2 exist; of the sessions only 1 does, so exactly the TestSession entries of ID 2 stay unlinked.
        const string inserted = "FROM AuditLog WHERE UserName = 'chief' AND Action = 'Changed'";
        Assert.Equal(Db.ScalarLong(check, $"SELECT COUNT(*) {inserted} AND Entity = 'TestSession' AND EntityID = '2'"),
            Db.ScalarLong(check, $"SELECT COUNT(*) {inserted} AND EntityUid IS NULL"));
        Assert.True(Db.ScalarLong(check, $"SELECT COUNT(*) {inserted} AND EntityUid IS NOT NULL") > 40000);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"took {clock.Elapsed.TotalSeconds:F1} s");
    }
}
