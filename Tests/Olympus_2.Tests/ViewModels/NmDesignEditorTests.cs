using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Nuclear medicine designs (TG-108 method) in the editor and the report.</summary>
public class NmDesignEditorTests
{
    private static readonly Sites Site = new() { SiteID = 1, Name = "Prov Test" };
    private static readonly Units Camera = new() { id = 3, SiteID = 1, Modality = Modalities.NMGammaCamera, Make = "Siemens", Model = "Symbia" };
    private static readonly Units Pet = new() { id = 4, SiteID = 1, Modality = Modalities.NMPET, Make = "GE", Model = "Discovery" };

    private static ShieldingDesignEditorViewModel NewEditor(Units unit)
    {
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        return new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, Site, unit, null, new DialogManager());
    }

    private static (FloorplanSource source, FloorplanWall wall, BarrierRowViewModel row) Room(ShieldingDesignEditorViewModel vm)
    {
        vm.Floorplan.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 6, Height = 3, Name = "Waiting", Occupancy = 1 });
        var source = new FloorplanSource
        {
            X = 3, Y = 1.7, Label = "Uptake 1", Kind = FloorplanSourceKinds.NmSourceLocation,
            ActivityMBq = 370, PatientsPerWeek = 30, HoursAtLocation = 1
        };
        vm.Floorplan.Sources.Add(source);
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" };
        vm.Floorplan.Walls.Add(wall);
        return (source, wall, vm.Barriers.Single());
    }

    [Theory]
    [InlineData(Modalities.NMGammaCamera)]
    [InlineData(Modalities.NMPET)]
    public void Nuclear_medicine_units_default_to_the_tg108_method(string modality)
    {
        Assert.Equal(ShieldingOptions.MethodNuclearMedicine, ShieldingOptions.DefaultCalculationMethodFor(modality));
        Assert.Contains(ShieldingOptions.MethodNuclearMedicine, ShieldingOptions.AvailableCalculationMethods);
    }

    [AvaloniaFact]
    public void A_gamma_camera_design_starts_with_nm_settings()
    {
        var vm = NewEditor(Camera);
        Assert.True(vm.IsNmMethod);
        Assert.False(vm.IsRadiographicMethod);
        Assert.False(vm.IsCtMethod);
        Assert.Equal("P (mSv/wk)", vm.DesignGoalHeader);
        Assert.Equal(FloorplanSourceKinds.NmSourceLocation, vm.NewSourceKind);
        Assert.True(vm.MethodInputs.NmHourlyCheck);
        Assert.Contains("Tc-99m", vm.NuclideOptions);

        var (source, _, row) = Room(vm);
        Assert.Equal("Tc-99m", source.Nuclide);            // filled in for a gamma camera
        Assert.True(row.IsNmMethod);
        Assert.True(row.HidesRadiographicInputs);
        Assert.Equal("TG-108 sources", row.MethodCellText);
        Assert.Equal("F-18", NewEditor(Pet).DefaultNuclide);
    }

    [AvaloniaFact]
    public void Nm_barriers_are_calculated_from_the_source_locations()
    {
        var vm = NewEditor(Pet);
        var (source, _, row) = Room(vm);
        Assert.Equal("F-18", source.Nuclide);
        Assert.Equal("2", row.DistanceText);

        var expected = NmShieldingCalculator.Calculate(new NmBarrierInputs(
            new[] { new NmSourceInput("Uptake 1", "F-18", 370, 30, 0, 1, false, null, false, 2) }, "Lead", 1, 0.02, true));
        Assert.True(expected.Ok, expected.Problem);
        Assert.Equal(expected.RequiredThickness!.Value, row.ToModel().RequiredThickness!.Value, 9);

        source.PatientsPerWeek = 60;                         // editing the source recalculates
        Assert.True(row.ToModel().RequiredThickness > expected.RequiredThickness);

        source.Nuclide = "Zz-1";                             // a nuclide with no data
        Assert.Null(row.ToModel().RequiredThickness);       // reported, not guessed
        Assert.True(vm.HasCalculationStatus);
    }

    [AvaloniaFact]
    public void The_hourly_check_can_be_switched_off()
    {
        var vm = NewEditor(Pet);
        var (source, _, row) = Room(vm);
        source.ActivityMBq = 3000;
        source.PatientsPerWeek = 1;
        row.OccupancyText = "0.2";
        var withHour = row.ToModel().RequiredThickness!.Value;
        vm.MethodInputs.NmHourlyCheck = false;
        Assert.True(row.ToModel().RequiredThickness < withHour);
    }

    [AvaloniaFact]
    public void Hand_entered_barriers_put_every_source_at_their_own_distance()
    {
        var vm = NewEditor(Pet);
        Room(vm);
        vm.AddBarrierCommand.Execute(null);
        var floor = vm.Barriers.Last();
        floor.Name = "Floor";
        floor.Material = "Concrete";
        floor.DistanceText = "4";
        floor.OccupancyText = "1";
        floor.DesignGoalText = "0.02";
        var expected = NmShieldingCalculator.Calculate(new NmBarrierInputs(
            new[] { new NmSourceInput("Uptake 1", "F-18", 370, 30, 0, 1, false, null, false, 4) }, "Concrete", 1, 0.02, true));
        Assert.Equal(expected.RequiredThickness!.Value, floor.ToModel().RequiredThickness!.Value, 9);
    }

    [AvaloniaFact]
    public void Source_panel_helpers_show_mci_and_the_body_transmission_default()
    {
        var vm = NewEditor(Pet);
        var (source, _, _) = Room(vm);
        vm.SelectedFloorplanItem = source;
        Assert.Equal("= 10 mCi", vm.SelectedSourceActivityMciDisplay);
        Assert.Equal("0.64 (F-18 default)", vm.SelectedSourceBodyTransmissionHint);
        Assert.Null(vm.SelectedSourceBodyTransmissionText);

        vm.SelectedSourceBodyTransmissionText = "0.5";
        Assert.Equal(0.5, source.BodyTransmission);
        vm.SelectedSourceBodyTransmissionText = "1.5";       // out of range: back to the default
        Assert.Null(source.BodyTransmission);
        vm.SelectedSourceBodyTransmissionText = "";
        Assert.Null(source.BodyTransmission);
    }

    [AvaloniaFact]
    public void A18_32_An_out_of_range_body_transmission_says_so_and_a_valid_one_clears_it()
    {
        var vm = NewEditor(Pet);
        var (source, _, _) = Room(vm);
        vm.SelectedFloorplanItem = source;

        vm.SelectedSourceBodyTransmissionText = "64";      // a percentage typed for 0.64

        Assert.Null(source.BodyTransmission);
        Assert.Equal(ShieldingDesignEditorViewModel.BodyTransmissionProblem, vm.ValidationMessage);

        vm.SelectedSourceBodyTransmissionText = "0.64";

        Assert.Equal(0.64, source.BodyTransmission);
        Assert.Null(vm.ValidationMessage);
    }

    [AvaloniaFact]
    public void A_nm_design_saves_and_reopens()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        unit.Modality = Modalities.NMPET;
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());
        vm.Name = "PET suite";
        var (source, _, _) = Room(vm);
        source.DelayHours = 0.25;
        source.VoidsBeforeArriving = true;
        vm.MethodInputs.NmHourlyCheck = false;
        try { vm.SaveCommand.Execute(null); } catch (Exception) { /* closing a dialog that was never shown */ }

        var saved = ShieldingManager.GetDesign(Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id)).DesignID)!;
        Assert.True(saved.IsNm);
        Assert.False(saved.NmHourlyCheck);
        var reopened = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Edit, site, unit, saved, new DialogManager());
        Assert.False(reopened.MethodInputs.NmHourlyCheck);
        var s = Assert.Single(reopened.Floorplan.Sources);
        Assert.Equal(("F-18", 370.0, 30.0, 0.25, 1.0, true), (s.Nuclide, s.ActivityMBq, s.PatientsPerWeek, s.DelayHours, s.HoursAtLocation, s.VoidsBeforeArriving));
        Assert.Null(new ShieldingDesign().NmHourlyCheck);    // older designs: checked by default
    }

    [Fact]
    public void The_report_calculates_nm_barriers_the_same_way()
    {
        var plan = new FloorplanModel();
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0 };
        plan.Walls.Add(wall);
        plan.Sources.Add(new FloorplanSource
        {
            X = 3, Y = 1.7, Label = "Uptake 1", Nuclide = "F-18", ActivityMBq = 370, PatientsPerWeek = 30, HoursAtLocation = 1
        });
        var design = new ShieldingDesign
        {
            Name = "PET", CalculationMethod = ShieldingOptions.MethodNuclearMedicine, Status = "Draft",
            CreatedDate = DateTime.UtcNow, ModifiedDate = DateTime.UtcNow, FloorplanData = plan.ToJson()
        };
        var barrier = new ShieldingBarrier
        {
            Name = "North", BarrierType = "Secondary", Material = "Lead", Distance = 2, OccupancyFactor = 1, DesignGoal = 0.02, WallId = wall.Id
        };
        design.Barriers.Add(barrier);

        var r = ShieldingReportService.CalculateBarrier(design, barrier, plan);
        var expected = NmShieldingCalculator.Calculate(new NmBarrierInputs(
            new[] { new NmSourceInput("Uptake 1", "F-18", 370, 30, 0, 1, false, null, false, 2) }, "Lead", 1, 0.02, true));
        Assert.Equal(expected.RequiredThickness!.Value, r.RequiredThickness!.Value, 9);

        var site = new Sites { Name = "Prov Test", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501" };
        var pdf = ShieldingReportService.GeneratePdf(new ShieldingReportData(site, Pet, design, plan, null));
        Assert.True(pdf.Length > 5000);
    }
}
