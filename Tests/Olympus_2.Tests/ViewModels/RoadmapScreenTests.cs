using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The screens for keyboard test entry, signing and amendments, retests, contacts, search, QC and dosimetry.</summary>
public class RoadmapScreenTests
{
    // ------------------------------------------------------------------ keyboard-first test entry

    [AvaloniaFact]
    public void Enter_order_on_the_legacy_protocol_runs_through_every_reading_and_skips_tests_not_performed()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, TestProtocolService.For(unit.Modality)!);
        var all = editor.Tests.SelectMany(t => t.Inputs).SelectMany(i => i.Readings).ToList();

        Assert.Same(all[1], editor.NextReading(all[0]));
        Assert.Null(editor.NextReading(all[^1]));

        // Marking the second test Not performed takes its readings out of the Enter order.
        var first = editor.Tests[0];
        var second = editor.Tests[1];
        second.NotPerformed = true;
        var afterFirst = editor.NextReading(first.Inputs[^1].Readings[^1]);
        Assert.DoesNotContain(afterFirst, second.Inputs.SelectMany(i => i.Readings));
        Assert.Same(editor.Tests[2].Inputs[0].Readings[0], afterFirst);
    }

    [AvaloniaFact]
    public void The_live_result_and_limits_sit_on_the_first_reading_of_each_test()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, TestProtocolService.For(unit.Modality)!);
        foreach (var test in editor.Tests)
        {
            Assert.True(test.Inputs[0].IsFirst);
            Assert.All(test.Inputs.Skip(1), i => Assert.False(i.IsFirst));
            Assert.Same(test, test.Inputs[0].Entry);
        }

        var hvl = editor.Tests.Single(t => t.Definition.Id == "hvl");
        hvl.Inputs[0].Value = "3.3";
        Assert.True(hvl.Inputs[0].Entry.IsPass);
        Assert.False(string.IsNullOrWhiteSpace(hvl.Inputs[0].Entry.LimitText));
    }

    // ------------------------------------------------------------------ previous values, copying and drift

    [AvaloniaFact]
    public void A_new_test_shows_the_previous_values_and_copies_them_only_into_empty_fields()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        var protocol = TestProtocolService.For(unit.Modality)!;
        TestingTestData.CompleteSession(unit, DateTime.Today.AddMonths(-11));

        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, protocol);
        Assert.True(editor.HasPrevious);
        Assert.True(editor.CanFillFromPrevious);
        var hvl = editor.Tests.Single(t => t.Definition.Id == "hvl");
        Assert.True(hvl.HasPrevious);
        Assert.StartsWith("Previous:", hvl.PreviousText);

        hvl.Inputs[0].Value = "9.9";                                     // typed before copying: kept
        editor.FillFromPreviousCommand.Execute(null);
        Assert.Equal("9.9", hvl.Inputs[0].Value);
        Assert.All(editor.Tests.Where(t => t != hvl).SelectMany(t => t.Inputs), i => Assert.False(string.IsNullOrWhiteSpace(i.Value)));
        Assert.True(editor.HasInfoMessage);

        // 9.9 against a previous value near 3 is far more than 10 %: flagged for a second look.
        Assert.True(hvl.IsSharpChange);
        Assert.Contains("since the previous test", hvl.ChangeText);
    }

    [AvaloniaFact]
    public void Meter_readings_fill_fields_by_label_or_by_a_single_reading_test_name()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, TestProtocolService.For(unit.Modality)!);
        var hvl = editor.Tests.Single(t => t.Definition.Id == "hvl");

        var (filled, unmatched) = editor.ApplyReadings(new[]
        {
            new MeterReading(hvl.Name, 3.1, "mm Al"),
            new MeterReading("No such reading", 1, null),
            new MeterReading("Empty", null, null),
        });

        Assert.Equal(1, filled);
        Assert.Equal("3.1", hvl.Inputs[0].Value);
        Assert.Equal(new[] { "No such reading", "Empty" }, unmatched);
    }

    // ------------------------------------------------------------------ signing, amendments, retests

    [AvaloniaFact]
    public void A_signed_test_opens_for_amendment_and_needs_a_reason()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var protocol = TestProtocolService.For(unit.Modality)!;
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 5, 1));
        TestManager.Sign(session.Id!.Value, "Dr Test", "DABR");
        var signed = TestManager.GetSession(session.Id!.Value)!;

        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, protocol, signed);
        Assert.True(editor.IsSigned);
        Assert.False(editor.CanSaveDraft);
        Assert.True(editor.NeedsAmendmentReason);
        Assert.Equal("Save Amendment", editor.CompleteText);

        editor.SessionNotes = "Corrected";
        editor.CompleteCommand.Execute(null);
        Assert.True(editor.HasValidationMessage);
        Assert.Equal(1, TestManager.GetSession(session.Id!.Value)!.Version);

        editor.AmendmentReason = "Wrong room recorded";
        editor.CompleteCommand.Execute(null);
        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        var amended = TestManager.GetSession(session.Id!.Value)!;
        Assert.Equal(2, amended.Version);
        Assert.Equal("Corrected", amended.Notes);
        Assert.True(amended.IsSigned);
    }

    [AvaloniaFact]
    public void The_sign_dialog_requires_credentials_then_locks_the_test()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 5, 2));
        var signer = new SignTestViewModel(new DialogManager(), session) { SignedBy = "Dr Test", Credentials = " " };

        signer.SignCommand.Execute(null);
        Assert.True(signer.HasValidationMessage);
        Assert.False(TestManager.GetSession(session.Id!.Value)!.IsSigned);

        signer.Credentials = "MS, DABR";
        signer.SignCommand.Execute(null);
        Assert.False(signer.HasValidationMessage, signer.ValidationMessage);
        Assert.Equal("MS, DABR", TestManager.GetSession(session.Id!.Value)!.SignedCredentials);
    }

    [AvaloniaFact]
    public void A_retest_lists_only_the_failed_items_and_links_the_follow_ups()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        var protocol = TestProtocolService.For(unit.Modality)!;
        var original = TestManager.GetSession(TestingTestData.CompleteSession(unit, DateTime.Today.AddDays(-3), scale: 3.0).Id!.Value)!;
        var failedIds = original.Results.Where(r => r.Status == TestStatus.Fail).Select(r => r.TestId).ToList();
        Assert.NotEmpty(failedIds);

        var editor = new TestSessionEditorViewModel(new DialogManager(), site, unit, protocol, retestOf: original);
        Assert.True(editor.IsRetest);
        Assert.Equal(failedIds.OrderBy(x => x), editor.Tests.Select(t => t.Definition.Id).OrderBy(x => x));
        Assert.Equal("Post-repair", editor.TestType);

        // Complete it with nominal readings: the original test's follow-ups are linked to this retest.
        foreach (var input in editor.Tests.SelectMany(t => t.Inputs))
            input.Value = input.IsChecklist ? TestStatus.ItemPass : (input.Input.Nominal ?? 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        editor.CompleteCommand.Execute(null);
        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        Assert.Equal(original.Id, editor.Result!.RetestOfSessionId);
        var originalIssues = TestIssues.Get(unit.id!.Value, includeResolved: true).Where(i => i.SessionId == original.Id).ToList();
        Assert.NotEmpty(originalIssues);
        Assert.All(originalIssues,
            i => Assert.Equal(editor.Result.Id, i.RetestSessionId));
    }

    // ------------------------------------------------------------------ contacts

    [AvaloniaFact]
    public void Contacts_are_added_checked_and_shown_as_the_sites_point_of_contact()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        var dialog = new DialogManager();
        var contacts = new SiteContactsViewModel(dialog, site, readOnly: false);

        Assert.True(contacts.HasSelected);                     // a new contact is ready to fill in
        Assert.True(contacts.IsPrimary);                       // the site's first contact is primary
        contacts.Name = "Ana Ruiz";
        contacts.Email = "ana@";
        contacts.SaveCommand.Execute(null);
        Assert.True(contacts.HasValidationMessage);

        contacts.Email = "ana.ruiz@example.org";
        contacts.Role = "Imaging manager";
        contacts.SaveCommand.Execute(null);
        Assert.False(contacts.HasValidationMessage, contacts.ValidationMessage);
        Assert.Single(contacts.Contacts);
        Assert.True(contacts.Changed);

        var page = new EquipmentManagerViewModel();
        page.Reveal(site.SiteID);
        Assert.Equal("Ana Ruiz", page.PrimaryContact?.Name);

        var readOnly = new SiteContactsViewModel(dialog, site, readOnly: true);
        Assert.False(readOnly.CanEdit);
        Assert.False(readOnly.CanDelete);
    }

    // ------------------------------------------------------------------ search and reveal

    [AvaloniaFact]
    public void Search_opens_a_unit_on_the_equipment_manager()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit(serial: "FIND-7731");
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var page = new EquipmentManagerViewModel();
            page.Reveal(site.SiteID, unit.id, 1);
            Assert.True(page.UnitSelected);
            Assert.Equal("FIND-7731", page.SelectedUnit?.SerialNumber);
            Assert.Equal(1, page.SelectedUnitTabIndex);

            var hit = Assert.Single(GlobalSearch.Find("7731"), h => h.Kind == SearchHit.Unit);
            Assert.Equal(unit.id, hit.UnitId);
            Assert.Equal(site.SiteID, hit.SiteId);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_client_only_finds_what_is_at_their_own_sites()
    {
        using var db = TestDatabase.Create();
        var (mine, _) = db.AddSiteAndUnit("Client Hospital", "MINE-1");
        db.AddSiteAndUnit("Other Hospital", "THEIRS-1");
        var clientId = UserManager.AddUser(new User { Username = "client1", FirstName = "C", LastName = "L", AccessLevel = AccessLevels.Client },
            "Client-pass-123!");
        ClientAccess.SetSites(clientId, new[] { mine.SiteID!.Value });

        GlobalConfig.currentUser = UserManager.GetUser(clientId);
        try
        {
            var index = GlobalSearch.BuildIndex();
            Assert.NotEmpty(GlobalSearch.Find(index, "MINE-1"));
            Assert.Empty(GlobalSearch.Find(index, "THEIRS-1"));
            Assert.Empty(GlobalSearch.Find(index, "Other Hospital"));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ QC

    [Fact]
    public void Standard_checks_follow_the_acr_limits_for_the_modality()
    {
        var ct = QualityControl.StandardChecks(Modalities.CT);
        var water = Assert.Single(ct, c => c.Name.Contains("CT number"));
        Assert.Equal(-7, water.LowLimit);
        Assert.Equal(7, water.HighLimit);
        Assert.All(QualityControl.StandardChecks(Modalities.MammoRoom), c => Assert.Equal(QcCheck.Weekly, c.Frequency));
        Assert.Empty(QualityControl.StandardChecks(Modalities.Ultrasound));
    }

    [AvaloniaFact]
    public void The_qc_page_adds_standard_checks_and_records_a_value()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");   // QC is for physicists
        var (site, _) = db.AddSiteAndUnit();
        var ct = new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "CT-QC-1" };
        Assert.True(EquipmentManager.AddUnit(ct));

        var page = new QualityControlViewModel { SelectedSite = null };
        page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
        page.SelectedUnit = page.Units.Single(u => u.Unit.id == ct.id);
        Assert.True(page.HasNoChecks);
        Assert.True(page.CanAddStandard);
        page.AddStandardChecksCommand.Execute(null);

        page.SelectedUnit = page.Units.Single(u => u.Unit.id == ct.id);
        Assert.Equal(3, page.Checks.Count);
        var water = page.Checks.Single(c => c.Name.Contains("CT number"));
        water.Value = "12";                                    // outside ±7 HU
        water.RecordCommand.Execute(null);

        page.SelectedUnit = page.Units.Single(u => u.Unit.id == ct.id);
        Assert.Equal(1, page.SelectedUnit!.Failed);
        Assert.True(page.Checks.Single(c => c.Name.Contains("CT number")).IsDone);
        var (_, _, outOfLimit) = QualityControl.Summary(DateTime.Today);
        Assert.Equal(1, outOfLimit);
    }

    // ------------------------------------------------------------------ dosimetry

    [Fact]
    public void The_radiograph_worksheet_shows_its_working_and_totals_several_exposures()
    {
        var calc = DoseWorksheet.Calculate(DoseReport.Radiography, DoseWorksheet.RadiographOutput,
            new Dictionary<string, string?> { ["output"] = "0.01", ["refDistance"] = "100", ["mas"] = "100", ["fsd"] = "50", ["bsf"] = "1.3", ["exposures"] = "3" });
        Assert.True(calc.IsComplete, calc.Problem);
        Assert.Equal(5.2, calc.Results[DoseWorksheet.EsdPerExposure]!.Value, 6);
        Assert.Equal(15.6, calc.Results[DoseWorksheet.EsdTotal]!.Value, 6);
        Assert.Equal(2, calc.Steps.Count);
    }

    [Fact]
    public void A_missing_or_impossible_value_is_named_in_the_problem()
    {
        var missing = DoseWorksheet.Calculate(DoseReport.Ct, DoseWorksheet.CtDlp, new Dictionary<string, string?> { ["ctdi"] = "10" });
        Assert.Contains("scan length", missing.Problem);
        var bad = DoseWorksheet.Calculate(DoseReport.Fluoroscopy, DoseWorksheet.FluoroReferenceKerma,
            new Dictionary<string, string?> { ["kar"] = "500", ["firp"] = "60", ["fsd"] = "50", ["bsf"] = "1.3", ["table"] = "1.4" });
        Assert.False(bad.IsComplete);
        Assert.Contains("transmission", bad.Problem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Skin_dose_from_reference_air_kerma_scales_by_distance_backscatter_and_table()
    {
        // 1000 mGy at 60 cm, skin at 50 cm: × 1.44; BSF 1.3; table 0.8  →  1497.6 mGy
        Assert.Equal(1497.6, DoseCalculator.SkinDoseFromReferenceAirKermaMgy(1000, 60, 50, 1.3, 0.8), 6);
    }

    [Fact]
    public void Ssde_follows_the_aapm_204_fit_for_each_phantom()
    {
        // AAPM Report 204: a 32 cm phantom and D_eff = 30 cm give f ≈ 1.233 (tabulated 1.23).
        var f32 = DoseCalculator.SizeSpecificDoseEstimateMgy(1, 30, 32);
        Assert.InRange(f32, 1.22, 1.25);
        // A 16 cm phantom and D_eff = 30 cm give f ≈ 0.586.
        Assert.InRange(DoseCalculator.SizeSpecificDoseEstimateMgy(1, 30, 16), 0.57, 0.60);
        Assert.Throws<ArgumentOutOfRangeException>(() => DoseCalculator.SizeSpecificDoseEstimateMgy(1, 30, 20));
        Assert.Equal(30, DoseCalculator.EffectiveDiameterCm(25, 36), 9);
    }

    [Fact]
    public void Fetal_dose_reports_add_context_for_the_dose()
    {
        var low = DoseWorksheet.Calculate(DoseReport.Fetal, DoseWorksheet.FetalCtInRange, new Dictionary<string, string?> { ["ctdi"] = "12" });
        Assert.Equal(12.0, low.Results[DoseWorksheet.FetalDose]);
        Assert.Contains(low.Steps, s => s.Contains("50 mGy"));
        var entrance = DoseWorksheet.Calculate(DoseReport.Fetal, DoseWorksheet.FetalFromEntrance,
            new Dictionary<string, string?> { ["esd"] = "4", ["fraction"] = "0.25" });
        Assert.Equal(1, entrance.Results[DoseWorksheet.FetalDose]!.Value, 9);
    }

    [AvaloniaFact]
    public void The_dose_editor_keeps_shared_values_when_the_exam_changes_and_saves_the_result()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new DoseReportEditorViewModel(new DialogManager(), site, new[] { unit }, null)
        {
            PatientMrn = "MRN-77", PatientName = "Test Patient", ExamType = DoseReport.Ct
        };
        editor.Fields.Single(f => f.Field.Key == "ctdi").Value = "15";
        editor.Fields.Single(f => f.Field.Key == "length").Value = "40";
        editor.Fields.Single(f => f.Field.Key == "region").Value = "Abdomen";
        Assert.Contains(editor.ResultLines, l => l.StartsWith(DoseWorksheet.EffectiveDose));

        editor.ExamType = DoseReport.Fetal;                       // CTDIvol carries over to the fetal worksheet
        Assert.Equal("15", editor.Fields.Single(f => f.Field.Key == "ctdi").Value);
        editor.ExamType = DoseReport.Ct;
        Assert.Equal("40", editor.Fields.Single(f => f.Field.Key == "length").Value);

        editor.Units.Single().IsSelected = true;
        editor.SaveCommand.Execute(null);
        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        var saved = DoseReports.Get(editor.SavedId!.Value)!;
        Assert.Equal(600.0, saved.Results[DoseWorksheet.Dlp]);
        Assert.Equal(new[] { unit.id!.Value }, saved.UnitIds);
    }

    [AvaloniaFact]
    public void The_dose_editor_requires_the_exam_date_and_saves_both_dates()
    {
        using var db = TestDatabase.Create();
        TestEnvironment.UseInvariantNumbers();
        var (site, unit) = db.AddSiteAndUnit();
        var editor = new DoseReportEditorViewModel(new DialogManager(), site, new[] { unit }, null)
        {
            PatientMrn = "MRN-78", ExamType = DoseReport.Ct
        };
        Assert.Equal(DateTime.Today, editor.ExamDate);              // today by default
        Assert.Null(editor.PatientDob);                             // optional
        editor.Fields.Single(f => f.Field.Key == "ctdi").Value = "15";
        editor.Fields.Single(f => f.Field.Key == "length").Value = "40";
        editor.Fields.Single(f => f.Field.Key == "region").Value = "Abdomen";

        editor.ExamDate = null;
        editor.SaveCommand.Execute(null);
        Assert.Equal("Required: Exam date", editor.ValidationMessage);
        Assert.Equal("Required: Exam date", editor.ExamDateError);
        Assert.Null(editor.SavedId);

        editor.ExamDate = new DateTime(2026, 11, 2);
        Assert.Null(editor.ExamDateError);                          // cleared when the date changes
        editor.PatientDob = new DateTime(1990, 5, 6);
        editor.SaveCommand.Execute(null);
        Assert.False(editor.HasValidationMessage, editor.ValidationMessage);
        var saved = DoseReports.Get(editor.SavedId!.Value)!;
        Assert.Equal(new DateTime(2026, 11, 2), saved.ExamDate);
        Assert.Equal(new DateTime(1990, 5, 6), saved.PatientDob);

        var reopened = new DoseReportEditorViewModel(new DialogManager(), site, new[] { unit }, saved);
        Assert.Equal(new DateTime(2026, 11, 2), reopened.ExamDate);
        Assert.Equal(new DateTime(1990, 5, 6), reopened.PatientDob);
    }

    [AvaloniaFact]
    public void The_client_report_viewer_switches_between_units_and_a_sites_dosimetry_reports()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        DoseReports.Save(new DoseReport
        {
            SiteId = site.SiteID!.Value, PatientMrn = "MRN-9", ExamType = DoseReport.Fetal, Method = DoseWorksheet.FetalEntered,
            Inputs = new Dictionary<string, string?> { ["fetal"] = "3" }, Results = new Dictionary<string, double?> { [DoseWorksheet.FetalDose] = 3 }
        });

        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
        try
        {
            var viewer = new ClientReportViewerViewModel();
            Assert.True(viewer.ShowUnits);
            viewer.Reveal(site.SiteID);
            viewer.ViewMode = ClientReportViewerViewModel.DosimetryMode;
            Assert.True(viewer.ShowDosimetry);
            Assert.False(viewer.ShowUnits);
            var report = Assert.Single(viewer.DoseReports);
            Assert.Equal("MRN-9", report.Report.PatientMrn);
            Assert.Same(report, viewer.SelectedDoseReport);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public async Task The_dose_report_pdf_and_the_combined_visit_pdf_are_produced()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var report = new DoseReport
        {
            SiteId = site.SiteID!.Value, PatientMrn = "MRN-1", ExamType = DoseReport.Ct, Method = DoseWorksheet.CtDlp,
            Inputs = new Dictionary<string, string?> { ["ctdi"] = "10", ["length"] = "30" }
        };
        var pdf = DoseReportService.GeneratePdf(new DoseReportDisplay(report, site.Name, new[] { unit }));
        Assert.True(pdf.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));

        var a = TestingTestData.CompleteSession(unit, DateTime.Today);
        var b = TestingTestData.CompleteSession(unit, DateTime.Today);
        var done = SiteVisitReport.CompletedOn(site.SiteID!.Value, DateTime.Today);
        Assert.Equal(new[] { a.Id, b.Id }.OrderBy(x => x), done.Select(d => d.Session.Id).OrderBy(x => x));
        var single = await TestReportService.GeneratePdfAsync(site, unit, done[0].Session, new Olympus_2.Services.Reporting.RenderOptions(), CancellationToken.None);
        var combined = await TestReportService.GenerateCombinedPdfAsync(done.Select(d => (site, d.Unit, d.Session)).ToList(), "Visit", new Olympus_2.Services.Reporting.RenderOptions(), CancellationToken.None);
        Assert.True(combined.Length > single.Length);
    }
}
