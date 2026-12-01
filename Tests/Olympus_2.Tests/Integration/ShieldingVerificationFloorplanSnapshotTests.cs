using Avalonia.Headless.XUnit;
using Docnet.Core;
using Docnet.Core.Models;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// A shielding verification keeps the floor plan it was surveyed on (WP-03e, architecture.md D127):
/// <c>ShieldingVerifications.FloorplanSnapshot</c> is written on every save while unsigned, never after signing, and the
/// report draws from it. Older rows without one draw today's design and say so.
/// </summary>
public class ShieldingVerificationFloorplanSnapshotTests
{
    private static string Plan(string wallName, double x2)
    {
        var plan = new FloorplanModel();
        plan.Walls.Add(new FloorplanWall { Id = "w1", Name = wallName, X1 = 0, Y1 = 0, X2 = x2, Y2 = 0 });
        return plan.ToJson();
    }

    private static (Sites Site, Units Unit, int DesignId) AddDesign(TestDatabase db, string status = "Draft")
    {
        var (site, unit) = db.AddSiteAndUnit();
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Revision = 1, Status = status, DesignType = ShieldingOptions.DesignTypes[0],
            FloorplanData = Plan("North", 4), FloorplanImagePath = AssetFile("floorplan", [1, 2, 3]),
            Barriers = { new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        return (site, unit, id);
    }

    private static ShieldingVerification NewVerification(int unitId, int designId) => new()
    {
        DesignId = designId, UnitId = unitId, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
        Barriers = ShieldingVerificationManager.BarriersFromDesign(ShieldingManager.GetDesign(designId)!),
        Points = { new ShieldingVerificationPoint { BarrierKey = "w1", Label = "N1", X = 2, Y = 0, OpenReading = 100, ShieldedReading = 1 } }
    };

    private static void ChangeDesignPlan(int designId, string wallName, double x2)
    {
        var design = ShieldingManager.GetDesign(designId)!;
        design.FloorplanData = Plan(wallName, x2);
        design.FloorplanImagePath = "Shielding/floorplan_changed.png";
        ShieldingManager.UpdateDesign(design);
    }

    private static string ReadText(byte[] pdf)
    {
        lock (PdfRenderer.Gate)
        {
            using var reader = DocLib.Instance.GetDocReader(pdf, new PageDimensions(1.0));
            return string.Join("\n", Enumerable.Range(0, reader.GetPageCount()).Select(i =>
            {
                using var page = reader.GetPageReader(i);
                return page.GetText();
            }));
        }
    }

    /// <summary>A file in Assets/Shielding (as the design editor writes them); returns its stored path.</summary>
    internal static string AssetFile(string prefix, byte[] bytes)
    {
        Directory.CreateDirectory(GlobalConfig.assetPath_Shielding);
        var file = Path.Combine(GlobalConfig.assetPath_Shielding, $"{prefix}_{Guid.NewGuid():N}.png");
        File.WriteAllBytes(file, bytes);
        return GlobalConfig.ToStoredAssetPath(file);
    }

    /// <summary>The snapshot names a copy inside the verification's own folder holding <paramref name="bytes"/>.</summary>
    internal static void AssertOwnCopy(int verificationId, string? storedPath, byte[] bytes)
    {
        var file = GlobalConfig.ResolveAssetPath(storedPath);
        Assert.NotNull(file);
        Assert.StartsWith(Path.GetFullPath(VerificationPhotoStore.FolderFor(verificationId)) + Path.DirectorySeparatorChar, Path.GetFullPath(file));
        Assert.Equal(bytes, File.ReadAllBytes(file));
    }

    private static string? StoredSnapshot(int verificationId) =>
        Db.Query("SELECT FloorplanSnapshot FROM ShieldingVerifications WHERE ID = $id", r => r.Str(0), ("$id", verificationId)).Single();

    [Fact]
    public void Creating_a_verification_stores_the_design_floor_plan_and_each_unsigned_save_refreshes_it()
    {
        using var db = TestDatabase.Create();
        var (_, unit, designId) = AddDesign(db);
        var v = NewVerification(unit.id!.Value, designId);
        ShieldingVerificationManager.Save(v);

        var snapshot = VerificationFloorplanSnapshot.FromJson(StoredSnapshot(v.Id!.Value));
        Assert.NotNull(snapshot);
        Assert.Equal(Plan("North", 4), snapshot.FloorplanData);
        AssertOwnCopy(v.Id!.Value, snapshot.FloorplanImagePath, [1, 2, 3]);
        Assert.Equal(StoredSnapshot(v.Id!.Value), ShieldingVerificationManager.Get(v.Id!.Value)!.FloorplanSnapshot);

        ChangeDesignPlan(designId, "North (moved)", 5);
        ShieldingVerificationManager.Save(ShieldingVerificationManager.Get(v.Id!.Value)!);
        Assert.Equal(Plan("North (moved)", 5), VerificationFloorplanSnapshot.FromJson(StoredSnapshot(v.Id!.Value))!.FloorplanData);
    }

    [Fact]
    public void A_signed_verification_keeps_its_snapshot_through_design_changes_and_amendments()
    {
        using var db = TestDatabase.Create();
        var (_, unit, designId) = AddDesign(db);
        var v = NewVerification(unit.id!.Value, designId);
        v.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(v);
        ShieldingVerificationManager.Sign(v.Id!.Value, "T. Physicist", "DABR", new DateTime(2026, 11, 8));
        var signedSnapshot = StoredSnapshot(v.Id!.Value);

        ChangeDesignPlan(designId, "North (moved)", 5);
        var amended = ShieldingVerificationManager.Get(v.Id!.Value)!;
        amended.Notes = "Amended note";
        amended.AmendmentReason = "Typo in the notes";
        ShieldingVerificationManager.Save(amended);

        Assert.Equal(signedSnapshot, StoredSnapshot(v.Id!.Value));
        Assert.Equal(Plan("North", 4), VerificationFloorplanSnapshot.FromJson(signedSnapshot)!.FloorplanData);
    }

    [Fact]
    public void Signing_a_verification_without_a_snapshot_stores_one_first()
    {
        using var db = TestDatabase.Create();
        var (_, unit, designId) = AddDesign(db);
        var v = NewVerification(unit.id!.Value, designId);
        v.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(v);
        Db.Execute("UPDATE ShieldingVerifications SET FloorplanSnapshot = NULL WHERE ID = $id", ("$id", v.Id));   // a row saved before WP-03e
        ChangeDesignPlan(designId, "North (today)", 6);

        ShieldingVerificationManager.Sign(v.Id!.Value, "T. Physicist", "DABR", new DateTime(2026, 11, 8));

        Assert.Equal(Plan("North (today)", 6), VerificationFloorplanSnapshot.FromJson(StoredSnapshot(v.Id!.Value))!.FloorplanData);
    }

    [AvaloniaFact]
    public void A_signed_verification_report_draws_the_same_plan_after_the_design_changes()
    {
        using var db = TestDatabase.Create();
        var (site, unit, designId) = AddDesign(db);
        var v = NewVerification(unit.id!.Value, designId);
        v.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(v);
        ShieldingVerificationManager.Sign(v.Id!.Value, "T. Physicist", "DABR", new DateTime(2026, 11, 8));

        var signed = ShieldingVerificationManager.Get(v.Id!.Value)!;
        var before = ShieldingVerificationReportService.CreateData(site, unit, ShieldingManager.GetDesign(designId)!, signed);

        // The design is approved, then revised; the approved revision is taken back to Draft and its plan changed.
        var design = ShieldingManager.GetDesign(designId)!;
        design.Status = "Approved";
        ShieldingManager.UpdateDesign(design);
        var revisionId = ShieldingManager.NewRevision(designId);
        ChangeDesignPlan(revisionId, "North (revision 2)", 7);
        ShieldingManager.ReturnToDraft(designId, "Test: change the approved plan");
        ChangeDesignPlan(designId, "North (changed)", 8);

        var after = ShieldingVerificationReportService.CreateData(site, unit, ShieldingManager.GetDesign(designId)!,
            ShieldingVerificationManager.Get(v.Id!.Value)!);

        Assert.True(before.FloorplanIsSnapshot);
        Assert.True(after.FloorplanIsSnapshot);
        Assert.Equal(before.Floorplan, after.Floorplan);
        Assert.Equal(Plan("North", 4), after.Floorplan.FloorplanData);
        AssertOwnCopy(v.Id!.Value, after.Floorplan.FloorplanImagePath, [1, 2, 3]);
    }

    [AvaloniaFact]
    public void A_verification_without_a_snapshot_draws_todays_design_and_says_so()
    {
        using var db = TestDatabase.Create();
        var (site, unit, designId) = AddDesign(db);
        var v = NewVerification(unit.id!.Value, designId);
        ShieldingVerificationManager.Save(v);
        Db.Execute("UPDATE ShieldingVerifications SET FloorplanSnapshot = NULL WHERE ID = $id", ("$id", v.Id));
        ChangeDesignPlan(designId, "North (today)", 6);

        var data = ShieldingVerificationReportService.CreateData(site, unit, ShieldingManager.GetDesign(designId)!,
            ShieldingVerificationManager.Get(v.Id!.Value)!);

        Assert.False(data.FloorplanIsSnapshot);
        Assert.Equal(Plan("North (today)", 6), data.Floorplan.FloorplanData);
        Assert.Contains(ShieldingVerificationReportService.TodaysDesignNote, ReadText(ShieldingVerificationReportService.GeneratePdf(data)));
        Assert.DoesNotContain(ShieldingVerificationReportService.TodaysDesignNote, ReadText(
            ShieldingVerificationReportService.GeneratePdf(data with { FloorplanIsSnapshot = true })));
    }

    [Fact]
    public void The_upgrade_adds_the_column_to_a_database_without_it_and_older_rows_have_no_snapshot()
    {
        using var db = TestDatabase.Create();
        var (_, unit, designId) = AddDesign(db);
        var v = NewVerification(unit.id!.Value, designId);
        ShieldingVerificationManager.Save(v);
        using (var c = db.Open())
            Olympus_2.Tests.TestSupport.TestSchema.Alter(c, "ALTER TABLE ShieldingVerifications DROP COLUMN FloorplanSnapshot");
        using (var c = db.Open())
            Assert.False(Db.HasColumn(c, "ShieldingVerifications", "FloorplanSnapshot"));

        DatabaseSchema.EnsureCreated();
        DatabaseSchema.EnsureCreated();   // a second run is harmless

        using (var c = db.Open())
            Assert.True(Db.HasColumn(c, "ShieldingVerifications", "FloorplanSnapshot"));
        var loaded = ShieldingVerificationManager.Get(v.Id!.Value)!;
        Assert.Null(loaded.FloorplanSnapshot);
        Assert.Equal("T. Physicist", loaded.Surveyor);
    }

    [AvaloniaFact]
    public void A_draft_verification_report_draws_todays_design_and_says_so()
    {
        using var db = TestDatabase.Create();
        var (site, unit, designId) = AddDesign(db);
        var v = NewVerification(unit.id!.Value, designId);
        ShieldingVerificationManager.Save(v);
        ChangeDesignPlan(designId, "North (today)", 6);

        var data = ShieldingVerificationReportService.CreateData(site, unit, ShieldingManager.GetDesign(designId)!,
            ShieldingVerificationManager.Get(v.Id!.Value)!);

        Assert.NotNull(ShieldingVerificationManager.Get(v.Id!.Value)!.FloorplanSnapshot);
        Assert.False(data.FloorplanIsSnapshot);
        Assert.Equal(Plan("North (today)", 6), data.Floorplan.FloorplanData);
        Assert.Contains(ShieldingVerificationReportService.TodaysDesignNote, ReadText(ShieldingVerificationReportService.GeneratePdf(data)));
    }
}
