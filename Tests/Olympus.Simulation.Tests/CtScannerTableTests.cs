using Olympus.Simulation.Geometry.Scanner;
using Olympus.Simulation.Phantoms;

namespace Olympus.Simulation.Tests;

/// <summary>The CT table's positioning behaviour (D248): limits, lasers, Zero, Move to scan plane, auto-centre, readouts.</summary>
public class CtScannerTableTests
{
    private static readonly CtTableSpec Spec = CtTableSpec.Generic;
    private static readonly CtTablePatient Adult = new(CentreAboveTableMm: 115, ThicknessMm: 230, WeightKg: 78);

    private static CtTableState Raised(double height = 885) => CtTableState.Home(Spec) with { HeightMm = height };

    [Fact]
    public void Home_is_lowest_fully_out_with_no_zero()
    {
        CtTableState s = CtTableState.Home(Spec);
        Assert.Equal(Spec.MinHeightMm, s.HeightMm);
        Assert.Equal(Spec.HomeMm, s.HeadMm);
        Assert.Null(s.ZeroHeadMm);
        Assert.Null(CtTable.LandmarkToScanPlaneMm(Spec, s));
    }

    [Fact]
    public void A_low_table_stops_at_the_gantry_front()
    {
        CtTableMove m = CtTable.Move(Spec, Adult, CtTableState.Home(Spec), 0, 3000);
        Assert.Equal(CtTableStop.BelowEntryHeight, m.Stop);
        Assert.Equal(-Spec.GantryFrontMm, m.State.HeadMm);
    }

    [Fact]
    public void A_raised_table_goes_in()
    {
        CtTableMove m = CtTable.Move(Spec, Adult, Raised(), 0, 2000);
        Assert.Equal(CtTableStop.None, m.Stop);
        Assert.Equal(Spec.HomeMm + 2000, m.State.HeadMm);
    }

    [Fact]
    public void Inside_the_gantry_the_table_does_not_go_below_entry_height()
    {
        CtTableState inside = Raised(Spec.MinEntryHeightMm + 20) with { HeadMm = 0 };
        CtTableMove m = CtTable.Move(Spec, Adult, inside, -200, 0);
        Assert.Equal(CtTableStop.BelowEntryHeight, m.Stop);
        Assert.Equal(Spec.MinEntryHeightMm, m.State.HeightMm);
    }

    [Fact]
    public void Inside_the_gantry_the_patient_keeps_clear_of_the_bore()
    {
        CtTablePatient thick = Adult with { CentreAboveTableMm = 150, ThicknessMm = 300 };
        CtTableState inside = Raised(950) with { HeadMm = 0 };
        CtTableMove m = CtTable.Move(Spec, thick, inside, 100, 0);
        Assert.Equal(CtTableStop.BoreClearance, m.Stop);
        Assert.Equal(CtTable.MaxHeightInBore(Spec, thick), m.State.HeightMm, 6);
        Assert.Equal(Spec.IsocentreHeightMm + Spec.BoreRadiusMm - Spec.BoreClearanceMm, m.State.HeightMm + thick.ThicknessMm, 6);
    }

    [Fact]
    public void Height_and_travel_are_clamped_to_the_range()
    {
        CtTableMove up = CtTable.Move(Spec, Adult, CtTableState.Home(Spec), 5000, 0);
        Assert.Equal(CtTableStop.TravelLimit, up.Stop);
        Assert.Equal(Spec.MaxHeightMm, up.State.HeightMm);
        CtTableMove back = CtTable.Move(Spec, Adult, CtTableState.Home(Spec), 0, -100);
        Assert.Equal(CtTableStop.TravelLimit, back.Stop);
        Assert.Equal(Spec.HomeMm, back.State.HeadMm);
    }

    [Fact]
    public void An_overloaded_table_does_not_move()
    {
        CtTablePatient heavy = Adult with { WeightKg = Spec.MaxLoadKg + 1 };
        CtTableMove m = CtTable.Move(Spec, heavy, Raised(), 50, 50);
        Assert.Equal(CtTableStop.Overload, m.Stop);
        Assert.Equal(Raised(), m.State);
    }

    [Fact]
    public void Move_to_scan_plane_needs_zero()
    {
        CtTableMove m = CtTable.MoveToScanPlane(Spec, Adult, Raised());
        Assert.Equal(CtTableStop.NoZero, m.Stop);
    }

