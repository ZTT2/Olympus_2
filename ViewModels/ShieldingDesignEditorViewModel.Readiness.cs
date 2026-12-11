using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The approval readiness checklist (SHD.06) and the occupancy suggestion for a selected area (SHD.07). The checklist shows on the
/// Details tab while the status is In Review or Approved and lists the gaps; the status itself is never refused. The barrier rows'
/// stock lead sheets (SHD.08) can be hidden with <see cref="ShowStockSheets"/>.
/// </summary>
public partial class ShieldingDesignEditorViewModel
{
    /// <summary>The checklist lines (passed checks first, then the gaps).</summary>
    public BulkObservableCollection<ReadinessItem> ReadinessItems { get; } = new();

    /// <summary>The checklist shows while the status is In Review or Approved.</summary>
    public bool ShowReadiness => ShieldingApprovalReadiness.AppliesTo(Status);

    /// <summary>"Ready to approve" or "Ready to approve? 2 gaps".</summary>
    public string ReadinessTitle
    {
        get
        {
            var gaps = ShieldingApprovalReadiness.Gaps(ReadinessItems);
            return gaps == 0 ? "Ready to approve" : $"Ready to approve? {gaps.Plural("gap")}";
        }
    }

    /// <summary>The checklist pill's tone: Ok with no gaps, else Warn.</summary>
    public string ReadinessTone => ShieldingApprovalReadiness.Gaps(ReadinessItems) == 0 ? "Ok" : "Warn";

    partial void OnStatusChanged(string? value) => RefreshReadiness();

    /// <summary>Rebuilds the checklist from the form as it is now (rows, floorplan, imported drawing).</summary>
    internal void RefreshReadiness()
    {
        OnPropertyChanged(nameof(ShowReadiness));
        if (!ShowReadiness || Barriers is null || Floorplan is null)
        {
            if (ReadinessItems.Count > 0) ReadinessItems.ReplaceAll([]);
            return;
        }

        var design = new ShieldingDesign
        {
            CalculationMethod = CalculationMethod,
            Barriers = Barriers.Select(b => b.ToModel()).ToList()
        };
        var hasDrawing = UnderlayImage is not null || !string.IsNullOrWhiteSpace(Floorplan.UnderlayPath);
        ReadinessItems.ReplaceAll(ShieldingApprovalReadiness.Check(design, Floorplan, hasDrawing));
        OnPropertyChanged(nameof(ReadinessTitle));
        OnPropertyChanged(nameof(ReadinessTone));
    }

    // ---- SHD.07: the selected area's suggested occupancy factor

    /// <summary>The NCRP 147 Table 4.1 suggestion for the selected area's name, or null.</summary>
    public OccupancySuggestion? SelectedZoneOccupancySuggestion => SelectedZone is { } z ? OccupancySuggestions.For(z.Name) : null;

    /// <summary>The suggestion line shows while it differs from the area's T and the plan is editable.</summary>
    public bool ShowZoneOccupancySuggestion => !IsReadOnly && SelectedZone is { } z &&
                                               SelectedZoneOccupancySuggestion is { } s && !OccupancySuggestions.Agrees(s, z.Occupancy);

    /// <summary>Apply on the suggestion line: sets the area's T to the suggestion.</summary>
    [RelayCommand]
    private void ApplyZoneOccupancySuggestion()
    {
        if (IsReadOnly || SelectedZone is not { } zone || SelectedZoneOccupancySuggestion is not { } s) return;
        zone.Occupancy = s.Occupancy;
        NotifyZoneSuggestion();
    }

    private void NotifyZoneSuggestion()
    {
        OnPropertyChanged(nameof(SelectedZoneOccupancySuggestion));
        OnPropertyChanged(nameof(ShowZoneOccupancySuggestion));
    }

    // ---- SHD.08: stock lead sheets under the barrier rows (a view option, on by default)

    [ObservableProperty] private bool _showStockSheets = true;
}
