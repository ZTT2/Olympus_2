using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Messages;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Integration;

/// <summary>The context rail's "What changed" list (MSG.01, shared change feed block 26).</summary>
public class ConversationContextTests
{
    [Fact]
    public void What_changed_lists_the_site_s_unit_changes_and_not_other_sites()
    {
        using var db = TestDatabase.Create();
        GlobalConfig.currentUser = TestUsers.AddAccount("msg-admin", AccessLevels.Administrator);
        var (site, unit) = db.AddSiteAndUnit();
        var (otherSite, otherUnit) = db.AddSiteAndUnit("Other Clinic", "SN-2");
        unit.Room = "4";
        EquipmentManager.EditUnit(unit);
        otherUnit.Room = "9";
        EquipmentManager.EditUnit(otherUnit);

        var context = ConversationContext.Read(site.SiteID!.Value, null, DateTime.Today);

        Assert.True(context.HasChanges);
        Assert.Contains(context.ChangeLines, l => l.Contains("Room: 3 → 4"));
        Assert.DoesNotContain(context.ChangeLines, l => l.Contains("→ 9"));
        Assert.True(context.ChangeLines.Count <= ConversationContext.ChangeLimit);
        Assert.False(ConversationContext.Read(otherSite.SiteID!.Value, null, DateTime.Today.AddDays(ConversationContext.ChangeDays + 2)).HasChanges);
    }
}
