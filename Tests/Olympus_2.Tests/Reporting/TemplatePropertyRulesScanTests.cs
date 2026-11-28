using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Olympus_2.Models.Reporting;
using Xunit;

namespace Olympus_2.Tests.Reporting;

/// <summary>
/// WP-34a (rule 14): every stored test report template version and draft whose block properties fail the shared property
/// rules (<see cref="PropertyRules"/>), which the editor uses and the validator now uses too. Skipped unless OLYMPUS_SCAN_DB
/// names a file. That file (and any "-wal" and "-shm" beside it) is copied to a temp folder and the copy opened read-only,
/// never the live database; the copy is deleted after. OLYMPUS_SCAN_OUT, when set, names a file to write the result to.
/// Reports record ids, states, block ids, property names and the rule kind only: never a value or a template name.
/// </summary>
public class TemplatePropertyRulesScanTests
{
    [Fact]
    public void Stored_template_versions_that_fail_the_shared_property_rules_in_a_backup_copy()
    {
        var source = Environment.GetEnvironmentVariable("OLYMPUS_SCAN_DB");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(source) || !File.Exists(source), "OLYMPUS_SCAN_DB is not set");

        var folder = Path.Combine(Path.GetTempPath(), "olympus-template-scan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, "copy.db");
        var report = new StringBuilder("WP-34a scan of stored template versions against the shared property rules (ids only)\n");
        try
        {
            File.Copy(source!, copy);
            foreach (var suffix in new[] { "-wal", "-shm" })
                if (File.Exists(source + suffix)) File.Copy(source + suffix, copy + suffix);
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = copy, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            connection.Open();
            Scan(connection, report);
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

    [Fact]
    public void The_scan_names_each_failing_property_by_block_id_and_kind_only()
    {
        const string json = """
            {"header":[{"type":"text","id":"b1","props":{"align":"middle","text":"Fine"}}],
             "body":[{"type":"columns","id":"b2","props":{"widths":[1,1]},"children":[[{"type":"heading","id":"b3","props":{"level":7}}],[]]}]}
            """;
        Assert.Equal(new[] { "block b1 align (Choice)", "block b3 level (Integer)" }, Failures(json));
        Assert.Empty(Failures("not json"));
    }

    private static void Scan(SqliteConnection connection, StringBuilder report)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT ID, TemplateID, State, Layout FROM ReportTemplateVersions ORDER BY ID";
        using var reader = command.ExecuteReader();
        int versions = 0, failing = 0;
        var unreadable = new List<string>();
        var lines = new List<string>();
        while (reader.Read())
        {
            versions++;
            var id = reader.GetInt32(0);
            var templateId = reader.GetInt32(1);
            var state = reader.GetString(2);
            var json = reader.GetString(3);
            var readsToday = LayoutJson.Read(json).Layout is not null;
            if (!readsToday) unreadable.Add($"version {id} (template {templateId}, {state})");

            var found = Failures(json);
            if (found.Count == 0) continue;
            failing++;
            lines.Add($"version {id} (template {templateId}, {state}, reads today: {(readsToday ? "yes" : "no")}): " + string.Join("; ", found));
        }

        report.AppendLine($"Versions and drafts scanned: {versions}; failing the shared rules: {failing}");
        foreach (var line in lines) report.AppendLine("  " + line);
        report.AppendLine($"Not readable by today's reader (unchanged by WP-34a): {unreadable.Count}");
        foreach (var line in unreadable) report.AppendLine("  " + line);
    }

    /// <summary>"block b3 filter (Choice)" for each property of each block that fails the shared rules; the JSON is walked as stored, so a version the reader refuses is still scanned.</summary>
    internal static List<string> Failures(string json)
    {
        var found = new List<string>();
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json);
        }
        catch (JsonException)
        {
            return found;
        }

        if (root is not JsonObject top) return found;
        foreach (var region in new[] { "header", "body", "footer" })
            Walk(top[region], found);
        return found;
    }

    private static void Walk(JsonNode? blocks, List<string> found)
    {
        if (blocks is not JsonArray list) return;
        foreach (var node in list)
        {
            if (node is not JsonObject block) continue;
            var type = PropertyRules.Text(block["type"]);
            var id = PropertyRules.Text(block["id"]) ?? "(no id)";
            if (type is not null && BlockCatalogue.Find(type) is { } description && block["props"] is JsonObject props)
                foreach (var (key, value) in props)
                    if (value is not null && description.Properties.FirstOrDefault(p => p.Name == key) is { } property
                        && PropertyRules.Check(property, value) is not null)
                        found.Add($"block {id} {key} ({property.Kind})");

            if (block["children"] is JsonArray columns)
                foreach (var column in columns) Walk(column, found);
        }
    }
}
