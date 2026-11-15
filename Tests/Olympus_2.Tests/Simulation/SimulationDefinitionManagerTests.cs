using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Simulation;

/// <summary>User-saved synthetic phantoms and simulated units (PhantomManager, SimulatedUnitManager): CRUD, audit, deletion rules.</summary>
public class SimulationDefinitionManagerTests
{
    internal static SimulatedStudy Study(string name, int? phantomId = null, int? unitId = null) => new()
    {
        Name = name, PhantomId = phantomId, BuiltInPhantomKey = phantomId is null ? "acr-ct-464@1" : null, PhantomSnapshotJson = "{\"p\":1}",
        SimulatedUnitId = unitId, BuiltInUnitKey = unitId is null ? "generic-ct-64@1" : null, UnitSnapshotJson = "{\"u\":1}", Seed = 42
    };

    [Fact]
    public void A_phantom_is_saved_changed_and_audited_by_name()
    {
        using var db = TestDatabase.Create();
        var phantom = new Phantom { Name = "  Water cylinder ", BasedOnKey = "acr-ct-464@1", DefinitionJson = "{\"a\":1}" };
        var id = PhantomManager.Save(phantom);

        var stored = PhantomManager.Get(id)!;
        Assert.Equal("Water cylinder", stored.Name);
        Assert.Equal("acr-ct-464@1", stored.BasedOnKey);
        Assert.Equal(AuditTrail.CurrentUserName, stored.CreatedBy);
        Assert.Matches("^[0-9a-f]{32}$", stored.Uid);

        stored.Name = "Water cylinder 2";
        stored.DefinitionJson = "{\"a\":2}";
        PhantomManager.Save(stored);
        Assert.Equal("{\"a\":2}", PhantomManager.Get(id)!.DefinitionJson);

        var audit = AuditTrail.For(PhantomManager.Entity, id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains(audit, e => e.Action == AuditTrail.Created && e.Field == "Name" && e.NewValue == "Water cylinder");
        Assert.Contains(audit, e => e.Action == AuditTrail.Changed && e.Field == "Name" && e.OldValue == "Water cylinder" && e.NewValue == "Water cylinder 2");
        Assert.Contains(audit, e => e.Action == AuditTrail.Changed && e.Field == "Definition");
        Assert.Single(PhantomManager.All());
    }

    [Theory]
    [InlineData("", PhantomManager.EmptyNameMessage)]
    [InlineData("   ", PhantomManager.EmptyNameMessage)]
    public void A_phantom_needs_a_name(string name, string message)
    {
        using var db = TestDatabase.Create();
        var e = Assert.Throws<ArgumentException>(() => PhantomManager.Save(new Phantom { Name = name, DefinitionJson = "{}" }));
        Assert.Equal(message, e.Message);
        Assert.Equal(PhantomManager.LongNameMessage,
            Assert.Throws<ArgumentException>(() => PhantomManager.Save(new Phantom { Name = new string('x', 81), DefinitionJson = "{}" })).Message);
    }

    [Fact]
    public void Deleting_a_used_phantom_keeps_the_studies_with_their_snapshot_and_clears_the_link()
    {
        using var db = TestDatabase.Create();
        var phantomId = PhantomManager.Save(new Phantom { Name = "Mine", DefinitionJson = "{}" });
        var studyId = SimulationManager.CreateStudy(Study("Uses mine", phantomId: phantomId));

        PhantomManager.Delete(phantomId);

        Assert.Null(PhantomManager.Get(phantomId));
        var study = SimulationManager.Get(studyId)!;
        Assert.Null(study.PhantomId);
        Assert.Null(study.BuiltInPhantomKey);
        Assert.Equal("{\"p\":1}", study.PhantomSnapshotJson);
        Assert.Contains(AuditTrail.For(PhantomManager.Entity, phantomId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            e => e.Action == AuditTrail.Deleted && e.OldValue == "Mine");
        PhantomManager.Delete(phantomId);   // already gone: nothing happens
    }

    [Fact]
    public void A_simulated_unit_is_saved_and_deleting_it_clears_the_studies_link()
    {
        using var db = TestDatabase.Create();
        var unitId = SimulatedUnitManager.Save(new SimulatedUnit
        {
            Name = "Our CT", Modality = "Ct", BasedOnKey = "generic-ct-64@1", SourceLabel = "Siemens Ysio, S/N SN-1", ParametersJson = "{\"kv\":120}"
        });
        var studyId = SimulationManager.CreateStudy(Study("Uses our CT", unitId: unitId));
        var stored = SimulatedUnitManager.Get(unitId)!;
        Assert.Equal("Ct", stored.Modality);
        Assert.Equal("{}", stored.PhysicsJson);
        Assert.Equal("{\"kv\":120}", stored.ParametersJson);

        stored.ParametersJson = "{\"kv\":100}";
        SimulatedUnitManager.Save(stored);
        var key = unitId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains(AuditTrail.For(SimulatedUnitManager.Entity, key), e => e.Field == "Parameters" && e.Action == AuditTrail.Changed);

        SimulatedUnitManager.Delete(unitId);
        Assert.Null(SimulationManager.Get(studyId)!.SimulatedUnitId);
        Assert.Equal("{\"u\":1}", SimulationManager.Get(studyId)!.UnitSnapshotJson);
        Assert.Contains(AuditTrail.For(SimulatedUnitManager.Entity, key), e => e.Action == AuditTrail.Deleted && e.OldValue == "Our CT");
    }

    [Fact]
    public void Deleting_a_real_unit_clears_the_simulated_unit_link_and_keeps_its_label()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = SimulatedUnitManager.Save(new SimulatedUnit { Name = "Room 3 copy", Modality = "Ct", SourceUnitId = unit.id, SourceLabel = "S/N SN-1" });

        EquipmentManager.DeleteUnit(unit.id);

        var stored = SimulatedUnitManager.Get(id)!;
        Assert.Null(stored.SourceUnitId);
        Assert.Equal("S/N SN-1", stored.SourceLabel);
    }

    [Fact]
    public void A_simulated_unit_needs_a_modality()
    {
        using var db = TestDatabase.Create();
        Assert.Equal(SimulatedUnitManager.EmptyModalityMessage,
            Assert.Throws<ArgumentException>(() => SimulatedUnitManager.Save(new SimulatedUnit { Name = "X", Modality = " " })).Message);
    }

    [Fact]
    public void A_study_cannot_name_a_saved_phantom_that_does_not_exist()
    {
        using var db = TestDatabase.Create();
        Assert.Equal(PhantomManager.NotFoundMessage,
            Assert.Throws<ArgumentException>(() => SimulationManager.CreateStudy(Study("Ghost", phantomId: 999))).Message);
        Assert.Equal(0L, Db.CountRows("SimulatedStudies"));
    }
}
