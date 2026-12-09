using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>The Phantoms tab's filter bar (SRD-03): search by name or kind, and the Built-in and Mine chips.</summary>
public sealed partial class PhantomsTabViewModel
{
    private List<PhantomRow> _all = [];

    /// <summary>The filter bar above the list.</summary>
    public FilterBarState Filters { get; } = new();

    /// <summary>Every phantom, whatever the filter (the tab's count).</summary>
    public int TotalCount => _all.Count;

    private void InitFilters()
    {
        SimulationListFilters.AddSourceChips(Filters);
        Filters.Changed += (_, _) =>
        {
            var keep = SelectedPhantom;
            ApplyFilter();
            SelectedPhantom = keep is not null && Phantoms.Contains(keep) ? keep : Phantoms.FirstOrDefault();
        };
    }

    internal static bool Keeps(PhantomRow row, FilterQuery query) =>
        query.Matches(row.Name, row.Kind, row.Source) && SimulationListFilters.KeepsSource(row.IsBuiltIn, query);

    private void ApplyFilter()
    {
        var query = Filters.Query;
        Phantoms.ReplaceAll(_all.Where(r => Keeps(r, query)).ToList());
        SimulationListFilters.ShowCounts(Filters, _all.Select(r => r.IsBuiltIn).ToList(), Phantoms.Count, "phantom");
    }
}
