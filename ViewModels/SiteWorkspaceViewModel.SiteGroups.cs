using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// Show site groups first (glossary): the tree, its rail and the site cards open with the top site groups; a group opens its child groups
/// and then its own sites. One level for the three. It is kept while the app runs, like the last record; the option is kept per account.
/// The filters only take sites out of it; the filter text lists its hits of every level, and the level is back when the text is cleared.
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>The level that each sign-in stands on (null: the top).</summary>
    private static readonly ConditionalWeakTable<User, StrongBox<string?>> Levels = new();

    /// <summary>A site that was opened before its group was known: the list goes to its group once the tree is read.</summary>
    private int? _goToGroupOf;

    /// <summary>The group that the user just left for the level above: it is the line selected there.</summary>
    private string? _leftGroup;

    private SiteGroupLevel? _treeLevel;
    private SiteGroupLevel? _cardLevel;

    /// <summary>Show site groups first, in the list's header (kept per account; off until it is ticked).</summary>
    [ObservableProperty] private bool _showSiteGroupsFirst = SiteWorkspaceViewStore.LoadSiteGroupsFirst();

    /// <summary>The practice has a site group, so the option shows. Never for an account that is not staff: it reads no group.</summary>
    public bool HasSiteGroups => _tree is { Groups.Nodes.Count: > 0 };

    /// <summary>The path to the tree's level; empty while the list is not by group or shows the hits of a text.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasTreePath))] private IReadOnlyList<SiteGroupCrumb> _treePath = [];

    public bool HasTreePath => TreePath.Count > 0;

    /// <summary>The path to the site cards' level.</summary>
    [ObservableProperty] private IReadOnlyList<SiteGroupCrumb> _cardPath = [];

    /// <summary>The site cards page's group cards, before its site cards.</summary>
    [ObservableProperty] private IReadOnlyList<SiteGroupCard> _groupCards = [];

    /// <summary>The rail's way up: the name of the level above; null at the top.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanRailGoUp))] private string? _railUpText;

    public bool CanRailGoUp => RailUpText is not null;

    private bool GroupsFirst => ShowSiteGroupsFirst && HasSiteGroups;

    private string? Level
    {
        get => GlobalConfig.currentUser is { } user && Levels.TryGetValue(user, out var box) ? box.Value : null;
        set
        {
            if (GlobalConfig.currentUser is { } user) Levels.AddOrUpdate(user, new StrongBox<string?>(value));
        }
    }

    partial void OnShowSiteGroupsFirstChanged(bool value)
    {
        SiteWorkspaceViewStore.SaveSiteGroupsFirst(value);
        if (value) Level = null;   // it opens with the groups only
        ShowLevel();
    }

    /// <summary>Goes to a level from a group's line or card, or from the path. A filter text that found the group is done with.</summary>
    internal void OpenLevel(string? key)
    {
        var left = IsSitePickerOpen ? _cardLevel : _treeLevel;
        _leftGroup = left?.Path.SkipWhile(s => s.Key != key).Skip(1).FirstOrDefault()?.Key;
        Level = key;
        if (IsSitePickerOpen) _siteFilterString = string.Empty;
        else if (FilterText.Length > 0) FilterText = string.Empty;
        OnPropertyChanged(nameof(SiteFilterString));
        ShowLevel();
        _leftGroup = null;
    }

    /// <summary>Backspace and Alt+Left have a level to go up to in the list on screen.</summary>
    public bool CanGoUpOneGroup => (IsSitePickerOpen ? _cardLevel : _treeLevel) is { IsTop: false };

    /// <summary>Goes to the group above the level on screen.</summary>
    [RelayCommand]
    private void GoUpOneGroup()
    {
        if ((IsSitePickerOpen ? _cardLevel : _treeLevel) is { IsTop: false } level) OpenLevel(level.ParentKey);
    }

    /// <summary>The rail has no filter, so its way up starts from the level itself.</summary>
    [RelayCommand]
    private void RailGoUp()
    {
        if (_tree is { } tree && GroupsFirst) OpenLevel(SiteGroupLevel.At(tree.Groups, Level, SiteIds(tree)).ParentKey);
    }

    private void ShowLevel()
    {
        RebuildSitePicker();
        RebuildTree();
    }

    private static List<int> SiteIds(WorkspaceTreeData tree) => tree.Sites.Select(s => s.SiteID!.Value).ToList();

    /// <summary>A site was opened by itself (search, a link, the switcher, a record): the list goes to its group.</summary>
    private void GoToGroupOf(int siteId)
    {
        _goToGroupOf = siteId;
        UseWantedGroup();
    }

    private void UseWantedGroup()
    {
        if (_goToGroupOf is not { } siteId || _tree is not { } tree || tree.Sites.All(s => s.SiteID != siteId)) return;
        _goToGroupOf = null;
        var key = SiteGroupLevel.KeyOf(tree.Groups, siteId);
        if (key == Level) return;
        Level = key;
        if (GroupsFirst) RebuildSitePicker();
    }

    /// <summary>
    /// The site group lines of the tree, and which of the sites that pass the filters (<paramref name="shown"/>) are listed under them;
    /// null for all of them. <paramref name="passing"/> are the sites that pass every filter but the text.
    /// </summary>
    private IReadOnlySet<int>? AddSiteGroupLines(List<WorkspaceNode> nodes, string words, IReadOnlyCollection<int> passing, IReadOnlyCollection<int> shown, Func<int, IReadOnlyCollection<DueItem>> unitsOf)
    {
        _treeLevel = null;
        if (!GroupsFirst || _tree is not { } tree)
        {
            TreePath = [];
            return null;
        }

        if (words.Length == 0) _treeLevel = SiteGroupLevel.At(tree.Groups, Level, shown);
        TreePath = _treeLevel is { } at ? SiteGroupCrumb.Of(at, OpenLevel) : [];
        foreach (var group in _treeLevel?.Groups ?? SiteGroupLevel.Find(tree.Groups, words, passing))
        {
            var count = group.Sites.Count.Plural("site");
            nodes.Add(WorkspaceNode.SiteGroup(group.Key, group.Name, words.Length > 0 && group.Above.Length > 0 ? $"{group.Above} · {count}" : count,
                AttentionBadges(group.Sites.SelectMany(unitsOf).ToList(), includeDueSoon: false), () => OpenLevel(group.Key)));
        }

        return _treeLevel?.Sites;
    }

    /// <summary>A site line's second line: its group's path for a hit of the filter text, else its units.</summary>
    private string SiteLine(int siteId, int units, bool isHit) =>
        isHit && GroupsFirst ? SiteGroupLevel.PathOf(_tree!.Groups, siteId) : units.Plural("unit");

    /// <summary>The group cards of the sites that the cards page's own filters keep, and the sites that get a card; null for all of them.</summary>
    private IReadOnlySet<int>? BuildGroupCards(WorkspaceTreeData tree, IReadOnlyCollection<int> passing, bool hasText)
    {
        _cardLevel = null;
        if (!GroupsFirst)
        {
            CardPath = [];
            GroupCards = [];
            return null;
        }

        if (!hasText) _cardLevel = SiteGroupLevel.At(tree.Groups, Level, passing);
        CardPath = _cardLevel is { } at ? SiteGroupCrumb.Of(at, OpenLevel) : [];
        GroupCards = (_cardLevel?.Groups ?? SiteGroupLevel.Find(tree.Groups, _siteFilterString.Trim(), passing)).Select(group =>
        {
            var units = group.Sites.SelectMany(UnitsInUse).ToList();
            var (line, chip, kind) = CardState(units);
            return new SiteGroupCard(group.Key, group.Name, hasText ? group.Above : string.Empty, $"{group.Sites.Count.Plural("site")} · {line}", chip, kind, new RelayCommand(() => OpenLevel(group.Key)));
        }).ToList();
        return _cardLevel?.Sites;
    }

    /// <summary>A card's line and chip for its units (retired ones left out): how many, how many follow-ups are open and how many units are overdue.</summary>
    private (string Line, string? Chip, ChipKind Kind) CardState(IReadOnlyCollection<DueItem> units)
    {
        var overdue = units.Count(d => d.Unit.IsInService && d.IsOverdue);
        var open = units.Sum(OpenFollowUps);
        var line = units.Count.Plural("unit") + (open > 0 ? $" · {open.Plural("open follow-up")}" : string.Empty);
        if (units.Count == 0) return (line, null, ChipKind.None);
        return overdue > 0 ? (line, $"{overdue.ToString(CultureInfo.CurrentCulture)} overdue", ChipKind.Error) : (line, "All up to date", ChipKind.Pass);
    }

    /// <summary>A site's units, retired ones left out.</summary>
    private IEnumerable<DueItem> UnitsInUse(int siteId) => (_tree?.UnitsOf(siteId) ?? []).Where(d => !UnitServiceStatus.IsRetired(d.Unit.ServiceStatus));

    /// <summary>The groups of the rail's level, before its sites.</summary>
    private IEnumerable<WorkspaceRailSite> RailGroups(SiteGroupLevel level) => level.Groups.Select(group =>
    {
        var (bad, warn) = RailState(group.Sites.SelectMany(UnitsInUse).ToList());
        return new WorkspaceRailSite(0, $"{group.Name}, {group.Sites.Count.Plural("site")}", WorkspaceRailSite.InitialsOf(group.Name), bad, warn, false, new RelayCommand(() => OpenLevel(group.Key)))
        {
            SiteGroupKey = group.Key
        };
    });

    private (bool Bad, bool Warn) RailState(IReadOnlyCollection<DueItem> units)
    {
        var bad = units.Any(d => d.Unit.IsInService && d.IsOverdue);
        return (bad, !bad && units.Sum(OpenFollowUps) > 0);
    }
}
