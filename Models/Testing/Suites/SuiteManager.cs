using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing.Suites;

/// <summary>
/// Storage of test suites and their versions (<c>TestSuites</c>, <c>TestSuiteVersions</c>). Step 2 holds
/// the tables, the reads and the low-level inserts the seeder uses; the lifecycle (draft, publish,
/// retire) comes with Step 4. Every read treats a missing table as "not set up yet" and answers empty
/// (spec §2.3, "Postponed state"), so nothing throws before the suite steps have run.
/// </summary>
public sealed class SuiteManager
{
    internal static void CreateTables(SqliteConnection connection)
    {
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestSuites (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   Modality  TEXT NOT NULL UNIQUE,
                                   Name  TEXT NOT NULL,
                                   Description  TEXT,
                                   CreatedDate  TEXT,
                                   CreatedBy  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS TestSuiteVersions (
                                   ID  INTEGER UNIQUE NOT NULL PRIMARY KEY AUTOINCREMENT,
                                   SuiteID  INTEGER NOT NULL,
                                   VersionNumber  INTEGER,
                                   State  TEXT NOT NULL,
                                   SchemaVersion  INTEGER NOT NULL,
                                   Definition  TEXT NOT NULL,
                                   ContentHash  TEXT,
                                   BasedOnVersionID  INTEGER,
                                   ChangeNote  TEXT,
                                   Source  TEXT,
                                   CreatedDate  TEXT,
                                   CreatedBy  TEXT,
                                   ModifiedDate  TEXT,
                                   PublishedDate  TEXT,
                                   PublishedBy  TEXT,
                                   RetiredDate  TEXT,
                                   RetiredBy  TEXT);
                               """);
        Db.Execute(connection, """
                               CREATE UNIQUE INDEX IF NOT EXISTS UX_TestSuiteVersions_Number ON TestSuiteVersions(SuiteID, VersionNumber);
                               CREATE UNIQUE INDEX IF NOT EXISTS UX_TestSuiteVersions_OneDraft ON TestSuiteVersions(SuiteID) WHERE State = 'Draft';
                               """);
    }

    private const string SuiteColumns = "ID, Modality, Name, Description, CreatedDate, CreatedBy";

    private const string VersionColumns =
        "ID, SuiteID, VersionNumber, State, SchemaVersion, Definition, ContentHash, BasedOnVersionID, ChangeNote, Source, " +
        "CreatedDate, CreatedBy, ModifiedDate, PublishedDate, PublishedBy, RetiredDate, RetiredBy";

    private static TestSuite ReadSuite(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), Modality = r.GetString(1), Name = r.GetString(2), Description = r.Str(3),
        CreatedDate = r.Date(4), CreatedBy = r.Str(5)
    };

    private static SuiteVersion ReadVersion(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0), SuiteId = r.GetInt32(1), VersionNumber = r.Int(2), State = r.GetString(3),
        SchemaVersion = r.GetInt32(4), Definition = r.GetString(5), ContentHash = r.Str(6), BasedOnVersionId = r.Int(7),
        ChangeNote = r.Str(8), Source = r.Str(9), CreatedDate = r.Date(10), CreatedBy = r.Str(11), ModifiedDate = r.Date(12),
        PublishedDate = r.Date(13), PublishedBy = r.Str(14), RetiredDate = r.Date(15), RetiredBy = r.Str(16)
    };

    /// <summary>Every suite, by modality name; empty when the suite tables don't exist yet.</summary>
    public List<TestSuite> GetSuites() =>
        Read($"SELECT {SuiteColumns} FROM TestSuites ORDER BY Modality", ReadSuite);

    /// <summary>The suite for a modality (any spelling), or null.</summary>
    public TestSuite? GetSuiteByModality(string? modality)
    {
        var canonical = Modalities.Normalize(modality);
        return canonical is null
            ? null
            : Read($"SELECT {SuiteColumns} FROM TestSuites WHERE Modality = $m", ReadSuite, ("$m", canonical)).FirstOrDefault();
    }

    /// <summary>All versions of a suite, newest first (a draft, which has no number yet, comes first).</summary>
    public List<SuiteVersion> GetVersions(int suiteId) =>
        Read($"SELECT {VersionColumns} FROM TestSuiteVersions WHERE SuiteID = $s ORDER BY VersionNumber IS NOT NULL, VersionNumber DESC, ID DESC",
            ReadVersion, ("$s", suiteId));

    public SuiteVersion? GetVersion(int? id) =>
        id is null ? null : Read($"SELECT {VersionColumns} FROM TestSuiteVersions WHERE ID = $id", ReadVersion, ("$id", id)).FirstOrDefault();

    /// <summary>The highest-numbered published version of a suite, or null.</summary>
    public SuiteVersion? GetLatestPublished(int suiteId) =>
        Read($"SELECT {VersionColumns} FROM TestSuiteVersions WHERE SuiteID = $s AND State = 'Published' ORDER BY VersionNumber DESC LIMIT 1",
            ReadVersion, ("$s", suiteId)).FirstOrDefault();

    /// <summary>The suite's draft, or null (the database allows at most one).</summary>
    public SuiteVersion? GetDraft(int suiteId) =>
        Read($"SELECT {VersionColumns} FROM TestSuiteVersions WHERE SuiteID = $s AND State = 'Draft'", ReadVersion, ("$s", suiteId)).FirstOrDefault();

    internal static int InsertSuite(SqliteTransaction transaction, TestSuite suite, string? uid = null)
    {
        Db.Execute(transaction, """
                                INSERT INTO TestSuites (Modality, Name, Description, CreatedDate, CreatedBy, Uid)
                                VALUES ($m, $n, $d, $cd, $cb, $uid)
                                """,
            ("$m", suite.Modality), ("$n", suite.Name), ("$d", suite.Description), ("$cd", suite.CreatedDate), ("$cb", suite.CreatedBy),
            ("$uid", uid));
        return (int)Db.ScalarLong(transaction, "SELECT last_insert_rowid()");
    }

    internal static int InsertVersion(SqliteTransaction transaction, SuiteVersion v, string? uid = null)
    {
        Db.Execute(transaction, """
                                INSERT INTO TestSuiteVersions (SuiteID, VersionNumber, State, SchemaVersion, Definition, ContentHash,
                                    BasedOnVersionID, ChangeNote, Source, CreatedDate, CreatedBy, ModifiedDate, PublishedDate, PublishedBy,
                                    RetiredDate, RetiredBy, Uid)
                                VALUES ($s, $vn, $st, $sv, $def, $h, $b, $cn, $src, $cd, $cb, $md, $pd, $pb, $rd, $rb, $uid)
                                """,
            ("$s", v.SuiteId), ("$vn", v.VersionNumber), ("$st", v.State), ("$sv", v.SchemaVersion), ("$def", v.Definition),
            ("$h", v.ContentHash), ("$b", v.BasedOnVersionId), ("$cn", v.ChangeNote), ("$src", v.Source),
            ("$cd", v.CreatedDate), ("$cb", v.CreatedBy), ("$md", v.ModifiedDate), ("$pd", v.PublishedDate),
            ("$pb", v.PublishedBy), ("$rd", v.RetiredDate), ("$rb", v.RetiredBy), ("$uid", uid));
        return (int)Db.ScalarLong(transaction, "SELECT last_insert_rowid()");
    }

    /// <summary>Creates the suite for a modality (administrators only).</summary>
    public TestSuite CreateSuite(string modality, string name, string? description) => throw new NotImplementedException();

    /// <summary>Creates the suite's draft, optionally copied from a version; refused when a draft exists.</summary>
    public SuiteVersion CreateDraft(int suiteId, int? copyFromVersionId) => throw new NotImplementedException();

    /// <summary>Saves a draft's definition (not audited).</summary>
    public void SaveDraft(int versionId, SuiteDefinition definition) => throw new NotImplementedException();

    /// <summary>Deletes a draft; refused for a published or retired suite version.</summary>
    public void DeleteDraft(int versionId) => throw new NotImplementedException();

    /// <summary>Deletes a suite and its drafts; refused once it has a published suite version.</summary>
    public void DeleteSuite(int suiteId) => throw new NotImplementedException();

    /// <summary>Retires a published suite version; refused while a published release includes it.</summary>
    public void Retire(int versionId) => throw new NotImplementedException();

    /// <summary>Validates and publishes a draft; any error, or an unacknowledged warning, stops it and is returned.</summary>
    public PublishResult Publish(int versionId, string changeNote, IReadOnlyCollection<string> acknowledgedWarningCodes) =>
        throw new NotImplementedException();

    /// <summary>True when the stored definition still matches its content hash.</summary>
    public bool VerifyHash(SuiteVersion v) => throw new NotImplementedException();

    /// <summary>Creates (or replaces) the suite's draft from an imported file.</summary>
    public SuiteVersion ImportDraft(SuiteJsonReadResult read, string? sourceNote, bool replaceExistingDraft) =>
        throw new NotImplementedException();

    /// <summary>The file text for a suite version.</summary>
    public string ExportVersion(int versionId) => throw new NotImplementedException();

    private static List<T> Read<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] parameters)
    {
        try
        {
            return Db.Query(sql, map, parameters);
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            return new List<T>();
        }
    }
}

/// <summary>The outcome of publishing a draft: whether it was published, the errors and warnings found, a one-line summary of changes since the previous suite version, and the assigned number.</summary>
public sealed record PublishResult(bool Published, IReadOnlyList<SuiteProblem> Problems, string? DiffSummary, int? VersionNumber);

/// <summary>A suite lifecycle step was refused (for example retiring a suite version a published release includes).</summary>
public sealed class SuiteLifecycleException : InvalidOperationException
{
    /// <summary>Creates the exception with the refusal text.</summary>
    public SuiteLifecycleException(string message) : base(message) { }
}
