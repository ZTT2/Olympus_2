using Avalonia.Headless.XUnit;
using Olympus.Simulation.Phantoms;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;

namespace Olympus_2.Tests.Simulation;

/// <summary>Step 6.9: the Simulated Units tab (grouped Built-in · Mine) and the Edit Simulated Unit dialog.</summary>
public class SimulatedUnitsTabTests
{
    private static readonly User Pat = new() { UserId = 2, Username = "pat", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };

    private static void As(Action action)
    {
        GlobalConfig.currentUser = Pat;
        try { action(); }
        finally { GlobalConfig.currentUser = null; }
    }

    private static EditSimulatedUnitViewModel CopyOfGeneric(SimulatedUnitsTabViewModel tab)
    {
        var row = tab.Units.Single(u => u.Definition.Key == "generic-ct-64");
        return new EditSimulatedUnitViewModel(null, row.Definition, row.Physics, row.Saved, isNew: false);
    }

    [AvaloniaFact]
    public void The_built_in_units_form_their_own_group_with_their_parameters_and_physics_defaults()
    {
        using var db = TestDatabase.Create();
        var tab = new SimulatedUnitsTabViewModel(() => { });

        var first = tab.Units[0];
        Assert.Equal("Built-in (1)", first.GroupHeading);
        Assert.True(first.IsBuiltIn);
        tab.SelectedUnit = first;
        Assert.Equal("Edit a Copy", tab.EditLabel);
        Assert.False(tab.DeleteCommand.CanExecute(null));
        Assert.Contains(first.Parameters, f => f.Label == "Tube voltage" && f.Value.StartsWith("120 kV", StringComparison.Ordinal));
        Assert.Contains(first.PhysicsFacts, f => f.Label == "Scatter" && f.Value == "Monte Carlo");
    }

    [AvaloniaFact]
    public void Save_stores_a_full_unit_definition_that_the_library_reads_back_and_its_physics_defaults()
    {
        using var db = TestDatabase.Create();
        var tab = new SimulatedUnitsTabViewModel(() => { });
        var form = CopyOfGeneric(tab);
        Assert.Equal("Edit a Copy", form.DialogTitle);
        form.Name = "Our 64-slice";
        form.KvDefault.Text = "100";
        form.MAs.Text = "150";
        form.Rows.Text = "32";
        form.DefaultBowtie = "head";
        form.AntiScatterGrid = false;
        form.Scatter = form.ScatterChoices.Single(c => c.Model == ScatterModel.Kernel);
        form.BoneCorrection = false;

        As(() => form.SaveCommand.Execute(null));

        Assert.Null(form.ValidationMessage);
        var saved = SimulatedUnitManager.Get(form.SavedUnitId!.Value)!;
        var definition = SimulatedUnitJson.Read(saved.ParametersJson);   // the library loads it
        Assert.Equal("generic-ct-64-copy", definition.Key);
        Assert.Equal("Our 64-slice", definition.Name);
        Assert.Equal(100, definition.Ct!.Technique.KvDefault);
        Assert.Equal(150, definition.Ct.Technique.MAs);
        Assert.Equal(32, definition.Ct.Detector.Rows);
        Assert.Equal("head", definition.Ct.DefaultBowtie);
        Assert.False(definition.Ct.AntiScatterGrid);
        Assert.Equal(SimulatedUnitJson.Write(definition), saved.ParametersJson);   // round trip, byte for byte
        Assert.Equal("generic-ct-64@1", saved.BasedOnKey);
        Assert.Equal("CT", saved.Modality);
        var physics = SimulatedUnitPhysics.FromJson(saved.PhysicsJson);
        Assert.Equal(new SimulatedUnitPhysics(ScatterModel.Kernel, true, false, true), physics);

        // The New Study dialog offers it, with its definition as the snapshot.
        var newStudy = new NewStudyViewModel(null);
        Assert.Contains(newStudy.Units, u => u.SavedId == saved.Id && u.Json == saved.ParametersJson);

        tab.Reload();
        tab.Select(saved.Id);
        Assert.Equal("Mine (1)", tab.SelectedUnit!.GroupHeading);
        Assert.Equal("Edit", tab.EditLabel);
        Assert.True(tab.DeleteCommand.CanExecute(null));
        var reopened = new EditSimulatedUnitViewModel(null, tab.SelectedUnit.Definition, tab.SelectedUnit.Physics, tab.SelectedUnit.Saved, isNew: false);
        Assert.Equal("Edit Simulated Unit", reopened.DialogTitle);
        Assert.Equal("100", reopened.KvDefault.Text);
        Assert.Equal(ScatterModel.Kernel, reopened.Scatter.Model);
    }

    [AvaloniaFact]
    public void A_field_out_of_range_or_a_definition_the_library_refuses_is_explained_and_nothing_is_saved()
    {
        using var db = TestDatabase.Create();
        var tab = new SimulatedUnitsTabViewModel(() => { });
        var form = CopyOfGeneric(tab);

        form.Rows.Text = "2.5";
        As(() => form.SaveCommand.Execute(null));
        Assert.Equal("Detector rows must be a whole number from 1 to 320.", form.ValidationMessage);

        form.Rows.Text = "64";
        form.KvDefault.Text = "145";   // within the field's range, above the unit's 140 kV maximum
        As(() => form.SaveCommand.Execute(null));
        Assert.Contains("kV default 145 is not within 80–140", form.ValidationMessage);
        Assert.Empty(SimulatedUnitManager.All());
    }

    [AvaloniaFact]
    public void Deleting_your_unit_keeps_the_built_ins_and_lists_only_what_is_left()
    {
        using var db = TestDatabase.Create();
        var tab = new SimulatedUnitsTabViewModel(() => { });
        var form = CopyOfGeneric(tab);
        form.Name = "Short-lived";
        As(() => form.SaveCommand.Execute(null));
        tab.Reload();
        tab.Select(form.SavedUnitId!.Value);

        As(() => tab.DeleteCommand.Execute(null));

        Assert.Empty(SimulatedUnitManager.All());
        Assert.All(tab.Units, u => Assert.True(u.IsBuiltIn));
    }
}
