using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>One page of Settings › Sidebar pages (SET.15): shown or hidden, and moved up or down within its sidebar section.</summary>
public sealed partial class SidebarPageRow : ObservableObject
{
    private readonly SettingsViewModel _owner;
    private bool _quiet;

    internal SidebarPageRow(SettingsViewModel owner, SidebarPage page, bool shown)
    {
        _owner = owner;
        Page = page;
        _isShown = shown;
    }

    public SidebarPage Page { get; }
    public string Title => Page.Title;
    public string Section => Page.Section;

    /// <summary>The page is listed in the sidebar.</summary>
    [ObservableProperty] private bool _isShown;

    partial void OnIsShownChanged(bool value)
    {
        if (!_quiet) _owner.SidebarPageShown(this, value);
    }

    internal void Put(bool shown)
    {
        _quiet = true;
        IsShown = shown;
        _quiet = false;
    }

    [RelayCommand]
    private void MoveUp() => _owner.MoveSidebarPage(this, -1);

    [RelayCommand]
    private void MoveDown() => _owner.MoveSidebarPage(this, +1);
}

/// <summary>
/// Settings › Sidebar pages (SET.15): hide the pages an account never uses, order the pages within each sidebar section and start
/// with the sidebar folded. Kept for the account on this computer (<see cref="SidebarLayoutStore"/>); the sidebar follows at once.
/// </summary>
public partial class SettingsViewModel
{
    public const string SidebarSection = "sidebar";

    /// <summary>Where the layout is kept (tests use their own).</summary>
    internal SidebarLayoutStore SidebarStore { get; set; } = SidebarLayoutStore.Default;

    public BulkObservableCollection<SidebarPageRow> SidebarPageRows { get; } = new();

    /// <summary>The sidebar starts folded at sign-in.</summary>
    [ObservableProperty] private bool _sidebarStartsCollapsed;

    private bool _loadingSidebar;

    public bool CanChooseSidebarPages => SidebarPages.For(GlobalConfig.currentUser).Count > 0 && GlobalConfig.currentUser?.UserId is not null;

    private SidebarLayout CurrentLayout() =>
        GlobalConfig.currentUser?.UserId is { } id ? SidebarStore.Load(id) : new SidebarLayout();

    private void LoadSidebarPages()
    {
        var layout = CurrentLayout();
        _loadingSidebar = true;
        SidebarStartsCollapsed = layout.StartCollapsed;
        _loadingSidebar = false;
        var pages = SidebarPages.For(GlobalConfig.currentUser);
        var rows = new List<SidebarPageRow>();
        foreach (var section in pages.Select(p => p.Section).Distinct())
        {
            var inSection = pages.Where(p => p.Section == section).ToList();
            foreach (var route in layout.Sort(inSection.Select(p => p.Route).ToList()))
            {
                var page = inSection.First(p => p.Route == route);
                rows.Add(new SidebarPageRow(this, page, !layout.Hidden.Contains(route)));
            }
        }
        SidebarPageRows.ReplaceAll(rows);
    }

    /// <summary>The rows as a layout: hidden pages and the full order.</summary>
    private SidebarLayout LayoutFromRows() => new()
    {
        Hidden = SidebarPageRows.Where(r => !r.IsShown).Select(r => r.Page.Route).Distinct().ToList(),
        Order = SidebarPageRows.Select(r => r.Page.Route).Distinct().ToList(),
        StartCollapsed = SidebarStartsCollapsed
    };

    private bool SaveSidebarLayout(SidebarLayout layout)
    {
        if (GlobalConfig.currentUser?.UserId is not { } id) return false;
        if (SidebarStore.SaveAndNotify(id, layout)) return true;
        NotifyUser("Settings", "The sidebar setting could not be saved.", success: false);
        return false;
    }

    internal void SidebarPageShown(SidebarPageRow row, bool shown)
    {
        if (!SaveSidebarLayout(LayoutFromRows())) return;
        RecordChange(SidebarSection, row.Title, shown ? "Hidden" : "Shown", shown ? "Shown" : "Hidden", "sidebar:" + row.Page.Route,
            (!shown).ToString());
        OfferUndo($"{row.Title}: {(shown ? "shown in" : "hidden from")} the sidebar", () =>
        {
            row.Put(!shown);
            SaveSidebarLayout(LayoutFromRows());
        });
    }

    internal void MoveSidebarPage(SidebarPageRow row, int step)
    {
        var at = SidebarPageRows.IndexOf(row);
        var to = at + step;
        if (at < 0 || to < 0 || to >= SidebarPageRows.Count || SidebarPageRows[to].Section != row.Section) return;
        var rows = SidebarPageRows.ToList();
        (rows[at], rows[to]) = (rows[to], rows[at]);
        SidebarPageRows.ReplaceAll(rows);
        SaveSidebarLayout(LayoutFromRows());
        RecordChange(SidebarSection, $"{row.Title}: order", $"place {at + 1}", $"place {to + 1}");
    }

    partial void OnSidebarStartsCollapsedChanged(bool value)
    {
        if (_loadingSidebar || !SaveSidebarLayout(LayoutFromRows())) return;
        RecordChange(SidebarSection, "Start with the sidebar folded", OnOff(!value), OnOff(value), "sidebar:collapsed", (!value).ToString());
    }

    private void PutSidebarLayout(SidebarLayout layout)
    {
        SaveSidebarLayout(layout);
        LoadSidebarPages();
    }

    private void RegisterSidebarSetters()
    {
        RegisterHistorySetter("sidebar:collapsed", v => SidebarStartsCollapsed = bool.Parse(v));
        foreach (var page in SidebarPages.Staff.Concat(SidebarPages.Client).Concat(SidebarPages.Trainee).DistinctBy(p => p.Route))
            RegisterHistorySetter("sidebar:" + page.Route, v =>
            {
                LoadSection(SidebarSection);
                foreach (var row in SidebarPageRows.Where(r => r.Page.Route == page.Route)) row.IsShown = bool.Parse(v);
            });
        RegisterReset(SidebarSection, () =>
        {
            var before = CurrentLayout();
            if (before.IsDefault) return null;
            PutSidebarLayout(new SidebarLayout());
            return () => PutSidebarLayout(before);
        });
    }
}
