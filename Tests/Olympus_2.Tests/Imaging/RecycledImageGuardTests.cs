using Avalonia.Headless.XUnit;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Imaging;

/// <summary>The recycled image guard (B4.13): fingerprints, matches against earlier records, the note, and the check before signing.</summary>
public class RecycledImageGuardTests
{
    public RecycledImageGuardTests() => TestEnvironment.UseInvariantNumbers();

    private static string Hash(char c) => new(c, 64);

    /// <summary>Registers a series whose files carry the given fingerprints (a known answer, no DICOM files).</summary>
    private static int Register(int unitId, string px, string sop, int? session = null, DateTime? acquired = null, string scan = "ACR – Head",
        string kind = SeriesKinds.Test, int files = 2)
    {
        var (s, list) = ImageSeriesManagerTests.NewSeries(unitId, scan, files: files, sessionId: session, kind: kind, createFolder: false);
        if (acquired is { } a) s = s with { AcquisitionDate = a };
        list = list.Select((f, i) => f with { PixelSha256 = px + i, SopUidHash = sop + i }).ToList();
        return ImageSeriesManager.Register(s, list, Array.Empty<string>());
    }

    private static IReadOnlyList<ImageFingerprint> Prints(string px, string sop, int files = 2) =>
        Enumerable.Range(0, files).Select(i => new ImageFingerprint(px + i, sop + i)).ToList();

    [Fact]
    public void Fingerprint_is_the_pixel_hash_and_the_hashed_sop_uid()
    {
        var a = SyntheticDicom.CtSlice(size: 16);
        var b = SyntheticDicom.CtSlice(size: 16);
        var other = SyntheticDicom.CtSlice(size: 16, hu: (_, _) => 50);
        var pa = ImageFingerprint.Of(a);
        var pb = ImageFingerprint.Of(b);

        Assert.Equal(pa.PixelSha256, pb.PixelSha256);   // same pixels, another instance
        Assert.NotEqual(pa.SopUidHash, pb.SopUidHash);
        Assert.NotEqual(pa.PixelSha256, ImageFingerprint.Of(other).PixelSha256);
        Assert.Equal(ImageFingerprint.HashUid(a.GetString(DicomTag.SOPInstanceUID)), pa.SopUidHash);
        Assert.DoesNotContain(a.GetString(DicomTag.SOPInstanceUID), pa.SopUidHash);
        Assert.True(new ImageFingerprint(null, null).IsEmpty);
        Assert.Null(ImageFingerprint.HashUid(" "));
    }

