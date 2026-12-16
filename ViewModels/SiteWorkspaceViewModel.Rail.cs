using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>A site on the folded tree's rail (SWS-09): its initials, a dot for overdue (bad) or open follow-ups (warn).</summary>
public sealed record WorkspaceRailSite(int SiteId, string Name, string Initials, bool IsBad, bool IsWarn, bool IsSelected, IRelayCommand Open)
{
    /// <summary>A site group (Show site groups first): its button opens the group's level.</summary>
    public bool IsSiteGroup => SiteGroupKey is not null;

    public string? SiteGroupKey { get; init; }

    public string ToolTip => IsBad ? $"{Name}: overdue units" : IsWarn ? $"{Name}: open follow-ups" : Name;

    /// <summary>Up to two letters: the first letters of the first two words ("Cedar Ridge" is "CR"), else the first two letters.</summary>
    public static string InitialsOf(string? name)
    {
        var words = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => char.IsLetterOrDigit(w[0])).ToList();
        if (words.Count == 0) return "?";
        var initials = words.Count >= 2 ? $"{words[0][0]}{words[1][0]}" : words[0][..Math.Min(2, words[0].Length)];
        return initials.ToUpperInvariant();
    }
}

/// <summary>
/// The tree's fold to a rail (SWS-09, Ctrl+B: the tree never hides by itself; the user folds it), and the pauses that keep
/// typing and arrow keys in the tree from reading on every step (SWS-07, SWS-08).
/// </summary>
public sealed partial class SiteWorkspaceViewModel
{
    /// <summary>How long the tree filter waits after the last keystroke (P6).</summary>
    public static TimeSpan FilterDelay { get; } = TimeSpan.FromMilliseconds(200);

    /// <summary>How long a tree selection waits before its record is read (arrow keys through the tree read only where they stop).</summary>
    public static TimeSpan SelectionDelay { get; } = TimeSpan.FromMilliseconds(150);

    /// <summary>The pauses' timer; the running app gives one (App.axaml.cs). Null in tests: the filter and the selection apply at once.</summary>
    public static Func<IDraftTimer?>? TimerFactory { get; set; }

    private IDraftTimer? _filterTimer;
    private IDraftTimer? _selectionTimer;
    private (int Site, int? Unit)? _waitingSelection;

    /// <summary>The tree is folded to the rail of site initials (kept per account).</summary>
    [ObservableProperty] private bool _isTreeCollapsed = SiteWorkspaceViewStore.LoadTreeCollapsed();

    public BulkObservableCollection<WorkspaceRailSite> RailSites { get; } = new();

    /// <summary>Ctrl+B and the tree's fold button.</summary>
    [RelayCommand]
    private void ToggleSitesTree() => IsTreeCollapsed = !IsTreeCollapsed;

    partial void OnIsTreeCollapsedChanged(bool value) => SiteWorkspaceViewStore.SaveTreeCollapsed(value);

    /// <summary>Builds the rail from the loaded tree: every site (with Show site groups first the level's groups and sites), its state dot, the open record's site marked.</summary>
    private void RebuildRail()
    {
        if (_tree is not { } tree) return;
        var open = RecordKey?.Site ?? SelectedNode?.SiteId;
        var level = GroupsFirst ? SiteGroupLevel.At(tree.Groups, Level, SiteIds(tree)) : null;
        RailUpText = level is { IsTop: false } ? "Go up to " + level.Path[^2].Name : null;
        var sites = tree.Sites.Where(site => level is null || level.Sites.Contains(site.SiteID!.Value)).Select(site =>
        {
            var id = site.SiteID!.Value;
            var (bad, warn) = RailState(UnitsInUse(id).ToList());
            return new WorkspaceRailSite(id, site.Name ?? "Site", WorkspaceRailSite.InitialsOf(site.Name), bad, warn, id == open,
                new RelayCommand(() => Show(id)));
        });
        RailSites.ReplaceAll(level is null ? sites : RailGroups(level).Concat(sites));
    }

    /// <summary>The filter text changed: the tree is built again after <see cref="FilterDelay"/> (at once without a timer).</summary>
    private void FilterLater()
    {
        _filterTimer ??= NewTimer(() => RebuildTree());
        if (_filterTimer is null) RebuildTree();
        else _filterTimer.Start(FilterDelay);
    }

    /// <summary>
    /// A tree line was chosen: its record is read after <see cref="SelectionDelay"/>; a newer choice in the meantime replaces it,
    /// so only the line the user stops on is read (a read already running is dropped by <see cref="LoadRecord"/>).
    /// </summary>
    private void LoadRecordLater((int Site, int? Unit) key)
    {
        _selectionTimer ??= NewTimer(() =>
        {
            if (_waitingSelection is { } waiting) LoadRecord(waiting, reuseTree: true);
            _waitingSelection = null;
        });
        if (_selectionTimer is null)
        {
            LoadRecord(key, reuseTree: true);
            return;
        }

        _waitingSelection = key;
        _selectionTimer.Start(SelectionDelay);
    }

    private static IDraftTimer? NewTimer(Action tick)
    {
        if (TimerFactory?.Invoke() is not { } timer) return null;
        timer.Tick += () =>
        {
            timer.Stop();
            tick();
        };
        return timer;
    }
}
