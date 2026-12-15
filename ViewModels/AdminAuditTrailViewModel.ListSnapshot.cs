using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Lists;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

// Copy (Ctrl+C) and Print (Ctrl+P) of the audit trail (QOL Q3, Q54): the CSV's columns, the entries read so far, newest first.
public sealed partial class AdminAuditTrailViewModel : IListSnapshotSource
{
    public ListSnapshot? SnapshotList(IReadOnlyList<object> selected)
    {
        var chosen = selected.OfType<AuditEntry>().ToList();
        var list = ListSnapshot.Of("Audit trail", CsvWriter.AuditTrailHeaders, CsvWriter.AuditTrailRows(chosen.Count > 0 ? chosen : Entries));
        return new ListSnapshot(list.Title, list.Headers, list.Rows) { Filters = Filters.Describe(), SortNote = "newest first" };
    }
}
