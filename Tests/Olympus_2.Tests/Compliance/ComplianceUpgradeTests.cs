using Microsoft.Data.Sqlite;
using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.Compliance;

/// <summary>
/// A database from before the compliance tables (2.97.0 has none of them) starts on this version without a changed or dropped row: the tables are added empty, nothing that was
/// there is written again, and the sync catalogue shows no record the database did not have.
/// </summary>
public class ComplianceUpgradeTests
{
    private static List<string> Rows(SqliteConnection connection, string table)
    {
        var rows = new List<string>();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM \"{table}\" ORDER BY rowid";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : reader.GetValue(i) is byte[] b ? "blob" + b.Length : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        return rows;
    }

    [Fact]
    public void A_database_without_the_compliance_tables_starts_with_no_row_changed_and_the_tables_added_empty()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        db.AddSiteAndUnit();
        var added = ComplianceWrites.StaffOnlyTables.Append(ComplianceWrites.Logbook).Distinct().ToList();
        using (var connection = Db.Open())
            foreach (var table in added) Db.Execute(connection, $"DROP TABLE IF EXISTS \"{table}\"");

        Dictionary<string, List<string>> before;
        using (var connection = Db.Open())
            before = Db.Query(connection, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'", r => r.GetString(0)).ToDictionary(t => t, t => Rows(connection, t));
        Assert.DoesNotContain(before.Keys, t => added.Contains(t, StringComparer.OrdinalIgnoreCase));

        DatabaseSchema.EnsureCreated(includeSuites: true);

        using var after = Db.Open();
        foreach (var (table, rows) in before)
        {
            var now = Rows(after, table);
            // The signature of the installed sync triggers is bookkeeping that follows the catalogue; it changes when tables are added.
            if (table != "AuditChainMark")   // the audit chain's seal follows the log: it moves when the upgrade appends audit rows
                foreach (var row in rows.Where(r => !(table == "SyncState" && r.StartsWith("Triggers|", StringComparison.Ordinal)))) Assert.Contains(row, now);   // no row changed or dropped
            if (table != "AuditLog" && SyncSchema.Find(table) is { IsRecord: true }) Assert.True(rows.Count == now.Count, $"{table}: {rows.Count} rows before, {now.Count} after");   // and no record added
        }

        foreach (var table in added) Assert.Equal(0, Db.ScalarLong(after, $"SELECT COUNT(*) FROM \"{table}\""));
        Assert.Equal(0, Db.ScalarLong(after, "SELECT COUNT(*) FROM AuditLog WHERE Entity IN ('SafetyNotice', 'BadgeResult', 'LeadApronItem', 'LeadApronCheck', 'StateFormMap', 'StandardRevision', 'Logbook')"));
        Assert.Equal(0, Db.ScalarLong(after, "SELECT COUNT(*) FROM SyncOutbox WHERE TableName IN (" + string.Join(",", added.Select(t => $"'{t}'")) + ")"));
    }
}
