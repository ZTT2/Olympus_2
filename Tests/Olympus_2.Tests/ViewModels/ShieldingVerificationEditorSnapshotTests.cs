using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The verification editor draws a Complete or Signed verification's floorplan snapshot, and today's design while Draft (D125).</summary>
public class ShieldingVerificationEditorSnapshotTests
{
    private static string Plan(string wallName)
    {
        var plan = new FloorplanModel();
        plan.Walls.Add(new FloorplanWall { Id = "w1", Name = wallName, X1 = 0, Y1 = 0, X2 = 4, Y2 = 0 });
        return plan.ToJson();
    }

    private static void ChangePlan(int designId, string wallName)
    {
        var design = ShieldingManager.GetDesign(designId)!;
        design.FloorplanData = Plan(wallName);
        ShieldingManager.UpdateDesign(design);
    }

    [AvaloniaTheory]
    [InlineData(VerificationStatuses.Draft, "North (today)")]
    [InlineData(VerificationStatuses.Complete, "North (surveyed)")]
    [InlineData(VerificationStatuses.Signed, "North (surveyed)")]
    public void The_editor_draws_the_snapshot_once_complete_and_the_design_while_draft(string status, string expectedWall)
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var designId = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0],
            FloorplanData = Plan("North (surveyed)"),
            Barriers = { new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        var v = new ShieldingVerification
        {
            DesignId = designId, UnitId = unit.id!.Value, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
            Status = status == VerificationStatuses.Draft ? VerificationStatuses.Draft : VerificationStatuses.Complete,
            Barriers = ShieldingVerificationManager.BarriersFromDesign(ShieldingManager.GetDesign(designId)!)
        };
        ShieldingVerificationManager.Save(v);
        if (status == VerificationStatuses.Signed) ShieldingVerificationManager.Sign(v.Id!.Value, "T. Physicist", "DABR", DateTime.Today);
        ChangePlan(designId, "North (today)");

        try
        {
            var editor = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, ShieldingManager.GetDesign(designId)!,
                ShieldingVerificationManager.Get(v.Id!.Value));
            Assert.Equal(expectedWall, Assert.Single(editor.Floorplan.Walls).Name);
            Assert.Equal(status != VerificationStatuses.Draft, editor.FloorplanIsSnapshot);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Completing_in_the_editor_switches_the_drawing_to_the_snapshot()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var underlay = Olympus_2.Tests.Integration.ShieldingVerificationFloorplanSnapshotTests.AssetFile("underlay", [7, 8, 9]);
        var plan = FloorplanModel.FromJson(Plan("North"));
        plan.UnderlayPath = underlay;
        var designId = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0],
            FloorplanData = plan.ToJson(),
            Barriers = { new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        try
        {
            var editor = new ShieldingVerificationEditorViewModel(new DialogManager(), site, unit, ShieldingManager.GetDesign(designId)!, null);
            Assert.False(editor.FloorplanIsSnapshot);
            Assert.Equal(underlay, editor.Floorplan.UnderlayPath);

            Assert.True(editor.Save(VerificationStatuses.Complete), editor.ValidationMessage);

            Assert.True(editor.FloorplanIsSnapshot);
            Assert.NotEqual(underlay, editor.Floorplan.UnderlayPath);
            Assert.Equal("North", Assert.Single(editor.Floorplan.Walls).Name);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
