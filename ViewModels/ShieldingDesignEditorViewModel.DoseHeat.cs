using System.Collections.Generic;
using System.Linq;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Dose heat map on the Floorplan tab (SHD.18): with the Dose heat map toggle on, each linked wall gets a marker at its middle
/// coloured by the estimated dose behind its existing thickness as a share of its design goal P (green at or below P, amber up
/// to 2 × P, red above). Off by default; nothing is stored.
/// </summary>
public partial class ShieldingDesignEditorViewModel
{
    /// <summary>While set, the barrier calculations use this design goal instead of the row's (the heat map's bisection).</summary>
    private double? _goalOverride;

    private double? GoalFor(BarrierRowViewModel row) => _goalOverride ?? row.DesignGoal;

    /// <summary>Shows the dose heat map markers on the floor plan.</summary>
    [ObservableProperty] private bool _showDoseHeat;

    /// <summary>The heat map markers (null when the toggle is off).</summary>
    [ObservableProperty] private IReadOnlyList<FloorplanMarker>? _doseHeatMarkers;

    /// <summary>One line under the toggle: how many walls are above their goal, or why there is nothing to show.</summary>
    [ObservableProperty] private string? _doseHeatSummary;

    public HeatMapScale DoseHeatScale => ShieldingDoseHeat.Scale;

    partial void OnShowDoseHeatChanged(bool value) => RefreshDoseHeat();

    /// <summary>Works the markers out again (after a recalculation or a thickness change).</summary>
    internal void RefreshDoseHeat()
    {
        if (!ShowDoseHeat)
        {
            DoseHeatMarkers = null;
            DoseHeatSummary = null;
            return;
        }

        var markers = new List<FloorplanMarker>();
        var above = 0;
        if (!IsOutsideMethod)
        {
            foreach (var row in Barriers)
            {
                if (row.WallId is null || Floorplan.Walls.FirstOrDefault(w => w.Id == row.WallId) is not { } wall) continue;
                if (DoseRatio(row, wall) is not { } ratio) continue;
                var state = ShieldingDoseHeat.Scale.ToneOf(ratio) switch
                {
                    HeatTone.Ok => FloorplanMarkerState.Pass,
                    HeatTone.Warn => FloorplanMarkerState.Warning,
                    _ => FloorplanMarkerState.Fail
                };
                if (ratio > 1) above++;
                var mid = new Point((wall.X1 + wall.X2) / 2, (wall.Y1 + wall.Y2) / 2);
                markers.Add(new FloorplanMarker(mid.X, mid.Y, ShieldingDoseHeat.Label(ratio), state));
            }
        }

        DoseHeatMarkers = markers;
        DoseHeatSummary = IsOutsideMethod ? "No dose heat map for an outside design (no calculation)."
            : markers.Count == 0 ? "No linked barrier can be calculated yet."
            : above == 0 ? $"All {markers.Count} walls at or below their design goal (× P shown on each wall)."
            : $"{above} of {markers.Count} walls above their design goal (× P shown on each wall).";
    }

    /// <summary>The share of P behind the row's existing thickness, or null when it can't be worked out.</summary>
    internal double? DoseRatio(BarrierRowViewModel row, FloorplanWall? wall)
    {
        double existing = 0;
        var isLead = ShieldingMaterials.IsLead(row.Material);
        if (!string.IsNullOrWhiteSpace(row.Thickness) && !ThicknessParser.TryParse(row.Thickness, out existing, out isLead)) return null;
        var compareLead = isLead && !ShieldingMaterials.IsLead(row.Material);
        var n = Workload.PatientsPerWeek;
        var w = Workload.WorkloadPerPatient;

        double? RequiredAt(double goal)
        {
            _goalOverride = goal;
            try
            {
                var result = IsNmMethod ? CalculateNm(row, wall) : IsCtMethod ? CalculateCt(row, wall) : CalculateArcher(row, wall, n, w);
                return !result.Ok ? null : compareLead ? result.RequiredLeadEquivalent : result.RequiredThickness;
            }
            finally
            {
                _goalOverride = null;
            }
        }

        return ShieldingDoseHeat.Ratio(RequiredAt, row.DesignGoal, existing);
    }
}
