using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Olympus_2.Models;

namespace Olympus_2.Tests.Services;

/// <summary>
/// WP-07 step 1 (rule 14, Q5b): stored numbers that hold a ",". Skipped unless OLYMPUS_SCAN_DB names a file. That file
/// is copied to a temp folder and the copy opened read-only (never the live database); the copy is deleted after.
/// A "-wal" and "-shm" beside the file are copied with it, so rows still in the write-ahead log are read.
/// OLYMPUS_SCAN_OUT, when set, names a file to write the result to. Reports counts, record ids and field keys, and for
/// each value only its shape (each run of digits written as 9, so "0,6 / 1,2" is "9,9 / 9,9"), never the value itself.
/// <list type="bullet">
/// <item>reference-model and component Number values holding "," and no "." (and how WP-07 reads each);</item>
/// <item>number lists holding "," (the ambiguous "7,5" form marked);</item>
/// <item>numeric test inputs holding "," (TestResults.InputData), with the session's status and whether it is signed;</item>
/// <item>focal-spot texts the upgrade to small and large spots would have misread (now left as they are).</item>
/// </list>
/// </summary>
public class StoredNumberCommaScanTests
{
    [Fact]
    public void Stored_numbers_with_a_comma_in_a_backup_copy()
    {
        var source = Environment.GetEnvironmentVariable("OLYMPUS_SCAN_DB");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(source) || !File.Exists(source), "OLYMPUS_SCAN_DB is not set");

