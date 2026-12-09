using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.Integration;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Edit in place (SWS-01, FUP-04): the hub's side sheet with the records' own editors and the Follow-ups sheet.</summary>
public class SiteWorkspaceSheetTests
{
    private static void SignIn() => GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");

    private static (int Site, Units Failing) Seed()
    {
        var site = TestingTestData.AddSite("Cedar Ridge");
        var failing = TestingTestData.AddUnit(site, Modalities.XRayRoom, "Siemens", "Ysio", "SN-FAIL", null);
        var session = TestingTestData.CompleteSession(failing, DateTime.Today.AddMonths(-13));
        session.Results[0].Status = TestStatus.Fail;
        TestManager.SaveSession(session);
        TestIssues.OpenForFailures(session, DateTime.UtcNow);
        return (site, EquipmentManager.GetUnit(failing.id!.Value)!);
    }

    [AvaloniaFact]
    public void Edit_Unit_opens_the_units_own_editor_in_the_sheet_and_a_change_makes_it_unsaved()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing) = Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site, null, WorkspaceTabKind.Units);
            page.SelectedRow = page.Rows.First(r => r.Key == SiteWorkspaceRequest.UnitKey(failing.id));
            Assert.True(page.ShowsDetail);

            page.EditRowCommand.Execute(null);   // F2

            var sheet = Assert.IsType<WorkspaceSheet>(page.Sheet.Editor);
            var editor = Assert.IsType<UnitEditorViewModel>(sheet.Editor);
            Assert.True(page.IsSheetOpen);
            Assert.False(page.ShowsDetail);   // the sheet takes the details pane's place
            Assert.False(sheet.IsDirty);

            editor.Room = "Room 12";
            Assert.True(sheet.IsDirty);

            page.SaveSheetCommand.Execute(null);
            Assert.False(page.IsSheetOpen);
            Assert.Equal("Room 12", EquipmentManager.GetUnit(failing.id!.Value)!.Room);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Ctrl_N_on_the_Contacts_tab_adds_a_contact_in_the_sheet()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, _) = Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site, null, WorkspaceTabKind.Contacts);

            page.AddOnTabCommand.Execute(null);

            var sheet = Assert.IsType<WorkspaceSheet>(page.Sheet.Editor);
            Assert.Equal("Add Contact", sheet.Title);
            var contact = Assert.IsType<SiteContactsViewModel>(sheet.Editor);
            contact.Name = "Dana Reyes";
            contact.Phone = "555-0100";
            page.SaveSheetCommand.Execute(null);

            Assert.False(page.IsSheetOpen);
            Assert.Equal("Dana Reyes", Assert.Single(SiteContacts.ForSite(site)).Name);

            // Cancel closes without saving.
            page.AddOnTabCommand.Execute(null);
            page.CancelSheetCommand.Execute(null);
            Assert.False(page.IsSheetOpen);
            Assert.Single(SiteContacts.ForSite(site));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_follow_up_opens_the_Follow_ups_pages_own_sheet_in_the_hub()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        var (site, failing) = Seed();
        var issue = TestIssues.Get(failing.id, includeResolved: true).Single();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(SiteWorkspaceRequest.FollowUp(site, failing.id, issue.Id));

            Assert.True(page.IsFollowUpSheetOpen);
            var host = Assert.IsType<FollowUpsViewModel>(page.FollowUpHost);
            Assert.True(host.IsHostedInHub);
            Assert.Equal(issue.Id, host.Selected?.Issue.Id);
            Assert.False(host.CanOpenInSiteWorkspace);   // already in the hub

            host.CloseDetailsCommand.Execute(null);
            Assert.False(page.IsSheetOpen);
            Assert.Null(page.FollowUpHost);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [Fact]
    public void A_document_hand_off_asks_for_its_sheet_and_a_follow_up_hand_off_too()
    {
        Assert.True(SiteWorkspaceRequest.FollowUp(1, 2, 3).OpensSheet);
        Assert.True(SiteWorkspaceRequest.Document(1, 3).OpensSheet);
        Assert.False(SiteWorkspaceRequest.UnitRow(1, 2).OpensSheet);
    }

    [AvaloniaFact]
    public void A_units_Equipment_Manager_tabs_are_hosted_and_a_service_call_opens_in_the_sheet()
    {
        using var db = TestDatabase.Create();
        db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        var (site, failing) = Seed();
        SignIn();
        try
        {
            var page = new SiteWorkspaceViewModel();
            page.Show(site, failing.id, WorkspaceTabKind.ServiceLog);

            Assert.True(page.IsHostedUnitTab);
            Assert.False(page.IsList);
            Assert.Equal(WorkspaceTabKind.ServiceLog, page.UnitTabs.Shown);
            Assert.Equal(failing.id, page.UnitTabs.Unit?.id);
            Assert.DoesNotContain(page.MoreActions, a => a.Label == "Open in Equipment Manager");

            page.AddOnTabCommand.Execute(null);   // Ctrl+N: Add Service Call, in the hub's sheet (not a dialog)
            var sheet = Assert.IsType<WorkspaceSheet>(page.Sheet.Editor);
            var call = Assert.IsType<ServiceCallEditorViewModel>(sheet.Editor);
            call.Vendor = "Siemens Healthineers";
            page.SaveSheetCommand.Execute(null);

            Assert.False(page.IsSheetOpen);
            Assert.Equal("Siemens Healthineers", Assert.Single(ServiceCalls.Get(failing.id!.Value)).Vendor);

            page.GoTo(WorkspaceTabKind.Overview);
            Assert.False(page.IsHostedUnitTab);
            Assert.Null(page.UnitTabs.Shown);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
