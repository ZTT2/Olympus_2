using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Dashboard;
using Olympus_2.Tests.Infrastructure;
using static Olympus_2.Tests.VisitPlanning.PlanningTestData;

namespace Olympus_2.Tests.FieldWork;

/// <summary>Keys and badges custody (B3.01): states, sign out and back, lost, overdue lines in Do next, and the cascade when a site goes.</summary>
public class SiteKeysTests
{
    private static readonly DateTime Today = new(2026, 12, 15);

    [Fact]
    public void A_new_item_is_in_the_office_until_signed_out_then_out_then_overdue_then_back()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (site, _) = db.AddSiteAndUnit("Mercy North", "SN-1");
        var id = SiteKeys.Save(0, site.SiteID!.Value, "Key", "MRI suite key", "Tag 14", null);
        Assert.Equal(KeyState.InOffice, SiteKeys.ForSite(site.SiteID.Value, Today).Single().StateOn(Today));

        SiteKeys.SignOut(id, 5, "Dana Reyes", Today.AddDays(3), Today);
        var key = SiteKeys.ForSite(site.SiteID.Value, Today).Single();
        Assert.Equal(KeyState.Out, key.StateOn(Today));
        Assert.Equal(KeyState.Overdue, key.StateOn(Today.AddDays(4)));
        Assert.Equal(1, key.DaysOverdue(Today.AddDays(4)));
        Assert.Contains("Dana Reyes", key.StateText(Today));

        SiteKeys.Return(id, Today.AddDays(5));
        Assert.Equal(KeyState.InOffice, SiteKeys.ForSite(site.SiteID.Value, Today).Single().StateOn(Today.AddDays(5)));
    }

    [Fact]
    public void A_lost_item_cannot_be_signed_out_until_found()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (site, _) = db.AddSiteAndUnit("Mercy North", "SN-1");
        var id = SiteKeys.Save(0, site.SiteID!.Value, "Badge", "Visitor badge", null, null);
        SiteKeys.SetLost(id, true, Today);
        Assert.Equal(KeyState.Lost, SiteKeys.ForSite(site.SiteID.Value, Today).Single().StateOn(Today));
        Assert.Throws<InvalidOperationException>(() => SiteKeys.SignOut(id, null, "Lee", null, Today));
        SiteKeys.SetLost(id, false, Today);
        Assert.Equal(KeyState.InOffice, SiteKeys.ForSite(site.SiteID.Value, Today).Single().StateOn(Today));
    }

    [Fact]
    public void Problems_are_said_in_words_and_a_due_day_in_the_past_is_refused()
    {
        Assert.NotNull(SiteKeys.Problem("Key", " ", null));
        Assert.NotNull(SiteKeys.Problem("Nonsense", "x", null));
        Assert.Null(SiteKeys.Problem("Key", "Roof key", null));
        var key = new SiteKey(1, 1, "Key", "k", null, null, null, null, null, null, null, null);
        Assert.NotNull(SiteKeys.SignOutProblem(key, "Dana", Today.AddDays(-1), Today));
        Assert.NotNull(SiteKeys.SignOutProblem(key, "", null, Today));
        Assert.Null(SiteKeys.SignOutProblem(key, "Dana", null, Today));
    }

    [Fact]
    public void Only_overdue_items_are_listed_for_Do_next_and_name_the_site_and_holder()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (site, _) = db.AddSiteAndUnit("Mercy North", "SN-1");
        var late = SiteKeys.Save(0, site.SiteID!.Value, "Key", "Roof key", null, null);
        var fine = SiteKeys.Save(0, site.SiteID.Value, "Fob", "Gate fob", null, null);
        SiteKeys.SignOut(late, null, "Dana Reyes", Today.AddDays(1), Today);
        SiteKeys.SignOut(fine, null, "Lee Cho", Today.AddDays(30), Today);
        var overdue = SiteKeys.Overdue(Today.AddDays(5));
        var one = Assert.Single(overdue);
        Assert.Equal("Mercy North", one.Site);
        var line = NextActions.KeyOverdue(one.Key.Id, one.Key.Label, one.Key.HolderName, one.Site, one.Key.DaysOverdue(Today.AddDays(5)), site.SiteID.Value);
        Assert.Equal(NextActionKind.KeyOverdue, line.Kind);
        Assert.Contains("Roof key", line.Title);
        Assert.Contains("Dana Reyes", line.Reason);
    }

    [Fact]
    public void Deleting_a_site_removes_its_keys()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (site, unit) = db.AddSiteAndUnit("Mercy North", "SN-1");
        SiteKeys.Save(0, site.SiteID!.Value, "Key", "Roof key", null, null);
        EquipmentManager.DeleteUnit(unit.id);
        EquipmentManager.DeleteSite(site.SiteID.Value);
        Assert.Empty(SiteKeys.ForSite(site.SiteID.Value, Today));
    }

    [Fact]
    public void A_client_account_cannot_change_keys()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = Admin;
        var (site, _) = db.AddSiteAndUnit("Mercy North", "SN-1");
        GlobalConfig.currentUser = Account("cli", "Cleo", "Client", AccessLevels.Client);
        Assert.ThrowsAny<Exception>(() => SiteKeys.Save(0, site.SiteID!.Value, "Key", "Roof key", null, null));
    }
}