    [Fact]
    public void Same_pixels_in_an_earlier_test_of_this_unit_are_found_with_the_record()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var earlier = TestingTestData.CompleteSession(unit, new DateTime(2026, 5, 1));
        var now = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);
        var id = Register(unit.id!.Value, Hash('a'), Hash('b'), earlier.Id, new DateTime(2026, 5, 1));

        var found = RecycledImageGuard.Check(Prints(Hash('a'), Hash('c')), unit.id!.Value, now.Id, new DateTime(2026, 11, 7), new DateTime(2026, 11, 7));

        var f = Assert.Single(found);
        Assert.Equal(RecycleKind.SamePixels, f.Kind);
        Assert.Equal(id, f.OtherSeriesId);
        Assert.Equal(unit.id, f.OtherUnitId);
        Assert.Contains("All images have exactly the same pixels", f.Text);
        Assert.Contains("earlier test of 2026-05-01 of this unit", f.Text);
    }

    [Fact]
    public void A_reused_sop_uid_alone_is_found_and_so_is_another_unit_and_another_site()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit("North", "SN-1");
        EquipmentManager.AddUnit(new Units { SiteID = unit.SiteID, Modality = Modalities.XRayRoom, Make = "GE", Model = "Definium", SerialNumber = "SN-2", Room = "4" });
        var sameSite = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-2");
        var (_, elsewhere) = db.AddSiteAndUnit("South", "SN-3");
        Register(sameSite.id!.Value, Hash('1'), Hash('e'), scan: "Weekly");
        Register(elsewhere.id!.Value, Hash('2'), Hash('e'), scan: "Annual");

        var found = RecycledImageGuard.Check(Prints(Hash('9'), Hash('e')), unit.id!.Value, null, null, null);

        Assert.Equal(2, found.Count);
        Assert.All(found, f => Assert.Equal(RecycleKind.SameSopUid, f.Kind));
        Assert.Contains(found, f => f.Text.Contains("another unit at this site"));
        Assert.Contains(found, f => f.Text.Contains("another site (South"));
    }

    [Fact]
    public void Different_images_and_series_without_fingerprints_are_silent()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        Register(unit.id!.Value, Hash('a'), Hash('b'));
        ImageSeriesManagerTests.Register(unit.id!.Value);   // saved before the guard: no fingerprints

        Assert.Empty(RecycledImageGuard.Check(Prints(Hash('x'), Hash('y')), unit.id!.Value, null, null, null));
        Assert.Empty(RecycledImageGuard.Check(new[] { new ImageFingerprint(null, null) }, unit.id!.Value, null, null, null));
    }

    [Fact]
    public void A_series_acquired_before_the_test_date_is_flagged_the_same_day_is_not()
    {
        var test = new DateTime(2026, 11, 7);
        var older = RecycledImageGuard.AcquiredBeforeTest(new DateTime(2026, 11, 6, 23, 0, 0), test);
        Assert.Equal(RecycleKind.OlderThanTest, older!.Kind);
        Assert.Contains("2026-11-06", older.Text);
        Assert.Null(RecycledImageGuard.AcquiredBeforeTest(new DateTime(2026, 11, 7, 1, 0, 0), test));
        Assert.Null(RecycledImageGuard.AcquiredBeforeTest(null, test));
        Assert.Null(RecycledImageGuard.AcquiredBeforeTest(test, null));
    }

    [Fact]
    public void A_stored_series_is_compared_only_with_series_saved_before_it_and_the_note_clears_it()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var first = Register(unit.id!.Value, Hash('a'), Hash('b'));
        var second = Register(unit.id!.Value, Hash('a'), Hash('c'));

        Assert.Empty(RecycledImageGuard.CheckStored(first));
        var found = Assert.Single(RecycledImageGuard.CheckStored(second));
        Assert.Equal(first, found.OtherSeriesId);

        Assert.Throws<ArgumentException>(() => ImageSeriesManager.AcknowledgeRecycled(second, "  "));
        ImageSeriesManager.AcknowledgeRecycled(second, " Same phantom, repeated on purpose ");

        Assert.Equal("Same phantom, repeated on purpose", ImageSeriesManager.RecycleNoteOf(second));
        Assert.Empty(RecycledImageGuard.CheckStored(second));
        Assert.Single(RecycledImageGuard.CheckStored(second, includeAcknowledged: true));
        Assert.Contains(AuditTrail.For("ImageSeries", second.ToString()), a => a.Field == "RecycledImageNote");
    }

    [Fact]
    public void Artifact_records_are_not_checked_but_are_found_as_the_earlier_record()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var artifact = Register(unit.id!.Value, Hash('a'), Hash('b'), kind: SeriesKinds.Artifact);
        var test = Register(unit.id!.Value, Hash('a'), Hash('c'));
        var laterArtifact = Register(unit.id!.Value, Hash('a'), Hash('d'), kind: SeriesKinds.Artifact);

        Assert.Equal(artifact, Assert.Single(RecycledImageGuard.CheckStored(test)).OtherSeriesId);
        Assert.Empty(RecycledImageGuard.CheckStored(laterArtifact));
    }

    [Fact]
    public void The_check_before_signing_lists_a_series_with_no_note_and_stops_when_it_has_one()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);
        Register(unit.id!.Value, Hash('a'), Hash('b'));
        var linked = Register(unit.id!.Value, Hash('a'), Hash('c'), session.Id, new DateTime(2026, 11, 7), scan: "ACR – CT");

        var line = Assert.Single(SignCheck.RecycledImages(session.Id!.Value));
        Assert.True(line.IsImages);
        Assert.True(line.IsSessionLine);
        Assert.Contains("ACR – CT", line.ProblemText);
        Assert.Contains("exactly the same pixels", line.ProblemText);

        ImageSeriesManager.AcknowledgeRecycled(linked, "Repeat of the baseline scan");
        Assert.Empty(SignCheck.RecycledImages(session.Id!.Value));
    }

    [Fact]
    public void A_series_older_than_its_test_is_listed_before_signing()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: TestSession.Draft);
        Register(unit.id!.Value, Hash('a'), Hash('b'), session.Id, new DateTime(2026, 10, 1));

        var line = Assert.Single(SignCheck.RecycledImages(session.Id!.Value));
        Assert.Contains("before the test date 2026-11-07", line.ProblemText);
    }

    [Fact]
    public async Task Saving_stores_the_fingerprints_of_the_original_files()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        using var t = new TempFolder();
        SeriesSaverTests.WriteSeries(t.Path, 2);
        var series = await SeriesSaverTests.Scan(t.Path);

        var result = await SeriesSaver.SaveAsync(SeriesSaverTests.Request(series, unit.id!.Value), null, TestContext.Current.CancellationToken);

        var stored = ImageSeriesManager.Files(result.SeriesId);
        var expected = series.Slices.Select(s => ImageFingerprint.Of(DicomFile.Open(s.FilePath).Dataset)).ToList();
        Assert.Equal(expected.Select(e => e.PixelSha256), stored.Select(f => f.PixelSha256));
        Assert.Equal(expected.Select(e => e.SopUidHash), stored.Select(f => f.SopUidHash));
        Assert.All(stored, f => Assert.NotNull(f.PixelSha256));
    }

    [AvaloniaFact]
    public async Task The_save_dialog_asks_for_a_note_when_the_images_were_saved_before_then_saves_with_it()
    {
        using var db = TestDatabase.Create();
        var unit = db.AddSiteAndUnit(serial: "SYN-DEVICE").Unit;
        using var t = new TempFolder();
        SeriesSaverTests.WriteSeries(Path.Combine(t.Path, "one"), 2);
        SeriesSaverTests.WriteSeries(Path.Combine(t.Path, "two"), 2);
        var first = await SeriesSaverTests.Scan(Path.Combine(t.Path, "one"));
        var second = await SeriesSaverTests.Scan(Path.Combine(t.Path, "two"));

        var one = new SaveSeriesViewModel(new DialogManager(), new[] { first }, null) { IsPhantomConfirmed = true };
        await one.SaveCommand.ExecuteAsync(null);
        Assert.False(one.HasRecycledFindings);   // nothing before it
        Assert.Single(ImageSeriesManager.ForUnit(unit.id!.Value));

        var vm = new SaveSeriesViewModel(new DialogManager(), new[] { second }, null) { IsPhantomConfirmed = true };
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(SaveSeriesViewModel.RecycleNeedsNote, vm.ValidationMessage);
        Assert.True(vm.HasRecycledFindings);
        Assert.Contains("exactly the same pixels", Assert.Single(vm.RecycledFindings));
        Assert.Single(ImageSeriesManager.ForUnit(unit.id!.Value));   // nothing saved yet

        vm.RecycleNote = "Same phantom, same protocol, scanned twice";
        await vm.SaveCommand.ExecuteAsync(null);
        var all = ImageSeriesManager.ForUnit(unit.id!.Value);
        Assert.Equal(2, all.Count);
        var firstHash = DicomAnonymiser.SourceUidHash(first.SeriesUid);
        var saved = all.Single(x => x.SourceUidHash != firstHash);
        Assert.Null(ImageSeriesManager.RecycleNoteOf(all.Single(x => x.SourceUidHash == firstHash).Id));
        Assert.Equal("Same phantom, same protocol, scanned twice", ImageSeriesManager.RecycleNoteOf(saved.Id));
    }
}
