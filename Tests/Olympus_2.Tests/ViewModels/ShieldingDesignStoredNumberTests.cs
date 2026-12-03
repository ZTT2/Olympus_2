using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// A17-07: the design editor shows numbers with three decimals but stores them as they are. Opening and saving an unchanged design
/// rewrites no number (bit for bit); a number the user types is stored as typed; a drawn wall's distance is the drawing's own.
/// </summary>
public class ShieldingDesignStoredNumberTests
{
    /// <summary>Outputs the editor works out again on every save (from the inputs, which the first round trip must keep).</summary>
    private static readonly string[] Outputs = [nameof(ShieldingBarrier.RequiredThickness), nameof(ShieldingBarrier.RequiredLeadEquivalent)];

    /// <summary>A Draft with one drawn wall (source 1.23456 m from it) and one hand-entered barrier, holding numbers three decimals can't show.</summary>
    private static int SeedDraft(Sites site, Units unit, out double drawnDistance)
    {
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());
        vm.Name = "Awkward numbers";
        vm.Workload.PatientsPerWeekText = "100";
        vm.Workload.WorkloadPerPatientText = "1";
        vm.Workload.BeamKvpChoice = ShieldingDesignEditorViewModel.KvpLabel(100);
        vm.Workload.TubeOutputText = "0.05";
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North", BarrierType = "Primary", Thickness = "1 mm" };
        vm.Floorplan.Walls.Add(wall);
        vm.Floorplan.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 4, Height = 3, Name = "Office", Occupancy = 0.0625 });
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 2, Y = 1.23456 });
        drawnDistance = vm.Floorplan.DistanceFor(wall)!.Value;
        try { vm.SaveCommand.Execute(null); } catch (Exception) { /* the close dialog is never shown */ }
        Assert.False(vm.HasValidationMessage, vm.ValidationMessage);

        var id = Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id)).DesignID!.Value;
        var design = ShieldingManager.GetDesign(id)!;
        design.PatientsPerWeek = 33.3333333;
        design.WorkloadPerPatient = 1.23456789;
        design.TubeOutput = 0.0512345678;
        design.HeadProceduresPerWeek = 12.3456789;   // the CT workload, kept whatever the method
        design.BodyProceduresPerWeek = 45.0000001;
        design.HeadDlp = 1234.56789;
        design.BodyDlp = 567.0004;
        design.CtContrastRepeatPercent = 33.33333;
        design.Barriers.Add(new ShieldingBarrier
        {
            Name = "East (by hand)", BarrierType = "Primary", Material = "Lead", Distance = 2.4384, OccupancyFactor = 0.0625, UseFactor = 1.0 / 3,
            DesignGoal = 0.0200004, Preshielding = ShieldingConstantsService.PreshieldCustom, PreshieldingCustom = 0.85432,
        });
        ShieldingManager.UpdateDesign(design);
        return id;
    }

    private static ShieldingDesignEditorViewModel Open(Sites site, Units unit, int id) =>
        new(ShieldingEditorMode.Edit, site, unit, ShieldingManager.GetDesign(id), new DialogManager());

    private static void Save(ShieldingDesignEditorViewModel editor)
    {
        try { editor.SaveCommand.Execute(null); } catch (Exception) { /* the close dialog is never shown */ }
        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
    }

    private static void OpenAndSave(Sites site, Units unit, int id) => Save(Open(site, unit, id));

    [AvaloniaTheory]
    [InlineData(null)]
    [InlineData("de-DE")]   // decimal comma: the shown text differs, the stored numbers must not
    public void Opening_and_saving_an_unchanged_design_keeps_every_stored_number_bit_identical(string? culture)
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        using var scope = culture is null ? null : TestCulture.Use(culture);
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        try
        {
            var id = SeedDraft(site, unit, out var drawn);
            var seeded = ShieldingManager.GetDesign(id)!;
            Assert.Equal(BitConverter.DoubleToInt64Bits(drawn),
                BitConverter.DoubleToInt64Bits(seeded.Barriers.Single(b => b.WallId is not null).Distance!.Value));   // not "1.535"

            OpenAndSave(site, unit, id);
            var once = ShieldingManager.GetDesign(id)!;
            Assert.Equal(StoredNumberSnapshot.Of(seeded, Outputs), StoredNumberSnapshot.Of(once, Outputs));

            OpenAndSave(site, unit, id);
            var twice = ShieldingManager.GetDesign(id)!;
            Assert.Equal(StoredNumberSnapshot.Of(once), StoredNumberSnapshot.Of(twice));   // the outputs too
            Assert.Equal(once.FloorplanData, twice.FloorplanData);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_number_the_user_types_is_stored_as_typed_and_the_untouched_ones_stay()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        try
        {
            var id = SeedDraft(site, unit, out _);
            var editor = Open(site, unit, id);
            var row = editor.Barriers.Single(b => b.Name == "East (by hand)");
            Assert.Equal("2.438", row.DistanceText);   // the display is unchanged
            Assert.Equal("33.333", editor.Workload.PatientsPerWeekText);
            row.DistanceText = "2.4385";
            row.DistanceText = "2.438";                // an edit undone: the box reads as shown again and keeps the stored number
            editor.Workload.WorkloadPerPatientText = "";
            editor.Workload.WorkloadPerPatientText = "1.235";
            row.OccupancyText = "0.25";
            row.DesignGoalText = "0.03";               // typed: stored as typed
            editor.Workload.PatientsPerWeekText = "40.125";
            Save(editor);

            var saved = ShieldingManager.GetDesign(id)!;
            var east = saved.Barriers.Single(b => b.Name == "East (by hand)");
            Assert.Equal(2.4384, east.Distance);
            Assert.Equal(1.23456789, saved.WorkloadPerPatient);
            Assert.Equal(0.25, east.OccupancyFactor);
            Assert.Equal(0.03, east.DesignGoal);
            Assert.Equal(40.125, saved.PatientsPerWeek);
            Assert.Equal(0.85432, east.PreshieldingCustom);   // untouched
            Assert.Equal(1234.56789, saved.HeadDlp);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_drawing_change_below_the_display_precision_reaches_the_stored_numbers()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        try
        {
            var id = SeedDraft(site, unit, out var drawn);
            var editor = Open(site, unit, id);
            var row = editor.Barriers.Single(b => b.IsLinked);
            var shown = row.DistanceText;
            editor.Floorplan.Sources[0].Y += 0.0004;             // the source dragged 0.4 mm
            editor.Floorplan.Zones[0].Occupancy = 0.063;         // 0.0625 and 0.063 both show as "0.063"
            Assert.Equal(shown, row.DistanceText);
            Save(editor);

            var linked = ShieldingManager.GetDesign(id)!.Barriers.Single(b => b.WallId is not null);
            Assert.Equal(editor.Floorplan.DistanceFor(editor.Floorplan.Walls[0]), linked.Distance);
            Assert.NotEqual(drawn, linked.Distance);
            Assert.Equal(0.063, linked.OccupancyFactor);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_stored_number_out_of_range_is_flagged_though_it_shows_in_range()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        try
        {
            var id = SeedDraft(site, unit, out _);
            var design = ShieldingManager.GetDesign(id)!;
            design.Barriers.Single(b => b.Name == "East (by hand)").OccupancyFactor = 1.0004;   // shows as "1"
            ShieldingManager.UpdateDesign(design);

            var editor = Open(site, unit, id);
            try { editor.SaveCommand.Execute(null); } catch (Exception) { /* the close dialog is never shown */ }
            Assert.Contains("occupancy factor '1.0004'", editor.ValidationMessage, StringComparison.Ordinal);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void An_approved_design_is_never_rewritten_by_open_and_save()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        try
        {
            var id = ShieldingManager.AddDesign(new ShieldingDesign
            {
                UnitID = unit.id, Name = "Approved room", Revision = 1, Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
                PatientsPerWeek = 33.3333333,
                Barriers = { new ShieldingBarrier { Name = "North", BarrierType = "Secondary", Material = "Lead", Distance = 2.4384, OccupancyFactor = 0.0625, DesignGoal = 0.0200004 } }
            });
            var before = ShieldingManager.GetDesign(id)!;
            var editor = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Edit, site, unit, ShieldingManager.GetDesign(id), new DialogManager());
            Assert.True(editor.IsReadOnly);   // locked by WP-03e
            editor.SaveCommand.Execute(null);

            var after = ShieldingManager.GetDesign(id)!;
            Assert.Equal(StoredNumberSnapshot.Of(before), StoredNumberSnapshot.Of(after));
            Assert.Equal(before.ModifiedDate, after.ModifiedDate);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
