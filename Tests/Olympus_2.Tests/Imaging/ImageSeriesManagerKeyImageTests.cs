using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Imaging;

/// <summary>
/// Key images are written only through <see cref="ImageSeriesManager.SetKeyImage"/>; the measurement autosave
/// (<see cref="ImageSeriesManager.SaveAnnotations"/>) leaves them in place, so a stale viewer copy can't undo an
/// amended Show in report (A04-23).
/// </summary>
public class ImageSeriesManagerKeyImageTests
{
    public ImageSeriesManagerKeyImageTests() => TestEnvironment.UseInvariantNumbers();

    private static SavedAnnotation Key(int seriesId, int slice, bool show = true, double centre = 40, double width = 400) =>
        SavedAnnotationMapper.KeyImage(seriesId, slice, new WindowLevel(centre, width), show);

    private static SavedAnnotation Ellipse(int seriesId, int slice)
    {
        var roi = new Annotation(AnnotationKind.Ellipse) { Label = "Disc" };
        roi.Points.Add(new PixelPoint(8, 8));
        roi.Points.Add(new PixelPoint(24, 24));
        return SavedAnnotationMapper.ToSaved(seriesId, slice, roi);
    }

    private static async Task<ImageSeries> DraftSeries(TestDatabase db, string status = TestSession.Draft)
    {
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: status);
        return await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
    }

    private static List<AuditEntry> Audit(ImageSeries s) => AuditTrail.For(ImageSeriesManager.Entity, s.Id.ToString());

    [AvaloniaFact]
    public async Task A_re_saved_annotation_keeps_its_uid_and_who_made_it_when()
    {
        // OLY-19 F17: the viewer passes each loaded annotation's Uid back, so an unchanged slice saves the same rows.
        using var db = TestDatabase.Create();
        var s = await DraftSeries(db);
        ImageSeriesManager.SaveAnnotations(s.Id, 1, new[] { Ellipse(s.Id, 1) });
        var first = Assert.Single(ImageSeriesManager.Annotations(s.Id), a => !a.IsKeyImage);
        using (var c = db.Open()) Db.Execute(c, "UPDATE ImageAnnotations SET CreatedBy = 'earlier', CreatedAt = '2026-01-02 03:04:05' WHERE ID = $id", ("$id", first.Id));

        var loaded = SavedAnnotationMapper.FromSaved(first)!;
        ImageSeriesManager.SaveAnnotations(s.Id, 1, new[] { SavedAnnotationMapper.ToSaved(s.Id, 1, loaded) });

        var again = Assert.Single(ImageSeriesManager.Annotations(s.Id), a => !a.IsKeyImage);
        Assert.Equal(first.Uid, again.Uid);
        using var check = db.Open();
        Assert.Equal(("earlier", "2026-01-02 03:04:05"), Db.Query(check, "SELECT CreatedBy, CreatedAt FROM ImageAnnotations WHERE Uid = $u",
            r => (r.GetString(0), r.GetString(1)), ("$u", first.Uid)).Single());
    }

    [AvaloniaFact]
    public async Task Show_in_report_cleared_on_an_unsigned_series_stays_cleared_after_a_measurement_autosave()
    {
        using var db = TestDatabase.Create();
        var s = await DraftSeries(db);
        ImageSeriesManager.SetKeyImage(s.Id, 1, Key(s.Id, 1));
        var key = Assert.Single(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage);
        ImageSeriesManager.SetShowInReport(key.Id, false, null);

        ImageSeriesManager.SaveAnnotations(s.Id, 1, new[] { Ellipse(s.Id, 1) });

        Assert.False(Assert.Single(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage).ShowInReport);
        Assert.Single(ImageSeriesManager.Annotations(s.Id), a => !a.IsKeyImage);
    }

    [AvaloniaFact]
    public async Task A_stale_viewer_copy_does_not_undo_show_in_report()
    {
        using var db = TestDatabase.Create();
        var s = await DraftSeries(db);
        ImageSeriesManager.SetKeyImage(s.Id, 0, Key(s.Id, 0));
        using var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true));
        await vm.OpenSavedAsync(s);
        await vm.ActivePane.LoadTask;
        Assert.True(vm.ActivePane.IsKeyImage);
        // The testing dialog clears Show in report while the viewer is still open with its copy of the key image.
        ImageSeriesManager.SetShowInReport(Assert.Single(ImageSeriesManager.Annotations(s.Id)).Id, false, null);

        vm.ActivePane.BeginShape(ViewerTool.Distance, new PixelPoint(2, 2));
        vm.ActivePane.EndShape(new PixelPoint(20, 2));
        vm.FlushAnnotations();

        Assert.False(Assert.Single(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage).ShowInReport);
        Assert.Single(ImageSeriesManager.Annotations(s.Id), a => !a.IsKeyImage);
    }

    [AvaloniaFact]
    public async Task A_key_row_passed_to_the_measurement_save_is_refused()
    {
        using var db = TestDatabase.Create();
        var s = await DraftSeries(db);
        var audit = Audit(s).Count;

        Assert.Throws<ArgumentException>(() => ImageSeriesManager.SaveAnnotations(s.Id, 1, new[] { Ellipse(s.Id, 1), Key(s.Id, 1) }));

        Assert.Empty(ImageSeriesManager.Annotations(s.Id));
        Assert.Equal(audit, Audit(s).Count);
    }

    [AvaloniaFact]
    public async Task Set_key_image_on_a_signed_series_is_refused_and_writes_nothing()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        ImageSeriesManager.SetKeyImage(s.Id, 0, Key(s.Id, 0));
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        var before = ImageSeriesManager.Annotations(s.Id);
        var audit = Audit(s).Count;

        foreach (var change in new Action[]
                 {
                     () => ImageSeriesManager.SetKeyImage(s.Id, 1, Key(s.Id, 1)),                 // add
                     () => ImageSeriesManager.SetKeyImage(s.Id, 0, null),                         // remove
                     () => ImageSeriesManager.SetKeyImage(s.Id, 0, Key(s.Id, 0, centre: 50)),     // change its window
                     () => ImageSeriesManager.SetKeyImage(s.Id, 0, Key(s.Id, 0, show: false)),    // Show in report goes through SetShowInReport
                 })
            Assert.Equal(ImageSeriesManager.SignedKeyImageMessage, Assert.Throws<InvalidOperationException>(change).Message);

        Assert.Equal(before, ImageSeriesManager.Annotations(s.Id));
        Assert.Equal(audit, Audit(s).Count);
    }

    [AvaloniaFact]
    public async Task A_key_rows_id_does_not_change_on_autosave()
    {
        using var db = TestDatabase.Create();
        var s = await DraftSeries(db);
        ImageSeriesManager.SetKeyImage(s.Id, 1, Key(s.Id, 1));
        var id = Assert.Single(ImageSeriesManager.Annotations(s.Id)).Id;

        ImageSeriesManager.SaveAnnotations(s.Id, 1, new[] { Ellipse(s.Id, 1) });
        ImageSeriesManager.SetShowInReport(id, false, null);

        var key = Assert.Single(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage);
        Assert.Equal(id, key.Id);
        Assert.False(key.ShowInReport);
    }

    [AvaloniaFact]
    public async Task Set_key_image_audits_each_field_that_changes_and_keeps_the_row()
    {
        using var db = TestDatabase.Create();
        var s = await DraftSeries(db);
        var lut = ColourLuts.All.First(l => l.Name != ColourLuts.Grey.Name);

        ImageSeriesManager.SetKeyImage(s.Id, 1, Key(s.Id, 1));
        var added = Audit(s);
        Assert.Contains(added, a => a.Field == "KeyImage" && a.OldValue is null && a.NewValue == "Slice 2");
        Assert.Contains(added, a => a.Field == "ShowInReport" && a.OldValue is null && a.NewValue == "Slice 2: Yes");
        Assert.Contains(added, a => a.Field == "KeyImageWindow" && a.OldValue is null && a.NewValue == "Slice 2: C 40, W 400");
        Assert.Contains(added, a => a.Field == "KeyImageLut" && a.OldValue is null && a.NewValue == "Slice 2: Grey");
        var id = Assert.Single(ImageSeriesManager.Annotations(s.Id)).Id;

        var count = Audit(s).Count;
        ImageSeriesManager.SetKeyImage(s.Id, 1, Key(s.Id, 1));                       // no change: nothing written
        Assert.Equal(count, Audit(s).Count);

        ImageSeriesManager.SetKeyImage(s.Id, 1, SavedAnnotationMapper.KeyImage(s.Id, 1, new WindowLevel(50, 350), false, lut)
            with { GeometryJson = "{\"zoom\":2}" });
        var changed = Audit(s).Take(Audit(s).Count - count).ToList();
        Assert.Equal(4, changed.Count);
        Assert.Contains(changed, a => a.Field == "ShowInReport" && a.OldValue == "Slice 2: Yes" && a.NewValue == "Slice 2: No");
        Assert.Contains(changed, a => a.Field == "KeyImageWindow" && a.OldValue == "Slice 2: C 40, W 400" && a.NewValue == "Slice 2: C 50, W 350");
        Assert.Contains(changed, a => a.Field == "KeyImageLut" && a.OldValue == "Slice 2: Grey" && a.NewValue == $"Slice 2: {lut.Name}");
        Assert.Contains(changed, a => a.Field == "KeyImageGeometry" && a.OldValue == "Slice 2: {}" && a.NewValue == "Slice 2: {\"zoom\":2}");
        var key = Assert.Single(ImageSeriesManager.Annotations(s.Id));
        Assert.Equal(id, key.Id);
        Assert.Equal((50.0, 350.0, lut.Name, false), (key.WindowCentre!.Value, key.WindowWidth!.Value, key.Lut, key.ShowInReport));

        ImageSeriesManager.SetKeyImage(s.Id, 1, null);
        Assert.Empty(ImageSeriesManager.Annotations(s.Id));
        Assert.Contains(Audit(s), a => a.Field == "KeyImage" && a.OldValue == "Slice 2" && a.NewValue is null);
    }

    // ------------------------------------------------------------------ duplicate key rows (two installations, synced by Uid)

    /// <summary>A second key row on the slice, as a sync of two installations that both marked it leaves behind.</summary>
    private static void AddDuplicateKey(TestDatabase db, int seriesId, int slice)
    {
        using var c = db.Open();
        Db.Execute(c, """
                      INSERT INTO ImageAnnotations (Uid, ImageSeriesID, SliceIndex, Kind, GeometryJson, Label, WindowCentre, WindowWidth,
                          IsKeyImage, ShowInReport, CreatedBy, CreatedAt)
                      VALUES ($uid, $s, $i, 'KeyImage', '{}', 'Key image', 60, 300, 1, 1, 'Other installation', $now)
                      """, ("$uid", Guid.NewGuid().ToString("N")), ("$s", seriesId), ("$i", slice), ("$now", DateTime.UtcNow));
    }

    [AvaloniaFact]
    public async Task Clearing_a_slice_with_two_key_rows_removes_both()
    {
        using var db = TestDatabase.Create();
        var s = await DraftSeries(db);
        ImageSeriesManager.SetKeyImage(s.Id, 1, Key(s.Id, 1));
        AddDuplicateKey(db, s.Id, 1);

        ImageSeriesManager.SetKeyImage(s.Id, 1, null);

        Assert.DoesNotContain(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage);
    }

    [AvaloniaFact]
    public async Task Setting_a_slice_with_two_key_rows_keeps_the_oldest_and_audits_the_removal()
    {
        using var db = TestDatabase.Create();
        var s = await DraftSeries(db);
        ImageSeriesManager.SetKeyImage(s.Id, 1, Key(s.Id, 1));
        var oldest = Assert.Single(ImageSeriesManager.Annotations(s.Id)).Id;
        AddDuplicateKey(db, s.Id, 1);

        ImageSeriesManager.SetKeyImage(s.Id, 1, Key(s.Id, 1));           // same fields as the oldest row: still a change

        Assert.Equal(oldest, Assert.Single(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage).Id);
        Assert.Single(Audit(s), a => a.Field == "KeyImage" && a.NewValue == "Slice 2: duplicate removed");
    }

    [AvaloniaFact]
    public async Task A_signed_series_with_two_key_rows_prints_the_slice_once_and_is_not_written()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        ImageSeriesManager.SetKeyImage(s.Id, 1, Key(s.Id, 1));
        AddDuplicateKey(db, s.Id, 1);
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        var audit = Audit(s).Count;

        var ex = Assert.Throws<InvalidOperationException>(() => ImageSeriesManager.SetKeyImage(s.Id, 1, Key(s.Id, 1)));

        Assert.Equal(ImageSeriesManager.SignedKeyImageMessage, ex.Message);
        Assert.Equal(2, ImageSeriesManager.Annotations(s.Id).Count(a => a.IsKeyImage));
        Assert.Equal(audit, Audit(s).Count);
        Assert.Single(await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken));
    }
}
