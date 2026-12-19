using Avalonia.Headless.XUnit;
using Olympus_2.Models.Charts;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Dose Monitoring's dose-against-size curve (B4.03): the patient size from each dose report (WED, effective diameter, else from the
/// SSDE through AAPM 204), binned medians, the DRL, the unit's phantom AEC curve, and the share of studies with a size.
/// </summary>
public class DoseSizeCurveTests
{
    public DoseSizeCurveTests() => TestEnvironment.UseInvariantNumbers();

    private static DoseMonitoringStudy Study(double? sizeMm, double ctdi, int unit = 1, string protocol = "Abd Routine", string? source = PatientSize.Wed) => new()
    {
        UnitId = unit, StudyDate = new DateTime(2026, 5, 1), Kind = DoseMonitoringStats.KindCt, Protocol = protocol, CtdivolMgy = ctdi,
        DlpMgyCm = ctdi * 40, PatientSizeMm = sizeMm, PatientSizeSource = sizeMm is null ? null : source,
    };

    [Fact]
    public void A_size_from_the_ssde_inverts_the_aapm_204_factor()
    {
        // at 28 cm the 32 cm factor is 3.704369 · exp(−0.03671937 · 28) = 1.33
        double f = PatientSize.Body32A * Math.Exp(-PatientSize.Body32B * 28);
        var size = PatientSize.FromSsde(10 * f, 10, 32)!;
        Assert.Equal(280, size.DiameterMm, 6);
        Assert.Equal(PatientSize.FromSsdeSource, size.Source);
        double head = PatientSize.Head16A * Math.Exp(-PatientSize.Head16B * 15);
        Assert.Equal(150, PatientSize.FromSsde(40 * head, 40, 16)!.DiameterMm, 6);
        Assert.Null(PatientSize.FromSsde(null, 10, 32));
        Assert.Null(PatientSize.FromSsde(100, 1, 32));   // a factor of 100 is no patient
    }

    [Fact]
    public void The_report_gives_the_wed_first_then_the_effective_diameter_then_the_ssde()
    {
        RdsrStudy Read(SyntheticRdsr.Acquisition a) => RdsrReader.Read(SyntheticRdsr.Ct("9.1", [a]))!;
        Assert.Equal(new PatientSize(265, PatientSize.Wed), Read(new("Abd", "Abdomen", 10, 400, Ssde: 13, WedMm: 265, EffectiveMm: 300)).Size);
        Assert.Equal(new PatientSize(300, PatientSize.Effective), Read(new("Abd", "Abdomen", 10, 400, Ssde: 13, EffectiveMm: 300)).Size);
        Assert.Equal(PatientSize.FromSsdeSource, Read(new("Abd", "Abdomen", 10, 400, Ssde: 13)).Size!.Source);
        Assert.Null(Read(new("Abd", "Abdomen", 10, 400)).Size);
    }

    [Fact]
    public void Studies_are_binned_with_their_drl_and_coverage_and_the_aec_shape_meets_the_median()
    {
        var studies = new List<DoseMonitoringStudy>();
        foreach (var (size, ctdi) in new[] { (205.0, 8.0), (210, 9), (215, 10), (255, 14), (250, 15), (258, 16), (300, 20) })
            studies.Add(Study(size, ctdi));
        studies.Add(Study(null, 30));
        studies.Add(Study(230, 11, unit: 2, source: PatientSize.FromSsdeSource));
        studies.Add(Study(250, 99, protocol: "Head"));

        var points = DoseSizeCurves.Points(studies.Where(s => s.UnitId == 1), "abd  routine");
        Assert.Equal(7, points.Count);
        var bins = DoseSizeCurves.Bins(points);
        Assert.Equal(2, bins.Count);   // 20–22 cm and 24–26 cm hold 3 each; 30 cm alone is left out
        Assert.Equal(9, bins[0].CtdivolMedian);
        Assert.Equal(15, bins[1].CtdivolMedian);

        var coverage = DoseSizeCurves.Coverage(studies);
        Assert.Equal(8.0 / 9 * 100, coverage[0].Percent, 6);
        Assert.Contains("WED 8", coverage[0].Text);
        Assert.Contains("From SSDE 1", coverage[1].Text);

        var aec = new AecOverlay(Math.Log(100), 0.1, IsCtdivol: false, MinCm: 18, MaxCm: 32, DateTime.Today);
        var chart = DoseSizeCurves.Chart(studies.Where(s => s.UnitId == 1), "Abd Routine", DoseReferenceLevels.AbdomenPelvis, aec)!;
        Assert.Equal(16, chart.Reference);
        var shape = chart.Series.Single(s => s.Style == XyStyle.DashedLine);
        // the shape is scaled to meet the 24–26 cm median (15 mGy) at 25 cm, the phantom's middle
        double at25 = shape.Points.Single(p => Math.Abs(p.X - 25) < 1e-9).Y;
        Assert.Equal(15, at25, 6);
        Assert.Null(DoseSizeCurves.Chart(studies, "Nothing", null, null));
    }

