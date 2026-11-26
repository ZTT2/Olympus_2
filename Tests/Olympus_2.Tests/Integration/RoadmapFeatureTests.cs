using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using TestResult = Olympus_2.Models.Testing.TestResult;

namespace Olympus_2.Tests.Integration;

/// <summary>Audit trail, signing and amendments, failed-test follow-up, starting from the last test, contacts, search,
/// QC checklists, dosimetry, meter import, CSV export and site visits.</summary>
public class RoadmapFeatureTests
{
    private static Units UnitAt(string name, string serial)
    {
        var siteId = TestingTestData.AddSite(name);
        return TestingTestData.AddUnit(siteId, Modalities.XRayRoom, "Siemens", "Ysio", serial, null);
    }

    private static TestSession Completed(Units unit, DateTime date, double scale = 1.0) =>
        TestingTestData.CompleteSession(unit, date, scale);

    // ------------------------------------------------------------------ audit trail

    [Fact]
    public void Editing_a_session_writes_the_changed_fields_to_the_audit_trail()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Audit Site", "AUD-1");
        var session = Completed(unit, new DateTime(2026, 3, 1));
        var sessionKey = session.Id!.Value.ToString();

        var fresh = TestManager.GetSession(session.Id!.Value)!;
        fresh.Notes = "Recheck the collimator";
        TestManager.SaveSession(fresh);

