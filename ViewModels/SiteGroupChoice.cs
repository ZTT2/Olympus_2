using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One site group in a list of choices. <see cref="Key"/> is null for "All site groups"; <see cref="Level"/> is 1 at the top.</summary>
public sealed record SiteGroupOption(string? Key, string Label, int Level = 1)
{
    public static readonly SiteGroupOption All = new(null, "All site groups");

    /// <summary>Every group of the tree, each one after the group it is in.</summary>
    public static IEnumerable<SiteGroupOption> Of(HealthSystemTree tree) => tree.Nodes.Select(n => new SiteGroupOption(n.Key, tree.LabelOf(n), n.Level));

    public override string ToString() => Label;
}

/// <summary>
/// A drop-down of site groups for a page without a filter bar (the site picker, the Site Workspace's tree, the site map; the view is
/// <c>Views/Shared/SiteGroupBox</c>). The choice stands for every site in the group and below it. Empty, so not shown, while there is no
/// group or for an account that is not staff.
/// </summary>
public sealed partial class SiteGroupChoice : ObservableObject
{
    private HealthSystemTree _tree = HealthSystemTree.Empty;
    private string? _wanted;
    private bool _filling;

    /// <summary>The user chose another group, or the chosen one is gone: the page filters again.</summary>
    public event Action? Changed;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasOptions))] private IReadOnlyList<SiteGroupOption> _options = [SiteGroupOption.All];

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsActive), nameof(Key))] private SiteGroupOption? _selected = SiteGroupOption.All;

    public bool HasOptions => Options.Count > 1;

    public bool IsActive => Selected?.Key is not null;

    /// <summary>The chosen group for a saved view (empty: every group). A group that is not known yet is kept and chosen when it arrives.</summary>
    public string Key
    {
        get => _wanted ?? Selected?.Key ?? string.Empty;
        set
        {
            var found = Options.FirstOrDefault(o => (o.Key ?? string.Empty) == value);
            _wanted = found is null ? value : null;
            Selected = found ?? SiteGroupOption.All;
        }
    }

    public void Clear() => Key = string.Empty;

    /// <summary>Takes the groups as they are now; the chosen group stays while it exists. The page filters itself after it.</summary>
    public void Use(HealthSystemTree tree)
    {
        _tree = tree;
        IReadOnlyList<SiteGroupOption> options = [SiteGroupOption.All, .. SiteGroupOption.Of(tree)];
        if (options.SequenceEqual(Options)) return;
        var key = Key;
        _filling = true;   // the drop-down clears its selection while its list is replaced
        try
        {
            Options = options;
            Key = key;
        }
        finally
        {
            _filling = false;
        }
    }

    /// <summary>The sites of the chosen group and of the groups below it; null for no group.</summary>
    public IReadOnlySet<int>? Sites => _tree.FindKey(Selected?.Key) is { } node ? _tree.SitesBelow(node.System.Id) : null;

    /// <summary>The chosen group's name; null for none.</summary>
    public string? Chosen => Selected is { Key: not null } chosen ? chosen.Label : null;

    /// <summary>True when the site is in the chosen group or below it, or no group is chosen.</summary>
    public bool Keep(int? siteId) => Selected?.Key is not { } key || _tree.Holds(key, siteId);

    partial void OnSelectedChanged(SiteGroupOption? value)
    {
        if (_filling) return;
        if (value is null)
        {
            Selected = SiteGroupOption.All;
            return;
        }

        if (value.Key is not null) _wanted = null;
        Changed?.Invoke();
    }
}
