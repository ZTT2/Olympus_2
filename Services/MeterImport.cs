using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Services;

/// <summary>One reading from a meter file: the quantity's name, its value and unit as the meter wrote them.</summary>
public sealed record MeterReading(string Name, double? Value, string? Unit);

/// <summary>The readings found in a file, plus the lines that couldn't be read (shown to the physicist, never dropped silently).</summary>
public sealed record MeterImportResult(IReadOnlyList<MeterReading> Readings, IReadOnlyList<string> Warnings);

/// <summary>
/// Reads the CSV that dosimeter software exports and fills matching results in a session. Columns are found by
/// name (Name / Parameter / Test, Value / Result / Reading, Unit / Units), in any order, so one reader handles most
/// exports. Vendor-specific binary or XML formats aren't read here.
/// </summary>
public static partial class MeterImport
{
    private static readonly string[] NameColumns = { "name", "parameter", "test", "quantity" };
    private static readonly string[] ValueColumns = { "value", "result", "reading", "measured" };
    private static readonly string[] UnitColumns = { "unit", "units" };

    public static MeterImportResult Parse(string text)
    {
        var readings = new List<MeterReading>();
        var warnings = new List<string>();
        var lines = text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
            .Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count == 0) return new MeterImportResult(readings, new[] { "The file is empty." });

        var header = Split(lines[0]).Select(h => h.Trim().ToLowerInvariant()).ToList();
        var nameIndex = IndexOf(header, NameColumns);
        var valueIndex = IndexOf(header, ValueColumns);
        var unitIndex = IndexOf(header, UnitColumns);
        if (nameIndex < 0 || valueIndex < 0)
        {
            warnings.Add("The header needs a name column (Name, Parameter or Test) and a value column (Value, Result or Reading).");
            return new MeterImportResult(readings, warnings);
        }

        for (var i = 1; i < lines.Count; i++)
        {
            var cells = Split(lines[i]);
            if (cells.Count <= Math.Max(nameIndex, valueIndex))
            {
                warnings.Add($"Line {i + 1}: too few columns, skipped.");
                continue;
            }

            var name = cells[nameIndex].Trim();
            var raw = cells[valueIndex].Trim();
            if (name.Length == 0)
            {
                warnings.Add($"Line {i + 1}: no name, skipped.");
                continue;
            }

            if (raw.Length == 0)
            {
                readings.Add(new MeterReading(name, null, unitIndex >= 0 && unitIndex < cells.Count ? cells[unitIndex].Trim() : null));
                continue;
            }

            if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                warnings.Add($"Line {i + 1}: '{raw}' is not a number, skipped.");
                continue;
            }

            var unit = unitIndex >= 0 && unitIndex < cells.Count ? cells[unitIndex].Trim() : null;
            readings.Add(new MeterReading(name, value, string.IsNullOrEmpty(unit) ? null : unit));
        }

        return new MeterImportResult(readings, warnings);
    }

    /// <summary>
    /// Copies readings into the matching results of a session (by test name, ignoring case). A reading matches a result
    /// whose name equals it, or else one whose name contains it. Returns the names that didn't match any result.
    /// </summary>
    public static IReadOnlyList<string> Apply(TestSession session, IEnumerable<MeterReading> readings)
    {
        var unmatched = new List<string>();
        foreach (var reading in readings)
        {
            if (reading.Value is not { } value)
            {
                unmatched.Add(reading.Name);
                continue;
            }

            var target = session.Results.FirstOrDefault(r => string.Equals(r.TestName, reading.Name, StringComparison.OrdinalIgnoreCase))
                         ?? session.Results.FirstOrDefault(r => r.TestName.Contains(reading.Name, StringComparison.OrdinalIgnoreCase));
            if (target is null)
                unmatched.Add(reading.Name);
            else
                target.ResultValue = value;
        }

        return unmatched;
    }

    private static int IndexOf(List<string> header, string[] candidates)
    {
        foreach (var candidate in candidates)
        {
            var index = header.IndexOf(candidate);
            if (index >= 0) return index;
        }

        return -1;
    }

    /// <summary>Splits one CSV line, honouring double-quoted fields with commas and doubled quotes inside them.</summary>
    internal static List<string> Split(string line, char delimiter = ',')
    {
        var cells = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else current.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == delimiter) { cells.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }

        cells.Add(current.ToString());
        return cells;
    }

    public static char DetectDelimiter(string headerLine)
    {
        var counts = new Dictionary<char, int> { [','] = 0, [';'] = 0, ['\t'] = 0 };
        var quoted = false;
        for (var i = 0; i < headerLine.Length; i++)
        {
            if (headerLine[i] == '"')
            {
                if (quoted && i + 1 < headerLine.Length && headerLine[i + 1] == '"') i++;
                else quoted = !quoted;
            }
            else if (!quoted && counts.ContainsKey(headerLine[i])) counts[headerLine[i]]++;
        }
        var best = counts.Max(p => p.Value);
        var winners = counts.Where(p => p.Value == best).ToList();
        return best == 0 || winners.Count != 1 ? ',' : winners[0].Key;
    }
}