        var entries = AuditTrail.For("TestSession", sessionKey);
        Assert.Contains(entries, e => e.Action == AuditTrail.Created);
        var notes = Assert.Single(entries, e => e.Field == "Notes");
        Assert.Equal("Recheck the collimator", notes.NewValue);
        Assert.Null(notes.OldValue);
    }

    [Fact]
    public void Saving_without_changes_writes_no_audit_entries()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Quiet Site", "AUD-2");
        var session = Completed(unit, new DateTime(2026, 3, 2));
        var before = AuditTrail.For("TestSession", session.Id!.Value.ToString()).Count;

        TestManager.SaveSession(TestManager.GetSession(session.Id!.Value)!);

        Assert.Equal(before, AuditTrail.For("TestSession", session.Id!.Value.ToString()).Count);
    }

    [Fact]
    public void A_unit_edit_records_the_serial_number_change()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Unit Audit Site", "OLD-SN");
        var stored = EquipmentManager.GetUnit(unit.id!.Value)!;
        stored.SerialNumber = "NEW-SN";
        EquipmentManager.EditUnit(stored);

        var change = Assert.Single(AuditTrail.For("Unit", unit.id!.Value.ToString()), e => e.Field == "SerialNumber");
        Assert.Equal("OLD-SN", change.OldValue);
        Assert.Equal("NEW-SN", change.NewValue);
    }

    // ------------------------------------------------------------------ signing and amendments

    [Fact]
    public void Only_a_completed_test_can_be_signed_and_only_once()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Sign Site", "SGN-1");
        var draft = Completed(unit, new DateTime(2026, 3, 3), 1.0);
        var session = TestManager.GetSession(draft.Id!.Value)!;
        session.Status = TestSession.Draft;
        TestManager.SaveSession(session);

        Assert.Throws<InvalidOperationException>(() => TestManager.Sign(session.Id!.Value, "Dr Test", "DABR"));

        var complete = TestManager.GetSession(draft.Id!.Value)!;
        complete.Status = TestSession.Complete;
        TestManager.SaveSession(complete);
        TestManager.Sign(complete.Id!.Value, "Dr Test", "DABR", new DateTime(2026, 3, 4));
        Assert.Throws<InvalidOperationException>(() => TestManager.Sign(complete.Id!.Value, "Dr Test", "DABR"));

        var signed = TestManager.GetSession(complete.Id!.Value)!;
        Assert.True(signed.IsSigned);
        Assert.Equal("Dr Test", signed.SignedBy);
    }

    [Fact]
    public void A_signed_test_needs_a_reason_to_change_and_the_change_bumps_its_version()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Lock Site", "LCK-1");
        var session = Completed(unit, new DateTime(2026, 3, 5));
        TestManager.Sign(session.Id!.Value, "Dr Test", "DABR", new DateTime(2026, 3, 5));

        var locked = TestManager.GetSession(session.Id!.Value)!;
        locked.Notes = "Changed after sign-off";
        Assert.Throws<InvalidOperationException>(() => TestManager.SaveSession(locked));

        locked.AmendmentReason = "Transcription error in the HVL reading";
        TestManager.SaveSession(locked);

        var amended = TestManager.GetSession(session.Id!.Value)!;
        Assert.Equal(2, amended.Version);
        Assert.True(amended.IsSigned);
        Assert.Equal("Dr Test", amended.SignedBy);
        var reason = Assert.Single(AuditTrail.For("TestSession", session.Id!.Value.ToString()), e => e.Field == "Reason");
        Assert.Equal("Transcription error in the HVL reading", reason.NewValue);
    }

    [Fact]
    public void A_signed_test_cannot_be_deleted()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Keep Site", "KEP-1");
        var session = Completed(unit, new DateTime(2026, 3, 6));
        TestManager.Sign(session.Id!.Value, "Dr Test", "DABR");

        Assert.Throws<InvalidOperationException>(() => TestManager.DeleteSession(session.Id!.Value));
        Assert.NotNull(TestManager.GetSession(session.Id!.Value));
    }

    // ------------------------------------------------------------------ failed tests and retests

    [Fact]
    public void Failed_results_open_issues_and_a_retest_holds_only_the_failed_items()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Issue Site", "ISS-1");
        var session = Completed(unit, new DateTime(2026, 3, 7), scale: 3.0);
        var stored = TestManager.GetSession(session.Id!.Value)!;
        var failed = stored.Results.Count(r => r.Status == TestStatus.Fail);
        Assert.True(failed > 0, "The scaled-up session should contain failures for this test.");

        var open = TestIssues.Get(unit.id!.Value);
        Assert.Equal(failed, open.Count);
        Assert.All(open, i => Assert.True(i.IsOpen));

        var retest = TestSessionFactory.CreateRetest(stored, new DateTime(2026, 3, 8));
        Assert.NotNull(retest);
        Assert.Equal(failed, retest!.Results.Count);
        Assert.Equal(session.Id, retest.RetestOfSessionId);
        Assert.All(retest.Results, r => Assert.Null(r.ResultValue));
    }

    [Fact]
    public void An_issue_can_be_assigned_then_resolved_and_the_resolution_is_kept()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Resolve Site", "RES-1");
        Completed(unit, new DateTime(2026, 3, 9), scale: 3.0);
        var issue = TestIssues.Get(unit.id!.Value).First();
        Assert.Throws<ArgumentException>(() => TestIssues.Resolve(issue.Id, "  ", DateTime.Now));

        TestIssues.Update(issue.Id, TestIssues.Critical, "Jordan Lee", new DateTime(2026, 3, 10));
        TestIssues.Resolve(issue.Id, "Replaced the detector and retested", new DateTime(2026, 3, 12));

        var closed = TestIssues.Get(unit.id!.Value, includeResolved: true).Single(i => i.Id == issue.Id);
        Assert.False(closed.IsOpen);
        Assert.Equal(TestIssues.Critical, closed.Severity);
        Assert.Equal("Jordan Lee", closed.Responsible);
        Assert.Equal("Replaced the detector and retested", closed.Resolution);
        Assert.Throws<InvalidOperationException>(() => TestIssues.Resolve(issue.Id, "again", DateTime.Now));
    }

    [Fact]
    public void Resolving_an_issue_without_describing_the_fix_is_refused()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Blank Fix Site", "BLK-1");
        Completed(unit, new DateTime(2026, 3, 9), scale: 3.0);
        var issue = TestIssues.Get(unit.id!.Value).First();
        Assert.Throws<ArgumentException>(() => TestIssues.Resolve(issue.Id, "  ", DateTime.Now));
    }

    // ------------------------------------------------------------------ starting from the last test

    [Fact]
    public void A_new_session_starts_from_the_last_completed_values()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var unit = UnitAt("Prefill Site", "PRE-1");
        var last = Completed(unit, new DateTime(2026, 2, 1));
        var lastResults = TestManager.GetSession(last.Id!.Value)!.Results;
        var (assignment, resolved) = TestingTestData.Resolve(unit);

        var draft = TestSessionFactory.StartFromLast(unit.id!.Value, new DateTime(2026, 3, 1), null, assignment);

        Assert.NotNull(draft);
        Assert.Equal(TestSession.Draft, draft!.Status);
        Assert.Equal(resolved.TestList.Count, draft.Results.Count);
        var first = draft.Results.Single(r => r.TestId == lastResults[0].TestId);
        Assert.Equal(lastResults[0].Inputs, first.Inputs);
        Assert.Null(first.ResultValue);
        Assert.Equal(lastResults[0].ResultValue, first.PreviousValue);
        Assert.Equal(TestStatus.Incomplete, first.Status);
    }

    [Fact]
    public void A_unit_with_no_completed_test_has_nothing_to_start_from()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var unit = UnitAt("Empty Site", "EMP-1");
        Assert.Null(TestSessionFactory.StartFromLast(unit.id!.Value, DateTime.Today, null, TestingTestData.Resolve(unit).Assignment));
    }

    [Theory]
    [InlineData(100.0, 109.0, false)]
    [InlineData(100.0, 111.0, true)]
    [InlineData(100.0, 89.0, true)]
    [InlineData(0.0, 5.0, false)]
    [InlineData(null, 5.0, false)]
    public void Drift_is_flagged_only_beyond_ten_percent(double? previous, double? current, bool expected)
    {
        Assert.Equal(expected, TestSessionFactory.IsSharpChange(previous, current));
    }

    // ------------------------------------------------------------------ contacts

    [Fact]
    public void Contacts_are_checked_and_only_one_is_primary_per_site()
    {
        using var db = TestDatabase.Create();
        var siteId = TestingTestData.AddSite("Contact Site");

        Assert.NotNull(SiteContacts.Problem(new SiteContact { SiteId = siteId, Name = " " }));
        Assert.NotNull(SiteContacts.Problem(new SiteContact { SiteId = siteId, Name = "A", Email = "not-an-email" }));
        Assert.NotNull(SiteContacts.Problem(new SiteContact { SiteId = siteId, Name = "A", Phone = "123" }));
        Assert.Null(SiteContacts.Problem(new SiteContact { SiteId = siteId, Name = "Ana", Email = "ana@example.org", Phone = "555-123-4567" }));

        var first = SiteContacts.Save(new SiteContact { SiteId = siteId, Name = "Ana", IsPrimary = true });
        var second = SiteContacts.Save(new SiteContact { SiteId = siteId, Name = "Ben", IsPrimary = true });

        var contacts = SiteContacts.ForSite(siteId);
        Assert.Equal(2, contacts.Count);
        Assert.Equal(second, contacts.Single(c => c.IsPrimary).Id);
        Assert.False(contacts.Single(c => c.Id == first).IsPrimary);
    }

    [Fact]
    public void A_deleted_contact_is_removed_and_logged()
    {
        using var db = TestDatabase.Create();
        var siteId = TestingTestData.AddSite("Delete Contact Site");
        var id = SiteContacts.Save(new SiteContact { SiteId = siteId, Name = "Cara" });

        SiteContacts.Delete(id);

        Assert.Empty(SiteContacts.ForSite(siteId));
        Assert.Contains(AuditTrail.For("SiteContact", id.ToString()), e => e.Action == AuditTrail.Deleted && e.OldValue == "Cara");
    }

    // ------------------------------------------------------------------ search

    [Fact]
    public void Search_finds_a_unit_by_serial_number_and_a_site_by_name()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        var unit = UnitAt("Searchable General", "FIND-ME-99");

        Assert.Contains(GlobalSearch.Find("find-me"), h => h.Kind == "Unit" && h.Id == unit.id);
        Assert.Contains(GlobalSearch.Find("searchable"), h => h.Kind == "Site");
        Assert.Empty(GlobalSearch.Find("no such thing 12345"));
    }

    [Fact]
    public void Search_requires_every_word_to_match()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        UnitAt("Two Word Site", "WORD-7");
        Assert.Empty(GlobalSearch.Find("word-7 nowhere"));
        Assert.NotEmpty(GlobalSearch.Find("two word"));
    }

    // ------------------------------------------------------------------ CSV

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("-2.1", "-2.1")]
    [InlineData(null, "")]
    public void Csv_fields_are_quoted_and_protected_from_formulas(string? input, string expected)
    {
        Assert.Equal(expected, CsvWriter.Field(input));
    }

    [Fact]
    public void Csv_builds_a_header_and_rows()
    {
        var csv = CsvWriter.Build(new[] { "A", "B" }, new[] { new string?[] { "1", "x,y" } });
        Assert.Equal("A,B\n1,\"x,y\"\n".Replace("\n", Environment.NewLine), csv);
    }

    // ------------------------------------------------------------------ QC checklists

    [Fact]
    public void A_daily_check_is_due_until_recorded_and_missed_when_yesterday_was_skipped()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("QC Site", "QC-1");
        var checkId = QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Frequency = QcCheck.Daily, Name = "Water phantom CT number", LowLimit = -5, HighLimit = 5, Units = "HU",
            CreatedDate = DateTime.Today.AddDays(-5)
        });
        var today = DateTime.Today;

        var due = Assert.Single(QualityControl.DueFor(unit.id!.Value, today));
        Assert.Equal(QcDueState.Missed, due.State);

        QualityControl.Record(checkId, today.AddDays(-1), 0, "Tech A");
        Assert.Equal(QcDueState.Due, Assert.Single(QualityControl.DueFor(unit.id!.Value, today)).State);

        QualityControl.Record(checkId, today, 1.5, "Tech A");
        Assert.Equal(QcDueState.Done, Assert.Single(QualityControl.DueFor(unit.id!.Value, today)).State);
    }

    [Fact]
    public void A_value_outside_its_limits_is_marked_fail_and_listed()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Limits Site", "LIM-1");
        var checkId = QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Name = "Noise", LowLimit = 0, HighLimit = 2.5, Units = "HU"
        });

        var pass = QualityControl.Record(checkId, DateTime.Today, 2.0, "Tech");
        var fail = QualityControl.Record(checkId, DateTime.Today, 3.1, "Tech");

        Assert.Equal(QualityControl.Pass, pass.Status);
        Assert.Equal(QualityControl.Fail, fail.Status);
        Assert.Contains(QualityControl.OutOfLimit(unit.id!.Value, DateTime.Today.AddDays(-7)), r => r.Id == fail.Id);
    }

    [Fact]
    public void A_check_without_limits_is_recorded_not_judged()
    {
        var check = new QcCheck { Name = "Visual inspection" };
        Assert.Equal(QualityControl.Recorded, QualityControl.Evaluate(check, 1));
        Assert.Equal("not judged", check.LimitText);
    }

    [Fact]
    public void A_weekly_check_is_done_for_the_whole_week_and_missed_when_last_week_was_empty()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Weekly Site", "WK-1");
        var checkId = QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Frequency = QcCheck.Weekly, Name = "Mammography phantom image",
            CreatedDate = DateTime.Today.AddDays(-14)
        });
        var monday = QualityControl.StartOfWeek(DateTime.Today);
        var thisWeekend = monday.AddDays(6);

        Assert.Equal(QcDueState.Missed, Assert.Single(QualityControl.DueFor(unit.id!.Value, thisWeekend)).State);

        QualityControl.Record(checkId, monday.AddDays(-7), null, "Tech");
        QualityControl.Record(checkId, thisWeekend, null, "Tech");
        Assert.Equal(QcDueState.Done, Assert.Single(QualityControl.DueFor(unit.id!.Value, monday.AddDays(6))).State);
    }

    [Fact]
    public void A_retired_check_leaves_the_checklist_but_keeps_its_history()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Retire Site", "RET-1");
        var checkId = QualityControl.AddCheck(new QcCheck { UnitId = unit.id!.Value, Name = "Old check" });
        QualityControl.Record(checkId, DateTime.Today, null, "Tech");

        QualityControl.Retire(checkId);

        Assert.Empty(QualityControl.ChecksFor(unit.id!.Value));
        Assert.Single(QualityControl.History(checkId));
    }

    [Fact]
    public void A_check_with_its_low_limit_above_its_high_limit_is_refused()
    {
        var problem = QualityControl.Problem(new QcCheck { Name = "x", LowLimit = 5, HighLimit = 1 });
        Assert.NotNull(problem);
    }

    // ------------------------------------------------------------------ dosimetry

    [Fact]
    public void Radiograph_entrance_dose_follows_the_inverse_square_law()
    {
        // 0.01 mGy/mAs at 100 cm, 100 mAs, skin at 50 cm, backscatter 1.3:  0.01 × 100 × 4 × 1.3 = 5.2 mGy
        var dose = DoseCalculator.RadiographEntranceSurfaceDoseMgy(0.01, 100, 100, 50, 1.3);
        Assert.Equal(5.2, dose, 6);
    }

    [Fact]
    public void Fluoroscopy_entrance_dose_is_rate_times_time_with_the_same_distance_law()
    {
        // 20 mGy/min at 100 cm, 5 min, skin at 50 cm, backscatter 1.0: 20 × 5 × 4 = 400 mGy
        Assert.Equal(400, DoseCalculator.FluoroscopyEntranceSurfaceDoseMgy(20, 5, 100, 50, 1.0), 6);
    }

    [Fact]
    public void CT_dose_length_product_and_effective_dose_use_the_region_factor()
    {
        var dlp = DoseCalculator.DoseLengthProductMgyCm(10, 30);
        Assert.Equal(300, dlp, 6);
        Assert.Equal(0.015 * 300, DoseCalculator.CtEffectiveDoseMsv(dlp, "Abdomen")!.Value, 9);
        Assert.Null(DoseCalculator.CtEffectiveDoseMsv(dlp, "Foot"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Dose_inputs_must_be_positive(double bad)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DoseCalculator.RadiographEntranceSurfaceDoseMgy(bad, 100, 100, 50, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => DoseCalculator.DoseLengthProductMgyCm(bad, 10));
    }

    [Fact]
    public void A_dose_report_is_saved_for_a_site_with_its_units_and_read_back()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Dose Site", "DOSE-1");
        var report = new DoseReport
        {
            SiteId = unit.SiteID!.Value, PatientMrn = "MRN-0042", PatientName = "Test Patient", ExamType = DoseReport.Ct,
            ExamDate = DateTime.Today.AddDays(-1), Physicist = "Dr Test", Notes = "Abdomen-pelvis"
        };
        report.Inputs["Region"] = "Abdomen";
        report.Results["DLP (mGy·cm)"] = 300;
        report.UnitIds.Add(unit.id!.Value);

        var id = DoseReports.Save(report);

        var stored = Assert.Single(DoseReports.ForSites(new[] { unit.SiteID!.Value }));
        Assert.Equal(id, stored.Id);
        Assert.Equal("MRN-0042", stored.PatientMrn);
        Assert.Equal(300.0, stored.Results["DLP (mGy·cm)"]);
        Assert.Equal(new[] { unit.id!.Value }, stored.UnitIds);
    }

    [Fact]
    public void A_dose_report_cannot_name_a_unit_from_another_site()
    {
        using var db = TestDatabase.Create();
        var here = UnitAt("Home Site", "HOME-1");
        var there = UnitAt("Other Site", "AWAY-1");
        var report = new DoseReport
        {
            SiteId = here.SiteID!.Value, PatientMrn = "MRN-1", ExamType = DoseReport.Radiography
        };
        report.UnitIds.Add(there.id!.Value);

        Assert.Throws<ArgumentException>(() => DoseReports.Save(report));
    }

    [Fact]
    public void Dose_reports_for_other_sites_are_not_returned()
    {
        using var db = TestDatabase.Create();
        var a = UnitAt("Site A", "A-1");
        var b = UnitAt("Site B", "B-1");
        DoseReports.Save(new DoseReport { SiteId = a.SiteID!.Value, PatientMrn = "1", ExamType = DoseReport.Fetal });

        Assert.Empty(DoseReports.ForSites(new[] { b.SiteID!.Value }));
        Assert.Empty(DoseReports.ForSites(Array.Empty<int>()));
    }

    // ------------------------------------------------------------------ meter import

    [Fact]
    public void A_meter_csv_is_read_by_column_name_in_any_order()
    {
        var result = MeterImport.Parse("Parameter,Result,Unit\n\"HVL, first\",2.84,mm Al\nDose,,mGy\n");
        Assert.Equal(2, result.Readings.Count);
        Assert.Equal("HVL, first", result.Readings[0].Name);
        Assert.Equal(2.84, result.Readings[0].Value);
        Assert.Null(result.Readings[1].Value);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void A_line_that_is_not_a_number_is_reported_not_dropped_silently()
    {
        var result = MeterImport.Parse("Name,Value\nKVp,80\nDose,abc\n");
        Assert.Single(result.Readings);
        Assert.Contains(result.Warnings, w => w.Contains("abc"));
    }

    [Fact]
    public void A_file_without_the_needed_columns_is_refused_with_a_message()
    {
        var result = MeterImport.Parse("alpha,beta\n1,2\n");
        Assert.Empty(result.Readings);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public void Readings_fill_matching_results_and_unmatched_names_are_returned()
    {
        using var db = TestDatabase.Create();
        var unit = UnitAt("Import Site", "IMP-1");
        var session = Completed(unit, new DateTime(2026, 3, 11));
        var stored = TestManager.GetSession(session.Id!.Value)!;
        var name = stored.Results[0].TestName;

        var unmatched = MeterImport.Apply(stored, new[]
        {
            new MeterReading(name, 1.23, null),
            new MeterReading("Nothing like this", 9, null),
        });

        Assert.Equal(1.23, stored.Results[0].ResultValue);
        Assert.Equal(new[] { "Nothing like this" }, unmatched);
    }

    // ------------------------------------------------------------------ site visits

    [Fact]
    public void A_site_visit_plan_lists_units_due_in_the_window_and_none_for_other_sites()
    {
        using var db = TestDatabase.Create();
        var here = UnitAt("Visit Site", "VIS-1");
        var other = UnitAt("Elsewhere Site", "ELS-1");
        var plan = SiteVisit.Plan(here.SiteID!.Value, DateTime.Today);

        Assert.Contains(plan, item => item.Unit.id == here.id);
        Assert.All(plan, item => Assert.Equal(here.SiteID, item.Unit.SiteID));
        Assert.DoesNotContain(plan, item => item.Unit.id == other.id);
        Assert.Contains("Serial number", SiteVisit.ToCsv(plan));
    }
}
