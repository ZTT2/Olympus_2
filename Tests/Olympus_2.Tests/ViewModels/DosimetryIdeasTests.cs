using System.Globalization;
using Avalonia.Headless.XUnit;
using FellowOakDicom;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Services;
using Olympus_2.Services.Dicom;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The Dosimetry ideas: site levels (DOS.11), notification records (DOS.08), exam presets (DOS.07), Export List (DOS.09), Compare
/// Reports (DOS.13), the fetal dose letter (DOS.01), the patient history (DOS.02), radiography reference lines (DOS.14) and the skin
/// dose map with its RDSR events (DOS.03).
/// </summary>
public class DosimetryIdeasTests
{
    public DosimetryIdeasTests() => TestEnvironment.UseInvariantNumbers();

    private static int Save(int siteId, string mrn, string examType, string key, double value, DateTime? date = null,
        Dictionary<string, string?>? inputs = null) =>
        DoseReports.Save(new DoseReport
        {
            SiteId = siteId, PatientMrn = mrn, ExamType = examType, ExamDate = date ?? DateTime.Today,
            Inputs = inputs ?? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase),
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [key] = value }
        });

    // ------------------------------------------------------------------ DOS.11 site levels

    [Fact]
    public void A_sites_own_levels_replace_the_practices_for_its_reports_only()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        DoseNotificationLevels.Set(DoseReport.Fluoroscopy, new[] { 3.0 });
        DoseNotificationLevels.SetForSite(siteId, DoseReport.Fluoroscopy, new[] { 1.0, 2 });

        var table = DoseNotificationLevels.ReadTable();
        Assert.Equal(new[] { 1.0, 2 }, table.For(siteId, DoseReport.Fluoroscopy));
        Assert.Equal(new[] { 3.0 }, table.For(siteId + 100, DoseReport.Fluoroscopy));
        Assert.Equal(new[] { 3.0 }, table.For(null, DoseReport.Fluoroscopy));

        var report = new DoseReport
        {
            SiteId = siteId, ExamType = DoseReport.Fluoroscopy,
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.SkinDose] = 1500 }
        };
        var check = table.Check(report, "North Clinic");
        Assert.True(check.IsAbove);
        Assert.Equal("North Clinic", check.SiteLevelsOf);
        Assert.Contains("North Clinic", check.Tip);
        report.SiteId = siteId + 100;
        Assert.False(table.Check(report, "Other").IsAbove);

        DoseNotificationLevels.SetForSite(siteId, DoseReport.Fluoroscopy, Array.Empty<double>());   // back to the practice's
        Assert.Equal(new[] { 3.0 }, DoseNotificationLevels.ReadTable().For(siteId, DoseReport.Fluoroscopy));
    }

    [Fact]
    public void Only_an_administrator_sets_a_sites_levels()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        try
        {
            GlobalConfig.currentUser = new User { UserId = 41, Username = "phys", AccessLevel = AccessLevels.Physicist };
            Assert.Throws<UnauthorizedAccessException>(() => DoseNotificationLevels.SetForSite(site.SiteID!.Value, DoseReport.Ct, new[] { 1000.0 }));
            Assert.Contains("DoseSiteNotificationLevels", (IEnumerable<string>)Olympus.Sync.Contracts.AdministratorTables.Tables);   // the service refuses it too
        }
        finally { GlobalConfig.currentUser = null; }
    }

    // ------------------------------------------------------------------ DOS.08 notification records

    [AvaloniaFact]
    public void A_report_above_a_level_counts_as_not_notified_until_someone_is_recorded_as_told()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var siteId = site.SiteID!.Value;
        var id = Save(siteId, "F-1", DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 1800);
        Save(siteId, "F-2", DoseReport.Fluoroscopy, DoseWorksheet.SkinDose, 600);
        DoseNotificationLevels.Set(DoseReport.Fluoroscopy, new[] { 1.0 });
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
        var page = new DosimetryViewModel();
        Assert.Equal(1, page.Filters.Chip(DosimetryViewModel.ChipNotNotified)!.Count);
        page.Selected = page.Items.Single(i => i.Report.Id == id);
        Assert.True(page.SelectedShowsNotifications);
        Assert.True(page.SelectedIsNotNotified);

        page.NewNotificationRecipient = DoseReportNotifications.ReferringPhysician;
        page.NewNotificationMethod = "Phone";
        page.RecordNotificationCommand.Execute(null);

        Assert.Equal(0, page.Filters.Chip(DosimetryViewModel.ChipNotNotified)!.Count);
        var told = DoseReportNotifications.ForReports(new[] { id })[id];
        Assert.Single(told);
        Assert.Equal("Phone", told[0].Method);
        Assert.Equal(DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            page.Items.Single(i => i.Report.Id == id).NotifiedText);

        DoseReports.Delete(id);
        Assert.False(DoseReportNotifications.ForReports(new[] { id }).ContainsKey(id));
        }
        finally { GlobalConfig.currentUser = null; }
    }

    [Fact]
    public void A_notification_needs_a_known_recipient_and_method()
    {
        Assert.NotNull(DoseReportNotifications.Problem(new DoseNotificationRecord(null, 1, "", DateTime.Today, "Phone", null)));
        Assert.NotNull(DoseReportNotifications.Problem(new DoseNotificationRecord(null, 1, "Patient", DateTime.Today, "Pigeon", null)));
        Assert.Null(DoseReportNotifications.Problem(new DoseNotificationRecord(null, 1, "Patient", DateTime.Today, "Letter", null)));
    }

    // ------------------------------------------------------------------ DOS.07 exam presets

    [Fact]
    public void A_preset_keeps_only_the_methods_worksheet_values_and_replaces_one_of_the_same_name()
    {
        using var db = TestDatabase.Create();
        var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["ctdi"] = "12", ["length"] = "40", ["phantom"] = "32", ["mrn"] = "SECRET", ["ap"] = " "
        };
        var preset = DoseExamPresets.FromWorksheet("Adult head CT", DoseReport.Ct, DoseWorksheet.CtDlp, inputs);
        Assert.False(preset.Inputs.ContainsKey("mrn"));
        Assert.False(preset.Inputs.ContainsKey("ap"));
        Assert.Equal("12", preset.Inputs["ctdi"]);

        DoseExamPresets.Save(preset);
        DoseExamPresets.Save(preset with { Name = "adult head ct", Inputs = new Dictionary<string, string?> { ["ctdi"] = "15" } });
        var all = DoseExamPresets.GetAll();
        Assert.Single(all);
        Assert.Equal("15", all[0].Inputs["ctdi"]);

        Assert.NotNull(DoseExamPresets.Problem(preset with { Name = "  " }));
        DoseExamPresets.Delete(all[0].Id!.Value);
        Assert.Empty(DoseExamPresets.GetAll());
    }

    // ------------------------------------------------------------------ DOS.09 Export List, DOS.13 Compare Reports

    private static DoseReportDisplay Display(DoseReport r, double[] levels) =>
        new(r, "North Clinic", Array.Empty<Units>()) { Level = DoseNotificationLevels.Check(r, levels) };

    [Fact]
    public void The_list_export_has_no_patient_name_and_only_the_last_four_mrn_characters()
    {
        var r = new DoseReport
        {
            PatientMrn = "MRN-123456", PatientName = "Jane Doe", ExamType = DoseReport.Fluoroscopy, ExamDate = new DateTime(2026, 9, 2),
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.SkinDose] = 1800 }
        };
        var row = DosimetryViewModel.ListCsvRows(new[] { Display(r, new[] { 1.0 }) }).Single();
        Assert.Equal(DosimetryViewModel.ListCsvHeaders.Length, row.Length);
        Assert.Equal("3456", row[3]);
        Assert.DoesNotContain(row, v => v?.Contains("Jane", StringComparison.Ordinal) == true);
        Assert.Equal("Above level", row[7]);
        Assert.Equal("Not notified", row[8]);
    }

    [Fact]
    public void Compare_reports_puts_each_value_used_and_result_side_by_side()
    {
        DoseReport Ct(string ctdi, double dlp) => new()
        {
            PatientMrn = "C-1", ExamType = DoseReport.Ct, Method = DoseWorksheet.CtDlp, ExamDate = new DateTime(2026, 9, 2),
            Inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["ctdi"] = ctdi, ["length"] = "40" },
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.Dlp] = dlp }
        };
        var (items, fields) = DoseCompareViewModel.Build(new[] { Display(Ct("10", 400), Array.Empty<double>()), Display(Ct("12", 480), Array.Empty<double>()) });
        Assert.Equal(2, items.Count);
        Assert.Contains(fields, f => f.Key == "In:ctdi" && f.Group == DoseCompareViewModel.ValuesGroup);
        Assert.Contains(fields, f => f.Key == "Out:" + DoseWorksheet.Dlp);
        Assert.Equal("10", items[0].Values["In:ctdi"]);
        Assert.Equal("12", items[1].Values["In:ctdi"]);
    }

    // ------------------------------------------------------------------ DOS.01 fetal dose letter

    [Theory]
    [InlineData(12, "Below 50 mGy")]
    [InlineData(70, "Between 50 and 100 mGy")]
    [InlineData(150, "At 100 mGy or more")]
    public void The_fetal_dose_letter_gives_the_context_of_its_dose_band(double dose, string context)
    {
        var report = new DoseReport
        {
            PatientMrn = "P-1", PatientName = "Ann Lee", ExamType = DoseReport.Fetal, ExamDate = new DateTime(2026, 9, 2), Physicist = "Dr Physicist",
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.FetalDose] = dose }
        };
        var physician = FetalDoseLetters.Draft(report, "North Clinic", FetalDoseLetters.Physician)!;
        Assert.Contains(context, physician.Body);
        Assert.Contains("MRN P-1", physician.Body);
        Assert.Contains("North Clinic", physician.Body);
        var patient = FetalDoseLetters.Draft(report, null, FetalDoseLetters.Patient)!;
        Assert.StartsWith("Dear Ann Lee", patient.Body);
        Assert.DoesNotContain("ICRP", patient.Body);
        report.Results = new Dictionary<string, double?>();
        Assert.Null(FetalDoseLetters.Draft(report, null, FetalDoseLetters.Patient));
    }

    // ------------------------------------------------------------------ DOS.02 patient history

    [Fact]
    public void The_patient_history_totals_the_exam_types_dose_over_twelve_months_with_this_report()
    {
        var day = new DateTime(2026, 10, 1);
        DoseReport Fluoro(int id, double mgy, DateTime date) => new()
        {
            Id = id, PatientMrn = "F-1", ExamType = DoseReport.Fluoroscopy, ExamDate = date,
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.SkinDose] = mgy }
        };
        var earlier = new[] { Fluoro(1, 1200, day.AddDays(-30)), Fluoro(2, 900, day.AddMonths(-14)), Fluoro(3, 999, day) };
        var now = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.SkinDose] = 1000 };

        var history = DosePatientHistory.Build(earlier, currentId: 3, DoseReport.Fluoroscopy, day, now, new[] { 2.0 });

        Assert.True(history.HasEarlier);
        Assert.Equal(3, history.Rows.Count);   // this report + the two others
        Assert.Contains("over 2 reports", history.TotalText);
        Assert.True(history.TotalReachesLevel);   // 1.2 + 1.0 Gy ≥ 2 Gy
        Assert.Same(DoseHistorySummary.None, DosePatientHistory.Build(Array.Empty<DoseReport>(), null, DoseReport.Ct, day, now, Array.Empty<double>()));
    }

    // ------------------------------------------------------------------ DOS.14 radiography reference lines

    [Fact]
    public void A_radiograph_names_its_projection_and_is_compared_with_its_typical_value()
    {
        Assert.Equal("Lumbar spine LAT", RadiographyReferenceLevels.For(" lumbar spine lateral ")!.Projection);
        Assert.Null(RadiographyReferenceLevels.For("Knee AP"));
        var report = new DoseReport
        {
            ExamType = DoseReport.Radiography,
            Inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.ProjectionKey] = "Abdomen AP" },
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.EsdPerExposure] = 12 }
        };
        Assert.Contains("(above)", RadiographyReferenceLevels.Compare(report));
    }

    // ------------------------------------------------------------------ DOS.03 skin dose map

    [Fact]
    public void A_beam_from_below_puts_the_peak_on_the_back_and_two_opposite_beams_split_it()
    {
        var pa = SkinDoseMaps.Build(new[] { new SkinDoseEvent(0, 0, 1000, KapGyCm2: 10) });
        Assert.Equal("posterior", SkinDoseMaps.RegionName(pa.PeakAngleDeg));
        Assert.InRange(pa.PeakMgy, 900, 1000);   // (60/64)² inverse square × 1.35 backscatter × 0.8 table: 949 mGy
        Assert.Contains("Estimate", pa.AssumptionsText);

        var both = SkinDoseMaps.Build(new[] { new SkinDoseEvent(0, 0, 1000), new SkinDoseEvent(90, 0, 1000), new SkinDoseEvent(double.NaN, 0, 5) });
        Assert.Equal(2, both.EventCount);
        Assert.Equal(1, both.SkippedEvents);
        Assert.Contains("lateral", SkinDoseMaps.RegionName(90));
        Assert.Equal("anterior", SkinDoseMaps.RegionName(-175));
    }

    [Fact]
    public void Skin_dose_events_survive_storing_with_a_report()
    {
        var events = new[] { new SkinDoseEvent(-30.5, 20, 12.25, 3.5, 60), new SkinDoseEvent(0, 0, 1) };
        var parsed = SkinDoseMaps.Parse(SkinDoseMaps.Format(events));
        Assert.Equal(events, parsed);
        Assert.Empty(SkinDoseMaps.Parse("nonsense;1,2"));
    }

    [Fact]
    public void A_projection_rdsr_gives_its_irradiation_events_age_and_weight()
    {
        DicomDataset Event(double primary, double secondary, double doseGy, double dapGym2) => SyntheticRdsr.Container("113706", "Irradiation Event X-Ray Data", new[]
        {
            SyntheticRdsr.Num("112011", "Positioner Primary Angle", primary, "deg"),
            SyntheticRdsr.Num("112012", "Positioner Secondary Angle", secondary, "deg"),
            SyntheticRdsr.Num("122130", "Dose Area Product", dapGym2, "Gy.m2"),
            SyntheticRdsr.Num("113738", "Dose (RP)", doseGy, "Gy"),
            SyntheticRdsr.Num("113737", "Distance Source to Reference Point", 600, "mm"),
        });
        var ds = SyntheticRdsr.Ct("1.2.3.4.5", Array.Empty<SyntheticRdsr.Acquisition>());
        ds.AddOrUpdate(DicomTag.PatientAge, "045Y");
        ds.AddOrUpdate(DicomTag.PatientWeight, "72.5");
        var content = ds.GetSequence(DicomTag.ContentSequence).Items.ToList();
        content.Add(Event(-30, 10, 0.5, 0.002));
        content.Add(Event(0, 0, 0.25, 0.001));
        ds.AddOrUpdate(new DicomSequence(DicomTag.ContentSequence, content.ToArray()));

        var study = RdsrReader.Read(ds)!;
        Assert.Equal(45, study.PatientAgeYears);
        Assert.Equal(72.5, study.PatientWeightKg);
        Assert.Equal(2, study.IrradiationEvents.Count);
        var first = study.IrradiationEvents[0];
        Assert.Equal(-30, first.PrimaryAngleDeg);
        Assert.Equal(500, first.KarMgy, 6);
        Assert.Equal(60, first.SourceToIrpCm!.Value, 6);
        Assert.Equal(1.5, RdsrStudy.AgeYears("018M")!.Value, 6);
        Assert.Null(RdsrStudy.AgeYears("old"));
    }
}
