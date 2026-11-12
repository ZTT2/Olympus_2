using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The empty states and the guards of the Quality Control page's lists.</summary>
public class QualityControlListTests
{
    private static void SignIn(int level) =>
        GlobalConfig.currentUser = new User { UserId = 94, Username = "phys.list", FirstName = "Pat", AccessLevel = level };

    [AvaloniaFact]
    public void HasNoSite_is_true_until_a_site_is_chosen()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var page = new QualityControlViewModel();
            Assert.Null(page.SelectedSite);
            Assert.True(page.HasNoSite);
            Assert.False(page.SiteHasNoUnits);

            db.AddSiteAndUnit();
            page = new QualityControlViewModel();
            Assert.NotNull(page.SelectedSite);
            Assert.False(page.HasNoSite);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void SiteHasNoUnits_is_true_for_a_site_without_units_only()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (withUnits, _) = db.AddSiteAndUnit();
            EquipmentManager.AddSite(new Sites
            {
                Name = "Empty Clinic", FacilityName = "Empty Health", AddressLine1 = "2 Main St", City = "Anchorage",
                State = "Alaska", ZIP = "99501", Shortcode = "EC"
            });
            var page = new QualityControlViewModel();

            page.SelectedSite = page.Sites.Single(s => s.Name == "Empty Clinic");
            Assert.True(page.SiteHasNoUnits);
            Assert.False(page.HasNoSite);

