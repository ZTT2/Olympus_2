using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.ViewModels;

/// <summary>The Not synced badges on the list rows of the record's tabs (units, tests, follow-ups, documents, ...).</summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>A row key's prefix (<see cref="UnitKey"/>, <see cref="SessionKey"/>, ...) and the sync table of its record; longest prefix first.</summary>
    private static readonly (string Prefix, string Table)[] RowTables =
    [
        ("doc", "SiteDocuments"), ("sh", "ShieldingDesigns"), ("u", "Units"), ("s", "TestSessions"), ("f", "TestIssues"),
        ("d", "DoseReports"), ("r", "UnitReports"), ("c", "SiteContacts")
    ];

    private static readonly IReadOnlyList<string> PendingTables = Array.ConvertAll(RowTables, t => t.Table);

    /// <summary>The record's changes not on the sync service yet; read with each record load and after each sync run.</summary>
    private readonly PendingSyncWatcher _pendingSync;

    /// <summary>The row with its Not synced badge shown when its record has a change not sent yet (group headings never).</summary>
    private WorkspaceRow WithPendingSync(WorkspaceRow row) =>
        row.IsRecord && RecordOf(row.Key) is { } record && _pendingSync.IsPending(record.Table, record.Id) ? row with { NotSynced = true } : row;

    /// <summary>The sync table and local id a row key stands for ("doc12" is site document 12); null for any other key.</summary>
    internal static (string Table, long Id)? RecordOf(string key)
    {
        foreach (var (prefix, table) in RowTables)
            if (key.StartsWith(prefix, StringComparison.Ordinal)
                && long.TryParse(key.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return (table, id);
        return null;
    }

    /// <summary>A sync run finished: the tab's rows show their badges again (the selected row stays).</summary>
    private void ShowPendingSync()
    {
        if (_record is null) return;
        ShowTab(SelectedRow?.Key);
    }
}
