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
            new EquipmentManager().AddSite(new Sites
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
    public void Add_and_edit_check_do_nothing_when_not_allowed_or_nothing_is_selected()
    {
        using var db = TestDatabase.Create();
        try
        {
            var (site, unit) = db.AddSiteAndUnit();
            QualityControl.AddCheck(new QcCheck
            {
                UnitId = unit.id!.Value, Name = "Output constancy", Frequency = QcCheck.Daily, CreatedDate = DateTime.Today
            });

            SignIn(AccessLevels.Client);
            var page = new QualityControlViewModel();
            page.SelectedSite = page.Sites.Single(s => s.SiteID == site.SiteID);
            Assert.False(page.CanEdit);
            page.AddCheckCommand.Execute(null);
            page.EditCheckCommand.Execute(null);
            Assert.Single(page.Checks);

            SignIn(AccessLevels.Physicist);
            page = new QualityControlViewModel();
            page.SelectedSite = null;
            Assert.Null(page.SelectedUnit);
            page.AddCheckCommand.Execute(null);
            page.EditCheckCommand.Execute(null);
            Assert.Empty(page.Checks);
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }
}