    [Fact]
    public void Zero_at_the_laser_then_move_puts_the_landmark_in_the_scan_plane()
    {
        CtTableState s = CtTable.Zero(Raised() with { HeadMm = -900 });
        Assert.Equal(-Spec.ExternalLaserOffsetMm, CtTable.LandmarkToScanPlaneMm(Spec, s));
        CtTableMove m = CtTable.MoveToScanPlane(Spec, Adult, s);
        Assert.Equal(CtTableStop.None, m.Stop);
        Assert.Equal(0, CtTable.LandmarkToScanPlaneMm(Spec, m.State)!.Value, 6);
        Assert.Equal(-900 + Spec.ExternalLaserOffsetMm, m.State.HeadMm, 6);
    }

    [Fact]
    public void A_laser_error_shifts_the_true_scan_plane()
    {
        CtTableSpec faulty = Spec with { ScanPlaneLaserErrorMm = 2.1 };
        CtTableState s = CtTable.MoveToScanPlane(faulty, Adult, CtTable.Zero(Raised() with { HeadMm = -900 })).State;
        Assert.Equal(0, CtTable.LandmarkToScanPlaneMm(faulty, s)!.Value, 6);
        Assert.Equal(-2.1, CtTable.LandmarkToTrueScanPlaneMm(faulty, s)!.Value, 6);
    }

    [Fact]
    public void Auto_centre_puts_the_body_centre_at_isocentre()
    {
        double h = CtTable.AutoCentreHeightMm(Spec, Adult);
        Assert.Equal(Spec.IsocentreHeightMm - Adult.CentreAboveTableMm, h, 6);
        Assert.Equal(0, CtTable.CentringErrorMm(Spec, Adult, Raised(h)), 6);
    }

    [Fact]
    public void Auto_centre_keeps_a_thick_patient_clear_of_the_bore()
    {
        CtTablePatient big = new(CentreAboveTableMm: 320, ThicknessMm: 640, WeightKg: 200);
        double h = CtTable.AutoCentreHeightMm(Spec, big);
        Assert.Equal(CtTable.MaxHeightInBore(Spec, big), h, 6);
        Assert.True(CtTable.CentringErrorMm(Spec, big, Raised(h)) < 0);
    }

    [Fact]
    public void A_patient_lying_too_high_is_shifted_anterior()
    {
        CtTableState high = Raised(Spec.IsocentreHeightMm - Adult.CentreAboveTableMm + 30);
        Assert.Equal(30, CtTable.CentringErrorMm(Spec, Adult, high), 6);
        Assert.Equal(-30, CtTable.PlacementOffsetYMm(Spec, Adult, high), 6);
    }

    [Fact]
    public void Lasers_toggle()
    {
        CtTableState s = CtTable.SetLasers(CtTableState.Home(Spec), true);
        Assert.True(s.LasersOn);
        Assert.False(CtTable.SetLasers(s, false).LasersOn);
    }

    [Theory]
    [InlineData(ScannerPatientPosition.Hfs, "HFS", true, PatientOrientation.HeadFirst)]
    [InlineData(ScannerPatientPosition.Ffs, "FFS", false, PatientOrientation.FeetFirst)]
    [InlineData(ScannerPatientPosition.Hfp, "HFP", true, null)]
    [InlineData(ScannerPatientPosition.Hfdl, "HFDL", true, null)]
    public void Patient_positions_map_to_codes_and_orientations(ScannerPatientPosition p, string code, bool headFirst, PatientOrientation? imaged)
    {
        Assert.Equal(code, ScannerPatientPositions.DicomCode(p));
        Assert.Equal(headFirst, ScannerPatientPositions.IsHeadFirst(p));
        Assert.Equal(imaged, ScannerPatientPositions.ImagingOrientation(p));
    }

    [Fact]
    public void A_console_and_gantry_mismatch_warns()
    {
        Assert.Null(ScannerPatientPositions.MismatchWarning(ScannerPatientPosition.Hfs, ScannerPatientPosition.Hfs));
        string? w = ScannerPatientPositions.MismatchWarning(ScannerPatientPosition.Ffs, ScannerPatientPosition.Hfs);
        Assert.NotNull(w);
        Assert.Contains("FFS", w);
        Assert.Contains("HFS", w);
    }
}
