using Avalonia.Headless.XUnit;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The design editor's behaviour, driven the way the UI drives it (properties and commands).</summary>
public class ShieldingDesignEditorViewModelTests
{
    private static readonly Sites Site = new() { SiteID = 1, Name = "Prov Test" };
    private static readonly Units Unit = new() { id = 1, SiteID = 1, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", Room = "3" };

    private static ShieldingDesignEditorViewModel NewEditor(ShieldingDesign? design = null,
        ShieldingEditorMode mode = ShieldingEditorMode.Create)
    {
        return ShieldingEditorTestHelper.NewEditor(Site, Unit, mode, design);
    }

    /// <summary>Workload for the hand-checked 100 kVp example (tube output 0.05 mGy/mA·min, 100 patients × 1 mA·min).</summary>
    private static void SetWorkload(ShieldingDesignEditorViewModel vm)
    {
        vm.Workload.PatientsPerWeekText = "100";
        vm.Workload.WorkloadPerPatientText = "1";
        vm.Workload.BeamKvpChoice = ShieldingDesignEditorViewModel.KvpLabel(100);
        vm.Workload.TubeOutputText = "0.05";
    }

    [AvaloniaFact]
    public void New_designs_start_with_sensible_defaults()
    {
        var vm = NewEditor();
        Assert.Equal("1", vm.RevisionText);
        Assert.Equal("Draft", vm.Status);
        Assert.Equal("Test Physicist", vm.Designer);
        Assert.False(string.IsNullOrEmpty(vm.Workload.WorkloadDistribution));
        Assert.Equal(RadiographicWorkloadViewModel.UseDistributionFits, vm.Workload.BeamKvpChoice);
        Assert.Null(vm.Workload.BeamKvp);
        Assert.False(vm.IsReadOnly);
        Assert.Empty(vm.Barriers);
        Assert.Contains("Prov Test", vm.UnitDisplay);
    }

    [AvaloniaFact]
    public void Kvp_choice_lists_every_table_a1_kvp()
    {
        var vm = NewEditor();
        Assert.Equal(NcrpTableA1.KvpValues.Length + 1, vm.Workload.BeamKvpOptions.Length);
        vm.Workload.BeamKvpChoice = "80 kVp";
        Assert.Equal(80, vm.Workload.BeamKvp);
        Assert.Contains("80 kVp", vm.Workload.TransmissionSourceHint);
    }

    [AvaloniaFact]
    public void Barrier_rows_calculate_required_and_additional_shielding()
    {
        var vm = NewEditor();
        SetWorkload(vm);
        vm.AddBarrierCommand.Execute(null);
        var row = Assert.Single(vm.Barriers);

        row.BarrierType = "Primary";
        row.DistanceText = "2";
        row.OccupancyText = "1";
        row.UseFactorText = "1";
        Assert.Equal("0.02", row.DesignGoalText);
        Assert.Equal("0.74 mm", row.RequiredDisplay);
        Assert.False(row.HasCalculationProblem);
        Assert.Equal("0.74 mm Pb", row.AdditionalDisplay); // nothing existing yet

        row.Thickness = "0.5 mm";
        Assert.Equal("0.24 mm Pb", row.AdditionalDisplay);
        Assert.True(row.NeedsAdditional);

        row.Thickness = "1/16 in";
        Assert.Equal("0 mm", row.AdditionalDisplay);
        Assert.False(row.NeedsAdditional);

        row.Material = "Concrete";
        Assert.Equal("55.22 mm (0.74 Pb)", row.RequiredDisplay);
        Assert.Null(vm.CalculationStatus);
    }

    [AvaloniaFact]
    public void Secondary_rows_use_the_selected_table_4_7_component()
    {
        var vm = NewEditor();
        SetWorkload(vm);
        vm.Workload.WorkloadPerPatientText = "2.5";
        vm.Workload.TubeOutputText = null;
        vm.Workload.WorkloadDistribution = "Rad Room (all barriers)";
        vm.AddBarrierCommand.Execute(null);
        var row = vm.Barriers[0];
        row.DistanceText = "2";
        row.OccupancyText = "1";

        Assert.True(row.IsSecondary);
        Assert.True(row.SecondaryKermaEditable);
        Assert.False(row.PreshieldingEditable);
        Assert.Equal("0.74 mm", row.RequiredDisplay);

        row.SecondaryKerma = NcrpTable47.SideScatter;
        Assert.Equal("0.62 mm", row.RequiredDisplay);

        row.SecondaryKerma = NcrpTable47.Leakage;
        Assert.Equal("None", row.RequiredDisplay);
    }

    [AvaloniaFact]
    public void Problems_are_summarised_under_the_table()
    {
        var vm = NewEditor();
        SetWorkload(vm);
        vm.AddBarrierCommand.Execute(null);
        var row = vm.Barriers[0];
        Assert.True(row.HasCalculationProblem);
        Assert.Equal("—", row.RequiredDisplay);
        Assert.Contains("distance", vm.CalculationStatus, StringComparison.OrdinalIgnoreCase);
    }

    [AvaloniaFact]
    public void Drawn_walls_become_barrier_rows_with_calculated_geometry()
    {
        var vm = NewEditor();
        SetWorkload(vm);
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North", BarrierType = "Primary" };
        vm.Floorplan.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 4, Height = 3, Name = "Office", Occupancy = 1, Controlled = true });
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 2, Y = 1.7 });
        vm.Floorplan.Walls.Add(wall);

        var row = Assert.Single(vm.Barriers);
        Assert.True(row.IsLinked);
        Assert.Equal("North", row.Name);
        Assert.Equal("2", row.DistanceText);    // 1.7 m + 0.3 m
        Assert.Equal("Office", row.AdjacentArea);
        Assert.Equal("0.1", row.DesignGoalText); // controlled area
        Assert.True(row.IsReadOnly);             // geometry comes from the drawing…
        Assert.False(row.IsSpecReadOnly);        // …but the shielding spec can still be edited
        Assert.False(row.CanRemove);

        vm.Floorplan.Sources[0].Y = 2.7;
        Assert.Equal("3", row.DistanceText);

        vm.Floorplan.Walls.Remove(wall);
        Assert.Empty(vm.Barriers);
    }

    [AvaloniaFact]
    public void Shielding_spec_edited_in_the_table_is_written_back_to_the_wall()
    {
        var vm = NewEditor();
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, BarrierType = "Primary" };
        vm.Floorplan.Walls.Add(wall);
        var row = vm.Barriers.Single();

        row.Thickness = "1/16 in";
        row.Material = "Concrete";
        row.Preshielding = ShieldingConstantsService.PreshieldCustom;
        row.PreshieldingCustomText = "12";
        Assert.Equal("1/16 in", wall.Thickness);
        Assert.Equal("Concrete", wall.Material);
        Assert.Equal(ShieldingConstantsService.PreshieldCustom, wall.Preshielding);
        Assert.Equal(12, wall.PreshieldingCustom);

        wall.BarrierType = "Secondary";
        row.SecondaryKerma = NcrpTable47.SideScatter;
        Assert.Equal(NcrpTable47.SideScatter, wall.SecondaryKerma);

        // …and edits on the floorplan side flow into the table.
        wall.Thickness = "2 mm Pb";
        Assert.Equal("2 mm Pb", row.Thickness);
    }

    [AvaloniaFact]
    public void Hand_entered_rows_can_be_removed_but_drawn_ones_cannot()
    {
        var vm = NewEditor();
        vm.AddBarrierCommand.Execute(null);
        vm.Floorplan.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 1, Y2 = 0 });
        Assert.Equal(2, vm.Barriers.Count);

        var drawn = vm.Barriers.Single(r => r.IsLinked);
        vm.RemoveBarrierCommand.Execute(drawn);
        Assert.Equal(2, vm.Barriers.Count);

        vm.RemoveBarrierCommand.Execute(vm.Barriers.Single(r => !r.IsLinked));
        Assert.Single(vm.Barriers);
    }

    [AvaloniaFact]
    public void Wall_label_commands_align_level_and_reset()
    {
        var vm = NewEditor();
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 0, Y2 = 4, LabelOffsetX = 1, LabelOffsetY = 1 };
        vm.Floorplan.Walls.Add(wall);
        vm.SelectedFloorplanItem = wall;

        vm.AlignWallLabelCommand.Execute(null);
        Assert.Equal(90, wall.LabelRotation);
        vm.LevelWallLabelCommand.Execute(null);
        Assert.Equal(0, wall.LabelRotation);

        wall.LabelRotation = 30;
        vm.ResetWallLabelCommand.Execute(null);
        Assert.False(wall.HasCustomLabelPosition);
        Assert.Equal(0, wall.LabelRotation);
    }

    [AvaloniaFact]
    public void Cancel_tool_returns_temporary_tools_to_select()
    {
        var vm = NewEditor();
        Assert.False(vm.CancelTool());                                     // already Select: Escape does its usual job

        vm.InsertSymbolCommand.Execute(FloorplanSymbols.Door);
        Assert.True(vm.CancelTool());
        Assert.Equal(FloorplanTool.Select, vm.Tool);

        foreach (var tool in new[] { "Wall", "Door", "Window", "Zone", "Source", "Pan" })
        {
            vm.SetToolCommand.Execute(tool);
            Assert.True(vm.CancelTool(), tool);
            Assert.Equal(FloorplanTool.Select, vm.Tool);
        }
    }

    [Theory]
    [InlineData(null, "DESIGN GOALS (NCRP 147)", "P = 0.1 mGy/wk")]
    [InlineData(ShieldingOptions.MethodRadiographic, "DESIGN GOALS (NCRP 147)", "P = 0.1 mGy/wk")]
    [InlineData(ShieldingOptions.MethodCt, "DESIGN GOALS (NCRP 147)", "P = 0.1 mGy/wk")]
    [InlineData(ShieldingOptions.MethodNuclearMedicine, "DESIGN GOALS (AAPM TG-108)", "P = 0.1 mSv/wk")]
    [InlineData(ShieldingOptions.MethodOutside, "DESIGN GOALS", null)]
    public void Design_goals_panel_follows_the_calculation_method(string? method, string title, string? controlled)
    {
        var goals = DesignGoalSummary.For(method);
        Assert.Equal(title, goals.Title);
        Assert.Equal(controlled, goals.Controlled);
        Assert.Equal(controlled is not null, goals.ShowValues);
        if (method == ShieldingOptions.MethodNuclearMedicine)
        {
            Assert.Equal("P = 0.02 mSv/wk", goals.Uncontrolled);
            Assert.DoesNotContain("mGy", goals.Hint);
        }

        if (method == ShieldingOptions.MethodOutside)
        {
            Assert.DoesNotContain("NCRP", goals.Title + goals.Hint);
            Assert.Null(goals.Uncontrolled);
        }
    }

    [AvaloniaFact]
    public void Symbols_can_be_armed_rotated_mirrored_duplicated_arranged_and_deleted()
    {
        var vm = NewEditor();
        vm.InsertSymbolCommand.Execute(FloorplanSymbols.Door);
        Assert.Equal(FloorplanTool.Insert, vm.Tool);
        Assert.Equal(FloorplanSymbols.Door, vm.InsertKind);
        Assert.True(vm.IsInsertTool);
        Assert.Contains("door", vm.ToolHint);

        vm.InsertSymbolCommand.Execute("NotASymbol");
        Assert.Equal(FloorplanSymbols.Door, vm.InsertKind);

        var a = new FloorplanItem { Kind = FloorplanSymbols.Desk };
        var b = new FloorplanItem { Kind = FloorplanSymbols.Chair };
        vm.Floorplan.Items.Add(a);
        vm.Floorplan.Items.Add(b);
        vm.SelectedFloorplanItem = b;
        Assert.True(vm.IsSymbolSelected);
        Assert.Equal("Chair", vm.SelectedElementTitle);

        vm.RotateSelectedCommand.Execute("90");
        vm.RotateSelectedCommand.Execute("-180");
        Assert.Equal(270, b.Rotation);
        vm.MirrorSelectedCommand.Execute(null);
        Assert.True(b.Mirrored);

        vm.ArrangeSelectedCommand.Execute("Back");
        Assert.Same(b, vm.Floorplan.Items[0]);
        vm.ArrangeSelectedCommand.Execute("Front");
        Assert.Same(b, vm.Floorplan.Items[^1]);

        vm.DuplicateSelectedCommand.Execute(null);
        Assert.Equal(3, vm.Floorplan.Items.Count);
        var copy = Assert.IsType<FloorplanItem>(vm.SelectedFloorplanItem);
        Assert.NotSame(b, copy);
        Assert.Equal(b.X + 0.5, copy.X, 9);

        vm.DeleteSelectedItemCommand.Execute(null);
        Assert.Equal(2, vm.Floorplan.Items.Count);
        Assert.True(vm.IsNothingSelected);
    }

    [AvaloniaFact]
    public void Selecting_a_text_box_lets_its_height_follow_the_text()
    {
        var vm = NewEditor();
        var box = new FloorplanItem { Kind = FloorplanSymbols.Text, Width = 3, Height = 2 };
        vm.Floorplan.Items.Add(box);
        Assert.False(box.AutoFit);
        vm.SelectedFloorplanItem = box;
        Assert.True(box.AutoFit);
        Assert.True(vm.IsTextSelected);
    }

    [AvaloniaFact]
    public void Floorplan_content_flag_tracks_the_drawing()
    {
        var vm = NewEditor();
        Assert.False(vm.HasFloorplanContent);
        vm.Floorplan.Items.Add(new FloorplanItem());
        Assert.True(vm.HasFloorplanContent);
    }

    [AvaloniaTheory]
    [InlineData("0.05", true)]     // a value in mGy/mAs typed into the mGy/mA·min box (M07-3)
    [InlineData("0.49", true)]
    [InlineData("0.5", false)]
    [InlineData("5", false)]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData("abc", false)]
    public void A_tube_output_far_below_the_typical_range_shows_a_soft_warning(string text, bool warns)
    {
        var vm = NewEditor();
        var raised = false;
        vm.Workload.PropertyChanged += (_, e) => raised |= e.PropertyName == nameof(RadiographicWorkloadViewModel.TubeOutputHint);

        vm.Workload.TubeOutputText = text;

        Assert.Equal(warns, vm.Workload.TubeOutputHint is not null);
        if (warns) Assert.True(raised);
    }

    [AvaloniaFact]
    public void View_mode_locks_everything()
    {
        var design = new ShieldingDesign
        {
            // In Review, not Approved: an approved design is locked and never switches to Edit (D127, ShieldingDesignLockEditorTests).
            DesignID = 5, UnitID = 1, Name = "Existing", Revision = 4, Status = "In Review", BeamKvp = 90, TubeOutput = 0.0523,
            PatientsPerWeek = 80, WorkloadPerPatient = 1.5,
            Barriers = { new ShieldingBarrier { Name = "North", BarrierType = "Secondary", Material = "Lead", SecondaryKerma = NcrpTable47.SideScatter } }
        };
        var vm = NewEditor(design, ShieldingEditorMode.View);

        Assert.True(vm.IsReadOnly);
        Assert.Equal("Existing", vm.Name);
        Assert.Equal("4", vm.RevisionText);
        Assert.Equal("90 kVp", vm.Workload.BeamKvpChoice);
        Assert.Equal("0.0523", vm.Workload.TubeOutputText);
        var row = Assert.Single(vm.Barriers);
        Assert.True(row.IsReadOnly);
        Assert.True(row.IsSpecReadOnly);
        Assert.Equal(NcrpTable47.SideScatter, row.SecondaryKerma);

        vm.InsertSymbolCommand.Execute(FloorplanSymbols.Desk);
        Assert.NotEqual(FloorplanTool.Insert, vm.Tool);

        vm.SwitchToEditCommand.Execute(null);
        Assert.False(vm.IsReadOnly);
        Assert.False(row.IsSpecReadOnly);
    }

    [AvaloniaFact]
    public void Saving_requires_a_name_and_valid_numbers()
    {
        var vm = NewEditor();
        vm.SaveCommand.Execute(null);
        Assert.True(vm.HasValidationMessage);

        vm.Name = "Room";
        vm.Workload.PatientsPerWeekText = "-5";
        vm.SaveCommand.Execute(null);
        Assert.Contains("Patients", vm.ValidationMessage, StringComparison.OrdinalIgnoreCase);

        vm.Workload.PatientsPerWeekText = "50";
        vm.Workload.TubeOutputText = "abc";
        vm.SaveCommand.Execute(null);
        Assert.Contains("Tube output", vm.ValidationMessage);
    }

    [AvaloniaFact]
    public void A_saved_design_with_drawn_barriers_reopens_for_editing_and_viewing()
    {
        // Regression: opening a saved design whose barriers are linked to drawn walls threw a
        // NullReferenceException (rows were loaded before the floorplan existed).
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());
        vm.Name = "Room with walls";
        SetWorkload(vm);
        vm.Floorplan.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North", Thickness = "1 mm" });
        vm.Floorplan.Walls.Add(new FloorplanWall { X1 = 4, Y1 = 0, X2 = 4, Y2 = 3, Name = "Door 1", Kind = WallKinds.Door });
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 2, Y = 2 });
        try { vm.SaveCommand.Execute(null); } catch (Exception) { /* dialog never shown */ }
        Assert.False(vm.HasValidationMessage, vm.ValidationMessage);

        var summary = Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id));
        var saved = ShieldingManager.GetDesign(summary.DesignID)!;

        foreach (var mode in new[] { ShieldingEditorMode.Edit, ShieldingEditorMode.View })
        {
            var reopened = new ShieldingDesignEditorViewModel(mode, site, unit, saved, new DialogManager());
            Assert.Equal(2, reopened.Barriers.Count);
            Assert.All(reopened.Barriers, b => Assert.True(b.IsLinked));
            Assert.Equal("1 mm", reopened.Barriers.Single(b => b.Name == "North").Thickness);
            Assert.Equal(WallKinds.Door, reopened.Floorplan.Walls.Single(w => w.Name == "Door 1").Kind);
            Assert.Equal("1 mm", reopened.Floorplan.Walls.Single(w => w.Name == "North").Thickness);
        }

        // Editing a linked row after loading still writes back to its wall.
        var editor = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Edit, site, unit, saved, new DialogManager());
        editor.Barriers.Single(b => b.Name == "North").Thickness = "2 mm";
        Assert.Equal("2 mm", editor.Floorplan.Walls.Single(w => w.Name == "North").Thickness);
    }

    [AvaloniaFact]
    public void Saving_writes_the_design_its_barriers_and_floorplan_to_the_database()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        TestEnvironment.UseInvariantNumbers();
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, site, unit, null, new DialogManager());
        vm.Name = "Saved from editor";
        SetWorkload(vm);
        vm.Floorplan.Walls.Add(new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North", Thickness = "1 mm" });
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 2, Y = 2 });
        vm.Floorplan.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.XrayTable, X = 2, Y = 2 });

        try
        {
            vm.SaveCommand.Execute(null);
        }
        catch (Exception)
        {
            // Closing a dialog that was never shown is outside this test; the save happens first.
        }

        Assert.False(vm.HasValidationMessage, vm.ValidationMessage);
        var saved = Assert.Single(ShieldingManager.GetDesignsForUnit(unit.id));
        var full = ShieldingManager.GetDesign(saved.DesignID)!;
        Assert.Equal("Saved from editor", full.Name);
        Assert.Equal(100, full.BeamKvp);
        var barrier = Assert.Single(full.Barriers);
        Assert.Equal("North", barrier.Name);
        Assert.Equal("1 mm", barrier.Thickness);
        Assert.NotNull(barrier.WallId);
        var plan = FloorplanModel.FromJson(full.FloorplanData);
        Assert.Single(plan.Walls);
        Assert.Single(plan.Items);
        Assert.NotNull(full.FloorplanImagePath); // preview image saved to the assets folder
        Assert.NotNull(GlobalConfig.ResolveAssetPath(full.FloorplanImagePath));
    }
}
