using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Lists;

namespace Olympus_2.ViewModels;

// Copy (Ctrl+C) and Print (Ctrl+P) of the follow-up list (QOL Q3, Q54): the CSV export's columns, the rows shown.
public partial class FollowUpsViewModel : IListSnapshotSource
{
    /// <summary>The filter bar's filters and the site box, which is not in it.</summary>
    private IReadOnlyList<string> FiltersInWords() => SelectedSite is { SiteId: not null } site ? [.. Filters.Describe(), $"Site: {site.Label}"] : Filters.Describe();

    /// <summary>The follow-ups shown, or the selected ones, with the filter bar's filters in words; null in the failure-count view.</summary>
    public ListSnapshot? SnapshotList(IReadOnlyList<object> selected)
    {
        if (IsFrequency) return null;
        var chosen = selected.OfType<IssueRow>().ToList();
        var (headers, rows) = ListTable(chosen.Count > 0 ? chosen : Items);
        var list = ListSnapshot.Of("Follow-ups", headers, rows);
        return new ListSnapshot(list.Title, list.Headers, list.Rows) { Filters = FiltersInWords(), NamesFilters = true, SortNote = Filters.Sort };
    }
}
