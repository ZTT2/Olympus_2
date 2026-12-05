using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dosimetry;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The <c>CanEdit</c> and <c>CanChange</c> guards of the Quality Control, Dosimetry and Follow-ups pages, and the
/// <c>if (!CanEdit) return</c> in their commands (OLY-78 audit H4). The model classes also refuse a Client, but
/// they let a write through when nobody is signed in, so the "signed out" cases below prove the page guard itself.
/// </summary>
public class EditGuardViewModelTests
{
    private static User? SignIn(string who)
    {
        GlobalConfig.currentUser = who switch
        {
            "nobody" => null,
            "client" => new User { UserId = 91, Username = "client.guard", FirstName = "Clara", AccessLevel = AccessLevels.Client },
            "physicist" => new User { UserId = 92, Username = "phys.guard", FirstName = "Pat", AccessLevel = AccessLevels.Physicist },
            "admin" => new User { UserId = 93, Username = "admin.guard", FirstName = "Ada", AccessLevel = AccessLevels.Administrator },
            _ => throw new ArgumentOutOfRangeException(nameof(who))
        };
        return GlobalConfig.currentUser;
    }

    public static TheoryData<string> CannotEdit() => Users("nobody", "client");
    public static TheoryData<string> CanEditUsers() => Users("physicist", "admin");

    private static TheoryData<string> Users(params string[] names)
    {
        var data = new TheoryData<string>();
        foreach (var name in names) data.Add(name);
        return data;
    }

    // ------------------------------------------------------------------ properties

