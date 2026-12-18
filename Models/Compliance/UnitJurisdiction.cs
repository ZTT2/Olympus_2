using System.Collections.Generic;
using System.Linq;

namespace Olympus_2.Models.Compliance;

/// <summary>
/// The jurisdiction of a unit (glossary): its own <see cref="Units.RegulatedIn"/> when set (a mobile unit), else its site's region of its site's country
/// (<see cref="Sites.Country"/>, <see cref="Sites.State"/>). Whose regulatory limits apply to the unit comes from it (<see cref="RegulationLibrary.Chain"/>).
/// </summary>
public static class UnitJurisdiction
{
    /// <summary>The jurisdiction code of a site: its region's (<c>US-TX</c>), its country's when it has no region, or null when neither is known.</summary>
    public static string? CodeOf(Sites? site) => site is null ? null : RegulationLibrary.CodeFor(site.Country, site.State);

    /// <summary>The jurisdiction code of a unit at <paramref name="site"/> (null: the unit has no site).</summary>
    public static string? CodeOf(Units unit, Sites? site)
    {
        if (RegulationLibrary.FindCode(unit.RegulatedIn) is { } own) return own.Code;
        return site is null ? null : CodeOf(site);
    }

    /// <summary>The jurisdiction code of a unit, looking up its site.</summary>
    public static string? CodeOf(Units unit) =>
        RegulationLibrary.FindCode(unit.RegulatedIn)?.Code ?? (unit.SiteID is { } id ? CodeOf(EquipmentManager.GetSite(id)) : null);

    /// <summary>True when a code names a region, not only a country (<c>US-TX</c>, not <c>US</c>).</summary>
    public static bool IsRegion(string? code) => RegulationLibrary.FindCode(code) is { IsCountry: false, IsUnion: false };

    /// <summary>The sites whose state is missing or is not a region of their country: their units get no regional limits.</summary>
    public static List<Sites> WithoutRegion(IEnumerable<Sites> sites) => sites.Where(s => !IsRegion(CodeOf(s)) && RegulationLibrary.RegionsOf(s.Country).Count > 0).ToList();
}
