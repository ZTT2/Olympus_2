using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models.Money;

/// <summary>Who an agreement, a quote or an invoice is for: one site, or one site group with every group below it, with its name and address.</summary>
public sealed record MoneyClient(int? SiteId, int? HealthSystemId, string Name, string? BillTo)
{
    public bool IsSystem => HealthSystemId is not null;

    /// <summary>The site groups as their tree, then the sites by name. Archived and merged sites are left out.</summary>
    public static List<MoneyClient> All()
    {
        if (!PriceAccess.IsStaff) return [];
        var tree = HealthSystemTree.Read();
        var systems = tree.Nodes.Select(n => new MoneyClient(null, n.System.Id, n.System.Name, null) { Label = $"{n.Path} (site group)" });
        var sites = Db.Query($"SELECT ID, SiteName, FacilityName, AddressLine1, AddressLine2, City, State, ZIP FROM Sites s WHERE {LiveRecords.Site("s")} ORDER BY SiteName COLLATE NOCASE",
            r => new MoneyClient(r.Int(0), null, r.Str(1) ?? string.Empty, Address(r.Str(2), r.Str(3), r.Str(4), r.Str(5), r.Str(6), r.Str(7))));
        return [.. systems, .. sites];
    }

    /// <summary>The sites a client stands for now: itself, or the sites in use in the group and in every group below it.</summary>
    public IReadOnlyCollection<int> SiteIds()
    {
        if (SiteId is { } site) return [site];
        if (HealthSystemId is not { } group) return [];
        var below = HealthSystemTree.Read().SitesBelow(group);
        return Db.Query($"SELECT ID FROM Sites s WHERE {LiveRecords.Site("s")}", r => r.GetInt32(0)).Where(below.Contains).ToList();
    }

    /// <summary>The name in a list of choices; a group with the groups it is in.</summary>
    public string Label { get; init; } = Name;

    private static string? Address(string? facility, string? line1, string? line2, string? city, string? state, string? zip)
    {
        var region = string.Join(' ', new[] { state, zip }.Where(p => !string.IsNullOrWhiteSpace(p)));
        var town = string.Join(", ", new[] { city, region }.Where(p => !string.IsNullOrWhiteSpace(p)));
        return string.Join('\n', new[] { facility, line1, line2, town }.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim())).NullIfBlank();
    }

    public override string ToString() => Label;
}
