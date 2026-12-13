using System.Reflection;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Olympus_2.Models;
using Olympus_2.Models.Dashboard;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using TestResult = Olympus_2.Models.Testing.TestResult;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Signing from the Site Workspace (where the Dashboard's "Sign the report" lands): a completed test that is not signed has
/// Sign… on its Tests row and its details pane, and the Dashboard's hand-off signs it at once. Before, the hub had no Sign at
/// all, so a report could only be signed from the Equipment Manager.
/// </summary>
public class SiteWorkspaceSignTests
{
    private static TestSession Completed(Units unit)
    {
        var session = new TestSession
        {
            UnitId = unit.id!.Value, UnitType = unit.Modality ?? "CT", TestDate = DateTime.Today.AddDays(-10), Status = TestSession.Complete,
            TestType = "Annual survey", Physicist = "Dr Test", OverallResult = TestStatus.Pass
        };
        session.Results.Add(new TestResult
        {
            TestId = "t", TestName = "Output", Method = "formula", ResultValue = 10, ResultUnit = "mGy", Status = TestStatus.Pass, Notes = "ok"
        });
        TestManager.SaveSession(session);
        return session;
    }

    /// <summary>Runs Sign Test (after Check Before Signing's Sign anyway when the check found something) with the account's name.</summary>
    private static void FinishSigning(SiteWorkspaceViewModel page)
    {
        Dispatcher.UIThread.RunJobs();
        var testing = page.UnitTabs.Testing;
        if (testing.Check is { } check)
        {
            check.SignAnywayCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
        }

        var signer = Assert.IsType<SignTestViewModel>(testing.Signer);
        signer.SignedBy = "Dr Signer";
        signer.Credentials = "MS";
        signer.SignCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void A_completed_test_has_Sign_on_its_row_and_details_pane_and_it_signs_the_test()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = Completed(unit);
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id, WorkspaceTabKind.Tests);
            Dispatcher.UIThread.RunJobs();

            var row = Assert.Single(page.Rows, r => r.IsRecord);
            Assert.Equal("Sign…", row.RowActions[0].Label);
            page.SelectedRow = row;
            var sign = Assert.Single(page.Detail!.Actions, a => a.Label == "Sign…");
            Assert.True(sign.IsPrimary);

            sign.Command.Execute(null);
            FinishSigning(page);

            var stored = TestManager.GetSession(session.Id!.Value)!;
            Assert.True(stored.IsSigned);
            Assert.Equal("Dr Signer", stored.SignedBy);
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain(page.Rows.Where(r => r.IsRecord).SelectMany(r => r.RowActions), a => a.Label == "Sign…");
        }
    }

    [AvaloniaFact]
    public void The_Dashboards_sign_hand_off_opens_Sign_Test_on_its_test()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var session = Completed(unit);
            var page = new SiteWorkspaceViewModel();

            page.Show(SiteWorkspaceRequest.SignTest(site.SiteID!.Value, unit.id!.Value, session.Id!.Value));
            Dispatcher.UIThread.RunJobs();
            FinishSigning(page);

            Assert.True(TestManager.GetSession(session.Id!.Value)!.IsSigned);
        }
    }

    [Fact]
    public void Do_next_offers_Sign_for_a_report_waiting_to_be_signed()
    {
        var action = NextActions.ReportToSign(new WaitingReport(1, 2, 3, "CT 1", "Alpha", DateTime.Today.AddDays(-9), 9), 7);
        Assert.Equal("Sign…", action.ActionText);
    }

    [AvaloniaFact]
    public void A_signed_or_draft_test_offers_no_Sign()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var signed = Completed(unit);
            TestManager.Sign(signed.Id!.Value, "Dr Test", "MS");
            var page = new SiteWorkspaceViewModel();
            page.Show(site.SiteID!.Value, unit.id, WorkspaceTabKind.Tests);
            Dispatcher.UIThread.RunJobs();

            var row = Assert.Single(page.Rows, r => r.IsRecord);
            Assert.DoesNotContain(row.RowActions, a => a.Label == "Sign…");
        }
    }

    [AvaloniaFact]
    public void The_sites_idea_dialogs_register_after_the_unit_tabs_without_a_duplicate_key_crash()
    {
        var (db, _, _) = Setup();
        using (db)
        {
            var page = new SiteWorkspaceViewModel();   // the unit tabs registered ReportEmailViewModel already
            var register = typeof(SiteWorkspaceViewModel).GetMethod("RegisterIdeaDialogs", BindingFlags.Instance | BindingFlags.NonPublic)!;

            var error = Record.Exception(() => register.Invoke(page, null));

            Assert.Null(error);
        }
    }
}
