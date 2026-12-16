using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>One step of the path to a level: a group above it, or the top (<see cref="Key"/> null).</summary>
public sealed record SiteGroupStep(string? Key, string Name);

/// <summary>A site group in a list of sites. <see cref="Above"/> is the path of the groups it is in, empty at the top; <see cref="Sites"/> are the listed sites in it and below it.</summary>
public sealed record SiteGroupEntry(string Key, string Name, string Above, IReadOnlyCollection<int> Sites);

/// <summary>
/// What a list of sites shows with "Show site groups first": at the top the site groups and Ungrouped sites, in a group its child groups
/// and then its own sites. Worked out from the tree that was read with the sites, so it asks the database for nothing. A group without a
/// listed site is left out: no click leads to an empty list.
/// </summary>
public sealed record SiteGroupLevel(string? Key, IReadOnlyList<SiteGroupStep> Path, IReadOnlyList<SiteGroupEntry> Groups, IReadOnlySet<int> Sites)
{
    /// <summary>The level of the sites that are in no group. A group's own key is a Uid, so the two never meet.</summary>
    public const string UngroupedKey = "(ungrouped)";

    public const string UngroupedName = "Ungrouped sites";
    public const string TopName = "All site groups";

    /// <summary>The level above this one (null: the top); the top has none, see <see cref="IsTop"/>.</summary>
    public string? ParentKey => Path.Count > 1 ? Path[^2].Key : null;

    public bool IsTop => Path.Count == 1;

    /// <summary>
    /// The level <paramref name="key"/> of the listed <paramref name="sites"/>. A group that is gone gives the top; one that has no listed
    /// site (a filter hides them) gives the nearest group above it that has.
    /// </summary>
    public static SiteGroupLevel At(HealthSystemTree tree, string? key, IReadOnlyCollection<int> sites)
    {
        var top = new SiteGroupStep(null, TopName);
        var loose = sites.Where(s => tree.GroupOf(s) is null).ToHashSet();
        if (key == UngroupedKey && loose.Count > 0)
            return new SiteGroupLevel(key, [top, new SiteGroupStep(key, UngroupedName)], [], loose);

        var node = tree.FindKey(key);
        while (node is not null && !sites.Any(tree.SitesBelow(node.System.Id).Contains)) node = node.Parent;
        if (node is null)
        {
            var groups = Entries(tree, tree.Roots, sites);
            if (loose.Count > 0) groups.Add(new SiteGroupEntry(UngroupedKey, UngroupedName, string.Empty, loose));
            return new SiteGroupLevel(null, [top], groups, new HashSet<int>());
        }

        return new SiteGroupLevel(node.Key, [top, .. node.Trail.Select(n => new SiteGroupStep(n.Key, n.System.Name))],
            Entries(tree, node.Children, sites), tree.OwnSites(node.System.Id).Intersect(sites).ToHashSet());
    }

    /// <summary>The groups of every level whose name holds <paramref name="text"/> and that have a listed site.</summary>
    public static IReadOnlyList<SiteGroupEntry> Find(HealthSystemTree tree, string text, IReadOnlyCollection<int> sites) =>
        Entries(tree, tree.Nodes.Where(n => n.System.Name.ContainsText(text)), sites);

    /// <summary>The level where a site is listed.</summary>
    public static string KeyOf(HealthSystemTree tree, int siteId) => tree.GroupOf(siteId)?.Key ?? UngroupedKey;

    /// <summary>The path of a site's group, or "Ungrouped sites".</summary>
    public static string PathOf(HealthSystemTree tree, int siteId) => tree.GroupOf(siteId)?.Path ?? UngroupedName;

    private static List<SiteGroupEntry> Entries(HealthSystemTree tree, IEnumerable<HealthSystemNode> nodes, IReadOnlyCollection<int> sites) =>
        nodes.Select(n =>
        {
            var below = tree.SitesBelow(n.System.Id);
            return new SiteGroupEntry(n.Key, n.System.Name, n.Parent?.Path ?? string.Empty, sites.Where(below.Contains).ToList());
        }).Where(e => e.Sites.Count > 0).ToList();
}
