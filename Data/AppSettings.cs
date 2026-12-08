using System;
using Microsoft.Data.Sqlite;

namespace Olympus_2.Data;

/// <summary>
/// Small key/value settings kept in the database (not the settings file), so they travel with
/// backups: <c>DefaultReleaseID</c>, <c>SuiteSeedCompleted</c>, <c>SuiteSeedLastError</c>,
/// <c>SuiteSeedFallbacks</c>, <c>PracticeDefaultsCompleted</c>, <c>PracticeMakeTemplatesCompleted</c>, <c>PracticeShotTableCompleted</c>, <c>PracticeReportLayoutCompleted</c>, <c>PracticeReportLeftoversCompleted</c>, <c>PracticeDefaultsLastError</c>. The table exists only once the suite steps of
/// <see cref="DatabaseSchema.EnsureCreated(bool)"/> have run; reading before that answers null.
/// </summary>
public static class AppSettings
{
    public const string DefaultReleaseId = "DefaultReleaseID";
    public const string SuiteSeedCompleted = "SuiteSeedCompleted";
    public const string SuiteSeedLastError = "SuiteSeedLastError";
    public const string SuiteSeedFallbacks = "SuiteSeedFallbacks";

    /// <summary>Set when the built-in practice defaults (suites, templates, release) were written; <c>PracticeDefaults</c>.</summary>
    public const string PracticeDefaultsCompleted = "PracticeDefaultsCompleted";

    /// <summary>
    /// Set when the practice defaults' make templates (D141) are in place: written with the practice defaults on a new database, or by
    /// the one-time step that adds them to a database that got the practice defaults before make templates existed; <c>PracticeDefaults</c>.
    /// </summary>
    public const string PracticeMakeTemplatesCompleted = "PracticeMakeTemplatesCompleted";

    /// <summary>
    /// Set when the practice defaults hold the X-ray suites' one shot table: written with the practice defaults on a new
    /// database, or by the one-time step that publishes the new X-ray suite and report template versions on a database that got the
    /// practice defaults before; <c>PracticeDefaults</c>.
    /// </summary>
    public const string PracticeShotTableCompleted = "PracticeShotTableCompleted";

    /// <summary>
    /// Set when the practice defaults hold the report layout fixes of 2.55.1 (fixed-text and per-row Pass / Fail columns, one block per
    /// ultrasound transducer, merged cells, N/A for tests not performed): written with the practice defaults on a new database, or by the
    /// one-time step that publishes the changed suite and report template versions on a database that got the practice defaults before;
    /// <c>PracticeDefaults</c>.
    /// </summary>
    public const string PracticeReportLayoutCompleted = "PracticeReportLayoutCompleted";

    /// <summary>
    /// Set when the practice defaults hold the remaining report layout fixes of 2.56.1 (stereotactic readings at their decimals,
    /// fluoroscopy notification gauges and body outline, NM results by detector column), the same way as
    /// <see cref="PracticeReportLayoutCompleted"/>; <c>PracticeDefaults</c>.
    /// </summary>
    public const string PracticeReportLeftoversCompleted = "PracticeReportLeftoversCompleted";

    /// <summary>The message of the last failed practice defaults step (any of them), or no row.</summary>
    public const string PracticeDefaultsLastError = "PracticeDefaultsLastError";

    // The table is created without a Uid column: SyncStore.EnsureSchema adds it. The Uid of a setting is computed from
    // its key (design OLY-19 §4.5): every installation names it the same.
    internal const string TableSql = """
                                     CREATE TABLE IF NOT EXISTS AppSettings (
                                         Key  TEXT NOT NULL PRIMARY KEY,
                                         Value  TEXT);
                                     """;

    /// <summary>The stored value, or null when the key (or the whole table) doesn't exist.</summary>
    public static string? Get(string key)
    {
        using var connection = Db.Open();
        return Get(connection, key);
    }

    public static string? Get(SqliteConnection connection, string key)
    {
        try
        {
            return Db.Scalar<string>(connection, "SELECT Value FROM AppSettings WHERE Key = $k", ("$k", key));
        }
        catch (Exception e) when (DatabaseSchema.IsMissingTable(e))
        {
            return null;
        }
    }

    /// <summary>The stored value inside the caller's transaction, or null when the key doesn't exist.</summary>
    public static string? Get(SqliteTransaction transaction, string key) =>
        Db.Scalar<string>(transaction, "SELECT Value FROM AppSettings WHERE Key = $k", ("$k", key));

    public static void Set(SqliteConnection connection, string key, string? value) =>
        Db.Execute(connection, Upsert, ("$k", key), ("$v", value), ("$uid", SyncStore.SettingUid(key)));

    public static void Set(SqliteTransaction transaction, string key, string? value) =>
        Db.Execute(transaction, Upsert, ("$k", key), ("$v", value), ("$uid", SyncStore.SettingUid(key)));

    public static void Remove(SqliteTransaction transaction, string key) =>
        Db.Execute(transaction, "DELETE FROM AppSettings WHERE Key = $k", ("$k", key));

    public static void Remove(SqliteConnection connection, string key) =>
        Db.Execute(connection, "DELETE FROM AppSettings WHERE Key = $k", ("$k", key));

    private const string Upsert = """
                                  INSERT INTO AppSettings (Key, Value, Uid) VALUES ($k, $v, $uid)
                                  ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value
                                  """;
}
