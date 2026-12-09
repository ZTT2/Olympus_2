using System;
using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>The Simulated Units tab's filter bar (SRD-03): search by name or detail, the Built-in and Mine chips, and Modality.</summary>
public sealed partial class SimulatedUnitsTabViewModel
{
    public const string ModalityChip = "Modality";

    private List<SimulatedUnitRow> _all = [];

    /// <summary>The filter bar above the list.</summary>
    public FilterBarState Filters { get; } = new();

    /// <summary>Every simulated unit, whatever the filter (the tab's count).</summary>
    public int TotalCount => _all.Count;

    private void InitFilters()
    {
        SimulationListFilters.AddSourceChips(Filters);
        Filters.Changed += (_, _) =>
        {
            var keep = SelectedUnit;
            ApplyFilter();
            SelectedUnit = keep is not null && Units.Contains(keep) ? keep : Units.FirstOrDefault();
        };
    }

    internal static bool Keeps(SimulatedUnitRow row, FilterQuery query) =>
        query.Matches(row.Name, row.Detail, row.Source)
        && SimulationListFilters.KeepsSource(row.IsBuiltIn, query)
        && (query.ValueOf(ModalityChip) is not { } modality || row.Modality == modality);

    private void ApplyFilter()
    {
        // The Modality chip offers the modalities the units have (re-made when they change).
        var modalities = _all.Select(r => r.Modality).Distinct(StringComparer.Ordinal).Order(StringComparer.CurrentCulture).ToList();
        if (Filters.Chip(ModalityChip) is not { } chip || !chip.Options.SequenceEqual(modalities))
        {
            var value = Filters.ValueOf(ModalityChip);
            var added = Filters.AddChoice(ModalityChip, "Modality", modalities);
            if (value is not null) added.Choose(value);
        }
        var query = Filters.Query;
        Units.ReplaceAll(_all.Where(r => Keeps(r, query)).ToList());
        SimulationListFilters.ShowCounts(Filters, _all.Select(r => r.IsBuiltIn).ToList(), Units.Count, "simulated unit");
    }
}