        var folder = Path.Combine(Path.GetTempPath(), "olympus-number-scan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, "copy.db");
        var report = new StringBuilder("WP-07 scan of stored numbers holding \",\" (counts, ids and shapes only)\n" +
                                       "Not listed: Number texts holding both \",\" and \".\" (\"1.234,5\"); today's reader and WP-07 read them alike.\n");
        try
        {
            File.Copy(source!, copy);
            // A copy taken while the app ran may keep recent rows in its write-ahead log: copy the log beside it.
            foreach (var suffix in new[] { "-wal", "-shm" })
                if (File.Exists(source + suffix)) File.Copy(source + suffix, copy + suffix);
            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                   { DataSource = copy, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
            {
                connection.Open();
                Section(report, "reference-model and component Number values with \",\" and no \".\"", Scan(connection, NumberValue));
                Section(report, "number lists holding \",\"", Scan(connection, NumberList));
                Section(report, "focal-spot texts the upgrade would have misread (left as they are)", Scan(connection, FocalSpots));
                Section(report, "numeric test inputs holding \",\"", TestInputs(connection));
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

    private delegate string? Classify(string table, ReferenceModel model, string key, string value);

    /// <summary>Each run of digits written as 9: enough to classify, never the value.</summary>
    internal static string Shape(string value) => Regex.Replace(value.Trim(), "[0-9]+", "9");

    private static string? NumberValue(string table, ReferenceModel model, string key, string value)
    {
        if (!value.Contains(',') || value.Contains('.')) return null;
        var field = FieldOf(table, model, key);
        if (field?.Kind != ReferenceFieldKind.Number) return null;
        var after = NumberText.ParseStored(value) is null ? "no value (possible thousands form)" : "reads as a decimal comma";
        return $"{Shape(value)}; after WP-07 on an English computer: {after}";
    }

    private static string? NumberList(string table, ReferenceModel model, string key, string value)
    {
        if (!value.Contains(',') || FieldOf(table, model, key) is not { Kind: ReferenceFieldKind.List, NumericItems: true }) return null;
        return Shape(value) + (NumberText.IsAmbiguousStoredList(value) ? "; may hold a decimal comma: kept as stored and shown to check" : "");
    }

    private static string? FocalSpots(string table, ReferenceModel model, string key, string value) =>
        table == "ReferenceUnitModels" && key.Equals("focalSpots", StringComparison.OrdinalIgnoreCase) && NumberText.IsAmbiguousFocalSpots(value)
        && ReferenceModelSchema.FieldsFor(model.Modality, model.UnitType).Any(f => f.Key == "focalSpotSmall")
            ? Shape(value) : null;

    /// <summary>The field a stored key belongs to: the model's fields, its retired keys, CT protocol parameters, or the component's fields.</summary>
    private static ReferenceField? FieldOf(string table, ReferenceModel model, string key)
    {
        if (table == "ReferenceComponents")
            return Enum.TryParse<ReferenceComponentKind>(model.UnitType, out var kind)
                ? ReferenceModelSchema.ComponentFieldsFor(ReferenceComponents.LinkTargetOf(kind)).FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                : null;
        if (CtProtocols.IsProtocolKey(key))
            return CtProtocols.Parameters.FirstOrDefault(p => key.EndsWith("." + p.Key, StringComparison.OrdinalIgnoreCase));
        if (ReferenceModelSchema.AllFieldsFor(model.Modality).FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) is { } field)
            return field;
        return ReferenceModelSchema.RetiredKeysFor(model.Modality, model.UnitType).FirstOrDefault(k => k.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) is { } retired
            ? new ReferenceField(retired.Key, retired.Label, "", retired.Kind)
            : null;
    }

    private static List<string> Scan(SqliteConnection connection, Classify classify)
    {
        var found = new List<string>();
        foreach (var (table, sql) in new[]
                 {
                     ("ReferenceUnitModels", "SELECT ID, Modality, UnitType, Data FROM ReferenceUnitModels"),
                     ("ReferenceComponents", "SELECT ID, '', Kind, Data FROM ReferenceComponents")
                 })
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            try
            {
                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    var model = new ReferenceModel
                    {
                        Modality = reader.IsDBNull(1) ? "" : reader.GetString(1),
                        UnitType = reader.IsDBNull(2) ? null : reader.GetString(2),
                        Values = ReferenceModel.ValuesFromJson(reader.IsDBNull(3) ? null : reader.GetString(3))
                    };
                    foreach (var (key, value) in model.Values)
                        if (value is not null && classify(table, model, key, value) is { } what)
                            found.Add($"{(table == "ReferenceComponents" ? "component" : "model")} {reader.GetInt64(0)} {key}: {what}");
                }
            }
            catch (SqliteException e)
            {
                found.Add($"{table}: not scanned ({e.SqliteErrorCode}: column or table missing)");
            }
        }
        return found;
    }

    private static List<string> TestInputs(SqliteConnection connection)
    {
        var found = new List<string>();
        using var command = connection.CreateCommand();
        command.CommandText = """
                              SELECT r.ID, r.SessionID, s.Status, s.SignedBy IS NOT NULL AND s.SignedBy <> '', r.TestID, r.InputData
                              FROM TestResults r LEFT JOIN TestSessions s ON s.ID = r.SessionID
                              """;
        try
        {
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (reader.IsDBNull(5)) continue;
                Dictionary<string, JsonElement>? inputs;
                try { inputs = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(reader.GetString(5)); }
                catch (JsonException) { found.Add($"result {reader.GetInt64(0)}: input data not readable"); continue; }
                foreach (var (key, element) in inputs ?? new())
                {
                    if (element.ValueKind != JsonValueKind.String || element.GetString() is not { } value) continue;
                    if (!value.Contains(',') || !NumberLike().IsMatch(value)) continue;
                    var status = reader.IsDBNull(2) ? "(no status)" : reader.GetString(2);
                    found.Add($"session {reader.GetInt64(1)} result {reader.GetInt64(0)} test {reader.GetString(4)} input {key}: {Shape(value)} [{status}{(reader.GetBoolean(3) ? ", signed" : "")}]");
                }
            }
        }
        catch (SqliteException e)
        {
            found.Add($"TestResults: not scanned ({e.SqliteErrorCode}: column or table missing)");
        }
        return found;
    }

    private static void Section(StringBuilder report, string title, List<string> lines)
    {
        report.AppendLine($"{title}: {lines.Count}");
        foreach (var line in lines) report.AppendLine("  " + line);
    }

    private static Regex NumberLike() => new(@"^\s*[+-]?[0-9]*[.,][0-9.,]*(?:[eE][+-]?[0-9]+)?\s*$");
}
