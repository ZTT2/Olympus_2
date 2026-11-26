using System.Text;
using Microsoft.Data.Sqlite;
using Olympus_2.Services;

namespace Olympus_2.Tests.Services;

/// <summary>
/// Before-merge scan (A15-02, rule 14): the old and new thickness readers over every stored thickness text of a backup
/// copy. Skipped unless OLYMPUS_SCAN_DB names a file. That file is copied to a temp folder and the copy opened read-only
/// (never the live database); the copy is deleted after. Reports counts and record ids only, never text values.
/// OLYMPUS_SCAN_OUT, when set, names a file to write the result to.
/// </summary>
public class ThicknessTextScanTests
{
    private sealed record Field(string Label, string Sql);

    private static readonly Field[] Fields =
    [
        new("design barrier Existing", "SELECT d.ID, d.Status, b.ID, b.Thickness FROM ShieldingBarriers b LEFT JOIN ShieldingDesigns d ON d.ID = b.DesignID"),
        new("design barrier Specified", "SELECT d.ID, d.Status, b.ID, b.SpecifiedThickness FROM ShieldingBarriers b LEFT JOIN ShieldingDesigns d ON d.ID = b.DesignID"),
        new("design barrier Required (designer)", "SELECT d.ID, d.Status, b.ID, b.RequiredByDesigner FROM ShieldingBarriers b LEFT JOIN ShieldingDesigns d ON d.ID = b.DesignID"),
        new("verification barrier Specified", "SELECT v.DesignID, v.Status, v.ID, vb.SpecifiedThickness FROM ShieldingVerificationBarriers vb LEFT JOIN ShieldingVerifications v ON v.ID = vb.VerificationID"),
    ];

    [Fact]
    public void Old_and_new_readings_of_a_backup_copy()
    {
        var source = Environment.GetEnvironmentVariable("OLYMPUS_SCAN_DB");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(source) || !File.Exists(source), "OLYMPUS_SCAN_DB is not set");

        var folder = Path.Combine(Path.GetTempPath(), "olympus-thickness-scan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, "copy.db");
        var report = new StringBuilder();
        try
        {
            File.Copy(source!, copy);
            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                   { DataSource = copy, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            {
                connection.Open();
                foreach (var field in Fields) Scan(connection, field, report);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(folder, true);
        }

        Assert.False(Directory.Exists(folder));
        var text = report.ToString();
        TestContext.Current.TestOutputHelper?.WriteLine(text);
        if (Environment.GetEnvironmentVariable("OLYMPUS_SCAN_OUT") is { Length: > 0 } output) File.WriteAllText(output, text);
    }

    private static void Scan(SqliteConnection connection, Field field, StringBuilder report)
    {
        using var command = connection.CreateCommand();
        command.CommandText = field.Sql;
        int total = 0, changed = 0;
        var kinds = new Dictionary<string, int>();
        var statuses = new Dictionary<string, int>();
        var ids = new List<string>();
        try
        {
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var value = reader.IsDBNull(3) ? null : reader.GetString(3);
                if (string.IsNullOrWhiteSpace(value)) continue;
                total++;
                if (!ThicknessTextReview.IsReRead(value, out var was, out var now)) continue;
                changed++;
                var kind = now is null ? "number to unreadable"
                    : was is { } w && w.IsLeadEquivalent && !now.Value.IsLeadEquivalent ? "lead to not lead"
                    : was is { } w2 && !w2.IsLeadEquivalent && now.Value.IsLeadEquivalent ? "not lead to lead"
                    : "value changed";
                kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
                var status = reader.IsDBNull(1) ? "(no status)" : reader.GetString(1);
                statuses[status] = statuses.GetValueOrDefault(status) + 1;
                var designId = reader.IsDBNull(0) ? "?" : reader.GetInt64(0).ToString();
                ids.Add($"design {designId} / {(field.Label.StartsWith("verification") ? "verification" : "barrier")} {reader.GetInt64(2)} [{status}, {kind}]");
            }
        }
        catch (SqliteException e)
        {
            report.AppendLine($"{field.Label}: not scanned ({e.SqliteErrorCode}: column or table missing)");
            return;
        }

        report.AppendLine($"{field.Label}: {total} non-blank, {changed} read differently");
        if (changed == 0) return;
        report.AppendLine("  by kind: " + string.Join(", ", kinds.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
        report.AppendLine("  by status: " + string.Join(", ", statuses.OrderBy(k => k.Key).Select(k => $"{k.Key} {k.Value}")));
        foreach (var id in ids) report.AppendLine("  " + id);
    }
}
