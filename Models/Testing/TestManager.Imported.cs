using System;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Testing;

/// <summary>
/// Imported tests in the test store (Q37): their columns, the condition of the reads that count them (trends, previous values and
/// baselines, for staff only), and the refusals that keep them as they were imported. Every other read asks for
/// <see cref="TestSession.Complete"/> and so leaves them out.
/// </summary>
public static partial class TestManager
{
    /// <summary>Why an imported test is not saved, signed or amended.</summary>
    public const string ImportedRefusal = "This test was imported from before Olympus. It can't be changed or signed here.";

    /// <summary>Why an imported test is not deleted on its own.</summary>
    public const string ImportedDeleteRefusal = "This test was imported. Undo its import instead (Past Result Imports).";

    private const string ImportColumns = "ImportID, ImportedDate, ImportedByUserID, ImportedBy, OriginalDateText";

    /// <summary>The two columns a result read adds to mark an imported result (over the session <c>s</c>).</summary>
    private const string ImportMarkColumns = "s.ImportedDate, s.ImportedBy";

    private static void EnsureImportColumns(SqliteConnection connection) =>
        Db.EnsureColumns(connection, "TestSessions", ("ImportID", "INTEGER"), ("ImportedDate", "TEXT"), ("ImportedByUserID", "INTEGER"),
            ("ImportedBy", "TEXT"), ("OriginalDateText", "TEXT"));

    private static bool HasImportColumns(SqliteConnection connection) => Db.HasColumn(connection, "TestSessions", "OriginalDateText");

    /// <summary>Reads the five import columns, which end at <paramref name="end"/>, when the row has them.</summary>
    private static void ReadImport(SqliteDataReader r, TestSession session, int end)
    {
        var first = end - 5;
        if (first < BaseSessionColumnCount || r.GetName(first) != "ImportID") return;
        session.ImportId = r.Int(first);
        session.ImportedDate = r.Date(first + 1);
        session.ImportedByUserId = r.Int(first + 2);
        session.ImportedBy = r.Str(first + 3);
        session.OriginalDateText = r.Str(first + 4);
    }

    /// <summary>
    /// The SQL condition on <paramref name="session"/> (a table name or alias) of the stored tests that trends, previous values and
    /// baselines read: completed ones and, for everyone but a client account, imported ones.
    /// </summary>
    internal static string StoredStatus(string session) =>
        ClientAccess.IsClient(GlobalConfig.currentUser) ? $"{session}.Status = 'Complete'" : $"{session}.Status IN ('Complete', 'Imported')";

    internal static bool IsImported(SqliteTransaction transaction, int sessionId) =>
        Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessions WHERE ID = $id AND Status = 'Imported'", ("$id", sessionId)) > 0;

    internal static int CountImported(SqliteTransaction transaction, int unitId) =>
        (int)Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessions WHERE UnitID = $id AND Status = 'Imported'", ("$id", unitId));
}
