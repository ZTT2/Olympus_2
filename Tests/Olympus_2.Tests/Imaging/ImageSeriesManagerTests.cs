using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;

namespace Olympus_2.Tests.Imaging;

/// <summary>Image series storage: tables, links, baselines, locks and clean-up (plan B, Task B1).</summary>
public class ImageSeriesManagerTests
{
    internal const string Acr = "ACR – Adult abdomen";

    /// <summary>A test series of <paramref name="files"/> images whose folder exists under Assets/Images.</summary>
    internal static (ImageSeries Series, List<ImageSeriesFile> Files) NewSeries(int unitId, string scanSetting = Acr,
        string? hash = null, int files = 2, int? sessionId = null, string kind = SeriesKinds.Test, bool createFolder = true)
    {
        var uid = Guid.NewGuid().ToString("N");
        var folder = $"Images/{unitId}/{uid}";
        var list = new List<ImageSeriesFile>();
        for (var i = 1; i <= files; i++)
            list.Add(new ImageSeriesFile(0, Guid.NewGuid().ToString("N"), 0, i, $"{folder}/{i:0000}.dcm", new string('a', 64), 100 + i));
        if (createFolder)
        {
            var full = Path.Combine(GlobalConfig.assetsRoot, "Images", unitId.ToString(), uid);
            Directory.CreateDirectory(full);
            foreach (var f in list) File.WriteAllBytes(Path.Combine(full, Path.GetFileName(f.RelativePath)), new byte[f.SizeBytes]);
        }
        var s = new ImageSeries
        {
            Uid = uid, UnitId = unitId, Kind = kind, ScanSetting = scanSetting, Modality = "CT", SeriesDescription = "Synthetic CT",
            AcquisitionDate = new DateTime(2026, 11, 7), Technique = new Dictionary<string, string> { ["kVp"] = "120" },
            Manufacturer = "Olympus Synthetic", Model = "Synth-1", DeviceSerial = "SYN-DEVICE", ImageCount = files,
            SizeBytes = list.Sum(f => f.SizeBytes), Folder = folder, Anonymised = true, SourceUidHash = hash ?? Guid.NewGuid().ToString("N"),
            TestSessionId = sessionId, CreatedBy = "Tester",
        };
        return (s, list);
    }

    internal static int Register(int unitId, string scanSetting = Acr, string? hash = null, int? sessionId = null,
        IReadOnlyList<string>? tests = null, string kind = SeriesKinds.Test, bool createFolder = true)
    {
        var (s, files) = NewSeries(unitId, scanSetting, hash, sessionId: sessionId, kind: kind, createFolder: createFolder);
        return ImageSeriesManager.Register(s, files, tests ?? Array.Empty<string>());
    }

    private static int Count(TestDatabase db, string table)
    {
        using var c = db.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {table}";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    [Fact]
    public void Tables_are_created_and_migration_is_idempotent()
    {
        using var db = TestDatabase.Create();
        using (var c = db.Open())
        {
            foreach (var t in new[] { "ImageSeries", "ImageSeriesFiles", "ImageSeriesTests", "ImageAnnotations" })
            {
                using var drop = c.CreateCommand();
                drop.CommandText = $"DROP TABLE {t}";
                drop.ExecuteNonQuery();
            }
        }
        DatabaseSchema.EnsureCreated();
        DatabaseSchema.EnsureCreated();
        using var check = db.Open();
        foreach (var t in new[] { "ImageSeries", "ImageSeriesFiles", "ImageSeriesTests", "ImageAnnotations" })
            Assert.True(Db.HasColumn(check, t, "Uid"), t + " has no Uid");
        Assert.True(Db.HasColumn(check, "ImageAnnotations", "ShowInReport"));
    }

    private static SavedAnnotation KeyRow(int seriesId, string? lut) =>
        SavedAnnotationMapper.KeyImage(seriesId, 0, new WindowLevel(40, 400), true,
            lut is null ? null : ColourLuts.ByName(lut));

    [Fact]
    public void A_key_image_keeps_its_colour_lut_by_name()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = Register(unit.id!.Value);
        var lut = ColourLuts.All.First(l => l.Name != ColourLuts.Grey.Name);
        ImageSeriesManager.SetKeyImage(id, 0, KeyRow(id, lut.Name));
        var key = Assert.Single(ImageSeriesManager.Annotations(id), a => a.IsKeyImage);
        Assert.Equal(lut.Name, key.Lut);
        Assert.Equal(lut.Name, ColourLuts.ByName(key.Lut).Name);
    }

