using Olympus.Sync.Contracts;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Tests.TestSupport;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.Integration;

/// <summary>A site asks for a fetal dose estimate and staff answer it with a letter (B3.08).</summary>
public class FetalDoseRequestTests
{
    private static readonly DateTime Today = DateTime.Today;
    private static readonly DateTime Now = Today.AddHours(9);

    private static FetalDoseAsk Ask(ClientSiteSeed seed, string urgency = FetalDoseWrites.Routine) =>
        new(seed.Site, seed.Ct.id, "MRN-77", "Jane Example", new DateTime(1990, 2, 3), Today.AddDays(-2), "CT abdomen and pelvis", 12, urgency, "Call Dr Lee");

    [Fact]
    public void Only_the_asking_account_and_staff_see_the_patient_and_the_letter_goes_back_to_it()
    {
        using var seed = new ClientSiteSeed();
        Assert.True(FetalDoseRequests.PatientDetailsOn);   // on by default (D-NEW-B3G2a)
        var client = seed.AddAccount("jo", AccessLevels.Client);
        var colleague = seed.AddAccount("kim", AccessLevels.Client);
        Assert.Throws<UnauthorizedAccessException>(() => FetalDoseRequests.Ask(Ask(seed), Now));   // staff don't ask themselves

        seed.As(client);
        Assert.Throws<ArgumentException>(() => FetalDoseRequests.Ask(Ask(seed) with { PatientMrn = " " }, Now));
        Assert.Throws<ArgumentException>(() => FetalDoseRequests.Ask(Ask(seed) with { ExamDate = Today.AddDays(2) }, Now));
        Assert.Throws<ArgumentException>(() => FetalDoseRequests.Ask(Ask(seed) with { GestationalWeeks = 60 }, Now));
        var id = FetalDoseRequests.Ask(Ask(seed, FetalDoseWrites.Urgent), Now);
        var request = ClientRequests.Get(id)!;
        Assert.True(request.IsFetalDose);
        Assert.Null(request.Note);                                   // the whole site sees the request: no patient in it
        Assert.Equal(Today.AddDays(1), request.DueDate);
        Assert.Equal("Due tomorrow", request.DueText(Today));
        Assert.Equal("MRN-77", FetalDoseRequests.For(id)!.PatientMrn);

        seed.As(colleague);
        Assert.Null(FetalDoseRequests.For(id));
        Assert.Null(FetalDoseRequests.Letter(id));

        seed.As(seed.Admin);
        Assert.Throws<InvalidOperationException>(() => ClientRequests.Schedule(id, seed.Admin, Today));
        var item = WorkItem.For(request, "CT", Today, FetalDoseRequests.For(id), false);
        Assert.Equal((WorkAction.OpenFetalDose, "Fetal dose estimate requested · Urgent"), (item.Action, item.Title));
        Assert.Contains("MRN-77", item.DueText);
        Assert.True(WorkItem.For(request, "CT", Today.AddDays(3), null, false).IsFail);   // overdue

        var reportId = FetalDoseRequests.OpenAsDoseReport(id, seed.Admin, Today);
        Assert.Equal(reportId, FetalDoseRequests.OpenAsDoseReport(id, seed.Admin, Today));   // opened once
        var report = DoseReports.Get(reportId)!;
        Assert.Equal((DoseReport.Fetal, "MRN-77", "Jane Example", Today.AddDays(-2), seed.Site), (report.ExamType, report.PatientMrn, report.PatientName, report.ExamDate, report.SiteId));
        Assert.Contains("CT abdomen and pelvis", report.Notes);
        Assert.Equal(new[] { seed.Ct.id!.Value }, report.UnitIds);
        Assert.Equal(ClientWrites.Acknowledged, ClientRequests.Get(id)!.Status);
        Assert.False(FetalDoseAnswers.LetterReady(FetalDoseRequests.For(id)));

        report.Results[DoseWorksheet.FetalDose] = 4.2;
        DoseReports.Save(report);
        Assert.True(FetalDoseAnswers.LetterReady(FetalDoseRequests.For(id)));
        Assert.Equal(id, FetalDoseRequests.RequestOfReport(reportId));
        FetalDoseRequests.Answer(id, "Fetal dose letter.pdf", "%PDF-1.7"u8.ToArray(), seed.Admin, Now);
        Assert.Equal(FetalDoseWrites.Answered, ClientRequests.Get(id)!.Status);
        Assert.Null(FetalDoseRequests.RequestOfReport(reportId));
        Assert.Throws<InvalidOperationException>(() => FetalDoseRequests.Answer(id, "again.pdf", [1], seed.Admin, Now));

        // The audit trail never holds the patient.
        using (var connection = Db.Open())
            Assert.Equal(0, Db.ScalarLong(connection, "SELECT COUNT(*) FROM AuditLog WHERE OldValue LIKE '%MRN-77%' OR NewValue LIKE '%MRN-77%' OR OldValue LIKE '%Jane%' OR NewValue LIKE '%Jane%'"));

        seed.As(client);
        Assert.Equal("%PDF-1.7"u8.ToArray(), FetalDoseRequests.Letter(id)!.Value.Pdf);
        var row = new ClientRequestRow(ClientRequests.Get(id)!, "CT", false, IsMine: true);
        Assert.True(row.CanDownloadLetter);
        Assert.Equal("Answered: letter ready", row.StatusText);
        Assert.Throws<UnauthorizedAccessException>(() => FetalDoseRequests.OpenAsDoseReport(id, client, Today));
        Assert.Throws<UnauthorizedAccessException>(() => FetalDoseRequests.Answer(id, "x.pdf", [1], client, Now));

        seed.As(colleague);
        Assert.False(new ClientRequestRow(ClientRequests.Get(id)!, "CT", false).CanDownloadLetter);
        Assert.Null(FetalDoseRequests.Letter(id));
    }

