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
    public void TryCountRows_is_false_for_a_missing_table()
    {
        using var db = TestDatabase.Create();
        Assert.False(Db.TryCountRows("NoSuchTable", out var count));
        Assert.Equal(0, count);
        Assert.True(Db.TryCountRows("Units", out _));
    }

    [Fact]
    public void CountRows_ignores_the_case_of_the_table_name()
    {
        using var db = TestDatabase.Create();
        db.AddSiteAndUnit();
        Assert.Equal(1, Db.CountRows("units"));
        Assert.True(Db.TryCountRows("UNITS", out var count));
        Assert.Equal(1, count);
    }

    [Fact]
    public void A_site_with_units_cannot_be_deleted_even_when_SiteID_text_is_not_canonical()
    {
        using var db = TestDatabase.Create();
        var (site, _) = db.AddSiteAndUnit();
        Db.Execute("UPDATE Units SET SiteID = ' ' || SiteID");
        Assert.Throws<InvalidOperationException>(() => new EquipmentManager().DeleteSite(site.SiteID));
    }
}
