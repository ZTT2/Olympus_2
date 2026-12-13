using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Services;

/// <summary>SHD.18: the dose behind a barrier's existing thickness as a share of its design goal.</summary>
public class ShieldingDoseHeatTests
{
    // A pure exponential barrier: K(0) = 100 × P, one tenth-value per ln(10) mm, so x(goal) = ln(100 P / goal).
    private static double? Required(double goal) => Math.Max(0, Math.Log(100 * 0.02 / goal));

    [Theory]
    [InlineData(4.60517, 1.0)]     // ln 100: exactly the required thickness
    [InlineData(3.91202, 2.0)]     // ln 50: half the attenuation needed, twice the dose
    [InlineData(0.0, 100.0)]       // nothing: the unshielded dose
    [InlineData(6.90776, 0.1)]     // ln 1000: ten times better than needed
    public void Ratio_finds_the_goal_multiplier_of_the_existing_thickness(double existing, double expected)
    {
        Assert.Equal(expected, ShieldingDoseHeat.Ratio(Required, 0.02, existing)!.Value, 2);
    }

    [Fact]
    public void Ratio_is_null_without_a_goal_or_calculation_and_labels_are_short()
    {
        Assert.Null(ShieldingDoseHeat.Ratio(Required, null, 1));
        Assert.Null(ShieldingDoseHeat.Ratio(_ => null, 0.02, 1));
        Assert.Equal("<.1", ShieldingDoseHeat.Label(0.05));
        Assert.Equal("1.8", ShieldingDoseHeat.Label(1.8));
        Assert.Equal("12", ShieldingDoseHeat.Label(12.3));
        Assert.Equal("99+", ShieldingDoseHeat.Label(250));
        Assert.Equal(HeatTone.Ok, ShieldingDoseHeat.Scale.ToneOf(1));
        Assert.Equal(HeatTone.Warn, ShieldingDoseHeat.Scale.ToneOf(1.5));
        Assert.Equal(HeatTone.Bad, ShieldingDoseHeat.Scale.ToneOf(2.5));
    }

    [AvaloniaFact]
    public void The_editor_works_out_a_barriers_share_and_the_toggle_reports_walls()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var vm = ShieldingEditorTestHelper.NewEditor(site, unit);
        vm.Workload.PatientsPerWeekText = "100";
        vm.Workload.WorkloadPerPatientText = "1";
        vm.Workload.BeamKvpChoice = ShieldingDesignEditorViewModel.KvpLabel(100);
        vm.Workload.TubeOutputText = "0.05";
        vm.AddBarrierCommand.Execute(null);
        var row = Assert.Single(vm.Barriers);
        row.BarrierType = "Primary";
        row.DistanceText = "2";
        row.OccupancyText = "1";
        row.UseFactorText = "1";
        Assert.Equal("0.74 mm", row.RequiredDisplay);

        Assert.True(vm.DoseRatio(row, null) > 2);                 // nothing existing: well above P
        row.Thickness = "1/16 in";
        Assert.True(vm.DoseRatio(row, null) < 1);                 // more than required
        Assert.Equal("0.74 mm", row.RequiredDisplay);              // the bisection left the real result alone

        Assert.Null(vm.DoseHeatMarkers);
        vm.ShowDoseHeat = true;
        Assert.Empty(vm.DoseHeatMarkers!);                         // the row is not drawn on the floor plan
        Assert.Equal("No linked barrier can be calculated yet.", vm.DoseHeatSummary);
        vm.ShowDoseHeat = false;
        Assert.Null(vm.DoseHeatSummary);
    }
}
