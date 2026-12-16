using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Sign All and Mark Reports Sent: the bulk model calls, the site visit plan's commands and the Test Results tab's Mark all signed as sent.</summary>
public class BulkSignTests
{
    private static TestSession Complete(Units unit, DateTime date, string status = TestStatus.Pass, string? notes = null)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = "CT", TestDate = date, Status = TestSession.Complete, TestType = "Annual survey", Physicist = "Dr Test"
        };
        session.Results.Add(new TestResult
        {
            TestId = "t", TestName = "Output", Method = "formula", ResultValue = 10, ResultUnit = "mGy", Status = status, Notes = notes
        });
        TestManager.SaveSession(session);
        return session;
    }

    private static int SignedCount(int sessionId) =>
        AuditTrail.For("TestSession", sessionId.ToString()).Count(a => a.Action == AuditTrail.Signed);

    /// <summary>Signs in as an account of that level (not stored: the access checks read only the level).</summary>
    private static void SignInAs(int level) => GlobalConfig.currentUser = new User { Username = $"user{level}", FirstName = "Test", AccessLevel = level };

    // ------------------------------------------------------------------ the model

    [Fact]
    public void Sign_all_signs_each_session_audited_once_and_reports_the_ones_that_fail()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var a = Complete(unit, DateTime.Today).Id!.Value;
        var b = Complete(unit, DateTime.Today).Id!.Value;
        var signed = Complete(unit, DateTime.Today).Id!.Value;
        TestManager.Sign(signed, "Someone", "MS");
        var draft = new TestSession { UnitId = unit.id!.Value, UnitType = "CT", TestDate = DateTime.Today, Status = TestSession.Draft };
        TestManager.SaveSession(draft);

        var outcomes = BulkSign.SignAll([a, b, signed, draft.Id!.Value], "Dr Bulk", "DABR");

        Assert.Equal(new[] { a, b, signed, draft.Id!.Value }, outcomes.Select(o => o.SessionId));
        Assert.True(outcomes[0].Succeeded && outcomes[1].Succeeded);
        Assert.IsType<InvalidOperationException>(outcomes[2].Error);   // already signed
        Assert.IsType<InvalidOperationException>(outcomes[3].Error);   // not complete
        Assert.Equal("Dr Bulk", TestManager.GetSession(a)!.SignedBy);
        Assert.Equal("DABR", TestManager.GetSession(b)!.SignedCredentials);
        Assert.Equal(1, SignedCount(a));
        Assert.Equal(1, SignedCount(b));
        Assert.Equal(1, SignedCount(signed));   // the earlier signature only
        Assert.False(TestManager.GetSession(draft.Id!.Value)!.IsSigned);
    }

    [Fact]
    public void Sign_all_refuses_before_signing_anything_without_a_name_or_for_a_client_or_trainee()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var id = Complete(unit, DateTime.Today).Id!.Value;
        try
        {
            Assert.Throws<ArgumentException>(() => BulkSign.SignAll([id], " ", "DABR"));
            Assert.Throws<ArgumentException>(() => BulkSign.SignAll([id], "Dr Bulk", ""));
            SignInAs(AccessLevels.Client);
            Assert.Throws<UnauthorizedAccessException>(() => BulkSign.SignAll([id], "Dr Bulk", "DABR"));
            SignInAs(AccessLevels.Trainee);
            Assert.Throws<UnauthorizedAccessException>(() => BulkSign.SignAll([id], "Dr Bulk", "DABR"));
            Assert.Throws<UnauthorizedAccessException>(() => BulkSign.MarkSentAll([id], DateTime.Today));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }

        Assert.False(TestManager.GetSession(id)!.IsSigned);
        Assert.Equal(0, SignedCount(id));
    }

    [Fact]
    public void Mark_sent_all_marks_each_signed_session_with_one_date_and_fails_an_unsigned_one()
    {
        using var db = TestDatabase.Create();
        var (_, unit) = db.AddSiteAndUnit();
        var a = Complete(unit, DateTime.Today).Id!.Value;
        var b = Complete(unit, DateTime.Today).Id!.Value;
        var unsigned = Complete(unit, DateTime.Today).Id!.Value;
        BulkSign.SignAll([a, b], "Dr Bulk", "DABR");
        var date = DateTime.Today.AddDays(-1);

        var outcomes = BulkSign.MarkSentAll([a, b, unsigned], date);

        Assert.Equal(new[] { true, true, false }, outcomes.Select(o => o.Succeeded));
        var deliveries = ReportDeliveries.ForUnit(unit.id!.Value);
        Assert.Equal(date, deliveries[a].SentDate);
        Assert.Equal(date, deliveries[b].SentDate);
        Assert.False(deliveries.ContainsKey(unsigned));
        Assert.Contains(AuditTrail.For("TestSession", a.ToString()), e => e.Field == "ReportSentDate");
    }

    [Fact]
    public void The_visit_signs_only_the_days_unsigned_completed_tests()
    {
        using var db = TestDatabase.Create();
        var (site, unit) = db.AddSiteAndUnit();
        var today = Complete(unit, DateTime.Today).Id!.Value;
        var signed = Complete(unit, DateTime.Today).Id!.Value;
        TestManager.Sign(signed, "Someone", "MS");
        Complete(unit, DateTime.Today.AddDays(-3));

        var toSign = SiteVisitReport.ToSign(site.SiteID!.Value, DateTime.Today);

        Assert.Equal(today, Assert.Single(toSign).Session.Id);
    }

    // ------------------------------------------------------------------ the site visit plan

    [AvaloniaFact]
    public void Sign_All_with_nothing_to_check_signs_every_unsigned_test_of_the_day()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            try
            {
                var a = Complete(unit, DateTime.Today).Id!.Value;
                var b = Complete(unit, DateTime.Today).Id!.Value;
                var changed = 0;
                var visit = new SiteVisitViewModel(new DialogManager(), site, _ => { }, changed: () => changed++);
                Assert.True(visit.CanSignAll);

                visit.SignAllCommand.Execute(null);
                var signer = Assert.IsType<SignTestViewModel>(visit.Signer);
                signer.SignedBy = "Dr Bulk";
                signer.Credentials = "DABR";
                signer.SignCommand.Execute(null);

                Assert.Null(visit.Check);   // nothing to look at: no Check Before Signing
                Assert.True(TestManager.GetSession(a)!.IsSigned);
                Assert.Equal("Dr Bulk", TestManager.GetSession(b)!.SignedBy);
                Assert.Equal(1, SignedCount(a));
                Assert.Equal("Signed 2 tests.", visit.Message);
                Assert.Equal(1, changed);
                Assert.False(visit.CanSignAll);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Sign_All_shows_one_check_by_test_session_and_Go_back_signs_none_while_Sign_anyway_signs_all()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            try
            {
                var failed = Complete(unit, DateTime.Today, TestStatus.Fail).Id!.Value;
                var passed = Complete(unit, DateTime.Today).Id!.Value;
                var visit = new SiteVisitViewModel(new DialogManager(), site, _ => { });
                var rows = visit.DoneToday.ToList();

                visit.CheckThenSign(rows, "Dr Bulk", "DABR", promisedToAsk: false);
                var check = Assert.IsType<SignCheckViewModel>(visit.Check);
                var line = Assert.Single(check.Items);
                Assert.Equal(SignCheck.FailedText, line.ProblemText);
                Assert.True(line.HasHeading);
                Assert.Contains("Annual survey", line.Heading);
                Assert.False(line.CanGoTo);
                Assert.StartsWith("1 test in 1 test session may need a note", check.Lead);

                check.GoBackCommand.Execute(null);
                Assert.False(TestManager.GetSession(failed)!.IsSigned);
                Assert.False(TestManager.GetSession(passed)!.IsSigned);

                visit.CheckThenSign(rows, "Dr Bulk", "DABR", promisedToAsk: false);
                visit.Check!.SignAnywayCommand.Execute(null);
                Assert.True(TestManager.GetSession(failed)!.IsSigned);
                Assert.True(TestManager.GetSession(passed)!.IsSigned);
                Assert.Equal(1, SignedCount(failed));
                Assert.Equal(1, SignedCount(passed));
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    private sealed class CountingHello(int confirms) : IWindowsHello
    {
        public List<string> Asked { get; } = [];
        public string? WindowsUser => "S-1-5-21-1";
        public string? Computer => "computer-1";
        public Task<bool> IsAvailableAsync() => Task.FromResult(true);

        public Task<HelloResult> ConfirmAsync(string message)
        {
            Asked.Add(message);
            return Task.FromResult(Asked.Count <= confirms ? HelloResult.Confirmed : HelloResult.Cancelled);
        }
    }

    [AvaloniaFact]
    public async Task Sign_All_with_Windows_Hello_asks_for_each_signature_and_stops_at_the_first_that_is_not_confirmed()
    {
        var (db, site, unit) = Setup();
        var folder = Path.Combine(Path.GetTempPath(), "olympus-hello-" + Guid.NewGuid().ToString("N"));
        using (db)
        {
            try
            {
                GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");   // a stored account
                db.SkipAdminPasswordChange();
                foreach (var _ in Enumerable.Range(0, 3)) Complete(unit, DateTime.Today);
                var windows = new CountingHello(confirms: 2);   // Turn On and the first signature
                var session = new PasswordSession(TimeProvider.System);
                HelloUnlock.Current = new HelloUnlock(windows, new HelloStore(() => Path.Combine(folder, HelloStore.FileName)), session);
                Assert.Null(await HelloUnlock.Current.TurnOnAsync(GlobalConfig.currentUser!, "any", (_, _) => Task.FromResult<bool?>(true)));

                var visit = new SiteVisitViewModel(new DialogManager(), site, _ => { });
                var rows = visit.DoneToday.ToList();
                visit.CheckThenSign(rows, "Dr Bulk", "DABR", promisedToAsk: true);

                Assert.Equal(3, windows.Asked.Count);   // the third test is not asked for after the second was refused
                Assert.Equal(1, rows.Count(r => TestManager.GetSession(r.SessionId)!.IsSigned));
                Assert.StartsWith("Signed 1 test. 2 tests not signed: Windows Hello did not confirm.", visit.Message);
                var signed = rows.Single(r => TestManager.GetSession(r.SessionId)!.IsSigned).SessionId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                Assert.Single(AuditTrail.For("TestSession", signed), e => e is { Action: AuditTrail.Signed, NewValue: "Dr Bulk, DABR" });
                Assert.Single(AuditTrail.For("TestSession", signed), e => e is { Action: AuditTrail.Confirmed, Field: AuditTrail.ConfirmationField, NewValue: "Windows Hello" });

                // The rest: what the dialog promised no longer holds, so nothing is signed without a question.
                windows.Asked.Clear();
                Assert.Null(await HelloUnlock.Current.TurnOffAsync(GlobalConfig.currentUser!, "any", (_, _) => Task.FromResult<bool?>(true)));
                visit.CheckThenSign(rows, "Dr Bulk", "DABR", promisedToAsk: true);
                Assert.StartsWith("Nothing signed: Windows Hello was turned off", visit.Message);
                Assert.Equal(1, rows.Count(r => TestManager.GetSession(r.SessionId)!.IsSigned));
            }
            finally
            {
                HelloUnlock.Current = HelloUnlock.For(new NoWindowsHello());
                GlobalConfig.currentUser = null;
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            }
        }
    }

    [AvaloniaFact]
    public void Sign_All_says_which_tests_were_not_signed()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            try
            {
                var a = Complete(unit, DateTime.Today).Id!.Value;
                var b = Complete(unit, DateTime.Today).Id!.Value;
                var visit = new SiteVisitViewModel(new DialogManager(), site, _ => { });
                var rows = visit.DoneToday.ToList();
                TestManager.Sign(b, "Elsewhere", "MS");   // signed on another screen after the plan was read

                visit.CheckThenSign(rows, "Dr Bulk", "DABR", promisedToAsk: false);

                Assert.True(TestManager.GetSession(a)!.IsSigned);
                Assert.Equal("Elsewhere", TestManager.GetSession(b)!.SignedBy);
                Assert.StartsWith("Signed 1 of 2 tests. Not signed: ", visit.Message);
                Assert.Contains("already signed", visit.Message);
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void Mark_Reports_Sent_marks_the_ticked_signed_reports_with_the_chosen_date()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            try
            {
                var a = Complete(unit, DateTime.Today).Id!.Value;
                var b = Complete(unit, DateTime.Today).Id!.Value;
                var unsigned = Complete(unit, DateTime.Today).Id!.Value;
                BulkSign.SignAll([a, b], "Dr Bulk", "DABR");
                var visit = new SiteVisitViewModel(new DialogManager(), site, _ => { });
                Assert.True(visit.CanMarkReportsSent);
                Assert.Equal(DateTime.Today, visit.SentDate);
                Assert.False(visit.DoneToday.Single(r => r.SessionId == unsigned).CanTick);
                visit.DoneToday.Single(r => r.SessionId == b).IsChecked = false;
                visit.SentDate = DateTime.Today.AddDays(-1);

                visit.MarkReportsSentCommand.Execute(null);

                var deliveries = ReportDeliveries.ForUnit(unit.id!.Value);
                Assert.Equal(DateTime.Today.AddDays(-1), deliveries[a].SentDate);
                Assert.False(deliveries.ContainsKey(b));
                Assert.StartsWith("Marked sent on", visit.Message);
                Assert.Equal($"Sent {DateTime.Today.AddDays(-1):yyyy-MM-dd}", visit.DoneToday.Single(r => r.SessionId == a).StateText);
                Assert.True(visit.CanMarkReportsSent);   // b is still to send
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void A_client_or_trainee_gets_neither_Sign_All_nor_Mark_Reports_Sent()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            try
            {
                var a = Complete(unit, DateTime.Today).Id!.Value;
                Complete(unit, DateTime.Today);
                TestManager.Sign(a, "Dr Test", "MS");
                foreach (var level in new[] { AccessLevels.Client, AccessLevels.Trainee })
                {
                    SignInAs(level);
                    var visit = new SiteVisitViewModel(new DialogManager(), site, _ => { });
                    Assert.False(visit.CanEdit);
                    Assert.False(visit.CanSignAll);
                    Assert.False(visit.CanMarkReportsSent);
                    Assert.All(visit.DoneToday, r => Assert.False(r.CanTick));
                    visit.SignAllCommand.Execute(null);
                    Assert.Null(visit.Signer);
                }
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    [AvaloniaFact]
    public void The_visit_summary_shows_a_tick_for_a_report_to_send_and_opens_Sign_All_over_itself()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            try
            {
                var signed = Complete(unit, DateTime.Today).Id!.Value;
                Complete(unit, DateTime.Today);
                TestManager.Sign(signed, "Dr Test", "MS");
                // The survey's finish step carries the plan's reports of the day (the Site Visit dialog is gone, SWS-04).
                var survey = new SiteSurveyViewModel(new DialogManager(), site);
                survey.FinishCommand.Execute(null);
                var visit = survey.Visit;
                var window = Olympus_2.Tests.TestSupport.TestWindows.Show(new Olympus_2.Views.SiteSurveyView { DataContext = survey }, 1400, 1000);

                var ticks = window.GetVisualDescendants().OfType<Avalonia.Controls.CheckBox>().Where(c => c.IsEffectivelyVisible).ToList();
                Assert.True(Assert.Single(ticks).IsChecked);

                visit.SignAllCommand.Execute(null);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.Contains(window.GetVisualDescendants().OfType<Olympus_2.Views.SignTestView>(), v => ReferenceEquals(v.DataContext, visit.Signer));
                window.Close();
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }

    // ------------------------------------------------------------------ the Test Results tab

    [AvaloniaFact]
    public void Mark_all_signed_as_sent_marks_every_signed_unsent_test_of_the_unit_today()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            try
            {
                var a = Complete(unit, DateTime.Today.AddDays(-10)).Id!.Value;
                var b = Complete(unit, DateTime.Today).Id!.Value;
                var unsigned = Complete(unit, DateTime.Today).Id!.Value;
                BulkSign.SignAll([a, b], "Dr Bulk", "DABR");
                var testing = new UnitTestingViewModel(new DialogManager(), readOnly: false, (_, _, _) => { });
                testing.Load(unit, site);
                Assert.Equal(3, testing.SessionCount);
                Assert.True(testing.CanMarkAllSent);

                testing.MarkAllSentCommand.Execute(null);

                var deliveries = ReportDeliveries.ForUnit(unit.id!.Value);
                Assert.Equal(DateTime.Today, deliveries[a].SentDate);
                Assert.Equal(DateTime.Today, deliveries[b].SentDate);
                Assert.False(deliveries.ContainsKey(unsigned));
            }
            finally
            {
                GlobalConfig.currentUser = null;
            }
        }
    }
}
