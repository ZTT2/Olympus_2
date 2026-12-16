using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Audit;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Xunit;

namespace Olympus_2.Tests.Integration;

/// <summary>Nested site groups: the tree, what may go where, delete and move, and the roll-up at every level.</summary>
public sealed class SiteGroupTests : IDisposable
{
    private static readonly DateTime Today = DateTime.Today;
    private readonly TestDatabase _db;

    public SiteGroupTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        _db.SkipAdminPasswordChange();
        CalendarTaskRepository.EnsureTables();
        GlobalConfig.currentUser = UserManager.GetUsers().Single(u => u.Username == "Admin");
    }

    public void Dispose()
    {
        GlobalConfig.currentUser = null;
        _db.Dispose();
    }

    private static int Group(string name, int? parent = null, params int[] sites) => HealthSystems.Save(null, name, null, sites, parent);

    /// <summary>A site with one unit tested so many days ago.</summary>
    private int Site(string name, int testedDaysAgo = 10)
    {
        var (site, unit) = _db.AddSiteAndUnit(name, "SN " + name);
        Db.Execute("UPDATE Units SET LastTested = $d WHERE ID = $id", ("$d", Today.AddDays(-testedDaysAgo).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), ("$id", unit.id));
        return site.SiteID!.Value;
    }

    private static string[] Paths() => HealthSystemTree.Read().Nodes.Select(n => n.Path).ToArray();

    [Fact]
    public void Groups_nest_and_a_group_holds_sites_and_groups()
    {
        var (north, south) = (Site("North"), Site("South"));
        var health = Group("Alpha Health", null, north);
        var region = Group("Region", health);
        var district = Group("District", region, south);

        var tree = HealthSystemTree.Read();
        Assert.Equal(["Alpha Health", "Alpha Health › Region", "Alpha Health › Region › District"], Paths());
        Assert.Equal([1, 2, 3], tree.Nodes.Select(n => n.Level));
        Assert.Equal(new[] { north, south }.Order(), tree.SitesBelow(health).Order());
        Assert.Equal([south], tree.SitesBelow(region));
        Assert.Empty(tree.OwnSites(region));
        Assert.Equal(district, tree.GroupOf(south)!.System.Id);
        // A site is in one group: a save with it in another one moves it.
        HealthSystems.Save(region, "Region", null, [south], health);
        Assert.Equal(region, HealthSystemTree.Read().GroupOf(south)!.System.Id);
    }

    [Fact]
    public void A_group_never_goes_into_itself_or_deeper_than_five_levels()
    {
        var chain = new List<int>();
        for (var i = 1; i <= 5; i++) chain.Add(Group("Level " + i, i == 1 ? null : chain[^1]));
        Assert.Contains("5 levels", Assert.Throws<ArgumentException>(() => Group("Level 6", chain[^1])).Message);
        Assert.Contains("inside one of its own", Assert.Throws<ArgumentException>(() => HealthSystems.Move(chain[0], chain[3])).Message);
        Assert.Contains("in itself", Assert.Throws<ArgumentException>(() => HealthSystems.Save(chain[1], "Level 2", null, null, chain[1])).Message);
        var two = Group("Other");
        Group("Other child", two);
        Assert.Contains("5 levels", Assert.Throws<ArgumentException>(() => HealthSystems.Move(two, chain[3])).Message);
        Assert.Throws<ArgumentException>(() => Group("Nowhere", 9999));
        HealthSystems.Move(two, chain[2]);
        HealthSystems.Move(chain[2], null);
        Assert.Contains("Level 3 › Level 4 › Level 5", Paths());
        Assert.Contains("Level 3 › Other › Other child", Paths());
    }

    [Fact]
    public void A_delete_moves_sites_and_groups_up_and_a_top_group_leaves_them_free()
    {
        var (north, south) = (Site("North"), Site("South"));
        var health = Group("Alpha Health");
        var region = Group("Region", health, north);
        var district = Group("District", region, south);
        Assert.Equal(new HealthSystemDeletion("Region", "Alpha Health", 1, 1), HealthSystems.Deletion(region));

        HealthSystems.Delete(region);
        Assert.Equal(["Alpha Health", "Alpha Health › District"], Paths());
        Assert.Equal(health, HealthSystemTree.Read().GroupOf(north)!.System.Id);
        HealthSystems.Delete(health);
        Assert.Equal(["District"], Paths());
        Assert.Null(HealthSystemTree.Read().GroupOf(north));
        Assert.Equal(district, HealthSystemTree.Read().GroupOf(south)!.System.Id);
        Assert.Equal(2, EquipmentManager.GetSites().Count);
        Assert.Contains(AuditTrail.For(HealthSystems.Entity, district.ToString(CultureInfo.InvariantCulture)), e => e is { Field: "Parent", OldValue: "Region", NewValue: "Alpha Health" });
    }

    [Fact]
    public void Many_sites_go_into_a_group_in_one_step_and_only_the_changed_ones_are_written()
    {
        var sites = Enumerable.Range(1, 12).Select(i => Site("Site " + i)).ToList();
        var health = Group("Alpha Health", null, sites[0]);
        var other = Group("Beta Health", null, sites[1]);
        Assert.Equal(11, HealthSystems.Assign(sites, health));
        Assert.Equal(0, HealthSystems.Assign(sites, health));
        Assert.Equal(12, HealthSystemTree.Read().OwnSites(health).Count);
        Assert.Empty(HealthSystemTree.Read().OwnSites(other));
        Assert.Equal(3, HealthSystems.Assign(sites.Take(3).ToList(), null));
        Assert.Equal(9, HealthSystemTree.Read().OwnSites(health).Count);
        Assert.ThrowsAny<InvalidOperationException>(() => HealthSystems.Assign(sites, 9999));
    }

    [Fact]
    public void A_name_is_used_once_in_a_group_and_a_list_tells_two_equal_names_apart()
    {
        var (alpha, beta) = (Group("Alpha"), Group("Beta"));
        Group("North", alpha);
        Group("North", beta);
        Assert.Throws<ArgumentException>(() => Group("north", alpha));
        var tree = HealthSystemTree.Read();
        Assert.Equal(["Alpha", "North (Alpha)", "Beta", "North (Beta)"], tree.Nodes.Select(tree.LabelOf));
    }

    [Fact]
    public void A_tree_that_is_broken_for_a_moment_shows_every_group_and_site()
    {
        var (north, south) = (Site("North"), Site("South"));
        var (a, b, c) = (Group("A", null, north), Group("B", null, south), Group("C"));
        Db.Execute("UPDATE HealthSystems SET ParentID = $p WHERE ID = $id", ("$p", b), ("$id", a));
        Db.Execute("UPDATE HealthSystems SET ParentID = $p WHERE ID = $id", ("$p", a), ("$id", b));
        Db.Execute("UPDATE HealthSystems SET ParentID = 9999 WHERE ID = $id", ("$id", c));
        Assert.Equal(["A", "A › B", "C"], Paths());
        Assert.Equal(2, HealthSystemTree.Read().SitesBelow(a).Count);
        Assert.Equal(3, HealthSystemCompliance.ReadAll(Today).Count);
        HealthSystems.Move(a, null);   // and it can be put right
        HealthSystems.Delete(a);
        Assert.Equal(["B", "C"], Paths());
    }

    [Fact]
    public void Every_level_rolls_up_the_sites_below_it_once_and_leaves_archived_ones_out()
    {
        var (good, bad, own, closed) = (Site("Good"), Site("Bad", 900), Site("Own"), Site("Closed", 900));
        var health = Group("Alpha Health", null, own);
        var east = Group("East", health, good);
        Group("West", health, bad, closed);
        SiteArchive.Archive(closed, "The contract ended", DateTime.Now);

        var all = HealthSystemCompliance.ReadAll(Today).ToDictionary(c => c.System.Name);
        var top = all["Alpha Health"];
        Assert.Equal((3, 3, 2, 1, 66, 1), (top.Sites.Count, top.Scheduled, top.UpToDate, top.Overdue, top.Percent, top.ArchivedSites));
        Assert.Equal(["West", "East"], top.Groups.Select(g => g.System.Name));
        Assert.Equal(["Own"], top.OwnSites.Select(s => s.Name));
        Assert.Equal((100, 0), (all["East"].Percent, all["West"].Percent));
        Assert.Equal(all["East"].NextDue, EquipmentManager.GetUnits().Where(u => u.SiteID == good).Select(_ => all["East"].Sites[0].NextDue).Single());

        var lines = HealthSystemCompliance.Csv(top).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToList();
        Assert.Equal(3, lines.Skip(1).Count(l => l.Contains(",Site,", StringComparison.Ordinal)));
        Assert.Equal(2, lines.Count(l => l.Contains(",Subtotal,", StringComparison.Ordinal)));
        Assert.StartsWith("Alpha Health,All sites,Total,3,3,2,66", lines[^1]);
        Assert.Contains(lines, l => l.StartsWith("Alpha Health › West,All sites,Subtotal,1,1,0,0", StringComparison.Ordinal));

        var year = HealthSystemSummary.Read(health, AnnualPeriod.LastTwelveMonths(Today), DateTime.Now)!;
        Assert.Equal((3, 1), (year.Sites.Count, year.ArchivedSites));
        Assert.Equal(3, year.Total.Units);
        Assert.Equal(["Own", "East", "Good", "Subtotal East", "West", "Bad", "Subtotal West", "All sites"], year.Lines().Select(l => l.Name));
        Assert.Equal(year.Total.Units, year.Sites.Sum(s => s.Counts.Units));
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(year.ToPdf(), 0, 4));
        Assert.Single(HealthSystemSummary.Read(east, AnnualPeriod.LastTwelveMonths(Today), DateTime.Now)!.Sites);
    }

    [Fact]
    public void Three_hundred_sites_in_forty_groups_roll_up_from_one_read()
    {
        using (var connection = Db.Open())
        using (var tx = Db.BeginWrite(connection))
        {
            for (var g = 1; g <= 40; g++)
                Db.Execute(tx, "INSERT INTO HealthSystems (ID, Name, ParentID) VALUES ($id, $n, $p)", ("$id", g), ("$n", "Group " + g), ("$p", g <= 4 ? null : g <= 12 ? (g - 5) % 4 + 1 : (g - 13) % 8 + 5));
            for (var s = 1; s <= 300; s++)
            {
                Db.Execute(tx, "INSERT INTO Sites (ID, SiteName, FacilityName, AddressLine1, City, State, ZIP, Shortcode, HealthSystemID) VALUES ($id, $n, 'F', 'A', 'C', 'AK', '1', 'S', $g)", ("$id", s), ("$n", "Site " + s), ("$g", (s - 1) % 40 + 1));
                for (var u = 0; u < 2; u++)
                    Db.Execute(tx, "INSERT INTO Units (SiteID, Modality, Make, Model, SerialNumber, LastTested) VALUES ($s, 'CT', 'GE', 'Revolution', $n, $d)", ("$s", s), ("$n", $"SN-{s}-{u}"),
                        ("$d", Today.AddDays(u == 0 ? -10 : -900).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            }

            tx.Commit();
        }

        var watch = Stopwatch.StartNew();
        var all = HealthSystemCompliance.ReadAll(Today);
        watch.Stop();
        Assert.Equal(40, all.Count);
        var roots = all.Where(c => c.Node.Parent is null).ToList();
        Assert.Equal((300, 600, 300, 300), (roots.Sum(r => r.Sites.Count), roots.Sum(r => r.Units), roots.Sum(r => r.UpToDate), roots.Sum(r => r.Overdue)));
        Assert.All(all, c => Assert.Equal(c.Sites.Count, c.Sites.Select(s => s.SiteId).Distinct().Count()));
        Assert.All(all, c => Assert.Equal(c.Units, c.OwnSites.Sum(s => s.Units) + c.Groups.Sum(g => g.Units)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"The roll-up took {watch.Elapsed.TotalSeconds:F1} s");
    }

    [Fact]
    public void A_client_and_a_trainee_see_and_change_nothing_of_the_tree()
    {
        var site = Site("North");
        var health = Group("Alpha Health", null, site);
        foreach (var access in new[] { AccessLevels.Client, AccessLevels.Trainee })
        {
            GlobalConfig.currentUser = new User { UserId = 900, Username = "other", AccessLevel = access };
            Assert.ThrowsAny<Exception>(() => HealthSystems.Move(health, null));
            Assert.ThrowsAny<Exception>(() => HealthSystems.Assign([site], null));
            Assert.ThrowsAny<Exception>(() => HealthSystems.Delete(health));
            Assert.ThrowsAny<Exception>(() => HealthSystemCompliance.ReadAll(Today));
        }

        GlobalConfig.currentUser = new User { UserId = 900, Username = "other", AccessLevel = AccessLevels.Client };
        Assert.Empty(HealthSystemTree.Read().Nodes);
        Assert.Null(HealthSystemTree.Read().GroupOf(site));
    }
}
