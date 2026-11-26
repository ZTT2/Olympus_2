using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>
/// WP-03d: fields that were saved but not audited (A05-02 class, A04-13), dose report fields (M03-8, N6), the standard test interval
/// (M03-6), retest links (M04-5) and renaming the scan setting of a series on a signed test (M03-4).
/// </summary>
public class AuditCompletenessTests
{
    private static List<AuditEntry> For(string entity, int id) => AuditTrail.For(entity, id.ToString());

    [Fact]
    public void Every_edited_unit_field_is_audited()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        unit.ModelNumber = "M-100";
        unit.LocalID = "XR-3";
        unit.Department = "Emergency";
        unit.PhotoPath = "Images/Units/photo.jpg";
        unit.Notes = "Moved in March";

        EquipmentManager.EditUnit(unit);

        var audit = For("Unit", unit.id!.Value);
        Assert.Contains(audit, e => e.Field == "ModelNumber" && e.NewValue == "M-100");
        Assert.Contains(audit, e => e.Field == "LocalID" && e.NewValue == "XR-3");
        Assert.Contains(audit, e => e.Field == "Department" && e.OldValue == "Radiology" && e.NewValue == "Emergency");
        Assert.Contains(audit, e => e.Field == "Photopath" && e.NewValue == "Images/Units/photo.jpg");
        Assert.Contains(audit, e => e.Field == "Notes" && e.NewValue == "Moved in March");
    }

    [Fact]
    public void A_changed_site_photo_is_audited()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        site.PhotoPath = "Images/Sites/front.jpg";

        EquipmentManager.EditSite(site);

        Assert.Contains(For("Site", site.SiteID!.Value), e => e.Field == "Photopath" && e.NewValue == "Images/Sites/front.jpg");
    }

    [Fact]
    public void A_changed_qc_check_unit_is_audited()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var check = new QcCheck { UnitId = unit.id!.Value, Name = "Daily output", Frequency = QcCheck.Daily, Units = "mGy" };
        var id = QualityControl.AddCheck(check);
        check.Units = "µGy";

        QualityControl.UpdateCheck(check);

        Assert.Contains(For("QcCheck", id), e => e.Field == "Units" && e.OldValue == "mGy" && e.NewValue == "µGy");
    }

    [Fact]
    public void A_dose_report_save_audits_every_changed_field_but_never_the_patient()
    {
        using var db = TestDatabase.Create();
        var (north, first) = db.AddSiteAndUnit("North", "SN-N");
        var second = TestingTestData.AddUnit(north.SiteID!.Value, Modalities.XRayRoom, "GE", "XR", "SN-N2", null);
        var report = new DoseReport
        {
            SiteId = north.SiteID.Value, PatientMrn = "MRN-4411", PatientName = "Jane Patient", ExamDate = new DateTime(2026, 3, 2),
            Physicist = "Pat", Method = "Tables", Notes = "First", UnitIds = { first.id!.Value },
            Inputs = { ["kVp"] = "80", ["mAs"] = "10" }
        };
        var id = DoseReports.Save(report);

        report.Physicist = "Robin";
        report.Method = "Monte Carlo";
        report.Notes = "Second";
        report.UnitIds = [first.id.Value, second.id!.Value];
        report.Inputs = new(StringComparer.OrdinalIgnoreCase) { ["kVp"] = "90", ["mAs"] = "10", ["Distance"] = "100" };
        report.PatientName = "Jane Q Patient";
        report.PatientMrn = "MRN-4412";
        DoseReports.Save(report);

        var audit = For("DoseReport", id);
        Assert.Contains(audit, e => e.Field == "Physicist" && e.OldValue == "Pat" && e.NewValue == "Robin");
        Assert.Contains(audit, e => e.Field == "Method" && e.OldValue == "Tables" && e.NewValue == "Monte Carlo");
        Assert.Contains(audit, e => e.Field == "Notes" && e.OldValue is null && e.NewValue == "changed");
        Assert.DoesNotContain(AuditTrail.Recent(10000), e => (e.OldValue ?? "").Contains("First") || (e.NewValue ?? "").Contains("Second"));
        Assert.Contains(audit, e => e.Field == "Units" && e.OldValue == "S/N SN-N" && e.NewValue == "S/N SN-N; S/N SN-N2");
        Assert.Contains(audit, e => e.Field == "Input kVp" && e.OldValue == "80" && e.NewValue == "90");
        Assert.Contains(audit, e => e.Field == "Input Distance" && e.OldValue is null && e.NewValue == "100");
        Assert.DoesNotContain(audit, e => e.Field == "Input mAs");
        foreach (var e in AuditTrail.Recent(10000))
        foreach (var text in new[] { e.Field, e.OldValue, e.NewValue })
            Assert.False(text is not null && (text.Contains("Patient") || text.Contains("MRN-44")), $"Audit text names the patient: {e.Field}");
    }

    [Fact]
    public void A_dose_report_moved_to_another_site_records_the_site_names()
    {
        using var db = TestDatabase.Create();
        var (north, _) = db.AddSiteAndUnit("North", "SN-N");
        var (south, _) = db.AddSiteAndUnit("South", "SN-S");
        var report = new DoseReport { SiteId = north.SiteID!.Value, PatientMrn = "MRN-1", ExamDate = new DateTime(2026, 3, 2) };
        var id = DoseReports.Save(report);

        report.SiteId = south.SiteID!.Value;
        DoseReports.Save(report);

        Assert.Contains(For("DoseReport", id), e => e.Field == "Site" && e.OldValue == "North" && e.NewValue == "South");
    }

    [Fact]
    public void A_changed_standard_test_interval_is_audited_like_the_unit_override()
    {
        using var db = TestDatabase.Create();
        TestSchedule.SetInterval(Modalities.XRayRoom, 6);
        TestSchedule.SetInterval(Modalities.XRayRoom, 24);
        TestSchedule.SetInterval(Modalities.XRayRoom, 24);   // unchanged: no row

        var rows = AuditTrail.For("TestInterval", Modalities.XRayRoom);
        Assert.Equal(2, rows.Count);
        Assert.Equal("TestIntervalMonths", rows[0].Field);
        Assert.Equal("6", rows[0].OldValue);
        Assert.Equal("24", rows[0].NewValue);
        Assert.Equal(TestSchedule.DefaultIntervalMonths.ToString(), rows[1].OldValue);
    }

    [Fact]
    public void Linking_a_retest_writes_a_row_per_follow_up_and_refuses_another_units_session()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var other = TestingTestData.AddUnit(site.SiteID!.Value, Modalities.XRayRoom, "GE", "XR", "SN-2", null);
        var original = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1), scale: 3.0);
        var retest = TestingTestData.CompleteSession(unit, new DateTime(2026, 4, 1));
        var elsewhere = TestingTestData.CompleteSession(other, new DateTime(2026, 4, 1));
        var issues = TestIssues.Get(unit.id!.Value);

        Assert.Throws<InvalidOperationException>(() => TestIssues.LinkRetest(original.Id!.Value, elsewhere.Id!.Value));
        Assert.Throws<InvalidOperationException>(() => TestIssues.LinkRetest(original.Id!.Value, original.Id!.Value));
        Assert.All(TestIssues.Get(unit.id.Value), i => Assert.Null(i.RetestSessionId));

        var linked = TestIssues.LinkRetest(original.Id!.Value, retest.Id!.Value);

        Assert.Equal(issues.Count, linked);
        foreach (var issue in issues)
            Assert.Contains(For("TestIssue", issue.Id), e => e.Field == "RetestSession" && e.NewValue == "Annual survey, 2026-04-01");
    }

    [Fact]
    public void Renaming_the_scan_setting_of_a_series_on_a_signed_test_needs_a_reason_and_is_an_amendment()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 3, 1));
        var seriesId = ImageSeriesManagerTests.Register(unit.id!.Value, sessionId: session.Id);
        TestManager.Sign(session.Id!.Value, "Tester", "PhD");

        Assert.Throws<InvalidOperationException>(() => ImageSeriesManager.UpdateDetails(seriesId, "Renamed", null, null));
        Assert.Equal(ImageSeriesManagerTests.Acr, ImageSeriesManager.Get(seriesId)!.ScanSetting);

        ImageSeriesManager.UpdateDetails(seriesId, ImageSeriesManagerTests.Acr, "Described", null);   // no rename: no reason needed
        Assert.Equal("Described", ImageSeriesManager.Get(seriesId)!.Description);

        ImageSeriesManager.UpdateDetails(seriesId, "Renamed", "Described", null, "Setting was mislabelled");

        var audit = For("ImageSeries", seriesId);
        Assert.Contains(audit, e => e.Action == AuditTrail.Amended && e.Field == "ScanSetting" && e.NewValue == "Setting was mislabelled");
        Assert.Contains(audit, e => e.Field == "ScanSetting" && e.OldValue == ImageSeriesManagerTests.Acr && e.NewValue == "Renamed");
    }
}
