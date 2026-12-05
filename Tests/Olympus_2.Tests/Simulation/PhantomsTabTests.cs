using Avalonia.Headless.XUnit;
using Olympus.Simulation.Materials;
using Olympus.Simulation.Phantoms;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>Step 6.8: the Phantoms tab (built-ins and your own, three slices) and the generator parameters form.</summary>
public class PhantomsTabTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static T As<T>(Func<T> action)
    {
        GlobalConfig.currentUser = Pat;
        try { return action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    private static GeneratorParametersViewModel CopyForm(PhantomsTabViewModel tab, string key)
    {
        var row = tab.Phantoms.Single(r => r.IsBuiltIn && r.Definition.Key == key);
        return new GeneratorParametersViewModel(null, row.Parametric!, row.Definition, row.Saved);
    }

    [AvaloniaFact]
    public void The_built_ins_are_listed_read_only_with_Edit_a_Copy_and_no_Delete()
    {
        using var db = TestDatabase.Create();
        using var tab = new PhantomsTabViewModel();

        var keys = BuiltInDefinitions.Phantoms.KeysAtVersion.Select(k => k.Split('@')[0]).Distinct().Count();
        // D259: the built-ins, then the real-anatomy phantoms
        Assert.Equal(keys + Olympus_2.Services.SimRad.SimRadVoxelPhantoms.RealPhantoms.Count, tab.Phantoms.Count);
        Assert.All(tab.Phantoms.Take(keys), r => Assert.Equal(PhantomRow.BuiltInSource, r.Source));
        tab.SelectedPhantom = tab.Phantoms.First(r => r.Definition.Key == "acr-ct-464");
        Assert.Equal("Edit a Copy", tab.PrimaryLabel);
        Assert.True(tab.IsBuiltInSelected);
        Assert.True(tab.PrimaryCommand.CanExecute(null));
        Assert.False(tab.DeleteCommand.CanExecute(null));
        Assert.True(tab.SelectedPhantom.RegionCount > 50);
    }

    [AvaloniaFact]
    public void The_real_phantoms_are_listed_read_only_with_their_facts()
    {
        using var db = TestDatabase.Create();
        using var tab = new PhantomsTabViewModel();
        var real = tab.Phantoms.Where(r => r.IsReal).ToList();
        Assert.Equal(Olympus_2.Services.SimRad.SimRadVoxelPhantoms.RealPhantoms.Count, real.Count);
        Assert.All(real, r => Assert.Equal(PhantomRow.RealSource, r.Source));
        tab.SelectedPhantom = real.Single(r => r.Real!.File == Olympus_2.Services.SimRad.SimRadVoxelPhantoms.Person);
        Assert.False(tab.PrimaryCommand.CanExecute(null));   // no generator to edit
        Assert.False(tab.DeleteCommand.CanExecute(null));
        Assert.Equal(PhantomsTabViewModel.RealHint, tab.ReadOnlyHint);
        Assert.Contains(tab.SelectedPhantom.Facts, f => f.Label == "Scan" && f.Value.Contains("CQ500", StringComparison.Ordinal));
        // the test data folder has no phantom files: listed as not on this computer
        Assert.False(tab.SelectedPhantom.RealPresent);
        Assert.EndsWith("not on this computer", tab.SelectedPhantom.Detail, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task The_preview_draws_axial_coronal_and_sagittal_slices()
    {
        using var db = TestDatabase.Create();
        using var tab = new PhantomsTabViewModel();
        tab.SelectedPhantom = tab.Phantoms.First(r => r.Definition.Key == "water-200");
        await tab.PreviewTask;
        Assert.NotNull(tab.AxialImage);
        Assert.NotNull(tab.CoronalImage);
        Assert.NotNull(tab.SagittalImage);
    }

    [AvaloniaFact]
    public void Edit_a_Copy_saves_your_phantom_with_its_recipe_and_Open_shows_the_saved_values()
    {
        using var db = TestDatabase.Create();
        using var tab = new PhantomsTabViewModel();
        var form = CopyForm(tab, "acr-ct-464");
        Assert.Equal("Edit a Copy", form.DialogTitle);
        Assert.Equal(["Module 1: CT number", "Module 2: low contrast", "Module 4: high contrast"], form.Groups.Select(g => g.Name));
        var diameter = form.Fields.Single(f => f.Parameter.Id == "insertDiameterMm");
        Assert.Equal("Insert diameter (mm)", diameter.LabelWithUnit);
        diameter.Text = "30";
        var bone = form.Fields.Single(f => f.Parameter.Id == "boneInsert");
        bone.SelectedMaterial = bone.Materials.Single(m => m.Key == BuiltInMaterials.CorticalBone.Key);
        form.Name = "ACR wide inserts";

        As(() =>
        {
            form.SaveCommand.Execute(null);
            return 0;
        });

        Assert.Null(form.ValidationMessage);
        var saved = PhantomManager.Get(form.SavedPhantomId!.Value)!;
        Assert.Equal("ACR wide inserts", saved.Name);
        Assert.Equal("acr-ct-464@1", saved.BasedOnKey);
        var definition = PhantomJson.Read(saved.DefinitionJson);
        Assert.Equal("30", definition.Generator!.Values["insertDiameterMm"]);
        Assert.Equal(BuiltInMaterials.CorticalBone.Key, definition.AllRegions.Single(r => r.Id == "m1/insert-bone").MaterialKey);
        Assert.Contains(AuditRows(), a => a.Contains("ACR wide inserts", StringComparison.Ordinal));

        tab.Reload();
        tab.Select(saved.Id);
        Assert.Equal("Open", tab.PrimaryLabel);
        Assert.True(tab.DeleteCommand.CanExecute(null));
        var reopened = new GeneratorParametersViewModel(null, tab.SelectedPhantom!.Parametric!, tab.SelectedPhantom.Definition, tab.SelectedPhantom.Saved);
        Assert.Equal("Generator Parameters", reopened.DialogTitle);
        Assert.Equal("30", reopened.Fields.Single(f => f.Parameter.Id == "insertDiameterMm").Text);
        Assert.Equal("ACR wide inserts", reopened.Name);
    }

    [AvaloniaFact]
    public void A_bad_field_shows_its_problem_and_Save_stores_nothing()
    {
        using var db = TestDatabase.Create();
        using var tab = new PhantomsTabViewModel();
        var form = CopyForm(tab, "acr-ct-464");
        var rods = form.Fields.Single(f => f.Parameter.Id == "rodDiametersMm");
        rods.Text = "2, 3";
        Assert.True(rods.HasError);

        form.SaveCommand.Execute(null);

        Assert.Equal(rods.Error, form.ValidationMessage);
        Assert.Empty(PhantomManager.All());
        form.ResetValuesCommand.Execute(null);
        Assert.False(rods.HasError);
    }

    [AvaloniaFact]
    public void A_blank_name_shows_the_manager_message_and_Save_stores_nothing()
    {
        using var db = TestDatabase.Create();
        using var tab = new PhantomsTabViewModel();
        var form = CopyForm(tab, "acr-ct-464");
        form.Name = "   ";

        As(() => { form.SaveCommand.Execute(null); return 0; });

        Assert.Equal(PhantomManager.EmptyNameMessage, form.ValidationMessage);
        Assert.Empty(PhantomManager.All());
    }

    [AvaloniaFact]
    public void Deleting_your_phantom_keeps_the_studies_that_used_it()
    {
        using var db = TestDatabase.Create();
        var model = Olympus.Simulation.Phantoms.Generators.ParametricPhantoms.For("water-200")!;
        var json = PhantomJson.Write(model.Build(model.Defaults, "My water", PhantomMaterialLibrary.BuiltIn));
        var (phantomId, studyId) = As(() =>
        {
            var id = PhantomManager.Save(new Phantom { Name = "My water", DefinitionJson = json, BasedOnKey = "water-200@1" });
            var study = SimulationManager.CreateStudy(new SimulatedStudy
            {
                Name = "Uses mine", PhantomId = id, PhantomSnapshotJson = json, BuiltInUnitKey = "generic-ct-64@1", UnitSnapshotJson = "{\"u\":1}",
            });
            return (id, study);
        });
        using var tab = new PhantomsTabViewModel();
        tab.Select(phantomId);
        Assert.Equal("My water", tab.SelectedPhantom!.Name);

        As(() =>
        {
            tab.DeleteCommand.Execute(null);
            return 0;
        });

        Assert.Null(PhantomManager.Get(phantomId));
        var study = SimulationManager.Get(studyId)!;
        Assert.Null(study.PhantomId);
        Assert.Equal(json, study.PhantomSnapshotJson);
        Assert.DoesNotContain(tab.Phantoms, r => !r.IsBuiltIn);
    }

    private static List<string> AuditRows() =>
        Db.Query("SELECT COALESCE(NewValue, '') FROM AuditLog WHERE Entity = $e", r => r.GetString(0), ("$e", PhantomManager.Entity));
}
