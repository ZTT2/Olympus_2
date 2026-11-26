using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// The design editor and the Shielding page with an Approved (locked) design (WP-03e): read-only with New Revision, and
/// the administrator's Return to Draft with a reason.
/// </summary>
public class ShieldingDesignLockEditorTests
{
    private static (Sites Site, Units Unit, int DesignId) AddApproved(TestDatabase db)
    {
        var (site, unit) = db.AddSiteAndUnit();
        var id = ShieldingManager.AddDesign(new ShieldingDesign
        {
            UnitID = unit.id, Name = "Rad Room", Revision = 1, Status = "Approved", DesignType = ShieldingOptions.DesignTypes[0],
            Barriers = { new ShieldingBarrier { Name = "North", Material = "Lead", SpecifiedThickness = "1/16 in" } }
        });
        return (site, unit, id);
    }

    [AvaloniaFact]
    public void An_approved_design_opens_read_only_even_for_edit_and_offers_new_revision()
    {
        using var db = TestDatabase.Create();
        var (site, unit, id) = AddApproved(db);
        var editor = ShieldingEditorTestHelper.NewEditor(site, unit, ShieldingEditorMode.Edit, ShieldingManager.GetDesign(id));
        try
        {
            Assert.True(editor.IsLocked);
            Assert.True(editor.IsReadOnly);
            Assert.False(editor.SwitchToEditCommand.CanExecute(null));
            Assert.True(editor.NewRevisionCommand.CanExecute(null));
            Assert.Equal(ShieldingManager.ApprovedLockMessage, editor.InfoMessage);

            editor.SwitchToEditCommand.Execute(null);
            Assert.True(editor.IsReadOnly);

            int? opened = null;
            editor.RevisionCreated = newId => opened = newId;
            editor.NewRevisionCommand.Execute(null);

            Assert.NotNull(opened);
            var revision = ShieldingManager.GetDesign(opened)!;
            Assert.Equal("Draft", revision.Status);
            Assert.Equal(2, revision.Revision);
            Assert.Equal("Approved", ShieldingManager.GetDesign(id)!.Status);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void A_draft_design_is_not_locked()
    {
        using var db = TestDatabase.Create();
        var (site, unit, id) = AddApproved(db);
        var draft = ShieldingManager.GetDesign(ShieldingManager.NewRevision(id))!;
        var editor = ShieldingEditorTestHelper.NewEditor(site, unit, ShieldingEditorMode.Edit, draft);
        try
        {
            Assert.False(editor.IsLocked);
            Assert.False(editor.IsReadOnly);
            Assert.False(editor.NewRevisionCommand.CanExecute(null));
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Return_to_draft_needs_a_reason_and_stores_the_draft_status()
    {
        using var db = TestDatabase.Create();
        var (_, _, id) = AddApproved(db);
        GlobalConfig.currentUser = new User { UserId = 1, Username = "admin.lock", FirstName = "Ada", AccessLevel = AccessLevels.Administrator };
        try
        {
            var dialog = new DesignReturnToDraftViewModel(new DialogManager(), id, "Rad Room Rev 1");
            dialog.ReturnToDraftCommand.Execute(null);
            Assert.NotNull(dialog.ReasonError);
            Assert.Equal("Approved", ShieldingManager.GetDesign(id)!.Status);

            dialog.Reason = "Approved by mistake";
            Assert.Null(dialog.ReasonError);
            dialog.ReturnToDraftCommand.Execute(null);
            Assert.Null(dialog.ValidationMessage);
            Assert.Equal("Draft", ShieldingManager.GetDesign(id)!.Status);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Only_an_administrator_sees_return_to_draft_and_only_for_an_approved_design()
    {
        using var db = TestDatabase.Create();
        try
        {
            GlobalConfig.currentUser = new User { UserId = 1, Username = "admin.lock", FirstName = "Ada", AccessLevel = AccessLevels.Administrator };
            var page = new ShieldingViewModel();
            page.DesignStatus = "Approved";
            Assert.True(page.CanReturnDesignToDraft);
            Assert.True(page.CanArchiveDesign);
            page.DesignStatus = "Archived";
            Assert.True(page.CanReturnDesignToDraft);
            Assert.False(page.CanArchiveDesign);
            page.DesignStatus = "Draft";
            Assert.False(page.CanReturnDesignToDraft);

            GlobalConfig.currentUser = new User { UserId = 2, Username = "phys.lock", FirstName = "Pat", AccessLevel = AccessLevels.Physicist };
            var physicistPage = new ShieldingViewModel();
            physicistPage.DesignStatus = "Approved";
            Assert.False(physicistPage.CanReturnDesignToDraft);
            Assert.True(physicistPage.CanArchiveDesign);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
