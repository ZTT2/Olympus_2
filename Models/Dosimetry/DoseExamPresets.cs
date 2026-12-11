using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Models.Dosimetry;

/// <summary>
/// An exam preset of the dose report worksheet (DOS.07; glossary: exam preset): a name, the exam type and method, and the worksheet
/// values it fills (region, phantom, scan length, typical technique). Practice-wide; table <c>DoseExamPresets</c>.
/// </summary>
public sealed record DoseExamPreset(int? Id, string Name, string ExamType, string? Method, IReadOnlyDictionary<string, string?> Inputs)
{
    /// <summary>"Adult head CT · CT · 3 values".</summary>
    public string Detail => $"{ExamType} · {Inputs.Count(i => !string.IsNullOrWhiteSpace(i.Value)).Plural("value")}";

    public override string ToString() => Name;
}

/// <summary>
/// The practice's exam presets (DOS.07): saved from the dose report editor's worksheet (Save as Preset) and applied there, so a
/// common exam needs fewer values typed. Only worksheet values of the preset's method are kept; patient details never are.
/// </summary>
public static class DoseExamPresets
{
    public const int MaxNameLength = 80;

    public static void CreateTables()
    {
        using var connection = Db.Open();
        Db.Execute(connection, """
                               CREATE TABLE IF NOT EXISTS DoseExamPresets (
                                   ID  INTEGER PRIMARY KEY AUTOINCREMENT,
                                   Name  TEXT NOT NULL,
                                   ExamType  TEXT NOT NULL,
                                   Method  TEXT,
                                   InputsJson  TEXT,
                                   CreatedDate  TEXT NOT NULL,
                                   ModifiedDate  TEXT NOT NULL);
                               """);
    }

    /// <summary>
    /// The preset made from the worksheet as it is now: only the values of the method's fields that are filled in (so nothing that is
    /// not on the worksheet, such as a patient detail, is kept).
    /// </summary>
    public static DoseExamPreset FromWorksheet(string name, string examType, string? method, IReadOnlyDictionary<string, string?> inputs)
    {
        var keys = DoseWorksheet.FieldsFor(examType, method).Select(f => f.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var kept = inputs.Where(i => keys.Contains(i.Key) && !string.IsNullOrWhiteSpace(i.Value))
            .ToDictionary(i => i.Key, i => (string?)i.Value!.Trim(), StringComparer.OrdinalIgnoreCase);
        return new DoseExamPreset(null, name.Trim(), examType, method, kept);
    }

    /// <summary>Why a preset can't be saved, or null.</summary>
    public static string? Problem(DoseExamPreset preset)
    {
        if (string.IsNullOrWhiteSpace(preset.Name)) return "Enter a name for the preset.";
        if (preset.Name.Trim().Length > MaxNameLength) return $"The name is too long ({MaxNameLength} characters at most).";
        if (!DoseReport.ExamTypes.Contains(preset.ExamType)) return "Choose an exam type.";
        if (preset.Inputs.Count(i => !string.IsNullOrWhiteSpace(i.Value)) == 0) return "Type the values to keep in the worksheet first.";
        return null;
    }

    /// <summary>Saves a preset; one with the same name (letters without case) is replaced. Returns its ID.</summary>
    public static int Save(DoseExamPreset preset)
    {
        ClientAccess.EnsureCanEdit();
        if (Problem(preset) is { } problem) throw new ArgumentException(problem, nameof(preset));
        var now = DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        var json = JsonSerializer.Serialize(preset.Inputs);
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var existing = preset.Id ?? Db.Query(transaction, "SELECT ID FROM DoseExamPresets WHERE Name = $n COLLATE NOCASE",
            r => r.Int(0), ("$n", preset.Name.Trim())).FirstOrDefault();
        int id;
        if (existing is { } known)
        {
            Db.Execute(transaction, "UPDATE DoseExamPresets SET Name = $n, ExamType = $t, Method = $m, InputsJson = $i, ModifiedDate = $now WHERE ID = $id",
                ("$n", preset.Name.Trim()), ("$t", preset.ExamType), ("$m", preset.Method.NullIfBlank()), ("$i", json), ("$now", now), ("$id", known));
            id = known;
        }
        else
            id = (int)Db.Insert(transaction, """
                                             INSERT INTO DoseExamPresets (Name, ExamType, Method, InputsJson, CreatedDate, ModifiedDate)
                                             VALUES ($n, $t, $m, $i, $now, $now)
                                             """,
                ("$n", preset.Name.Trim()), ("$t", preset.ExamType), ("$m", preset.Method.NullIfBlank()), ("$i", json), ("$now", now));
        transaction.Commit();
        return id;
    }

    public static void Delete(int presetId)
    {
        ClientAccess.EnsureCanEdit();
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        Db.Execute(transaction, "DELETE FROM DoseExamPresets WHERE ID = $id", ("$id", presetId));
        transaction.Commit();
    }

    /// <summary>Every preset, by exam type then name.</summary>
    public static List<DoseExamPreset> GetAll() =>
        Db.Query("SELECT ID, Name, ExamType, Method, InputsJson FROM DoseExamPresets", Read)
            .OrderBy(p => DoseReport.ExamTypes.ToList().IndexOf(p.ExamType)).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

    private static DoseExamPreset Read(SqliteDataReader r) =>
        new(r.Int(0), r.Str(1) ?? "Preset", r.Str(2) ?? DoseReport.Radiography, r.Str(3), ParseInputs(r.Str(4)));

    private static Dictionary<string, string?> ParseInputs(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        try
        {
            return new Dictionary<string, string?>(JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? new(), StringComparer.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
