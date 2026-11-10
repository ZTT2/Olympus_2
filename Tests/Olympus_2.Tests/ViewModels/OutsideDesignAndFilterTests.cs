using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Outside designs (recorded, not calculated) and the Shielding page's "Shielded modalities" filter.</summary>
public class OutsideDesignAndFilterTests
{
    private static readonly Sites Site = new() { SiteID = 1, Name = "Prov Test" };
    private static readonly Units Unit = new() { id = 1, SiteID = 1, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio" };

    [Theory]
    [InlineData("1/16 in Pb", "Lead", 1.5875, 1.5875)]
    [InlineData("1.6 mm Pb", "Concrete", null, 1.6)]
    [InlineData("6 in", "Concrete", 152.4, null)]
    [InlineData("0.8 mm", "Lead", 0.8, 0.8)]
    public void Requirements_are_read_from_the_designers_text(string text, string material, double? required, double? lead)
    {
        var r = OutsideDesign.RequirementFrom(text, material);
        Assert.True(r.Ok, r.Problem);
        Assert.Equal(required, r.RequiredThickness is { } x ? Math.Round(x, 4) : null);
        Assert.Equal(lead, r.RequiredLeadEquivalent is { } y ? Math.Round(y, 4) : null);
        Assert.Contains("outside designer", r.Detail);
    }

    [Fact]
    public void Blank_and_unreadable_requirements()
    {
        var blank = OutsideDesign.RequirementFrom("  ", "Lead");
        Assert.True(blank.Ok);
        Assert.Null(blank.RequiredThickness);
        var bad = OutsideDesign.RequirementFrom("thick enough", "Lead");
        Assert.False(bad.Ok);
        Assert.Contains("not understood", bad.Problem);
    }

    [AvaloniaFact]
    public void An_outside_design_records_specified_and_required_shielding()
    {
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, Site, Unit, null, new DialogManager());
        Assert.Contains(ShieldingOptions.MethodOutside, vm.CalculationMethodOptions);
        vm.CalculationMethod = ShieldingOptions.MethodOutside;
        Assert.True(vm.IsOutsideMethod);
        Assert.False(vm.IsRadiographicMethod);
        Assert.Equal("SPECIFIED", vm.MethodColumnHeader);
        Assert.Equal("REQUIRED (DESIGNER)", vm.RequiredColumnHeader);

        vm.AddBarrierCommand.Execute(null);
        var row = vm.Barriers.Single();
        Assert.True(row.IsOutsideMethod);
        Assert.False(row.ShowCalculatedRequired);
        Assert.False(row.UsesUseFactor);
        Assert.False(row.HasCalculationProblem);          // nothing to calculate
        Assert.False(vm.HasCalculationStatus);

        row.Material = "Lead";
        row.SpecifiedThickness = "1/16 in Pb";
        row.RequiredByDesigner = "1.6 mm Pb";
        row.Thickness = "0.5 mm";
        Assert.Equal(1.6, row.ToModel().RequiredThickness!.Value, 9);
        Assert.Equal("1.1 mm Pb", row.AdditionalDisplay);    // a requirement given in lead is compared in lead

        row.RequiredByDesigner = "lots";
        Assert.True(row.HasCalculationProblem);
        Assert.True(vm.HasCalculationStatus);
    }

