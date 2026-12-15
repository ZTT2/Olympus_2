using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models;

/// <summary>The reads that include archived sites (Q75): the Archived sites list, an archived record, and a client's past reports.</summary>
public static partial class SiteArchive
{
    /// <summary>What the pages add to an archived site's name where it stands among others.</summary>
    public const string NameSuffix = " (archived)";

    /// <summary>The archived sites and their units.</summary>
    public static (List<Sites> Sites, List<Units> Units) ReadArchived()
    {
        var sites = EquipmentManager.GetAllSites().Where(s => s.IsArchived && s.SiteID is not null).ToList();
        if (sites.Count == 0) return ([], []);
        var ids = sites.Select(s => s.SiteID).ToHashSet();
        return (sites, EquipmentManager.GetAllUnits().Where(u => ids.Contains(u.SiteID)).ToList());
    }

    /// <summary>
    /// The archived sites among a client account's own (<paramref name="visible"/>) with their units, marked as archived and never due:
    /// the account can still open the signed reports it has. Nothing for a staff account, whose pages leave archived sites out.
    /// </summary>
    public static (List<Sites> Sites, List<Units> Units) ForClient(IReadOnlySet<int>? visible)
    {
        if (visible is null || visible.Count == 0) return ([], []);
        var (sites, units) = ReadArchived();
        sites = sites.Where(s => visible.Contains(s.SiteID!.Value)).ToList();
        units = units.Where(u => u.SiteID is { } id && visible.Contains(id)).ToList();
        foreach (var site in sites) site.Name += NameSuffix;
        foreach (var unit in units) unit.TestIntervalMonths = 0;   // not scheduled: an archived site has no due dates
        return (sites, units);
    }
}
