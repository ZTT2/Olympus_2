using Avalonia.Headless.XUnit;
using FellowOakDicom;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Testing;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Imaging;

/// <summary>Fixes from the plan B whole-change review (Important findings 1–4).</summary>
public class PlanBReviewFixTests
{
    public PlanBReviewFixTests() => TestEnvironment.UseInvariantNumbers();

    private static async Task<ImportedSeries> Scan(string folder)
    {
        var scan = await DicomSeriesLoader.ScanAsync(new[] { folder }, null, TestContext.Current.CancellationToken);
        return Assert.Single(scan.Series);
    }

    // ------------------------------------------------------------------ 1: key images of a signed test

    [AvaloniaFact]
    public async Task Key_images_of_a_signed_test_cannot_change_without_an_amendment()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 11, 7));
        var s = await UnitImagesTests.SaveCt(unit.id!.Value, sessionId: session.Id);
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");

        // The manager refuses a new key image; measurements (working notes, R3) are still saved.
        var key = SavedAnnotationMapper.KeyImage(s.Id, 1, new WindowLevel(40, 400), showInReport: true);
        var ex = Assert.Throws<InvalidOperationException>(() => ImageSeriesManager.SaveAnnotations(s.Id, 1, new[] { key }));
        Assert.Equal(ImageSeriesManager.SignedKeyImageMessage, ex.Message);
        var roi = new Annotation(AnnotationKind.Probe);
        roi.Points.Add(new PixelPoint(3, 3));
        ImageSeriesManager.SaveAnnotations(s.Id, 1, new[] { SavedAnnotationMapper.ToSaved(s.Id, 1, roi) });
        Assert.DoesNotContain(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage);

        // The viewer says so instead of marking the slice.
        using var vm = new DicomViewerViewModel(new ViewerHostOptions(ReadOnly: false, SaveAnnotations: true));
        await vm.OpenSavedAsync(s);
        await vm.ActivePane.LoadTask;
        vm.MarkAsKeyImageCommand.Execute(null);
        Assert.False(vm.ActivePane.IsKeyImage);
        Assert.Equal(ImageSeriesManager.SignedKeyImageMessage, vm.StatusText);
        Assert.DoesNotContain(ImageSeriesManager.Annotations(s.Id), a => a.IsKeyImage);
    }

    // ------------------------------------------------------------------ 2: the testing dialog's session is always offered

    [AvaloniaFact]
    public async Task Add_image_series_keeps_an_older_test_session()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var oldest = TestingTestData.CompleteSession(unit, new DateTime(2014, 3, 1));
        for (var i = 0; i < 12; i++) TestingTestData.CompleteSession(unit, new DateTime(2015 + i % 10, 1 + i % 12, 2));
        using var t = new TempFolder();
        SyntheticDicom.WriteCtSeries(t.Path, 2, size: 16);

        var vm = new SaveSeriesViewModel(new DialogManager(), new[] { await Scan(t.Path) },
            new SaveSeriesContext(unit.id!.Value, oldest.Id, SeriesKinds.Test));

        Assert.Equal(oldest.Id, vm.SelectedSession?.Id);
    }

    // ------------------------------------------------------------------ 3: patient text never seeds the scan setting

    [AvaloniaFact]
    public async Task Scan_setting_default_drops_patient_text()
    {
        using var t = new TempFolder();
        var ds = SyntheticDicom.CtSlice(size: 16, seriesDescription: "PHANTOM follow-up");
        ds.AddOrUpdate(DicomTag.PatientName, "PHANTOM^ANNE");
        await new DicomFile(ds).SaveAsync(t.File("a.dcm"));
        using var clean = new TempFolder();
        SyntheticDicom.WriteCtSeries(clean.Path, 1, size: 16, seriesDescription: "Head routine");

        Assert.Equal(string.Empty, new SaveSeriesRow(await Scan(t.Path), true).ScanSetting);
        Assert.Equal("Head routine", new SaveSeriesRow(await Scan(clean.Path), true).ScanSetting);
    }

    // ------------------------------------------------------------------ 4: artifact records are never baselines

    [AvaloniaFact]
    public async Task Artifact_records_cannot_be_baselines()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var artifact = await UnitImagesTests.SaveCt(unit.id!.Value, "Abdomen routine", baseline: true, kind: SeriesKinds.Artifact,
            description: "Streaks");

        Assert.False(ImageSeriesManager.Get(artifact.Id)!.IsBaseline);
        Assert.Null(ImageSeriesManager.BaselineFor(unit.id!.Value, "Abdomen routine"));
        Assert.Throws<InvalidOperationException>(() => ImageSeriesManager.SetBaseline(artifact.Id, DateTime.UtcNow));
        Assert.False(ImageSeriesManager.Get(artifact.Id)!.IsBaseline);
    }
}
