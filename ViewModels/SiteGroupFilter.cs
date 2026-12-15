using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Site group chip of a filter bar (shared block, beside <see cref="TagFilter"/>): any page whose rows belong to a site adds it with
/// one field, calls <see cref="Refresh"/> when it shows fresh rows and asks <see cref="Keep"/> for each row. A group stands for every site
/// in it and in the groups below it, those added later too. The chip's value is the group's key, so a rename or a move keeps a saved view.
/// No chip while there is no group, or for an account that is not staff.
/// </summary>
public sealed class SiteGroupFilter(FilterBarState filters)
{
    public const string Key = "SiteGroup";
    public const string Label = "Site group";

    private HealthSystemTree _tree = HealthSystemTree.Empty;

    /// <summary>Reads the groups again and gives the chip its choices; the chosen group stays.</summary>
    public void Refresh()
    {
        _tree = HealthSystemTree.Read();
        var options = SiteGroupOption.Of(_tree).Select(o => new FilterChipOption(o.Key!, o.Label, o.Level)).ToList();
        if (filters.Chip(Key) is { } chip ? chip.Choices.SequenceEqual(options) : options.Count == 0) return;
        var kept = filters.CaptureInto(new ListViewState());
        if (filters.Chip(Key) is { } old) filters.Remove(old);
        if (options.Count > 0) filters.Add(new FilterChip(Key, Label, options));
        filters.ApplyFrom(kept);
    }

    /// <summary>True when the site is in the chosen group or below it, or no group is chosen. Any thread.</summary>
    public bool Keep(FilterQuery query, int? siteId) => query.ValueOf(Key) is not { } key || _tree.Holds(key, siteId);

    /// <summary>The chosen group's name; null for none.</summary>
    public string? Chosen => filters.Chip(Key)?.ValueText;

    /// <summary>The sites of the chosen group and of the groups below it; null for no group.</summary>
    public IReadOnlySet<int>? Sites => _tree.FindKey(filters.ValueOf(Key)) is { } node ? _tree.SitesBelow(node.System.Id) : null;
}
