using System;
using System.Globalization;
using System.Text.RegularExpressions;
namespace Olympus_2.Models.Testing.Suites;

public sealed record PageKey(string Page, string? Table, string? Column, string? Cell, int? Row, bool IsRevision);
public static class PageKeys
{
    private const string Id = "[A-Za-z][A-Za-z0-9_]*";
    private static readonly Regex Pattern = new("^@(?<page>" + Id + ")(?:(?<rev>#rev)|\\.(?<cell>" + Id + ")|\\.(?<table>" + Id + ")\\.(?<column>" + Id + ")#(?<row>[1-9][0-9]*))$", RegexOptions.CultureInvariant);
    private static string CheckedId(string id)
    {
        var match = Regex.Match(id, "^" + Id + "$", RegexOptions.CultureInvariant);
        if (!match.Success || match.Length != id.Length) throw new ArgumentException("Invalid page item id.", nameof(id));
        return id;
    }
    public static string Cell(string page, string cell) => "@" + CheckedId(page) + "." + CheckedId(cell);
    public static string TableCell(string page, string table, string column, int row) =>
        row < 1 ? throw new ArgumentOutOfRangeException(nameof(row)) : "@" + CheckedId(page) + "." + CheckedId(table) + "." + CheckedId(column) + "#" + row.ToString(CultureInfo.InvariantCulture);
    public static string Revision(string page) => "@" + CheckedId(page) + "#rev";
    public static bool IsPageKey(string? key) => TryParse(key, out _);
    public static bool TryParse(string? key, out PageKey result)
    {
        result = new PageKey(string.Empty, null, null, null, null, false);
        if (key is null) return false;
        var m = Pattern.Match(key);
        if (!m.Success || m.Length != key.Length) return false;
        int? row = null;
        if (m.Groups["row"].Success)
        {
            if (!int.TryParse(m.Groups["row"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return false;
            row = n;
        }
        string? Part(string name) => m.Groups[name].Success ? m.Groups[name].Value : null;
        result = new PageKey(m.Groups["page"].Value, Part("table"), Part("column"), Part("cell"), row, m.Groups["rev"].Success);
        return true;
    }
}