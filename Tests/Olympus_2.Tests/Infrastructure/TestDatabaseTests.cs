using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Tests.Infrastructure;

public class TestDatabaseTests
{
    [Fact]
    public void Template_is_built_once_per_variant()
    {
        using (TestDatabase.Create()) { }
        var builds = TestDatabase.TemplateBuilds;
        using (TestDatabase.Create()) { }
        Assert.Equal(builds, TestDatabase.TemplateBuilds);
    }

    [Fact]
    public void A_change_in_one_database_is_not_in_the_next()
    {
        using (var a = TestDatabase.Create()) a.AddSiteAndUnit();
        using var b = TestDatabase.Create();
        Assert.Empty(new EquipmentManager().GetSites());
    }

    [Fact]
    public void Each_database_starts_signed_out_with_the_seeded_administrator()
    {
        using var db = TestDatabase.Create();
        Assert.Null(GlobalConfig.currentUser);
        Assert.NotNull(db.StoredPassword("Admin"));
    }
}
