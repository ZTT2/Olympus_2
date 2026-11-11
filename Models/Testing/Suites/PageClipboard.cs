using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Olympus_2.Models.Testing.Suites.Formulas;
namespace Olympus_2.Models.Testing.Suites;

public sealed record PastedBlock(IReadOnlyList<IReadOnlyList<string>> Rows, CultureInfo Culture);
public sealed record ParsedPageNumber(double? Value, bool Ambiguous)
{
    public bool IsValid => Value is not null;
    public string? Text => Value?.ToString("R",CultureInfo.InvariantCulture);
}
public sealed class PagePasteResult
{
    public PageEntries Entries { get; init; } = new();
    public Dictionary<(string Column, int Row), string> Drafts { get; } = new();
    public Dictionary<string,string> CellDrafts { get; } = new(StringComparer.Ordinal);
    public HashSet<(string Column,int Row)> AmbiguousCells { get; } = new();
    public HashSet<string> AmbiguousPageCells { get; } = new(StringComparer.Ordinal);
    public (string Input,string Stored)? FirstAmbiguous { get; internal set; }
    public int Dropped { get; internal set; }
    public int InvalidNumbers { get; internal set; }
    public int Ambiguous { get; internal set; }
    public int InvalidChoices { get; internal set; }
    public int Truncated { get; internal set; }
    public int TextLimitRefusals { get; internal set; }
    public bool HeaderDropped { get; internal set; }
    public int DisplayedRows { get; internal set; }
}

/// <summary>Pure clipboard parsing and input page paste operations.</summary>
public static class PageClipboard
{
    public static string Normalize(string text) => Regex.Replace(text.Trim(), @"\s+", " ").ToLowerInvariant();