            page.SelectedSite = page.Sites.Single(s => s.SiteID == withUnits.SiteID);
            Assert.False(page.SiteHasNoUnits);
            Assert.Single(page.Units);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void HasNoHistory_is_true_for_a_selected_check_with_no_records()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            QualityControl.AddCheck(new QcCheck
            {
                UnitId = unit.id!.Value, Name = "Output constancy", Frequency = QcCheck.Daily, CreatedDate = DateTime.Today
            });
            SignIn(AccessLevels.Physicist);
            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);

            Assert.NotNull(page.SelectedCheck);
            Assert.True(page.HasCheck);
            Assert.Empty(page.History);
            Assert.True(page.HasNoHistory);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void HasNoHistory_is_false_when_no_check_is_selected()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            SignIn(AccessLevels.Physicist);
            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);

            Assert.Empty(page.Checks);
            Assert.False(page.HasCheck);
            Assert.False(page.HasNoHistory);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Add_and_edit_check_open_a_dialog_for_a_physicist_with_a_unit_and_a_check()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            QualityControl.AddCheck(new QcCheck
            {
                UnitId = unit.id!.Value, Name = "Output constancy", Frequency = QcCheck.Daily, CreatedDate = DateTime.Today
            });
            SignIn(AccessLevels.Physicist);

            var adding = new QualityControlViewModel();
            adding.SelectedSite = adding.Sites.Single(s => s.SiteID == site.SiteID);
            var (addWindow, addHost) = DialogProbe.Show(adding.Dialog);
            Assert.False(DialogProbe.IsOpen(addHost));
            adding.AddCheckCommand.Execute(null);
            Assert.True(DialogProbe.IsOpen(addHost));
            addWindow.Close();

            var editing = new QualityControlViewModel();
            editing.SelectedSite = editing.Sites.Single(s => s.SiteID == site.SiteID);
            var (editWindow, editHost) = DialogProbe.Show(editing.Dialog);
            Assert.NotNull(editing.SelectedCheck);
            editing.EditCheckCommand.Execute(null);
            Assert.True(DialogProbe.IsOpen(editHost));
            editWindow.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Add_and_edit_check_open_no_dialog_when_not_allowed_or_nothing_is_selected()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            QualityControl.AddCheck(new QcCheck
            {
                UnitId = unit.id!.Value, Name = "Output constancy", Frequency = QcCheck.Daily, CreatedDate = DateTime.Today
            });

            // A client has a unit and a selected check, so only the access guard stops the commands.
            SignIn(AccessLevels.Client);
            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
            var (clientWindow, clientHost) = DialogProbe.Show(page.Dialog);
            Assert.False(page.CanEdit);
            Assert.NotNull(page.SelectedUnit);
            Assert.NotNull(page.SelectedCheck);
            page.AddCheckCommand.Execute(null);
            page.EditCheckCommand.Execute(null);
            Assert.False(DialogProbe.IsOpen(clientHost));
            Assert.Single(page.Checks);
            clientWindow.Close();

            // A physicist with a unit but no selected check: only the selection guard stops Edit.
            SignIn(AccessLevels.Physicist);
            page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
            var (noCheckWindow, noCheckHost) = DialogProbe.Show(page.Dialog);
            page.SelectedCheck = null;
            page.EditCheckCommand.Execute(null);
            Assert.False(DialogProbe.IsOpen(noCheckHost));
            noCheckWindow.Close();

            // A physicist with no site: no unit to add a check to.
            page = new QualityControlViewModel();
            page.SelectedSite = null;
            var (noSiteWindow, noSiteHost) = DialogProbe.Show(page.Dialog);
            Assert.Null(page.SelectedUnit);
            page.AddCheckCommand.Execute(null);
            page.EditCheckCommand.Execute(null);
            Assert.False(DialogProbe.IsOpen(noSiteHost));
            noSiteWindow.Close();
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Daily_QC_keeps_its_rows_and_shows_an_error_when_a_reload_fails()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, _) = db.AddSiteAndUnit();
            SignIn(AccessLevels.Physicist);
            var page = new QualityControlViewModel();
            Assert.Equal(site.SiteID, page.SelectedSite?.SiteID);
            Assert.Single(page.Units);
            Assert.False(page.Loading.HasError);

            db.RenameTable("QcChecks", "QcChecks_x");
            page.LoadUnitsCommand.Execute(null);

            Assert.Single(page.Units);
            Assert.True(page.Loading.HasError);

            db.RenameTable("QcChecks_x", "QcChecks");
            page.Loading.RetryCommand.Execute(null);

            Assert.Single(page.Units);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Daily_QC_drops_a_failed_load_when_its_site_is_no_longer_selected()
    {
        using var db = TestDatabase.Create();
        try
        {
            db.AddSiteAndUnit();
            SignIn(AccessLevels.Physicist);
            var page = new QualityControlViewModel();
            Assert.Single(page.Units);

            db.RenameTable("QcChecks", "QcChecks_x");
            page.LoadUnitsCommand.Execute(null);
            Assert.True(page.Loading.HasError);

            page.SelectedSite = null;
            Assert.Empty(page.Units);
            Assert.False(page.Loading.HasError);     // nothing is selected, so there is nothing left to report

            db.RenameTable("QcChecks_x", "QcChecks");
            page.Loading.RetryCommand.Execute(null);
            Assert.Empty(page.Units);                // and Retry does not bring back the units of a site no longer chosen
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    /// <summary>One site with two CT units (CT has standard checks), neither with a checklist yet.</summary>
    private static (int First, int Second) TwoCtUnits(TestDatabase db)
    {
        var (site, first) = db.AddSiteAndUnit();
        first.Modality = Modalities.CT;
        EquipmentManager.EditUnit(first);
        EquipmentManager.AddUnit(new Units
        {
            SiteID = site.SiteID, Modality = Modalities.CT, Make = "GE", Model = "Revolution",
            SerialNumber = "SN-2", Room = "9", Department = "Radiology"
        });
        var second = EquipmentManager.GetUnits().Single(u => u.SerialNumber == "SN-2");
        return (first.id!.Value, second.id!.Value);
    }

    [AvaloniaFact]
    public void Daily_QC_retry_keeps_the_unit_chosen_after_the_failure()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (first, second) = TwoCtUnits(db);
            var page = new QualityControlViewModel();
            Assert.Equal(first, page.SelectedUnit?.Unit.id);

            db.RenameTable("QcChecks", "QcChecks_x");
            page.LoadUnitsCommand.Execute(null);
            Assert.True(page.Loading.HasError);
            page.SelectedUnit = page.Units.Single(u => u.Unit.id == second);   // the user moves on while the banner shows

            db.RenameTable("QcChecks_x", "QcChecks");
            page.Loading.RetryCommand.Execute(null);

            Assert.Equal(second, page.SelectedUnit?.Unit.id);   // Retry reloads; it does not go back to the unit chosen before
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Daily_QC_does_not_offer_the_standard_checks_while_the_checklist_failed_to_load()
    {
        using var db = TestDatabase.Create();
        try
        {
            SignIn(AccessLevels.Physicist);
            var (_, second) = TwoCtUnits(db);
            var page = new QualityControlViewModel();
            Assert.True(page.CanAddStandard);   // loaded, and the unit has no checks yet

            db.RenameTable("QcChecks", "QcChecks_x");
            page.SelectedUnit = page.Units.Single(u => u.Unit.id == second);
            Assert.True(page.Loading.HasError);
            Assert.Empty(page.Checks);
            Assert.False(page.CanAddStandard);  // empty because the read failed, not because there are none

            db.RenameTable("QcChecks_x", "QcChecks");
            page.Loading.RetryCommand.Execute(null);
            Assert.True(page.CanAddStandard);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Daily_QC_clears_the_units_when_another_site_fails_to_load()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (first, _) = db.AddSiteAndUnit();
            EquipmentManager.AddSite(new Sites
            {
                Name = "Second Clinic", FacilityName = "Second Health", AddressLine1 = "2 Main St", City = "Anchorage",
                State = "Alaska", ZIP = "99501", Shortcode = "SC"
            });
            var second = EquipmentManager.GetSites().Single(s => s.Name == "Second Clinic");
            EquipmentManager.AddUnit(new Units
            {
                SiteID = second.SiteID, Modality = Modalities.XRayRoom, Make = "Siemens", Model = "Ysio",
                SerialNumber = "SN-2", Room = "4", Department = "Radiology"
            });
            SignIn(AccessLevels.Physicist);
            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == first.SiteID);
            Assert.Single(page.Units);

            db.RenameTable("QcChecks", "QcChecks_x");
            page.SelectedSite = page.Sites.Single(s => s.SiteID == second.SiteID);

            Assert.Empty(page.Units);
            Assert.True(page.Loading.HasError);

            db.RenameTable("QcChecks_x", "QcChecks");
            page.Loading.RetryCommand.Execute(null);

            Assert.Single(page.Units);
            Assert.False(page.Loading.HasError);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
