using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Testing.Suites;

public sealed record PageCopyReport(int BeyondMaxRows = 0, int MissingKeys = 0, int ChangedLabels = 0, int ConflictedPages = 0)
{
    public static PageCopyReport operator +(PageCopyReport a, PageCopyReport b) => new(
        a.BeyondMaxRows + b.BeyondMaxRows, a.MissingKeys + b.MissingKeys,
        a.ChangedLabels + b.ChangedLabels, a.ConflictedPages + b.ConflictedPages);
}

public interface IPageCopyTarget
{
    SuitePage? SourcePage { get; }
    bool SourceConflicted { get; }
}

public sealed record PageCopyTarget(SuitePage? SourcePage, bool SourceConflicted = false) : IPageCopyTarget;
public sealed record PageCopyResult(Dictionary<string, string?> Keys, PageCopyReport Report);

public static class PageCopier
{
    public static PageCopyResult Copy(IReadOnlyDictionary<string, string?> source, SuitePage page, IPageCopyTarget target)
    {
        var keys = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (target.SourceConflicted) return new(keys, new(ConflictedPages: 1));
        var beyond = new HashSet<(string, int)>();
        var labels = new HashSet<(string, int)>();
        var missing = 0;
        foreach (var (key, value) in source)
        {
            if (!PageKeys.TryParse(key, out var k) || k.Page != page.Id || k.IsRevision || string.IsNullOrEmpty(value)) continue;
            if (k.Table is null)
            {
                if (page.Cells.Any(c => c.Id == k.Cell && c.Kind != PageColumn.Calculated)) keys[key] = value;
                else missing++;
                continue;
            }
            var table = page.Tables.FirstOrDefault(t => t.Id == k.Table);
            if (table is null || !table.Columns.Any(c => c.Id == k.Column && c.Kind != PageColumn.Calculated)) { missing++; continue; }
            var row = k.Row!.Value;
            if (table.Rows.Mode == PageRows.Open)
            {
                if (row > (table.Rows.MaxRows ?? 50)) { beyond.Add((table.Id, row)); continue; }
            }
            else
            {
                var old = target.SourcePage?.Tables.FirstOrDefault(t => t.Id == table.Id)?.Rows.Labels;
                var current = table.Rows.Labels;
                if (old is null || current is null || row > old.Count || row > current.Count ||
                    PageClipboard.Normalize(old[row - 1]) != PageClipboard.Normalize(current[row - 1]))
                { labels.Add((table.Id, row)); continue; }
            }
            keys[key] = value;
        }
        return new(keys, new(beyond.Count, missing, labels.Count));
    }

    public static string ToastText(PageCopyReport report)
    {
        var parts = new List<string>();
        if (report.BeyondMaxRows > 0) parts.Add($"{report.BeyondMaxRows} rows weren't copied: row limit");
        if (report.MissingKeys > 0) parts.Add($"{report.MissingKeys} keys weren't copied: absent from this page");
        if (report.ChangedLabels > 0) parts.Add($"{report.ChangedLabels} rows weren't copied: their labels changed");
        if (report.ConflictedPages > 0) parts.Add($"{report.ConflictedPages} shared pages weren't copied: unresolved conflict");
        return string.Join("; ", parts);
    }
}