    [Fact]
    public void A_kept_aec_analysis_gives_its_ctdivol_fit_before_its_tube_current_fit()
    {
        var readings = new Dictionary<string, double>
        {
            [Olympus.PhantomQa.Ct.AecCurveAnalyzer.CountReading] = 2, [Olympus.PhantomQa.Ct.AecCurveAnalyzer.WedReading(0)] = 200,
            [Olympus.PhantomQa.Ct.AecCurveAnalyzer.WedReading(1)] = 300, [Olympus.PhantomQa.Ct.AecCurveAnalyzer.FitLnAReading] = 4,
            [Olympus.PhantomQa.Ct.AecCurveAnalyzer.FitBReading] = 0.1,
        };
        var mA = DoseSizeCurves.OverlayFrom(readings, DateTime.Today)!;
        Assert.False(mA.IsCtdivol);
        Assert.Equal((20.0, 30.0), (mA.MinCm, mA.MaxCm));
        readings[Olympus.PhantomQa.Ct.AecCurveAnalyzer.CtdivolFitLnAReading] = 1;
        readings[Olympus.PhantomQa.Ct.AecCurveAnalyzer.CtdivolFitBReading] = 0.05;
        Assert.True(DoseSizeCurves.OverlayFrom(readings, DateTime.Today)!.IsCtdivol);
    }

    [AvaloniaFact]
    public async Task The_picked_protocol_shows_its_size_curve_with_the_units_aec_curve()
    {
        using var db = TestDatabase.Create();
        TestUsers.SignInAsAdmin(db);
        db.AddSiteAndUnit(serial: "CT-12345");
        using var t = new TempFolder();
        for (int i = 0; i < 6; i++)
            SyntheticRdsr.Save(SyntheticRdsr.Ct($"7.{i}", [new SyntheticRdsr.Acquisition("Abd Routine", "Abdomen", 10 + i, 400, Ssde: 13 + i, WedMm: 220 + 10 * i)],
                deviceSerial: "CT-12345"), t.File($"r{i}.dcm"));
        SyntheticRdsr.Save(SyntheticRdsr.Ct("7.9", [new SyntheticRdsr.Acquisition("Abd Routine", "Abdomen", 12, 400)], deviceSerial: "CT-12345"), t.File("old.dcm"));

        var page = new DosimetryViewModel { IsMonitoring = true, ReadAecOverlay = _ => new AecOverlay(0, 0.1, true, 20, 30, DateTime.Today) };
        await page.ImportDoseReportsAsync(t.Path);
        page.MonitoringUnit = page.MonitoringUnits.Single(o => o.Unit is not null);
        page.TrendProtocol = page.MonitoringRows.Single();
        await page.SizeCurveTask;

        Assert.True(page.HasSizeChart);
        Assert.Equal(6, page.SizeChart!.Series[0].Points.Count);
        Assert.Contains(page.SizeChart.Series, s => s.Label == "Phantom AEC curve");
        Assert.Contains("86 % of 7 studies have a size (WED 6)", page.SizeCoverageText);
    }
}
