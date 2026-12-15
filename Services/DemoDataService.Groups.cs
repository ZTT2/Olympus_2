using System;
using System.Linq;
using Olympus_2.Data;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// The demonstration site groups: one health system with two regions that hold the demonstration facilities. They are marked by who made
/// them (<see cref="HealthSystem.IsDemonstration"/>), so a new name changes nothing. A real site is never put in one; what somebody put in one
/// goes up when it is removed, as with every deleted group.
/// </summary>
public static partial class DemoDataService
{
    /// <summary>The region of each facility, by its <see cref="DemoFacility.Code"/>.</summary>
    private static readonly (string Region, string[] Codes)[] DemoRegions = [("Western Region", ["CR", "PC"]), ("Eastern Region", ["LS", "SU", "BW"])];

    private const string DemoHealthSystem = "Cedar Valley Health (Demonstration)";

    /// <summary>Adds the groups when there are none, over the demonstration facilities that are in no group. Returns how many groups were added.</summary>
    internal static int EnsureDemoGroups()
    {
        if (HealthSystems.All().Any(g => g.IsDemonstration || g.ParentId is null && Same(g.Name, DemoHealthSystem))) return 0;
        var sites = DemoSites().Where(s => s.HealthSystemID is null)
            .GroupBy(s => Facilities.First(f => Same(f.Name, s.Name)).Code).ToDictionary(g => g.Key, g => g.Select(s => s.SiteID!.Value).ToList());
        var regions = DemoRegions.Select(r => (r.Region, Sites: r.Codes.Where(sites.ContainsKey).SelectMany(c => sites[c]).ToList())).Where(r => r.Sites.Count > 0).ToList();
        if (regions.Count == 0) return 0;

        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        var top = HealthSystems.Insert(transaction, DemoHealthSystem, null, HealthSystems.Kinds[0], null, Marker);
        foreach (var (name, regionSites) in regions)
        {
            var region = HealthSystems.Insert(transaction, name, null, HealthSystems.Kinds[1], top, Marker);
            foreach (var site in regionSites) HealthSystems.SetSite(transaction, site, null, region);
        }

        transaction.Commit();
        return regions.Count + 1;
    }

    /// <summary>Removes the marked groups, the highest first, so that a real site or group in one moves up once. Returns how many went.</summary>
    internal static int RemoveDemoGroups()
    {
        var groups = HealthSystemTree.Read().Nodes.Where(n => n.System.IsDemonstration).Select(n => n.System.Id).ToList();
        if (groups.Count == 0) return 0;
        using var connection = Db.Open();
        using var transaction = Db.BeginWrite(connection);
        foreach (var group in groups) HealthSystems.Delete(transaction, group);
        transaction.Commit();
        return groups.Count;
    }
}
