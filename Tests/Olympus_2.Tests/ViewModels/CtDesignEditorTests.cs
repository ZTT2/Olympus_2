using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>CT designs in the editor and the report (NCRP 147 DLP method).</summary>
public class CtDesignEditorTests
{
    private static readonly Sites Site = new() { SiteID = 1, Name = "Prov Test" };
    private static readonly Units CtUnit = new() { id = 2, SiteID = 1, Modality = Modalities.CT, Make = "GE", Model = "Revolution", Room = "CT 1" };
    private static readonly Units XrayUnit = new() { id = 1, SiteID = 1, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio" };

    private static ShieldingDesignEditorViewModel NewEditor(Units unit)
    {
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        return new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, Site, unit, null, new DialogManager());
    }

    private static (FloorplanWall wall, BarrierRowViewModel row) DrawRoom(ShieldingDesignEditorViewModel vm)
    {
        vm.Floorplan.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 6, Height = 3, Name = "Corridor", Occupancy = 0.2 });
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 3, Y = 2.7, Label = "Isocentre", Kind = FloorplanSourceKinds.CtIsocentre });
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North" };
        vm.Floorplan.Walls.Add(wall);
        return (wall, vm.Barriers.Single());
    }

    [AvaloniaFact]
    public void A_ct_unit_starts_a_ct_design_with_table_5_2_values()
    {
        var vm = NewEditor(CtUnit);
        Assert.Equal(ShieldingOptions.MethodCt, vm.CalculationMethod);
        Assert.True(vm.IsCtMethod);
        Assert.False(vm.IsRadiographicMethod);
        Assert.True(vm.ShowCalculationMethod);
        Assert.Equal("1200", vm.MethodInputs.HeadDlpText);
        Assert.Equal("550", vm.MethodInputs.BodyDlpText);
        Assert.Equal("40", vm.MethodInputs.CtContrastPercentText);
        Assert.Equal(120, vm.MethodInputs.CtKvp);
        Assert.Equal(FloorplanSourceKinds.CtIsocentre, vm.NewSourceKind);
        Assert.Equal("—", vm.MethodInputs.CtWeeklyKermaDisplay);           // no procedures yet

        vm.MethodInputs.HeadProceduresText = "50";
        vm.MethodInputs.BodyProceduresText = "150";
        var k1 = CtShieldingCalculator.WeeklyKermaAt1m(50, 150, 1200, 550, 40)!.Value;
        Assert.Equal($"{k1:0.###} mGy/wk at 1 m", vm.MethodInputs.CtWeeklyKermaDisplay);
    }

    [AvaloniaFact]
    public void Ct_barriers_are_calculated_from_the_isocentre()
    {
        var vm = NewEditor(CtUnit);
        vm.MethodInputs.HeadProceduresText = "50";
        vm.MethodInputs.BodyProceduresText = "150";
        var (_, row) = DrawRoom(vm);

        Assert.True(row.IsCtMethod);
        Assert.False(row.ShowPreshielding);
        Assert.False(row.ShowSecondaryKerma);
        Assert.Equal("3", row.DistanceText);                   // 2.7 + 0.3 m
        var expected = CtShieldingCalculator.Calculate(new CtBarrierInputs(50, 150, 1200, 550, 40, 120, "Lead", 3, 0.2, 0.02));
        Assert.Equal(expected.RequiredThickness!.Value, row.ToModel().RequiredThickness!.Value, 9);

        vm.MethodInputs.CtKvpChoice = "140 kVp";
        var at140 = CtShieldingCalculator.Calculate(new CtBarrierInputs(50, 150, 1200, 550, 40, 140, "Lead", 3, 0.2, 0.02));
        Assert.Equal(at140.RequiredThickness!.Value, row.ToModel().RequiredThickness!.Value, 9);

        vm.MethodInputs.BodyProceduresText = "300";                          // more work, more lead
        Assert.True(row.ToModel().RequiredThickness > at140.RequiredThickness);

        row.BarrierType = "Primary";                             // still calculated as secondary
        Assert.False(row.UsesUseFactor);
        Assert.False(row.ShowPreshielding);
    }

    [AvaloniaFact]
    public void Switching_a_design_to_ct_fills_defaults_and_back_restores_the_radiographic_inputs()
    {
        var vm = NewEditor(XrayUnit);
        Assert.False(vm.IsCtMethod);
        Assert.Null(vm.MethodInputs.HeadDlpText);
        var (_, row) = DrawRoom(vm);
        Assert.False(row.IsCtMethod);

        vm.CalculationMethod = ShieldingOptions.MethodCt;
        Assert.True(row.IsCtMethod);
        Assert.Equal("1200", vm.MethodInputs.HeadDlpText);
        Assert.False(row.ToModel().RequiredThickness.HasValue);  // no CT procedures yet
        vm.MethodInputs.BodyProceduresText = "100";
        Assert.True(row.ToModel().RequiredThickness > 0);

        vm.MethodInputs.BodyDlpText = "700";                                   // entered values survive a round trip of the method
        vm.CalculationMethod = ShieldingOptions.MethodRadiographic;
        vm.CalculationMethod = ShieldingOptions.MethodCt;
        Assert.Equal("700", vm.MethodInputs.BodyDlpText);
    }

    [AvaloniaFact]
    public void Bad_ct_numbers_are_refused_on_save()
    {
        var vm = NewEditor(CtUnit);
        vm.Name = "CT room";
        vm.MethodInputs.CtContrastPercentText = "150";
        vm.SaveCommand.Execute(null);
        Assert.Contains("Contrast", vm.ValidationMessage);
        vm.MethodInputs.CtContrastPercentText = "40";
        vm.MethodInputs.HeadDlpText = "lots";
        vm.SaveCommand.Execute(null);
        Assert.Contains("Head DLP", vm.ValidationMessage);
    }

    [AvaloniaFact]
    public void A_ct_design_saves_and_reopens()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        unit.Modality = Modalities.CT;
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());
        vm.Name = "CT room";
        vm.MethodInputs.HeadProceduresText = "30";
        vm.MethodInputs.BodyProceduresText = "120";
        vm.MethodInputs.BodyDlpText = "600";
        vm.MethodInputs.CtKvpChoice = "140 kVp";
        vm.MethodInputs.CtContrastPercentText = "25";
        try { vm.SaveCommand.Execute(null); } catch (Exception) { /* closing a dialog that was never shown */ }

        var saved = ShieldingManager.GetDesign(Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id)).DesignID)!;
        Assert.True(saved.IsCt);
        Assert.Equal((30.0, 120.0, 1200.0, 600.0, 140, 25.0),
            (saved.HeadProceduresPerWeek!.Value, saved.BodyProceduresPerWeek!.Value, saved.HeadDlp!.Value, saved.BodyDlp!.Value,
                saved.CtKvp!.Value, saved.CtContrastRepeatPercent!.Value));

        var reopened = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Edit, site, unit, saved, new DialogManager());
        Assert.Equal("600", reopened.MethodInputs.BodyDlpText);
        Assert.Equal("140 kVp", reopened.MethodInputs.CtKvpChoice);
        Assert.Equal("25", reopened.MethodInputs.CtContrastPercentText);
    }

    [Fact]
    public void The_report_calculates_ct_barriers_with_the_ct_method()
    {
        var design = new ShieldingDesign
        {
            Name = "CT 1", CalculationMethod = ShieldingOptions.MethodCt, HeadProceduresPerWeek = 50, BodyProceduresPerWeek = 150,
            HeadDlp = 1200, BodyDlp = 550, CtKvp = 120, CtContrastRepeatPercent = 40, Status = "Draft",
            CreatedDate = DateTime.UtcNow, ModifiedDate = DateTime.UtcNow
        };
        var barrier = new ShieldingBarrier { Name = "North", BarrierType = "Secondary", Material = "Lead", Distance = 3, OccupancyFactor = 0.2, DesignGoal = 0.02 };
        design.Barriers.Add(barrier);

        var r = ShieldingReportService.CalculateBarrier(design, barrier, null);
        var expected = CtShieldingCalculator.Calculate(new CtBarrierInputs(50, 150, 1200, 550, 40, 120, "Lead", 3, 0.2, 0.02));
        Assert.Equal(expected.RequiredThickness, r.RequiredThickness);

        // With a floorplan, the isocentre distance is used.
        var plan = new FloorplanModel();
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0 };
        plan.Walls.Add(wall);
        plan.Sources.Add(new FloorplanSource { X = 3, Y = 4.7 });
        barrier.WallId = wall.Id;
        var far = ShieldingReportService.CalculateBarrier(design, barrier, plan);
        Assert.True(far.RequiredThickness < r.RequiredThickness);

        var site = new Sites { Name = "Prov Test", AddressLine1 = "1 Main St", City = "Anchorage", State = "Alaska", ZIP = "99501" };
        var pdf = ShieldingReportService.GeneratePdf(new ShieldingReportData(site, CtUnit, design, plan, null));
        Assert.True(pdf.Length > 5000);
    }
}
