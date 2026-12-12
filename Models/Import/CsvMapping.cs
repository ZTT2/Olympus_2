using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Services;

namespace Olympus_2.Models.Import;

/// <summary>
/// A field a column of an imported CSV file can fill (shared block #17): its label in the Columns step and the header names
/// that map to it on their own (compared as <see cref="CsvMapping.Key"/>). An import's "(don't import)" field has
/// <see cref="IsIgnore"/> set.
/// </summary>
public interface ICsvField
{
    string Label { get; }

    IReadOnlyList<string> Headers { get; }

    bool IsIgnore { get; }
}

/// <summary>
/// The parts every CSV import shares (shared block #17, ADM.12 made it generic from the Sites and Units import): guess each
/// column's field from its header, find a field chosen twice, read a row's cell by field, and describe an update field by field.
/// </summary>
public static class CsvMapping
{
    /// <summary>Header text as compared with <see cref="ICsvField.Headers"/>: lower case letters and digits only.</summary>
    public static string Key(string header) =>
        new string((header ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    /// <summary>
    /// The field each column maps to by its header name; each field goes to the first column that names it, the others get
    /// <paramref name="ignore"/>.
    /// </summary>
    public static List<TField> Guess<TField>(IReadOnlyList<string> headers, IEnumerable<TField> fields, TField ignore) where TField : ICsvField
    {
        ArgumentNullException.ThrowIfNull(headers);
        var choices = fields.Where(f => !f.IsIgnore).ToList();
        var used = new HashSet<string>();
        var mapping = new List<TField>();
        foreach (var header in headers)
        {
            var key = Key(header);
            var match = choices.FirstOrDefault(f => !used.Contains(f.Label) && f.Headers.Contains(key));
            if (match is not null) used.Add(match.Label);
            mapping.Add(match ?? ignore);
        }
        return mapping;
    }

    /// <summary>"Email is chosen for more than one column." when a field fills two columns, else null.</summary>
    public static string? ChosenTwiceProblem<TField>(IEnumerable<TField> mapping) where TField : ICsvField
    {
        var twice = mapping.Where(f => !f.IsIgnore).GroupBy(f => f.Label).FirstOrDefault(g => g.Count() > 1);
        return twice is null ? null : $"{twice.Key} is chosen for more than one column.";
    }

    /// <summary>
    /// The trimmed cell of <paramref name="row"/> in the first column mapped to <paramref name="field"/>, or null when no column
    /// is or the cell is blank.
    /// </summary>
    public static string? Cell<TField>(IReadOnlyList<string> row, IReadOnlyList<TField> mapping, TField field)
    {
        for (var i = 0; i < mapping.Count; i++)
            if (EqualityComparer<TField>.Default.Equals(mapping[i], field))
                return CsvTable.Cell(row, i).NullIfBlank();
        return null;
    }

    /// <summary>"e.g. CT, MRI" (the first three different filled cells of a column), or "(empty)".</summary>
    public static string Sample(CsvTable table, int column)
    {
        var sample = string.Join(", ", table.Rows.Select(r => CsvTable.Cell(r, column)).Where(c => c.Length > 0).Distinct().Take(3));
        return sample.Length == 0 ? "(empty)" : "e.g. " + sample;
    }
}

/// <summary>
/// What an import's update changes, field by field ("Room: Room 4 to Room 6", "Make: (none) to GE"): shared block #17, the
/// generic form of the Sites and Units import's change list (EQM.10).
/// </summary>
public sealed class ChangeList
{
    private readonly List<string> _items = new();

    public IReadOnlyList<string> Items => _items;

    /// <summary>"(none)" for a blank value, else the trimmed text.</summary>
    public static string Show(string? s) => string.IsNullOrWhiteSpace(s) ? "(none)" : s.Trim();

    /// <summary>Adds "label: stored to imported" when an imported value is given and differs from the stored one (case and spaces ignored).</summary>
    public ChangeList Text(string label, string? stored, string? imported)
    {
        if (Differs(stored, imported))
            _items.Add($"{label}: {Show(stored)} to {Show(imported)}");
        return this;
    }

    /// <summary>An imported value is given and differs from the stored one (case and runs of spaces ignored).</summary>
    public static bool Differs(string? stored, string? imported) => imported is not null && stored.Norm() != imported.Norm();

    /// <summary>Adds "label: was to now" as written.</summary>
    public ChangeList Add(string label, string was, string now)
    {
        _items.Add($"{label}: {was} to {now}");
        return this;
    }
}
