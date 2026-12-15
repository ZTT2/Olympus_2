using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;

namespace Olympus_2.Services;

/// <summary>
/// One read of the Sites and Units tables, shared by everything one refresh of a page needs (P4: read sites and units once per
/// refresh). Read it off the UI thread at the start of a page's refresh with <see cref="Read"/>, then pass it to each read that
/// needs a site, a site's units or the site names, instead of calling <c>EquipmentManager.GetSites()</c> and <c>GetUnits()</c>
/// again. Plain data: it does not change after it is read, so a later refresh reads a new one. Not filtered by access: callers
/// filter as they did before.
/// </summary>
public sealed class SitesAndUnits
{
    private readonly Dictionary<int, Sites> _sites;
    private readonly ILookup<int?, Units> _bySite;

    public SitesAndUnits(IReadOnlyList<Sites> sites, IReadOnlyList<Units> units)
    {
        Sites = sites;
        Units = units;
        _sites = sites.Where(s => s.SiteID is not null).GroupBy(s => s.SiteID!.Value).ToDictionary(g => g.Key, g => g.First());
        _bySite = units.ToLookup(u => u.SiteID);
    }

    /// <summary>Reads both tables once (call off the UI thread).</summary>
    public static SitesAndUnits Read() => new(EquipmentManager.GetSites(), EquipmentManager.GetUnits());

    /// <summary>Reads the archived sites and their units (Q75), which every other read leaves out.</summary>
    public static SitesAndUnits ReadArchived()
    {
        var (sites, units) = SiteArchive.ReadArchived();
        return new SitesAndUnits(sites, units);
    }

    public IReadOnlyList<Sites> Sites { get; }

    public IReadOnlyList<Units> Units { get; }

    public Sites? Site(int siteId) => _sites.GetValueOrDefault(siteId);

    /// <summary>Every unit of a site, retired ones too.</summary>
    public IReadOnlyList<Units> UnitsOf(int siteId) => _bySite[siteId].ToList();

    /// <summary>A site's name by its ID ("" for a site without one).</summary>
    public string SiteName(int? siteId) => siteId is { } id && _sites.TryGetValue(id, out var site) ? site.Name ?? string.Empty : string.Empty;
}
