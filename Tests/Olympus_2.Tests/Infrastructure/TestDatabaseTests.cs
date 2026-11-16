using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Tests.Infrastructure;

public class TestDatabaseTests
{
    [Fact]
    public void The_plain_template_is_built_once()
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
        Assert.Empty(EquipmentManager.GetSites());
    }

    [Fact]
    public void Each_test_has_its_own_simulation_cache_folder()
    {
        string first;
        using (TestDatabase.Create()) first = Olympus_2.Services.Simulation.SimulationStore.Default.CacheRoot;
        using var db = TestDatabase.Create();
        var second = Olympus_2.Services.Simulation.SimulationStore.Default.CacheRoot;
        Assert.NotEqual(first, second);   // a CTDI table or preview another test made never shows here (T1)
        Assert.StartsWith(db.SimulationCacheParent, second, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_database_starts_signed_out_with_the_seeded_administrator()
    {
        GlobalConfig.currentUser = new User { Username = "left.signed.in", AccessLevel = AccessLevels.Physicist };
        using var db = TestDatabase.Create();
        Assert.Null(GlobalConfig.currentUser);
        Assert.NotNull(db.StoredPassword("Admin"));
    }
}