    [AvaloniaFact]
    public void An_outside_design_saves_and_reopens()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());
        vm.Name = "Architect's design";
        vm.CalculationMethod = ShieldingOptions.MethodOutside;
        vm.MethodInputs.OutsideDesigner = " J. Smith, DABR ";
        vm.MethodInputs.OutsideCompany = "Smith Physics";
        vm.MethodInputs.OutsideReportReference = "Report 24-117, 3 March 2026";
        vm.AddBarrierCommand.Execute(null);
        var row = vm.Barriers.Single();
        row.Name = "North";
        row.Material = "Lead";
        row.SpecifiedThickness = "1/16 in Pb";
        row.RequiredByDesigner = "1.2 mm Pb";
        try { vm.SaveCommand.Execute(null); } catch (Exception) { /* closing a dialog that was never shown */ }

        var saved = ShieldingManager.GetDesign(Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id)).DesignID)!;
        Assert.True(saved.IsOutside);
        Assert.Equal(("J. Smith, DABR", "Smith Physics", "Report 24-117, 3 March 2026"),
            (saved.OutsideDesigner, saved.OutsideCompany, saved.OutsideReportReference));
        var b = Assert.Single(saved.Barriers);
        Assert.Equal(("1/16 in Pb", "1.2 mm Pb"), (b.SpecifiedThickness, b.RequiredByDesigner));
        Assert.Equal(1.2, b.RequiredThickness!.Value, 9);

        var reopened = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Edit, site, unit, saved, new DialogManager());
        Assert.Equal("Smith Physics", reopened.MethodInputs.OutsideCompany);
        Assert.Equal("1.2 mm Pb", reopened.Barriers.Single().RequiredByDesigner);
        Assert.True(reopened.Barriers.Single().IsOutsideMethod);

        var report = ShieldingReportService.CalculateBarrier(saved, b, null);
        Assert.Equal(1.2, report.RequiredThickness!.Value, 9);
        var pdf = ShieldingReportService.GeneratePdf(new ShieldingReportData(site, unit, saved, null, null));
        Assert.True(pdf.Length > 5000);
    }

    [Theory]
    [InlineData(Modalities.XRayRoom, true)]
    [InlineData(Modalities.CT, true)]
    [InlineData(Modalities.NMGammaCamera, true)]
    [InlineData(Modalities.NMPET, true)]
    [InlineData(Modalities.MRI, false)]
    [InlineData(Modalities.Ultrasound, false)]
    public void Shielded_modalities(string modality, bool expected) =>
        Assert.Equal(expected, ShieldingOptions.IsShielded(modality));

    [AvaloniaFact]
    public void The_shielding_page_lists_gamma_cameras_and_pet_but_not_mri()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit("Imaging Center", "SN-X");
        foreach (var (modality, serial) in new[] { (Modalities.NMPET, "SN-PET"), (Modalities.NMGammaCamera, "SN-NM"), (Modalities.MRI, "SN-MR") })
            EquipmentManager.AddUnit(new Units { SiteID = site.SiteID, Modality = modality, Make = "GE", Model = "M", SerialNumber = serial, Room = "1" });

        var vm = new ShieldingViewModel();
        Assert.True(vm.ShieldedModalitiesOnly);
        GroupedRows.Select(vm.Source, vm.SiteGroups, _ => true);
        Assert.Equal(3, vm.SiteUnitCount);                 // x-ray, PET, gamma camera
        Assert.Equal(3, GroupedRows.Items(vm.UnitGroups).Count());
        vm.ShieldedModalitiesOnly = false;
        Assert.Equal(4, GroupedRows.Items(vm.UnitGroups).Count());
    }

    [AvaloniaFact]
    public void The_note_under_the_barrier_table_follows_the_method()
    {
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, Site, Unit, null, new DialogManager());
        Assert.Contains("NCRP 147 / Archer", vm.BarrierMethodNote);
        vm.CalculationMethod = ShieldingOptions.MethodCt;
        Assert.Contains("DLP method", vm.BarrierMethodNote);
        vm.CalculationMethod = ShieldingOptions.MethodNuclearMedicine;
        Assert.Contains("TG-108", vm.BarrierMethodNote);
        vm.CalculationMethod = ShieldingOptions.MethodOutside;
        Assert.Contains("doesn't calculate", vm.BarrierMethodNote);
    }

    [Fact]
    public void Rescaled_positions_are_rounded_to_a_tenth_of_a_millimetre()
    {
        var m = new FloorplanModel();
        m.Sources.Add(new FloorplanSource { X = -0.5, Y = 4.5 });
        m.Walls.Add(new FloorplanWall { X1 = 1, Y1 = 1, X2 = 3, Y2 = 1 });
        m.Rescale(0.6071);
        Assert.Equal(-0.3036, m.Sources[0].X);
        Assert.Equal(2.732, m.Sources[0].Y);
        Assert.Equal(1.8213, m.Walls[0].X2);
    }
}
