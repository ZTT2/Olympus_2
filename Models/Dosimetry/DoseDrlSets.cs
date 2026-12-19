using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Olympus_2.Data;

namespace Olympus_2.Models.Dosimetry;

/// <summary>A saved, dated practice DRL set (B5.15): the summary rows of the typical values view as they stood, with the settings and scope they were computed with.</summary>
public sealed record DoseDrlSet(int? Id, string Name, DateTime SavedDate, string Scope, string Level, string Parameters, IReadOnlyList<TypicalValueRow> Rows, string? SavedBy)
{
    public override string ToString() => $"{Name} ({SavedDate:yyyy-MM-dd})";

    public int LocalDrls => Rows.Count(r => r.Label == TypicalLabel.LocalDrl);
}

/// <summary>
/// Saved practice DRL sets (B5.15). Table <c>DoseDrlSets</c> (synced, staff only): the rows are kept as JSON (protocol, size band,
/// numbers and label; no patient data and no scanner serial numbers), so a set can be shown and exported again whatever the studies do later.
/// </summary>
public static class DoseDrlSets
{
    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS DoseDrlSets (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL,
                                   SavedDate  TEXT NOT NULL,
                                   Scope  TEXT,
                                   Level  TEXT,
                                   Parameters  TEXT,
                                   RowsJson  TEXT NOT NULL,
                                   SavedBy  TEXT);
                               """);
    }

    private static readonly JsonSerializerOptions Json = new() { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };

    /// <summary>The summary rows (the per-scanner rows are left out) as the text stored.</summary>
    public static string Serialise(IEnumerable<TypicalValueRow> rows) => JsonSerializer.Serialize(rows.Where(r => r.IsSummary).ToList(), Json);

    public static IReadOnlyList<TypicalValueRow> Deserialise(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<TypicalValueRow>>(json, Json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static int Save(string name, string scope, string level, string parameters, IEnumerable<TypicalValueRow> rows, string? by)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        Db.Execute(connection, """
                               INSERT INTO DoseDrlSets (Name, SavedDate, Scope, Level, Parameters, RowsJson, SavedBy)
                               VALUES ($name, $date, $scope, $level, $parameters, $rows, $by)
                               """,
            ("$name", string.IsNullOrWhiteSpace(name) ? $"Practice DRL set {DateTime.Now:yyyy-MM-dd}" : name.Trim()), ("$date", DateTime.UtcNow), ("$scope", scope), ("$level", level),
            ("$parameters", parameters), ("$rows", Serialise(rows)), ("$by", by.NullIfBlank()));
        return (int)Db.ScalarLong(connection, "SELECT last_insert_rowid()");
    }

    /// <summary>The saved sets, newest first.</summary>
    public static List<DoseDrlSet> All() => Db.Query("SELECT ID, Name, SavedDate, Scope, Level, Parameters, RowsJson, SavedBy FROM DoseDrlSets ORDER BY SavedDate DESC, ID DESC",
        r => new DoseDrlSet(r.Int(0), r.Str(1) ?? string.Empty, r.Date(2) ?? DateTime.UtcNow, r.Str(3) ?? string.Empty, r.Str(4) ?? string.Empty, r.Str(5) ?? string.Empty,
            Deserialise(r.Str(6)), r.Str(7)));

    public static void Delete(int id)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        Db.Execute(connection, "DELETE FROM DoseDrlSets WHERE ID = $id", ("$id", id));
    }

    /// <summary>The CSV of a set: the rows, then its name, date, scope and the settings it was made with.</summary>
    public static IEnumerable<IEnumerable<string?>> CsvRows(DoseDrlSet set)
    {
        foreach (var row in DoseTypicalValues.CsvRows(set.Rows).TakeWhile(r => r.Any()))
            yield return row;
        yield return Array.Empty<string?>();
        yield return [$"Practice DRL set: {set.Name}", $"saved {set.SavedDate.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}", set.Scope, $"grouped by {set.Level}", set.Parameters];
        yield return [DoseTypicalValues.Source];
    }
}
