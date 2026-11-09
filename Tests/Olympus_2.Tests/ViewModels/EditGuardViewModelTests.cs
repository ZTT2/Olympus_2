using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Models.Testing;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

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
        db.AddSiteAndUnit();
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
        db.AddSiteAndUnit();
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
        Assert.True(new EquipmentManager().AddUnit(ct));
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
            page.NotifiedTodayCommand.Execute(null);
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

            page.ShowResolved = true;
            page.Selected = page.Items.Single(i => i.Issue.Id == issue.Id);
            Assert.False(page.CanChange);   // still a physicist, but the follow-up is closed
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
