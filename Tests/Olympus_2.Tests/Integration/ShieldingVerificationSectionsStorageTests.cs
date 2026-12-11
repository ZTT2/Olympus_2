using Microsoft.Data.Sqlite;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>Phase 8 storage: inspection items, voids, photos (with their files), void follow-ups and migration.</summary>
public class ShieldingVerificationSectionsStorageTests
{
    private static (int UnitId, ShieldingDesign Design) AddDesign(TestDatabase db, string serial = "SN-1", string site = "Test Hospital",
        string? method = null)
    {
        var (_, unit) = db.AddSiteAndUnit(site, serial);
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            // In Review, not Approved: an approved design can't be deleted, alone or with its unit (D127).
            UnitID = unit.id, Name = "Rad Room", Status = "In Review", DesignType = ShieldingOptions.DesignTypes[0], CalculationMethod = method,
            Barriers =
            {
                new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in" },
                new ShieldingBarrier { Name = "Floor", Material = "Concrete", Thickness = "6 in" }
            }
        });
        return (unit.id!.Value, ShieldingManager.GetDesign(id)!);
    }

    private static ShieldingVerification NewVerification(int unitId, ShieldingDesign design)
    {
        var v = new ShieldingVerification
        {
            DesignId = design.DesignID!.Value, UnitId = unitId, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
            SourceNuclide = "Cs-137", SourceActivity = 10, SourceActivityUnit = ActivityUnits.MicroCurie, SourceReferenceDate = new DateTime(2020, 1, 1),
            ReadingUnit = ReadingUnits.MicroSievertPerHour, Background = 0.1,
            Barriers = ShieldingVerificationManager.BarriersFromDesign(design)
        };
        v.Points.Add(new ShieldingVerificationPoint { BarrierKey = "w1", Label = "N1", X = 1, Y = 2, OpenReading = 100, ShieldedReading = 1 });
        return v;
    }

    private static string PhotoFile(string name = "photo.png")
    {
        var path = Path.Combine(TestEnvironment.Root, $"{Guid.NewGuid():N}-{name}");
        File.WriteAllBytes(path, new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 });
        return path;
    }

    private static void ResetPhotos()
    {
        if (Directory.Exists(VerificationPhotoStore.Root)) Directory.Delete(VerificationPhotoStore.Root, recursive: true);
    }

    [Fact]
    public void Sections_inspection_items_voids_and_photos_round_trip()
    {
        using var db = TestDatabase.Create();
        ResetPhotos();
        var (unitId, design) = AddDesign(db);
        var v = NewVerification(unitId, design);
        var north = v.Barriers[0];
        north.InspectionStage = InspectionStages.BeforeDrywall;
        north.VoidTestResult = VoidTestResults.Pass;
        north.VoidTestMethod = VoidTestMethods.CheckSourceScan;
        north.VoidTestCoverage = VoidTestCoverages.Full;
        north.VoidBaseline = 1.5;
        north.VoidThresholdFactor = 2.5;
        north.Notes = "Lead-lined gypsum";
        v.InspectionItems.Add(new ShieldingInspectionItem { BarrierKey = "w1", ItemCode = InspectionItems.Seams, Result = InspectionItemResults.Pass });
        v.InspectionItems.Add(new ShieldingInspectionItem { BarrierKey = "w1", ItemCode = InspectionItems.Frames });   // empty: not stored
        v.Voids.Add(new ShieldingVoid
        {
            BarrierKey = "w1", X = 1.2, Y = 2, HeightAboveFloor = 1.1, Description = "Gap at seam", Reading = 12, ApproximateSize = "5 × 20 mm"
        });
        var pointKey = v.Points[0].PointKey;
        var voidKey = v.Voids[0].VoidKey;
        v.Photos.Add(new ShieldingVerificationPhoto
        {
            OwnerKind = PhotoOwnerKinds.Void, BarrierKey = "w1", OwnerKey = voidKey,
            FilePath = VerificationPhotoStore.Import(PhotoFile(), null, "editor-1"), Caption = "Seam"
        });
        v.Photos.Add(new ShieldingVerificationPhoto
        {
            OwnerKind = PhotoOwnerKinds.Point, BarrierKey = "w1", OwnerKey = pointKey,
            FilePath = VerificationPhotoStore.Import(PhotoFile(), null, "editor-1")
        });
        ShieldingVerificationCalculator.Evaluate(v, design);
        ShieldingVerificationManager.Save(v);

        var loaded = ShieldingVerificationManager.Get(v.Id!.Value)!;
        var b = loaded.Barriers[0];
        Assert.Equal(InspectionStages.BeforeDrywall, b.InspectionStage);
        Assert.Equal(2.1, b.InspectionHeight);
        Assert.False(b.InspectionFullHeight);
        Assert.Equal(VoidTestResults.Pass, b.VoidTestResult);
        Assert.Equal(VoidTestCoverages.Full, b.VoidTestCoverage);
        Assert.Equal(1.5, b.VoidBaseline);
        Assert.Equal(2.5, b.VoidThresholdFactor);
        Assert.Equal(VerificationResults.Fail, b.Result);                            // the void fails it
        Assert.Equal(VerificationResults.Pass, b.ThicknessResult);
        Assert.Equal(VerificationResults.Incomplete, b.InspectionResult);
        Assert.Equal("Lead-lined gypsum", b.Notes);

        var item = Assert.Single(loaded.InspectionItems);
        Assert.Equal("Seams overlapped", item.ItemName);
        var gap = Assert.Single(loaded.Voids);
        Assert.Equal(voidKey, gap.VoidKey);
        Assert.Equal(12, gap.Reading);
        Assert.Equal("5 × 20 mm", gap.ApproximateSize);
        Assert.Equal(pointKey, loaded.Points[0].PointKey);                            // stable across saves

        Assert.Equal(2, loaded.Photos.Count);
        Assert.Equal("Seam", loaded.PhotosFor(PhotoOwnerKinds.Void, "w1", voidKey).Single().Caption);
        foreach (var photo in loaded.Photos)
        {
            Assert.StartsWith($"Shielding/Verifications/{v.Id}/", photo.FilePath);   // moved out of staging, portable
            Assert.True(File.Exists(VerificationPhotoStore.Resolve(photo)));
        }
    }

    [Fact]
    public void Removed_photos_are_deleted_on_an_unsigned_save_and_kept_after_signing()
    {
        using var db = TestDatabase.Create();
        ResetPhotos();
        var (unitId, design) = AddDesign(db);
        var v = NewVerification(unitId, design);
        ShieldingVerificationManager.Save(v);
        var id = v.Id!.Value;
        v.Photos.Add(new ShieldingVerificationPhoto { FilePath = VerificationPhotoStore.Import(PhotoFile(), id, "x") });
        v.Photos.Add(new ShieldingVerificationPhoto { FilePath = VerificationPhotoStore.Import(PhotoFile(), id, "x") });
        ShieldingVerificationManager.Save(v);
        var removed = VerificationPhotoStore.Resolve(v.Photos[0])!;

        v.Photos.RemoveAt(0);
        ShieldingVerificationManager.Save(v);
        Assert.False(File.Exists(removed));
        Assert.Single(Directory.GetFiles(VerificationPhotoStore.FolderFor(id)));

        v.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(v);
        ShieldingVerificationManager.Sign(id, "T. Physicist", null, DateTime.Today);
        var signed = ShieldingVerificationManager.Get(id)!;
        var kept = VerificationPhotoStore.Resolve(signed.Photos[0])!;
        signed.Photos.Clear();
        signed.Voids.Add(new ShieldingVoid { BarrierKey = "w1" });
        Assert.Throws<InvalidOperationException>(() => ShieldingVerificationManager.Save(signed));   // signed: needs a reason
        signed.AmendmentReason = "Photo was of the wrong room";
        ShieldingVerificationManager.Save(signed);
        Assert.True(File.Exists(kept));                                               // evidence of version 1 kept
        Assert.Contains(AuditTrail.For(ShieldingVerificationManager.Entity, id.ToString()), e => e.Field == "Voids" && e.NewValue == "1");
        Assert.Contains(AuditTrail.For(ShieldingVerificationManager.Entity, id.ToString()), e => e.Field == "Photos" && e.NewValue == "0");
    }

    [Fact]
    public void Deleting_a_verification_design_or_unit_removes_its_photo_folder()
    {
        using var db = TestDatabase.Create();
        ResetPhotos();
        var (unitA, designA) = AddDesign(db, "SN-A", "Site A");
        var (unitB, designB) = AddDesign(db, "SN-B", "Site B");
        var ids = new List<int>();
        foreach (var (unit, design) in new[] { (unitA, designA), (unitA, designA), (unitB, designB) })
        {
            var v = NewVerification(unit, design);
            v.Photos.Add(new ShieldingVerificationPhoto { FilePath = VerificationPhotoStore.Import(PhotoFile(), null, $"s{ids.Count}") });
            ShieldingVerificationManager.Save(v);
            Assert.True(Directory.Exists(VerificationPhotoStore.FolderFor(v.Id!.Value)));
            ids.Add(v.Id!.Value);
        }

        ShieldingVerificationManager.Delete(ids[0]);
        Assert.False(Directory.Exists(VerificationPhotoStore.FolderFor(ids[0])));
        ShieldingManager.DeleteDesign(designA.DesignID);
        Assert.False(Directory.Exists(VerificationPhotoStore.FolderFor(ids[1])));
        EquipmentManager.DeleteUnit(unitB);
        Assert.False(Directory.Exists(VerificationPhotoStore.FolderFor(ids[2])));
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT (SELECT COUNT(*) FROM ShieldingVerificationPhotos) + (SELECT COUNT(*) FROM ShieldingVoids) + (SELECT COUNT(*) FROM ShieldingInspectionItems)";
        Assert.Equal(0L, (long)cmd.ExecuteScalar()!);
    }

    [Fact]
    public void Staged_photos_of_a_discarded_editor_are_removed()
    {
        ResetPhotos();
        var stored = VerificationPhotoStore.Import(PhotoFile(), null, "discarded");
        Assert.True(File.Exists(GlobalConfig.ResolveAssetPath(stored)));
        VerificationPhotoStore.DeleteStaging("discarded");
        Assert.False(Directory.Exists(VerificationPhotoStore.StagingFolder("discarded")));
        Assert.Throws<InvalidOperationException>(() => VerificationPhotoStore.Import(PhotoFile("notes.txt"), null, "x"));
    }

    [Fact]
    public void Every_void_opens_a_follow_up_and_a_void_alone_does_not_open_a_barrier_follow_up()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var v = NewVerification(unitId, design);
        v.Voids.Add(new ShieldingVoid { BarrierKey = "w1", Description = "Gap" });
        v.Voids.Add(new ShieldingVoid { BarrierKey = "w1", Label = "Outlet" });
        ShieldingVerificationCalculator.Evaluate(v, design);
        ShieldingVerificationManager.Save(v);
        Assert.Empty(TestIssues.Get(unitId));                                         // drafts open none

        v.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(v);
        ShieldingVerificationManager.Save(v);                                        // once per void
        var issues = TestIssues.Get(unitId);
        Assert.Equal(2, issues.Count);
        Assert.Contains(issues, i => i.TestName == "Shielding verification · North · void V1");
        Assert.Contains(issues, i => i.TestName == "Shielding verification · North · void Outlet");
        Assert.DoesNotContain(issues, i => i.TestName == "Shielding verification · North");

        v.Points[0].ShieldedReading = 90;                                             // thickness fails too
        ShieldingVerificationCalculator.Evaluate(v, design);
        ShieldingVerificationManager.Save(v);
        Assert.Contains(TestIssues.Get(unitId), i => i.TestName.StartsWith("Shielding verification · North · short", StringComparison.Ordinal));
    }

    [Fact]
    public void New_barriers_default_the_inspection_height_by_room()
    {
        using var db = TestDatabase.Create();
        var (_, rad) = AddDesign(db, "SN-R", "Site R");
        var (_, nm) = AddDesign(db, "SN-N", "Site N", ShieldingOptions.MethodNuclearMedicine);
        Assert.All(ShieldingVerificationManager.BarriersFromDesign(rad), b => Assert.Equal(2.1, b.InspectionHeight));
        Assert.All(ShieldingVerificationManager.BarriersFromDesign(nm), b => Assert.True(b.InspectionFullHeight));
        Assert.All(ShieldingVerificationManager.BarriersFromDesign(rad, nuclearMedicine: true), b => Assert.True(b.InspectionFullHeight));
    }

    [Fact]
    public void Invalid_section_values_are_refused()
    {
        using var db = TestDatabase.Create();
        var (unitId, design) = AddDesign(db);
        var badItem = NewVerification(unitId, design);
        badItem.InspectionItems.Add(new ShieldingInspectionItem { BarrierKey = "w1", ItemCode = "paint", Result = "Pass" });
        Assert.Throws<ArgumentException>(() => ShieldingVerificationManager.Save(badItem));

        var badFactor = NewVerification(unitId, design);
        badFactor.Barriers[0].VoidThresholdFactor = 0.5;
        Assert.Throws<ArgumentException>(() => ShieldingVerificationManager.Save(badFactor));

        var orphanVoid = NewVerification(unitId, design);
        orphanVoid.Voids.Add(new ShieldingVoid());
        Assert.Throws<ArgumentException>(() => ShieldingVerificationManager.Save(orphanVoid));
    }

    [Fact]
    public void Phase_7_databases_get_the_section_columns_and_tables()
    {
        var path = Path.Combine(TestEnvironment.Root, $"phase7_{Guid.NewGuid():N}.db");
        var previous = GlobalConfig.dbLocation_test;
        GlobalConfig.dbLocation_test = path;
        try
        {
            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = """
                                  CREATE TABLE ShieldingVerificationBarriers (ID INTEGER PRIMARY KEY AUTOINCREMENT, VerificationID INTEGER NOT NULL,
                                      BarrierKey TEXT NOT NULL, BarrierName TEXT, Material TEXT, SpecifiedThickness TEXT, RequiredLeadEquivalent REAL,
                                      Result TEXT, ResultReason TEXT, Notes TEXT);
                                  CREATE TABLE ShieldingVerificationPoints (ID INTEGER PRIMARY KEY AUTOINCREMENT, VerificationID INTEGER NOT NULL,
                                      BarrierKey TEXT NOT NULL, Label TEXT);
                                  INSERT INTO ShieldingVerificationBarriers (VerificationID, BarrierKey) VALUES (1, 'w1');
                                  """;
                cmd.ExecuteNonQuery();
            }

            ShieldingVerificationManager.CreateTables();
            ShieldingVerificationManager.CreateTables();                               // idempotent

            using (var c = new SqliteConnection(GlobalConfig.ConnectionString))
            {
                c.Open();
                foreach (var (column, _) in ShieldingVerificationManager.BarrierSectionColumns)
                    Assert.True(Db.HasColumn(c, "ShieldingVerificationBarriers", column), column);
                Assert.True(Db.HasColumn(c, "ShieldingVerificationPoints", "PointKey"));
                Assert.True(Db.HasColumn(c, "ShieldingInspectionItems", "ItemCode"));
                Assert.True(Db.HasColumn(c, "ShieldingVoids", "VoidKey"));
                Assert.True(Db.HasColumn(c, "ShieldingVerificationPhotos", "FilePath"));
                using var cmd = c.CreateCommand();
                cmd.CommandText = "SELECT InspectionStage FROM ShieldingVerificationBarriers";
                Assert.Equal(DBNull.Value, cmd.ExecuteScalar());                       // existing rows: new columns null
            }
        }
        finally
        {
            GlobalConfig.dbLocation_test = previous;
            SqliteConnection.ClearAllPools();
        }
    }
}
