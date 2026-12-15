using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Data;

namespace Olympus_2.Models;

/// <summary>One site group in the tree. <see cref="Level"/> is 1 at the top.</summary>
public sealed class HealthSystemNode(HealthSystem system, HealthSystemNode? parent)
{
    public HealthSystem System { get; } = system;
    public HealthSystemNode? Parent { get; } = parent;
    public int Level { get; } = (parent?.Level ?? 0) + 1;

    /// <summary>The groups in this one, by name.</summary>
    public List<HealthSystemNode> Children { get; } = [];

    /// <summary>The group's name in saved views and filters: the same on every computer, and after a rename or a move.</summary>
    public string Key => System.Uid.Length > 0 ? System.Uid : "#" + System.Id;

    /// <summary>From the top down to this group.</summary>
    public IReadOnlyList<HealthSystemNode> Trail => Parent is null ? [this] : [.. Parent.Trail, this];

    /// <summary>"Lakeside Health › North Region".</summary>
    public string Path => string.Join(" › ", Trail.Select(n => n.System.Name));
}

/// <summary>
/// The site groups as a tree, with the sites in each (Q31), from one read. It never fails on a tree that is broken for a moment: a group
/// whose parent is not here is at the top, and a loop is cut at its first group, so no group and no site is ever hidden.
/// Empty for an account that is not staff.
/// </summary>
public sealed class HealthSystemTree
{
    /// <summary>The most levels of groups; the sync service has the same limit.</summary>
    public const int MaxLevels = Olympus.Sync.Contracts.SiteGroupLimits.MaxLevels;

    public static readonly HealthSystemTree Empty = new([], []);

    private readonly Dictionary<int, HealthSystemNode> _nodes = [];
    private readonly Dictionary<int, List<int>> _own;
    private readonly Dictionary<int, HashSet<int>> _below = [];
    private readonly Dictionary<int, int> _groupOfSite;
    private readonly HashSet<string> _sharedNames;
    private readonly Dictionary<string, int> _keys;

    /// <param name="sites">Each site with the group it belongs to; a site of a group that is not here is in none.</param>
    public HealthSystemTree(IReadOnlyCollection<HealthSystem> systems, IEnumerable<(int SiteId, int SystemId)> sites)
    {
        var byId = systems.ToDictionary(s => s.Id);
        var parents = byId.ToDictionary(s => s.Key, s => s.Value.ParentId is { } p && byId.ContainsKey(p) ? (int?)p : null);
        foreach (var id in byId.Keys.Order())   // a loop is cut at its lowest row ID, the same on each read
            if (IsInLoop(parents, id)) parents[id] = null;

        var children = byId.Values.ToLookup(s => parents[s.Id]);
        void Add(HealthSystem system, HealthSystemNode? parent)
        {
            var node = new HealthSystemNode(system, parent);
            _nodes[system.Id] = node;
            parent?.Children.Add(node);
            Nodes.Add(node);
            foreach (var child in Ordered(children[system.Id])) Add(child, node);
        }

        foreach (var root in Ordered(children[null])) Add(root, null);
        _groupOfSite = sites.Where(s => _nodes.ContainsKey(s.SystemId)).GroupBy(s => s.SiteId).ToDictionary(g => g.Key, g => g.First().SystemId);
        _own = _groupOfSite.GroupBy(s => s.Value).ToDictionary(g => g.Key, g => g.Select(s => s.Key).ToList());
        foreach (var node in Enumerable.Reverse(Nodes))   // the groups in a group come before it
        {
            var all = new HashSet<int>(OwnSites(node.System.Id));
            foreach (var child in node.Children) all.UnionWith(_below[child.System.Id]);
            _below[node.System.Id] = all;
        }

        _keys = Nodes.DistinctBy(n => n.Key).ToDictionary(n => n.Key, n => n.System.Id);
        _sharedNames = systems.GroupBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
    }

    private static IEnumerable<HealthSystem> Ordered(IEnumerable<HealthSystem> systems) => systems.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(s => s.Id);

    /// <summary>Reads the groups and the sites in them (archived ones too). A merged duplicate is in no group: its record is the site that stays.</summary>
    public static HealthSystemTree Read()
    {
        var systems = HealthSystems.All();
        return systems.Count == 0 ? Empty : new HealthSystemTree(systems,
            Db.Query("SELECT ID, HealthSystemID FROM Sites WHERE HealthSystemID IS NOT NULL AND MergedIntoID IS NULL", r => (r.GetInt32(0), r.GetInt32(1))));
    }

    /// <summary>Every group, each one after the group it is in, by name.</summary>
    public List<HealthSystemNode> Nodes { get; } = [];

    public IEnumerable<HealthSystemNode> Roots => Nodes.Where(n => n.Parent is null);

    public HealthSystemNode? Find(int? id) => id is { } i ? _nodes.GetValueOrDefault(i) : null;

    public HealthSystemNode? FindKey(string? key) => key is not null && _keys.TryGetValue(key, out var id) ? _nodes[id] : null;

    /// <summary>The group a site is in; null for none.</summary>
    public HealthSystemNode? GroupOf(int? siteId) => siteId is { } s && _groupOfSite.TryGetValue(s, out var id) ? _nodes[id] : null;

    /// <summary>The sites directly in a group.</summary>
    public IReadOnlyCollection<int> OwnSites(int id) => _own.GetValueOrDefault(id) ?? [];

    /// <summary>The sites in a group and in every group below it, each once.</summary>
    public IReadOnlySet<int> SitesBelow(int id) => _below.GetValueOrDefault(id) ?? new HashSet<int>();

    /// <summary>The site is in the group with this <see cref="HealthSystemNode.Key"/> or in one below it; false for a group that is not here.</summary>
    public bool Holds(string key, int? siteId) => siteId is { } site && _keys.TryGetValue(key, out var id) && _below[id].Contains(site);

    /// <summary>The name a list shows: with the group it is in when two groups have the same name.</summary>
    public string LabelOf(HealthSystemNode node) =>
        node.Parent is { } parent && _sharedNames.Contains(node.System.Name) ? $"{node.System.Name} ({parent.System.Name})" : node.System.Name;

    /// <summary>Why <paramref name="id"/> (null: a new group) can't go into <paramref name="parent"/>; null when it can.</summary>
    internal static string? Refusal(IReadOnlyDictionary<int, int?> parents, int? id, int parent)
    {
        var above = 0;
        var seen = new HashSet<int>();
        for (int? at = parent; at is { } a && seen.Add(a); at = parents.GetValueOrDefault(a))
        {
            if (a == id) return a == parent ? "A group can't be in itself." : "This group holds the group you chose. A group can't be inside one of its own groups.";
            above++;
        }

        return above + (id is { } moved ? Height(parents, moved) : 1) > MaxLevels ? $"Groups go {MaxLevels} levels deep at most." : null;
    }

    /// <summary>The levels from the group down to its lowest group, itself included.</summary>
    private static int Height(IReadOnlyDictionary<int, int?> parents, int id)
    {
        var children = parents.Where(p => p.Value is not null).ToLookup(p => p.Value!.Value, p => p.Key);
        var seen = new HashSet<int> { id };
        var levels = 0;
        for (List<int> row = [id]; row.Count > 0; row = row.SelectMany(g => children[g]).Where(seen.Add).ToList()) levels++;
        return levels;
    }

    private static bool IsInLoop(Dictionary<int, int?> parents, int id)
    {
        var seen = new HashSet<int>();
        for (var at = parents[id]; at is { } a && seen.Add(a); at = parents[a])
            if (a == id) return true;
        return false;
    }
}
