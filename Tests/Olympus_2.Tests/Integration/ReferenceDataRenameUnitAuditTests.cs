using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// WP-70 (A05-03): renaming a reference model rewrites the make and model of its linked units; each unit whose make or
/// model changes gets one audit row in the same transaction, and its earlier history is left as it was.
/// </summary>
public class ReferenceDataRenameUnitAuditTests
{
    private static List<AuditEntry> UnitHistory(int? id) => AuditTrail.For("Unit", id!.Value.ToString());

    [Fact]
    public void Renaming_a_model_writes_one_audit_row_per_linked_unit()
    {
        using var db = TestDatabase.Create();
        var (_, first) = db.AddSiteAndUnit();
        var (_, second) = db.AddSiteAndUnit("Second Hospital", "SN-2");
        var (_, unlinked) = db.AddSiteAndUnit("Third Hospital", "SN-3");
        var id = ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Siemens", Model = "Ysio" });
        Db.Execute($"UPDATE Units SET ReferenceModelID = {id} WHERE ID IN ({first.id}, {second.id})");
        var before = new[] { first, second }.ToDictionary(u => u.id!.Value, u => UnitHistory(u.id));

        var model = ReferenceDataManager.GetReferenceModel(id)!;
        model.Model = "Ysio Max";
        ReferenceDataManager.UpdateReferenceModel(model);

        foreach (var unit in new[] { first, second })
        {
            var history = UnitHistory(unit.id);
            var earlier = before[unit.id!.Value];
            var added = Assert.Single(history, e => earlier.All(b => b.Id != e.Id));
            Assert.Equal(AuditTrail.Changed, added.Action);
            Assert.Equal("Make/Model", added.Field);
            Assert.Equal("Siemens / Ysio", added.OldValue);
            Assert.Equal("Siemens / Ysio Max", added.NewValue);
            Assert.Equal(earlier, history.Where(e => e.Id != added.Id).ToList());   // old history untouched
        }

        Assert.DoesNotContain(UnitHistory(unlinked.id), e => e.Field == "Make/Model");
    }

    [Fact]
    public void Changing_a_model_without_renaming_it_writes_no_unit_audit_row()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = ReferenceDataManager.AddReferenceModel(new ReferenceModel { Modality = ModalityGroup.XRay, Make = "Siemens", Model = "Ysio" });
        Db.Execute($"UPDATE Units SET ReferenceModelID = {id} WHERE ID = {unit.id}");
        var count = UnitHistory(unit.id).Count;

        var model = ReferenceDataManager.GetReferenceModel(id)!;
        model.Notes = "Checked";
        ReferenceDataManager.UpdateReferenceModel(model);

        Assert.Equal(count, UnitHistory(unit.id).Count);
    }
}
