using System;
using System.Linq;
using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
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
            ("ImportedBy", "TEXT"), ("OriginalDateText", "TEXT"), (ComparedImports.Column, "TEXT"));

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

    /// <summary>
    /// The SQL condition on <paramref name="session"/> (a table name or alias) of the stored tests that the test of parameter
    /// <paramref name="parameter"/> is compared with: every one while it is not signed. A signed test keeps the imported tests it was signed
    /// with (<see cref="ComparedImports"/>): an import that came later never changes its previous values or its report, whatever the dates say.
    /// </summary>
    internal static string ShownTo(string session, string parameter) =>
        $"({session}.Status = 'Complete' OR NOT EXISTS (SELECT 1 FROM TestSessions shown WHERE shown.ID = {parameter} AND shown.SignedDate IS NOT NULL) " +
        $"OR instr((SELECT shown.{ComparedImports.Column} FROM TestSessions shown WHERE shown.ID = {parameter}), {session}.Uid) > 0)";

    /// <summary>The imported tests a signature of this test now names (<see cref="ComparedImports"/>): those of its unit up to its day, the newest first.</summary>
    private static string? ImportsToCompare(SqliteTransaction transaction, TestSession session) =>
        ComparedImports.Text(Db.Query(transaction, $"""
                                                    SELECT Uid FROM TestSessions WHERE UnitID = $u AND Status = 'Imported' AND TestDate <= $d AND Uid IS NOT NULL
                                                    ORDER BY TestDate DESC, ID DESC LIMIT {ComparedImports.Most}
                                                    """, r => r.GetString(0), ("$u", session.UnitId), ("$d", EndOf(session.TestDate))));

    /// <summary>The last moment of a day, so a stored date with a time of that day is on or before it.</summary>
    private static DateTime EndOf(DateTime day) => day.Date.AddDays(1).AddTicks(-1);

    internal static bool IsImported(SqliteTransaction transaction, int sessionId) =>
        Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessions WHERE ID = $id AND Status = 'Imported'", ("$id", sessionId)) > 0;

    internal static int CountImported(SqliteTransaction transaction, int unitId) =>
        (int)Db.ScalarLong(transaction, "SELECT COUNT(*) FROM TestSessions WHERE UnitID = $id AND Status = 'Imported'", ("$id", unitId));
}
