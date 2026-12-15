using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Olympus_2.Services;

/// <summary>A spreadsheet read from a CSV file: the header row and the data rows (each padded to the header's length).</summary>
public sealed record CsvTable(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    /// <summary>The row of the file each data row stands in, when it is not simply the one after the last (a workbook with a title or blank rows).</summary>
    public IReadOnlyList<int>? RowNumbers { get; init; }

    /// <summary>The cell of a row in a column, or "" when the row is shorter.</summary>
    public static string Cell(IReadOnlyList<string> row, int column) => column >= 0 && column < row.Count ? row[column] : string.Empty;
}

/// <summary>The most rows, columns and characters of a cell that <see cref="CsvReader"/> keeps of a file nobody vouches for; the rest is left out.</summary>
public sealed record CsvLimits(int Rows, int Columns, int CellText);

/// <summary>
/// Reads CSV as Excel, LibreOffice and <see cref="CsvWriter"/> write it: quoted fields with doubled quotes and line breaks
/// inside, a byte-order mark, and comma, semicolon or tab between fields (whichever the header row uses most). The apostrophe
/// <see cref="CsvWriter.Field"/> puts before text that a spreadsheet could read as a formula is taken off again.
/// Blank lines are skipped. Pure.
/// </summary>
public static class CsvReader
{
    public static CsvTable Read(string text, CsvLimits? limits = null)
    {
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];
        var delimiter = DelimiterOf(text);
        var filled = Parse(text, delimiter, limits?.Columns ?? int.MaxValue, limits?.CellText ?? int.MaxValue)
            .Where(row => row.Any(cell => !string.IsNullOrWhiteSpace(cell)));
        var lines = (limits is null ? filled : filled.Take(limits.Rows + 1)).ToList();   // and the header row
        if (lines.Count == 0) return new CsvTable(Array.Empty<string>(), Array.Empty<IReadOnlyList<string>>());
        var headers = lines[0].Select(h => h.Trim()).ToList();
        var rows = lines.Skip(1)
            .Select(row => (IReadOnlyList<string>)Enumerable.Range(0, Math.Max(headers.Count, row.Count))
                .Select(i => i < row.Count ? Unescape(row[i].Trim()) : string.Empty).ToList())
            .ToList();
        return new CsvTable(headers, rows);
    }

    /// <summary>The separator the first line uses most: comma (the default), semicolon or tab.</summary>
    internal static char DelimiterOf(string text)
    {
        var end = text.IndexOfAny(new[] { '\r', '\n' });
        var first = end < 0 ? text : text[..end];
        var candidates = new[] { ',', ';', '\t' };
        var best = candidates.OrderByDescending(c => first.Count(x => x == c)).First();
        return first.Count(x => x == best) == 0 ? ',' : best;
    }

    /// <summary>Takes off the apostrophe <see cref="CsvWriter.Field"/> adds before =, +, -, @, tab or return.</summary>
    internal static string Unescape(string cell) =>
        cell.Length > 1 && cell[0] == '\'' && "=+-@\t\r".Contains(cell[1], StringComparison.Ordinal) ? cell[1..] : cell;

    private static IEnumerable<List<string>> Parse(string text, char delimiter, int maxColumns, int maxCellText)
    {
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        void Append(char c)
        {
            if (field.Length < maxCellText) field.Append(c);
        }

        void EndCell()
        {
            if (row.Count < maxColumns) row.Add(field.ToString());
            field.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"') Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    Append('"');
                    i++;
                }
                else quoted = false;
                continue;
            }

            if (c == '"' && field.Length == 0) quoted = true;
            else if (c == delimiter) EndCell();
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                EndCell();
                yield return row;
                row = new List<string>();
            }
            else Append(c);
        }

        if (field.Length > 0 || row.Count > 0)
        {
            EndCell();
            yield return row;
        }
    }
}