    [Fact]
    public void The_request_dialog_checks_its_fields_and_sends()
    {
        using var seed = new ClientSiteSeed();
        seed.As(seed.AddAccount("jo", AccessLevels.Client));
        var site = new ReportSite(seed.Site, "Harbor", [seed.Ct]);
        var vm = new FetalDoseRequestViewModel(new ShadUI.DialogManager(), [site], seed.Site, () => Now);
        Assert.True(vm.AsksForPatient);
        vm.SendCommand.Execute(null);
        Assert.Equal("Enter the patient's MRN.", vm.ValidationMessage);
        Assert.NotNull(vm.ExamsError);
        vm.PatientMrn = "MRN-1";
        vm.Exams = "Chest X-ray";
        vm.GestationalWeeks = "lots";
        vm.SendCommand.Execute(null);
        Assert.NotNull(vm.WeeksError);
        vm.GestationalWeeks = "20";
        vm.IsUrgent = true;
        Assert.Contains(Today.AddDays(1).ToIsoDay(), vm.DueText);
        vm.SendCommand.Execute(null);
        Assert.Null(vm.ValidationMessage);
        Assert.Single(ClientRequests.ForSites(null), r => r.IsFetalDose);
    }
    [Fact]
    public void With_patient_details_off_the_site_sends_only_its_reference()
    {
        using var seed = Olympus_2.Tests.Views.ExpiringLinkAppTests.Seed();   // with the settings table
        FetalDoseRequests.SetPatientDetails(false);   // an administrator turned it off
        Assert.False(FetalDoseRequests.PatientDetailsOn);
        var client = seed.AddAccount("jo", AccessLevels.Client);
        seed.As(client);
        Assert.Throws<UnauthorizedAccessException>(() => FetalDoseRequests.SetPatientDetails(true));   // administrators only

        var site = new ReportSite(seed.Site, "Harbor", [seed.Ct]);
        var vm = new FetalDoseRequestViewModel(new ShadUI.DialogManager(), [site], seed.Site, () => Now);
        Assert.True(vm.AsksForReference);
        vm.Exams = "CT abdomen and pelvis";
        vm.PatientMrn = "MRN-77";   // hidden on the form, never sent
        vm.SendCommand.Execute(null);
        Assert.Equal("Enter your reference for this patient.", vm.ValidationMessage);
        Assert.Contains("patient details", FetalDoseRequests.Problem(Ask(seed) with { Reference = "A-17" }, Today, detailsOn: false));
        vm.Reference = "A-17";
        vm.SendCommand.Execute(null);
        Assert.Null(vm.ValidationMessage);

        var id = Assert.Single(ClientRequests.ForSites(null), r => r.IsFetalDose).Id;
        var details = FetalDoseRequests.For(id)!;
        Assert.Equal(("A-17", (string?)null, (string?)null), (details.Reference, details.PatientMrn, details.PatientName));
        Assert.Contains("Ref. A-17", details.Detail);

        seed.As(seed.Admin);
        var report = DoseReports.Get(FetalDoseRequests.OpenAsDoseReport(id, seed.Admin, Today))!;
        Assert.Equal("A-17", report.PatientMrn);   // stands in until staff enter the patient
        Assert.Contains("Ask the site for the patient's MRN", report.Notes);
        FetalDoseRequests.SetPatientDetails(true);
        Assert.True(FetalDoseRequests.PatientDetailsOn);
    }
    [Fact]
    public void The_letter_names_only_the_reference_when_patient_details_are_off()
    {
        var report = new DoseReport
        {
            PatientMrn = "MRN-77", PatientName = "Jane Example", PatientDob = new DateTime(1990, 2, 3), ExamType = DoseReport.Fetal,
            ExamDate = new DateTime(2026, 9, 2), Physicist = "Dr Physicist", Notes = "Called Jane Example at home",
            Results = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase) { [DoseWorksheet.FetalDose] = 12.5 }
        };
        var letter = Olympus_2.Services.FetalDoseLetters.ForReference(report, "Harbor Clinic", "A-17")!;
        var text = letter.Subject + letter.Body + letter.Recipient;
        Assert.Contains("A-17", text);
        Assert.Contains("12.5", text);
        Assert.Contains("2026-09-02", text);
        foreach (var leak in new[] { "MRN-77", "Jane", "1990", "Called" }) Assert.DoesNotContain(leak, text);
        report.Results = new Dictionary<string, double?>();
        Assert.Null(Olympus_2.Services.FetalDoseLetters.ForReference(report, null, "A-17"));
    }
}
