using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;

namespace Olympus_2.ViewModels;

// The site visit plan's test equipment warnings: the equipment kits for the visit's modalities, checked against the visit day.
public partial class SiteVisitViewModel
{
    /// <summary>
    /// "Kit 'CT kit': Piranha 657 calibration due 2026-12-20, before the visit", "… is booked by Ann Lee from … to …"
    /// (<see cref="InstrumentKits.VisitWarnings"/>).
    /// </summary>
    public BulkObservableCollection<string> EquipmentWarnings { get; } = new();

    public bool HasEquipmentWarnings => EquipmentWarnings.Count > 0;

    /// <summary>The warnings as one text, one per line, for a Banner (the survey's Choose units step); null when there are none.</summary>
    public string? EquipmentWarningText => HasEquipmentWarnings ? "Test equipment: " + string.Join("\n", EquipmentWarnings) : null;

    /// <summary>The warnings for the plan's units (none when nothing is due); read inside <see cref="Reload"/>'s attempt.</summary>
    private List<string> ReadEquipmentWarnings(IReadOnlyList<VisitItem> plan) =>
        plan.Count == 0
            ? new List<string>()
            : InstrumentKits.VisitWarnings(InstrumentKits.GetAll(), InstrumentManager.GetInstruments(includeRetired: true),
                InstrumentBookings.GetActive(Day), plan.Select(i => i.Unit.Modality), Day, GlobalConfig.currentUser?.UserId);
}