    [AvaloniaTheory]
    [MemberData(nameof(CannotEdit))]
    public void Pages_do_not_allow_editing_for_a_client_or_nobody(string who)
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(who);
            Assert.False(new QualityControlViewModel().CanEdit);
            Assert.False(new DosimetryViewModel().CanEdit);
            Assert.False(new FollowUpsViewModel().CanEdit);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(CanEditUsers))]
    public void Pages_allow_editing_for_a_physicist_or_administrator(string who)
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(who);
            Assert.True(new QualityControlViewModel().CanEdit);
            Assert.True(new DosimetryViewModel().CanEdit);
            Assert.True(new FollowUpsViewModel().CanEdit);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ Quality Control

    private static (QualityControlViewModel Page, int CheckId, int CtUnitId) QcPage(TestDatabase db, string who)
    {
        var (site, unit) = db.AddSiteAndUnit();
        var ct = new Units { SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution", SerialNumber = "CT-GUARD-1" };
        Assert.True(EquipmentManager.AddUnit(ct));
        var checkId = QualityControl.AddCheck(new QcCheck
        {
            UnitId = unit.id!.Value, Name = "Output constancy", Frequency = QcCheck.Daily, LowLimit = 1, HighLimit = 3, Units = "mGy", CreatedDate = DateTime.Today
        });

        SignIn(who);
        var page = new QualityControlViewModel();
        page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
        return (page, checkId, ct.id!.Value);
    }

    [AvaloniaTheory]
    [MemberData(nameof(CannotEdit))]
    public void QC_commands_write_nothing_for_a_client_or_nobody(string who)
    {
        using var db = TestDatabase.Create();
        try
        {
            var (page, checkId, ctUnitId) = QcPage(db, who);

            page.SelectedUnit = page.Units.Single(u => u.Unit.Modality == Modalities.XRayRoom);
            var row = page.Checks.Single();
            row.Value = "2";
            row.RecordCommand.Execute(null);
            Assert.Empty(QualityControl.History(checkId));

            page.SelectedCheck = row;
            page.RetireCheckCommand.Execute(null);
            Assert.Single(QualityControl.ChecksFor(page.SelectedUnit!.Unit.id!.Value));

            page.SelectedUnit = page.Units.Single(u => u.Unit.id == ctUnitId);
            Assert.False(page.CanAddStandard);
            page.AddStandardChecksCommand.Execute(null);
            Assert.Empty(QualityControl.ChecksFor(ctUnitId));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void QC_commands_write_for_a_physicist()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (page, checkId, ctUnitId) = QcPage(db, "physicist");

            page.SelectedUnit = page.Units.Single(u => u.Unit.Modality == Modalities.XRayRoom);
            var row = page.Checks.Single();
            row.Value = "2";
            row.RecordCommand.Execute(null);
            Assert.Single(QualityControl.History(checkId));

            page.SelectedUnit = page.Units.Single(u => u.Unit.id == ctUnitId);
            Assert.True(page.CanAddStandard);
            page.AddStandardChecksCommand.Execute(null);
            Assert.NotEmpty(QualityControl.ChecksFor(ctUnitId));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ Follow-ups

    /// <summary>Saves a completed test with one failed result, which opens one Major follow-up.</summary>
    private static TestIssue OpenIssue(TestDatabase db)
    {
        var (_, unit) = db.AddSiteAndUnit();
        var session = TestingTestData.CompleteSession(unit, new DateTime(2026, 2, 2));
        session.Results[0].Status = TestStatus.Fail;
        TestIssues.OpenForFailures(session, new DateTime(2026, 2, 2, 12, 0, 0, DateTimeKind.Utc));
        return TestIssues.Get(includeResolved: true).First(i => i.TestId == session.Results[0].TestId);
    }

    [AvaloniaTheory]
    [MemberData(nameof(CannotEdit))]
    public void Follow_up_commands_change_nothing_for_a_client_or_nobody(string who)
    {
        using var db = TestDatabase.Create();
        try
        {
            var issue = OpenIssue(db);
            SignIn(who);
            var page = new FollowUpsViewModel();
            page.Selected = page.Items.Single(i => i.Issue.Id == issue.Id);
            Assert.False(page.CanChange);

            page.Severity = TestIssues.Critical;
            page.Responsible = "Someone";
            page.SaveDetailsCommand.Execute(null);
            page.MarkSiteToldCommand.Execute(null);
            page.AssignCommand.Execute("Someone else");
            page.Resolution = "Fixed by the guard test";
            page.ResolveCommand.Execute(null);

            var after = TestIssues.Get(includeResolved: true).Single(i => i.Id == issue.Id);
            Assert.Equal(TestIssues.Major, after.Severity);
            Assert.Null(after.Responsible);
            Assert.Null(after.NotifiedDate);
            Assert.True(after.IsOpen);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_physicist_can_change_an_open_follow_up_but_not_a_resolved_one()
    {
        using var db = TestDatabase.Create();
        try
        {
            var issue = OpenIssue(db);
            SignIn("physicist");
            var page = new FollowUpsViewModel();
            page.Selected = page.Items.Single(i => i.Issue.Id == issue.Id);
            Assert.True(page.CanChange);

            page.Resolution = "Collimator recalibrated";
            page.ResolveCommand.Execute(null);
            Assert.False(TestIssues.Get(includeResolved: true).Single(i => i.Id == issue.Id).IsOpen);

            page.SelectFolderCommand.Execute(page.Folders.Single(f => f.Key == FollowUpFolder.Resolved));
            page.Selected = page.Items.Single(i => i.Issue.Id == issue.Id);
            Assert.False(page.CanChange);   // still a physicist, but the follow-up is closed
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    // ------------------------------------------------------------------ Dosimetry

    private static (Avalonia.Controls.Window Window, DialogHost Host) ShowDialogs(DosimetryViewModel page)
    {
        var host = new DialogHost { Manager = page.Dialog };
        var window = new Avalonia.Controls.Window { Width = 1600, Height = 1000, Content = new Grid { Children = { host } } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, host);
    }

    /// <summary>True when the page's dialog host shows the dose report editor or the delete confirmation.</summary>
    private static bool ADoseReportDialogIsOpen(DialogHost host)
    {
        Dispatcher.UIThread.RunJobs();
        var shown = host.GetVisualDescendants().OfType<Control>().Any(c => c.DataContext is DoseReportEditorViewModel);
        var confirming = host.GetVisualDescendants().OfType<Button>().Any(b =>
            (b.Content as string ?? string.Join(" ", b.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text))).Trim() == "Delete");
        return shown || confirming;
    }

    [AvaloniaTheory]
    [MemberData(nameof(CannotEdit))]
    public void Dosimetry_commands_open_nothing_for_a_client_or_nobody(string who)
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            DoseReports.Save(new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = "MRN-GUARD" });
            SignIn(who);
            var page = new DosimetryViewModel();
            var (window, host) = ShowDialogs(page);
            page.Selected = page.Items.Single();
            Assert.False(page.CanEdit);
            Assert.False(page.NewCommand.CanExecute(null));

            page.NewCommand.Execute(null);
            page.EditCommand.Execute(null);
            page.DeleteCommand.Execute(null);

            Assert.False(ADoseReportDialogIsOpen(host));
            Assert.Equal("MRN-GUARD", Assert.Single(DoseReports.ForSites(null)).PatientMrn);
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Dosimetry_delete_asks_for_confirmation_for_a_physicist()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            DoseReports.Save(new DoseReport { SiteId = site.SiteID!.Value, PatientMrn = "MRN-GUARD" });
            SignIn("physicist");
            var page = new DosimetryViewModel();
            var (window, host) = ShowDialogs(page);
            page.Selected = page.Items.Single();
            Assert.True(page.NewCommand.CanExecute(null));

            page.DeleteCommand.Execute(null);

            Assert.True(ADoseReportDialogIsOpen(host));
            Assert.Single(DoseReports.ForSites(null));
            window.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
