using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>SHD.01 Duplicate Design and SHD.02 revision history with compare.</summary>
public class ShieldingDuplicateAndRevisionsTests
{
    private static ShieldingDesign Design(int unitId)
    {
        var plan = new FloorplanModel();
        var wall = new FloorplanWall { Name = "North wall", X2 = 4 };
        plan.Walls.Add(wall);
        plan.Zones.Add(new FloorplanZone { Name = "Corridor", Width = 4, Height = 2, Occupancy = 0.2 });
        plan.Sources.Add(new FloorplanSource { PatientsPerWeek = 30 });
        return new ShieldingDesign
        {
            UnitID = unitId, Name = "CT room", Revision = 2, Status = "Approved", PatientsPerWeek = 120, WorkloadPerPatient = 1.5,
            FloorplanData = plan.ToJson(),
            Barriers = [new ShieldingBarrier { Name = "North wall", WallId = wall.Id, Material = "Lead", Thickness = "1.5 mm", OccupancyFactor = 0.2, DesignGoal = 0.02 }]
        };
    }

    [Fact]
    public void Duplicate_copies_to_another_room_as_draft_rev_1_and_audits()
    {
        using var db = TestDatabase.Create();
        var (_, unit1) = db.AddSiteAndUnit();
        var (_, unit2) = db.AddSiteAndUnit("Second Hospital", "SN-2");
        var source = ShieldingManager.AddDesign(Design(unit1.id!.Value));

        var copyId = ShieldingManager.DuplicateDesign(source, unit2.id!.Value, "CT 2 room", new DuplicateDesignOptions());

        var copy = ShieldingManager.GetDesign(copyId)!;
        Assert.Equal(unit2.id, copy.UnitID);
        Assert.Equal("CT 2 room", copy.Name);
        Assert.Equal(1, copy.Revision);
        Assert.Equal("Draft", copy.Status);
        Assert.Equal(120, copy.PatientsPerWeek);
        Assert.Single(copy.Barriers);
        Assert.NotNull(copy.Barriers[0].WallId);
        Assert.Single(FloorplanModel.FromJson(copy.FloorplanData).Zones);
        Assert.Equal("Approved", ShieldingManager.GetDesign(source)!.Status);
        Assert.Contains(AuditTrail.For(ShieldingManager.DesignEntity, copyId.ToString()), e => e.Field == "Duplicate");
    }

    [Fact]
    public void Duplicate_options_leave_out_workload_areas_or_the_plan()
    {
        var copy = Design(1);
        ShieldingManager.ApplyDuplicateOptions(copy, new DuplicateDesignOptions(Floorplan: true, Workload: false, Areas: false));
        Assert.Null(copy.PatientsPerWeek);
        var plan = FloorplanModel.FromJson(copy.FloorplanData);
        Assert.Empty(plan.Zones);
        Assert.Equal(0, plan.Sources[0].PatientsPerWeek);

        var noPlan = Design(1);
        ShieldingManager.ApplyDuplicateOptions(noPlan, new DuplicateDesignOptions(Floorplan: false));
        Assert.Null(noPlan.FloorplanData);
        Assert.Null(noPlan.Barriers[0].WallId);
        Assert.Equal(120, noPlan.PatientsPerWeek);
    }

    [Fact]
    public void Revisions_are_listed_and_compared_barrier_by_barrier()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var rev2 = ShieldingManager.AddDesign(Design(unit.id!.Value));
        var rev3 = ShieldingManager.NewRevision(rev2);
        var draft = ShieldingManager.GetDesign(rev3)!;
        draft.Barriers[0].Thickness = "2 mm";
        draft.PatientsPerWeek = 160;
        ShieldingManager.UpdateDesign(draft);
        ShieldingManager.AddDesign(new ShieldingDesign { UnitID = unit.id, Name = "Other room", Revision = 1 });

        var revisions = ShieldingManager.GetRevisions(rev3);
        Assert.Equal(new int?[] { 2, 3 }, revisions.Select(r => r.Revision).ToArray());

        var rows = ShieldingRevisionCompare.Compare(revisions[0], revisions[1]);
        Assert.Contains(rows, r => r is { Group: "North wall", Field: "Specified", Left: "1.5 mm", Right: "2 mm", Changed: true });
        Assert.Contains(rows, r => r is { Field: "Workload", Changed: true });
        Assert.Contains(rows, r => r is { Field: "Material", Changed: false });
    }
}
