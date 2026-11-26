using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using SkiaSharp;
using static Olympus_2.Tests.Integration.ShieldingVerificationFloorplanSnapshotTests;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// The floorplan snapshot owns its images (D125): the drawing, imported drawing and inserted images are copied into the
/// verification's own folder (inside Assets, so backups carry them), re-copied on each unsigned save, and never touched
/// once it is signed.
/// </summary>
public class ShieldingVerificationSnapshotFilesTests
{
    private static byte[] Png(SKColor colour)
    {
        using var bitmap = new SKBitmap(64, 64);
        bitmap.Erase(colour);
        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private sealed record Seeded(Sites Site, Units Unit, int DesignId, string Image, string Underlay, string Item);

    private static Seeded Seed(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit();
        var blue = Png(SKColors.Blue);
        var image = AssetFile("floorplan", blue);
        var underlay = AssetFile("underlay", blue);
        var item = AssetFile("item", blue);
        var plan = new FloorplanModel { UnderlayPath = underlay, UnderlayWidth = 8 };
        plan.Walls.Add(new FloorplanWall { Id = "w1", Name = "North", X1 = 0, Y1 = 0, X2 = 4, Y2 = 0 });
        plan.Items.Add(new FloorplanItem { Kind = FloorplanSymbols.Image, ImagePath = item, X = 1, Y = 1 });
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Revision = 1, Status = "Draft", DesignType = ShieldingOptions.DesignTypes[0],
            FloorplanData = plan.ToJson(), FloorplanImagePath = image,
            Barriers = { new ShieldingBarrier { Name = "North", WallId = "w1", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        return new Seeded(site, unit, id, image, underlay, item);
    }

    private static ShieldingVerification Verification(Seeded s) => new()
    {
        DesignId = s.DesignId, UnitId = s.Unit.id!.Value, Date = new DateTime(2026, 11, 7), Surveyor = "T. Physicist",
        Barriers = ShieldingVerificationManager.BarriersFromDesign(ShieldingManager.GetDesign(s.DesignId)!),
        Points = { new ShieldingVerificationPoint { BarrierKey = "w1", Label = "N1", X = 2, Y = 0, OpenReading = 100, ShieldedReading = 1 } }
    };

    private static VerificationFloorplanSnapshot Snapshot(int id) =>
        VerificationFloorplanSnapshot.FromJson(ShieldingVerificationManager.Get(id)!.FloorplanSnapshot)!;

    private static IEnumerable<string?> Paths(VerificationFloorplanSnapshot snapshot)
    {
        var plan = FloorplanModel.FromJson(snapshot.FloorplanData);
        return new[] { snapshot.FloorplanImagePath, plan.UnderlayPath }.Concat(plan.Items.Select(i => i.ImagePath));
    }

    [AvaloniaFact]
    public void Replacing_the_designs_drawing_after_signing_leaves_the_signed_report_unchanged()
    {
        using var db = TestDatabase.Create();
        var s = Seed(db);
        var v = Verification(s);
        v.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(v);
        ShieldingVerificationManager.Sign(v.Id!.Value, "T. Physicist", "DABR", new DateTime(2026, 11, 8));
        var signed = ShieldingVerificationManager.Get(v.Id!.Value)!;
        var before = ShieldingVerificationReportService.CreateData(s.Site, s.Unit, ShieldingManager.GetDesign(s.DesignId)!, signed);

        // The design's drawing files are replaced under the same names, as the design editor saves them.
        var red = Png(SKColors.Red);
        foreach (var path in new[] { s.Image, s.Underlay, s.Item }) File.WriteAllBytes(GlobalConfig.ResolveAssetPath(path)!, red);

        var after = ShieldingVerificationReportService.CreateData(s.Site, s.Unit, ShieldingManager.GetDesign(s.DesignId)!,
            ShieldingVerificationManager.Get(v.Id!.Value)!);
        Assert.NotNull(before.FloorplanImage);
        Assert.Equal(before.FloorplanImage, after.FloorplanImage);
        foreach (var path in Paths(after.Floorplan)) AssertOwnCopy(v.Id!.Value, path, Png(SKColors.Blue));
    }

    [Fact]
    public void An_unsigned_save_copies_the_images_again_and_removes_the_previous_copies()
    {
        using var db = TestDatabase.Create();
        var s = Seed(db);
        var v = Verification(s);
        ShieldingVerificationManager.Save(v);
        var first = Paths(Snapshot(v.Id!.Value)).ToList();
        Assert.All(first, p => AssertOwnCopy(v.Id!.Value, p, Png(SKColors.Blue)));
        Assert.DoesNotContain(s.Image, first);

        ShieldingVerificationManager.Save(ShieldingVerificationManager.Get(v.Id!.Value)!);
        var second = Paths(Snapshot(v.Id!.Value)).ToList();
        Assert.All(second, p => AssertOwnCopy(v.Id!.Value, p, Png(SKColors.Blue)));
        Assert.All(first, p => Assert.False(File.Exists(Path.Combine(GlobalConfig.assetsRoot, p!))));
        Assert.True(File.Exists(GlobalConfig.ResolveAssetPath(s.Image)));   // the design's own files stay
    }

    [Fact]
    public void A_signed_verifications_copies_are_never_touched_and_an_unsigned_ones_go_with_it()
    {
        using var db = TestDatabase.Create();
        var s = Seed(db);
        var signed = Verification(s);
        signed.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(signed);
        ShieldingVerificationManager.Sign(signed.Id!.Value, "T. Physicist", "DABR", new DateTime(2026, 11, 8));
        var signedCopies = Paths(Snapshot(signed.Id!.Value)).ToList();

        var amended = ShieldingVerificationManager.Get(signed.Id!.Value)!;
        amended.Notes = "Amended";
        amended.AmendmentReason = "Typo";
        ShieldingVerificationManager.Save(amended);
        Assert.Equal(signedCopies, Paths(Snapshot(signed.Id!.Value)));
        Assert.All(signedCopies, p => AssertOwnCopy(signed.Id!.Value, p, Png(SKColors.Blue)));

        var draft = Verification(s);
        ShieldingVerificationManager.Save(draft);
        var draftFolder = VerificationPhotoStore.FolderFor(draft.Id!.Value);
        Assert.True(Directory.Exists(draftFolder));
        ShieldingVerificationManager.Delete(draft.Id!.Value);
        Assert.False(Directory.Exists(draftFolder));
        Assert.All(signedCopies, p => AssertOwnCopy(signed.Id!.Value, p, Png(SKColors.Blue)));
    }

    private static List<string> SnapshotFolders() => Directory.Exists(VerificationPhotoStore.Root)
        ? Directory.GetDirectories(VerificationPhotoStore.Root, VerificationFloorplanFiles.FolderPrefix + "*", SearchOption.AllDirectories).ToList()
        : [];

    [Fact]
    public void A_save_that_fails_after_copying_leaves_no_copies_behind()
    {
        using var db = TestDatabase.Create();
        var s = Seed(db);
        var saved = Verification(s);
        ShieldingVerificationManager.Save(saved);
        var before = SnapshotFolders();
        Assert.Single(before);

        // Injected failure after the snapshot is copied: the barrier rows are written after it, in the same transaction.
        Db.Execute("CREATE TRIGGER test_fail_barriers BEFORE INSERT ON ShieldingVerificationBarriers BEGIN SELECT RAISE(ABORT, 'injected failure'); END");
        Assert.ThrowsAny<Exception>(() => ShieldingVerificationManager.Save(Verification(s)));                          // create
        Assert.ThrowsAny<Exception>(() => ShieldingVerificationManager.Save(ShieldingVerificationManager.Get(saved.Id!.Value)!));   // update
        Assert.Equal(before, SnapshotFolders());
        Assert.All(Paths(Snapshot(saved.Id!.Value)), p => AssertOwnCopy(saved.Id!.Value, p, Png(SKColors.Blue)));
    }

    [Fact]
    public void A_sign_that_fails_after_copying_leaves_no_copies_behind()
    {
        using var db = TestDatabase.Create();
        var s = Seed(db);
        var v = Verification(s);
        v.Status = VerificationStatuses.Complete;
        ShieldingVerificationManager.Save(v);
        Db.Execute("UPDATE ShieldingVerifications SET FloorplanSnapshot = NULL WHERE ID = $id", ("$id", v.Id));   // saved before snapshots
        VerificationFloorplanFiles.RemoveOthers(v.Id!.Value, null);
        Assert.Empty(SnapshotFolders());

        Db.Execute("CREATE TRIGGER test_fail_sign BEFORE INSERT ON AuditLog WHEN NEW.Action = 'Signed' BEGIN SELECT RAISE(ABORT, 'injected failure'); END");
        Assert.ThrowsAny<Exception>(() => ShieldingVerificationManager.Sign(v.Id!.Value, "T. Physicist", "DABR", DateTime.Today));

        Assert.Empty(SnapshotFolders());
        Assert.Null(ShieldingVerificationManager.Get(v.Id!.Value)!.FloorplanSnapshot);
    }
}
