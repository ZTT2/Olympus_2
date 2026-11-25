using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Imaging;

/// <summary>Key images in the test report (plan B, Task B12).</summary>
public class ReportImagesTests
{
    public ReportImagesTests() => TestEnvironment.UseInvariantNumbers();

    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47 };

    private static TestSession Session(Units unit, string status = TestSession.Complete) =>
        TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7), status: status);

    private static SavedAnnotation Ellipse(int seriesId, int slice)
    {
        var roi = new Annotation(AnnotationKind.Ellipse) { Label = "Disc" };
        roi.Points.Add(new PixelPoint(8, 8));
        roi.Points.Add(new PixelPoint(24, 24));
        return SavedAnnotationMapper.ToSaved(seriesId, slice, roi);
    }

    private static void MarkKey(int seriesId, int slice, bool show = true, bool withRoi = true)
    {
        var rows = new List<SavedAnnotation> { SavedAnnotationMapper.KeyImage(seriesId, slice, new WindowLevel(40, 400), show) };
        if (withRoi) rows.Add(Ellipse(seriesId, slice));
        ImageSeriesManager.SaveAnnotations(seriesId, slice, rows);
    }

    [AvaloniaFact]
    public async Task Key_images_render_with_captions()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = Session(unit);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        MarkKey(s.Id, 1);

        var images = await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken);

        var image = Assert.Single(images);
        Assert.Equal(PngSignature, image.Png.Take(4));
        Assert.Contains(UnitImagesTests.Acr, image.Caption);
        Assert.Contains("slice 2/3", image.Caption);
        Assert.Contains("z = 5.0 mm", image.Caption);
        Assert.Contains("Mean", image.Caption);
    }

    [AvaloniaFact]
    public async Task Key_images_not_shown_in_report_are_left_out()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = Session(unit);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        MarkKey(s.Id, 0, show: false);
        MarkKey(s.Id, 2);

        var image = Assert.Single(await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken));
        Assert.Contains("slice 3/3", image.Caption);
    }

    [AvaloniaFact]
    public async Task Report_pdf_contains_images_section()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = Session(unit);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        MarkKey(s.Id, 1);
        var images = await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken);
        var stored = TestManager.GetSession(session.Id!.Value)!;
        var layout = Olympus_2.Models.Reporting.ReportTemplateManager.LayoutFor(stored.TemplateVersionID);
        var context = await Olympus_2.Services.Reporting.ReportContextBuilder.CreateAsync(site, unit, stored, layout, TestContext.Current.CancellationToken);

        var without = Olympus_2.Services.Reporting.ReportRenderer.Render(layout, context with { KeyImages = Array.Empty<ReportImage>() }, new Olympus_2.Services.Reporting.RenderOptions());
        var with = Olympus_2.Services.Reporting.ReportRenderer.Render(layout, context with { KeyImages = images }, new Olympus_2.Services.Reporting.RenderOptions());

        Assert.True(with.Length - without.Length > images[0].Png.Length / 2,
            $"PDF grew by {with.Length - without.Length} bytes for a {images[0].Png.Length}-byte image.");
    }

    [AvaloniaFact]
    public async Task Missing_file_gives_a_caption_not_an_exception()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = Session(unit);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        MarkKey(s.Id, 1);
        Directory.Delete(ImageSeriesManager.FullFolder(s), true);

        var image = Assert.Single(await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken));

        Assert.Empty(image.Png);
        Assert.Equal($"Image file missing: {UnitImagesTests.Acr} slice 2", image.Caption);
        var stored = TestManager.GetSession(session.Id!.Value)!;
        Assert.NotEmpty(await TestReportService.GeneratePdfAsync(site, unit, stored, new Olympus_2.Services.Reporting.RenderOptions(), TestContext.Current.CancellationToken));
    }

    [AvaloniaFact]
    public async Task A_series_that_cannot_be_scanned_marks_only_its_own_images_missing()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = Session(unit);
        var bad = await UnitImagesTests.SaveCt(unit.id!.Value, "Bad scan", sessionId: session.Id);
        var good = await UnitImagesTests.SaveCt(unit.id!.Value, "Good scan", sessionId: session.Id);
        MarkKey(bad.Id, 1);
        MarkKey(good.Id, 2);
        var badFolder = ImageSeriesManager.FullFolder(bad);

        var images = await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken,
            (paths, progress, ct, budget) => paths[0] == badFolder
                ? throw new InvalidDataException("corrupt")
                : Olympus_2.Services.Dicom.DicomSeriesLoader.ScanAsync(paths, progress, ct, budget));

        Assert.Equal(2, images.Count);
        var missing = Assert.Single(images, i => i.Png.Length == 0);
        Assert.Equal("Image file missing: Bad scan slice 2", missing.Caption);
        var printed = Assert.Single(images, i => i.Png.Length > 0);
        Assert.Equal(PngSignature, printed.Png.Take(4));
        Assert.Contains("Good scan", printed.Caption);
    }

    [AvaloniaFact]
    public async Task A_cancelled_scan_still_cancels_the_report_images()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = Session(unit);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        MarkKey(s.Id, 1);

        await Assert.ThrowsAsync<OperationCanceledException>(() => ReportImages.ForSessionAsync(session.Id!.Value,
            TestContext.Current.CancellationToken, (_, _, _, _) => throw new OperationCanceledException()));
    }

    [AvaloniaFact]
    public async Task No_key_images_no_section()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = Session(unit);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        ImageSeriesManager.SaveAnnotations(s.Id, 1, new[] { Ellipse(s.Id, 1) });

        Assert.Empty(await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken));
    }

    // ------------------------------------------------------------------ testing dialog › Images tab: Show in report

    private static TestSessionEditorViewModel Editor(Sites site, Units unit, TestSession existing) =>
        new(new DialogManager(), site, unit, TestProtocolService.For(unit.Modality)!, existing);

    [AvaloniaFact]
    public async Task Show_in_report_tick_is_saved_and_audited()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = Session(unit, TestSession.Draft);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        MarkKey(s.Id, 1);
        var editor = Editor(site, unit, TestManager.GetSession(session.Id!.Value)!);

        var row = Assert.Single(editor.KeyImages);
        Assert.True(row.ShowInReport);
        Assert.Contains("slice 2", row.Caption);
        row.ShowInReport = false;

        Assert.False(Assert.Single(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage).ShowInReport);
        Assert.Contains(AuditTrail.For(ImageSeriesManager.Entity, s.Id.ToString()), a => a.Field == "ShowInReport" && a.NewValue == "No");
        Assert.Empty(await ReportImages.ForSessionAsync(session.Id!.Value, TestContext.Current.CancellationToken));

        // The dialog renders on its Images tab with the key image list (runtime binding pitfalls, CODEBASE.md §14.3).
        editor.SelectedTabIndex = TestSessionEditorViewModel.ImagesTab;
        var window = new Avalonia.Controls.Window { Width = 1400, Height = 1000, Content = new Olympus_2.Views.TestSessionEditorView { DataContext = editor } };
        window.Show();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Show_in_report_on_a_signed_test_needs_a_reason()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var session = Session(unit);
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        MarkKey(s.Id, 1);
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");
        var key = Assert.Single(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage);

        Assert.Throws<InvalidOperationException>(() => ImageSeriesManager.SetShowInReport(key.Id, false, null));
        var editor = Editor(site, unit, TestManager.GetSession(session.Id!.Value)!);
        var row = Assert.Single(editor.KeyImages);
        row.ShowInReport = false;
        Assert.True(row.ShowInReport);   // reverted
        Assert.Equal(ImageSeriesManager.SignedLinkMessage, editor.ValidationMessage);

        ImageSeriesManager.SetShowInReport(key.Id, false, "Wrong slice chosen");
        Assert.False(Assert.Single(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage).ShowInReport);
        Assert.Contains(AuditTrail.For(ImageSeriesManager.Entity, s.Id.ToString()), a => a.Action == AuditTrail.Amended);
    }
}
