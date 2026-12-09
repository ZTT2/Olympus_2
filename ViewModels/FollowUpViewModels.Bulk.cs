using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.ViewModels;

// Select several and act once (FUP-06): Shift and Ctrl select rows; while 2+ are selected the bulk-action bar takes the filter
// bar's place (Mark Site Told, Assign, Set Severity) and the sheet closes. Each action is one write with one Undo toast.
public partial class FollowUpsViewModel
{
    /// <summary>The list's selected rows (the view keeps it current through <see cref="SetSelectedRows"/>).</summary>
    public IReadOnlyList<IssueRow> SelectedRows { get; private set; } = Array.Empty<IssueRow>();

    /// <summary>The list's selection changed: several rows close the sheet and show the bulk-action bar; one opens it in the sheet.</summary>
    public void SetSelectedRows(IEnumerable<IssueRow> rows)
    {
        if (_replacingItems) return;
        SelectedRows = rows.Distinct().ToList();
        Filters.SelectedCount = SelectedRows.Count;
        _syncingSelection = true;
        try
        {
            if (SelectedRows.Count > 1) Selected = null;
            else if (SelectedRows.Count == 1) Selected = SelectedRows[0];
        }
        finally
        {
            _syncingSelection = false;
        }

        OnPropertyChanged(nameof(SelectedRows));
        OnPropertyChanged(nameof(CanMarkSiteTold));
        OnPropertyChanged(nameof(MarkSiteToldLabel));
        OnPropertyChanged(nameof(CanBulkChange));
    }

    /// <summary>Assign and Set Severity are offered on the bulk bar: open follow-ups are selected and the user may edit.</summary>
    public bool CanBulkChange => CanEdit && SelectedRows.Any(r => r.Issue.IsOpen);

    /// <summary>Clear on the bulk-action bar (and Esc): no row selected.</summary>
    private void ClearSelection()
    {
        SetSelectedRows(Array.Empty<IssueRow>());
        Selected = null;
        InboxSelected = null;
    }
}
