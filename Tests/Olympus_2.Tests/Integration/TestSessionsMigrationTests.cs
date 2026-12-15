using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// A database made before signing, versions and retests has a <c>TestSessions</c> table without five columns.
/// <see cref="TestManager.CreateTables"/> must add them and keep the old rows (OLY-78 audit H3).
/// </summary>
public class TestSessionsMigrationTests
{
    private static readonly string[] AddedColumns = ["Version", "SignedBy", "SignedCredentials", "SignedDate", "RetestOfSessionID"];

    /// <summary>Replaces the current <c>TestSessions</c> table with the one the first release made, holding one row.</summary>
    private static void MakeOldSchema(TestDatabase db)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
                          DROP TABLE TestSessions;
                          CREATE TABLE TestSessions (
                              ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                              UnitID  INTEGER NOT NULL,
                              UnitType  TEXT NOT NULL,
                              ProtocolName  TEXT,
                              ProtocolVersion  INTEGER NOT NULL DEFAULT 1,
                              TestDate  TEXT NOT NULL,
                              TestType  TEXT,
                              Physicist  TEXT,
                              Status  TEXT NOT NULL,
                              OverallResult  TEXT,
                              Notes  TEXT,
                              CreatedDate  TEXT,
                              ModifiedDate  TEXT);
                          INSERT INTO TestSessions (ID, UnitID, UnitType, ProtocolName, ProtocolVersion, TestDate, TestType, Physicist, Status, OverallResult, Notes)
                          VALUES (41, 7, 'Radiographic', 'Old protocol', 2, '2024-05-06T00:00:00', 'Annual survey', 'Dr Old', 'Complete', 'Pass', 'Made before signing');
                          """;
        cmd.ExecuteNonQuery();
    }

    private static List<string> Columns(TestDatabase db)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT name FROM pragma_table_info('TestSessions')";
        using var reader = cmd.ExecuteReader();
        var names = new List<string>();
        while (reader.Read()) names.Add(reader.GetString(0));
        return names;
    }

    [Fact]
    public void Migration_adds_the_five_columns_and_keeps_the_old_row_unsigned_at_version_1()
    {
        using var db = TestDatabase.Create();
        MakeOldSchema(db);
        foreach (var added in AddedColumns) Assert.DoesNotContain(added, Columns(db));

        TestManager.CreateTables();

        var columns = Columns(db);
        foreach (var added in AddedColumns) Assert.Contains(added, columns);

        var session = TestManager.GetSession(41)!;
        Assert.NotNull(session);
        Assert.Equal(7, session.UnitId);
        Assert.Equal("Old protocol", session.ProtocolName);
        Assert.Equal(2, session.ProtocolVersion);
        Assert.Equal(new DateTime(2024, 5, 6), session.TestDate);
        Assert.Equal("Dr Old", session.Physicist);
        Assert.Equal(TestSession.Complete, session.Status);
        Assert.Equal("Pass", session.OverallResult);
        Assert.Equal("Made before signing", session.Notes);
        Assert.Equal(1, session.Version);
        Assert.Null(session.SignedBy);
        Assert.Null(session.SignedCredentials);
        Assert.Null(session.SignedDate);
        Assert.False(session.IsSigned);
        Assert.Null(session.RetestOfSessionId);
        Assert.Single(TestManager.GetSessions(7));
    }

    [Fact]
    public void Migration_adds_the_import_columns_and_no_old_test_becomes_an_imported_one()
    {
        using var db = TestDatabase.Create();
        MakeOldSchema(db);

        TestManager.CreateTables();

        foreach (var added in new[] { "ImportID", "ImportedDate", "ImportedByUserID", "ImportedBy", "OriginalDateText", "ComparedImports" }) Assert.Contains(added, Columns(db));
        var session = TestManager.GetSession(41)!;
        Assert.False(session.IsImported);
        Assert.Equal(TestSession.Complete, session.Status);
    }

    [Fact]
    public void Running_the_migration_again_changes_nothing()
    {
        using var db = TestDatabase.Create();
        MakeOldSchema(db);
        TestManager.CreateTables();
        var once = Columns(db);

        TestManager.CreateTables();

        Assert.Equal(once, Columns(db));
        Assert.Single(TestManager.GetSessions(7));
    }

    [Fact]
    public void A_migrated_old_row_can_be_signed()
    {
        using var db = TestDatabase.Create();
        MakeOldSchema(db);
        TestManager.CreateTables();
        SyncStore.EnsureSchema();   // the app's start runs it after every table: it adds the Uid that a signature reads

        TestManager.Sign(41, "Dr New", "DABR", new DateTime(2026, 1, 2));

        var session = TestManager.GetSession(41)!;
        Assert.True(session.IsSigned);
        Assert.Equal("Dr New", session.SignedBy);
        Assert.Equal("DABR", session.SignedCredentials);
    }
}
