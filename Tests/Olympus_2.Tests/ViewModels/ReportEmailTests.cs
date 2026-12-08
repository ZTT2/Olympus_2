using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Email Report… on the Test Results tab and Email Reports on the site visit plan: compose, sign first, open the draft, mark sent after Yes.</summary>
public class ReportEmailTests
{
    private static TestSession Complete(Units unit, DateTime date)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = unit.Modality!, TestDate = date, Status = TestSession.Complete, TestType = "Annual survey", Physicist = "Dr Test"
        };
        session.Results.Add(new TestResult
        {
            TestId = "t", TestName = "Output", Method = "formula", ResultValue = 10, ResultUnit = "mGy", Status = TestStatus.Pass
        });
        TestManager.SaveSession(session);
        return session;
    }

    private static void AddContacts(Sites site)
    {
        SiteContacts.Save(new SiteContact { SiteId = site.SiteID!.Value, Name = "Olga Other", Email = "olga@clinic.org" });
        SiteContacts.Save(new SiteContact { SiteId = site.SiteID!.Value, Name = "Pat Primary", Role = "RSO", Email = "pat@clinic.org", IsPrimary = true });
        SiteContacts.Save(new SiteContact { SiteId = site.SiteID!.Value, Name = "Nina Nomail", Phone = "555 123 4567" });
    }

    /// <summary>The page's dialog manager with the dialogs the Test Results tab opens (as the Equipment Manager registers them).</summary>
    private static DialogManager Dialogs()
    {
        var dialogs = new DialogManager();
        dialogs.Register<Olympus_2.Views.ReportEmailView, ReportEmailViewModel>();
        dialogs.Register<Olympus_2.Views.SignTestView, SignTestViewModel>();
        dialogs.Register<Olympus_2.Views.SignCheckView, SignCheckViewModel>();
        return dialogs;
    }

    /// <summary>Runs the UI jobs until <paramref name="done"/> (the PDFs are made on the thread pool).</summary>
    private static void WaitFor(Func<bool> done)
    {
        for (var i = 0; i < 400 && !done(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(25);
        }

        Assert.True(done(), "timed out");
    }

    private static void Forget(string? draft)
    {
        if (draft is null) return;
        File.Delete(draft);
        TempReportFile.RemoveFolderOf(draft);
    }

    [AvaloniaFact]
    public void The_compose_dialog_starts_with_the_primary_contact_and_checks_the_addresses()
    {
        var contacts = new List<SiteContact>
        {
            new() { Name = "Pat Primary", Role = "RSO", Email = "pat@clinic.org", IsPrimary = true },
            new() { Name = "Olga Other", Email = "olga@clinic.org" },
            new() { Name = "Nina Nomail" },
        };
        var request = new ReportEmailRequest("Test Hospital", "Siemens Ysio", new DateTime(2026, 12, 8), "Subject",
            [new ReportEmailItem(1, "Siemens Ysio · Annual survey · 2026-12-08", "report.pdf")], contacts, "Dr Test", NeedsSigning: true);
        var compose = new ReportEmailViewModel(new DialogManager(), request);

        Assert.Equal("pat@clinic.org", compose.To);
        Assert.Equal(new[] { "Pat Primary · RSO · Primary", "Olga Other" }, compose.Contacts.Select(c => c.Label));
        Assert.StartsWith("Dear Pat Primary,", compose.Body);
        Assert.Equal("Sign and Email", compose.PrimaryText);
        Assert.False(compose.OffersCombined);
        Assert.Equal("report.pdf", compose.Attachments);

        compose.AddCcCommand.Execute(compose.Contacts[1]);
        compose.AddToCommand.Execute(compose.Contacts[0]);   // already there
        Assert.Equal("olga@clinic.org", compose.Cc);
        Assert.Equal("pat@clinic.org", compose.To);

        compose.To = "pat@clinic.org; nope";
        compose.SendCommand.Execute(null);
        Assert.Null(compose.Result);
        Assert.Equal("\"nope\" doesn't look like an email address.", compose.ToError);

        compose.To = "";
        compose.SendCommand.Execute(null);
        Assert.Equal("Enter the email address to send the report to.", compose.ToError);

        compose.To = "pat@clinic.org";
        compose.SendCommand.Execute(null);
        var result = Assert.IsType<ReportEmailChoice>(compose.Result);
        Assert.Equal(new[] { new EmailAddress("pat@clinic.org", "Pat Primary") }, result.To);
        Assert.Equal(new[] { new EmailAddress("olga@clinic.org", "Olga Other") }, result.Cc);
    }

    [AvaloniaFact]
    public void Email_Report_opens_the_draft_with_the_pdf_and_Yes_marks_the_report_sent_today()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            string? draft = null;
            try
            {
                AddContacts(site);
                var id = Complete(unit, DateTime.Today.AddDays(-2)).Id!.Value;
                TestManager.Sign(id, "Dr Test", "MS");
                var testing = new UnitTestingViewModel(Dialogs(), readOnly: false, (_, _, _) => { });
                var launched = new List<string>();
                testing.Email.Launch = (_, p) =>
                {
                    launched.Add(p);
                    return Task.FromResult(true);
                };
                testing.Load(unit, site);
                testing.SelectedSession = testing.Sessions.Single();
                Assert.True(testing.CanEmailReport);

                testing.EmailReportCommand.Execute(null);
                var compose = Assert.IsType<ReportEmailViewModel>(testing.Composer);
                Assert.Equal("pat@clinic.org", compose.To);
                Assert.Equal("Open in Mail App", compose.PrimaryText);
                Assert.Contains("performance test report", compose.Subject);
                compose.SendCommand.Execute(null);

                WaitFor(() => testing.Email.PendingYes is not null);
                draft = Assert.Single(launched);
                var eml = File.ReadAllText(draft);
                Assert.StartsWith("X-Unsent: 1\r\n", eml);
                Assert.Contains("To: Pat Primary <pat@clinic.org>\r\n", eml);
                Assert.Contains($"filename=\"{TestReportService.DefaultFileName(site, unit, TestManager.GetSession(id)!)}\"", eml);
                Assert.Contains("Content-Type: application/pdf", eml);
                Assert.Empty(ReportDeliveries.ForUnit(unit.id!.Value));    // nothing marked before the answer

                testing.Email.PendingYes!();

                Assert.Equal(DateTime.Today, ReportDeliveries.ForUnit(unit.id!.Value)[id].SentDate);
                Assert.Null(testing.Email.PendingYes);
            }
            finally
            {
                Forget(draft);
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Sign_and_Email_signs_the_completed_test_first_then_opens_the_draft()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            string? draft = null;
            try
            {
                AddContacts(site);
                var id = Complete(unit, DateTime.Today).Id!.Value;
                var testing = new UnitTestingViewModel(Dialogs(), readOnly: false, (_, _, _) => { });
                testing.Email.Launch = (_, p) =>
                {
                    draft = p;
                    return Task.FromResult(true);
                };
                testing.Load(unit, site);
                testing.SelectedSession = testing.Sessions.Single();
                Assert.True(testing.CanEmailReport);

                testing.EmailReportCommand.Execute(null);
                var compose = Assert.IsType<ReportEmailViewModel>(testing.Composer);
                Assert.Equal("Sign and Email", compose.PrimaryText);
                compose.SendCommand.Execute(null);

                var signer = Assert.IsType<SignTestViewModel>(testing.Signer);
                Assert.Null(draft);                                            // nothing opens before the signature
                signer.SignedBy = "Dr Email";
                signer.Credentials = "DABR";
                signer.SignCommand.Execute(null);
                Assert.Equal("Dr Email", TestManager.GetSession(id)!.SignedBy);

                WaitFor(() => testing.Email.PendingYes is not null);
                Assert.NotNull(draft);
                testing.Email.PendingYes!();
                Assert.Equal(DateTime.Today, ReportDeliveries.ForUnit(unit.id!.Value)[id].SentDate);
            }
            finally
            {
                Forget(draft);
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void A_draft_or_a_client_cannot_be_emailed()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            try
            {
                var draftSession = new TestSession { UnitId = unit.id!.Value, UnitType = unit.Modality!, TestDate = DateTime.Today, Status = TestSession.Draft };
                TestManager.SaveSession(draftSession);
                var testing = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
                testing.Load(unit, site);
                testing.SelectedSession = testing.Sessions.Single();
                Assert.False(testing.CanEmailReport);

                Complete(unit, DateTime.Today);
                var client = new UnitTestingViewModel(new DialogManager(), readOnly: true, (_, _, _) => { });
                client.Load(unit, site);
                client.SelectedSession = client.Sessions.First(s => s.IsComplete);
                Assert.False(client.CanEmailReport);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Email_Reports_on_the_visit_plan_sends_the_combined_visit_report_and_marks_each_report_sent()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            string? draft = null;
            try
            {
                AddContacts(site);
                var a = Complete(unit, DateTime.Today).Id!.Value;
                var b = Complete(unit, DateTime.Today).Id!.Value;
                var unsigned = Complete(unit, DateTime.Today).Id!.Value;
                BulkSign.SignAll([a, b], "Dr Bulk", "DABR");
                var changed = 0;
                var visit = new SiteVisitViewModel(new DialogManager(), site, _ => { }, changed: () => changed++);
                visit.Email.Launch = (_, p) =>
                {
                    draft = p;
                    return Task.FromResult(true);
                };
                Assert.True(visit.CanEmailReports);

                visit.EmailReportsCommand.Execute(null);
                var compose = Assert.IsType<ReportEmailViewModel>(visit.Composer);
                Assert.True(compose.OffersCombined);
                Assert.Equal("Each report as its own PDF (2)", compose.SeparateText);
                Assert.Contains("site visit performance test reports", compose.Subject);
                compose.SendsCombined = true;
                Assert.EndsWith($"_site visit_{DateTime.Today.ToIsoDay()}.pdf", compose.Attachments);
                compose.SendCommand.Execute(null);

                WaitFor(() => visit.Email.PendingYes is not null);
                var eml = File.ReadAllText(draft!);
                Assert.Single(System.Text.RegularExpressions.Regex.Matches(eml, "Content-Disposition: attachment"));
                Assert.Contains("_site visit_", eml);

                visit.Email.PendingYes!();

                var deliveries = ReportDeliveries.ForUnit(unit.id!.Value);
                Assert.Equal(DateTime.Today, deliveries[a].SentDate);
                Assert.Equal(DateTime.Today, deliveries[b].SentDate);
                Assert.False(deliveries.ContainsKey(unsigned));
                Assert.Equal(1, changed);
                Assert.False(visit.CanEmailReports);                          // nothing left to send
            }
            finally
            {
                Forget(draft);
                GlobalConfig.currentUser = null;
            }
        }
    }
}
