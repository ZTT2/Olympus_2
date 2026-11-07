using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The design editor with several sources: combined barriers and the per-barrier Sources checklist.</summary>
public class ShieldingSourcesEditorTests
{
    private static readonly Sites Site = new() { SiteID = 1, Name = "Prov Test" };
    private static readonly Units Unit = new() { id = 1, SiteID = 1, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio", Room = "3" };

    private static ShieldingDesignEditorViewModel NewEditor()
    {
        TestEnvironment.UseInvariantNumbers();
        GlobalConfig.currentUser = new User { FirstName = "Test", LastName = "Physicist", AccessLevel = AccessLevels.Physicist };
        var vm = new ShieldingDesignEditorViewModel(ShieldingEditorMode.Create, Site, Unit, null, new DialogManager());
        vm.PatientsPerWeekText = "100";
        vm.WorkloadPerPatientText = "1";
        vm.BeamKvpChoice = ShieldingDesignEditorViewModel.KvpLabel(100);
        vm.TubeOutputText = "0.05";
        return vm;
    }

    private static (ShieldingDesignEditorViewModel vm, FloorplanWall wall, BarrierRowViewModel row) Room()
    {
        var vm = NewEditor();
        vm.Floorplan.Zones.Add(new FloorplanZone { X = 0, Y = -3, Width = 6, Height = 3, Name = "Office", Occupancy = 1, Controlled = true });
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 1, Y = 1.7, Label = "Table" });
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 6, Y2 = 0, Name = "North", BarrierType = "Primary" };
        vm.Floorplan.Walls.Add(wall);
        return (vm, wall, vm.Barriers.Single());
    }

    [AvaloniaFact]
    public void A_second_source_adds_to_the_barrier()
    {
        var (vm, wall, row) = Room();
        var one = row.ToModel().RequiredThickness!.Value;

        // The bucky has its own 40 patients a week; the table keeps the design's 100.
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 5, Y = 2.7, Label = "Bucky", PatientsPerWeek = 40 });
        var two = row.ToModel().RequiredThickness!.Value;
        Assert.True(two > one, $"{two} should exceed {one}");
        Assert.Equal("2", row.DistanceText);              // nearest source: Table, 1.7 + 0.3 m

        // Singling out the bucky leaves only its (farther, smaller) contribution.
        vm.SelectedFloorplanItem = wall;
        Assert.True(vm.ShowWallSourceChoices);
        Assert.Equal("All sources (2)", vm.SelectedWallSourcesDisplay);
        vm.SelectedWallSourceChoices[0].IsIncluded = false;
        Assert.Equal(new[] { vm.Floorplan.Sources[1].Id }, wall.SourceIds);
        Assert.Equal("1 of 2 sources", vm.SelectedWallSourcesDisplay);
        Assert.Equal("3", row.DistanceText);
        Assert.True(row.ToModel().RequiredThickness < one);
    }

    [AvaloniaFact]
    public void A_barrier_keeps_at_least_one_source_and_ticking_all_clears_the_selection()
    {
        var (vm, wall, _) = Room();
        vm.Floorplan.Sources.Add(new FloorplanSource { X = 5, Y = 2.7, Label = "Bucky" });
        vm.SelectedFloorplanItem = wall;

        vm.SelectedWallSourceChoices[0].IsIncluded = false;
        vm.SelectedWallSourceChoices[1].IsIncluded = false;   // refused: it is the last one
        Assert.True(vm.SelectedWallSourceChoices[1].IsIncluded);
        Assert.Single(wall.SourceIds!);

        vm.SelectedWallSourceChoices[0].IsIncluded = true;
        Assert.Null(wall.SourceIds);
    }

    [AvaloniaFact]
    public void One_source_still_fills_in_the_design_workload()
    {
        var (vm, _, _) = Room();
        vm.Floorplan.Sources[0].PatientsPerWeek = 80;
        Assert.Equal("80", vm.PatientsPerWeekText);
        Assert.False(vm.HasSeveralSources);

        vm.Floorplan.Sources.Add(new FloorplanSource { X = 5, Y = 2.7, PatientsPerWeek = 30 });
        Assert.True(vm.HasSeveralSources);
        Assert.Equal("80", vm.PatientsPerWeekText);       // no longer copied from a source
    }

    [AvaloniaFact]
    public void Deleting_a_source_through_the_editor_updates_the_barrier()
    {
        var (vm, wall, row) = Room();
        var one = row.ToModel().RequiredThickness!.Value;
        var bucky = new FloorplanSource { X = 5, Y = 2.7, Label = "Bucky" };
        vm.Floorplan.Sources.Add(bucky);
        wall.SourceIds = new List<string> { bucky.Id };

        vm.SelectedFloorplanItem = bucky;
        vm.DeleteSelectedItemCommand.Execute(null);
        Assert.Single(vm.Floorplan.Sources);
        Assert.Null(wall.SourceIds);
        Assert.Equal(one, row.ToModel().RequiredThickness!.Value, 9);
    }

    [AvaloniaFact]
    public void Source_kind_follows_the_calculation_method_and_can_be_changed()
    {
        var (vm, _, _) = Room();
        Assert.Equal(FloorplanSourceKinds.XrayTube, vm.NewSourceKind);
        vm.CalculationMethod = ShieldingOptions.MethodCt;
        Assert.Equal(FloorplanSourceKinds.CtIsocentre, vm.NewSourceKind);
        vm.CalculationMethod = ShieldingOptions.MethodNuclearMedicine;
        Assert.Equal(FloorplanSourceKinds.NmSourceLocation, vm.NewSourceKind);

        vm.SelectedFloorplanItem = vm.Floorplan.Sources[0];
        Assert.Equal("X-ray tube", vm.SelectedSourceKindName);
        vm.SelectedSourceKindName = "CT isocentre";
        Assert.Equal(FloorplanSourceKinds.CtIsocentre, vm.Floorplan.Sources[0].Kind);
    }

    [AvaloniaFact]
    public void Use_as_source_location_links_a_source_that_moves_with_the_symbol()
    {
        var (vm, _, row) = Room();
        var gantry = new FloorplanItem { Kind = FloorplanSymbols.CtGantry, X = 3, Y = 2, Width = 2.1, Height = 0.95 };
        vm.Floorplan.Items.Add(gantry);
        vm.SelectedFloorplanItem = gantry;
        Assert.True(vm.CanUseAsSourceLocation);

        vm.UseAsSourceLocationCommand.Execute(null);
        Assert.False(vm.CanUseAsSourceLocation);
        Assert.True(vm.IsSourceLocation);
        var source = vm.Floorplan.LinkedSourceFor(gantry)!;
        Assert.Equal(FloorplanSourceKinds.CtIsocentre, source.Kind);

        gantry.Y = 4;                                  // moving the symbol moves the source
        Assert.Equal(4, source.Y);

        vm.SelectedFloorplanItem = source;
        Assert.True(vm.IsSelectedSourceLinked);
        Assert.Equal("Moves with the CT gantry", vm.SelectedSourceLinkDisplay);
        vm.UnlinkSourceCommand.Execute(null);
        Assert.Null(source.LinkedItemId);
        gantry.Y = 1;
        Assert.Equal(4, source.Y);

        vm.Floorplan.Items.Remove(gantry);             // unlinked: the source stays
        Assert.Contains(source, vm.Floorplan.Sources);
        Assert.Equal(2, vm.Floorplan.Sources.Count);
        _ = row;
    }

    [AvaloniaFact]
    public void Deleting_a_source_location_symbol_removes_its_source()
    {
        var (vm, _, _) = Room();
        var chair = new FloorplanItem { Kind = FloorplanSymbols.UptakeChair, X = 2, Y = 3 };
        vm.Floorplan.Items.Add(chair);
        vm.SelectedFloorplanItem = chair;
        vm.UseAsSourceLocationCommand.Execute(null);
        Assert.Equal(2, vm.Floorplan.Sources.Count);

        vm.DeleteSelectedItemCommand.Execute(null);
        Assert.Single(vm.Floorplan.Sources);
    }
}
