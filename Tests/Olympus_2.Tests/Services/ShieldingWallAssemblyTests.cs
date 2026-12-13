using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Services;

/// <summary>SHD.03: the wall assembly library, applying an assembly to a barrier and the Wall Assemblies dialog.</summary>
public class ShieldingWallAssemblyTests
{
    private static readonly WallAssembly StdCt = new("Std CT wall", new[]
    {
        new WallLayer(ShieldingMaterials.GypsumWallboard, "16 mm"),
        new WallLayer(ShieldingMaterials.GypsumWallboard, "16 mm"),
        new WallLayer(ShieldingMaterials.Lead, "2 mm"),
    });

    [Fact]
    public void Summary_counts_equal_layers_and_the_lead_layer_is_calculated()
    {
        Assert.Equal("2 × 16 mm Gypsum Wallboard + 2 mm Lead", StdCt.Summary);
        Assert.Equal(new WallLayer(ShieldingMaterials.Lead, "2 mm"), StdCt.ShieldingLayer);
        var concrete = new WallAssembly("Slab", new[] { new WallLayer(ShieldingMaterials.Concrete, "200 mm") });
        Assert.Equal(ShieldingMaterials.Concrete, concrete.ShieldingLayer!.Material);
        Assert.Null(new WallAssembly("Empty", []).ShieldingLayer);
    }

    [Fact]
    public void Library_round_trips_through_json_sorted_by_name()
    {
        var json = WallAssemblies.ToJson(new[] { StdCt, new WallAssembly("Door", new[] { new WallLayer(ShieldingMaterials.Lead, "1.5 mm") }) });
        var back = WallAssemblies.Parse(json);
        Assert.Equal(new[] { "Door", "Std CT wall" }, back.Select(a => a.Name));
        Assert.Equal(StdCt.Layers, back[1].Layers);
        Assert.Empty(WallAssemblies.Parse("not json"));
        Assert.Empty(WallAssemblies.Parse(null));
    }

    [Fact]
    public void Problems_name_the_missing_name_layer_thickness_and_a_repeated_name()
    {
        Assert.Null(WallAssemblies.Problem(StdCt));
        Assert.NotNull(WallAssemblies.Problem(new WallAssembly(" ", StdCt.Layers)));
        Assert.Contains("at least one layer", WallAssemblies.Problem(new WallAssembly("A", [])));
        Assert.NotNull(WallAssemblies.Problem(new WallAssembly("A", new[] { new WallLayer(ShieldingMaterials.Lead, "thick") })));
        Assert.NotNull(WallAssemblies.Problem(new WallAssembly("A", new[] { new WallLayer("Lead ", "2 mm") })));
        Assert.Contains("Two assemblies", WallAssemblies.Problem(new[] { StdCt, StdCt with { Name = "std ct wall" } }));
    }

    [Fact]
    public void Applying_sets_the_shielding_layer_and_a_hand_edit_forgets_the_assembly()
    {
        var wall = new FloorplanWall { Material = ShieldingMaterials.Concrete, Thickness = "100 mm" };
        Assert.True(WallAssemblies.Apply(wall, StdCt));
        Assert.Equal(ShieldingMaterials.Lead, wall.Material);
        Assert.Equal("2 mm", wall.Thickness);
        Assert.Equal(StdCt.Display, wall.Assembly);

        // Saved with the plan and read back; a wall without an assembly writes no field.
        var plan = new FloorplanModel();
        plan.Walls.Add(wall);
        plan.Walls.Add(new FloorplanWall());
        var json = plan.ToJson();
        Assert.Equal(1, json.Split("\"Assembly\"").Length - 1);
        Assert.Equal(StdCt.Display, FloorplanModel.FromJson(json).Walls[0].Assembly);

        wall.Thickness = "3 mm";
        Assert.Null(wall.Assembly);
        Assert.False(WallAssemblies.Apply(wall, new WallAssembly("Empty", [])));
    }

    [AvaloniaFact]
    public void The_editor_applies_an_assembly_to_the_selected_barrier_and_its_row()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        using (var connection = Db.Open())   // the test database has no AppSettings table (SyncStore adds its Uid)
        {
            Db.Execute(connection, AppSettings.TableSql);
            Db.Execute(connection, "ALTER TABLE AppSettings ADD COLUMN Uid TEXT");
        }

        WallAssemblies.Save(new[] { StdCt });
        var vm = ShieldingEditorTestHelper.NewEditor(site, unit);
        var wall = new FloorplanWall { X1 = 0, Y1 = 0, X2 = 4, Y2 = 0, Name = "North", Material = ShieldingMaterials.Concrete };
        vm.Floorplan.Walls.Add(wall);
        vm.SelectedFloorplanItem = wall;

        vm.ChosenWallAssembly = Assert.Single(vm.WallAssemblyOptions);
        vm.ApplyWallAssemblyCommand.Execute(null);

        var row = vm.Barriers.Single();
        Assert.Equal(ShieldingMaterials.Lead, row.Material);
        Assert.Equal("2 mm", row.Thickness);
        Assert.Equal("Assembly: " + StdCt.Display, vm.SelectedWallAssemblyText);
    }

    [AvaloniaFact]
    public void The_dialog_adds_from_the_barrier_validates_and_saves()
    {
        IReadOnlyList<WallAssembly>? stored = null, handed = null;
        var fromBarrier = WallAssemblies.FromWall("North", new FloorplanWall { Material = ShieldingMaterials.Lead, Thickness = "1/16 in" });
        var dialog = new ShieldingWallAssembliesViewModel(new DialogManager(), [StdCt], fromBarrier, list => handed = list, list => stored = list);

        dialog.AddFromBarrierCommand.Execute(null);
        dialog.AddAssemblyCommand.Execute(null);
        dialog.ConfirmCommand.Execute(null);
        Assert.NotNull(dialog.ValidationMessage);   // the new assembly has no thickness yet
        Assert.Null(stored);

        dialog.Assemblies[^1].Layers[0].Thickness = "1 mm";
        dialog.ConfirmCommand.Execute(null);
        Assert.Null(dialog.ValidationMessage);
        Assert.Equal(3, stored!.Count);
        Assert.Contains(handed!, a => a.Name == "North" && a.Layers.Single().Thickness == "1/16 in");
    }
}
