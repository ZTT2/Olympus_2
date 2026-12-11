using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Services;

/// <summary>The readings of a meter log, in the order logged, and the lines that couldn't be read.</summary>
public sealed record MeterLogResult(IReadOnlyList<double> Values, string? Unit, IReadOnlyList<string> Warnings);

public static partial class MeterImport
{
    private static readonly string[] LogValueColumns = { "value", "reading", "result", "measured", "dose rate", "rate", "dose", "exposure" };

    /// <summary>
    /// Reads a meter's logged readings (SHD.13): a CSV or a pasted column, one reading per line, in the order taken. With a header,
    /// the value column is found by name (Value, Reading, Dose rate …) and a Unit column is read; with no header, each line's last
    /// number is the reading. Blank lines are skipped; a line with no number is reported, never dropped silently.
    /// </summary>
    public static MeterLogResult ParseLog(string text)
    {
        var values = new List<double>();
        var warnings = new List<string>();
        var lines = text.TrimStart('﻿').Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
            .Select((l, i) => (Line: l.Trim(), Number: i + 1)).Where(l => l.Line.Length > 0).ToList();
        if (lines.Count == 0) return new MeterLogResult(values, null, new[] { "Nothing to read." });

        var delimiter = DetectDelimiter(lines[0].Line);
        var header = Split(lines[0].Line, delimiter).Select(h => h.Trim().ToLowerInvariant()).ToList();
        var hasHeader = header.Any(h => h.Length > 0 && !double.TryParse(h, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) &&
                        !TryLastNumber(header, out _);
        var valueIndex = hasHeader ? header.FindIndex(h => LogValueColumns.Any(c => h.Contains(c, StringComparison.Ordinal))) : -1;
        var unitIndex = hasHeader ? IndexOf(header, UnitColumns) : -1;
        string? unit = null;

        foreach (var (line, number) in hasHeader ? lines.Skip(1) : lines)
        {
            var cells = Split(line, delimiter);
            double value;
            if (valueIndex >= 0)
            {
                if (valueIndex >= cells.Count ||
                    !double.TryParse(cells[valueIndex].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    warnings.Add($"Line {number}: no reading, skipped.");
                    continue;
                }
            }
            else if (!TryLastNumber(cells, out value))
            {
                warnings.Add($"Line {number}: no reading, skipped.");
                continue;
            }

            values.Add(value);
            if (unit is null && unitIndex >= 0 && unitIndex < cells.Count && cells[unitIndex].Trim() is { Length: > 0 } u) unit = u;
        }

        return new MeterLogResult(values, unit, warnings);
    }

    private static bool TryLastNumber(IEnumerable<string> cells, out double value)
    {
        foreach (var cell in cells.Reverse())
            if (double.TryParse(cell.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return true;
        value = 0;
        return false;
    }
}
