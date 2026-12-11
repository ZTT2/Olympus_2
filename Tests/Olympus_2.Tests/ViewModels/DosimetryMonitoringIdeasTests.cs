using Avalonia.Headless.XUnit;
using FellowOakDicom;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Dose Monitoring ideas: protocol trend (DOS.04), X-ray and fluoroscopy (DOS.05), a report from a flagged study (DOS.06), the yearly
/// dose summary (DOS.10) and the paediatric bands (DOS.15).
/// </summary>
public class DosimetryMonitoringIdeasTests
{
    public DosimetryMonitoringIdeasTests() => TestEnvironment.UseInvariantNumbers();

    private static DoseMonitoringStudy Ct(string protocol, DateTime date, double ctdi, double dlp, double? age = null, double? kg = null) => new()
    {
        UnitId = 1, StudyDate = date, Kind = DoseMonitoringStats.KindCt, Protocol = protocol, CtdivolMgy = ctdi, DlpMgyCm = dlp,
        PatientAgeYears = age, PatientWeightKg = kg, PhantomCm = 32, TargetRegion = "Chest"
    };

    private static DoseMonitoringStudy Fluoro(string protocol, double kapGyCm2, double karMgy) => new()
    {
        UnitId = 1, StudyDate = new DateTime(2026, 9, 1), Kind = DoseMonitoringStats.KindProjection, Protocol = protocol, KapGyCm2 = kapGyCm2,
        AirKermaMgy = karMgy
    };

    [Fact]
    public void A_protocols_trend_is_its_monthly_medians_and_the_change_from_the_first_months_to_the_last()
    {
        var studies = new List<DoseMonitoringStudy>();
        for (var m = 1; m <= 6; m++)
        {
            studies.Add(Ct("Chest Routine", new DateTime(2026, m, 3), 10, m <= 3 ? 400 : 300));
            studies.Add(Ct(" chest  routine ", new DateTime(2026, m, 20), 12, m <= 3 ? 400 : 300));
        }
        studies.Add(Ct("Head", new DateTime(2026, 1, 5), 50, 900));

        var months = DoseMonitoringTrends.Monthly(studies, "CHEST ROUTINE");
        Assert.Equal(6, months.Count);
        Assert.All(months, m => Assert.Equal(2, m.Count));
        Assert.Equal(11, months[0].CtdivolMedian);
        Assert.Equal("2026-01", months[0].MonthText);
        Assert.Contains("400 → 300", DoseMonitoringTrends.ChangeText(months));
        Assert.Contains("−25%", DoseMonitoringTrends.ChangeText(months));
        Assert.Null(DoseMonitoringTrends.ChangeText(months.Take(3).ToList()));
    }

    [Fact]
    public void Projection_studies_are_summarised_by_protocol_against_the_fluoroscopy_level()
    {
        var rows = DoseMonitoringTrends.ByProjectionProtocol(new[]
        {
            Fluoro("Coronary angio", 40, 800), Fluoro("Coronary angio", 60, 3200), Fluoro("Coronary angio", 50, 1200), Fluoro("Barium swallow", 5, 40)
        }, new[] { 3.0, 5 });

        var angio = rows[0];
        Assert.Equal("Coronary angio", angio.Protocol);
        Assert.Equal(3, angio.Count);
        Assert.Equal(50, angio.KapMedian);
        Assert.Equal(3200, angio.KarMax);
        Assert.Equal(1, angio.AboveLevel);   // 3.2 Gy ≥ 3 Gy
        Assert.True(DoseMonitoringTrends.IsFlagged(Fluoro("x", 1, 3000), Array.Empty<double>(), new[] { 3.0 }));
        Assert.False(DoseMonitoringTrends.IsFlagged(Fluoro("x", 1, 3000), Array.Empty<double>(), Array.Empty<double>()));
    }

    [Fact]
    public void A_flagged_study_drafts_a_report_with_its_values_and_no_patient()
    {
        var ct = DoseMonitoringTrends.ToReportDraft(Ct("Chest Routine", new DateTime(2026, 9, 2), 10, 400), siteId: 7);
        Assert.Equal(DoseReport.Ct, ct.ExamType);
        Assert.Equal(DoseWorksheet.CtDlp, ct.Method);
        Assert.Equal("10", ct.Inputs["ctdi"]);
        Assert.Equal("40", ct.Inputs["length"]);
        Assert.Equal("Chest", ct.Inputs["region"]);
        Assert.Equal(7, ct.SiteId);
        Assert.Equal(new DateTime(2026, 9, 2), ct.ExamDate);
        Assert.Equal(new[] { 1 }, ct.UnitIds);
        Assert.True(string.IsNullOrEmpty(ct.PatientMrn));

        var fluoro = DoseMonitoringTrends.ToReportDraft(Fluoro("Coronary angio", 60, 3200), 7);
        Assert.Equal(DoseWorksheet.FluoroReferenceKerma, fluoro.Method);
        Assert.Equal("3200", fluoro.Inputs["kar"]);
        Assert.Equal("60", fluoro.Inputs["kap"]);
    }

