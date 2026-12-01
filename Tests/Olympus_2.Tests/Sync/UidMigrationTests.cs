using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Sync;

/// <summary>Uid on every record table and the seeded rows (design OLY-19 §4.1, §4.5; Stage 1b).</summary>
public class UidTests
{
    private static long Count(SqliteConnection c, string sql, params (string Name, object? Value)[] p) => Db.ScalarLong(c, sql, p);

    /// <summary>One row with a dummy value in every NOT NULL column that has no default, naming no Uid.</summary>
    private static long InsertMinimalRow(SqliteConnection c, string table)
    {
        var columns = Db.Query(c, $"PRAGMA table_info({table})",
            r => (Name: r.GetString(1), Type: r.GetString(2).ToUpperInvariant(), NotNull: r.GetInt32(3) == 1, Default: r.Str(4), Pk: r.GetInt32(5) > 0));
        var names = new List<string>();
        var values = new List<string>();
        foreach (var column in columns.Where(col => col.NotNull && col.Default is null && !(col.Pk && col.Type == "INTEGER") && col.Name != "Uid"))
        {
            names.Add(column.Name);
            values.Add(column.Type.Contains("INT") ? "1" : column.Type.Contains("REAL") ? "1.5" : column.Type.Contains("BLOB") ? "zeroblob(1)" : $"'{table}'");
        }

        if (table == "PracticeBrand") Db.Execute(c, "DELETE FROM PracticeBrand");
        var sql = names.Count == 0
            ? $"INSERT INTO {table} DEFAULT VALUES"
            : $"INSERT INTO {table} ({string.Join(", ", names)}) VALUES ({string.Join(", ", values)})";
        Db.Execute(c, sql);
        return Db.ScalarLong(c, "SELECT last_insert_rowid()");
    }

    [Fact]
    public void Every_record_table_has_a_uid_column_and_every_Uid_table_a_unique_index_and_a_fill_trigger()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        foreach (var table in SyncSchema.Tables.Where(t => t.IsRecord))
        {
            Assert.True(Db.HasColumn(c, table.Name, "Uid"), $"{table.Name} has no Uid");
        }

        // ImageSeries and ImageAnnotations had a Uid before sync and keep their own index.
        foreach (var table in SyncSchema.UidTables)
            Assert.Equal(1, Count(c, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = $n AND tbl_name = $t",
                ("$n", $"UX_{table.Name}_Uid"), ("$t", table.Name)));

