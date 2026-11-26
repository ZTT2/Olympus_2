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
        // Each file column's unit: from its header's brackets, "Exposure (µR)", or from a unit row under the header.
        var fileUnits = headers.Select(HeaderUnit).ToArray();
        string? FileUnit(int index) => index < fileUnits.Length ? fileUnits[index] : null;
        var refusedColumns = new HashSet<int>();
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
            if (line == headerIndex + 1 && (IsUnitRow(cells, initialMaps, table) || IsUnitRow(cells, maps, table)))
            {
                for (var i = 0; i < cells.Count && i < fileUnits.Length; i++)
                    if (cells[i].Trim().Length > 0) fileUnits[i] = cells[i].Trim().Trim('(', ')', '[', ']').Trim();
                continue;
            }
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
                    // A cell's own unit ("2.01 mGy") wins over its column's file unit and is checked for that cell alone.
                    var (number, cellUnit) = SplitCellUnit(raw);
                    var fileUnit = cellUnit ?? FileUnit(map.FileIndex);
                    var check = MeasurementUnits.Compare(fileUnit, column.Unit);
                    if (check.Fit == UnitFit.Refuse)
                    {
                        if (cellUnit is not null) Warn(MeasurementUnits.Reason(check, fileUnit!, column.Unit!));
                        else if (refusedColumns.Add(map.FileIndex)) warnings.Add(MeasurementUnits.Refusal(column.Label ?? column.Id, check, fileUnit!, column.Unit!));
                        continue;
                    }
                    var parsed = cellUnit is null
                        ? ParseTableNumber(raw, column.Unit, mapping?.Decimal ?? "auto", culture)
                        : ParseTableNumber(number, null, mapping?.Decimal ?? "auto", culture);
                    var stored = parsed.Text;
                    if (!parsed.IsValid) { Warn($"'{raw}' is not a number"); continue; }
                    if (check.Fit == UnitFit.Convert)
                    {
                        // Only the decimal point moves (decimal, not a double multiply); the text is what the cell stores.
                        if (!MeasurementUnits.TryShift(parsed.Value!.Value, check.Shift, out var shifted))
                        { Warn($"'{raw}' {fileUnit} cannot be given in {column.Unit}, not filled"); continue; }
                        var exact = MeasurementUnits.Format(shifted, CultureInfo.InvariantCulture);
                        values[column.Id] = new(double.Parse(exact, CultureInfo.InvariantCulture), exact, parsed.Ambiguous);
                        stored = exact;
                    }
                    else values[column.Id] = new(parsed.Value, null, parsed.Ambiguous);
                    if (parsed.Ambiguous) Warn($"ambiguous value '{raw}' stored as {stored}");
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

    // The unit in a header's trailing brackets, "Exposure (µR)"; bracket text that is not a unit, "(tube 1)", is ignored.
    private static string? HeaderUnit(string header) =>
        Regex.Match(header.Trim(), @"\(([^()]*)\)\s*$") is { Success: true } match && match.Groups[1].Value.Trim() is { Length: > 0 } unit &&
        MeasurementUnits.LooksLikeUnit(unit) ? unit : null;
    // A number followed by its own unit, "2.01 mGy": the number text and the unit; "%" and a bare number have no unit.
    // The number takes its whole exponent first (atomic group), and a unit never starts with e/E followed by a sign, a
    // digit or the end, so "1.2E-3" is a number and "3 E" is not read as 3 with a unit E.
    private static (string Number, string? Unit) SplitCellUnit(string raw)
    {
        var match = Regex.Match(raw, @"^(?<number>(?>[+-]?[0-9.,]*[0-9](?:[eE][+-]?[0-9]+)?))\s*(?![eE](?:[+-]|[0-9]|$))(?<unit>[^\s0-9.,+\-%].*)$");
        return match.Success ? (match.Groups["number"].Value, match.Groups["unit"].Value.Trim()) : (raw, null);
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
            var bare = value.Trim('(', ')').Trim();
            // The column's own unit, or any unit MeasurementUnits knows (a different one is converted or refused per column).
            if (!(!string.IsNullOrEmpty(unit) && string.Equals(bare, unit, StringComparison.OrdinalIgnoreCase)) && !MeasurementUnits.IsKnown(bare)) return false;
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