    [Fact]
    public void A_grey_key_image_stores_no_colour_lut()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = Register(unit.id!.Value);
        ImageSeriesManager.SetKeyImage(id, 0, KeyRow(id, ColourLuts.Grey.Name));
        Assert.Null(Assert.Single(ImageSeriesManager.Annotations(id), a => a.IsKeyImage).Lut);
        using var c = db.Open();
        Assert.Equal(0, Db.ScalarLong(c, "SELECT COUNT(*) FROM ImageAnnotations WHERE Lut IS NOT NULL"));
    }

    [Fact]
    public void An_unknown_stored_colour_lut_name_reads_as_grey()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = Register(unit.id!.Value);
        ImageSeriesManager.SetKeyImage(id, 0, KeyRow(id, null) with { Lut = "No such palette" });
        var key = Assert.Single(ImageSeriesManager.Annotations(id), a => a.IsKeyImage);
        Assert.Same(ColourLuts.Grey, ColourLuts.ByName(key.Lut));
    }

    [Fact]
    public void Migration_adds_the_colour_lut_column_and_existing_key_images_read_as_grey()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = Register(unit.id!.Value);
        ImageSeriesManager.SetKeyImage(id, 0, KeyRow(id, null));
        using (var c = db.Open())
            Olympus_2.Tests.TestSupport.TestSchema.Alter(c, "ALTER TABLE ImageAnnotations DROP COLUMN Lut");
        using (var c = db.Open())
            Assert.False(Db.HasColumn(c, "ImageAnnotations", "Lut"));
        DatabaseSchema.EnsureCreated();
        using (var c = db.Open())
            Assert.True(Db.HasColumn(c, "ImageAnnotations", "Lut"));
        var key = Assert.Single(ImageSeriesManager.Annotations(id), a => a.IsKeyImage);
        Assert.Null(key.Lut);
        Assert.Same(ColourLuts.Grey, ColourLuts.ByName(key.Lut));
    }

    [Fact]
    public void Register_inserts_rows_files_tests_and_audit()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);
        var id = Register(unit.id!.Value, sessionId: session.Id, tests: new[] { "t1", "t2" });

        var saved = ImageSeriesManager.Get(id)!;
        Assert.Equal(Acr, saved.ScanSetting);
        Assert.Equal("Test series", saved.KindText);
        Assert.Equal("120", saved.Technique["kVp"]);
        Assert.Equal(session.Id, saved.TestSessionId);
        Assert.False(saved.FilesMissing);
        Assert.Equal(2, ImageSeriesManager.Files(id).Count);
        Assert.Equal(new[] { "t1", "t2" }, ImageSeriesManager.LinkedTests(id).OrderBy(t => t));
        Assert.Single(ImageSeriesManager.ForSession(session.Id!.Value));
        var audit = AuditTrail.For("ImageSeries", id.ToString());
        Assert.Contains(audit, a => a.Action == AuditTrail.Created && a.Field == "ScanSetting" && a.NewValue == Acr);
        Assert.Contains(audit, a => a.Action == AuditTrail.Created && a.Field == "ImageCount" && a.NewValue == "2");
    }

    [Fact]
    public void Setting_a_baseline_closes_the_previous_one()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var first = Register(u);
        var second = Register(u);
        var other = Register(u, scanSetting: "Daily water");
        ImageSeriesManager.SetBaseline(first, new DateTime(2025, 1, 1));
        ImageSeriesManager.SetBaseline(other, new DateTime(2025, 1, 1));
        ImageSeriesManager.SetBaseline(second, new DateTime(2026, 1, 1));

        Assert.Equal(second, ImageSeriesManager.BaselineFor(u, Acr)!.Id);
        var old = ImageSeriesManager.Get(first)!;
        Assert.False(old.IsBaseline);
        Assert.Equal(new DateTime(2026, 1, 1), old.BaselineUntil);
        Assert.True(ImageSeriesManager.Get(other)!.IsBaseline);   // another scan setting is untouched
        Assert.Contains(AuditTrail.For("ImageSeries", first.ToString()), a => a.Field == "Baseline" && a.NewValue == "No");
    }

    [Fact]
    public void Baseline_history_keeps_every_baseline()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var u = unit.id!.Value;
        var ids = Enumerable.Range(0, 3).Select(_ => Register(u)).ToList();
        for (var i = 0; i < 3; i++) ImageSeriesManager.SetBaseline(ids[i], new DateTime(2024 + i, 1, 1));
        var history = ImageSeriesManager.BaselineHistory(u, Acr);
        Assert.Equal(new[] { ids[2], ids[1], ids[0] }, history.Select(h => h.Id));
        Assert.Single(history, h => h.IsBaseline);
    }

    [Fact]
    public void Signed_session_links_need_an_amendment_reason()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        var id = Register(unit.id!.Value);

        var e = Assert.Throws<InvalidOperationException>(() => ImageSeriesManager.LinkSession(id, session.Id, new[] { "t1" }, null));
        Assert.Equal("This test is signed. Enter an amendment reason to change its images.", e.Message);
        Assert.Null(ImageSeriesManager.Get(id)!.TestSessionId);

        ImageSeriesManager.LinkSession(id, session.Id, new[] { "t1" }, "Phantom images added after signing");
        Assert.Equal(session.Id, ImageSeriesManager.Get(id)!.TestSessionId);
        Assert.Contains(AuditTrail.For("ImageSeries", id.ToString()), a => a.Action == AuditTrail.Amended && a.Field == "Images");

        // Unlinking from the signed test needs a reason too.
        Assert.Throws<InvalidOperationException>(() => ImageSeriesManager.LinkSession(id, null, Array.Empty<string>(), " "));
        // And a save straight into a signed test is refused without one.
        var (s, files) = NewSeries(unit.id!.Value, sessionId: session.Id);
        Assert.Throws<InvalidOperationException>(() => ImageSeriesManager.Register(s, files, Array.Empty<string>()));
    }

    [Fact]
    public void Series_linked_to_a_signed_test_cannot_be_deleted()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var id = Register(unit.id!.Value, sessionId: session.Id);
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        var e = Assert.Throws<InvalidOperationException>(() => ImageSeriesManager.Delete(id));
        Assert.Equal("Images linked to a signed test can't be deleted.", e.Message);
        Assert.NotNull(ImageSeriesManager.Get(id));
    }

    [Fact]
    public void Deleting_a_draft_session_unlinks_and_keeps_series()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);
        var id = Register(unit.id!.Value, sessionId: session.Id, tests: new[] { "t1" });
        TestManager.DeleteSession(session.Id!.Value);
        var kept = ImageSeriesManager.Get(id)!;
        Assert.Null(kept.TestSessionId);
        Assert.Empty(ImageSeriesManager.LinkedTests(id));
        Assert.Contains(AuditTrail.For("ImageSeries", id.ToString()), a => a.Field == "TestSession");
    }

    [Fact]
    public void Deleting_a_unit_deletes_its_series_rows_and_folders()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var keep = TestingTestData.AddUnit(site.SiteID!.Value, Modalities.XRayRoom, "Siemens", "Ysio", "SN-KEEP", null);
        var u = unit.id!.Value;
        var id = Register(u);
        ImageSeriesManager.SaveAnnotations(id, 0, new[] { new SavedAnnotation(0, "", id, 0, "Ellipse", "{}", "ROI", null, null, false) });
        var kept = Register(keep.id!.Value);
        var folder = Path.Combine(GlobalConfig.assetsRoot, "Images", u.ToString());
        Assert.True(Directory.Exists(folder));

        EquipmentManager.DeleteUnit(u);

        Assert.Null(ImageSeriesManager.Get(id));
        Assert.False(Directory.Exists(folder));
        Assert.Equal(1, Count(db, "ImageSeries"));
        Assert.Equal(2, Count(db, "ImageSeriesFiles"));
        Assert.Equal(0, Count(db, "ImageAnnotations"));
        Assert.NotNull(ImageSeriesManager.Get(kept));
    }

    [Fact]
    public void Duplicate_source_hash_is_found_per_unit()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var other = TestingTestData.AddUnit(site.SiteID!.Value, Modalities.XRayRoom, "Siemens", "Ysio", "SN-2", null);
        var id = Register(unit.id!.Value, hash: "abc");
        Assert.Equal(id, ImageSeriesManager.FindBySourceHash(unit.id!.Value, "abc")!.Id);
        Assert.Null(ImageSeriesManager.FindBySourceHash(other.id!.Value, "abc"));
        Assert.Null(ImageSeriesManager.FindBySourceHash(unit.id!.Value, "def"));
    }

    [Fact]
    public void Annotations_round_trip_per_slice()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = Register(unit.id!.Value);
        ImageSeriesManager.SaveAnnotations(id, 3, new[] { new SavedAnnotation(0, "", id, 3, "Ellipse", "{\"p\":[1,2,3,4]}", "Water", 40, 400, false) });
        ImageSeriesManager.SetKeyImage(id, 3, new SavedAnnotation(0, "", id, 3, "KeyImage", "{}", "", 0, 100, true));
        ImageSeriesManager.SaveAnnotations(id, 5, new[] { new SavedAnnotation(0, "", id, 5, "Distance", "{}", "", null, null, false) });
        // Saving slice 3 again replaces only slice 3's measurements; its key image stays until it is cleared.
        ImageSeriesManager.SaveAnnotations(id, 3, new[] { new SavedAnnotation(0, "", id, 3, "Ellipse", "{\"p\":[1,2,3,5]}", "Water", 40, 400, false) });
        Assert.Single(ImageSeriesManager.Annotations(id), a => a.SliceIndex == 3 && a.IsKeyImage);
        ImageSeriesManager.SetKeyImage(id, 3, null);

        var all = ImageSeriesManager.Annotations(id);
        Assert.Equal(2, all.Count);
        var roi = all.Single(a => a.SliceIndex == 3);
        Assert.Equal("{\"p\":[1,2,3,5]}", roi.GeometryJson);
        Assert.Equal(40, roi.WindowCentre);
        Assert.False(string.IsNullOrEmpty(roi.Uid));
        Assert.Single(all, a => a.SliceIndex == 5);
        // Key-image changes are audited; measurements are not.
        var audit = AuditTrail.For("ImageSeries", id.ToString()).Where(a => a.Field == "KeyImage").ToList();
        Assert.Equal(2, audit.Count);
    }

    [Fact]
    public void Missing_folder_is_flagged_not_thrown()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = Register(unit.id!.Value, createFolder: false);
        var s = ImageSeriesManager.Get(id)!;
        Assert.True(s.FilesMissing);
        Assert.True(ImageSeriesManager.ForUnit(unit.id!.Value).Single().FilesMissing);
    }


    [Fact]
    public void An_artifact_series_cannot_be_registered_as_a_baseline_and_closes_nothing()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var unitId = unit.id!.Value;
        var baseline = Register(unitId);
        ImageSeriesManager.SetBaseline(baseline, DateTime.UtcNow);
        var (artifact, files) = NewSeries(unitId, kind: SeriesKinds.Artifact);

        var refused = Assert.Throws<InvalidOperationException>(() => ImageSeriesManager.Register(artifact with { IsBaseline = true }, files, Array.Empty<string>()));

        Assert.Equal(ImageSeriesManager.OnlyTestSeriesBaseline, refused.Message);
        Assert.True(ImageSeriesManager.Get(baseline)!.IsBaseline);
        Assert.Equal(1, Count(db, "ImageSeries"));
    }
}