        foreach (var table in SyncSchema.UidTables)
            Assert.Equal(1, Count(c, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'trigger' AND name = $n",
                ("$n", $"sync_{table.Name}_ai")));   // the insert trigger fills the Uid (1c)
    }

    [Fact]
    public void A_row_inserted_without_a_uid_gets_one_in_every_Uid_table()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        // Tables that declare their own Uid (ImageSeries, ImageAnnotations, the simulated studies and reconstructions) make it NOT NULL.
        foreach (var table in SyncSchema.UidTables)
        {
            var rowid = InsertMinimalRow(c, table.Name);
            var uid = Db.Query(c, $"SELECT Uid FROM {table.Name} WHERE rowid = $r", r => r.Str(0), ("$r", rowid)).Single();
            Assert.True(SyncUid.IsValid(uid), $"{table.Name}: the new row's Uid is '{uid}'");
            Assert.Equal(0, Count(c, $"SELECT COUNT(*) FROM {table.Name} WHERE Uid IS NULL"));
        }
    }

    [Fact]
    public void A_trigger_does_not_change_last_insert_rowid_or_replace_a_given_uid()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        var given = SyncUid.New();
        Db.Execute(c, "INSERT INTO Sites (FacilityName, SiteName, AddressLine1, City, State, ZIP, Shortcode, Uid) VALUES ('f', 's', 'a', 'c', 'st', 'z', 'sc', $u)",
            ("$u", given));
        Assert.Equal(given, Db.Query(c, "SELECT Uid FROM Sites WHERE SiteName = 's'", r => r.Str(0)).Single());

        Db.Execute(c, "INSERT INTO Sites (FacilityName, SiteName, AddressLine1, City, State, ZIP, Shortcode) VALUES ('f', 't', 'a', 'c', 'st', 'z', 'sc')");
        Assert.Equal(Db.ScalarLong(c, "SELECT ID FROM Sites WHERE SiteName = 't'"), Db.ScalarLong(c, "SELECT last_insert_rowid()"));
    }

    [Fact]
    public void The_default_administrator_has_the_same_uid_on_every_installation()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        Assert.Equal(SyncUid.Deterministic("Users", "Admin"),
            Db.Query(c, "SELECT Uid FROM Users WHERE Username = 'Admin'", r => r.Str(0)).Single());
    }

    [Fact]
    public void A_renamed_administrator_is_not_seeded_again()
    {
        using var db = TestDatabase.Create();
        using (var c = db.Open()) Db.Execute(c, "UPDATE Users SET Username = 'chief' WHERE Username = 'Admin'");

        DatabaseSchema.EnsureCreated();

        using var check = db.Open();
        Assert.Equal(0, Count(check, "SELECT COUNT(*) FROM Users WHERE Username = 'Admin'"));
        Assert.Equal(1, Count(check, "SELECT COUNT(*) FROM Users"));
    }

    [Fact]
    public void The_administrator_is_seeded_into_an_empty_users_table_but_not_into_a_joined_database()
    {
        using var db = TestDatabase.Create();
        using (var c = db.Open()) Db.Execute(c, "DELETE FROM Users");
        DatabaseSchema.EnsureCreated();
        using (var c = db.Open())
        {
            Assert.Equal(1, Count(c, "SELECT COUNT(*) FROM Users WHERE Username = 'Admin'"));
            Assert.Equal(SyncUid.Deterministic("Users", "Admin"), Db.Query(c, "SELECT Uid FROM Users", r => r.Str(0)).Single());

            Db.Execute(c, "DELETE FROM Users");
            Db.Execute(c, "CREATE TABLE IF NOT EXISTS SyncState (Key TEXT NOT NULL PRIMARY KEY, Value TEXT)");
            Db.Execute(c, "INSERT OR REPLACE INTO SyncState (Key, Value) VALUES ('Joined', '1')");
        }

        DatabaseSchema.EnsureCreated();
        using var check = db.Open();
        Assert.Equal(0, Count(check, "SELECT COUNT(*) FROM Users"));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("true")]
    [InlineData("True")]
    public void A_joined_database_is_not_given_an_administrator(string joined)
    {
        using var db = TestDatabase.Create();
        using (var c = db.Open())
        {
            Db.Execute(c, "DELETE FROM Users");
            Db.Execute(c, "CREATE TABLE IF NOT EXISTS SyncState (Key TEXT NOT NULL PRIMARY KEY, Value TEXT)");
            Db.Execute(c, "INSERT OR REPLACE INTO SyncState (Key, Value) VALUES ('Joined', $v)", ("$v", joined));
        }

        DatabaseSchema.EnsureCreated();

        using var check = db.Open();
        Assert.Equal(0, Count(check, "SELECT COUNT(*) FROM Users"));
    }

    [Fact]
    public void A_follow_up_whose_session_or_verification_is_missing_gets_a_random_valid_uid()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        using var t = c.BeginTransaction();
        var missingSession = SyncStore.TestIssueUid(t, 999, "CT-01");
        var missingVerification = SyncStore.TestIssueUid(t, 0, "verification:77:north-wall");
        var notAVerification = SyncStore.TestIssueUid(t, 0, "free text");

        Assert.All(new[] { missingSession, missingVerification, notAVerification }, uid => Assert.True(SyncUid.IsValid(uid), uid));
        Assert.NotEqual(missingSession, SyncStore.TestIssueUid(t, 999, "CT-01"));
        Assert.NotEqual(SyncUid.Deterministic("TestIssues", "verification:77:north-wall"), missingVerification);
    }

    [Fact]
    public void A_suite_version_and_release_a_person_made_keep_a_random_uid_and_the_systems_get_the_computed_one()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using (var c = db.Open())
        {
            Db.Execute(c, """
                          UPDATE TestSuiteVersions SET Uid = NULL, CreatedBy = 'alice'
                          WHERE SuiteID = (SELECT ID FROM TestSuites WHERE Modality = $m)
                          """, ("$m", Modalities.CT));
            Db.Execute(c, """
                          UPDATE TestSuiteVersions SET Uid = NULL
                          WHERE SuiteID = (SELECT ID FROM TestSuites WHERE Modality = $m)
                          """, ("$m", Modalities.MRI));
            Db.Execute(c, "UPDATE Releases SET Uid = NULL, CreatedBy = 'alice'");
        }

        SyncStore.EnsureSchema();

        using var check = db.Open();
        string VersionUid(string modality) => Db.Query(check, """
                                                               SELECT v.Uid FROM TestSuiteVersions v JOIN TestSuites s ON s.ID = v.SuiteID
                                                               WHERE s.Modality = $m
                                                               """, r => r.Str(0), ("$m", modality)).Single()!;
        Assert.Equal(SyncStore.SuiteVersionUid(Modalities.MRI, 1), VersionUid(Modalities.MRI));
        Assert.True(SyncUid.IsValid(VersionUid(Modalities.CT)));
        Assert.NotEqual(SyncStore.SuiteVersionUid(Modalities.CT, 1), VersionUid(Modalities.CT));
        var release = Db.Query(check, "SELECT Uid FROM Releases", r => r.Str(0)).Single();
        Assert.True(SyncUid.IsValid(release));
        Assert.NotEqual(SyncStore.Seeded("Releases", SuiteSeeder.ImportedReleaseName), release);
    }

    [Fact]
    public void Units_are_linked_to_the_reference_model_with_the_lowest_uid_not_the_lowest_id()
    {
        using var db = TestDatabase.Create();
        using var c = db.Open();
        Db.Execute(c, "INSERT INTO ReferenceUnitModels (ID, Modality, Make, Model, Uid) VALUES (1, 'CT', 'Acme', 'Scan 1', 'ffffffffffffffffffffffffffffffff')");
        Db.Execute(c, "INSERT INTO ReferenceUnitModels (ID, Modality, Make, Model, Uid) VALUES (2, 'CT', 'Acme', 'Scan 1', '00000000000000000000000000000001')");
        Db.Execute(c, "INSERT INTO Units (ID, SiteID, Modality, Make, Model, SerialNumber) VALUES (1, '1', 'CT', 'acme', ' scan 1 ', 'SN-1')");

        Assert.Equal(1, DatabaseSchema.LinkUnitsToReferenceModels());
        Assert.Equal(2, Db.ScalarLong(c, "SELECT ReferenceModelID FROM Units WHERE ID = 1"));
    }

    [Fact]
    public void Seeded_suites_versions_release_and_default_have_computed_uids_and_fixed_dates()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        using var c = db.Open();
        var modality = Modalities.All[0];
        Assert.Equal(SyncUid.Deterministic("TestSuites", modality),
            Db.Query(c, "SELECT Uid FROM TestSuites WHERE Modality = $m", r => r.Str(0), ("$m", modality)).Single());
        Assert.Equal(SyncUid.Deterministic("TestSuiteVersions", modality + ":1"),
            Db.Query(c, "SELECT v.Uid FROM TestSuiteVersions v JOIN TestSuites s ON s.ID = v.SuiteID WHERE s.Modality = $m AND v.VersionNumber = 1",
                r => r.Str(0), ("$m", modality)).Single());
        Assert.Equal(SyncUid.Deterministic("Releases", SuiteSeeder.ImportedReleaseName),
            Db.Query(c, "SELECT Uid FROM Releases WHERE Name = $n", r => r.Str(0), ("$n", SuiteSeeder.ImportedReleaseName)).Single());
        Assert.Equal(SyncUid.Deterministic("AppSettings", "DefaultReleaseID"),
            Db.Query(c, "SELECT Uid FROM AppSettings WHERE Key = 'DefaultReleaseID'", r => r.Str(0)).Single());

        // A fixed payload: the same dates and author on every installation.
        var seeded = SuiteSeeder.SeedDate.ToString("O");
        Assert.Equal(0, Count(c, "SELECT COUNT(*) FROM TestSuites WHERE CreatedDate <> $d OR CreatedBy <> 'system'", ("$d", seeded)));
        Assert.Equal(0, Count(c, "SELECT COUNT(*) FROM TestSuiteVersions WHERE CreatedDate <> $d OR PublishedDate <> $d OR ModifiedDate <> $d OR PublishedBy <> 'system'", ("$d", seeded)));
        Assert.Equal(0, Count(c, "SELECT COUNT(*) FROM Releases WHERE CreatedDate <> $d OR PublishedDate <> $d OR CreatedBy <> 'system'", ("$d", seeded)));
    }

    [Fact]
    public void A_standard_interval_has_a_uid_computed_from_its_modality()
    {
        using var db = TestDatabase.Create();
        TestSchedule.SetInterval(Modalities.CT, 12);
        TestSchedule.SetInterval(Modalities.CT, 6);                              // an update keeps the row and its Uid

        using var c = db.Open();
        Assert.Equal(SyncUid.Deterministic("TestIntervals", "ct"), Db.Query(c, "SELECT Uid FROM TestIntervals", r => r.Str(0)).Single());
    }

    [Fact]
    public void An_audit_entry_names_its_record_by_uid()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        using var c = db.Open();
        Assert.True(Count(c, "SELECT COUNT(*) FROM AuditLog WHERE Entity = 'Site' AND EntityUid IS NOT NULL") > 0);
        Assert.Equal(0, Count(c, """
                                 SELECT COUNT(*) FROM AuditLog a
                                 WHERE a.Entity = 'Site' AND a.EntityUid IS NOT (SELECT s.Uid FROM Sites s WHERE CAST(s.ID AS TEXT) = a.EntityID)
                                 """));
    }
}