    public static PastedBlock Parse(string text, CultureInfo culture)
    {
        var rows = new List<IReadOnlyList<string>>(); var row = new List<string>(); var field = new StringBuilder();
        var quoted = false; var atStart = true; var endedRow = false;
        for (var i=0; i<text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"')
                {
                    if (i+1<text.Length && text[i+1] == '"') { field.Append('"'); i++; }
                    else quoted = false;
                }
                else if (c is '\r' or '\n') { if (c == '\r' && i+1<text.Length && text[i+1] == '\n') i++; field.Append(' '); }
                else field.Append(c);
                endedRow = false; continue;
            }
            if (atStart && c == '"') { quoted = true; atStart = false; endedRow = false; continue; }
            if (c == '\t') { row.Add(field.ToString()); field.Clear(); atStart = true; endedRow = false; }
            else if (c is '\r' or '\n')
            {
                if (c == '\r' && i+1<text.Length && text[i+1] == '\n') i++;
                row.Add(field.ToString()); rows.Add(row); row = new(); field.Clear(); atStart = true; endedRow = true;
            }
            else { field.Append(c); atStart = false; endedRow = false; }
        }
        if (!endedRow) { row.Add(field.ToString()); rows.Add(row); }
        return new PastedBlock(rows,culture);
    }

    public static ParsedPageNumber ParseNumber(string text, CultureInfo culture) => ParseNumber(text,culture,null);
    public static ParsedPageNumber ParseNumber(string text, CultureInfo culture, string? unit)
    {
        var s = text.Trim();
        if (!string.IsNullOrEmpty(unit) && s.EndsWith(unit,StringComparison.OrdinalIgnoreCase)) s = s[..^unit.Length].TrimEnd();
        if (s.EndsWith('%')) s = s[..^1].TrimEnd();
        var match = Regex.Match(s,@"^(?<sign>[+-]?)(?<mantissa>(?:[0-9]+(?:[.,][0-9]+)*|[.,][0-9]+))(?<exp>[eE][+-]?[0-9]+)?$");
        if (!match.Success) return new(null,false);
        var m = match.Groups["mantissa"].Value; var ambiguous = false;
        var commas = m.Count(c => c == ','); var points = m.Count(c => c == '.');
        if (commas > 0 && points > 0)
        {
            var last = Math.Max(m.LastIndexOf(','),m.LastIndexOf('.')); var dec = m[last]; var group = dec == ',' ? '.' : ',';
            var whole = m[..last]; var fraction = m[(last+1)..];
            if (whole.Contains(dec) || fraction.Any(c => !char.IsAsciiDigit(c)) || !Grouped(whole,group)) return new(null,false);
            m = whole.Replace(group.ToString(),"") + "." + fraction;
        }
        else if (commas+points > 0)
        {
            var sep = commas > 0 ? ',' : '.'; var pieces = m.Split(sep);
            if (pieces.Length > 2)
            {
                if (!Grouped(m,sep)) return new(null,false);
                m = string.Concat(pieces);
            }
            else
            {
                var zeros = pieces[0].Length == 0 || pieces[0].All(c => c == '0');
                ambiguous = pieces[1].Length == 3 && !zeros;
                var decimalSeparator = !ambiguous || culture.NumberFormat.NumberDecimalSeparator == sep.ToString();
                m = decimalSeparator ? (pieces[0].Length == 0 ? "0" : pieces[0]) + "." + pieces[1] : string.Concat(pieces);
            }
        }
        var number = match.Groups["sign"].Value + m + match.Groups["exp"].Value;
        return double.TryParse(number,NumberStyles.Float,CultureInfo.InvariantCulture,out var value) && double.IsFinite(value) ? new(value,ambiguous) : new(null,false);
    }
    private static bool Grouped(string text, char separator)
    {
        var groups = text.Split(separator);
        return groups[0].Length > 0 && groups.All(g => g.All(char.IsAsciiDigit)) && groups.Skip(1).All(g => g.Length == 3);
    }
    private static PageEntries Copy(PageEntries? source)
    {
        var entries = new PageEntries();
        if (source is null) return entries;
        foreach (var (key,value) in source.Values) entries.Values[key] = value;
        foreach (var (key,value) in source.Cells) entries.Cells[key] = value;
        return entries;
    }

    /// <summary>Applies a block at a 1-based physical row and column. Returns a new entry map.</summary>
    public static PagePasteResult ApplyTo(PastedBlock block, PageTable table, int row, int column, PageEntries? existing = null)
    {
        if (row < 1 || column < 1) throw new ArgumentOutOfRangeException(row < 1 ? nameof(row) : nameof(column));
        var result = new PagePasteResult { Entries = Copy(existing) };
        var columns = table.Columns.Skip(column-1).Where(c => c.Kind != PageColumn.Calculated).ToList();
        var max = table.Rows.Mode == PageRows.Fixed ? table.Rows.Labels?.Count ?? 0 : table.Rows.MaxRows ?? 50;
        var rows = block.Rows.ToList();
        if (IsHeader(rows,columns,block.Culture)) { result.HeaderDropped = true; rows.RemoveAt(0); }
        var textIds = table.Columns.Where(c => c.Kind == PageColumn.Text).Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        long totalText = result.Entries.Values.Where(p => p.Key.Table == table.Id && textIds.Contains(p.Key.Column)).Sum(p => (long)(p.Value?.Length ?? 0));
        var highest = result.Entries.Values.Where(p => p.Key.Table == table.Id && !string.IsNullOrEmpty(p.Value)).Select(p => p.Key.Row).DefaultIfEmpty(0).Max();
        for (var r=0;r<rows.Count;r++)
            for (var c=0;c<rows[r].Count;c++)
            {
                var raw = rows[r][c];
                if (r+row > max || c >= columns.Count) { result.Dropped++; continue; }
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var target = columns[c]; var position = r+row; var text = raw.Trim();
                highest = Math.Max(highest,position);
                if (target.Kind == PageColumn.Reading)
                {
                    var number = ParseNumber(text,block.Culture,target.Unit);
                    if (!number.IsValid) { result.InvalidNumbers++; result.Drafts[(target.Id,position)] = raw; continue; }
                    if (number.Ambiguous)
                    {
                        result.Ambiguous++; result.AmbiguousCells.Add((target.Id,position)); result.FirstAmbiguous ??= (raw,number.Text!);
                    }
                    text = number.Text!;
                }
                else if (target.Kind == PageColumn.Choice)
                {
                    var pick = target.Items?.FirstOrDefault(i => Normalize(i) == Normalize(text));
                    if (pick is null) { result.InvalidChoices++; result.Drafts[(target.Id,position)] = raw; continue; }
                    text = pick;
                }
                else if (target.Kind == PageColumn.Text)
                {
                    if (text.Length > 1000) { text = text[..1000]; result.Truncated++; }
                    var old = result.Entries.TableCell(table.Id,target.Id,position)?.Length ?? 0;
                    if (totalText-old+text.Length > 100000) { result.TextLimitRefusals++; continue; }
                    totalText += text.Length-old;
                }
                result.Entries.TableCell(table.Id,target.Id,position,text); highest = Math.Max(highest,position);
            }
        result.DisplayedRows = table.Rows.Mode == PageRows.Fixed ? max : Math.Min(max,Math.Max(table.Rows.Start ?? 3,highest));
        return result;
    }
    private static bool IsHeader(IReadOnlyList<IReadOnlyList<string>> rows, IReadOnlyList<PageColumn> columns, CultureInfo culture)
    {
        if (rows.Count < 2) return false;
        var letter = false; var numericNext = false;
        for (var i=0;i<Math.Min(columns.Count,rows[0].Count);i++)
        {
            if (columns[i].Kind != PageColumn.Reading) continue;
            var first = rows[0][i].Trim();
            if (first.Length > 0 && (ParseNumber(first,culture,columns[i].Unit).IsValid || Regex.IsMatch(first,@"^[+-]?[0-9.,]"))) return false;
            letter |= first.Any(char.IsLetter);
            var next = i < rows[1].Count ? rows[1][i].Trim() : "";
            if (next.Length > 0) { if (!ParseNumber(next,culture,columns[i].Unit).IsValid) return false; numericNext = true; }
        }
        return letter && numericNext;
    }
    public static PagePasteResult ApplyTo(PastedBlock block, SuitePage page, int cell, PageEntries? existing = null)
    {
        if (cell < 1) throw new ArgumentOutOfRangeException(nameof(cell));
        var result = new PagePasteResult { Entries = Copy(existing) }; var cells = page.Cells.Skip(cell-1).Where(c => c.Kind == PageColumn.Reading).ToList(); var i=0;
        foreach (var raw in block.Rows.SelectMany(r => r))
        {
            if (i >= cells.Count) { result.Dropped++; continue; }
            var target = cells[i++]; if (string.IsNullOrWhiteSpace(raw)) continue;
            var number = ParseNumber(raw,block.Culture,target.Unit);
            if (!number.IsValid) { result.InvalidNumbers++; result.CellDrafts[target.Id] = raw; continue; }
            if (number.Ambiguous) { result.Ambiguous++; result.AmbiguousPageCells.Add(target.Id); result.FirstAmbiguous ??= (raw,number.Text!); }
            result.Entries.Cell(target.Id,number.Text);
        }
        return result;
    }
}
