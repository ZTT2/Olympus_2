using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.ViewModels;

// Column filters (QOL Q53): the lists on a page filter from their column headers (Controls/ListTools); this bar's Clear all
// also clears them, and shows while one is on.
public sealed partial class FilterBarState
{
    private readonly Dictionary<object, int> _columnFilters = new();

    /// <summary>How many column filters are on in the page's lists.</summary>
    public int ColumnFilterCount => _columnFilters.Values.Sum();

    /// <summary>Clear all was pressed: the page's lists clear their column filters.</summary>
    public event EventHandler? ColumnFiltersClearRequested;

    /// <summary>A list (<paramref name="owner"/>) tells how many column filters it has on now.</summary>
    public void SetColumnFilters(object owner, int count)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (count > 0) _columnFilters[owner] = count;
        else _columnFilters.Remove(owner);
        OnPropertyChanged(nameof(ColumnFilterCount));
        OnPropertyChanged(nameof(HasActiveFilters));
        ClearAllCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The filters in words for a printed list's heading: the applied search, then each chip that is on.</summary>
    public IReadOnlyList<string> Describe()
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(Search)) parts.Add($"Search: {Search}");
        parts.AddRange(Chips.Where(c => c.IsActive).Select(c => c.Text));
        return parts;
    }
}
