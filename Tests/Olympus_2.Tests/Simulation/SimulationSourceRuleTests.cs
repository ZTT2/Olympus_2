using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.Simulation.SimulationDefinitionManagerTests;
using Olympus_2.Data;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// The source rule (a study's phantom and unit come from its snapshots; the links are optional) and the delete rule for a
/// Running study (SimulationManager).
/// </summary>
public class SimulationSourceRuleTests
{
    [Fact]
    public void Deleting_the_phantom_a_Draft_uses_leaves_its_autosave_and_Acquire_working_from_the_snapshot()
    {
        using var db = TestDatabase.Create();
        var phantomId = PhantomManager.Save(new Phantom { Name = "Mine", DefinitionJson = "{\"p\":1}" });
        var unitId = SimulatedUnitManager.Save(new SimulatedUnit { Name = "Our CT", Modality = "Ct" });
        var open = Study("Open while its phantom goes", phantomId: phantomId, unitId: unitId);   // the study screen's copy
        SimulationManager.CreateStudy(open);

        PhantomManager.Delete(phantomId);
        SimulatedUnitManager.Delete(unitId);
        open.Notes = "Typed after the delete";
        SimulationManager.SaveDraft(open);   // still names the deleted phantom and unit: saved as cleared links

        var stored = SimulationManager.Get(open.Id)!;
        Assert.Equal("Typed after the delete", stored.Notes);
        Assert.Null(stored.PhantomId);
        Assert.Null(stored.SimulatedUnitId);
        Assert.Null(open.PhantomId);
        Assert.Equal("{\"p\":1}", stored.PhantomSnapshotJson);
        SimulationManager.SaveDraft(stored);   // no source at all is a cleared link, not an error

        SimulationManager.Acquire(open.Id, by: GlobalConfig.currentUser);
        Assert.Equal(SimulatedStudyState.Running, SimulationManager.Get(open.Id)!.State);
    }

    [Fact]
    public void A_Draft_still_cannot_name_two_sources_and_Acquire_needs_both_snapshots()
    {
        using var db = TestDatabase.Create();
        var study = Study("Two phantoms");
        SimulationManager.CreateStudy(study);
        var phantomId = PhantomManager.Save(new Phantom { Name = "Mine", DefinitionJson = "{}" });
        study.PhantomId = phantomId;   // and the built-in key it already has
        Assert.Equal(SimulationManager.PhantomSourceMessage, Assert.Throws<ArgumentException>(() => SimulationManager.SaveDraft(study)).Message);

        var empty = Study("No unit snapshot");
        empty.UnitSnapshotJson = "{}";
        SimulationManager.CreateStudy(empty);
        Assert.Equal(SimulationManager.NoSnapshotMessage, Assert.Throws<InvalidOperationException>(() => SimulationManager.Acquire(empty.Id, by: GlobalConfig.currentUser)).Message);
        Assert.Equal(SimulatedStudyState.Draft, SimulationManager.Get(empty.Id)!.State);
    }

    [Fact]
    public void A_Running_study_cannot_be_deleted_until_its_simulation_is_cancelled()
    {
        using var db = TestDatabase.Create();
        var study = Study("Running");
        SimulationManager.CreateStudy(study);
        SimulationManager.Acquire(study.Id, by: GlobalConfig.currentUser);   // queued counts as Running too: Enqueue marks the study at once

        Assert.Equal(SimulationManager.DeleteRunningMessage, Assert.Throws<InvalidOperationException>(() => SimulationManager.Delete(study.Id)).Message);
        Assert.NotNull(SimulationManager.Get(study.Id));

        SimulationManager.ReturnToDraft(study.Id, null);   // what Cancel does
        SimulationManager.Delete(study.Id);
        Assert.Null(SimulationManager.Get(study.Id));
    }
}