    [Fact]
    public void Childrens_ct_falls_in_the_european_bands_by_age_for_head_and_weight_for_chest()
    {
        var head = Ct("Head Routine", DateTime.Today, 45, 600, age: 4);
        head = head with { TargetRegion = "Head", PhantomCm = 16 };
        Assert.Equal("1 to 6 years", DoseMonitoringTrends.BandFor(head)!.Label);
        Assert.Equal("15 to 30 kg", DoseMonitoringTrends.BandFor(Ct("Chest", DateTime.Today, 2, 45, age: 8, kg: 25))!.Label);
        Assert.Null(DoseMonitoringTrends.BandFor(Ct("Chest", DateTime.Today, 2, 45, age: 8)));   // no weight
        Assert.Null(DoseMonitoringTrends.BandFor(Ct("Chest", DateTime.Today, 2, 45, age: 30, kg: 25)));   // an adult

        var rows = DoseMonitoringTrends.ByBand(new[] { head, Ct("Chest", DateTime.Today, 2, 45, age: 8, kg: 25), Ct("Chest", DateTime.Today, 2.2, 60, age: 9, kg: 28) });
        Assert.Equal(2, rows.Count);
        Assert.True(rows[0].IsAbove);   // head 45 mGy > 40 mGy
        Assert.Equal(2, rows[1].Count);
        Assert.True(rows[1].IsAbove);   // chest DLP median 52.5 > 50
    }

    [Fact]
    public void An_rdsrs_age_and_weight_are_stored_with_the_monitoring_study()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var ds = SyntheticRdsr.AbdomenPelvis("1.2.3.9");
        ds.AddOrUpdate(DicomTag.PatientAge, "006Y");
        ds.AddOrUpdate(DicomTag.PatientWeight, "21");
        var report = RdsrReader.Read(ds)!;

        DoseMonitoringStudies.Import(new[] { report }, new[] { unit }, unit, "Tester");

        var stored = DoseMonitoringStudies.ForUnits(new[] { unit.id!.Value }).Single();
        Assert.Equal(6, stored.PatientAgeYears);
        Assert.Equal(21, stored.PatientWeightKg);
    }

    [Fact]
    public void The_yearly_summary_counts_each_exam_type_and_who_was_told()
    {
        DoseReportDisplay Report(string type, string key, double value, int year, bool told)
        {
            var r = new DoseReport
            {
                ExamType = type, ExamDate = new DateTime(year, 6, 1), PatientMrn = "X",
                Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [key] = value }
            };
            return new DoseReportDisplay(r, "North Clinic", Array.Empty<Units>())
            {
                Level = DoseNotificationLevels.Check(r, type == DoseReport.Fluoroscopy ? new[] { 1.0 } : null),
                Notifications = told ? new[] { new DoseNotificationRecord(1, 1, "Patient", new DateTime(year, 6, 2), "Phone", null) } : Array.Empty<DoseNotificationRecord>()
            };
        }

        var summary = DoseYearSummaryService.Build("North Clinic", 2026, new[]
        {
            Report(DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 1800, 2026, told: true),
            Report(DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 2400, 2026, told: false),
            Report(DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 600, 2026, told: false),
            Report(DoseReport.Ct, DoseWorksheet.Dlp, 500, 2026, told: false),
            Report(DoseReport.Ct, DoseWorksheet.Dlp, 500, 2025, told: false),
        });

        Assert.Equal(4, summary.Total);
        var fluoro = summary.Rows.Single(r => r.ExamType == DoseReport.Fluoroscopy);
        Assert.Equal(3, fluoro.Count);
        Assert.Equal(2, fluoro.Above);
        Assert.Equal("1 of 2", fluoro.NotifiedText);
        Assert.Contains("1.8", fluoro.MedianText);
        Assert.DoesNotContain(summary.Rows, r => r.ExamType == DoseReport.Radiography);
        Assert.NotEmpty(DoseYearSummaryService.GeneratePdf(summary, ReportLetterhead.None));
    }

    [AvaloniaFact]
    public void The_show_choice_switches_the_monitoring_view_to_x_ray_and_fluoroscopy()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        var page = new DosimetryViewModel { IsMonitoring = true };
        page.MonitoringShow = DosimetryViewModel.MonitorProjection;
        Assert.True(page.IsProjectionMonitoring);
        Assert.False(page.HasTrend);
        Assert.Contains("Ka,r", page.MonitoringSourceText);
    }
}
