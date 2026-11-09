using System;
using System.Globalization;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;

namespace Olympus_2.Tests.Integration;

/// <summary>The one way into the database (Db) and the one day format (IsoDate).</summary>
public class DbHelperTests
{
    [Fact]
    public void CountRows_counts()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        Assert.Equal(1, Db.CountRows("Units"));
    }

    [Fact]
    public void CountRows_refuses_a_name_that_is_not_a_table()
    {
        using var db = TestDatabase.Create();
        Assert.Throws<ArgumentException>(() => Db.CountRows("Units; DROP TABLE Units"));
    }

    [Fact]
    public void ToIsoDay_ignores_the_current_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");
            Assert.Equal("2026-11-09", new DateTime(2026, 11, 9).ToIsoDay());
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void ParseIsoDay_round_trips() => Assert.Equal(new DateTime(2026, 11, 9), IsoDate.ParseIsoDay("2026-11-09"));

    [Fact]
    public void Units_of_a_site_are_counted_without_a_cast()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        Assert.Throws<InvalidOperationException>(() => new EquipmentManager().DeleteSite(site.SiteID));
        var plan = string.Join(" ", Db.Query("EXPLAIN QUERY PLAN SELECT COUNT(*) FROM Units WHERE SiteID = $id", r => r.GetString(3), ("$id", site.SiteID)));
        Assert.Contains("IX_Units_Site", plan);
    }
}
