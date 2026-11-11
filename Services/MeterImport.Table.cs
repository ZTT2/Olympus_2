using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites;

namespace Olympus_2.Services;

public static partial class MeterImport
{
    public const string RowLabelColumn = ":rowLabel";

    public static TableImportResult ParseTable(string text, PageTable table, PageImport? mapping, CultureInfo? culture = null,
        TableImportMapping? importMapping = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var lines = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var headerIndex = mapping?.SkipRows ?? 0;
        if (headerIndex >= lines.Length || string.IsNullOrWhiteSpace(lines[headerIndex]))
            return new(Array.Empty<ImportedRow>(), new[] { "The file has no header row." }, new(Array.Empty<FileColumnMap>(), ','));
        var delimiter = DetectDelimiter(lines[headerIndex]);
        var headers = Split(lines[headerIndex], delimiter);
        var columns = table.Columns.Where(c => c.Kind != PageColumn.Calculated).ToList();
        var initialMaps = headers.Select((header, i) =>
        {
            var clean = CleanHeader(header);
            var column = columns.FirstOrDefault(c => mapping?.Columns?.GetValueOrDefault(c.Id)?.Any(a => EqualHeader(a, clean)) == true)
                ?? columns.FirstOrDefault(c => EqualHeader(c.Id, clean) || EqualHeader(c.Label, clean));
            var rowLabel = table.Rows.Mode == PageRows.Fixed &&
                (mapping?.RowHeader is { } rowHeader ? EqualHeader(rowHeader, clean) : i == 0 && EqualHeader(table.RowLabel ?? "Row", clean));
            return new FileColumnMap(i, header.Trim(), rowLabel ? RowLabelColumn : column?.Id);
        }).ToArray();
        var maps = initialMaps.Select(m => importMapping?.Columns.FirstOrDefault(c => c.FileIndex == m.FileIndex) ?? m).ToArray();
        var resultMapping = new TableImportMapping(maps, delimiter)
        {
            MatchRowsByLabel = table.Rows.Mode == PageRows.Fixed && (mapping?.RowHeader is not null ||
                initialMaps.Any(m => m.ColumnId == RowLabelColumn) || maps.Any(m => m.ColumnId == RowLabelColumn))
        };
        var rows = new List<ImportedRow>(); var warnings = new List<string>();
        if (resultMapping.MatchRowsByLabel && !maps.Any(m => m.ColumnId == RowLabelColumn))
            warnings.Add("The row-label header is not mapped; file rows cannot be matched to table rows.");
        foreach (var duplicate in maps.Where(m => m.ColumnId is not null).GroupBy(m => m.ColumnId).Where(g => g.Count() > 1))
            warnings.Add($"More than one file column maps to {duplicate.Key}; the last value is used.");
        for (var line = headerIndex + 1; line < lines.Length; line++)
        {
            if (string.IsNullOrWhiteSpace(lines[line])) continue;
            var cells = Split(lines[line], delimiter);
            if (line == headerIndex + 1 && (IsUnitRow(cells, initialMaps, table) || IsUnitRow(cells, maps, table))) continue;
            string? label = null;
            var values = new Dictionary<string, ImportedCell>(StringComparer.Ordinal);
            foreach (var map in maps.Where(m => m.ColumnId is not null && m.FileIndex < cells.Count))
            {
                var raw = cells[map.FileIndex].Trim();
                if (map.ColumnId == RowLabelColumn) { label = raw; continue; }
                if (raw.Length == 0) continue;
                var column = columns.FirstOrDefault(c => c.Id == map.ColumnId);
                if (column is null) continue;
                void Warn(string message) => warnings.Add($"Line {line + 1}, column {map.Header}: {message}");
                if (column.Kind == PageColumn.Reading)
                {
                    var parsed = ParseTableNumber(raw, column.Unit, mapping?.Decimal ?? "auto", culture);
                    if (!parsed.IsValid) { Warn($"'{raw}' is not a number"); continue; }
                    values[column.Id] = new(parsed.Value, null, parsed.Ambiguous);
                    if (parsed.Ambiguous) Warn($"ambiguous value '{raw}' stored as {parsed.Text}");
                }
                else if (column.Kind == PageColumn.Choice)
                {
                    var item = column.Items?.FirstOrDefault(i => PageClipboard.Normalize(i) == PageClipboard.Normalize(raw));
                    if (item is null) { Warn($"'{raw}' is not in the list"); continue; }
                    values[column.Id] = new(null, item, false);
                }
                else
                {
                    if (raw.Length > 1000) { raw = raw[..1000]; Warn("Text is limited to 1,000 characters; the value was cut"); }
                    values[column.Id] = new(null, raw, false);
                }
            }
            rows.Add(new(label, line + 1, values));
        }
        return new(rows, warnings, resultMapping);
    }

    private static string CleanHeader(string text) => Regex.Replace(text.Trim().TrimStart('\uFEFF'), @"\s*\([^()]*\)\s*$", "").Trim();
    private static bool EqualHeader(string? header, string other) => header is not null &&
        string.Equals(CleanHeader(header), CleanHeader(other), StringComparison.OrdinalIgnoreCase);
    private static bool IsUnitRow(IReadOnlyList<string> cells, IReadOnlyList<FileColumnMap> maps, PageTable table)
    {
        var nonempty = 0;
        for (var i = 0; i < cells.Count; i++)
        {
            var value = cells[i].Trim();
            if (value.Length == 0) continue;
            nonempty++;
            var column = maps.FirstOrDefault(m => m.FileIndex == i)?.ColumnId;
            var unit = table.Columns.FirstOrDefault(c => c.Id == column)?.Unit;
            if (string.IsNullOrEmpty(unit) || !string.Equals(value.Trim('(', ')').Trim(), unit, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return nonempty > 0;
    }
    private static ParsedPageNumber ParseTableNumber(string raw, string? unit, string rule, CultureInfo culture)
    {
        if (rule == "auto") return PageClipboard.ParseNumber(raw, culture, unit);
        var value = raw.Trim();
        if (!string.IsNullOrEmpty(unit) && value.EndsWith(unit, StringComparison.OrdinalIgnoreCase)) value = value[..^unit.Length].TrimEnd();
        if (value.EndsWith('%')) value = value[..^1].TrimEnd();
        var decimalPoint = rule == "comma" ? ',' : '.';
        var group = rule == "comma" ? '.' : ',';
        var d = Regex.Escape(decimalPoint.ToString()); var g = Regex.Escape(group.ToString());
        if (!Regex.IsMatch(value, @"^[+-]?(?:(?:\d+|\d{1,3}(?:" + g + @"\d{3})+)(?:" + d + @"\d+)?|" + d + @"\d+)(?:[eE][+-]?\d+)?$")) return new(null, false);
        value = value.Replace(group.ToString(), "").Replace(decimalPoint, '.');
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? new(number, false) : new(null, false);
    }
}
