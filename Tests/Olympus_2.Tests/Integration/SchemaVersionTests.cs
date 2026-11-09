using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The schema version in <c>PRAGMA user_version</c>: a database at <see cref="DatabaseSchema.Version"/> skips the
/// schema steps at start-up. Each test builds a raw database of its own (not the stamped test template).
/// </summary>
public class SchemaVersionTests
{
    /// <summary>A new, empty database file as the current one; dispose to switch back and delete it.</summary>
    private sealed class RawDatabase : IDisposable
    {
        private readonly string _previousPath = GlobalConfig.dbLocation_test;
        private readonly string _previousState = GlobalConfig.appState;
        private readonly User? _previousUser = GlobalConfig.currentUser;

        public RawDatabase()
        {
            SuiteSeeder.ResetState();
            GlobalConfig.currentUser = null;
            GlobalConfig.appState = "Design";
            GlobalConfig.dbLocation_test = Path.Combine(TestEnvironment.Root, $"raw_{Guid.NewGuid():N}.db");
        }

        public SqliteConnection Open()
        {
            var c = new SqliteConnection(GlobalConfig.ConnectionString);
            c.Open();
            return c;
        }

        public long Scalar(string sql)
        {
            using var c = Open();
            return Db.ScalarLong(c, sql);
        }

        public void Execute(string sql)
        {
            using var c = Open();
            Db.Execute(c, sql);
        }

        public void Dispose()
        {
            var path = GlobalConfig.dbLocation_test;
            GlobalConfig.dbLocation_test = _previousPath;
            GlobalConfig.appState = _previousState;
            GlobalConfig.currentUser = _previousUser;
            SuiteSeeder.ResetState();
            SqliteConnection.ClearAllPools();
            foreach (var file in new[] { path, path + "-wal", path + "-shm" })
                if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public void Fresh_database_is_stamped_with_the_schema_version()
    {
        using var db = new RawDatabase();
        DatabaseSchema.EnsureCreated();
        Assert.Equal(DatabaseSchema.Version, db.Scalar("PRAGMA user_version"));
    }

    [Fact]
    public void Second_start_at_the_same_version_takes_the_fast_path()
    {
        using var db = new RawDatabase();
        DatabaseSchema.EnsureCreated();
        Assert.False(DatabaseSchema.LastRunWasFastPath);
        DatabaseSchema.EnsureCreated();
        Assert.True(DatabaseSchema.LastRunWasFastPath);
    }

    [Fact]
    public void Schema_hash_matches()
    {
        using var db = new RawDatabase();
        DatabaseSchema.EnsureCreated();

        using var c = db.Open();
        var rows = Db.Query(c, "SELECT type, name, tbl_name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' ORDER BY type, name",
            r => string.Join("|", r.Str(0), r.Str(1), r.Str(2), Regex.Replace(r.Str(3) ?? string.Empty, @"\s+", " ").Trim()));
        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", rows))));

        Assert.True(actual == DatabaseSchema.SchemaHash,
            $"The schema changed: raise DatabaseSchema.Version and set SchemaHash to {actual}.");
    }

    [Fact]
    public void Older_version_number_takes_the_full_path()
    {
        using var db = new RawDatabase();
        DatabaseSchema.EnsureCreated();
        db.Execute("PRAGMA user_version = 0");
        db.Execute("DROP INDEX IX_Units_Site");

        DatabaseSchema.EnsureCreated();

        Assert.False(DatabaseSchema.LastRunWasFastPath);
        Assert.Equal(1, db.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'IX_Units_Site'"));
        Assert.Equal(DatabaseSchema.Version, db.Scalar("PRAGMA user_version"));
    }

    [Fact]
    public void Newer_version_number_takes_the_full_path_and_keeps_its_number()
    {
        using var db = new RawDatabase();
        DatabaseSchema.EnsureCreated();
        var newer = DatabaseSchema.Version + 5;
        db.Execute($"PRAGMA user_version = {newer}");

        DatabaseSchema.EnsureCreated();

        Assert.False(DatabaseSchema.LastRunWasFastPath);
        Assert.Equal(newer, db.Scalar("PRAGMA user_version"));
    }

    [Fact]
    public void Fast_path_still_links_units_to_reference_models()
    {
        using var db = new RawDatabase();
        DatabaseSchema.EnsureCreated();
        db.Execute("""
                   INSERT INTO ReferenceUnitModels (Modality, Make, Model) VALUES ('CT', 'GE', 'Revolution');
                   INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber) VALUES ('1', 'CT', 'GE', 'Revolution', 'A');
                   """);

        DatabaseSchema.EnsureCreated();

        Assert.True(DatabaseSchema.LastRunWasFastPath);
        Assert.Equal(1, db.Scalar("SELECT COUNT(*) FROM Units WHERE SerialNumber = 'A' AND ReferenceModelID IS NOT NULL"));
    }

    [Fact]
    public void Fast_path_still_seeds_the_administrator_into_an_empty_Users_table()
    {
        using var db = new RawDatabase();
        DatabaseSchema.EnsureCreated();
        db.Execute("DELETE FROM Users");

        DatabaseSchema.EnsureCreated();

        Assert.True(DatabaseSchema.LastRunWasFastPath);
        Assert.Equal(1, db.Scalar("SELECT COUNT(*) FROM Users"));
        Assert.Equal(1, db.Scalar($"SELECT COUNT(*) FROM Users WHERE Username = '{EquipmentManager.DefaultAdminUsername}'"));
    }

    [Fact]
    public void Fast_path_still_runs_the_suite_seed_when_asked()
    {
        using var db = new RawDatabase();
        DatabaseSchema.EnsureCreated();

        DatabaseSchema.EnsureCreated(includeSuites: true);

        Assert.True(DatabaseSchema.LastRunWasFastPath);
        Assert.Equal(1, db.Scalar("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'TestSuites'"));
    }

    /// <summary>
    /// Each lookup as its manager writes it (parameters bound), and the index it should use. Follow-ups, test session
    /// instruments and client sites by session or account need no index of their own: their table's key starts with
    /// that column.
    /// </summary>
    public static TheoryData<string, string> HotQueries => new()
    {
        {
            "IX_UnitReports_Unit",
            """
            SELECT ID, UnitID, Title, ReportType, ReportDate, FilePath, Notes, AddedBy, AddedDate
            FROM UnitReports WHERE UnitID = $id
            ORDER BY COALESCE(ReportDate, AddedDate) DESC, ID DESC
            """
        },
        {
            "IX_CalendarTasks_Start",
            """
            SELECT t.StartAt, t.EndAt
            FROM CalendarTasks t
            WHERE t.StartAt < $rangeEnd
              AND t.EndAt > $rangeStart
              AND ($viewerId IS NULL OR t.AssignedUserID = $viewerId)
            """
        },
    };

    [Theory]
    [MemberData(nameof(HotQueries))]
    public void Hot_queries_use_their_indexes(string index, string sql)
    {
        using var db = new RawDatabase();
        DatabaseSchema.EnsureCreated();

        using var c = db.Open();
        var parameters = new (string Name, object? Value)[]
        {
            ("$id", 1), ("$rangeStart", "2026-11-01T00:00:00"), ("$rangeEnd", "2026-12-01T00:00:00"), ("$viewerId", null)
        }.Where(p => sql.Contains(p.Name, StringComparison.Ordinal)).ToArray();
        var plan = string.Join("; ", Db.Query(c, "EXPLAIN QUERY PLAN " + sql, r => r.Str(3), parameters));

        Assert.Contains(index, plan, StringComparison.Ordinal);
    }
}
